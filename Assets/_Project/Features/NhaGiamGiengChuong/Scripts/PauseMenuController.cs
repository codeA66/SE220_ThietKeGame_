using System;
using DeadCells.Combat;
using DeadCells.Player;
using UnityEngine;
using UnityEngine.InputSystem;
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
        private static Font s_menuFont;

        private bool _isPaused;
        private bool _subscribed;
        private GameObject _styledPanelRoot;

        public bool IsPaused => _isPaused;
        public bool CanPause =>
            _run != null &&
            _run.IsPlaying &&
            (_player == null || ((_player.RunStats == null || !_player.RunStats.IsChoosing) && !_player.IsInScriptedSequence));

        public Action QuitHandler { get; set; }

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
            Unsubscribe();
            _run = run;
            _player = player;
            _playerInput = playerInput;
            _hitStop = hitStop;
            _panelRoot = panelRoot;
            _resumeButton = resumeButton;
            _restartButton = restartButton;
            _quitButton = quitButton;
            _isPaused = false;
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
            _styledPanelRoot = _panelRoot;

            Font font = MenuFont();
            var backdrop = _panelRoot.GetComponent<Image>();
            if (backdrop != null)
                backdrop.color = new Color(Obsidian.r, Obsidian.g, Obsidian.b, 0.90f);

            Transform cardBorder = _panelRoot.transform.Find("CardBorder");
            Transform cardFill = cardBorder != null ? cardBorder.Find("CardFill") : null;
            if (cardBorder != null && cardBorder.TryGetComponent(out Image borderImage))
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
                text.font = font;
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
            text.font = MenuFont();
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

        private static Font MenuFont()
        {
            if (s_menuFont == null)
            {
                s_menuFont = Font.CreateDynamicFontFromOSFont(
                    new[] { "Georgia", "Palatino Linotype", "Cambria", "Times New Roman" }, 16);
                if (s_menuFont == null)
                    s_menuFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            return s_menuFont;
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
            if (_isPaused)
            {
                _isPaused = false;
                if (_hitStop != null)
                    _hitStop.SetMenuPaused(false);
                else
                    Time.timeScale = 1f;
                if (_playerInput != null &&
                    (_hitStop == null || !_hitStop.IsMenuPaused) &&
                    (_run == null || (_run.IsPlaying && !_run.GameplayLocked)))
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
            if (_panelRoot != null)
                _panelRoot.SetActive(true);
            if (_playerInput != null)
                _playerInput.enabled = false;
            if (_hitStop != null)
                _hitStop.SetMenuPaused(true);
            else
                Time.timeScale = 0f;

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
            if (_panelRoot != null)
                _panelRoot.SetActive(false);
            if (_hitStop != null)
                _hitStop.SetMenuPaused(false);
            else
                Time.timeScale = 1f;

            if (_playerInput != null &&
                (_hitStop == null || !_hitStop.IsMenuPaused) &&
                (_run == null || (_run.IsPlaying && !_run.GameplayLocked)))
                _playerInput.enabled = true;

            return true;
        }

        public bool RestartRun()
        {
            if (_run == null || !_run.IsPlaying)
                return false;

            Resume();
            return _run.TryRestartFromPause();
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
            if (_resumeButton != null)
                _resumeButton.onClick.AddListener(OnResumeClicked);
            if (_restartButton != null)
                _restartButton.onClick.AddListener(OnRestartClicked);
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
            if (_resumeButton != null)
                _resumeButton.onClick.RemoveListener(OnResumeClicked);
            if (_restartButton != null)
                _restartButton.onClick.RemoveListener(OnRestartClicked);
            if (_quitButton != null)
                _quitButton.onClick.RemoveListener(OnQuitClicked);
        }

        private void OnRunFinished(LevelOutcome _) => Resume();

        private void OnResumeClicked() => Resume();

        private void OnRestartClicked() => RestartRun();

        private void OnQuitClicked() => QuitGame();
    }
}
