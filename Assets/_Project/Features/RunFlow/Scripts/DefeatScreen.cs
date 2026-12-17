using System;
using System.Reflection;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadCells.RunFlow
{
    /// <summary>
    /// End-of-run defeat/victory overlay controller for Stage 2 (Main_Level) and RunSession scenes.
    /// Upgrades legacy flat panels into the unified 920x540 VaultA 9-slice obsidian/gold gothic card
    /// (while leaving bespoke Boss Death SpriteSwap modals untouched), enforces PlayerHUD hiding,
    /// fixes card reveal target lookup, surfaces run telemetry, and wires [R] retry + Main Menu + MenuFocusGuard.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DefeatScreen : MonoBehaviour
    {
        public const string DefeatHeadingText = "Lượt chơi kết thúc";
        public const string DefeatDescriptionText = "Quay lại điểm xuất phát để bắt đầu lượt mới.";
        public const string VictoryHeadingText = "Hoàn thành màn!";
        public const string VictoryDescriptionText = "Bạn đã vượt qua khu giam giữ. Chọn Chơi lại để bắt đầu lượt mới.";

        public const float DefaultRevealFadeDuration = 0.32f;
        public const float DefaultRevealScaleStart = 0.94f;

        private const string MainMenuSceneName = "MainMenu";
        private const int DefeatCanvasSortingOrder = 130;
        private const float CardWidth = 920f;
        private const float CardHeight = 540f;
        private const float LegacyRevealFadeDuration = 0.18f;
        private const float LegacyRevealScaleStart = 0.95f;

        private static readonly Color ScrimColor = new Color32(8, 10, 15, 224);

        [SerializeField] private RunSession _run;
        [SerializeField] private GameObject _panel;
        [SerializeField] private Button _retry;
        [SerializeField] private Text _heading;
        [SerializeField] private Text _description;
        [Tooltip("Seconds after death before the screen appears; long enough to see the scarf get shredded.")]
        [SerializeField, Min(0f)] private float _revealDelay = 2.5f;

        private bool _pendingReveal;
        private float _revealElapsedUnscaled;

        [SerializeField] private string _victoryHeadingOverride;
        [SerializeField] private string _victoryDescriptionOverride;

        [Header("Reveal Presentation")]
        [SerializeField] private bool _hidePlayerHudWhenShown = true;
        [SerializeField] private CanvasGroup _panelCanvasGroup;
        [SerializeField] private RectTransform _animatedCardTransform;
        [SerializeField, Min(0f)] private float _revealFadeDuration = DefaultRevealFadeDuration;
        [SerializeField, Range(0.5f, 1f)] private float _revealScaleStart = DefaultRevealScaleStart;

        private bool _isAnimatingReveal;
        private float _revealAnimElapsed;
        private bool _hidPlayerHud;
        private bool _chromeApplied;
        private bool _isBespokeModal;

        private Image _topDividerImage;
        private Image _bottomDividerImage;
        private Text _killsStatValue;
        private Text _goldStatValue;
        private Text _scrollsStatValue;
        private Button _mainMenuButton;
        private MenuFocusGuard _focusGuard;

        public float RevealDelay => _revealDelay;
        public bool HidePlayerHudWhenShown => _hidePlayerHudWhenShown;
        public bool IsPanelShown => _panel != null && _panel.activeSelf;
        public Button MainMenuButton => _mainMenuButton;
        public event Action RetryRequested;
        public event Action PanelShown;

        private void Awake()
        {
            ApplyGothicChromeIfNeeded();
        }

        private void OnEnable()
        {
            ApplyGothicChromeIfNeeded();

            if (_run != null)
            {
                _run.Defeated += ShowAfterDeath;
                _run.Completed += ShowAfterVictory;
            }
            if (_retry != null)
                _retry.onClick.AddListener(RequestRetry);
            if (_mainMenuButton != null)
                _mainMenuButton.onClick.AddListener(ReturnToMainMenu);

            if (_run != null && _run.IsCompleted)
                ShowAfterVictory();
            else if (_run != null && _run.IsDefeated)
                ShowAfterDeath();
        }

        private void OnDisable()
        {
            if (_run != null)
            {
                _run.Defeated -= ShowAfterDeath;
                _run.Completed -= ShowAfterVictory;
            }
            if (_retry != null)
                _retry.onClick.RemoveListener(RequestRetry);
            if (_mainMenuButton != null)
                _mainMenuButton.onClick.RemoveListener(ReturnToMainMenu);

            _pendingReveal = false;
            _revealElapsedUnscaled = 0f;
            _isAnimatingReveal = false;
            _revealAnimElapsed = 0f;
            RestorePlayerHudIfHidden();
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_pendingReveal)
                TickUnscaled(dt);
            if (_isAnimatingReveal)
                TickRevealAnimation(dt);

            if (Application.isPlaying &&
                IsPanelShown &&
                _retry != null &&
                _retry.interactable &&
                RetryShortcutReflector.WasRetryPressedThisFrame())
            {
                RequestRetry();
            }
        }

        public void TickUnscaled(float unscaledDeltaTime)
        {
            if (!_pendingReveal)
                return;

            _revealElapsedUnscaled += Mathf.Max(0f, unscaledDeltaTime);
            if (_revealElapsedUnscaled < _revealDelay)
                return;

            _pendingReveal = false;
            RevealPanel(DefeatHeadingText, DefeatDescriptionText, isVictory: false);
        }

        public void TickRevealAnimation(float unscaledDeltaTime)
        {
            if (!_isAnimatingReveal)
                return;

            float duration = GetEffectiveRevealDuration();
            _revealAnimElapsed += Mathf.Max(0f, unscaledDeltaTime);
            float t = duration > 0f ? Mathf.Clamp01(_revealAnimElapsed / duration) : 1f;
            float eased = 1f - Mathf.Pow(1f - t, 3f);

            ApplyRevealVisualState(eased);
            if (t >= 1f)
                _isAnimatingReveal = false;
        }

        public void ConfigureVictoryCopy(string headingOverride, string descriptionOverride)
        {
            _victoryHeadingOverride = headingOverride;
            _victoryDescriptionOverride = descriptionOverride;
        }

        public void SetRetryAvailable(bool available)
        {
            if (_retry == null)
                return;

            _retry.interactable = available;
            if (available && _panel != null && _panel.activeInHierarchy)
            {
                _focusGuard?.SetDefaultSelection(_retry);
                if (EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(_retry.gameObject);
                else
                    _retry.Select();
            }
        }

        private void ShowAfterDeath()
        {
            if (_pendingReveal || (_panel != null && _panel.activeSelf))
                return;

            _pendingReveal = true;
            _revealElapsedUnscaled = 0f;
            if (_revealDelay <= 0f)
                TickUnscaled(0f);
        }

        private void ShowAfterVictory()
        {
            _pendingReveal = false;
            _revealElapsedUnscaled = 0f;
            string heading = !string.IsNullOrWhiteSpace(_victoryHeadingOverride)
                ? _victoryHeadingOverride
                : VictoryHeadingText;
            string description = !string.IsNullOrWhiteSpace(_victoryDescriptionOverride)
                ? _victoryDescriptionOverride
                : VictoryDescriptionText;
            RevealPanel(heading, description, isVictory: true);
        }

        private void RevealPanel(string headingText, string descriptionText) =>
            RevealPanel(headingText, descriptionText, isVictory: false);

        private void RevealPanel(string headingText, string descriptionText, bool isVictory)
        {
            ApplyGothicChromeIfNeeded();

            if (_heading != null)
            {
                _heading.text = headingText;
                if (!_isBespokeModal)
                    _heading.color = isVictory ? GothicUiChrome.BrightGold : GothicUiChrome.CrimsonBright;
            }

            if (_description != null)
                _description.text = descriptionText;

            if (!_isBespokeModal)
            {
                Color ruleColor = isVictory ? GothicUiChrome.TarnishedGold : GothicUiChrome.CrimsonBright;
                if (_topDividerImage != null)
                    _topDividerImage.color = ruleColor;
                if (_bottomDividerImage != null)
                    _bottomDividerImage.color = ruleColor;
                RefreshRunSummaryTelemetry();
            }

            if (_panel != null)
                _panel.SetActive(true);

            // Always suppress gameplay PlayerHUD behind the end-of-run modal (even on legacy scenes with _hidePlayerHudWhenShown=0).
            DarkFantasyHud.SetVisible(false);
            _hidPlayerHud = true;

            if (Application.isPlaying)
                CombatAudioHub.Play(SfxId.UiConfirm);

            ResolveRevealAnimationTargets();
            float effectiveDuration = GetEffectiveRevealDuration();
            if (Application.isPlaying && effectiveDuration > 0f)
            {
                _isAnimatingReveal = true;
                _revealAnimElapsed = 0f;
                ApplyRevealVisualState(0f);
            }
            else
            {
                _isAnimatingReveal = false;
                _revealAnimElapsed = effectiveDuration;
                ApplyRevealVisualState(1f);
            }

            if (_panel != null && _retry != null)
                _focusGuard = MenuFocusGuard.Attach(_panel, _retry);

            if (_retry != null && _retry.interactable)
            {
                if (EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(_retry.gameObject);
                else
                    _retry.Select();
            }

            PanelShown?.Invoke();
        }

        private void ApplyGothicChromeIfNeeded()
        {
            if (_chromeApplied || _panel == null)
                return;

            _chromeApplied = true;
            _isBespokeModal = IsBespokeBossDeathModal();
            if (_isBespokeModal)
                return;

            ConfigureParentCanvas(_panel.transform);

            if (_panel.TryGetComponent(out Image backdropImg))
                backdropImg.color = ScrimColor;

            // Locate the scene's card container (Main_Level uses Backdrop/Frame/Card; Stage 1 uses CardBorder/CardFill).
            Transform cardOuter = _panel.transform.Find("Frame")
                ?? _panel.transform.Find("CardBorder")
                ?? _panel.transform.Find("DialogCard");
            if (cardOuter == null)
            {
                // Minimal test fixture panel without card hierarchy: still kill any double-tint on _retry safely.
                if (_retry != null && _retry.targetGraphic != null)
                    GothicUiChrome.ApplyStandardGothicButton(_retry, isPrimary: true, isDanger: false);
                return;
            }

            if (cardOuter is RectTransform outerRect)
                SetCenteredRect(outerRect, new Vector2(CardWidth, CardHeight), Vector2.zero);

            if (cardOuter.TryGetComponent(out Image outerImg))
            {
                outerImg.sprite = null;
                outerImg.color = GothicUiChrome.ObsidianPanel;
                outerImg.raycastTarget = true;
            }

            EnsureNineSliceOverlay(cardOuter, "GothicFrame", Color.white, 2.4f);

            Transform cardInner = cardOuter.Find("Card") ?? cardOuter.Find("CardFill");
            Transform contentParent = cardInner != null ? cardInner : cardOuter;
            if (cardInner is RectTransform innerRect)
            {
                SetCenteredRect(innerRect, new Vector2(CardWidth - 16f, CardHeight - 16f), Vector2.zero);
                if (cardInner.TryGetComponent(out Image innerImg))
                {
                    innerImg.sprite = null;
                    innerImg.color = GothicUiChrome.ObsidianInset;
                    innerImg.raycastTarget = false;
                }
            }

            // Mirrored ornate gothic hairline dividers (GameOver.hx)
            Transform existingTop = contentParent.Find("DividerTop");
            RectTransform topRule = existingTop as RectTransform ??
                GothicUiChrome.CreateHairlineDivider(contentParent, "DividerTop", 720f, GothicUiChrome.CrimsonBright);
            SetCenteredRect(topRule, new Vector2(720f, 2f), new Vector2(0f, 114f));
            _topDividerImage = topRule.GetComponent<Image>();

            Transform existingBottom = contentParent.Find("DividerBottom");
            RectTransform bottomRule = existingBottom as RectTransform ??
                GothicUiChrome.CreateHairlineDivider(contentParent, "DividerBottom", 720f, GothicUiChrome.CrimsonBright);
            SetCenteredRect(bottomRule, new Vector2(720f, 2f), new Vector2(0f, -116f));
            bottomRule.localScale = new Vector3(1f, -1f, 1f);
            _bottomDividerImage = bottomRule.GetComponent<Image>();

            if (_heading != null)
            {
                if (_heading.transform.parent == contentParent)
                    SetCenteredRect(_heading.rectTransform, new Vector2(800f, 92f), new Vector2(0f, 178f));

                Font displayFont = GothicUiChrome.ResolveDisplayFont();
                if (displayFont != null)
                    _heading.font = displayFont;
                _heading.fontStyle = FontStyle.Bold;
                _heading.alignment = TextAnchor.MiddleCenter;
                _heading.resizeTextForBestFit = true;
                _heading.resizeTextMinSize = 34;
                _heading.resizeTextMaxSize = 58;
                _heading.fontSize = 54;
                _heading.lineSpacing = 1.1f;
                _heading.color = GothicUiChrome.CrimsonBright;
                AddDropShadow(_heading.gameObject, new Vector2(2f, -4f), 0.92f);
            }

            if (_description != null)
            {
                if (_description.transform.parent == contentParent)
                    SetCenteredRect(_description.rectTransform, new Vector2(780f, 76f), new Vector2(0f, 58f));

                Font bodyFont = GothicUiChrome.ResolveBodyFont();
                if (bodyFont != null)
                    _description.font = bodyFont;
                _description.fontStyle = FontStyle.Normal;
                _description.alignment = TextAnchor.MiddleCenter;
                _description.resizeTextForBestFit = true;
                _description.resizeTextMinSize = 16;
                _description.resizeTextMaxSize = 23;
                _description.fontSize = 22;
                _description.lineSpacing = 1.22f;
                _description.horizontalOverflow = HorizontalWrapMode.Wrap;
                _description.verticalOverflow = VerticalWrapMode.Overflow;
                _description.color = GothicUiChrome.Bone;
                AddDropShadow(_description.gameObject, new Vector2(1.5f, -2f), 0.88f);
            }

            BuildRunSummaryStrip(contentParent);

            if (_retry != null)
            {
                if (_retry.transform.parent == contentParent)
                    SetCenteredRect(_retry.transform as RectTransform, new Vector2(300f, 58f), new Vector2(-168f, -184f));

                StyleDefeatButton(_retry, isPrimary: true);
            }

            Transform existingMainMenu = contentParent.Find("MainMenuButton");
            if (existingMainMenu != null && existingMainMenu.TryGetComponent(out Button foundMainMenu))
            {
                _mainMenuButton = foundMainMenu;
            }
            else
            {
                _mainMenuButton = GothicUiChrome.CreateGothicButton(
                    contentParent,
                    "MainMenuButton",
                    "VỀ MENU CHÍNH",
                    new Vector2(300f, 58f),
                    onClick: null,
                    isPrimary: false,
                    isDanger: false,
                    fontSize: 22);
            }

            SetCenteredRect(_mainMenuButton.transform as RectTransform, new Vector2(300f, 58f), new Vector2(168f, -184f));
            WireHorizontalButtonNavigation(_retry, _mainMenuButton);
        }

        private void BuildRunSummaryStrip(Transform parent)
        {
            Transform existing = parent.Find("RunSummaryStrip");
            if (existing != null)
            {
                _killsStatValue = FindStatValueText(existing, "KillsChip");
                _goldStatValue = FindStatValueText(existing, "GoldChip");
                _scrollsStatValue = FindStatValueText(existing, "ScrollsChip");
                return;
            }

            var stripGo = new GameObject("RunSummaryStrip", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            stripGo.transform.SetParent(parent, false);
            var stripRect = (RectTransform)stripGo.transform;
            SetCenteredRect(stripRect, new Vector2(720f, 92f), new Vector2(0f, -46f));

            var layout = stripGo.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 18f;
            layout.padding = new RectOffset(6, 6, 4, 4);
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;

            _killsStatValue = CreateStatChip(stripRect, "KillsChip", "TIÊU DIỆT", "0", GothicUiChrome.CrimsonBright);
            _goldStatValue = CreateStatChip(stripRect, "GoldChip", "VÀNG", "0", GothicUiChrome.BrightGold);
            _scrollsStatValue = CreateStatChip(stripRect, "ScrollsChip", "CUỘN SỨC MẠNH", "1/1/1", GothicUiChrome.Tactics);
        }

        private void RefreshRunSummaryTelemetry()
        {
            if (_killsStatValue != null)
                _killsStatValue.text = KillCounter.Kills.ToString();
            if (_goldStatValue != null)
                _goldStatValue.text = Wallet.Gold.ToString();

            if (_scrollsStatValue != null)
            {
                PlayerController player = FindAnyObjectByType<PlayerController>();
                PlayerRunStats stats = player != null ? player.RunStats : null;
                if (stats != null)
                {
                    int b = stats.Level(CombatStat.Brutality);
                    int t = stats.Level(CombatStat.Tactics);
                    int s = stats.Level(CombatStat.Survival);
                    _scrollsStatValue.text = $"{b}/{t}/{s}";
                }
                else
                {
                    _scrollsStatValue.text = "1/1/1";
                }
            }
        }

        private bool IsBespokeBossDeathModal()
        {
            if (_panel == null)
                return false;

            if (_panel.transform.Find("DialogCard/DividerCrest") != null)
                return true;

            return _retry != null && _retry.transition == Selectable.Transition.SpriteSwap;
        }

        private float GetEffectiveRevealDuration()
        {
            if (!_isBespokeModal && Mathf.Approximately(_revealFadeDuration, LegacyRevealFadeDuration))
                return DefaultRevealFadeDuration;
            return _revealFadeDuration;
        }

        private float GetEffectiveRevealScaleStart()
        {
            if (!_isBespokeModal && Mathf.Approximately(_revealScaleStart, LegacyRevealScaleStart))
                return DefaultRevealScaleStart;
            return _revealScaleStart;
        }

        private void ResolveRevealAnimationTargets()
        {
            if (_panel == null)
                return;

            if (_panelCanvasGroup == null)
            {
                if (!_panel.TryGetComponent(out _panelCanvasGroup) && Application.isPlaying)
                    _panelCanvasGroup = _panel.AddComponent<CanvasGroup>();
            }

            if (_animatedCardTransform == null)
            {
                _animatedCardTransform = _panel.transform.Find("DialogCard") as RectTransform
                    ?? _panel.transform.Find("Frame") as RectTransform
                    ?? _panel.transform.Find("CardBorder") as RectTransform;

                if (_animatedCardTransform == null && _panel.transform.childCount > 0)
                    _animatedCardTransform = _panel.transform.GetChild(0) as RectTransform;
            }
        }

        private void ApplyRevealVisualState(float easedProgress)
        {
            float clamped = Mathf.Clamp01(easedProgress);
            if (_panelCanvasGroup != null)
            {
                _panelCanvasGroup.alpha = clamped;
                _panelCanvasGroup.blocksRaycasts = true;
                _panelCanvasGroup.interactable = true;
            }

            if (_animatedCardTransform != null)
            {
                float scaleStart = GetEffectiveRevealScaleStart();
                float scale = Mathf.Lerp(scaleStart, 1f, clamped);
                _animatedCardTransform.localScale = new Vector3(scale, scale, 1f);
            }
        }

        private void RestorePlayerHudIfHidden()
        {
            if (!_hidPlayerHud)
                return;
            _hidPlayerHud = false;
            DarkFantasyHud.SetVisible(true);
        }

        private void RequestRetry()
        {
            if (Application.isPlaying)
                CombatAudioHub.Play(SfxId.UiConfirm);
            RestorePlayerHudIfHidden();
            RetryRequested?.Invoke();
        }

        private void ReturnToMainMenu()
        {
            if (!Application.CanStreamedLevelBeLoaded(MainMenuSceneName))
            {
                GameDebug.LogError($"Cannot return to '{MainMenuSceneName}' because it is not in Build Settings.", LogTopic.UI);
                return;
            }

            if (Application.isPlaying)
                CombatAudioHub.Play(SfxId.UiConfirm);

            RestorePlayerHudIfHidden();
            Time.timeScale = 1f;
            RunSession.ClearContinuation();

            if (_retry != null)
                _retry.interactable = false;
            if (_mainMenuButton != null)
                _mainMenuButton.interactable = false;

            SceneManager.LoadScene(MainMenuSceneName, LoadSceneMode.Single);
        }

        private static Text CreateStatChip(Transform parent, string name, string caption, string initialValue, Color valueColor)
        {
            RectTransform chip = GothicUiChrome.CreateNineSliceCard(
                parent,
                name,
                new Vector2(216f, 84f),
                new Color32(18, 15, 22, 236),
                new Color32(186, 166, 134, 220),
                ppuMultiplier: 4.5f,
                raycastTarget: false);

            var captionGo = new GameObject("Caption", typeof(RectTransform), typeof(Text));
            captionGo.transform.SetParent(chip, false);
            var capRect = (RectTransform)captionGo.transform;
            capRect.anchorMin = new Vector2(0f, 0.56f);
            capRect.anchorMax = new Vector2(1f, 0.94f);
            capRect.offsetMin = new Vector2(8f, 0f);
            capRect.offsetMax = new Vector2(-8f, 0f);
            var capText = captionGo.GetComponent<Text>();
            capText.font = GothicUiChrome.ResolveBodyFont();
            capText.text = caption;
            capText.fontSize = 15;
            capText.fontStyle = FontStyle.Bold;
            capText.alignment = TextAnchor.MiddleCenter;
            capText.color = GothicUiChrome.MutedAsh;
            capText.raycastTarget = false;

            var valueGo = new GameObject("Value", typeof(RectTransform), typeof(Text));
            valueGo.transform.SetParent(chip, false);
            var valRect = (RectTransform)valueGo.transform;
            valRect.anchorMin = new Vector2(0f, 0.08f);
            valRect.anchorMax = new Vector2(1f, 0.58f);
            valRect.offsetMin = new Vector2(8f, 0f);
            valRect.offsetMax = new Vector2(-8f, 0f);
            var valText = valueGo.GetComponent<Text>();
            valText.font = GothicUiChrome.ResolveMonoFont();
            valText.text = initialValue;
            valText.fontSize = 24;
            valText.fontStyle = FontStyle.Bold;
            valText.alignment = TextAnchor.MiddleCenter;
            valText.color = valueColor;
            valText.raycastTarget = false;
            AddDropShadow(valueGo, new Vector2(1f, -1.5f), 0.9f);

            return valText;
        }

        private static Text FindStatValueText(Transform strip, string chipName)
        {
            Transform valueTf = strip.Find($"{chipName}/Value");
            return valueTf != null ? valueTf.GetComponent<Text>() : null;
        }

        private static void StyleDefeatButton(Button button, bool isPrimary)
        {
            if (button == null)
                return;

            // Kill salmon-tan / pre-darkened double-tint: targetGraphic MUST be pure white.
            if (button.TryGetComponent(out Image img))
            {
                img.sprite = null;
                img.color = Color.white;
                img.raycastTarget = true;
                button.targetGraphic = img;
            }

            GothicUiChrome.ApplyStandardGothicButton(button, isPrimary: isPrimary, isDanger: false);
            EnsureNineSliceOverlay(button.transform, "GothicFrame", Color.white, 4.0f);

            Text label = button.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                Font displayFont = GothicUiChrome.ResolveDisplayFont();
                if (displayFont != null)
                    label.font = displayFont;
                label.fontSize = 23;
                label.fontStyle = FontStyle.Bold;
                label.color = GothicUiChrome.BoneBright;
                label.alignment = TextAnchor.MiddleCenter;
                label.lineSpacing = 1.2f;
                AddDropShadow(label.gameObject, new Vector2(1.5f, -1.5f), 0.9f);
            }
        }

        private static void EnsureNineSliceOverlay(Transform parent, string name, Color tint, float ppuMultiplier)
        {
            Transform existing = parent.Find(name);
            Image frameImage;
            if (existing == null)
            {
                var frameGo = new GameObject(name, typeof(RectTransform), typeof(Image));
                frameGo.transform.SetParent(parent, false);
                var rect = (RectTransform)frameGo.transform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                frameImage = frameGo.GetComponent<Image>();
            }
            else
            {
                frameImage = existing.GetComponent<Image>();
            }

            GothicUiChrome.ApplyNineSliceFrame(frameImage, tint, ppuMultiplier, raycastTarget: false);
            frameImage.fillCenter = false;
        }

        private static void ConfigureParentCanvas(Transform descendant)
        {
            Canvas canvas = descendant != null ? descendant.GetComponentInParent<Canvas>(true) : null;
            if (canvas == null)
                return;

            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = DefeatCanvasSortingOrder;

            if (canvas.TryGetComponent(out CanvasScaler scaler))
            {
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
            }
        }

        private static void WireHorizontalButtonNavigation(Button leftButton, Button rightButton)
        {
            if (leftButton == null || rightButton == null)
                return;

            leftButton.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnLeft = rightButton,
                selectOnRight = rightButton
            };
            rightButton.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnLeft = leftButton,
                selectOnRight = leftButton
            };
        }

        private static void SetCenteredRect(RectTransform rect, Vector2 size, Vector2 position)
        {
            if (rect == null)
                return;

            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void AddDropShadow(GameObject go, Vector2 distance, float alpha)
        {
            if (go == null)
                return;

            var shadow = go.GetComponent<Shadow>() ?? go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, alpha);
            shadow.effectDistance = distance;
        }

        private static class RetryShortcutReflector
        {
            private static bool s_initialized;
            private static PropertyInfo s_keyboardCurrent;
            private static PropertyInfo s_rKey;
            private static PropertyInfo s_gamepadCurrent;
            private static PropertyInfo s_buttonWest;
            private static PropertyInfo s_wasPressedThisFrame;

            public static bool WasRetryPressedThisFrame()
            {
                EnsureInitialized();
                if (s_wasPressedThisFrame == null)
                    return false;

                try
                {
                    if (s_keyboardCurrent != null && s_rKey != null)
                    {
                        object keyboard = s_keyboardCurrent.GetValue(null);
                        if (keyboard != null)
                        {
                            object rKey = s_rKey.GetValue(keyboard);
                            if (rKey != null && (bool)s_wasPressedThisFrame.GetValue(rKey))
                                return true;
                        }
                    }

                    if (s_gamepadCurrent != null && s_buttonWest != null)
                    {
                        object gamepad = s_gamepadCurrent.GetValue(null);
                        if (gamepad != null)
                        {
                            object west = s_buttonWest.GetValue(gamepad);
                            if (west != null && (bool)s_wasPressedThisFrame.GetValue(west))
                                return true;
                        }
                    }
                }
                catch (Exception)
                {
                    // Safe fallback if InputSystem is unavailable.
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
                    s_rKey = keyboardType.GetProperty("rKey", BindingFlags.Public | BindingFlags.Instance);
                }

                Type gamepadType = Type.GetType("UnityEngine.InputSystem.Gamepad, Unity.InputSystem");
                if (gamepadType != null)
                {
                    s_gamepadCurrent = gamepadType.GetProperty("current", BindingFlags.Public | BindingFlags.Static);
                    s_buttonWest = gamepadType.GetProperty("buttonWest", BindingFlags.Public | BindingFlags.Instance);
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
