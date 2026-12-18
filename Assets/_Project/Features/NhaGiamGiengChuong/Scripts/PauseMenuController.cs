using System;
using System.Collections.Generic;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadCells.NhaGiamGiengChuong
{
    /// <summary>
    /// Unified studio-grade uGUI pause overlay controller triggered by Esc / Gamepad Start during Playing.
    /// Serves both Stage 1 (scene-wired PauseMenu) and Stage 2/RunSession (runtime overlay) with one
    /// cohesive 1040x620 2-pane VaultA 9-slice obsidian/gold gothic card, live Audio Settings pane,
    /// dynamic KBM/Gamepad keycap controls grid, Main Menu return, and MenuFocusGuard auto-pause.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PauseMenuController : MonoBehaviour
    {
        private const string MainMenuSceneName = "MainMenu";
        private const string MainMenuScenePath = "Assets/_Project/Scenes/MainMenu.unity";
        private const int PauseCanvasSortingOrder = 120;
        private const float CardWidth = 1040f;
        private const float CardHeight = 620f;
        private const float LeftPaneWidth = 340f;
        private const float RightPaneWidth = 620f;

        private static readonly Color ScrimColor = new Color32(8, 10, 15, 224);
        private static readonly Color TabActivePlate = new Color32(84, 62, 26, 255);
        private static readonly Color TabInactivePlate = new Color32(16, 18, 26, 238);
        private static readonly Color TabHighlightPlate = new Color32(126, 94, 40, 255);
        private static readonly Color TabInactiveBorder = new Color32(72, 76, 92, 165);

        private static bool s_sceneHookRegistered;

        [SerializeField] private LevelRunController _run;
        [SerializeField] private PlayerController _player;
        [SerializeField] private PlayerInputReader _playerInput;
        [SerializeField] private HitStop _hitStop;
        [SerializeField] private GameObject _panelRoot;
        [SerializeField] private Button _resumeButton;
        [SerializeField] private Button _restartButton;
        [SerializeField] private Button _quitButton;

        private struct KeycapBindingEntry
        {
            public Func<string> KeyResolver;
            public Text KeyText;
            public RectTransform BadgeRect;
        }

        private RunSession _runSession;
        private Button _settingsButton;
        private Button _restartFullRunButton;
        private Button _mainMenuButton;
        private Button _controlsTabButton;
        private Button _settingsTabButton;
        private Image _controlsTabUnderline;
        private Image _settingsTabUnderline;
        private Image _controlsTabTopBar;
        private Image _settingsTabTopBar;
        private Image _controlsTabFrame;
        private Image _settingsTabFrame;
        private Image _resumeSidebarBar;
        private Image _settingsSidebarBar;
        private Image _resumeFrame;
        private Image _settingsFrame;
        private GameObject _controlsTabRoot;
        private GameObject _settingsTabRoot;
        private Text _headerHintText;

        private AudioSettingsPanelHandle _audioSettingsPane;
        private MenuFocusGuard _focusGuard;
        private readonly List<KeycapBindingEntry> _dynamicKeycaps = new List<KeycapBindingEntry>();

        private GameObject _runtimeCanvasRoot;
        private GameObject _styledPanelRoot;
        private bool _isPaused;
        private bool _isSettingsTabOpen;
        private bool _subscribed;
        private bool _deviceSubscribed;
        private bool _isReloadingScene;
        private bool _holdingReloadTimeFreeze;
        private bool _holdsGlobalPauseLease;
        private bool _holdsHitStopPause;

        public bool IsPaused => _isPaused;
        public bool IsSettingsTabOpen => _isSettingsTabOpen;
        public Button SettingsButton => _settingsButton;
        public Button MainMenuButton => _mainMenuButton;
        public AudioSettingsPanelHandle AudioSettingsPane => _audioSettingsPane;

        public bool CanPause =>
            !_isReloadingScene &&
            ((_run != null && _run.IsPlaying) || (_run == null && _runSession != null && !_runSession.IsEnded)) &&
            (_player == null ||
             ((_player.Health == null || _player.Health.IsAlive) &&
              (_player.RunStats == null || !_player.RunStats.IsChoosing) &&
              !_player.IsInScriptedSequence &&
              !_player.IsInForcedLock));

        public Action QuitHandler { get; set; }
        public Func<int, bool> SceneLoader { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            if (s_sceneHookRegistered)
                SceneManager.sceneLoaded -= OnSceneLoaded;
            s_sceneHookRegistered = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterSceneHook()
        {
            if (s_sceneHookRegistered)
                return;
            s_sceneHookRegistered = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EnsureInRunSessionScene();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureInRunSessionScene()
        {
            if (FindAnyObjectByType<PauseMenuController>(FindObjectsInactive.Include) != null)
                return;

            RunSession runSession = FindAnyObjectByType<RunSession>();
            PlayerController player = FindAnyObjectByType<PlayerController>();
            if (runSession == null || player == null)
                return;

            var host = new GameObject("RunPauseMenu");
            var controller = host.AddComponent<PauseMenuController>();
            controller.ConfigureForRunSession(
                runSession,
                player,
                player.GetComponent<PlayerInputReader>(),
                FindAnyObjectByType<HitStop>());
        }

        public void ConfigureForRunSession(
            RunSession runSession,
            PlayerController player,
            PlayerInputReader playerInput,
            HitStop hitStop)
        {
            if (_isPaused)
                AudioSettingsService.SetPauseDucked(false);
            ReleaseMenuTimeFreeze();
            Unsubscribe();
            DestroyRuntimeCanvasIfOwned();
            ClearDynamicUiReferences();

            _run = null;
            _runSession = runSession;
            _player = player;
            _playerInput = playerInput;
            _hitStop = hitStop;
            _isPaused = false;
            _isSettingsTabOpen = false;
            _isReloadingScene = false;
            _holdingReloadTimeFreeze = false;
            _styledPanelRoot = null;

            BuildRuntimePauseOverlay();
            if (_panelRoot != null)
                _panelRoot.SetActive(false);

            AttachFocusGuard();

            if (isActiveAndEnabled)
                Subscribe();
        }

        public void Configure(
            LevelRunController run,
            PlayerController player,
            PlayerInputReader playerInput,
            HitStop hitStop,
            GameObject panelRoot,
            Button resumeButton,
            Button restartButton,
            Button quitButton)
        {
            if (_isPaused)
                AudioSettingsService.SetPauseDucked(false);
            ReleaseMenuTimeFreeze();
            Unsubscribe();
            DestroyRuntimeCanvasIfOwned();
            ClearDynamicUiReferences();

            _run = run;
            _runSession = null;
            _player = player;
            _playerInput = playerInput;
            _hitStop = hitStop;
            _panelRoot = panelRoot;
            _resumeButton = resumeButton;
            _restartButton = restartButton;
            _quitButton = quitButton;
            _isPaused = false;
            _isSettingsTabOpen = false;
            _isReloadingScene = false;
            _holdingReloadTimeFreeze = false;
            _styledPanelRoot = null;

            ApplyMenuStyle();

            if (_panelRoot != null)
                _panelRoot.SetActive(false);

            AttachFocusGuard();

            if (isActiveAndEnabled)
                Subscribe();
        }

        private void Awake()
        {
            ApplyMenuStyle();
            AttachFocusGuard();
            if (!_isPaused && _panelRoot != null)
                _panelRoot.SetActive(false);
        }

        private void OnEnable()
        {
            Subscribe();
            SubscribeDeviceChanges();
            RefreshDynamicKeycaps();
        }

        private void OnDisable()
        {
            Unsubscribe();
            UnsubscribeDeviceChanges();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            UnsubscribeDeviceChanges();
            if (_isPaused || _holdingReloadTimeFreeze || _holdsGlobalPauseLease)
            {
                bool wasPaused = _isPaused;
                _isPaused = false;
                _holdingReloadTimeFreeze = false;
                if (wasPaused)
                    AudioSettingsService.SetPauseDucked(false);
                ReleaseMenuTimeFreeze();
                RestorePlayerInputIfAllowed(wasPaused);
            }
        }

        private void Update()
        {
            if (!Application.isPlaying)
                return;

            if (_isPaused && _isSettingsTabOpen &&
                Gamepad.current != null &&
                Gamepad.current.buttonEast.wasPressedThisFrame)
            {
                InputPromptGlyphProvider.ConsumeUiCancelFrame();
                ShowSettingsTab(false);
                CombatAudioHub.Play(SfxId.UiCancel);
                return;
            }

            if (InputPromptGlyphProvider.WasUiCancelConsumedThisFrame())
                return;

            bool escPressed = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
            bool startPressed = Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame;
            if (escPressed || startPressed)
                HandlePauseInput(escPressed);
        }

        public bool HandlePauseInput(bool escPressed)
        {
            if (DeadCells.HUD.MinimapHud.CloseAnyFullMap())
                return false;
            if (InputPromptGlyphProvider.WasUiCancelConsumedThisFrame())
                return false;
            if (DeadCells.HUD.MinimapHud.LastEscapeCloseFrame == Time.frameCount)
                return false;
            if (_player != null && _player.RunStats?.BlocksGameplayInput == true)
                return false;
            return TogglePause();
        }

        public bool TogglePause() => _isPaused ? Resume() : OpenPause();

        public bool OpenPause()
        {
            if (_isPaused || !CanPause)
                return false;

            _isPaused = true;
            AudioSettingsService.SetPauseDucked(true);
            CombatAudioHub.Play(SfxId.UiConfirm);
            if (_panelRoot != null)
                _panelRoot.SetActive(true);
            if (_playerInput != null)
                _playerInput.enabled = false;
            AcquireMenuTimeFreeze();

            _audioSettingsPane?.SyncFromService();
            RefreshDynamicKeycaps();
            _isSettingsTabOpen = false;
            ApplyRightPaneTabState(showSettings: false, moveFocus: false);

            if (_resumeButton != null)
            {
                _resumeButton.interactable = true;
                _focusGuard?.SetDefaultSelection(_resumeButton);
                SelectControl(_resumeButton);
            }

            return true;
        }

        public bool Resume()
        {
            if (!_isPaused)
                return false;

            _isPaused = false;
            _isSettingsTabOpen = false;
            AudioSettingsService.SetPauseDucked(false);
            CombatAudioHub.Play(SfxId.UiCancel);
            if (_panelRoot != null)
                _panelRoot.SetActive(false);
            ReleaseMenuTimeFreeze();
            RestorePlayerInputIfAllowed(wasPaused: true);

            return true;
        }

        public void ShowSettingsTab(bool showSettings)
        {
            _isSettingsTabOpen = showSettings;
            if (showSettings)
                _audioSettingsPane?.SyncFromService();

            ApplyRightPaneTabState(showSettings, moveFocus: _isPaused);
        }

        public bool RestartRun()
        {
            if (_isReloadingScene)
                return false;

            if (_run != null)
            {
                if (!_run.IsPlaying)
                    return false;

                Resume();
                return _run.TryRestartFromPause();
            }

            if (_runSession == null || _runSession.IsEnded)
                return false;

            return ReloadSceneByBuildIndex(gameObject.scene.buildIndex, preserveStageEntryProgress: true);
        }

        public bool RestartFullRun()
        {
            if (_isReloadingScene || _runSession == null || _runSession.IsEnded)
                return false;

            int firstStageIndex = SceneUtility.GetBuildIndexByScenePath(RunSession.FirstStagePath);
            if (firstStageIndex < 0)
                firstStageIndex = gameObject.scene.buildIndex;
            return ReloadSceneByBuildIndex(firstStageIndex, preserveStageEntryProgress: false);
        }

        public bool ReturnToMainMenu()
        {
            if (_isReloadingScene)
                return false;

            int mainMenuBuildIndex = SceneUtility.GetBuildIndexByScenePath(MainMenuScenePath);
            if (SceneLoader == null &&
                mainMenuBuildIndex < 0 &&
                !Application.CanStreamedLevelBeLoaded(MainMenuSceneName))
            {
                GameDebug.LogError($"Cannot return to '{MainMenuSceneName}' because it is not in Build Settings.", LogTopic.UI);
                return false;
            }

            _isReloadingScene = true;
            _isPaused = false;
            _holdingReloadTimeFreeze = false;

            AudioSettingsService.SetPauseDucked(false);
            ReleaseMenuTimeFreeze();
            Time.timeScale = 1f;
            RunSession.ClearContinuation();
            DarkFantasyHud.SetVisible(true);

            if (_playerInput != null)
                _playerInput.enabled = false;
            if (_panelRoot != null)
                _panelRoot.SetActive(false);

            if (SceneLoader != null)
                return SceneLoader.Invoke(mainMenuBuildIndex >= 0 ? mainMenuBuildIndex : 0);

            SceneManager.LoadScene(MainMenuSceneName, LoadSceneMode.Single);
            return true;
        }

        public void QuitGame()
        {
            Resume();
            if (QuitHandler != null)
            {
                QuitHandler.Invoke();
                return;
            }

#if UNITY_EDITOR
            if (Application.isPlaying)
                UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void TryAutoPause()
        {
            if (CanPause && !IsPaused)
                OpenPause();
        }

        private void AttachFocusGuard()
        {
            _focusGuard = MenuFocusGuard.Attach(
                gameObject,
                _resumeButton,
                TryAutoPause,
                isFocusActive: () => _isPaused && _panelRoot != null && _panelRoot.activeInHierarchy);
        }

        private void ApplyMenuStyle()
        {
            if (_panelRoot == null || _styledPanelRoot == _panelRoot)
                return;

            Transform cardBorder = _panelRoot.transform.Find("CardBorder");
            if (cardBorder == null)
            {
                // Minimal test fixture without scene card hierarchy: still kill any double-tint safely.
                ApplySafeColorsIfGraphical(_resumeButton, isPrimary: true, isDanger: false);
                ApplySafeColorsIfGraphical(_restartButton, isPrimary: false, isDanger: false);
                ApplySafeColorsIfGraphical(_quitButton, isPrimary: false, isDanger: true);
                return;
            }

            _styledPanelRoot = _panelRoot;
            ConfigureParentCanvas(_panelRoot.transform);

            if (_panelRoot.TryGetComponent(out Image backdrop))
                backdrop.color = ScrimColor;

            // Hide legacy Stage 1 flat CardBorder hierarchy cleanly without breaking any cached button refs.
            var cardBorderRect = cardBorder as RectTransform;
            if (cardBorderRect != null)
            {
                cardBorderRect.anchorMin = cardBorderRect.anchorMax = cardBorderRect.pivot = new Vector2(0.5f, 0.5f);
                cardBorderRect.anchoredPosition = Vector2.zero;
                cardBorderRect.sizeDelta = new Vector2(CardWidth, CardHeight);
            }

            if (cardBorder.TryGetComponent(out Image borderImage))
            {
                borderImage.color = GothicUiChrome.DeadCellsSlatePanel;
                borderImage.raycastTarget = true;
            }

            // Deactivate legacy children (LegendLeft_*, LegendRight_*, DividerTop/Bottom, CardFill chrome)
            // after detaching our serialized action buttons so nothing overlaps or gets clobbered.
            Transform cardFill = cardBorder.Find("CardFill");
            DetachToTempParent(_resumeButton, _panelRoot.transform);
            DetachToTempParent(_restartButton, _panelRoot.transform);
            DetachToTempParent(_quitButton, _panelRoot.transform);

            if (cardFill != null)
                cardFill.gameObject.SetActive(false);

            for (int i = 0; i < cardBorder.childCount; i++)
            {
                Transform child = cardBorder.GetChild(i);
                if (child != null)
                    child.gameObject.SetActive(false);
            }

            BuildUnifiedTwoPaneCard(cardBorder, isRunSession: false, showFullRunRestart: false);
        }

        private void BuildRuntimePauseOverlay()
        {
            var canvasGo = new GameObject("RunPauseCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            _runtimeCanvasRoot = canvasGo;

            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = PauseCanvasSortingOrder;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var backdrop = new GameObject("PauseBackdrop", typeof(RectTransform), typeof(Image));
            backdrop.transform.SetParent(canvasGo.transform, false);
            Stretch((RectTransform)backdrop.transform);
            var backdropImg = backdrop.GetComponent<Image>();
            backdropImg.color = ScrimColor;
            backdropImg.raycastTarget = true;

            var cardGo = new GameObject("CardBorder", typeof(RectTransform), typeof(Image));
            cardGo.transform.SetParent(backdrop.transform, false);
            var cardRect = (RectTransform)cardGo.transform;
            cardRect.anchorMin = cardRect.anchorMax = cardRect.pivot = new Vector2(0.5f, 0.5f);
            cardRect.anchoredPosition = Vector2.zero;
            cardRect.sizeDelta = new Vector2(CardWidth, CardHeight);
            var cardBg = cardGo.GetComponent<Image>();
            cardBg.color = GothicUiChrome.DeadCellsSlatePanel;
            cardBg.raycastTarget = true;

            bool showFullRunRestart = !string.Equals(gameObject.scene.path, RunSession.FirstStagePath, StringComparison.Ordinal);
            BuildUnifiedTwoPaneCard(cardGo.transform, isRunSession: true, showFullRunRestart: showFullRunRestart);

            _panelRoot = backdrop;
            _styledPanelRoot = backdrop;
        }

        private void BuildUnifiedTwoPaneCard(Transform cardRoot, bool isRunSession, bool showFullRunRestart)
        {
            _dynamicKeycaps.Clear();

            // Crisp continuous 9-slice Gothic border frame
            var frameGo = new GameObject("GothicFrame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(cardRoot, false);
            Stretch((RectTransform)frameGo.transform);
            var frameImage = frameGo.GetComponent<Image>();
            GothicUiChrome.ApplyCrispBorderFrame(frameImage, GothicUiChrome.TarnishedGold, pixelsPerUnitMultiplier: 0.34f, fillCenter: false, raycastTarget: false);

            GothicUiChrome.EnsureDeadCellsCornerFlourishes(cardRoot, new Color(0.94f, 0.78f, 0.35f, 0.72f), 0.65f);

            // Header bar (top 78px inside the 1040x620 card)
            var headerGo = new GameObject("PauseHeader", typeof(RectTransform));
            headerGo.transform.SetParent(cardRoot, false);
            var headerRect = (RectTransform)headerGo.transform;
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(1f, 1f);
            headerRect.pivot = new Vector2(0.5f, 1f);
            headerRect.anchoredPosition = new Vector2(0f, -18f);
            headerRect.sizeDelta = new Vector2(-64f, 54f);

            Text titleText = CreateText(
                "PauseTitle",
                headerRect,
                "TẠM DỪNG",
                GothicUiChrome.ResolveDisplayFont(),
                42,
                FontStyle.Bold,
                TextAnchor.MiddleLeft,
                GothicUiChrome.BrightGold);
            titleText.rectTransform.anchorMin = new Vector2(0f, 0f);
            titleText.rectTransform.anchorMax = new Vector2(0.55f, 1f);
            titleText.rectTransform.offsetMin = Vector2.zero;
            titleText.rectTransform.offsetMax = Vector2.zero;

            _headerHintText = CreateText(
                "PauseHeaderHint",
                headerRect,
                string.Empty,
                GothicUiChrome.ResolveMonoFont(),
                17,
                FontStyle.Normal,
                TextAnchor.MiddleRight,
                GothicUiChrome.MutedAsh);
            _headerHintText.rectTransform.anchorMin = new Vector2(0.55f, 0f);
            _headerHintText.rectTransform.anchorMax = new Vector2(1f, 1f);
            _headerHintText.rectTransform.offsetMin = Vector2.zero;
            _headerHintText.rectTransform.offsetMax = Vector2.zero;

            RectTransform headerRule = GothicUiChrome.CreateHairlineDivider(cardRoot, "HeaderDivider", CardWidth - 64f, GothicUiChrome.TarnishedGold);
            headerRule.anchorMin = headerRule.anchorMax = new Vector2(0.5f, 1f);
            headerRule.pivot = new Vector2(0.5f, 0.5f);
            headerRule.anchoredPosition = new Vector2(0f, -82f);

            // Body region (y = -98 to +26 => height = 496px)
            var bodyGo = new GameObject("PauseBody", typeof(RectTransform));
            bodyGo.transform.SetParent(cardRoot, false);
            var bodyRect = (RectTransform)bodyGo.transform;
            bodyRect.anchorMin = Vector2.zero;
            bodyRect.anchorMax = Vector2.one;
            bodyRect.offsetMin = new Vector2(32f, 26f);
            bodyRect.offsetMax = new Vector2(-32f, -96f);

            // Left Pane (340px wide): Primary Action Column
            var leftPaneGo = new GameObject("LeftActionPane", typeof(RectTransform));
            leftPaneGo.transform.SetParent(bodyRect, false);
            var leftRect = (RectTransform)leftPaneGo.transform;
            leftRect.anchorMin = new Vector2(0f, 0f);
            leftRect.anchorMax = new Vector2(0f, 1f);
            leftRect.pivot = new Vector2(0f, 0.5f);
            leftRect.anchoredPosition = Vector2.zero;
            leftRect.sizeDelta = new Vector2(LeftPaneWidth, 0f);

            BuildLeftActionColumn(leftRect, isRunSession, showFullRunRestart);

            // Vertical hairline separator between Left (340px) and Right (620px) panes
            var sepGo = new GameObject("VerticalPaneDivider", typeof(RectTransform), typeof(Image));
            sepGo.transform.SetParent(bodyRect, false);
            var sepRect = (RectTransform)sepGo.transform;
            sepRect.anchorMin = new Vector2(0f, 0f);
            sepRect.anchorMax = new Vector2(0f, 1f);
            sepRect.pivot = new Vector2(0.5f, 0.5f);
            sepRect.anchoredPosition = new Vector2(LeftPaneWidth + 8f, 0f);
            sepRect.sizeDelta = new Vector2(2f, -12f);
            var sepImg = sepGo.GetComponent<Image>();
            sepImg.color = new Color(GothicUiChrome.TarnishedGold.r, GothicUiChrome.TarnishedGold.g, GothicUiChrome.TarnishedGold.b, 0.55f);
            sepImg.raycastTarget = false;

            // Right Pane (620px wide): Controls Tab + Live Audio Settings Tab
            var rightPaneGo = new GameObject("RightDetailPane", typeof(RectTransform));
            rightPaneGo.transform.SetParent(bodyRect, false);
            var rightRect = (RectTransform)rightPaneGo.transform;
            rightRect.anchorMin = new Vector2(1f, 0f);
            rightRect.anchorMax = new Vector2(1f, 1f);
            rightRect.pivot = new Vector2(1f, 0.5f);
            rightRect.anchoredPosition = Vector2.zero;
            rightRect.sizeDelta = new Vector2(RightPaneWidth, 0f);

            BuildRightDetailPane(rightRect);
            ApplyRightPaneTabState(_isSettingsTabOpen, moveFocus: false);
            RefreshDynamicKeycaps();
        }

        private void BuildLeftActionColumn(RectTransform leftRect, bool isRunSession, bool showFullRunRestart)
        {
            var stackGo = new GameObject("ActionButtonStack", typeof(RectTransform), typeof(VerticalLayoutGroup));
            stackGo.transform.SetParent(leftRect, false);
            var stackRect = (RectTransform)stackGo.transform;
            Stretch(stackRect);
            stackRect.offsetMin = new Vector2(4f, 10f);
            stackRect.offsetMax = new Vector2(-12f, -10f);

            var layout = stackGo.GetComponent<VerticalLayoutGroup>();
            layout.spacing = showFullRunRestart ? 12f : 16f;
            layout.padding = new RectOffset(4, 4, 8, 8);
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            float buttonHeight = showFullRunRestart ? 52f : 56f;
            var actionOrder = new List<Selectable>(6);

            // 1. TIẾP TỤC (Primary)
            _resumeButton = PrepareActionButton(
                stackRect,
                _resumeButton,
                "ResumeButton",
                "TIẾP TỤC",
                buttonHeight,
                isPrimary: true,
                isDanger: false,
                out _resumeFrame,
                out _resumeSidebarBar);
            actionOrder.Add(_resumeButton);

            // 2. CÀI ĐẶT (Toggles Right Pane between Controls & Audio Settings)
            _settingsButton = PrepareActionButton(
                stackRect,
                null,
                "SettingsButton",
                "CÀI ĐẶT",
                buttonHeight,
                isPrimary: false,
                isDanger: false,
                out _settingsFrame,
                out _settingsSidebarBar);
            actionOrder.Add(_settingsButton);

            // 3. CHƠI LẠI / CHƠI LẠI MÀN NÀY (+ CHƠI LẠI TỪ ĐẦU in Stage 2+ RunSession)
            string restartLabel = isRunSession ? "CHƠI LẠI MÀN NÀY" : "CHƠI LẠI";
            _restartButton = PrepareActionButton(
                stackRect,
                _restartButton,
                isRunSession ? "RestartStageButton" : "RestartButton",
                restartLabel,
                buttonHeight,
                isPrimary: false,
                isDanger: false,
                out _,
                out _);
            actionOrder.Add(_restartButton);

            if (isRunSession && showFullRunRestart)
            {
                _restartFullRunButton = PrepareActionButton(
                    stackRect,
                    null,
                    "RestartFullRunButton",
                    "CHƠI LẠI TỪ ĐẦU",
                    buttonHeight,
                    isPrimary: false,
                    isDanger: false,
                    out _,
                    out _);
                actionOrder.Add(_restartFullRunButton);
            }

            // 4. VỀ MENU CHÍNH
            _mainMenuButton = PrepareActionButton(
                stackRect,
                null,
                "MainMenuButton",
                "VỀ MENU CHÍNH",
                buttonHeight,
                isPrimary: false,
                isDanger: false,
                out _,
                out _);
            actionOrder.Add(_mainMenuButton);

            // 5. THOÁT GAME (#if !UNITY_WEBGL)
#if !UNITY_WEBGL
            _quitButton = PrepareActionButton(
                stackRect,
                _quitButton,
                "QuitButton",
                "THOÁT GAME",
                buttonHeight,
                isPrimary: false,
                isDanger: true,
                out _,
                out _);
            actionOrder.Add(_quitButton);
#else
            if (_quitButton != null)
                _quitButton.gameObject.SetActive(false);
#endif

            WireVerticalColumnNavigation(actionOrder);
        }

        private void BuildRightDetailPane(RectTransform rightRect)
        {
            // Top Tab Strip (42px tall)
            var tabBarGo = new GameObject("TabBar", typeof(RectTransform));
            tabBarGo.transform.SetParent(rightRect, false);
            var tabBarRect = (RectTransform)tabBarGo.transform;
            tabBarRect.anchorMin = new Vector2(0f, 1f);
            tabBarRect.anchorMax = new Vector2(1f, 1f);
            tabBarRect.pivot = new Vector2(0.5f, 1f);
            tabBarRect.anchoredPosition = new Vector2(0f, -2f);
            tabBarRect.sizeDelta = new Vector2(0f, 42f);

            _controlsTabButton = CreateTabButton(
                tabBarRect,
                "ControlsTabButton",
                "ĐIỀU KHIỂN",
                anchorMinX: 0f,
                anchorMaxX: 0.49f,
                out _controlsTabUnderline,
                out _controlsTabTopBar,
                out _controlsTabFrame);

            _settingsTabButton = CreateTabButton(
                tabBarRect,
                "SettingsTabButton",
                "ÂM THANH & TRỢ NĂNG",
                anchorMinX: 0.51f,
                anchorMaxX: 1f,
                out _settingsTabUnderline,
                out _settingsTabTopBar,
                out _settingsTabFrame);

            // Content Host below Tab Strip (height ~444px inside 496px body)
            var contentHostGo = new GameObject("RightTabContent", typeof(RectTransform));
            contentHostGo.transform.SetParent(rightRect, false);
            var contentRect = (RectTransform)contentHostGo.transform;
            contentRect.anchorMin = Vector2.zero;
            contentRect.anchorMax = Vector2.one;
            contentRect.offsetMin = new Vector2(0f, 0f);
            contentRect.offsetMax = new Vector2(0f, -52f);

            BuildControlsTab(contentRect);
            BuildSettingsTab(contentRect);
        }

        private void BuildControlsTab(RectTransform parent)
        {
            _controlsTabRoot = new GameObject("ControlsTabRoot", typeof(RectTransform));
            _controlsTabRoot.transform.SetParent(parent, false);
            Stretch((RectTransform)_controlsTabRoot.transform);

            RectTransform plate = GothicUiChrome.CreateNineSliceCard(
                _controlsTabRoot.transform,
                "ControlsPlate",
                new Vector2(RightPaneWidth, 444f),
                GothicUiChrome.DeadCellsSlateInset,
                new Color(GothicUiChrome.TarnishedGold.r, GothicUiChrome.TarnishedGold.g, GothicUiChrome.TarnishedGold.b, 0.85f),
                ppuMultiplier: 0.38f,
                raycastTarget: false);
            Stretch(plate);

            // Left Controls Column (Movement & Combat)
            RectTransform leftCol = CreateControlsColumn(plate, "CombatControlsColumn", "DI CHUYỂN & CHIẾN ĐẤU", 0f, 0.5f, 18f, -8f);
            AddControlRow(leftCol, "RowMove", () => InputPromptGlyphProvider.IsGamepadActive ? "L-Stick" : "A / D", "Di chuyển");
            AddControlRow(leftCol, "RowJump", () => InputPromptGlyphProvider.IsGamepadActive ? "A" : "Space", "Nhảy / Nhảy đôi / Bám tường");
            AddControlRow(leftCol, "RowSlam", () => InputPromptGlyphProvider.IsGamepadActive ? "↓ + A" : "S + Space", "Đập đất / Tụt sàn");
            AddControlRow(leftCol, "RowAttack", () => InputPromptGlyphProvider.GetKeyLabel(PromptAction.Attack), "Tấn công cận chiến");
            AddControlRow(leftCol, "RowRoll", () => InputPromptGlyphProvider.GetKeyLabel(PromptAction.Roll), "Lăn né (bất tử)");

            // Right Controls Column (Gear, Flask, Map, System)
            RectTransform rightCol = CreateControlsColumn(plate, "SystemControlsColumn", "TRANG BỊ & HỆ THỐNG", 0.5f, 1f, 8f, -18f);
            AddControlRow(rightCol, "RowWeapon", () => InputPromptGlyphProvider.IsGamepadActive ? "D-Pad" : "1 / 2", "Đổi Kiếm / Cung");
            AddControlRow(rightCol, "RowFlask", () => InputPromptGlyphProvider.GetKeyLabel(PromptAction.Flask), "Bình máu hồi phục");
            AddControlRow(rightCol, "RowInteract", () => InputPromptGlyphProvider.GetKeyLabel(PromptAction.Interact), "Tương tác / Leo xích");
            AddControlRow(rightCol, "RowMap", () => InputPromptGlyphProvider.IsGamepadActive ? InputPromptGlyphProvider.GetKeyLabel(PromptAction.Map) : "Tab / M", "Bản đồ toàn cảnh");
            AddControlRow(rightCol, "RowPause", () => InputPromptGlyphProvider.GetKeyLabel(PromptAction.Pause), "Tạm dừng / Đóng");
        }

        private RectTransform CreateControlsColumn(
            Transform parent,
            string name,
            string heading,
            float anchorMinX,
            float anchorMaxX,
            float padLeft,
            float padRight)
        {
            var colGo = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup));
            colGo.transform.SetParent(parent, false);
            var rect = (RectTransform)colGo.transform;
            rect.anchorMin = new Vector2(anchorMinX, 0f);
            rect.anchorMax = new Vector2(anchorMaxX, 1f);
            rect.offsetMin = new Vector2(padLeft, 18f);
            rect.offsetMax = new Vector2(padRight, -18f);

            var layout = colGo.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 14f;
            layout.padding = new RectOffset(6, 6, 4, 4);
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var headGo = new GameObject("ColumnHeading", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            headGo.transform.SetParent(rect, false);
            headGo.GetComponent<LayoutElement>().preferredHeight = 32f;
            ((RectTransform)headGo.transform).sizeDelta = new Vector2(0f, 32f);

            var headText = headGo.GetComponent<Text>();
            headText.font = GothicUiChrome.ResolveDisplayFont();
            headText.text = heading;
            headText.fontSize = 19;
            headText.fontStyle = FontStyle.Bold;
            headText.alignment = TextAnchor.MiddleLeft;
            headText.color = GothicUiChrome.BrightGold;
            headText.lineSpacing = 1.2f;
            headText.raycastTarget = false;
            AddDropShadow(headGo, new Vector2(1f, -1.5f), 0.9f);

            RectTransform rule = GothicUiChrome.CreateHairlineDivider(rect, "ColumnRule", 252f, GothicUiChrome.TarnishedGold);
            rule.gameObject.AddComponent<LayoutElement>().preferredHeight = 6f;

            return rect;
        }

        private void AddControlRow(RectTransform parent, string name, Func<string> keyResolver, string actionDescription)
        {
            var rowGo = new GameObject(name, typeof(RectTransform), typeof(LayoutElement));
            rowGo.transform.SetParent(parent, false);
            var rowRect = (RectTransform)rowGo.transform;
            rowRect.sizeDelta = new Vector2(0f, 44f);
            rowGo.GetComponent<LayoutElement>().preferredHeight = 44f;

            string initialKey = keyResolver != null ? keyResolver() : "?";
            RectTransform badgeRect = GothicUiChrome.CreateKeycapBadge(rowRect, "Keycap", initialKey, height: 30f, fontSize: 15);
            badgeRect.anchorMin = new Vector2(0f, 0.5f);
            badgeRect.anchorMax = new Vector2(0f, 0.5f);
            badgeRect.pivot = new Vector2(0f, 0.5f);
            badgeRect.anchoredPosition = Vector2.zero;
            badgeRect.sizeDelta = new Vector2(Mathf.Clamp(badgeRect.sizeDelta.x, 44f, 96f), 30f);

            Text keyText = badgeRect.GetComponentInChildren<Text>(true);
            if (keyText != null)
            {
                _dynamicKeycaps.Add(new KeycapBindingEntry
                {
                    KeyResolver = keyResolver,
                    KeyText = keyText,
                    BadgeRect = badgeRect
                });
            }

            Text desc = CreateText(
                "ActionLabel",
                rowRect,
                actionDescription,
                GothicUiChrome.ResolveBodyFont(),
                18,
                FontStyle.Normal,
                TextAnchor.MiddleLeft,
                GothicUiChrome.Bone);
            desc.rectTransform.anchorMin = new Vector2(0f, 0f);
            desc.rectTransform.anchorMax = new Vector2(1f, 1f);
            desc.rectTransform.offsetMin = new Vector2(124f, 0f);
            desc.rectTransform.offsetMax = Vector2.zero;
        }

        private void BuildSettingsTab(RectTransform parent)
        {
            _settingsTabRoot = new GameObject("SettingsTabRoot", typeof(RectTransform));
            _settingsTabRoot.transform.SetParent(parent, false);
            Stretch((RectTransform)_settingsTabRoot.transform);

            _audioSettingsPane = GothicUiChrome.BuildAudioSettingsPane(_settingsTabRoot.transform, "PauseAudioSettingsPane");
            if (_audioSettingsPane != null && _audioSettingsPane.Root != null)
            {
                Stretch(_audioSettingsPane.Root);

                // Compact spacing so all 5 sliders, 3 toggles, and Reset button sit comfortably inside 444px
                // without duplicating the tab bar's "ÂM THANH & TRỢ NĂNG" heading.
                Transform content = _audioSettingsPane.Root.Find("Content");
                if (content is RectTransform contentRect)
                {
                    contentRect.offsetMin = new Vector2(22f, 12f);
                    contentRect.offsetMax = new Vector2(-22f, -12f);

                    if (contentRect.TryGetComponent(out VerticalLayoutGroup vlg))
                    {
                        vlg.spacing = 4f;
                        vlg.padding = new RectOffset(2, 2, 2, 2);
                    }

                    Transform duplicateHeader = contentRect.Find("Header");
                    if (duplicateHeader != null)
                        duplicateHeader.gameObject.SetActive(false);

                    Transform resetRow = contentRect.Find("ResetButtonRow");
                    if (resetRow != null && resetRow.TryGetComponent(out LayoutElement resetLayout))
                        resetLayout.preferredHeight = 46f;

                    // Keyboard/Gamepad exit path out of Settings tab back to Left Action Column (no nav trap).
                    if (_audioSettingsPane.ResetButton != null && resetRow is RectTransform resetRowRect)
                    {
                        var resetBtnRect = (RectTransform)_audioSettingsPane.ResetButton.transform;
                        resetBtnRect.anchorMin = resetBtnRect.anchorMax = resetBtnRect.pivot = new Vector2(0.5f, 0.5f);
                        resetBtnRect.anchoredPosition = new Vector2(-128f, 0f);
                        resetBtnRect.sizeDelta = new Vector2(236f, 44f);

                        Button backBtn = GothicUiChrome.CreateGothicButton(
                            resetRowRect,
                            "SettingsBackButton",
                            "QUAY LẠI",
                            new Vector2(216f, 44f),
                            () => ShowSettingsTab(false),
                            isPrimary: false,
                            isDanger: false,
                            fontSize: 19);
                        var backRect = (RectTransform)backBtn.transform;
                        backRect.anchorMin = backRect.anchorMax = backRect.pivot = new Vector2(0.5f, 0.5f);
                        backRect.anchoredPosition = new Vector2(128f, 0f);

                        _audioSettingsPane.LinkBottomSelectable(backBtn);

                        // Allow Left arrow on toggles/reset to also jump back to left action pane cleanly.
                        Selectable leftReturn = _settingsButton != null ? _settingsButton : _resumeButton;
                        LinkLeftReturn(_audioSettingsPane.MuteToggle, leftReturn);
                        LinkLeftReturn(_audioSettingsPane.MonoToggle, leftReturn);
                        LinkLeftReturn(_audioSettingsPane.CaptionsToggle, leftReturn);
                        LinkLeftReturn(_audioSettingsPane.ResetButton, leftReturn);
                        LinkLeftReturn(backBtn, _audioSettingsPane.ResetButton);
                    }
                }
            }
        }

        private static void LinkLeftReturn(Selectable control, Selectable target)
        {
            if (control == null || target == null)
                return;

            Navigation nav = control.navigation;
            nav.mode = Navigation.Mode.Explicit;
            nav.selectOnLeft = target;
            control.navigation = nav;
        }

        private void ApplyRightPaneTabState(bool showSettings, bool moveFocus)
        {
            if (_controlsTabRoot != null)
                _controlsTabRoot.SetActive(!showSettings);
            if (_settingsTabRoot != null)
                _settingsTabRoot.SetActive(showSettings);

            UpdateTabVisual(_controlsTabButton, _controlsTabUnderline, _controlsTabTopBar, _controlsTabFrame, active: !showSettings);
            UpdateTabVisual(_settingsTabButton, _settingsTabUnderline, _settingsTabTopBar, _settingsTabFrame, active: showSettings);

            if (_resumeSidebarBar != null)
                _resumeSidebarBar.enabled = !showSettings;
            if (_settingsSidebarBar != null)
                _settingsSidebarBar.enabled = showSettings;
            if (_resumeFrame != null)
                _resumeFrame.color = !showSettings ? GothicUiChrome.DeadCellsGold : GothicUiChrome.TarnishedGold;
            if (_settingsFrame != null)
                _settingsFrame.color = showSettings ? GothicUiChrome.DeadCellsGold : GothicUiChrome.TarnishedGold;

            if (!moveFocus)
                return;

            if (showSettings && _audioSettingsPane != null && _audioSettingsPane.FirstSelectable != null)
            {
                _focusGuard?.SetDefaultSelection(_audioSettingsPane.FirstSelectable);
                SelectControl(_audioSettingsPane.FirstSelectable);
            }
            else if (!showSettings)
            {
                Selectable fallback = _settingsButton != null ? _settingsButton : _resumeButton;
                _focusGuard?.SetDefaultSelection(fallback);
                SelectControl(fallback);
            }
        }

        private Button PrepareActionButton(
            RectTransform parent,
            Button existingButton,
            string name,
            string label,
            float height,
            bool isPrimary,
            bool isDanger,
            out Image frameImage,
            out Image sidebarActiveBar)
        {
            Button button = existingButton;
            if (button == null)
            {
                var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
                go.transform.SetParent(parent, false);
                button = go.GetComponent<Button>();
                button.targetGraphic = go.GetComponent<Image>();
            }
            else
            {
                button.gameObject.SetActive(true);
                button.transform.SetParent(parent, false);
            }

            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(316f, height);

            var layout = button.GetComponent<LayoutElement>() ?? button.gameObject.AddComponent<LayoutElement>();
            layout.preferredHeight = height;

            // Remove legacy flat Outline so 9-slice frame shines cleanly.
            if (button.TryGetComponent(out Outline legacyOutline))
                legacyOutline.enabled = false;

            if (button.TryGetComponent(out Image plateImg))
            {
                plateImg.sprite = null;
                plateImg.color = Color.white;
                plateImg.raycastTarget = true;
                button.targetGraphic = plateImg;
            }

            GothicUiChrome.ApplyStandardGothicButton(button, isPrimary: isPrimary, isDanger: isDanger);

            // Ensure crisp continuous 9-slice gothic border child
            Transform frameTransform = button.transform.Find("GothicFrame");
            if (frameTransform == null)
            {
                var frameGo = new GameObject("GothicFrame", typeof(RectTransform), typeof(Image));
                frameGo.transform.SetParent(button.transform, false);
                Stretch((RectTransform)frameGo.transform);
                frameImage = frameGo.GetComponent<Image>();
            }
            else
            {
                frameTransform.gameObject.SetActive(true);
                frameImage = frameTransform.GetComponent<Image>();
            }

            Color frameTint = isDanger
                ? GothicUiChrome.DeadCellsBrutality
                : (isPrimary ? GothicUiChrome.DeadCellsGold : GothicUiChrome.TarnishedGold);
            GothicUiChrome.ApplyCrispBorderFrame(frameImage, frameTint, pixelsPerUnitMultiplier: 0.40f, fillCenter: false, raycastTarget: false);

            // Persistent left-edge gold indicator bar marking the currently active sidebar view
            Transform barTransform = button.transform.Find("SidebarActiveBar");
            GameObject barGo = barTransform != null
                ? barTransform.gameObject
                : new GameObject("SidebarActiveBar", typeof(RectTransform), typeof(Image));
            if (barTransform == null)
                barGo.transform.SetParent(button.transform, false);
            var barRect = (RectTransform)barGo.transform;
            barRect.anchorMin = new Vector2(0f, 0.12f);
            barRect.anchorMax = new Vector2(0f, 0.88f);
            barRect.pivot = new Vector2(0f, 0.5f);
            barRect.anchoredPosition = new Vector2(3f, 0f);
            barRect.sizeDelta = new Vector2(5f, 0f);
            sidebarActiveBar = barGo.GetComponent<Image>();
            sidebarActiveBar.color = GothicUiChrome.DeadCellsGold;
            sidebarActiveBar.raycastTarget = false;
            sidebarActiveBar.enabled = false;

            // Ensure crisp Vietnamese-capable display label
            Text labelText = button.GetComponentInChildren<Text>(true);
            if (labelText == null)
            {
                var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
                labelGo.transform.SetParent(button.transform, false);
                labelText = labelGo.GetComponent<Text>();
            }

            labelText.gameObject.SetActive(true);
            var labelRect = labelText.rectTransform;
            Stretch(labelRect);
            labelRect.offsetMin = new Vector2(14f, 4f);
            labelRect.offsetMax = new Vector2(-14f, -4f);

            labelText.font = GothicUiChrome.ResolveDisplayFont();
            labelText.text = label;
            labelText.fontSize = 22;
            labelText.fontStyle = FontStyle.Bold;
            labelText.alignment = TextAnchor.MiddleCenter;
            labelText.resizeTextForBestFit = true;
            labelText.resizeTextMinSize = 16;
            labelText.resizeTextMaxSize = 22;
            labelText.lineSpacing = 1.2f;
            labelText.color = GothicUiChrome.BoneBright;
            labelText.raycastTarget = false;
            AddDropShadow(labelText.gameObject, new Vector2(1.5f, -1.5f), 0.9f);

            Color highlightAccent = isDanger ? GothicUiChrome.DeadCellsBrutality : GothicUiChrome.DeadCellsGold;
            GothicUiChrome.AttachDeadCellsButtonHighlight(button, highlightAccent, showChevron: true, centeredBar: false);

            return button;
        }

        private static Button CreateTabButton(
            RectTransform parent,
            string name,
            string label,
            float anchorMinX,
            float anchorMaxX,
            out Image underline,
            out Image topBar,
            out Image tabFrame)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(anchorMinX, 0f);
            rect.anchorMax = new Vector2(anchorMaxX, 1f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var bg = go.GetComponent<Image>();
            bg.color = Color.white;
            bg.raycastTarget = true;

            var button = go.GetComponent<Button>();
            button.targetGraphic = bg;
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };

            var frameGo = new GameObject("TabFrame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(rect, false);
            Stretch((RectTransform)frameGo.transform);
            tabFrame = frameGo.GetComponent<Image>();
            GothicUiChrome.ApplyCrispBorderFrame(tabFrame, TabInactiveBorder, pixelsPerUnitMultiplier: 0.40f, fillCenter: false, raycastTarget: false);

            var topBarGo = new GameObject("ActiveTopBar", typeof(RectTransform), typeof(Image));
            topBarGo.transform.SetParent(rect, false);
            var topBarRect = (RectTransform)topBarGo.transform;
            topBarRect.anchorMin = new Vector2(0f, 1f);
            topBarRect.anchorMax = new Vector2(1f, 1f);
            topBarRect.pivot = new Vector2(0.5f, 1f);
            topBarRect.anchoredPosition = Vector2.zero;
            topBarRect.sizeDelta = new Vector2(0f, 4f);
            topBar = topBarGo.GetComponent<Image>();
            topBar.color = GothicUiChrome.DeadCellsGold;
            topBar.raycastTarget = false;

            Text text = CreateText(
                "Label",
                rect,
                label,
                GothicUiChrome.ResolveDisplayFont(),
                19,
                FontStyle.Bold,
                TextAnchor.MiddleCenter,
                GothicUiChrome.BoneBright);
            Stretch(text.rectTransform);

            var lineGo = new GameObject("ActiveUnderline", typeof(RectTransform), typeof(Image));
            lineGo.transform.SetParent(rect, false);
            var lineRect = (RectTransform)lineGo.transform;
            lineRect.anchorMin = new Vector2(0f, 0f);
            lineRect.anchorMax = new Vector2(1f, 0f);
            lineRect.pivot = new Vector2(0.5f, 0f);
            lineRect.anchoredPosition = Vector2.zero;
            lineRect.sizeDelta = new Vector2(0f, 4f);

            underline = lineGo.GetComponent<Image>();
            underline.color = GothicUiChrome.DeadCellsGold;
            underline.raycastTarget = false;

            GothicUiChrome.AttachPointerSelectSync(button);
            return button;
        }

        private static void UpdateTabVisual(Button tabButton, Image underline, Image topBar, Image tabFrame, bool active)
        {
            if (tabButton == null)
                return;

            GothicUiChrome.ApplySafeButtonColors(
                tabButton,
                normal: active ? TabActivePlate : TabInactivePlate,
                highlighted: TabHighlightPlate,
                pressed: GothicUiChrome.ButtonPressedPlate,
                disabled: TabInactivePlate,
                fadeDuration: 0.1f);

            if (underline != null)
                underline.enabled = active;
            if (topBar != null)
                topBar.enabled = active;
            if (tabFrame != null)
                tabFrame.color = active ? GothicUiChrome.DeadCellsGold : TabInactiveBorder;

            Text label = tabButton.GetComponentInChildren<Text>(true);
            if (label != null)
                label.color = active ? GothicUiChrome.BoneBright : GothicUiChrome.MutedAsh;
        }

        private void HandleInputDeviceChanged(bool _)
        {
            RefreshDynamicKeycaps();
        }

        private void RefreshDynamicKeycaps()
        {
            for (int i = 0; i < _dynamicKeycaps.Count; i++)
            {
                KeycapBindingEntry entry = _dynamicKeycaps[i];
                if (entry.KeyText == null || entry.KeyResolver == null)
                    continue;

                string label = entry.KeyResolver();
                entry.KeyText.text = label;
                if (entry.BadgeRect != null)
                {
                    float width = Mathf.Clamp(Mathf.Ceil(label.Length * 9.5f + 16f), 44f, 96f);
                    entry.BadgeRect.sizeDelta = new Vector2(width, 30f);
                }
            }

            if (_headerHintText != null)
            {
                string resumeKey = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Pause);
                string confirmKey = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Confirm);
                _headerHintText.text = $"{confirmKey} Chọn  ·  {resumeKey} Tiếp tục";
            }
        }

        private void SubscribeDeviceChanges()
        {
            if (_deviceSubscribed)
                return;

            _deviceSubscribed = true;
            InputPromptGlyphProvider.EnsureListening();
            InputPromptGlyphProvider.DeviceChanged += HandleInputDeviceChanged;
        }

        private void UnsubscribeDeviceChanges()
        {
            if (!_deviceSubscribed)
                return;

            _deviceSubscribed = false;
            InputPromptGlyphProvider.DeviceChanged -= HandleInputDeviceChanged;
        }

        private bool ReloadSceneByBuildIndex(int sceneIndex, bool preserveStageEntryProgress)
        {
            if (SceneLoader == null && (sceneIndex < 0 || !Application.CanStreamedLevelBeLoaded(sceneIndex)))
            {
                GameDebug.LogError("Cannot restart scene because it is not in Build Settings.", LogTopic.Gameplay);
                return false;
            }

            bool stagedRetry = preserveStageEntryProgress && _runSession != null && _runSession.TryPrepareCurrentStageRetry();
            if (!stagedRetry)
                RunSession.ClearContinuation();

            bool loadStarted = SceneLoader != null
                ? SceneLoader.Invoke(sceneIndex)
                : SceneManager.LoadSceneAsync(sceneIndex, LoadSceneMode.Single) != null;
            if (!loadStarted)
            {
                if (stagedRetry)
                    RunSession.ClearContinuation();
                return false;
            }

            _isReloadingScene = true;
            if (_playerInput != null)
                _playerInput.enabled = false;

            if (_isPaused)
            {
                _isPaused = false;
                AudioSettingsService.SetPauseDucked(false);
                if (_panelRoot != null)
                    _panelRoot.SetActive(false);

                // Keep simulation frozen while real async loading streams the reloaded scene so enemies,
                // Boss attacks, or magnetized pickups cannot fire before unload; OnDestroy restores timeScale.
                if (SceneLoader == null)
                    _holdingReloadTimeFreeze = true;
                else
                    ReleaseMenuTimeFreeze();
            }
            else if (SceneLoader == null)
            {
                AcquireMenuTimeFreeze();
                _holdingReloadTimeFreeze = true;
            }

            return true;
        }

        private void AcquireMenuTimeFreeze()
        {
            if (!_holdsGlobalPauseLease)
            {
                MenuPauseState.Acquire();
                _holdsGlobalPauseLease = true;
            }

            if (!_holdsHitStopPause)
            {
                if (_hitStop != null && _hitStop.isActiveAndEnabled)
                {
                    _hitStop.SetMenuPaused(true);
                    _holdsHitStopPause = true;
                }
                else
                {
                    Time.timeScale = 0f;
                }
            }
        }

        private void ReleaseMenuTimeFreeze()
        {
            bool heldGlobalLease = _holdsGlobalPauseLease;
            if (_holdsGlobalPauseLease)
            {
                _holdsGlobalPauseLease = false;
                MenuPauseState.Release();
            }

            if (_holdsHitStopPause)
            {
                _holdsHitStopPause = false;
                if (_hitStop != null && _hitStop.isActiveAndEnabled)
                    _hitStop.SetMenuPaused(false);
                else if (!MenuPauseState.IsPaused)
                    Time.timeScale = 1f;
            }
            else if (heldGlobalLease && !MenuPauseState.IsPaused)
            {
                Time.timeScale = 1f;
            }
        }

        private void RestorePlayerInputIfAllowed(bool wasPaused)
        {
            bool isAlive = _player == null || _player.Health == null || _player.Health.IsAlive;
            bool playerAllowsInput = _player == null ||
                (isAlive && !_player.IsInScriptedSequence && !_player.IsInForcedLock);
            bool runAllowsInput = !_isReloadingScene && (_run != null
                ? (_run.IsPlaying && !_run.GameplayLocked)
                : (_runSession == null || !_runSession.IsEnded));
            if (wasPaused &&
                _playerInput != null &&
                !MenuPauseState.IsPaused &&
                (_hitStop == null || !_hitStop.IsMenuPaused) &&
                playerAllowsInput &&
                runAllowsInput)
            {
                _playerInput.enabled = true;
            }
        }

        private void DestroyRuntimeCanvasIfOwned()
        {
            if (_runtimeCanvasRoot == null)
                return;

            GameObject toDestroy = _runtimeCanvasRoot;
            _runtimeCanvasRoot = null;
            if (Application.isPlaying)
                Destroy(toDestroy);
            else
                DestroyImmediate(toDestroy);
        }

        private void ClearDynamicUiReferences()
        {
            _settingsButton = null;
            _restartFullRunButton = null;
            _mainMenuButton = null;
            _controlsTabButton = null;
            _settingsTabButton = null;
            _controlsTabUnderline = null;
            _settingsTabUnderline = null;
            _controlsTabTopBar = null;
            _settingsTabTopBar = null;
            _controlsTabFrame = null;
            _settingsTabFrame = null;
            _resumeSidebarBar = null;
            _settingsSidebarBar = null;
            _resumeFrame = null;
            _settingsFrame = null;
            _controlsTabRoot = null;
            _settingsTabRoot = null;
            _headerHintText = null;
            _audioSettingsPane = null;
            _dynamicKeycaps.Clear();
        }

        private void Subscribe()
        {
            if (_subscribed)
                return;
            _subscribed = true;

            if (_run != null)
                _run.Finished += OnRunFinished;
            if (_runSession != null)
            {
                _runSession.Defeated += OnRunSessionEnded;
                _runSession.Completed += OnRunSessionEnded;
            }
            if (_resumeButton != null)
                _resumeButton.onClick.AddListener(OnResumeClicked);
            if (_settingsButton != null)
                _settingsButton.onClick.AddListener(OnSettingsClicked);
            if (_restartButton != null)
                _restartButton.onClick.AddListener(OnRestartClicked);
            if (_restartFullRunButton != null)
                _restartFullRunButton.onClick.AddListener(OnRestartFullRunClicked);
            if (_mainMenuButton != null)
                _mainMenuButton.onClick.AddListener(OnMainMenuClicked);
            if (_quitButton != null)
                _quitButton.onClick.AddListener(OnQuitClicked);
            if (_controlsTabButton != null)
                _controlsTabButton.onClick.AddListener(OnControlsTabClicked);
            if (_settingsTabButton != null)
                _settingsTabButton.onClick.AddListener(OnSettingsTabClicked);
        }

        private void Unsubscribe()
        {
            if (!_subscribed)
                return;
            _subscribed = false;

            if (_run != null)
                _run.Finished -= OnRunFinished;
            if (_runSession != null)
            {
                _runSession.Defeated -= OnRunSessionEnded;
                _runSession.Completed -= OnRunSessionEnded;
            }
            if (_resumeButton != null)
                _resumeButton.onClick.RemoveListener(OnResumeClicked);
            if (_settingsButton != null)
                _settingsButton.onClick.RemoveListener(OnSettingsClicked);
            if (_restartButton != null)
                _restartButton.onClick.RemoveListener(OnRestartClicked);
            if (_restartFullRunButton != null)
                _restartFullRunButton.onClick.RemoveListener(OnRestartFullRunClicked);
            if (_mainMenuButton != null)
                _mainMenuButton.onClick.RemoveListener(OnMainMenuClicked);
            if (_quitButton != null)
                _quitButton.onClick.RemoveListener(OnQuitClicked);
            if (_controlsTabButton != null)
                _controlsTabButton.onClick.RemoveListener(OnControlsTabClicked);
            if (_settingsTabButton != null)
                _settingsTabButton.onClick.RemoveListener(OnSettingsTabClicked);
        }

        private void OnRunFinished(LevelOutcome _) => Resume();

        private void OnRunSessionEnded() => Resume();

        private void OnResumeClicked() => Resume();

        private void OnSettingsClicked()
        {
            CombatAudioHub.Play(SfxId.UiConfirm);
            ShowSettingsTab(!_isSettingsTabOpen);
        }

        private void OnControlsTabClicked()
        {
            CombatAudioHub.Play(SfxId.UiConfirm);
            ShowSettingsTab(false);
        }

        private void OnSettingsTabClicked()
        {
            CombatAudioHub.Play(SfxId.UiConfirm);
            ShowSettingsTab(true);
        }

        private void OnRestartClicked()
        {
            CombatAudioHub.Play(SfxId.UiConfirm);
            RestartRun();
        }

        private void OnRestartFullRunClicked()
        {
            CombatAudioHub.Play(SfxId.UiConfirm);
            RestartFullRun();
        }

        private void OnMainMenuClicked()
        {
            CombatAudioHub.Play(SfxId.UiConfirm);
            ReturnToMainMenu();
        }

        private void OnQuitClicked()
        {
            CombatAudioHub.Play(SfxId.UiConfirm);
            QuitGame();
        }

        private static void ConfigureParentCanvas(Transform descendant)
        {
            Canvas canvas = descendant != null ? descendant.GetComponentInParent<Canvas>(true) : null;
            if (canvas == null)
                return;

            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = PauseCanvasSortingOrder;

            if (canvas.TryGetComponent(out CanvasScaler scaler))
            {
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
            }
        }

        private static void DetachToTempParent(Button button, Transform tempParent)
        {
            if (button != null && tempParent != null)
                button.transform.SetParent(tempParent, false);
        }

        private static void ApplySafeColorsIfGraphical(Button button, bool isPrimary, bool isDanger)
        {
            if (button == null || button.targetGraphic == null)
                return;

            GothicUiChrome.ApplyStandardGothicButton(button, isPrimary: isPrimary, isDanger: isDanger);
        }

        private static void WireVerticalColumnNavigation(List<Selectable> ordered)
        {
            if (ordered == null || ordered.Count == 0)
                return;

            for (int i = 0; i < ordered.Count; i++)
            {
                Selectable current = ordered[i];
                if (current == null)
                    continue;

                var nav = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = ordered[(i - 1 + ordered.Count) % ordered.Count],
                    selectOnDown = ordered[(i + 1) % ordered.Count]
                };
                current.navigation = nav;
            }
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

        private static Text CreateText(
            string name,
            Transform parent,
            string content,
            Font font,
            int fontSize,
            FontStyle fontStyle,
            TextAnchor alignment,
            Color color)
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
            text.lineSpacing = 1.2f;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            AddDropShadow(go, new Vector2(1.5f, -1.5f), 0.9f);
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
    }
}
