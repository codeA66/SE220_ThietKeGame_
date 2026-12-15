using System;
using UnityEngine;

namespace DeadCells.VFX
{
    /// <summary>
    /// Plays a VfxDefinition's frames (one-shot or looping) with optional target attachment,
    /// radial velocity/drag, speed multiplier, unscaled timebase, tint/scale overrides, and safe pool release.
    /// Frame stepping is done here instead of an Animator to keep each effect cheap.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class PooledVfx : MonoBehaviour
    {
        private const int MaxStepsPerFrame = 16;
        private const float VelocityFadeStartProgress = 0.65f;

        private SpriteRenderer _renderer;
        private Sprite[] _frames;
        private float _frameDuration;
        private float _timer;
        private int _frame;
        private Action<PooledVfx> _release;
        private bool _isReleased = true;

        private bool _loop;
        private float _speedMultiplier = 1f;
        private bool _unscaledTime;
        private bool _hasTintOverride;
        private Color _tintOverride = Color.white;

        private bool _hasFollowTarget;
        private Transform _followTarget;
        private Vector3 _followOffset;
        private bool _followSyncFlip;
        private SpriteRenderer _followFlipSource;

        private bool _hasVelocity;
        private Vector2 _velocity;
        private float _drag;
        private bool _orientToVelocity;

        public VfxDefinition Definition { get; private set; }
        public uint PlaybackToken { get; private set; }
        public bool IsPlaying => !_isReleased && gameObject.activeSelf;

        public bool IsPlayingToken(uint expectedToken) =>
            IsPlaying && expectedToken != 0u && PlaybackToken == expectedToken;

        /// <summary>
        /// Called once right after creation. The object is still inactive here, so Awake has not run:
        /// the renderer is fetched here instead.
        /// </summary>
        public void Init(VfxDefinition definition, Action<PooledVfx> release)
        {
            _renderer = GetComponent<SpriteRenderer>();
            Definition = definition;
            _release = release;
            _frames = definition.Frames;
            _frameDuration = 1f / Mathf.Max(definition.Fps, 0.01f);
            _renderer.sortingOrder = definition.SortingOrder;
            int vfxLayerId = SortingLayer.NameToID("VFX");
            if (vfxLayerId != 0)
                _renderer.sortingLayerID = vfxLayerId;
            transform.localScale = Vector3.one * definition.Scale;
            _renderer.color = definition.Tint;
            if (definition.MaterialOverride != null)
                _renderer.sharedMaterial = definition.MaterialOverride;
            else if (definition.Unlit && RuntimeSprites.UnlitMaterial != null)
                _renderer.sharedMaterial = RuntimeSprites.UnlitMaterial;
            _isReleased = true;
        }

        public void Play(Vector3 position, bool flipX, float angle = 0f, float scale = 1f)
        {
            if (_renderer == null)
                _renderer = GetComponent<SpriteRenderer>();

            ResetTransientState();
            _isReleased = false;
            PlaybackToken = PlaybackToken == uint.MaxValue ? 1u : PlaybackToken + 1u;

            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, 0f, angle));
            float defScale = Definition != null ? Definition.Scale : 1f;
            transform.localScale = Vector3.one * (defScale * scale);
            _renderer.flipX = flipX;
            _renderer.flipY = false;
            _renderer.color = Definition != null ? Definition.Tint : Color.white;
            _timer = 0f;
            _frame = 0;
            _renderer.sprite = _frames != null && _frames.Length > 0 ? _frames[0] : null;
            gameObject.SetActive(true);
        }

        /// <summary>
        /// Immediately stops playback, detaches, resets all transient overrides, and returns cleanly to the pool.
        /// Safe to call multiple times on the same handle.
        /// </summary>
        public void StopAndRelease()
        {
            if (_isReleased)
                return;

            _isReleased = true;
            ResetTransientState();

            if (_renderer != null)
            {
                _renderer.flipY = false;
                _renderer.color = Definition != null ? Definition.Tint : Color.white;
            }

            float defScale = Definition != null ? Definition.Scale : 1f;
            transform.localScale = Vector3.one * defScale;

            gameObject.SetActive(false);
            _release?.Invoke(this);
        }

        /// <summary>
        /// Generation-guarded release: stops and releases only if this instance is still playing
        /// the exact playback token returned when the caller spawned it.
        /// </summary>
        public void StopAndRelease(uint expectedToken)
        {
            if (IsPlayingToken(expectedToken))
                StopAndRelease();
        }

        /// <summary>
        /// Tracks target transform position (and optionally mirrors flipX from flipSource) every frame.
        /// Auto-releases if the target is destroyed while playing.
        /// </summary>
        public void AttachTo(Transform target, Vector3 localOffset, bool syncFlip = false, SpriteRenderer flipSource = null)
        {
            if (target == null)
            {
                _hasFollowTarget = false;
                _followTarget = null;
                _followFlipSource = null;
                _followSyncFlip = false;
                return;
            }

            _hasFollowTarget = true;
            _followTarget = target;
            _followOffset = localOffset;
            _followSyncFlip = syncFlip;
            _followFlipSource = flipSource;
            SyncFollowTransform();
        }

        /// <summary>
        /// Moves the effect radially with exponential drag (60 Hz baseline) and optional velocity-aligned rotation.
        /// Non-looping velocity effects automatically fade out near end of life.
        /// </summary>
        public void SetVelocity(Vector2 velocity, float drag = 0f, bool orientToVelocity = false)
        {
            _hasVelocity = true;
            _velocity = velocity;
            _drag = Mathf.Clamp(drag, 0f, 0.99f);
            _orientToVelocity = orientToVelocity;

            if (_orientToVelocity && _velocity.sqrMagnitude > 1e-6f)
            {
                float angleDeg = Mathf.Atan2(_velocity.y, _velocity.x) * Mathf.Rad2Deg;
                transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
            }
        }

        public void SetLoop(bool loop)
        {
            _loop = loop;
        }

        public void SetSpeedMultiplier(float speedMultiplier)
        {
            _speedMultiplier = Mathf.Max(0.01f, speedMultiplier);
        }

        public void SetUnscaledTime(bool unscaled)
        {
            _unscaledTime = unscaled;
        }

        public void SetFlipY(bool flipY)
        {
            if (_renderer != null)
                _renderer.flipY = flipY;
        }

        public void SetTintOverride(Color tint)
        {
            _hasTintOverride = true;
            _tintOverride = tint;
            if (_renderer != null)
                _renderer.color = tint;
        }

        public void SetScaleXY(Vector2 scaleXY)
        {
            transform.localScale = new Vector3(scaleXY.x, scaleXY.y, 1f);
        }

        private void Update()
        {
            if (_isReleased)
                return;

            if (_frames == null || _frames.Length == 0)
            {
                StopAndRelease();
                return;
            }

            float dt = _unscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            if (dt <= 0f)
                return;

            if (_hasVelocity)
            {
                transform.position += new Vector3(_velocity.x * dt, _velocity.y * dt, 0f);
                if (_drag > 0f)
                    _velocity *= Mathf.Pow(1f - _drag, dt * 60f);

                if (_orientToVelocity && _velocity.sqrMagnitude > 1e-6f)
                {
                    float angleDeg = Mathf.Atan2(_velocity.y, _velocity.x) * Mathf.Rad2Deg;
                    transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
                }
            }

            float stepDuration = _frameDuration / Mathf.Max(0.01f, _speedMultiplier);
            _timer += dt;

            int steps = 0;
            bool frameChanged = false;
            while (_timer >= stepDuration && steps < MaxStepsPerFrame)
            {
                _timer -= stepDuration;
                _frame++;
                steps++;
                frameChanged = true;

                if (_frame >= _frames.Length)
                {
                    if (_loop)
                    {
                        _frame %= _frames.Length;
                    }
                    else
                    {
                        StopAndRelease();
                        return;
                    }
                }
            }

            if (frameChanged && _renderer != null)
                _renderer.sprite = _frames[_frame];

            if (_hasVelocity && !_loop && _renderer != null && _frames.Length > 0)
            {
                float progress = (_frame + Mathf.Clamp01(_timer / Mathf.Max(stepDuration, 1e-4f))) / _frames.Length;
                if (progress > VelocityFadeStartProgress)
                {
                    float fade = Mathf.Clamp01(1f - (progress - VelocityFadeStartProgress) / (1f - VelocityFadeStartProgress));
                    Color baseColor = _hasTintOverride ? _tintOverride : (Definition != null ? Definition.Tint : Color.white);
                    baseColor.a *= fade;
                    _renderer.color = baseColor;
                }
            }
        }

        private void LateUpdate()
        {
            if (_isReleased || !_hasFollowTarget)
                return;

            if (_followTarget == null)
            {
                StopAndRelease();
                return;
            }

            SyncFollowTransform();
        }

        private void SyncFollowTransform()
        {
            if (_followTarget == null)
                return;

            bool flipped = _followSyncFlip && _followFlipSource != null && _followFlipSource.flipX;
            if (_followSyncFlip && _followFlipSource != null && _renderer != null)
                _renderer.flipX = flipped;

            Vector3 offset = _followOffset;
            if (flipped)
                offset.x = -offset.x;

            transform.position = _followTarget.position + offset;
        }

        private void ResetTransientState()
        {
            _timer = 0f;
            _frame = 0;
            _loop = false;
            _speedMultiplier = 1f;
            _unscaledTime = false;
            _hasTintOverride = false;
            _tintOverride = Color.white;
            _hasFollowTarget = false;
            _followTarget = null;
            _followOffset = Vector3.zero;
            _followSyncFlip = false;
            _followFlipSource = null;
            _hasVelocity = false;
            _velocity = Vector2.zero;
            _drag = 0f;
            _orientToVelocity = false;
        }
    }
}
