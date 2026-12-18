using System;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadCells.NhaGiamGiengChuong
{
    /// <summary>
    /// Unified studio-grade uGUI result overlay controller for Stage 1 (NhaGiamGiengChuong).
    /// Stays active on its root GameObject to receive LevelRunController.Finished, renders a 920x540
    /// VaultA 9-slice obsidian/gold gothic card with mirrored dividers, structured run telemetry,
    /// smooth 0.32s unscaled cubic reveal, Main Menu return, and MenuFocusGuard navigation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ResultPanel : MonoBehaviour
    {
        public const string WinTitle = "Thắng";
        public const string LossTitle = "Thua";
        public const string StageCompleteTitle = "Xong chặng 1";
        public const string ContinueLabel = "Tiếp tục";

        private const string MainMenuSceneName = "MainMenu";
        private const int ResultCanvasSortingOrder = 130;
        private const float CardWidth = 920f;
        private const float CardHeight = 540f;
        private const float RevealFadeDuration = 0.32f;
        private const float RevealScaleStart = 0.94f;

        private static readonly Color WinTitleColor = GothicUiChrome.DeadCellsGold;
        private static readonly Color LossTitleColor = GothicUiChrome.DeadCellsBrutality;
        private static readonly Color ScrimColor = new Color32(8, 10, 15, 224);

        [SerializeField] private LevelRunController _run;
        [SerializeField] private GameObject _panelRoot;
        [SerializeField] private Text _titleText;
        [SerializeField] private Text _subtitleText;
        [SerializeField] private Button _replayButton;

        [Tooltip("Seconds after death before the panel appears; long enough to see the scarf get shredded.")]
        [SerializeField, Min(0f)] private float _lossRevealDelay = 2.5f;

        private int _showCount;
        private LevelOutcome? _displayedOutcome;
        private bool _pendingReveal;
        private LevelOutcome _pendingOutcome;
        private string _pendingActionLabel;
        private float _revealElapsedUnscaled;

        private bool _isAnimatingReveal;
        private float _revealAnimElapsed;
        private bool _hidPlayerHud;
        private bool _subscribed;
        private GameObject _styledPanelRoot;

        private CanvasGroup _panelCanvasGroup;
        private RectTransform _cardTransform;
        private Image _topDividerImage;
        private Image _bottomDividerImage;
        private Button _mainMenuButton;
        private MenuFocusGuard _focusGuard;

        private Text _timeStatValue;
        private Text _recordStatValue;
        private Text _killsStatValue;
        private Text _goldStatValue;
        private Text _scrollsStatValue;

        public LevelRunController Run => _run;
        public GameObject PanelRoot => _panelRoot;
        public Text TitleText => _titleText;
        public Text SubtitleText => _subtitleText;
        public Button ReplayButton => _replayButton;
        public Button MainMenuButton => _mainMenuButton;
        public bool IsVisible => _panelRoot != null && _panelRoot.activeSelf;
        public int ShowCount => _showCount;
        public LevelOutcome? DisplayedOutcome => _displayedOutcome;

        public event Action<LevelOutcome> PanelShown;

        public void Configure(
            LevelRunController run,
            GameObject panelRoot,
            Text titleText,
            Button replayButton,
            Text subtitleText = null)
        {
            Unsubscribe();
            RestorePlayerHudIfHidden();
            _run = run;
            _panelRoot = panelRoot;
            _titleText = titleText;
            _subtitleText = subtitleText;
            _replayButton = replayButton;
            _showCount = 0;
            _displayedOutcome = null;
            _styledPanelRoot = null;
            _mainMenuButton = null;
            _panelCanvasGroup = null;
            _cardTransform = null;
            _isAnimatingReveal = false;
            _revealAnimElapsed = 0f;
            ClearPendingReveal();
            ApplyResponsiveStyle();
            if (_panelRoot != null)
                _panelRoot.SetActive(false);
            if (isActiveAndEnabled)
                Subscribe();
        }

        private void Awake()
        {
            ApplyResponsiveStyle();
            if (_panelRoot != null && (_run == null || !_run.HasOutcome))
                _panelRoot.SetActive(false);
        }

        private void OnEnable()
        {
            Subscribe();
            if (_run != null && _run.HasOutcome && _showCount == 0 && !_pendingReveal)
                OnRunFinished(_run.Outcome);
        }

        private void OnDisable()
        {
            Unsubscribe();
            ClearPendingReveal();
            _isAnimatingReveal = false;
            _revealAnimElapsed = 0f;
            RestorePlayerHudIfHidden();
        }

        private void Update()
        {
            float dt = Mathf.Max(0f, Time.unscaledDeltaTime);

            if (_pendingReveal)
            {
                _revealElapsedUnscaled += dt;
                if (_revealElapsedUnscaled >= _lossRevealDelay)
                {
                    LevelOutcome outcome = _pendingOutcome;
                    string actionLabel = _pendingActionLabel;
                    ClearPendingReveal();
                    Reveal(outcome, actionLabel);
                }
            }

            if (_isAnimatingReveal)
            {
                _revealAnimElapsed += dt;
                float t = RevealFadeDuration > 0f ? Mathf.Clamp01(_revealAnimElapsed / RevealFadeDuration) : 1f;
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                ApplyRevealVisualState(eased);
                if (t >= 1f)
                    _isAnimatingReveal = false;
            }
        }

        private void ApplyResponsiveStyle()
        {
            if (_panelRoot == null || _styledPanelRoot == _panelRoot)
                return;

            _styledPanelRoot = _panelRoot;
            ConfigureParentCanvas(_panelRoot.transform);

            if (_panelRoot.TryGetComponent(out Image backdropImg))
                backdropImg.color = ScrimColor;

            Transform cardBorder = _panelRoot.transform.Find("CardBorder");
            Transform cardFill = cardBorder != null ? cardBorder.Find("CardFill") : null;
            _cardTransform = cardBorder as RectTransform;

            if (cardBorder is RectTransform borderRect)
            {
                SetCenteredRect(borderRect, new Vector2(CardWidth, CardHeight), Vector2.zero);
                if (cardBorder.TryGetComponent(out Image borderImg))
                {
                    borderImg.color = GothicUiChrome.DeadCellsSlatePanel;
                    borderImg.raycastTarget = true;
                }

                EnsureNineSliceOverlay(cardBorder, "GothicFrame", GothicUiChrome.TarnishedGold, 0.34f);
                GothicUiChrome.EnsureDeadCellsCornerFlourishes(cardBorder, new Color(0.94f, 0.78f, 0.35f, 0.72f), 0.65f);
            }

            Transform contentParent = cardFill != null ? cardFill : cardBorder;
            if (cardFill is RectTransform fillRect)
            {
                SetCenteredRect(fillRect, new Vector2(CardWidth - 16f, CardHeight - 16f), Vector2.zero);
                if (cardFill.TryGetComponent(out Image fillImg))
                {
                    fillImg.color = GothicUiChrome.DeadCellsSlateInset;
                    fillImg.raycastTarget = false;
                }
            }

            if (contentParent != null)
            {
                // Repurpose existing Divider as top ornate hairline rule and add mirrored bottom rule (GameOver.hx).
                Transform existingDivider = contentParent.Find("Divider");
                if (existingDivider != null)
                    existingDivider.gameObject.SetActive(false);

                Transform existingTop = contentParent.Find("DividerTop");
                RectTransform topRule = existingTop as RectTransform ??
                    GothicUiChrome.CreateHairlineDivider(contentParent, "DividerTop", 720f, GothicUiChrome.TarnishedGold);
                SetCenteredRect(topRule, new Vector2(720f, 2f), new Vector2(0f, 114f));
                _topDividerImage = topRule.GetComponent<Image>();

                Transform existingBottom = contentParent.Find("DividerBottom");
                RectTransform bottomRule = existingBottom as RectTransform ??
                    GothicUiChrome.CreateHairlineDivider(contentParent, "DividerBottom", 720f, GothicUiChrome.TarnishedGold);
                SetCenteredRect(bottomRule, new Vector2(720f, 2f), new Vector2(0f, -116f));
                bottomRule.localScale = new Vector3(1f, -1f, 1f);
                _bottomDividerImage = bottomRule.GetComponent<Image>();

                BuildRunSummaryStrip(contentParent);
            }

            if (_titleText != null)
            {
                if (contentParent != null && _titleText.transform.parent == contentParent)
                    SetCenteredRect(_titleText.rectTransform, new Vector2(780f, 92f), new Vector2(0f, 178f));

                Font displayFont = GothicUiChrome.ResolveDisplayFont();
                if (displayFont != null)
                    _titleText.font = displayFont;
                _titleText.fontStyle = FontStyle.Bold;
                _titleText.alignment = TextAnchor.MiddleCenter;
                _titleText.resizeTextForBestFit = true;
                _titleText.resizeTextMinSize = 36;
                _titleText.resizeTextMaxSize = 62;
                _titleText.fontSize = 58;
                _titleText.lineSpacing = 1.1f;
                _titleText.color = WinTitleColor;
                AddDropShadow(_titleText.gameObject, new Vector2(2f, -4f), 0.92f);
            }

            if (_subtitleText != null)
            {
                if (contentParent != null && _subtitleText.transform.parent == contentParent)
                    SetCenteredRect(_subtitleText.rectTransform, new Vector2(800f, 84f), new Vector2(0f, 54f));

                Font bodyFont = GothicUiChrome.ResolveBodyFont();
                if (bodyFont != null)
                    _subtitleText.font = bodyFont;
                _subtitleText.fontStyle = FontStyle.Normal;
                _subtitleText.alignment = TextAnchor.MiddleCenter;
                _subtitleText.resizeTextForBestFit = true;
                _subtitleText.resizeTextMinSize = 16;
                _subtitleText.resizeTextMaxSize = 22;
                _subtitleText.fontSize = 21;
                _subtitleText.lineSpacing = 1.22f;
                _subtitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
                _subtitleText.verticalOverflow = VerticalWrapMode.Overflow;
                _subtitleText.color = GothicUiChrome.Bone;
                AddDropShadow(_subtitleText.gameObject, new Vector2(1.5f, -2f), 0.88f);
            }

            if (_replayButton != null)
            {
                if (contentParent != null && _replayButton.transform.parent == contentParent)
                    SetCenteredRect(_replayButton.transform as RectTransform, new Vector2(300f, 58f), new Vector2(-168f, -184f));

                StyleResultButton(_replayButton, isPrimary: true);
            }

            if (contentParent != null)
            {
                Transform existingMainMenu = contentParent.Find("MainMenuButton");
                if (existingMainMenu != null && existingMainMenu.TryGetComponent(out Button foundBtn))
                {
                    _mainMenuButton = foundBtn;
                }
                else
                {
                    _mainMenuButton = GothicUiChrome.CreateGothicButton(
                        contentParent,
                        "MainMenuButton",
                        "Về Menu chính",
                        new Vector2(300f, 58f),
                        onClick: null,
                        isPrimary: false,
                        isDanger: false,
                        fontSize: 22);
                }

                SetCenteredRect(_mainMenuButton.transform as RectTransform, new Vector2(300f, 58f), new Vector2(168f, -184f));
                WireHorizontalButtonNavigation(_replayButton, _mainMenuButton);
            }

            if (_replayButton != null)
                _focusGuard = MenuFocusGuard.Attach(_panelRoot, _replayButton);
        }

        private void BuildRunSummaryStrip(Transform parent)
        {
            Transform existing = parent.Find("RunSummaryStrip");
            if (existing != null)
            {
                _timeStatValue = FindStatValueText(existing, "TimeChip");
                _recordStatValue = FindStatValueText(existing, "RecordChip");
                _killsStatValue = FindStatValueText(existing, "KillsChip");
                _goldStatValue = FindStatValueText(existing, "GoldChip");
                _scrollsStatValue = FindStatValueText(existing, "ScrollsChip");
                return;
            }

            var stripGo = new GameObject("RunSummaryStrip", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            stripGo.transform.SetParent(parent, false);
            var stripRect = (RectTransform)stripGo.transform;
            SetCenteredRect(stripRect, new Vector2(820f, 92f), new Vector2(0f, -48f));

            var layout = stripGo.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 12f;
            layout.padding = new RectOffset(4, 4, 4, 4);
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;

            _timeStatValue = CreateStatChip(stripRect, "TimeChip", "THỜI GIAN", "00:00", GothicUiChrome.DeadCellsGold);
            _recordStatValue = CreateStatChip(stripRect, "RecordChip", "KỶ LỤC", "—", GothicUiChrome.BoneBright);
            _killsStatValue = CreateStatChip(stripRect, "KillsChip", "TIÊU DIỆT", "0", GothicUiChrome.DeadCellsBrutality);
            _goldStatValue = CreateStatChip(stripRect, "GoldChip", "VÀNG", "0", GothicUiChrome.DeadCellsGold);
            _scrollsStatValue = CreateStatChip(stripRect, "ScrollsChip", "CUỘN", FormatScrollsRichText(1, 1, 1), GothicUiChrome.BoneBright);
        }

        private static Text CreateStatChip(Transform parent, string name, string caption, string initialValue, Color valueColor)
        {
            RectTransform chip = GothicUiChrome.CreateNineSliceCard(
                parent,
                name,
                new Vector2(150f, 82f),
                new Color32(18, 15, 22, 236),
                new Color32(176, 138, 64, 210),
                ppuMultiplier: 0.40f,
                raycastTarget: false);

            var captionGo = new GameObject("Caption", typeof(RectTransform), typeof(Text));
            captionGo.transform.SetParent(chip, false);
            var capRect = (RectTransform)captionGo.transform;
            capRect.anchorMin = new Vector2(0f, 0.56f);
            capRect.anchorMax = new Vector2(1f, 0.94f);
            capRect.offsetMin = new Vector2(6f, 0f);
            capRect.offsetMax = new Vector2(-6f, 0f);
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
            valRect.offsetMin = new Vector2(6f, 0f);
            valRect.offsetMax = new Vector2(-6f, 0f);
            var valText = valueGo.GetComponent<Text>();
            valText.font = GothicUiChrome.ResolveMonoFont();
            valText.text = initialValue;
            valText.fontSize = 22;
            valText.fontStyle = FontStyle.Bold;
            valText.alignment = TextAnchor.MiddleCenter;
            valText.supportRichText = true;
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

        private void OnRunFinished(LevelOutcome outcome)
        {
            bool canContinue = _run != null && _run.CanContinue;
            string actionLabel = canContinue ? ContinueLabel : "Chơi lại";

            if (_titleText != null)
            {
                _titleText.text = canContinue ? StageCompleteTitle : outcome == LevelOutcome.Win ? WinTitle : LossTitle;
                _titleText.color = outcome == LevelOutcome.Win ? WinTitleColor : LossTitleColor;
            }

            Color ruleTint = outcome == LevelOutcome.Win ? GothicUiChrome.TarnishedGold : GothicUiChrome.CrimsonBright;
            if (_topDividerImage != null)
                _topDividerImage.color = ruleTint;
            if (_bottomDividerImage != null)
                _bottomDividerImage.color = ruleTint;

            string elapsed = FormatTime(_run != null ? _run.ElapsedRunSeconds : 0);
            string exitId = _run?.CompletedExitId;
            string route = exitId switch
            {
                LevelRunController.MainExitId => "Lối chính",
                LevelRunController.SewerExitId => "Toxic Sewers · Cống Ngầm Độc",
                LevelRunController.PromenadeExitId => "Promenade of the Condemned · Hành Lang Tội Nhân",
                _ => null
            };
            int? bestSeconds = route != null ? _run.BestClearSecondsForExit(exitId) : _run?.BestClearSeconds;
            string best = bestSeconds.HasValue ? FormatTime(bestSeconds.Value) : "—";

            if (_subtitleText != null)
            {
                string recordLabel = route != null ? "Kỷ lục tuyến" : "Kỷ lục";
                string shortcutPrompt = _cardTransform != null ? "[R] / [Enter]" : "[R]/Enter";
                string details = $"Thời gian {elapsed}  •  {recordLabel} {best}  •  {actionLabel} {shortcutPrompt}";
                bool unlockedReserve = _run?.UnlockedSupplyReserveThisRun == true;
                if (route != null)
                    details = $"Lối ra · {route}\n{details}";
                if (unlockedReserve)
                    details += "\nĐã mở Dự trữ tiếp tế. Rương hồi máu thêm 1 lượt từ lần sau.";

                _subtitleText.text = details;
            }

            UpdateRunSummaryTelemetry(elapsed, best);

            ClearPendingReveal();
            if (outcome == LevelOutcome.Loss && Application.isPlaying && _lossRevealDelay > 0f)
            {
                _pendingReveal = true;
                _pendingOutcome = outcome;
                _pendingActionLabel = actionLabel;
                _revealElapsedUnscaled = 0f;
            }
            else
            {
                Reveal(outcome, actionLabel);
            }
        }

        private void UpdateRunSummaryTelemetry(string elapsed, string best)
        {
            if (_timeStatValue != null)
                _timeStatValue.text = elapsed;
            if (_recordStatValue != null)
                _recordStatValue.text = best;
            if (_killsStatValue != null)
                _killsStatValue.text = KillCounter.Kills.ToString();
            if (_goldStatValue != null)
                _goldStatValue.text = Wallet.Gold.ToString();

            if (_scrollsStatValue != null)
            {
                _scrollsStatValue.supportRichText = true;
                PlayerRunStats stats = _run != null && _run.Player != null ? _run.Player.RunStats : null;
                if (stats != null)
                {
                    int b = stats.Level(CombatStat.Brutality);
                    int t = stats.Level(CombatStat.Tactics);
                    int s = stats.Level(CombatStat.Survival);
                    _scrollsStatValue.text = FormatScrollsRichText(b, t, s);
                }
                else
                {
                    _scrollsStatValue.text = FormatScrollsRichText(1, 1, 1);
                }
            }
        }

        private static string FormatScrollsRichText(int brutality, int tactics, int survival)
        {
            return $"<color=#E05252>{brutality}</color><color=#949CA8>/</color><color=#9D78FF>{tactics}</color><color=#949CA8>/</color><color=#4ADE80>{survival}</color>";
        }

        private void ClearPendingReveal()
        {
            _pendingReveal = false;
            _pendingOutcome = default;
            _pendingActionLabel = null;
            _revealElapsedUnscaled = 0f;
        }

        private void Reveal(LevelOutcome outcome, string actionLabel)
        {
            _showCount++;
            _displayedOutcome = outcome;

            if (_panelRoot != null)
                _panelRoot.SetActive(true);

            if (Application.isPlaying)
            {
                DarkFantasyHud.SetVisible(false);
                _hidPlayerHud = true;
                CombatAudioHub.Play(SfxId.UiConfirm);
            }

            ResolveRevealAnimationTargets();
            if (Application.isPlaying && RevealFadeDuration > 0f)
            {
                _isAnimatingReveal = true;
                _revealAnimElapsed = 0f;
                ApplyRevealVisualState(0f);
            }
            else
            {
                _isAnimatingReveal = false;
                _revealAnimElapsed = RevealFadeDuration;
                ApplyRevealVisualState(1f);
            }

            if (_replayButton != null)
            {
                Text label = _replayButton.GetComponentInChildren<Text>(true);
                if (label != null)
                    label.text = actionLabel;
                _replayButton.interactable = true;
                _focusGuard?.SetDefaultSelection(_replayButton);
                if (EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(_replayButton.gameObject);
                else
                    _replayButton.Select();
            }

            PanelShown?.Invoke(outcome);
        }

        private void ResolveRevealAnimationTargets()
        {
            if (_panelRoot == null)
                return;

            if (_panelCanvasGroup == null)
            {
                if (!_panelRoot.TryGetComponent(out _panelCanvasGroup) && Application.isPlaying)
                    _panelCanvasGroup = _panelRoot.AddComponent<CanvasGroup>();
            }

            if (_cardTransform == null)
                _cardTransform = _panelRoot.transform.Find("CardBorder") as RectTransform;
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

            if (_cardTransform != null)
            {
                float scale = Mathf.Lerp(RevealScaleStart, 1f, clamped);
                _cardTransform.localScale = new Vector3(scale, scale, 1f);
            }
        }

        private void RestorePlayerHudIfHidden()
        {
            if (!_hidPlayerHud)
                return;
            _hidPlayerHud = false;
            DarkFantasyHud.SetVisible(true);
        }

        private static string FormatTime(int totalSeconds) => $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";

        private void OnReplayClicked()
        {
            CombatAudioHub.Play(SfxId.UiConfirm);
            RestorePlayerHudIfHidden();
            if (_run != null && _run.TryResultAction() && _replayButton != null)
                _replayButton.interactable = false;
        }

        private void OnMainMenuClicked()
        {
            if (!Application.CanStreamedLevelBeLoaded(MainMenuSceneName))
            {
                GameDebug.LogError($"Cannot return to '{MainMenuSceneName}' because it is not in Build Settings.", LogTopic.UI);
                return;
            }

            RestorePlayerHudIfHidden();
            Time.timeScale = 1f;
            RunSession.ClearContinuation();

            if (_replayButton != null)
                _replayButton.interactable = false;
            if (_mainMenuButton != null)
                _mainMenuButton.interactable = false;

            SceneManager.LoadScene(MainMenuSceneName, LoadSceneMode.Single);
        }

        private void Subscribe()
        {
            if (_subscribed)
                return;
            _subscribed = true;

            if (_run != null)
                _run.Finished += OnRunFinished;
            if (_replayButton != null)
                _replayButton.onClick.AddListener(OnReplayClicked);
            if (_mainMenuButton != null)
                _mainMenuButton.onClick.AddListener(OnMainMenuClicked);
        }

        private void Unsubscribe()
        {
            if (!_subscribed)
                return;
            _subscribed = false;

            if (_run != null)
                _run.Finished -= OnRunFinished;
            if (_replayButton != null)
                _replayButton.onClick.RemoveListener(OnReplayClicked);
            if (_mainMenuButton != null)
                _mainMenuButton.onClick.RemoveListener(OnMainMenuClicked);
        }

        private static void StyleResultButton(Button button, bool isPrimary)
        {
            if (button == null)
                return;

            if (button.TryGetComponent(out Image img))
            {
                img.sprite = null;
                img.color = Color.white;
                img.raycastTarget = true;
                button.targetGraphic = img;
            }

            GothicUiChrome.ApplyStandardGothicButton(button, isPrimary: isPrimary, isDanger: false);
            EnsureNineSliceOverlay(
                button.transform,
                "GothicFrame",
                isPrimary ? GothicUiChrome.DeadCellsGold : GothicUiChrome.TarnishedGold,
                0.40f);
            GothicUiChrome.AttachDeadCellsButtonHighlight(button, GothicUiChrome.DeadCellsGold, showChevron: true, centeredBar: true);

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

            GothicUiChrome.ApplyCrispBorderFrame(frameImage, tint, Mathf.Min(ppuMultiplier, 0.40f), fillCenter: false, raycastTarget: false);
        }

        private static void ConfigureParentCanvas(Transform descendant)
        {
            Canvas canvas = descendant != null ? descendant.GetComponentInParent<Canvas>(true) : null;
            if (canvas == null)
                return;

            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = ResultCanvasSortingOrder;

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
    }
}
