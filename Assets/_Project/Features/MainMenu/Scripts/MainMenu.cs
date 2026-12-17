using System;
using System.Collections;
using System.Reflection;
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
    /// Bellwell title screen built with Dead Cells editorial left-aligned framing over the live 24-PPU
    /// gothic prison backdrop, shared GothicUiChrome controls, docked Audio Settings side-pane,
    /// dynamic KBM/Gamepad footer prompts, and unbroken MenuFocusGuard navigation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MainMenu : MonoBehaviour
    {
        public const string CanonicalTitle = "BELLWELL";
        public const string SubtitleText = "NGỤC GIẾNG CHUÔNG";
        public const string BuildTagText = "Bellwell · SE220 Studio Build";

        private const float LeftEditorialInsetPx = 128f;
        private const float ButtonWidthPx = 340f;
        private const float ButtonHeightPx = 58f;
        private const float ButtonGapPx = 14f;
        private const float FooterBottomInsetPx = 42f;
        private const float FooterHorizontalMarginPx = 68f;
        private const float SettingsDockOffsetX = 320f;
        private const float FadeInDurationSeconds = 0.35f;
        private const float FadeOutDurationSeconds = 0.20f;
        private const int EmberMoteCount = 24;

        private static readonly Color ScrimBase = new Color32(8, 10, 15, 255);
        private static readonly Color WarmEmberGold = new Color32(255, 204, 122, 255);
        private static readonly Color WarmEmberAmber = new Color32(236, 154, 62, 255);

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

        private EmberMote[] _emberMotes;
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

            if (_isSettingsOpen && !_loading && CancelInputReflector.WasCancelPressedThisFrame())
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

            _emberMotes = new EmberMote[EmberMoteCount];
            var rng = new System.Random(22019);

            for (int i = 0; i < EmberMoteCount; i++)
            {
                var moteGo = new GameObject($"Ember_{i:00}", typeof(RectTransform), typeof(Image));
                moteGo.transform.SetParent(container.transform, false);

                var rect = (RectTransform)moteGo.transform;
                float nx = 0.08f + (float)rng.NextDouble() * 0.88f;
                float ny = (float)rng.NextDouble();
                rect.anchorMin = rect.anchorMax = new Vector2(nx, ny);
                rect.pivot = new Vector2(0.5f, 0.5f);

                float size = 3f + (float)rng.NextDouble() * 3.5f;
                rect.sizeDelta = new Vector2(size, size);

                var img = moteGo.GetComponent<Image>();
                Color tint = Color.Lerp(WarmEmberAmber, WarmEmberGold, (float)rng.NextDouble());
                float baseAlpha = 0.16f + (float)rng.NextDouble() * 0.34f;
                tint.a = baseAlpha;
                img.color = tint;
                img.raycastTarget = false;

                _emberMotes[i] = new EmberMote
                {
                    Rect = rect,
                    Image = img,
                    BaseNormalizedPos = new Vector2(nx, ny),
                    SpeedY = 18f + (float)rng.NextDouble() * 34f,
                    DriftAmpX = 8f + (float)rng.NextDouble() * 22f,
                    DriftFreq = 0.35f + (float)rng.NextDouble() * 0.65f,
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
                if (baseY > 1120f)
                    mote.OffsetY -= 1160f;

                float xOffset = Mathf.Sin(time * mote.DriftFreq + mote.Phase) * mote.DriftAmpX;
                mote.Rect.anchoredPosition = new Vector2(xOffset, mote.OffsetY);

                float breathe = 0.65f + 0.35f * Mathf.Sin(time * Mathf.PI * 2f * mote.PulseFreq + mote.Phase);
                Color c = mote.Image.color;
                c.a = mote.BaseAlpha * breathe;
                mote.Image.color = c;

                _emberMotes[i] = mote;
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
            stackRect.anchoredPosition = new Vector2(LeftEditorialInsetPx, 28f);
            stackRect.sizeDelta = new Vector2(640f, 540f);

            // Display Title: BELLWELL (96pt crimson_pro_bold, BrightGold, crisp dark drop shadow)
            Text title = CreateText(
                "Title",
                stackRect,
                DisplayTitle,
                GothicUiChrome.ResolveDisplayFont(),
                96,
                FontStyle.Bold,
                TextAnchor.MiddleLeft,
                GothicUiChrome.BrightGold,
                lineSpacing: 1.05f);
            PlaceTopLeft(title.rectTransform, new Vector2(0f, -12f), new Vector2(640f, 118f));
            AddDropShadow(title.gameObject, new Vector2(3f, -6f), 0.94f);

            // Subtitle: NGỤC GIẾNG CHUÔNG (26pt crimson_pro_regular, Bone)
            Text subtitle = CreateText(
                "Subtitle",
                stackRect,
                SubtitleText,
                GothicUiChrome.ResolveBodyFont(),
                26,
                FontStyle.Normal,
                TextAnchor.MiddleLeft,
                GothicUiChrome.Bone,
                lineSpacing: 1.2f);
            PlaceTopLeft(subtitle.rectTransform, new Vector2(4f, -126f), new Vector2(560f, 40f));
            AddDropShadow(subtitle.gameObject, new Vector2(1.5f, -2.5f), 0.9f);

            // Hairline Gothic Divider (420px, TarnishedGold)
            RectTransform divider = GothicUiChrome.CreateHairlineDivider(stackRect, "TitleDivider", 420f, GothicUiChrome.TarnishedGold);
            divider.anchorMin = divider.anchorMax = new Vector2(0f, 1f);
            divider.pivot = new Vector2(0f, 0.5f);
            divider.anchoredPosition = new Vector2(2f, -182f);

            // Vertical menu buttons (340x58, 14px gap)
            float buttonY = -222f;
            float stride = ButtonHeightPx + ButtonGapPx;

            _playButton = GothicUiChrome.CreateGothicButton(
                stackRect,
                "PlayButton",
                "BẮT ĐẦU",
                new Vector2(ButtonWidthPx, ButtonHeightPx),
                Play,
                isPrimary: true,
                isDanger: false,
                fontSize: 24);
            PlaceTopLeft((RectTransform)_playButton.transform, new Vector2(0f, buttonY), new Vector2(ButtonWidthPx, ButtonHeightPx));
            buttonY -= stride;

            _settingsButton = GothicUiChrome.CreateGothicButton(
                stackRect,
                "SettingsButton",
                "CÀI ĐẶT",
                new Vector2(ButtonWidthPx, ButtonHeightPx),
                () => SetSettingsOpen(!_isSettingsOpen, playSfx: false),
                isPrimary: false,
                isDanger: false,
                fontSize: 24);
            PlaceTopLeft((RectTransform)_settingsButton.transform, new Vector2(0f, buttonY), new Vector2(ButtonWidthPx, ButtonHeightPx));
            buttonY -= stride;

#if !UNITY_WEBGL
            _quitButton = GothicUiChrome.CreateGothicButton(
                stackRect,
                "QuitButton",
                "THOÁT GAME",
                new Vector2(ButtonWidthPx, ButtonHeightPx),
                Quit,
                isPrimary: false,
                isDanger: true,
                fontSize: 24);
            PlaceTopLeft((RectTransform)_quitButton.transform, new Vector2(0f, buttonY), new Vector2(ButtonWidthPx, ButtonHeightPx));
#endif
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
                paneRect.anchorMin = paneRect.anchorMax = new Vector2(0.5f, 1f);
                paneRect.pivot = new Vector2(0.5f, 1f);
                paneRect.anchoredPosition = Vector2.zero;
            }

            _settingsCloseButton = GothicUiChrome.CreateGothicButton(
                hostRect,
                "CloseSettingsButton",
                $"ĐÓNG {InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Cancel)}",
                new Vector2(260f, 52f),
                () => SetSettingsOpen(false, playSfx: false),
                isPrimary: false,
                isDanger: false,
                fontSize: 21);

            var closeRect = (RectTransform)_settingsCloseButton.transform;
            closeRect.anchorMin = closeRect.anchorMax = new Vector2(0.5f, 0f);
            closeRect.pivot = new Vector2(0.5f, 0f);
            closeRect.anchoredPosition = new Vector2(0f, 4f);

            _settingsCloseLabel = _settingsCloseButton.GetComponentInChildren<Text>(true);
            _audioSettingsHandle?.LinkBottomSelectable(_settingsCloseButton);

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
                // Left-weighted smooth editorial falloff: 88% left -> 22% right.
                float curve = Mathf.SmoothStep(0f, 1f, Mathf.Pow(u, 0.85f));
                float alpha = Mathf.Lerp(0.88f, 0.22f, curve);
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
                float alpha = bottomFade * bottomFade * 0.56f + topFade * topFade * 0.36f;
                var c = new Color(ScrimBase.r, ScrimBase.g, ScrimBase.b, alpha);
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = c;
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

            Color deepSlate = new Color32(13, 21, 33, 255);
            Color vaultIndigo = new Color32(28, 43, 62, 255);
            Color mossMid = new Color32(34, 58, 56, 255);
            Color amberGlow = new Color32(158, 96, 38, 255);

            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = y / (float)(height - 1);
                for (int x = 0; x < width; x++)
                {
                    float u = x / (float)(width - 1);
                    Color baseCol = Color.Lerp(deepSlate, vaultIndigo, Mathf.SmoothStep(0f, 1f, v * 0.85f));
                    baseCol = Color.Lerp(baseCol, mossMid, Mathf.SmoothStep(0.25f, 0.9f, u) * (1f - Mathf.Abs(v - 0.55f)) * 0.45f);

                    // Soft right-side cathedral torch warmth (zero harsh radial oval banding).
                    float dx = (u - 0.72f) * 1.4f;
                    float dy = (v - 0.56f) * 1.15f;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float glow = Mathf.Clamp01(1f - dist);
                    glow = glow * glow * (3f - 2f * glow) * 0.48f;

                    Color final = Color.Lerp(baseCol, amberGlow, glow);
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

        private static class CancelInputReflector
        {
            private static bool s_initialized;
            private static PropertyInfo s_keyboardCurrent;
            private static PropertyInfo s_escapeKey;
            private static PropertyInfo s_gamepadCurrent;
            private static PropertyInfo s_buttonEast;
            private static PropertyInfo s_wasPressedThisFrame;

            public static bool WasCancelPressedThisFrame()
            {
                EnsureInitialized();
                if (s_wasPressedThisFrame == null)
                    return false;

                try
                {
                    if (s_keyboardCurrent != null && s_escapeKey != null)
                    {
                        object keyboard = s_keyboardCurrent.GetValue(null);
                        if (keyboard != null)
                        {
                            object esc = s_escapeKey.GetValue(keyboard);
                            if (esc != null && (bool)s_wasPressedThisFrame.GetValue(esc))
                                return true;
                        }
                    }

                    if (s_gamepadCurrent != null && s_buttonEast != null)
                    {
                        object gamepad = s_gamepadCurrent.GetValue(null);
                        if (gamepad != null)
                        {
                            object east = s_buttonEast.GetValue(gamepad);
                            if (east != null && (bool)s_wasPressedThisFrame.GetValue(east))
                                return true;
                        }
                    }
                }
                catch (Exception)
                {
                    // Safe fallback when InputSystem devices are unavailable in EditMode.
                }

                return false;
            }

            private static void EnsureInitialized()
            {
                if (s_initialized)
                    return;
                s_initialized = true;

                Type keyboardType = Type.GetType("UnityEngine.InputSystem.Keyboard, Unity.InputSystem");
                if (keyboardType != null)
                {
                    s_keyboardCurrent = keyboardType.GetProperty("current", BindingFlags.Public | BindingFlags.Static);
                    s_escapeKey = keyboardType.GetProperty("escapeKey", BindingFlags.Public | BindingFlags.Instance);
                }

                Type gamepadType = Type.GetType("UnityEngine.InputSystem.Gamepad, Unity.InputSystem");
                if (gamepadType != null)
                {
                    s_gamepadCurrent = gamepadType.GetProperty("current", BindingFlags.Public | BindingFlags.Static);
                    s_buttonEast = gamepadType.GetProperty("buttonEast", BindingFlags.Public | BindingFlags.Instance);
                }

                Type buttonControlType = Type.GetType("UnityEngine.InputSystem.Controls.ButtonControl, Unity.InputSystem");
                if (buttonControlType != null)
                {
                    s_wasPressedThisFrame = buttonControlType.GetProperty("wasPressedThisFrame", BindingFlags.Public | BindingFlags.Instance);
                }
            }
        }
    }
}
