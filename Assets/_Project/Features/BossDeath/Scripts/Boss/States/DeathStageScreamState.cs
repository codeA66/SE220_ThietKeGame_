using DeadCells.Core.StateMachine;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Interphase scream state triggered on 80%, 60%, and 30% HP escalation thresholds.
    /// Locks AI for 1.1s, clears stale AI lock on entry, resets flight friction to 0.7,
    /// destroys active scythe and Stage 0 sickles, holds Super-Armor while screaming,
    /// spawns 8 staggered expanding concentric additive scream rings around Death's head
    /// (Death.hx:2003-2031, Fx.hx:17948-18032), and drives vertical-only camera shake.
    /// </summary>
    public sealed class DeathStageScreamState : IState
    {
        private const int ScreamRingCount = 8;
        private const float RingStartDelaySeconds = 0.04f;
        private const float RingStaggerSeconds = 0.08f;
        private const float RingLifetimeSeconds = 0.24f;
        private const float RingMinScaleUnits = 0.25f;
        private const float RingMaxScaleUnits = 0.95f;
        private const float VerticalShakePulseIntervalSeconds = 0.085f;
        private const int PixelRingTextureSize = 160;

        private static readonly Color RingPrimaryTint = Color.white;
        private static readonly Color RingSecondaryTint = new Color32(150, 255, 245, 255); // #96FFF5 mint-cyan

        private static Sprite s_pixelRingSprite;
        private static Material s_additiveRingMaterial;

        private struct ScreamRingSlot
        {
            public GameObject Go;
            public SpriteRenderer Renderer;
            public float SpawnTime;
            public float StartScale;
            public float EndScale;
            public Color BaseColor;
        }

        private readonly DeathContext _ctx;
        private readonly ScreamRingSlot[] _rings = new ScreamRingSlot[ScreamRingCount];

        private float _duration = 1.1f;
        private float _remaining;
        private float _elapsed;
        private float _nextShakePulseAt;
        private int _shakeSign = 1;
        private Vector2 _ringOrigin;

        public float RemainingSeconds => _remaining;
        public int SpawnedRingCount { get; private set; }

        public DeathStageScreamState(DeathContext context)
        {
            _ctx = context;
        }

        public void Configure(float durationSeconds)
        {
            _duration = Mathf.Max(0.05f, durationSeconds);
        }

        public void Enter()
        {
            DestroyRings();

            _remaining = _duration;
            _elapsed = 0f;
            _nextShakePulseAt = 0f;
            _shakeSign = 1;
            SpawnedRingCount = 0;

            _ctx.ClearAiLock();
            _ctx.Motor.ResetForSkillCharge(zeroVelocity: true);
            _ctx.IsChargingSkill = false;
            _ctx.ActiveSkillInterruptCallback = null;
            _ctx.HasSuperArmor = true;

            _ctx.DestroyActiveScythe();
            _ctx.DestroyActiveSickles();

            _ctx.Animator.PlayState("scream");
            _ctx.BurstCloakWisps(14);
            if (_ctx.Data != null)
            {
                _ctx.PlaySfx(_ctx.Data.Audio.InterphaseScreamSfx);
            }

            int dir = _ctx.Motor.FacingDirection != 0 ? _ctx.Motor.FacingDirection : 1;
            _ringOrigin = new Vector2(_ctx.CenterPosition.x + dir * 0.625f, _ctx.FootY + 3.4f);
            BuildScreamRings();
            StepVerticalShake(0f);
        }

        public void Exit()
        {
            DestroyRings();
            _ctx.HasSuperArmor = false;
            _remaining = 0f;
            _elapsed = 0f;
        }

        public void Tick()
        {
            float dt = _ctx.Controller.CurrentTickDt;
            if (dt <= 0f)
            {
                return;
            }

            _elapsed += dt;
            _remaining -= dt;

            int dir = _ctx.Motor.FacingDirection != 0 ? _ctx.Motor.FacingDirection : 1;
            _ringOrigin = new Vector2(_ctx.CenterPosition.x + dir * 0.625f, _ctx.FootY + 3.4f);
            StepScreamRings();
            StepVerticalShake(dt);

            if (_remaining <= 0f)
            {
                _ctx.Controller.TransitionToAfterScreamOrStun();
            }
        }

        public void FixedTick() { }

        private void StepVerticalShake(float dt)
        {
            if (_ctx.CameraFollow == null)
            {
                return;
            }

            if (_elapsed >= _nextShakePulseAt)
            {
                _nextShakePulseAt = _elapsed + VerticalShakePulseIntervalSeconds;
                float progress = _duration > 0f ? Mathf.Clamp01(_elapsed / _duration) : 1f;
                float amp = Mathf.Lerp(0.24f, 0.08f, progress);
                Vector2 verticalDir = _shakeSign > 0 ? Vector2.up : Vector2.down;
                _shakeSign = -_shakeSign;
                _ctx.CameraFollow.Punch(verticalDir, amp, VerticalShakePulseIntervalSeconds);
            }
        }

        private void BuildScreamRings()
        {
            Sprite ringSprite = EnsurePixelRingSprite();
            Material ringMat = ResolveAdditiveRingMaterial();
            Transform parent = _ctx.Controller != null ? _ctx.Controller.transform : null;

            for (int i = 0; i < ScreamRingCount; i++)
            {
                var go = new GameObject($"DeathScreamRing_{i}");
                if (parent != null)
                {
                    go.transform.SetParent(parent, false);
                }

                go.transform.position = new Vector3(_ringOrigin.x, _ringOrigin.y, 0f);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = ringSprite;
                if (ringMat != null)
                {
                    sr.sharedMaterial = ringMat;
                }

                sr.sortingLayerName = "VFX";
                sr.sortingOrder = 16;
                sr.enabled = false;

                float idxFrac = i / (float)ScreamRingCount;
                Color baseColor = (i & 1) == 0 ? RingPrimaryTint : RingSecondaryTint;
                baseColor.a = 0.55f + 0.40f * (1f - idxFrac);

                _rings[i] = new ScreamRingSlot
                {
                    Go = go,
                    Renderer = sr,
                    SpawnTime = RingStartDelaySeconds + i * RingStaggerSeconds,
                    StartScale = Mathf.Lerp(RingMinScaleUnits, 0.38f, idxFrac),
                    EndScale = Mathf.Lerp(RingMaxScaleUnits, 1.35f, idxFrac),
                    BaseColor = baseColor
                };
            }

            SpawnedRingCount = ScreamRingCount;
        }

        private void StepScreamRings()
        {
            Vector3 origin3 = new Vector3(_ringOrigin.x, _ringOrigin.y, 0f);
            for (int i = 0; i < _rings.Length; i++)
            {
                SpriteRenderer sr = _rings[i].Renderer;
                if (sr == null)
                {
                    continue;
                }

                float localT = _elapsed - _rings[i].SpawnTime;
                if (localT < 0f || localT > RingLifetimeSeconds)
                {
                    sr.enabled = false;
                    continue;
                }

                float norm = Mathf.Clamp01(localT / RingLifetimeSeconds);
                float eased = 1f - (1f - norm) * (1f - norm);
                float scale = Mathf.Lerp(_rings[i].StartScale, _rings[i].EndScale, eased);

                Transform tr = sr.transform;
                tr.position = origin3;
                tr.localScale = new Vector3(scale, scale, 1f);

                Color c = _rings[i].BaseColor;
                c.a *= (1f - norm);
                sr.color = c;
                sr.enabled = c.a > 0.01f;
            }
        }

        private void DestroyRings()
        {
            for (int i = 0; i < _rings.Length; i++)
            {
                GameObject go = _rings[i].Go;
                if (go != null)
                {
                    if (Application.isPlaying)
                    {
                        Object.Destroy(go);
                    }
                    else
                    {
                        Object.DestroyImmediate(go);
                    }
                }

                _rings[i] = default;
            }
        }

        private Material ResolveAdditiveRingMaterial()
        {
            if (_ctx.Data != null && _ctx.Data.Vfx.SoulShardVfx != null &&
                _ctx.Data.Vfx.SoulShardVfx.MaterialOverride != null)
            {
                return _ctx.Data.Vfx.SoulShardVfx.MaterialOverride;
            }

            if (s_additiveRingMaterial != null)
            {
                return s_additiveRingMaterial;
            }

            Shader shader = Shader.Find("DeadCells/EmissiveHdr2D") ?? Shader.Find("Sprites/Default");
            if (shader != null)
            {
                s_additiveRingMaterial = new Material(shader)
                {
                    name = "Runtime_DeathScreamRing_Mat",
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            return s_additiveRingMaterial;
        }

        private static Sprite EnsurePixelRingSprite()
        {
            if (s_pixelRingSprite != null)
            {
                return s_pixelRingSprite;
            }

            int size = PixelRingTextureSize;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "Runtime_DeathScreamPixelRing",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            float center = (size - 1) * 0.5f;
            float outerR = size * 0.48f;
            float innerR = outerR - 2.0f;
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    if (dist <= outerR && dist >= innerR)
                    {
                        pixels[y * size + x] = new Color32(255, 255, 255, 255);
                    }
                    else
                    {
                        pixels[y * size + x] = new Color32(0, 0, 0, 0);
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);

            s_pixelRingSprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                pixelsPerUnit: 32f);
            s_pixelRingSprite.name = "Runtime_DeathScreamPixelRingSprite";
            s_pixelRingSprite.hideFlags = HideFlags.HideAndDontSave;
            return s_pixelRingSprite;
        }
    }
}
