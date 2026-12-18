using System;
using System.Collections;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadCells.MainMenu
{
    /// <summary>
    /// Bellwell Dead Cells-authentic title screen over the live 24-PPU gothic prison sanctuary:
    /// layered dark dungeon scrim &amp; torchlight glow, animated Dead Cells flame aura &amp; rising ember sparks,
    /// crimson/gold BELLWELL title crest, sleek translucent Dead Cells left menu rail with beveled
    /// selection highlight bar &amp; pulsing chevron synced 1:1 across mouse hover + keyboard/gamepad,
    /// docked Audio Settings side-pane, and unbroken MenuFocusGuard navigation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MainMenu : MonoBehaviour
    {
        public const string CanonicalTitle = "BELLWELL";
        public const string SubtitleText = "NGỤC GIẾNG CHUÔNG";
        public const string BuildTagText = "Bellwell · SE220 Studio Build";

        private const float LeftEditorialInsetPx = 118f;
        private const float RailItemWidthPx = 396f;
        private const float RailItemHeightPx = 60f;
        private const float RailItemGapPx = 10f;
        private const float FooterBottomInsetPx = 40f;
        private const float FooterHorizontalMarginPx = 68f;
        private const float SettingsDockOffsetX = 328f;
        private const float FadeInDurationSeconds = 0.35f;
        private const float FadeOutDurationSeconds = 0.20f;
        private const int EmberMoteCount = 36;
        private const float FlameAnimFps = 10f;

        private static readonly Color ScrimBase = new Color32(8, 11, 18, 255);
        private static readonly Color WarmEmberGold = new Color32(255, 208, 116, 255);
        private static readonly Color WarmEmberAmber = new Color32(236, 128, 46, 255);
        private static readonly Color WarmEmberCrimson = new Color32(217, 59, 59, 255);
        private static readonly Color RailIdleTextColor = new Color32(204, 196, 184, 255);
        private static readonly Color RailDangerIdleTextColor = new Color32(226, 152, 152, 255);

        [SerializeField] private string _gameScene = "NhaGiamGiengChuong";
        [SerializeField] private string _title = CanonicalTitle;

        private struct EmberMote
        {
            public RectTransform Rect;
            public Image Image;
            public Vector2 BaseNormalizedPos;
            public float SpeedY;
            public float DriftAmpX;
            public float DriftFreq;
            public float Phase;
            public float BaseAlpha;
            public float PulseFreq;
            public float OffsetY;
        }

        private bool _loading;
        private bool _isSettingsOpen;
        private bool _uiBuilt;
        private string _resolvedTitle;

        private CanvasGroup _rootCanvasGroup;
        private CanvasGroup _fadeOverlayGroup;
        private MenuFocusGuard _focusGuard;

        private Button _playButton;
        private Button _settingsButton;
        private Button _quitButton;
        private Button _settingsCloseButton;
        private Text _settingsCloseLabel;
        private Text _footerHintsText;

        private GameObject _settingsHost;
        private AudioSettingsPanelHandle _audioSettingsHandle;

        private Texture2D _horizontalScrimTexture;
        private Texture2D _verticalVignetteTexture;
        private Texture2D _fallbackBackdropTexture;
        private Texture2D _torchGlowTexture;
        private Sprite _torchGlowSprite;
        private Texture2D _railHighlightGradientTexture;
        private Sprite _railHighlightFallbackSprite;

        private EmberMote[] _emberMotes;
        private Image _torchGlowImage;
        private Image _titleFlameAuraImage;
        private Image _sanctuaryTorchImage;
        private Sprite[] _titleFireFrames;
        private Sprite[] _sanctuaryTorchFrames;
        private float _flameAnimTime;
        private float _fadeInElapsed;
        private bool _isFadingIn;

        public string DisplayTitle => string.IsNullOrEmpty(_resolvedTitle) ? ResolveDisplayTitle() : _resolvedTitle;
        public Button PlayButton => _playButton;
        public Button SettingsButton => _settingsButton;
        public Button QuitButton => _quitButton;
        public bool IsSettingsOpen => _isSettingsOpen;

        private void Awake()
        {
            _resolvedTitle = ResolveDisplayTitle();
        }

        private void Start()
        {
            Time.timeScale = 1f;
            _resolvedTitle = ResolveDisplayTitle();
            InputPromptGlyphProvider.EnsureListening();
            InputPromptGlyphProvider.DeviceChanged += HandleInputDeviceChanged;

            BuildUi();
            RefreshDynamicPromptLabels();

            if (Application.isPlaying && _rootCanvasGroup != null)
            {
                _rootCanvasGroup.alpha = 0f;
                _isFadingIn = true;
                _fadeInElapsed = 0f;
            }
        }

        private void Update()
        {
            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.1f);

            if (_isFadingIn && _rootCanvasGroup != null)
            {
                _fadeInElapsed += dt;
                float t = FadeInDurationSeconds > 0f ? Mathf.Clamp01(_fadeInElapsed / FadeInDurationSeconds) : 1f;
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                _rootCanvasGroup.alpha = eased;
                if (t >= 1f)
                    _isFadingIn = false;
            }

            TickEmberMotes(dt);
            TickTitleVfx(dt);

            if (_isSettingsOpen && !_loading && InputPromptGlyphProvider.WasCancelPressedThisFrame())
            {
                InputPromptGlyphProvider.ConsumeUiCancelFrame();
                ToggleSettings(false);
            }
        }

        private void OnDestroy()
        {
            InputPromptGlyphProvider.DeviceChanged -= HandleInputDeviceChanged;

            DestroyOwnedObject(ref _horizontalScrimTexture);
            DestroyOwnedObject(ref _verticalVignetteTexture);
            DestroyOwnedObject(ref _fallbackBackdropTexture);
            DestroyOwnedObject(ref _torchGlowSprite);
            DestroyOwnedObject(ref _torchGlowTexture);
            DestroyOwnedObject(ref _railHighlightFallbackSprite);
            DestroyOwnedObject(ref _railHighlightGradientTexture);
        }

        public void ToggleSettings(bool open)
        {
            SetSettingsOpen(open, playSfx: true);
        }

        private void SetSettingsOpen(bool open, bool playSfx)
        {
            if (!_uiBuilt || _settingsHost == null || _loading)
                return;

            bool changed = _isSettingsOpen != open;
            _isSettingsOpen = open;
            _settingsHost.SetActive(open);

            if (open)
            {
                _audioSettingsHandle?.SyncFromService();
                Selectable initial = _audioSettingsHandle != null ? _audioSettingsHandle.FirstSelectable : _settingsCloseButton;
                if (_focusGuard != null && initial != null)
                {
                    _focusGuard.SetDefaultSelection(initial);
                    SelectControl(initial);
                }
                else
                {
                    SelectControl(initial);
                }

                if (changed && playSfx)
                    CombatAudioHub.Play(SfxId.UiConfirm);
            }
            else
            {
                Selectable returnTarget = _settingsButton != null ? _settingsButton : _playButton;
                if (_focusGuard != null && returnTarget != null)
                {
                    _focusGuard.SetDefaultSelection(returnTarget);
                    SelectControl(returnTarget);
                }
                else
                {
                    SelectControl(returnTarget);
                }

                if (changed && playSfx)
                    CombatAudioHub.Play(SfxId.UiCancel);
            }

            RefreshDynamicPromptLabels();
        }

        private string ResolveDisplayTitle()
        {
            if (string.IsNullOrWhiteSpace(_title) ||
                string.Equals(_title.Trim(), "DEAD CELLS", StringComparison.OrdinalIgnoreCase))
            {
                return CanonicalTitle;
            }

            return _title.Trim();
        }

        private void Play()
        {
            if (_loading)
                return;

            if (!Application.CanStreamedLevelBeLoaded(_gameScene))
            {
                GameDebug.LogError($"Add scene '{_gameScene}' to the build settings before pressing Play.", LogTopic.UI);
                return;
            }

            _loading = true;
            if (_isSettingsOpen && _settingsHost != null)
            {
                _isSettingsOpen = false;
                _settingsHost.SetActive(false);
            }

            SetMenuButtonsInteractable(false);

            if (Application.isPlaying && isActiveAndEnabled && _fadeOverlayGroup != null)
            {
                StartCoroutine(FadeOutAndLoadGameScene());
            }
            else
            {
                SceneManager.LoadSceneAsync(_gameScene, LoadSceneMode.Single);
            }
        }

        private IEnumerator FadeOutAndLoadGameScene()
        {
            _fadeOverlayGroup.blocksRaycasts = true;
            float elapsed = 0f;
            while (elapsed < FadeOutDurationSeconds)
            {
                elapsed += Mathf.Max(0f, Time.unscaledDeltaTime);
                float t = Mathf.Clamp01(elapsed / FadeOutDurationSeconds);
                _fadeOverlayGroup.alpha = t * t * (3f - 2f * t);
                yield return null;
            }

            _fadeOverlayGroup.alpha = 1f;
            SceneManager.LoadSceneAsync(_gameScene, LoadSceneMode.Single);
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void BuildUi()
        {
            if (_uiBuilt)
                return;
            _uiBuilt = true;

            _titleFireFrames = GothicUiChrome.LoadDeadCellsVfxFrames("dc_fx_fire", 8);
            _sanctuaryTorchFrames = GothicUiChrome.LoadDeadCellsVfxFrames("dc_fx_torch", 6);
            if (_sanctuaryTorchFrames.Length == 0)
                _sanctuaryTorchFrames = GothicUiChrome.LoadDeadCellsVfxFrames("dc_fx_candle", 6);

            _railHighlightGradientTexture = CreateRailHighlightGradientTexture();
            _railHighlightFallbackSprite = Sprite.Create(
                _railHighlightGradientTexture,
                new Rect(0f, 0f, _railHighlightGradientTexture.width, _railHighlightGradientTexture.height),
                new Vector2(0.5f, 0.5f),
                100f);
            _railHighlightFallbackSprite.hideFlags = HideFlags.HideAndDontSave;

            var canvasObject = new GameObject("MenuCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
            canvasObject.transform.SetParent(transform, false);

            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _rootCanvasGroup = canvasObject.GetComponent<CanvasGroup>();
            _rootCanvasGroup.alpha = 1f;

            BuildAtmosphericBackdropLayer(canvasObject.transform);
            BuildLeftEditorialColumn(canvasObject.transform);
            BuildSettingsSidePane(canvasObject.transform);
            BuildFooterBar(canvasObject.transform);
            BuildFadeToBlackOverlay(canvasObject.transform);

            WireMainMenuNavigation();

            _focusGuard = MenuFocusGuard.Attach(canvasObject, _playButton);
            SelectControl(_playButton);
        }

        private void BuildAtmosphericBackdropLayer(Transform parent)
        {
            bool hasLiveSceneBackdrop = HasLiveSceneWorldBackdrop();
            if (!hasLiveSceneBackdrop)
            {
                _fallbackBackdropTexture = CreateProceduralGothicBackdropTexture();
                RawImage fallbackImg = CreateFullScreenRawImage("FallbackAtmosphericBackdrop", parent, _fallbackBackdropTexture);
                fallbackImg.color = Color.white;
            }

            _horizontalScrimTexture = CreateHorizontalGradientScrimTexture();
            CreateFullScreenRawImage("LeftEditorialScrim", parent, _horizontalScrimTexture);

            _verticalVignetteTexture = CreateVerticalVignetteTexture();
            CreateFullScreenRawImage("VerticalVignette", parent, _verticalVignetteTexture);

            // Soft breathing torchlight glow bathing the right sanctuary vault + title edge (<= 0.7 Hz).
            _torchGlowTexture = CreateRadialTorchGlowTexture();
            var glowGo = new GameObject("TorchlightGlowOverlay", typeof(RectTransform), typeof(Image));
            glowGo.transform.SetParent(parent, false);
            var glowRect = (RectTransform)glowGo.transform;
            glowRect.anchorMin = new Vector2(0.55f, 0.30f);
            glowRect.anchorMax = new Vector2(0.98f, 0.92f);
            glowRect.offsetMin = Vector2.zero;
            glowRect.offsetMax = Vector2.zero;
            _torchGlowImage = glowGo.GetComponent<Image>();
            _torchGlowSprite = Sprite.Create(
                _torchGlowTexture,
                new Rect(0f, 0f, _torchGlowTexture.width, _torchGlowTexture.height),
                new Vector2(0.5f, 0.5f),
                100f);
            _torchGlowSprite.hideFlags = HideFlags.HideAndDontSave;
            _torchGlowImage.sprite = _torchGlowSprite;
            _torchGlowImage.color = new Color(1.0f, 0.62f, 0.24f, 0.22f);
            _torchGlowImage.raycastTarget = false;

            // Ambient animated Dead Cells sanctuary torch flame in lower-right foreground if extracted frames exist.
            if (_sanctuaryTorchFrames != null && _sanctuaryTorchFrames.Length > 0)
            {
                var torchGo = new GameObject("SanctuaryTorchVfx", typeof(RectTransform), typeof(Image));
                torchGo.transform.SetParent(parent, false);
                var torchRect = (RectTransform)torchGo.transform;
                torchRect.anchorMin = new Vector2(1f, 0f);
                torchRect.anchorMax = new Vector2(1f, 0f);
                torchRect.pivot = new Vector2(1f, 0f);
                torchRect.anchoredPosition = new Vector2(-118f, 118f);
                torchRect.sizeDelta = new Vector2(138f, 138f);
                _sanctuaryTorchImage = torchGo.GetComponent<Image>();
                _sanctuaryTorchImage.sprite = _sanctuaryTorchFrames[0];
                _sanctuaryTorchImage.preserveAspect = true;
                _sanctuaryTorchImage.color = new Color(1f, 0.88f, 0.72f, 0.72f);
                _sanctuaryTorchImage.raycastTarget = false;
            }

            BuildEmberMotes(parent);
        }

        private static bool HasLiveSceneWorldBackdrop()
        {
            return FindAnyObjectByType<SpriteRenderer>(FindObjectsInactive.Exclude) != null;
        }

        private void BuildEmberMotes(Transform parent)
        {
            var container = new GameObject("EmberMotes", typeof(RectTransform));
            container.transform.SetParent(parent, false);
            Stretch((RectTransform)container.transform);

            Sprite emberSprite = GothicUiChrome.LoadDeadCellsSprite("dc_title_ember");
            _emberMotes = new EmberMote[EmberMoteCount];
            var rng = new System.Random(22019);

            for (int i = 0; i < EmberMoteCount; i++)
            {
                var moteGo = new GameObject($"Ember_{i:00}", typeof(RectTransform), typeof(Image));
                moteGo.transform.SetParent(container.transform, false);

                var rect = (RectTransform)moteGo.transform;
                float nx = 0.04f + (float)rng.NextDouble() * 0.92f;
                float ny = (float)rng.NextDouble();
                rect.anchorMin = rect.anchorMax = new Vector2(nx, ny);
                rect.pivot = new Vector2(0.5f, 0.5f);

                bool isHeroSpark = i % 4 == 0;
                float size = emberSprite != null
                    ? (isHeroSpark ? 10f + (float)rng.NextDouble() * 7f : 6f + (float)rng.NextDouble() * 5f)
                    : (isHeroSpark ? 4.5f + (float)rng.NextDouble() * 3.5f : 2.5f + (float)rng.NextDouble() * 2.5f);
                rect.sizeDelta = new Vector2(size, size);

                var img = moteGo.GetComponent<Image>();
                if (emberSprite != null)
                {
                    img.sprite = emberSprite;
                    img.preserveAspect = true;
                }

                float roll = (float)rng.NextDouble();
                Color tint = roll < 0.25f
                    ? Color.Lerp(WarmEmberCrimson, WarmEmberAmber, (float)rng.NextDouble())
                    : Color.Lerp(WarmEmberAmber, WarmEmberGold, (float)rng.NextDouble());
                float baseAlpha = isHeroSpark
                    ? 0.34f + (float)rng.NextDouble() * 0.38f
                    : 0.18f + (float)rng.NextDouble() * 0.30f;
                tint.a = baseAlpha;
                img.color = tint;
                img.raycastTarget = false;

                _emberMotes[i] = new EmberMote
                {
                    Rect = rect,
                    Image = img,
                    BaseNormalizedPos = new Vector2(nx, ny),
                    SpeedY = 22f + (float)rng.NextDouble() * 44f,
                    DriftAmpX = 10f + (float)rng.NextDouble() * 28f,
                    DriftFreq = 0.40f + (float)rng.NextDouble() * 0.72f,
                    Phase = (float)rng.NextDouble() * Mathf.PI * 2f,
                    BaseAlpha = baseAlpha,
                    // Strictly <= 1.2 Hz smooth breathing (< 3 Hz WCAG photosensitivity ceiling).
                    PulseFreq = 0.45f + (float)rng.NextDouble() * 0.70f,
                    OffsetY = 0f
                };
            }
        }

        private void TickEmberMotes(float dt)
        {
            if (_emberMotes == null || dt <= 0f)
                return;

            float time = Time.unscaledTime;
            for (int i = 0; i < _emberMotes.Length; i++)
            {
                EmberMote mote = _emberMotes[i];
                if (mote.Rect == null || mote.Image == null)
                    continue;

                mote.OffsetY += mote.SpeedY * dt;
                float baseY = mote.BaseNormalizedPos.y * 1080f + mote.OffsetY;
                if (baseY > 1130f)
                    mote.OffsetY -= 1180f;

                float xOffset = Mathf.Sin(time * mote.DriftFreq + mote.Phase) * mote.DriftAmpX;
                mote.Rect.anchoredPosition = new Vector2(xOffset, mote.OffsetY);

                float breathe = 0.62f + 0.38f * Mathf.Sin(time * Mathf.PI * 2f * mote.PulseFreq + mote.Phase);
                Color c = mote.Image.color;
                c.a = mote.BaseAlpha * breathe;
                mote.Image.color = c;

                _emberMotes[i] = mote;
            }
        }

        private void TickTitleVfx(float dt)
        {
            float time = Time.unscaledTime;
            _flameAnimTime += dt;

            if (_torchGlowImage != null)
            {
                float torchPulse = 0.78f + 0.22f * Mathf.Sin(time * 2.4f) * Mathf.Cos(time * 1.1f);
                _torchGlowImage.color = new Color(1.0f, 0.58f, 0.22f, 0.20f * torchPulse);
            }

            if (_titleFlameAuraImage != null)
            {
                if (_titleFireFrames != null && _titleFireFrames.Length > 0)
                {
                    int frameIndex = Mathf.FloorToInt(_flameAnimTime * FlameAnimFps) % _titleFireFrames.Length;
                    _titleFlameAuraImage.sprite = _titleFireFrames[frameIndex];
                }

                float auraPulse = 0.80f + 0.20f * Mathf.Sin(time * 3.1f);
                _titleFlameAuraImage.color = new Color(0.95f, 0.32f, 0.18f, 0.42f * auraPulse);
            }

            if (_sanctuaryTorchImage != null && _sanctuaryTorchFrames != null && _sanctuaryTorchFrames.Length > 0)
            {
                int frameIndex = Mathf.FloorToInt(_flameAnimTime * (FlameAnimFps * 0.9f)) % _sanctuaryTorchFrames.Length;
                _sanctuaryTorchImage.sprite = _sanctuaryTorchFrames[frameIndex];
            }
        }

        private void BuildLeftEditorialColumn(Transform parent)
        {
            var stackGo = new GameObject("LeftEditorialStack", typeof(RectTransform));
            stackGo.transform.SetParent(parent, false);

            var stackRect = (RectTransform)stackGo.transform;
            stackRect.anchorMin = new Vector2(0f, 0.5f);
            stackRect.anchorMax = new Vector2(0f, 0.5f);
            stackRect.pivot = new Vector2(0f, 0.5f);
            stackRect.anchoredPosition = new Vector2(LeftEditorialInsetPx, 36f);
            stackRect.sizeDelta = new Vector2(680f, 580f);

            // Subtle crimson-gold Dead Cells animated flame aura glowing behind the BELLWELL emblem & title
            var auraGo = new GameObject("TitleFlameAura", typeof(RectTransform), typeof(Image));
            auraGo.transform.SetParent(stackRect, false);
            PlaceTopLeft((RectTransform)auraGo.transform, new Vector2(-38f, 24f), new Vector2(180f, 168f));
            _titleFlameAuraImage = auraGo.GetComponent<Image>();
            if (_titleFireFrames != null && _titleFireFrames.Length > 0)
            {
                _titleFlameAuraImage.sprite = _titleFireFrames[0];
                _titleFlameAuraImage.preserveAspect = true;
            }
            else if (_torchGlowImage != null)
            {
                _titleFlameAuraImage.sprite = _torchGlowImage.sprite;
            }
            _titleFlameAuraImage.color = new Color(0.95f, 0.32f, 0.18f, 0.38f);
            _titleFlameAuraImage.raycastTarget = false;

            // Crimson & gold gothic crest badge accenting the BELLWELL title lockup
            BuildTitleEmblemCrest(stackRect);

            // Display Title: BELLWELL (98pt Display serif, DeadCellsGold #F0C65A, deep dark shadow)
            Text title = CreateText(
                "Title",
                stackRect,
                DisplayTitle,
                GothicUiChrome.ResolveDisplayFont(),
                98,
                FontStyle.Bold,
                TextAnchor.MiddleLeft,
                GothicUiChrome.DeadCellsGold,
                lineSpacing: 1.05f);
            PlaceTopLeft(title.rectTransform, new Vector2(0f, -14f), new Vector2(660f, 118f));
            AddDropShadow(title.gameObject, new Vector2(3.5f, -6.5f), 0.96f);

            // Subtitle: NGỤC GIẾNG CHUÔNG (25pt Body serif, crisp Bone with crimson accent pip)
            Text subtitle = CreateText(
                "Subtitle",
                stackRect,
                SubtitleText,
                GothicUiChrome.ResolveBodyFont(),
                25,
                FontStyle.Bold,
                TextAnchor.MiddleLeft,
                GothicUiChrome.Bone,
                lineSpacing: 1.2f);
            PlaceTopLeft(subtitle.rectTransform, new Vector2(40f, -132f), new Vector2(560f, 38f));
            AddDropShadow(subtitle.gameObject, new Vector2(1.5f, -2.5f), 0.92f);

            // Ornate Dead Cells crimson-gold hairline divider under the title lockup
            RectTransform divider = GothicUiChrome.CreateHairlineDivider(stackRect, "TitleDivider", 448f, GothicUiChrome.DeadCellsBrutality);
            divider.anchorMin = divider.anchorMax = new Vector2(0f, 1f);
            divider.pivot = new Vector2(0f, 0.5f);
            divider.anchoredPosition = new Vector2(2f, -186f);

            // Sleek borderless/translucent Dead Cells left menu rail (NO boxy SaaS rectangles!)
            float buttonY = -224f;
            float stride = RailItemHeightPx + RailItemGapPx;

            _playButton = CreateDeadCellsRailButton(
                stackRect,
                "PlayButton",
                "BẮT ĐẦU",
                "Khởi hành vào Ngục Giếng Chuông",
                new Vector2(RailItemWidthPx, RailItemHeightPx),
                Play,
                GothicUiChrome.DeadCellsGold,
                isDanger: false);
            PlaceTopLeft((RectTransform)_playButton.transform, new Vector2(0f, buttonY), new Vector2(RailItemWidthPx, RailItemHeightPx));
            buttonY -= stride;

            _settingsButton = CreateDeadCellsRailButton(
                stackRect,
                "SettingsButton",
                "CÀI ĐẶT",
                "Âm lượng & phụ đề trợ năng",
                new Vector2(RailItemWidthPx, RailItemHeightPx),
                () => SetSettingsOpen(!_isSettingsOpen, playSfx: false),
                GothicUiChrome.DeadCellsGold,
                isDanger: false);
            PlaceTopLeft((RectTransform)_settingsButton.transform, new Vector2(0f, buttonY), new Vector2(RailItemWidthPx, RailItemHeightPx));
            buttonY -= stride;

#if !UNITY_WEBGL
            _quitButton = CreateDeadCellsRailButton(
                stackRect,
                "QuitButton",
                "THOÁT GAME",
                null,
                new Vector2(RailItemWidthPx, RailItemHeightPx),
                Quit,
                GothicUiChrome.DeadCellsBrutality,
                isDanger: true);
            PlaceTopLeft((RectTransform)_quitButton.transform, new Vector2(0f, buttonY), new Vector2(RailItemWidthPx, RailItemHeightPx));
#endif
        }

        private void BuildTitleEmblemCrest(RectTransform stackRect)
        {
            var crestGo = new GameObject("TitleCrimsonEmblem", typeof(RectTransform), typeof(Image));
            crestGo.transform.SetParent(stackRect, false);
            PlaceTopLeft((RectTransform)crestGo.transform, new Vector2(4f, -138f), new Vector2(26f, 26f));

            var crestImg = crestGo.GetComponent<Image>();
            Sprite scrollBg = GothicUiChrome.LoadDeadCellsSprite("dc_scroll_up_bg");
            if (scrollBg != null)
            {
                crestImg.sprite = scrollBg;
                crestImg.preserveAspect = true;
                crestImg.color = GothicUiChrome.DeadCellsBrutality;
            }
            else
            {
                crestImg.color = GothicUiChrome.DeadCellsBrutality;
            }
            crestImg.raycastTarget = false;

            Sprite innerFlame = GothicUiChrome.LoadDeadCellsSprite("dc_icon_brutality");
            if (innerFlame != null)
            {
                var sigilGo = new GameObject("EmblemSigil", typeof(RectTransform), typeof(Image));
                sigilGo.transform.SetParent(crestGo.transform, false);
                var sigilRect = (RectTransform)sigilGo.transform;
                sigilRect.anchorMin = Vector2.zero;
                sigilRect.anchorMax = Vector2.one;
                sigilRect.offsetMin = new Vector2(4f, 4f);
                sigilRect.offsetMax = new Vector2(-4f, -4f);
                var sigilImg = sigilGo.GetComponent<Image>();
                sigilImg.sprite = innerFlame;
                sigilImg.preserveAspect = true;
                sigilImg.color = GothicUiChrome.DeadCellsGold;
                sigilImg.raycastTarget = false;
            }
        }

        private Button CreateDeadCellsRailButton(
            Transform parent,
            string name,
            string label,
            string hintCaption,
            Vector2 size,
            UnityEngine.Events.UnityAction onClick,
            Color accentColor,
            bool isDanger)
        {
            var buttonGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            buttonGo.transform.SetParent(parent, false);

            var rect = (RectTransform)buttonGo.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = size;

            // Translucent hover/focus hit area (NO clunky SaaS box border!)
            var hitImage = buttonGo.GetComponent<Image>();
            hitImage.color = Color.white;
            hitImage.raycastTarget = true;

            var button = buttonGo.GetComponent<Button>();
            button.targetGraphic = hitImage;
            button.transition = Selectable.Transition.ColorTint;
            ColorBlock cb = button.colors;
            cb.normalColor = new Color(0.05f, 0.07f, 0.10f, 0.08f);
            cb.highlightedColor = new Color(0.09f, 0.11f, 0.17f, 0.42f);
            cb.selectedColor = new Color(0.09f, 0.11f, 0.17f, 0.42f);
            cb.pressedColor = new Color(0.28f, 0.09f, 0.11f, 0.60f);
            cb.disabledColor = new Color(0.05f, 0.06f, 0.08f, 0.10f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.09f;
            button.colors = cb;

            // Dead Cells TitleScreen.hx `selectLeftRight` beveled selection glow bar behind active item
            var barGo = new GameObject("SelectionHighlightBar", typeof(RectTransform), typeof(Image));
            barGo.transform.SetParent(buttonGo.transform, false);
            var barRect = (RectTransform)barGo.transform;
            Stretch(barRect);
            barRect.offsetMin = new Vector2(-10f, 2f);
            barRect.offsetMax = new Vector2(18f, -2f);
            var barImg = barGo.GetComponent<Image>();
            Sprite dcBar = GothicUiChrome.LoadDeadCellsSelectBarSprite(centered: false) ?? _railHighlightFallbackSprite;
            barImg.sprite = dcBar;
            barImg.type = (dcBar != null && dcBar.border.sqrMagnitude > 0.01f) ? Image.Type.Sliced : Image.Type.Simple;
            barImg.color = new Color(accentColor.r, accentColor.g, accentColor.b, 0.56f);
            barImg.raycastTarget = false;
            barImg.enabled = false;

            // Sharp 4px vertical crimson/gold edge bar on the active rail item
            var edgeGo = new GameObject("SelectionEdgeBar", typeof(RectTransform), typeof(Image));
            edgeGo.transform.SetParent(buttonGo.transform, false);
            var edgeRect = (RectTransform)edgeGo.transform;
            edgeRect.anchorMin = new Vector2(0f, 0.12f);
            edgeRect.anchorMax = new Vector2(0f, 0.88f);
            edgeRect.pivot = new Vector2(0f, 0.5f);
            edgeRect.anchoredPosition = new Vector2(-6f, 0f);
            edgeRect.sizeDelta = new Vector2(4f, 0f);
            var edgeImg = edgeGo.GetComponent<Image>();
            edgeImg.color = accentColor;
            edgeImg.raycastTarget = false;
            edgeImg.enabled = false;

            // Animated pulsing Dead Cells chevron arrow indicator
            var chevGo = new GameObject("SelectionChevron", typeof(RectTransform), typeof(Image));
            chevGo.transform.SetParent(buttonGo.transform, false);
            var chevRect = (RectTransform)chevGo.transform;
            chevRect.anchorMin = new Vector2(0f, 0.5f);
            chevRect.anchorMax = new Vector2(0f, 0.5f);
            chevRect.pivot = new Vector2(0f, 0.5f);
            chevRect.anchoredPosition = new Vector2(10f, 0f);
            chevRect.sizeDelta = new Vector2(14f, 14f);
            var chevImg = chevGo.GetComponent<Image>();
            Sprite chevSpr = GothicUiChrome.LoadDeadCellsChevronSprite();
            if (chevSpr != null)
            {
                chevImg.sprite = chevSpr;
                chevImg.preserveAspect = true;
            }
            chevImg.color = accentColor;
            chevImg.raycastTarget = false;
            chevImg.enabled = false;

            // Primary Menu Label (left-aligned editorial typography)
            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(buttonGo.transform, false);
            var labelRect = (RectTransform)labelGo.transform;
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = new Vector2(1f, 1f);
            labelRect.offsetMin = new Vector2(32f, string.IsNullOrEmpty(hintCaption) ? 2f : 18f);
            labelRect.offsetMax = new Vector2(-12f, -2f);

            var text = labelGo.GetComponent<Text>();
            text.font = GothicUiChrome.ResolveDisplayFont();
            text.text = label ?? string.Empty;
            text.fontSize = 27;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.color = isDanger ? RailDangerIdleTextColor : RailIdleTextColor;
            text.raycastTarget = false;
            AddDropShadow(labelGo, new Vector2(2f, -2.5f), 0.94f);

            // Optional crisp micro-caption visible when the rail item is selected
            Text captionText = null;
            if (!string.IsNullOrEmpty(hintCaption))
            {
                var capGo = new GameObject("RailCaption", typeof(RectTransform), typeof(Text));
                capGo.transform.SetParent(buttonGo.transform, false);
                var capRect = (RectTransform)capGo.transform;
                capRect.anchorMin = new Vector2(0f, 0f);
                capRect.anchorMax = new Vector2(1f, 0f);
                capRect.pivot = new Vector2(0f, 0f);
                capRect.anchoredPosition = new Vector2(34f, 4f);
                capRect.sizeDelta = new Vector2(-40f, 18f);

                captionText = capGo.GetComponent<Text>();
                captionText.font = GothicUiChrome.ResolveBodyFont();
                captionText.text = hintCaption;
                captionText.fontSize = 14;
                captionText.fontStyle = FontStyle.Normal;
                captionText.alignment = TextAnchor.MiddleLeft;
                captionText.color = new Color(0.84f, 0.80f, 0.72f, 0.85f);
                captionText.raycastTarget = false;
                captionText.enabled = false;
            }

            button.onClick.AddListener(() =>
            {
                CombatAudioHub.Play(SfxId.UiConfirm);
                onClick?.Invoke();
            });

            var railItem = buttonGo.AddComponent<DeadCellsRailItem>();
            railItem.Configure(
                button,
                barImg,
                edgeImg,
                chevImg,
                chevRect,
                text,
                labelRect,
                captionText,
                accentColor,
                isDanger ? RailDangerIdleTextColor : RailIdleTextColor,
                string.IsNullOrEmpty(hintCaption) ? 2f : 18f);

            return button;
        }

        private void BuildSettingsSidePane(Transform parent)
        {
            _settingsHost = new GameObject("SettingsSidePane", typeof(RectTransform));
            _settingsHost.transform.SetParent(parent, false);

            var hostRect = (RectTransform)_settingsHost.transform;
            hostRect.anchorMin = hostRect.anchorMax = hostRect.pivot = new Vector2(0.5f, 0.5f);
            hostRect.anchoredPosition = new Vector2(SettingsDockOffsetX, 14f);
            hostRect.sizeDelta = new Vector2(640f, 628f);

            var cancelBridge = _settingsHost.AddComponent<SettingsCancelCatcher>();
            cancelBridge.Initialize(() =>
            {
                if (_isSettingsOpen && !_loading)
                {
                    InputPromptGlyphProvider.ConsumeUiCancelFrame();
                    ToggleSettings(false);
                }
            });

            _audioSettingsHandle = GothicUiChrome.BuildAudioSettingsPane(hostRect, "AudioSettingsPane");
            if (_audioSettingsHandle != null && _audioSettingsHandle.Root != null)
            {
                RectTransform paneRect = _audioSettingsHandle.Root;
                paneRect.anchorMin = Vector2.zero;
                paneRect.anchorMax = Vector2.one;
                paneRect.pivot = new Vector2(0.5f, 0.5f);
                paneRect.offsetMin = Vector2.zero;
                paneRect.offsetMax = Vector2.zero;

                if (paneRect.TryGetComponent(out Image paneBg))
                    paneBg.color = GothicUiChrome.DeadCellsSlatePanel;

                GothicUiChrome.EnsureDeadCellsCornerFlourishes(paneRect, new Color(0.94f, 0.78f, 0.35f, 0.72f), 0.65f);

                // Keep Close button cleanly INSIDE the Settings 9-slice card frame (zero floating overhang).
                Transform content = paneRect.Find("Content");
                if (content is RectTransform contentRect)
                {
                    contentRect.offsetMin = new Vector2(28f, 84f);
                    contentRect.offsetMax = new Vector2(-28f, -20f);
                    if (contentRect.TryGetComponent(out VerticalLayoutGroup vlg))
                        vlg.spacing = 6f;
                }

                _settingsCloseButton = GothicUiChrome.CreateGothicButton(
                    paneRect,
                    "CloseSettingsButton",
                    $"ĐÓNG {InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Cancel)}",
                    new Vector2(260f, 50f),
                    () => SetSettingsOpen(false, playSfx: false),
                    isPrimary: false,
                    isDanger: false,
                    fontSize: 20);

                var closeRect = (RectTransform)_settingsCloseButton.transform;
                closeRect.anchorMin = closeRect.anchorMax = new Vector2(0.5f, 0f);
                closeRect.pivot = new Vector2(0.5f, 0f);
                closeRect.anchoredPosition = new Vector2(0f, 22f);

                _settingsCloseLabel = _settingsCloseButton.GetComponentInChildren<Text>(true);
                _audioSettingsHandle.LinkBottomSelectable(_settingsCloseButton);
            }

            _settingsHost.SetActive(false);
            _isSettingsOpen = false;
        }

        private void BuildFooterBar(Transform parent)
        {
            var footerGo = new GameObject("FooterBar", typeof(RectTransform));
            footerGo.transform.SetParent(parent, false);

            var footerRect = (RectTransform)footerGo.transform;
            footerRect.anchorMin = new Vector2(0f, 0f);
            footerRect.anchorMax = new Vector2(1f, 0f);
            footerRect.pivot = new Vector2(0.5f, 0f);
            footerRect.anchoredPosition = new Vector2(0f, FooterBottomInsetPx);
            footerRect.sizeDelta = new Vector2(-FooterHorizontalMarginPx * 2f, 34f);

            Text buildTag = CreateText(
                "BuildTag",
                footerRect,
                BuildTagText,
                GothicUiChrome.ResolveMonoFont(),
                18,
                FontStyle.Normal,
                TextAnchor.MiddleLeft,
                GothicUiChrome.MutedAsh,
                lineSpacing: 1.2f);
            buildTag.rectTransform.anchorMin = new Vector2(0f, 0f);
            buildTag.rectTransform.anchorMax = new Vector2(0.45f, 1f);
            buildTag.rectTransform.offsetMin = Vector2.zero;
            buildTag.rectTransform.offsetMax = Vector2.zero;
            AddDropShadow(buildTag.gameObject, new Vector2(1f, -1.5f), 0.9f);

            _footerHintsText = CreateText(
                "NavHints",
                footerRect,
                string.Empty,
                GothicUiChrome.ResolveMonoFont(),
                18,
                FontStyle.Normal,
                TextAnchor.MiddleRight,
                GothicUiChrome.Bone,
                lineSpacing: 1.2f);
            _footerHintsText.rectTransform.anchorMin = new Vector2(0.45f, 0f);
            _footerHintsText.rectTransform.anchorMax = new Vector2(1f, 1f);
            _footerHintsText.rectTransform.offsetMin = Vector2.zero;
            _footerHintsText.rectTransform.offsetMax = Vector2.zero;
            AddDropShadow(_footerHintsText.gameObject, new Vector2(1f, -1.5f), 0.9f);
        }

        private void BuildFadeToBlackOverlay(Transform parent)
        {
            var fadeGo = new GameObject("FadeOverlay", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            fadeGo.transform.SetParent(parent, false);
            Stretch((RectTransform)fadeGo.transform);

            var img = fadeGo.GetComponent<Image>();
            img.color = ScrimBase;
            img.raycastTarget = false;

            _fadeOverlayGroup = fadeGo.GetComponent<CanvasGroup>();
            _fadeOverlayGroup.alpha = 0f;
            _fadeOverlayGroup.blocksRaycasts = false;
            _fadeOverlayGroup.interactable = false;
        }

        private void WireMainMenuNavigation()
        {
            Selectable[] ordered = _quitButton != null
                ? new Selectable[] { _playButton, _settingsButton, _quitButton }
                : new Selectable[] { _playButton, _settingsButton };

            for (int i = 0; i < ordered.Length; i++)
            {
                if (ordered[i] == null)
                    continue;

                var nav = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = ordered[(i - 1 + ordered.Length) % ordered.Length],
                    selectOnDown = ordered[(i + 1) % ordered.Length]
                };
                ordered[i].navigation = nav;
            }
        }

        private void HandleInputDeviceChanged(bool _)
        {
            RefreshDynamicPromptLabels();
        }

        private void RefreshDynamicPromptLabels()
        {
            string confirm = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Confirm);
            string cancel = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Cancel);
            string navGlyph = InputPromptGlyphProvider.IsGamepadActive ? "[D-Pad]" : "[W/S · ↑/↓]";

            if (_settingsCloseLabel != null)
                _settingsCloseLabel.text = $"ĐÓNG {cancel}";

            if (_footerHintsText != null)
            {
                _footerHintsText.text = _isSettingsOpen
                    ? $"{navGlyph} Điều chỉnh  ·  {confirm} Xác nhận  ·  {cancel} Đóng cài đặt"
                    : $"{navGlyph} Chọn mục  ·  {confirm} Vào mục";
            }
        }

        private void SetMenuButtonsInteractable(bool interactable)
        {
            if (_playButton != null)
                _playButton.interactable = interactable;
            if (_settingsButton != null)
                _settingsButton.interactable = interactable;
            if (_quitButton != null)
                _quitButton.interactable = interactable;
            if (_settingsCloseButton != null)
                _settingsCloseButton.interactable = interactable;
        }

        private static void SelectControl(Selectable target)
        {
            if (target == null || !target.gameObject.activeInHierarchy || !target.IsInteractable())
                return;

            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(target.gameObject);
            else
                target.Select();
        }

        private static RawImage CreateFullScreenRawImage(string name, Transform parent, Texture2D texture)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform);

            var raw = go.GetComponent<RawImage>();
            raw.texture = texture;
            raw.raycastTarget = false;
            return raw;
        }

        private static Texture2D CreateHorizontalGradientScrimTexture()
        {
            const int width = 256;
            const int height = 4;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "MainMenu_LeftEditorialScrim",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color[width * height];
            for (int x = 0; x < width; x++)
            {
                float u = x / (float)(width - 1);
                // Smooth editorial vignette: 90% deep slate left -> 18% transparent right sanctuary window.
                float curve = Mathf.SmoothStep(0f, 1f, Mathf.Pow(u, 0.80f));
                float alpha = Mathf.Lerp(0.90f, 0.18f, curve);
                var c = new Color(ScrimBase.r, ScrimBase.g, ScrimBase.b, alpha);
                for (int y = 0; y < height; y++)
                    pixels[y * width + x] = c;
            }

            tex.SetPixels(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        private static Texture2D CreateVerticalVignetteTexture()
        {
            const int width = 4;
            const int height = 128;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "MainMenu_VerticalVignette",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = y / (float)(height - 1);
                float bottomFade = Mathf.Clamp01(1f - v / 0.28f);
                float topFade = Mathf.Clamp01((v - 0.76f) / 0.24f);
                float alpha = bottomFade * bottomFade * 0.60f + topFade * topFade * 0.38f;
                var c = new Color(ScrimBase.r, ScrimBase.g, ScrimBase.b, alpha);
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = c;
            }

            tex.SetPixels(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        private static Texture2D CreateRadialTorchGlowTexture()
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "MainMenu_TorchGlow",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float dy = (y / (float)(size - 1) - 0.5f) * 2f;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x / (float)(size - 1) - 0.5f) * 2f;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float falloff = Mathf.Clamp01(1f - dist);
                    falloff = falloff * falloff * (3f - 2f * falloff);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, falloff);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        private static Texture2D CreateRailHighlightGradientTexture()
        {
            const int width = 128;
            const int height = 16;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "MainMenu_RailHighlightGradient",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = y / (float)(height - 1);
                float edgeRim = (y == 0 || y == height - 1) ? 0.55f : 1f;
                float verticalSoft = 0.72f + 0.28f * Mathf.Sin(v * Mathf.PI);
                for (int x = 0; x < width; x++)
                {
                    float u = x / (float)(width - 1);
                    float horiz = Mathf.Pow(1f - u, 1.35f);
                    float alpha = horiz * verticalSoft * edgeRim;
                    pixels[y * width + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        private static Texture2D CreateProceduralGothicBackdropTexture()
        {
            const int width = 256;
            const int height = 128;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "MainMenu_FallbackGothicBackdrop",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            Color deepSlate = new Color32(11, 16, 26, 255);
            Color vaultIndigo = new Color32(24, 38, 56, 255);
            Color crimsonHearth = new Color32(142, 42, 34, 255);
            Color amberGlow = new Color32(178, 108, 42, 255);

            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = y / (float)(height - 1);
                for (int x = 0; x < width; x++)
                {
                    float u = x / (float)(width - 1);
                    Color baseCol = Color.Lerp(deepSlate, vaultIndigo, Mathf.SmoothStep(0f, 1f, v * 0.85f));

                    float dx = (u - 0.70f) * 1.45f;
                    float dy = (v - 0.54f) * 1.15f;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float glow = Mathf.Clamp01(1f - dist);
                    glow = glow * glow * (3f - 2f * glow);

                    Color warmMix = Color.Lerp(crimsonHearth, amberGlow, Mathf.Clamp01(glow * 1.25f));
                    Color final = Color.Lerp(baseCol, warmMix, glow * 0.54f);
                    final.a = 1f;
                    pixels[y * width + x] = final;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        private static Text CreateText(
            string name,
            Transform parent,
            string content,
            Font font,
            int fontSize,
            FontStyle fontStyle,
            TextAnchor alignment,
            Color color,
            float lineSpacing)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);

            var text = go.GetComponent<Text>();
            text.text = content;
            if (font != null)
                text.font = font;
            text.fontSize = fontSize;
            text.fontStyle = fontStyle;
            text.alignment = alignment;
            text.color = color;
            text.lineSpacing = lineSpacing;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private static void AddDropShadow(GameObject go, Vector2 distance, float alpha)
        {
            if (go == null)
                return;

            var shadow = go.GetComponent<Shadow>() ?? go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, alpha);
            shadow.effectDistance = distance;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void PlaceTopLeft(RectTransform rect, Vector2 anchoredPosition, Vector2 size)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
        }

        private static void DestroyOwnedObject<T>(ref T asset) where T : UnityEngine.Object
        {
            if (asset == null)
                return;

            if (Application.isPlaying)
                Destroy(asset);
            else
                DestroyImmediate(asset);
            asset = null;
        }

        /// <summary>
        /// Drives a single Dead Cells left-rail title item: pointer hover syncs EventSystem selection
        /// (preventing dual highlight), and the active item displays the beveled highlight bar, pulsing
        /// chevron arrow, subtle horizontal glide, and micro-caption.
        /// </summary>
        private sealed class DeadCellsRailItem : MonoBehaviour,
            IPointerEnterHandler,
            ISelectHandler,
            IDeselectHandler
        {
            private Button _button;
            private Image _highlightBar;
            private Image _edgeBar;
            private Image _chevron;
            private RectTransform _chevronRect;
            private Text _label;
            private RectTransform _labelRect;
            private Text _caption;
            private Color _accent;
            private Color _idleTextColor;
            private float _labelBottomOffset;
            private bool _selected;
            private float _slideOffset;

            public void Configure(
                Button button,
                Image highlightBar,
                Image edgeBar,
                Image chevron,
                RectTransform chevronRect,
                Text label,
                RectTransform labelRect,
                Text caption,
                Color accent,
                Color idleTextColor,
                float labelBottomOffset)
            {
                _button = button;
                _highlightBar = highlightBar;
                _edgeBar = edgeBar;
                _chevron = chevron;
                _chevronRect = chevronRect;
                _label = label;
                _labelRect = labelRect;
                _caption = caption;
                _accent = accent;
                _idleTextColor = idleTextColor;
                _labelBottomOffset = labelBottomOffset;
                ApplyState(IsSelectedNow());
            }

            public void OnPointerEnter(PointerEventData eventData)
            {
                if (_button == null || !_button.IsInteractable() || !gameObject.activeInHierarchy)
                    return;

                if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != _button.gameObject)
                    EventSystem.current.SetSelectedGameObject(_button.gameObject);
            }

            public void OnSelect(BaseEventData eventData) => ApplyState(true);

            public void OnDeselect(BaseEventData eventData) => ApplyState(false);

            private void OnEnable() => ApplyState(IsSelectedNow());

            private void OnDisable() => ApplyState(false);

            private void Update()
            {
                float targetOffset = _selected ? 10f : 0f;
                if (!Mathf.Approximately(_slideOffset, targetOffset))
                {
                    _slideOffset = Mathf.MoveTowards(_slideOffset, targetOffset, Time.unscaledDeltaTime * 90f);
                    if (_labelRect != null)
                        _labelRect.offsetMin = new Vector2(32f + _slideOffset, _labelBottomOffset);
                }

                if (!_selected)
                    return;

                // Dead Cells TitleScreen.hx:1049 subtle breathing alpha (0.80 +/- 0.20)
                float pulse = 0.80f + 0.20f * Mathf.Cos(Time.unscaledTime * 5.0f);
                if (_highlightBar != null)
                {
                    Color c = _accent;
                    c.a = 0.56f * pulse;
                    _highlightBar.color = c;
                }

                if (_chevronRect != null)
                {
                    float nudge = Mathf.Sin(Time.unscaledTime * 6.0f) * 3.0f;
                    _chevronRect.anchoredPosition = new Vector2(10f + nudge, 0f);
                }
            }

            private bool IsSelectedNow()
            {
                return _button != null &&
                       EventSystem.current != null &&
                       EventSystem.current.currentSelectedGameObject == _button.gameObject;
            }

            private void ApplyState(bool selected)
            {
                _selected = selected;
                if (_highlightBar != null)
                {
                    _highlightBar.enabled = selected;
                    if (selected)
                        _highlightBar.color = new Color(_accent.r, _accent.g, _accent.b, 0.56f);
                }

                if (_edgeBar != null)
                    _edgeBar.enabled = selected;

                if (_chevron != null)
                    _chevron.enabled = selected;

                if (_label != null)
                    _label.color = selected ? GothicUiChrome.BoneBright : _idleTextColor;

                if (_caption != null)
                    _caption.enabled = selected;
            }
        }

        private sealed class SettingsCancelCatcher : MonoBehaviour, ICancelHandler
        {
            private Action _onCancel;

            public void Initialize(Action onCancel) => _onCancel = onCancel;

            public void OnCancel(BaseEventData eventData)
            {
                _onCancel?.Invoke();
                if (eventData != null)
                    eventData.Use();
            }
        }
    }
}
