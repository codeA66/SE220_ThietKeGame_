using System.Collections;
using DeadCells.Combat;
using DeadCells.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace DeadCells.HUD
{
    public sealed class ScrollPickupPresentation : MonoBehaviour
    {
        // Times are relative to the start of the pickup sequence, sampled from the reference.
        private const float BreakAt = 0.36f;
        private const float BurstAt = 1.01f;
        private const float RevealDuration = 1.93f;
        private const int BlurDownsampleFactor = 4;
        private const int HorizontalBlurPassIndex = 1;

        [SerializeField] private SpriteRenderer _playerSprite;
        [SerializeField] private SpriteRenderer _pose;
        [SerializeField] private Sprite[] _carryFrames;
        [SerializeField] private SpriteRenderer _scroll;
        [SerializeField] private SpriteRenderer _halo;
        [SerializeField] private SpriteRenderer[] _rays;
        [SerializeField] private SpriteRenderer[] _stars;
        [SerializeField] private Light2D _light;
        [SerializeField] private Canvas _gameplayHud;
        [SerializeField] private GameObject _statsStrip;
        [SerializeField] private RectTransform[] _bars;
        [SerializeField] private RawImage _blur;
        [SerializeField] private CanvasGroup _toast;
        [SerializeField] private Text _toastText;
        [SerializeField] private Image _toastIcon;
        [SerializeField] private Sprite[] _statIcons;
        [SerializeField] private AudioSource _audio;
        [SerializeField] private AudioClip _glass;
        [SerializeField] private AudioClip _power;

        private PowerScrollPickup _pickup;
        private Texture _snapshot;
        private bool _playerWasVisible;
        private bool _hudWasVisible;
        private bool _stripWasVisible;
        private float _toastUntil;

        /// <summary>
        /// Active Carry pose renderer during scroll pickup reveal, or null when idle.
        /// Used alongside <see cref="PlayerFlameHead.SetExternalPoseOverride"/> so the Beheaded
        /// flame-head stays attached and mirrors <c>_pose.flipX</c> across <c>Carry_00..11</c>.
        /// </summary>
        public SpriteRenderer ActivePoseRenderer => (_pose != null && _pose.enabled) ? _pose : null;

        public IEnumerator Play(PowerScrollPickup pickup)
        {
            _pickup = pickup;
            Vector3 origin = pickup.IconPosition;
            _playerWasVisible = _playerSprite.enabled;
            _hudWasVisible = _gameplayHud.enabled;
            _stripWasVisible = _statsStrip.activeSelf;
            _gameplayHud.enabled = false;
            _statsStrip.SetActive(false);
            _pose.transform.SetPositionAndRotation(_playerSprite.transform.position, _playerSprite.transform.rotation);
            _pose.flipX = _playerSprite.flipX;
            _pose.transform.localScale = _playerSprite.transform.lossyScale;
            var properties = new MaterialPropertyBlock();
            _playerSprite.GetPropertyBlock(properties);
            _pose.SetPropertyBlock(properties);

            bool broken = false;
            bool burst = false;
            for (float elapsed = 0f; elapsed < RevealDuration; elapsed += Time.unscaledDeltaTime)
            {
                SetBars(Mathf.InverseLerp(0f, 0.17f, elapsed) *
                    (1f - Mathf.InverseLerp(RevealDuration - 0.20f, RevealDuration, elapsed)));
                if (elapsed >= BreakAt && !broken)
                {
                    broken = true;
                    pickup.Reveal(true);
                    _audio.PlayOneShot(_glass, 0.82f);
                    _playerSprite.enabled = false;
                    _pose.enabled = true;
                    PlayerFlameHead.SetExternalPoseOverride(_pose);
                    _scroll.enabled = true;
                }
                if (elapsed >= BurstAt && !burst)
                {
                    burst = true;
                    _audio.PlayOneShot(_power, 0.78f);
                }
                if (broken)
                {
                    RenderReveal(elapsed, origin);
                    if (TryConsumeSkipInput(out bool usedCancel))
                    {
                        if (usedCancel)
                            InputPromptGlyphProvider.ConsumeUiCancelFrame();
                        if (!burst && _audio != null && _power != null)
                        {
                            burst = true;
                            _audio.PlayOneShot(_power, 0.78f);
                        }
                        RenderReveal(RevealDuration, origin);
                        break;
                    }
                }
                yield return null;
            }

            SetBars(0f);
            ReleaseBlurredFrame();
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                yield return new WaitForEndOfFrame();
                CaptureBlurredFrame();
            }
            if (_blur != null)
            {
                _blur.texture = _snapshot;
                _blur.enabled = _snapshot != null;
            }
            RestoreHud();
        }

        public void Finish(bool completed)
        {
            if (_pickup != null)
            {
                if (!completed)
                    _pickup.Reveal(false);
                _pickup = null;
                if (_playerSprite != null)
                    _playerSprite.enabled = _playerWasVisible;
                RestoreHud();
            }

            SetBars(0f);
            PlayerFlameHead.ClearExternalPoseOverride(_pose);
            Hide(_pose);
            Hide(_scroll);
            Hide(_halo);
            if (_light != null)
                _light.enabled = false;
            foreach (var ray in _rays)
                Hide(ray);
            foreach (var star in _stars)
                Hide(star);
            if (_blur != null)
            {
                _blur.enabled = false;
                _blur.texture = null;
            }
            ReleaseBlurredFrame();
        }

        private void OnDisable()
        {
            PlayerFlameHead.ClearExternalPoseOverride(_pose);
        }

        private void OnDestroy()
        {
            PlayerFlameHead.ClearExternalPoseOverride(_pose);
            if (_blur != null)
                _blur.texture = null;
            ReleaseBlurredFrame();
        }

        private void CaptureBlurredFrame()
        {
            Camera cam = Camera.main;
            if (cam == null)
                return;

            int width = Mathf.Max(1, Screen.width / BlurDownsampleFactor);
            int height = Mathf.Max(1, Screen.height / BlurDownsampleFactor);

            RenderTexture captureRt = RenderTexture.GetTemporary(width, height, 16, RenderTextureFormat.ARGB32);
            captureRt.filterMode = FilterMode.Bilinear;
            captureRt.wrapMode = TextureWrapMode.Clamp;

            RenderTexture prevTarget = cam.targetTexture;
            try
            {
                cam.targetTexture = captureRt;
                cam.Render();
            }
            finally
            {
                cam.targetTexture = prevTarget;
            }

            var blurredRt = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
            {
                name = "ScrollFocusBlur_Downsampled",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            blurredRt.Create();

            Material blurMaterial = _blur != null ? _blur.material : null;
            if (blurMaterial != null && blurMaterial.passCount > HorizontalBlurPassIndex)
            {
                // Pass 1 performs the horizontal 5-tap separable Gaussian pass; RawImage renders Pass 0 (vertical + tint).
                Graphics.Blit(captureRt, blurredRt, blurMaterial, HorizontalBlurPassIndex);
            }
            else
            {
                Graphics.Blit(captureRt, blurredRt);
            }

            _snapshot = blurredRt;
            RenderTexture.ReleaseTemporary(captureRt);
        }

        private void ReleaseBlurredFrame()
        {
            if (_snapshot == null)
                return;

            if (_snapshot is RenderTexture rt && rt.IsCreated())
                rt.Release();

            if (Application.isPlaying)
                Destroy(_snapshot);
            else
                DestroyImmediate(_snapshot);
            _snapshot = null;
        }

        public void Confirm(CombatStat stat)
        {
            if (_toastText != null)
            {
                Font displayFont = GothicUiChrome.ResolveDisplayFont();
                if (displayFont != null)
                    _toastText.font = displayFont;
                _toastText.text = stat switch
                {
                    CombatStat.Brutality => "Tàn Bạo đã tăng!",
                    CombatStat.Tactics => "Chiến Thuật đã tăng!",
                    CombatStat.Survival => "Sinh Tồn đã tăng!",
                    _ => $"{stat} đã tăng!"
                };
                _toastText.color = stat switch
                {
                    CombatStat.Brutality => GothicUiChrome.Brutality,
                    CombatStat.Tactics => GothicUiChrome.Tactics,
                    _ => GothicUiChrome.Survival
                };
            }
            if (_toastIcon != null && _statIcons != null)
            {
                int iconIndex = (int)stat - 1;
                if (iconIndex >= 0 && iconIndex < _statIcons.Length)
                    _toastIcon.sprite = _statIcons[iconIndex];
            }
            _toastUntil = Time.unscaledTime + 1.25f;
            if (_toast != null)
                _toast.alpha = 1f;
        }

        private static bool TryConsumeSkipInput(out bool usedCancel)
        {
            usedCancel = false;
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    usedCancel = true;
                    return true;
                }
                if (kb.spaceKey.wasPressedThisFrame ||
                    kb.enterKey.wasPressedThisFrame ||
                    kb.numpadEnterKey.wasPressedThisFrame)
                {
                    return true;
                }
            }

            Gamepad gp = Gamepad.current;
            if (gp != null)
            {
                if (gp.buttonEast.wasPressedThisFrame)
                {
                    usedCancel = true;
                    return true;
                }
                if (gp.buttonSouth.wasPressedThisFrame)
                    return true;
            }

            return false;
        }

        private void Update() =>
            _toast.alpha = Mathf.Clamp01((_toastUntil - Time.unscaledTime) / 0.28f);

        private void RenderReveal(float elapsed, Vector3 origin)
        {
            int index = Mathf.Min((int)((elapsed - BreakAt) * 20f), _carryFrames.Length - 1);
            _pose.sprite = _carryFrames[index];
            float lift = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(BreakAt, BurstAt, elapsed));
            var hand = _pose.transform.position + new Vector3(_pose.flipX ? -0.05f : 0.05f, 2.13f, 0f);
            _scroll.transform.position = Vector3.Lerp(origin, hand, lift);
            float flare = Mathf.InverseLerp(BurstAt - 0.1f, BurstAt + 0.05f, elapsed) *
                Mathf.Lerp(1f, 0.28f, Mathf.InverseLerp(BurstAt + 0.05f, RevealDuration, elapsed));
            _halo.enabled = _light.enabled = flare > 0f;
            _halo.transform.position = _light.transform.position = hand;
            _halo.transform.localScale = Vector3.one * (0.22f + flare * 0.50f);
            _halo.color = new Color(0.45f, 0.77f, 1f, flare * 0.85f);
            _light.intensity = flare * 1.25f;
            for (int i = 0; i < _rays.Length; i++)
            {
                var ray = _rays[i];
                ray.enabled = flare > 0f;
                ray.transform.position = hand;
                ray.transform.rotation = Quaternion.Euler(0f, 0f, i * 36f + 8f);
                ray.transform.localScale = new Vector3(0.5f + flare * (1.18f - i * 0.11f), 0.17f, 1f);
                ray.color = new Color(0.70f, 0.89f, 1f, flare * 0.92f);
            }

            for (int i = 0; i < _stars.Length; i++)
            {
                var star = _stars[i];
                float speed = 1.15f + (i % 3) * 0.4f;
                float travel = Mathf.Repeat((elapsed - BreakAt) * speed + i * 0.083f, 1f);
                float angle = i * 2.4f;
                Vector3 velocity = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                star.enabled = true;
                star.transform.position = Vector3.Lerp(origin, hand, lift * 0.85f) + velocity * (0.18f + travel * 1.1f);
                star.color = new Color(0.85f, 0.96f, 1f, (1f - travel) * 0.8f);
            }
        }

        private void RestoreHud()
        {
            if (_gameplayHud != null)
                _gameplayHud.enabled = _hudWasVisible;
            if (_statsStrip != null)
                _statsStrip.SetActive(_stripWasVisible);
        }

        private static void Hide(SpriteRenderer sprite)
        {
            if (sprite != null)
                sprite.enabled = false;
        }

        private void SetBars(float amount)
        {
            foreach (var bar in _bars)
                if (bar != null)
                    bar.sizeDelta = new Vector2(0f, amount * 56f);
        }
    }
}
