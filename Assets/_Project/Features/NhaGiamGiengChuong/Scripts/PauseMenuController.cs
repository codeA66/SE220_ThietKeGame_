using System;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadCells.NhaGiamGiengChuong
{
    /// <summary>
    /// Standalone uGUI pause overlay controller triggered by Esc / Gamepad Start during Playing.
    /// Rejects toggling during Intro, Ended, Reloading, or active ScrollUpgradeMenu selection,
    /// freezes HitStop/timeScale while disabling PlayerInputReader, and auto-closes if the run ends.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PauseMenuController : MonoBehaviour
    {
        private static readonly string[] AllowedSerifFallbacks = { "Georgia", "Palatino Linotype", "Cambria" };
        private static bool s_sceneHookRegistered;
        private static Font s_fallbackDisplayFont;
        private static Font s_fallbackBodyFont;

        [SerializeField] private LevelRunController _run;
        [SerializeField] private PlayerController _player;
        [SerializeField] private PlayerInputReader _playerInput;
        [SerializeField] private HitStop _hitStop;
        [SerializeField] private GameObject _panelRoot;
        [SerializeField] private Button _resumeButton;
        [SerializeField] private Button _restartButton;
        [SerializeField] private Button _quitButton;

        private static readonly Color Obsidian = new Color32(13, 10, 14, 255);
        private static readonly Color Iron = new Color32(36, 30, 33, 255);
        private static readonly Color Gold = new Color32(176, 138, 64, 255);
        private static readonly Color BrightGold = new Color32(236, 190, 86, 255);
        private static readonly Color Bone = new Color32(226, 212, 184, 255);
        private static readonly Color Crimson = new Color32(150, 24, 32, 255);

        private RunSession _runSession;
        private Button _restartFullRunButton;
        private GameObject _runtimeCanvasRoot;
        private GameObject _styledPanelRoot;
        private bool _isPaused;
        private bool _subscribed;
        private bool _isReloadingScene;
        private bool _holdingReloadTimeFreeze;
        private bool _holdsGlobalPauseLease;
        private bool _holdsHitStopPause;

        public bool IsPaused => _isPaused;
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
            s_sceneHookRegistered = false;
            s_fallbackDisplayFont = null;
            s_fallbackBodyFont = null;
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
            _run = null;
            _runSession = runSession;
            _restartFullRunButton = null;
            _player = player;
            _playerInput = playerInput;
            _hitStop = hitStop;
            _isPaused = false;
            _isReloadingScene = false;
            _holdingReloadTimeFreeze = false;
            _styledPanelRoot = null;

            BuildRuntimePauseOverlay();
            if (_panelRoot != null)
                _panelRoot.SetActive(false);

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
            _run = run;
            _runSession = null;
            _restartFullRunButton = null;
            _player = player;
            _playerInput = playerInput;
            _hitStop = hitStop;
            _panelRoot = panelRoot;
            _resumeButton = resumeButton;
            _restartButton = restartButton;
            _quitButton = quitButton;
            _isPaused = false;
            _isReloadingScene = false;
            _holdingReloadTimeFreeze = false;
            ApplyMenuStyle();

            if (_panelRoot != null)
                _panelRoot.SetActive(false);

            if (isActiveAndEnabled)
                Subscribe();
        }

        private void Awake()
        {
            ApplyMenuStyle();
            if (!_isPaused && _panelRoot != null)
                _panelRoot.SetActive(false);
        }

        private void ApplyMenuStyle()
        {
            if (_panelRoot == null || _styledPanelRoot == _panelRoot)
                return;

            Transform cardBorder = _panelRoot.transform.Find("CardBorder");
            if (cardBorder == null)
                return;
            _styledPanelRoot = _panelRoot;

            Font displayFont = ResolveDisplayFont();
            Font bodyFont = ResolveBodyFont();
            var backdrop = _panelRoot.GetComponent<Image>();
            if (backdrop != null)
                backdrop.color = new Color(Obsidian.r, Obsidian.g, Obsidian.b, 0.90f);

            Transform cardFill = cardBorder.Find("CardFill");
            if (cardBorder.TryGetComponent(out Image borderImage))
                borderImage.color = new Color32(176, 138, 64, 255);
            if (cardFill != null && cardFill.TryGetComponent(out Image fillImage))
                fillImage.color = new Color32(18, 14, 18, 248);

            AddControlColumn(cardFill, "MovementCombatColumn", new Vector2(-220f, 13f), "DI CHUYỂN & CHIẾN ĐẤU");
            AddControlColumn(cardFill, "SkillsWorldColumn", new Vector2(220f, 13f), "KỸ NĂNG & TƯƠNG TÁC");
            StyleDivider(cardFill, "DividerTop");
            StyleDivider(cardFill, "DividerBottom");

            var texts = _panelRoot.GetComponentsInChildren<Text>(true);
            foreach (var text in texts)
            {
                if (text == null)
                    continue;
                bool isTitle = text.gameObject.name == "TitleText";
                bool isLegend = text.gameObject.name.StartsWith("Legend", StringComparison.Ordinal);
                text.resizeTextForBestFit = true;
                Font targetFont = isLegend ? bodyFont : displayFont;
                if (targetFont != null)
                    text.font = targetFont;
                text.fontStyle = isLegend ? FontStyle.Normal : FontStyle.Bold;
                text.resizeTextMinSize = isTitle ? 42 : isLegend ? 17 : 20;
                text.resizeTextMaxSize = isTitle ? 58 : isLegend ? 23 : 26;
                text.fontSize = isTitle ? 58 : isLegend ? 23 : 26;
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                text.color = isTitle ? BrightGold : Bone;
                if (isTitle)
                    PlaceCentered(text.rectTransform, new Vector2(0f, 214f), new Vector2(760f, 76f));
                else if (isLegend)
                    StyleLegendRect(text.rectTransform);
                else if (text.transform.parent != null && text.transform.parent.name.EndsWith("Button", StringComparison.Ordinal))
                    text.color = Bone;
                if (!text.TryGetComponent(out Shadow _))
                {
                    var shadow = text.gameObject.AddComponent<Shadow>();
                    shadow.effectColor = new Color(0f, 0f, 0f, 0.82f);
                    shadow.effectDistance = new Vector2(1f, -2f);
                }
            }

            StyleButton(_resumeButton, new Color32(55, 43, 25, 255), Gold, -270f);
            StyleButton(_restartButton, new Color32(39, 33, 35, 255), Gold, 0f);
            StyleButton(_quitButton, new Color32(52, 25, 29, 255), Crimson, 270f);
        }

        private static void StyleButton(Button button, Color normal, Color accent, float x)
        {
            if (button == null)
                return;

            if (button.transform is RectTransform rect)
            {
                rect.anchoredPosition = new Vector2(x, -173f);
                rect.sizeDelta = new Vector2(252f, 68f);
            }

            var colors = button.colors;
            colors.normalColor = normal;
            colors.highlightedColor = accent;
            colors.selectedColor = accent;
            colors.pressedColor = new Color32(110, 28, 34, 255);
            colors.disabledColor = new Color32(65, 58, 52, 180);
            colors.fadeDuration = 0.12f;
            button.colors = colors;
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };

            var outline = button.GetComponent<Outline>() ?? button.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(accent.r, accent.g, accent.b, 0.7f);
            outline.effectDistance = new Vector2(1f, -1f);
        }

        private static void AddControlColumn(Transform parent, string name, Vector2 position, string heading)
        {
            if (parent == null || parent.Find(name) != null)
                return;

            var columnGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Outline));
            columnGo.transform.SetParent(parent, false);
            columnGo.transform.SetAsFirstSibling();
            var rect = (RectTransform)columnGo.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(430f, 224f);

            var image = columnGo.GetComponent<Image>();
            image.color = new Color32(22, 18, 22, 220);
            image.raycastTarget = false;
            var outline = columnGo.GetComponent<Outline>();
            outline.effectColor = new Color(Gold.r, Gold.g, Gold.b, 0.38f);
            outline.effectDistance = new Vector2(1f, -1f);

            var headingGo = new GameObject("Heading", typeof(RectTransform), typeof(Text));
            headingGo.transform.SetParent(columnGo.transform, false);
            var headingRect = (RectTransform)headingGo.transform;
            headingRect.anchorMin = new Vector2(0f, 1f);
            headingRect.anchorMax = new Vector2(1f, 1f);
            headingRect.pivot = new Vector2(0.5f, 1f);
            headingRect.anchoredPosition = new Vector2(0f, -10f);
            headingRect.sizeDelta = new Vector2(-20f, 26f);
            var text = headingGo.GetComponent<Text>();
            text.font = ResolveDisplayFont();
            text.fontSize = 17;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = BrightGold;
            text.text = heading;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 14;
            text.resizeTextMaxSize = 17;
            text.raycastTarget = false;
        }

        private static void StyleLegendRect(RectTransform rect)
        {
            if (rect == null)
                return;

            bool isRight = rect.name.StartsWith("LegendRight", StringComparison.Ordinal);
            string suffix = rect.name.Substring(rect.name.LastIndexOf('_') + 1);
            int.TryParse(suffix, out int row);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(isRight ? 220f : -220f, 68f - row * 44f);
            rect.sizeDelta = new Vector2(400f, 36f);
            var text = rect.GetComponent<Text>();
            if (text != null)
                text.alignment = TextAnchor.MiddleLeft;
        }

        private static void StyleDivider(Transform parent, string name)
        {
            Transform divider = parent != null ? parent.Find(name) : null;
            if (divider == null)
                return;
            if (divider.TryGetComponent(out Image image))
                image.color = new Color32(176, 138, 64, 220);
            if (divider is RectTransform rect)
                rect.anchoredPosition = new Vector2(0f, name == "DividerTop" ? 168f : -112f);
            if (divider.Find("CenterGem") == null)
            {
                var gemGo = new GameObject("CenterGem", typeof(RectTransform), typeof(Image));
                gemGo.transform.SetParent(divider, false);
                var gemRect = (RectTransform)gemGo.transform;
                gemRect.anchorMin = gemRect.anchorMax = new Vector2(0.5f, 0.5f);
                gemRect.sizeDelta = new Vector2(10f, 10f);
                gemRect.localRotation = Quaternion.Euler(0f, 0f, 45f);
                var gem = gemGo.GetComponent<Image>();
                gem.color = BrightGold;
                gem.raycastTarget = false;
            }
        }

        private static void PlaceCentered(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private void OnEnable()
        {
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            if (_isPaused || _holdingReloadTimeFreeze || _holdsGlobalPauseLease)
            {
                bool wasPaused = _isPaused;
                _isPaused = false;
                _holdingReloadTimeFreeze = false;
                if (wasPaused)
                    AudioSettingsService.SetPauseDucked(false);
                ReleaseMenuTimeFreeze();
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
                    _playerInput.enabled = true;
            }
        }

        private void Update()
        {
            if (!Application.isPlaying)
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

            if (_resumeButton != null)
            {
                _resumeButton.interactable = true;
                _resumeButton.Select();
            }

            return true;
        }

        public bool Resume()
        {
            if (!_isPaused)
                return false;

            _isPaused = false;
            AudioSettingsService.SetPauseDucked(false);
            CombatAudioHub.Play(SfxId.UiCancel);
            if (_panelRoot != null)
                _panelRoot.SetActive(false);
            ReleaseMenuTimeFreeze();

            bool isAlive = _player == null || _player.Health == null || _player.Health.IsAlive;
            bool playerAllowsInput = _player == null ||
                (isAlive && !_player.IsInScriptedSequence && !_player.IsInForcedLock);
            bool runAllowsInput = !_isReloadingScene && (_run != null
                ? (_run.IsPlaying && !_run.GameplayLocked)
                : (_runSession == null || !_runSession.IsEnded));
            if (_playerInput != null &&
                !MenuPauseState.IsPaused &&
                (_hitStop == null || !_hitStop.IsMenuPaused) &&
                playerAllowsInput &&
                runAllowsInput)
                _playerInput.enabled = true;

            return true;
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
            if (_restartButton != null)
                _restartButton.onClick.AddListener(OnRestartClicked);
            if (_restartFullRunButton != null)
                _restartFullRunButton.onClick.AddListener(OnRestartFullRunClicked);
            if (_quitButton != null)
                _quitButton.onClick.AddListener(OnQuitClicked);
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
            if (_restartButton != null)
                _restartButton.onClick.RemoveListener(OnRestartClicked);
            if (_restartFullRunButton != null)
                _restartFullRunButton.onClick.RemoveListener(OnRestartFullRunClicked);
            if (_quitButton != null)
                _quitButton.onClick.RemoveListener(OnQuitClicked);
        }

        private void OnRunFinished(LevelOutcome _) => Resume();

        private void OnRunSessionEnded() => Resume();

        private void OnResumeClicked() => Resume();

        private void OnRestartClicked() => RestartRun();

        private void OnRestartFullRunClicked() => RestartFullRun();

        private void OnQuitClicked() => QuitGame();

        private void BuildRuntimePauseOverlay()
        {
            Font displayFont = ResolveDisplayFont();
            Font bodyFont = ResolveBodyFont();

            var canvasGo = new GameObject("RunPauseCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            _runtimeCanvasRoot = canvasGo;

            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 120;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var backdrop = new GameObject("PauseBackdrop", typeof(RectTransform), typeof(Image));
            backdrop.transform.SetParent(canvasGo.transform, false);
            var backdropRt = backdrop.GetComponent<RectTransform>();
            backdropRt.anchorMin = Vector2.zero;
            backdropRt.anchorMax = Vector2.one;
            backdropRt.offsetMin = Vector2.zero;
            backdropRt.offsetMax = Vector2.zero;
            backdrop.GetComponent<Image>().color = new Color32(6, 9, 16, 198);

            bool showFullRunRestart = !string.Equals(gameObject.scene.path, RunSession.FirstStagePath, StringComparison.Ordinal);
            float cardHeight = showFullRunRestart ? 430f : 356f;

            var cardBorder = new GameObject("PauseCardBorder", typeof(RectTransform), typeof(Image));
            cardBorder.transform.SetParent(backdrop.transform, false);
            var borderRt = cardBorder.GetComponent<RectTransform>();
            borderRt.anchorMin = new Vector2(0.5f, 0.5f);
            borderRt.anchorMax = new Vector2(0.5f, 0.5f);
            borderRt.sizeDelta = new Vector2(468f, cardHeight + 6f);
            cardBorder.GetComponent<Image>().color = new Color32(198, 158, 76, 225);

            var card = new GameObject("PauseCard", typeof(RectTransform), typeof(Image));
            card.transform.SetParent(cardBorder.transform, false);
            var cardRt = card.GetComponent<RectTransform>();
            cardRt.anchorMin = Vector2.zero;
            cardRt.anchorMax = Vector2.one;
            cardRt.offsetMin = new Vector2(3f, 3f);
            cardRt.offsetMax = new Vector2(-3f, -3f);
            card.GetComponent<Image>().color = new Color32(15, 20, 31, 245);

            var titleGo = new GameObject("TitleText", typeof(RectTransform), typeof(Text));
            titleGo.transform.SetParent(card.transform, false);
            var titleRt = titleGo.GetComponent<RectTransform>();
            titleRt.anchorMin = new Vector2(0f, 1f);
            titleRt.anchorMax = new Vector2(1f, 1f);
            titleRt.pivot = new Vector2(0.5f, 1f);
            titleRt.anchoredPosition = new Vector2(0f, -26f);
            titleRt.sizeDelta = new Vector2(-40f, 52f);
            var titleText = titleGo.GetComponent<Text>();
            titleText.text = "TẠM DỪNG";
            titleText.font = displayFont;
            titleText.fontSize = 36;
            titleText.fontStyle = FontStyle.Bold;
            titleText.alignment = TextAnchor.MiddleCenter;
            titleText.color = new Color32(236, 198, 112, 255);

            float nextY = -104f;
            _resumeButton = CreateRuntimeButton(card.transform, "ResumeButton", "Tiếp tục", bodyFont, nextY, primary: true);
            nextY -= 72f;
            _restartButton = CreateRuntimeButton(card.transform, "RestartStageButton", "Chơi lại màn này", bodyFont, nextY, primary: false);
            nextY -= 72f;
            if (showFullRunRestart)
            {
                _restartFullRunButton = CreateRuntimeButton(card.transform, "RestartFullRunButton", "Chơi lại từ đầu", bodyFont, nextY, primary: false);
                nextY -= 72f;
            }
            _quitButton = CreateRuntimeButton(card.transform, "QuitButton", "Thoát game", bodyFont, nextY, primary: false);

            _panelRoot = backdrop;
        }

        private static Button CreateRuntimeButton(
            Transform parent,
            string name,
            string label,
            Font font,
            float anchoredY,
            bool primary)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, anchoredY);
            rt.sizeDelta = new Vector2(360f, 56f);

            var img = go.GetComponent<Image>();
            img.color = primary ? new Color32(128, 34, 46, 240) : new Color32(28, 37, 54, 240);

            var button = go.GetComponent<Button>();
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color32(236, 212, 160, 255);
            colors.selectedColor = new Color32(246, 218, 152, 255);
            colors.pressedColor = new Color32(180, 150, 102, 255);
            button.colors = colors;

            var textGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(go.transform, false);
            var textRt = textGo.GetComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(12f, 4f);
            textRt.offsetMax = new Vector2(-12f, -4f);

            var text = textGo.GetComponent<Text>();
            text.text = label;
            text.font = font;
            text.fontSize = 24;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color32(242, 244, 248, 255);

            return button;
        }

        private static Font ResolveDisplayFont()
        {
            Font catalogFont = HudFontCatalog.LoadDisplayFont();
            if (catalogFont != null)
                return catalogFont;

#if !UNITY_WEBGL
            s_fallbackDisplayFont ??= Font.CreateDynamicFontFromOSFont(AllowedSerifFallbacks, 32);
#endif
            return s_fallbackDisplayFont;
        }

        private static Font ResolveBodyFont()
        {
            Font catalogFont = HudFontCatalog.LoadBodyFont();
            if (catalogFont != null)
                return catalogFont;

#if !UNITY_WEBGL
            s_fallbackBodyFont ??= Font.CreateDynamicFontFromOSFont(AllowedSerifFallbacks, 24);
#endif
            return s_fallbackBodyFont;
        }
    }
}
