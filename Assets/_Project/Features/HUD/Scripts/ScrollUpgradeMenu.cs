using System.Collections;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeadCells.HUD
{
    public sealed class ScrollUpgradeMenu : MonoBehaviour
    {
        private const float ReferenceWidth = 1920f;
        private const float ReferenceHeight = 1080f;
        private const int ScrollCanvasSortingOrder = 90;
        private const float EntranceDuration = 0.15f; // Dead Cells TierSelect TBurnIn 150ms

        private static int s_openPanelCount;
        public static bool IsAnyPanelOpen => s_openPanelCount > 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            s_openPanelCount = 0;
        }

        private static readonly Color WarmObsidianScrim = new Color(0.03f, 0.022f, 0.035f, 0.86f);

        [SerializeField] private PlayerController _player;
        [SerializeField] private HitStop _gameplayTime;
        [SerializeField] private GameObject _panel;
        [SerializeField] private StatUpgradeOption[] _options;
        [SerializeField] private ScrollPickupPresentation _presentation;
        [SerializeField] private Text _choiceHint;

        private PlayerRunStats _stats;
        private PlayerInputReader _playerInput;
        private Coroutine _reveal;
        private RectTransform _upgradePanelRect;
        private Text _footerControlsText;
        private MenuFocusGuard _focusGuard;
        private bool _hasPause;
        private bool _hasHitStopPause;
        private bool _disabledPlayerInput;
        private bool _windowStyled;
        private bool _deviceSubscribed;
        private bool _countedOpen;
        private int _pendingPrice;
        private string _defaultChoiceHint;
        private float _entranceElapsed = EntranceDuration;

        private void Start()
        {
            StyleChoiceWindow();
            Bind();
        }

        private void OnEnable()
        {
            InputPromptGlyphProvider.EnsureListening();
            SubscribeDeviceChanges();
            if (_player != null && _player.RunStats != null)
                Bind();
        }

        private void OnDisable()
        {
            UnsubscribeDeviceChanges();
            if (_stats != null)
            {
                _stats.ChoiceOpened -= Open;
                _stats.Changed -= RefreshLevels;
                _stats.CancelChoice();
                _stats = null;
                Close(false);
            }
            else if (_hasPause || _disabledPlayerInput || _reveal != null || _countedOpen)
            {
                Close(false);
            }
        }

        private void OnDestroy()
        {
            ReleaseOpenPanelCount();
        }

        private void ReleaseOpenPanelCount()
        {
            if (!_countedOpen)
                return;
            _countedOpen = false;
            s_openPanelCount = Mathf.Max(0, s_openPanelCount - 1);
        }

        public void ChooseBrutality() => Choose(CombatStat.Brutality);
        public void ChooseTactics() => Choose(CombatStat.Tactics);
        public void ChooseSurvival() => Choose(CombatStat.Survival);

        /// <summary>Returns the single currently active option card, or null if none is selected.</summary>
        public StatUpgradeOption ActiveOption
        {
            get
            {
                if (_options == null)
                    return null;
                for (int i = 0; i < _options.Length; i++)
                {
                    if (_options[i] != null && _options[i].IsSelected)
                        return _options[i];
                }
                return null;
            }
        }

        /// <summary>Counts how many cards currently render active focus chrome (strictly &lt;= 1).</summary>
        public int SelectedVisualCount
        {
            get
            {
                if (_options == null)
                    return 0;
                int count = 0;
                for (int i = 0; i < _options.Length; i++)
                {
                    if (_options[i] != null && (_options[i].IsSelected || _options[i].IsFocusBadgeVisible))
                        count++;
                }
                return count;
            }
        }

        public void SelectOption(StatUpgradeOption option)
        {
            if (option == null || option.Button == null)
                return;

            NotifyOptionSelected(option);
            if (EventSystem.current != null && option.Button.gameObject.activeInHierarchy && option.Button.interactable)
                EventSystem.current.SetSelectedGameObject(option.Button.gameObject);
            else
                option.Button.Select();
        }

        internal void NotifyOptionSelected(StatUpgradeOption active)
        {
            if (_options == null)
                return;

            for (int i = 0; i < _options.Length; i++)
            {
                StatUpgradeOption opt = _options[i];
                if (opt != null)
                    opt.SetSelectedVisual(opt == active);
            }
        }

        private void Update()
        {
            if (_upgradePanelRect != null && _panel != null && _panel.activeSelf && _entranceElapsed < EntranceDuration)
            {
                _entranceElapsed = Mathf.Min(EntranceDuration, _entranceElapsed + Time.unscaledDeltaTime);
                float t = _entranceElapsed / EntranceDuration;
                float eased = 1f - (1f - t) * (1f - t);
                _upgradePanelRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(42f, 0f, eased));
                float scale = Mathf.Lerp(0.96f, 1f, eased);
                _upgradePanelRect.localScale = new Vector3(scale, scale, 1f);
            }

            if (_pendingPrice == 0 || _panel == null || !_panel.activeSelf)
                return;

            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
                Gamepad.current?.buttonEast.wasPressedThisFrame == true)
            {
                InputPromptGlyphProvider.ConsumeUiCancelFrame();
                if (_stats != null && _stats.CancelChoice())
                {
                    CombatAudioHub.Play(SfxId.UiCancel);
                    Close(false);
                }
            }
        }

        private void SubscribeDeviceChanges()
        {
            if (_deviceSubscribed)
                return;
            InputPromptGlyphProvider.DeviceChanged += OnInputDeviceChanged;
            _deviceSubscribed = true;
        }

        private void UnsubscribeDeviceChanges()
        {
            if (!_deviceSubscribed)
                return;
            InputPromptGlyphProvider.DeviceChanged -= OnInputDeviceChanged;
            _deviceSubscribed = false;
        }

        private void OnInputDeviceChanged(bool _)
        {
            RefreshFooterControls();
            if (_pendingPrice > 0)
                UpdatePaidHint();
        }

        private void Bind()
        {
            if (_stats != null || _player == null || _player.RunStats == null)
                return;

            _playerInput = _player.GetComponent<PlayerInputReader>();
            _stats = _player.RunStats;
            _stats.ChoiceOpened += Open;
            _stats.Changed += RefreshLevels;
            RefreshLevels();
        }

        private void Open(PowerScrollPickup pickup)
        {
            StyleChoiceWindow();
            _pendingPrice = pickup.GoldCost;
            if (_pendingPrice > 0 && _choiceHint != null)
            {
                _defaultChoiceHint = _choiceHint.text;
                UpdatePaidHint();
            }

            if (_options != null)
            {
                foreach (var option in _options)
                {
                    if (option != null)
                        option.RenderPreview(_stats, _player.Health.Current, _player.Health.Max);
                }
            }

            if (_playerInput == null && _player != null)
                _playerInput = _player.GetComponent<PlayerInputReader>();
            if (_playerInput != null && _playerInput.enabled)
            {
                _playerInput.enabled = false;
                _disabledPlayerInput = true;
            }
            if (!_hasPause)
            {
                MenuPauseState.Acquire();
                _hasPause = true;
                if (_gameplayTime != null && _gameplayTime.isActiveAndEnabled)
                {
                    _gameplayTime.SetMenuPaused(true);
                    _hasHitStopPause = true;
                }
                else
                {
                    Time.timeScale = 0f;
                }
            }
            if (_pendingPrice > 0)
                ShowPanel();
            else
                _reveal = StartCoroutine(Reveal(pickup));
        }

        private IEnumerator Reveal(PowerScrollPickup pickup)
        {
            if (_presentation != null)
                yield return _presentation.Play(pickup);

            ShowPanel();
            _reveal = null;
        }

        private void ShowPanel()
        {
            StyleChoiceWindow();
            RefreshFooterControls();

            if (_panel != null)
            {
                _panel.SetActive(true);
                if (!_countedOpen)
                {
                    _countedOpen = true;
                    s_openPanelCount++;
                }

                // Unity uGUI ignores nested Canvas.overrideSorting = true while inactive;
                // re-apply immediately after activation so ScrollUpgradeMenu (90) strictly clears Minimap (15/80).
                EnforceScrollCanvasSettings();
                Canvas.ForceUpdateCanvases();
            }

            _entranceElapsed = 0f;
            if (_upgradePanelRect != null)
            {
                _upgradePanelRect.anchoredPosition = new Vector2(0f, 42f);
                _upgradePanelRect.localScale = new Vector3(0.96f, 0.96f, 1f);
            }

            Button firstButton = (_options != null && _options.Length > 0 && _options[0] != null)
                ? _options[0].Button
                : null;

            if (_options != null)
            {
                for (int i = 0; i < _options.Length; i++)
                {
                    if (_options[i] != null)
                    {
                        _options[i].BindMenu(this);
                        _options[i].ResetFocusVisual();
                    }
                }
            }

            if (_panel != null && firstButton != null)
            {
                _focusGuard = MenuFocusGuard.Attach(_panel, firstButton);
                _focusGuard?.RestoreFocusNow();
                if (EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(firstButton.gameObject);
                else
                    firstButton.Select();
                NotifyOptionSelected(_options[0]);
            }
        }

        private void Close(bool completed)
        {
            if (_reveal != null)
                StopCoroutine(_reveal);
            _reveal = null;
            if (_panel != null)
                _panel.SetActive(false);
            ReleaseOpenPanelCount();
            if (_upgradePanelRect != null)
            {
                _upgradePanelRect.anchoredPosition = Vector2.zero;
                _upgradePanelRect.localScale = Vector3.one;
            }
            if (_pendingPrice > 0 && _choiceHint != null)
                _choiceHint.text = _defaultChoiceHint;
            _pendingPrice = 0;
            if (_presentation != null)
                _presentation.Finish(completed);
            if (_hasPause)
            {
                _hasPause = false;
                MenuPauseState.Release();
                if (_hasHitStopPause)
                {
                    _hasHitStopPause = false;
                    if (_gameplayTime != null && _gameplayTime.isActiveAndEnabled)
                        _gameplayTime.SetMenuPaused(false);
                    else if (!MenuPauseState.IsPaused)
                        Time.timeScale = 1f;
                }
                else if (!MenuPauseState.IsPaused)
                {
                    Time.timeScale = 1f;
                }
            }
            if (_disabledPlayerInput)
            {
                _disabledPlayerInput = false;
                bool isAlive = _player != null && (_player.Health == null || _player.Health.IsAlive);
                if (_playerInput != null &&
                    _player != null &&
                    _player.enabled &&
                    isAlive &&
                    !_player.IsInScriptedSequence &&
                    !_player.IsInForcedLock &&
                    !MenuPauseState.IsPaused &&
                    (_gameplayTime == null || !_gameplayTime.IsMenuPaused))
                {
                    _playerInput.enabled = true;
                }
            }
        }

        private void Choose(CombatStat stat)
        {
            if (_stats == null || !_stats.TryChoose(stat))
            {
                CombatAudioHub.Play(SfxId.UiCancel);
                if (_pendingPrice > 0)
                    UpdatePaidHint();
                return;
            }

            CombatAudioHub.Play(SfxId.UiConfirm);
            Close(true);
            if (_presentation != null)
                _presentation.Confirm(stat);
        }

        private void UpdatePaidHint()
        {
            if (_choiceHint == null)
                return;

            string cancelBadge = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Cancel);
            _choiceHint.text = Wallet.Gold < _pendingPrice
                ? $"Cần {_pendingPrice} vàng · {cancelBadge} Hủy"
                : $"Giá: {_pendingPrice} vàng · {cancelBadge} Hủy";
        }

        private void RefreshFooterControls()
        {
            if (_footerControlsText == null)
                return;

            string confirmBadge = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Confirm);
            string navBadge = InputPromptGlyphProvider.IsGamepadActive ? "[D-Pad / Stick]" : "[← / →]";
            if (_pendingPrice > 0)
            {
                string cancelBadge = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Cancel);
                _footerControlsText.text = $"{navBadge} Di chuyển   ·   {confirmBadge} Chọn   ·   {cancelBadge} Hủy";
            }
            else
            {
                _footerControlsText.text = $"{navBadge} Di chuyển   ·   {confirmBadge} Chọn nâng cấp";
            }
        }

        private void RefreshLevels()
        {
            if (_options == null)
                return;

            foreach (var option in _options)
                option?.RenderLevel(_stats);
        }

        private void StyleChoiceWindow()
        {
            if (_windowStyled || _panel == null)
                return;

            EnforceScrollCanvasSettings();

            Transform panelTransform = _panel.transform.Find("Upgrade panel");
            if (panelTransform == null)
                return;
            _windowStyled = true;

            // Warm obsidian backdrop scrim on BOTH free & paid scrolls.
            Image backdrop = _panel.GetComponent<Image>() ?? _panel.AddComponent<Image>();
            backdrop.color = WarmObsidianScrim;
            backdrop.raycastTarget = true;

            // Center Upgrade panel at (0, 0), size 1320x700 with VaultA 9-slice Gothic chrome.
            _upgradePanelRect = panelTransform as RectTransform;
            if (_upgradePanelRect != null)
            {
                _upgradePanelRect.anchorMin = new Vector2(0.5f, 0.5f);
                _upgradePanelRect.anchorMax = new Vector2(0.5f, 0.5f);
                _upgradePanelRect.pivot = new Vector2(0.5f, 0.5f);
                _upgradePanelRect.anchoredPosition = Vector2.zero;
                _upgradePanelRect.sizeDelta = new Vector2(1320f, 700f);
            }

            if (panelTransform.TryGetComponent(out Outline legacyOutline))
                legacyOutline.enabled = false;

            Image panelImage = panelTransform.GetComponent<Image>() ?? panelTransform.gameObject.AddComponent<Image>();
            panelImage.color = GothicUiChrome.DeadCellsSlatePanel;
            panelImage.raycastTarget = false;

            Transform existingFrame = panelTransform.Find("GothicFrame");
            GameObject frameGo = existingFrame != null
                ? existingFrame.gameObject
                : new GameObject("GothicFrame", typeof(RectTransform), typeof(Image));
            if (existingFrame == null)
                frameGo.transform.SetParent(panelTransform, false);
            var frameRect = (RectTransform)frameGo.transform;
            frameRect.anchorMin = Vector2.zero;
            frameRect.anchorMax = Vector2.one;
            frameRect.pivot = new Vector2(0.5f, 0.5f);
            frameRect.offsetMin = Vector2.zero;
            frameRect.offsetMax = Vector2.zero;
            var frameImg = frameGo.GetComponent<Image>();
            GothicUiChrome.ApplyNineSliceFrame(frameImg, Color.white, 2.2f, raycastTarget: false);
            frameImg.fillCenter = false;

            GothicUiChrome.EnsureDeadCellsCornerFlourishes(panelTransform, new Color(0.94f, 0.78f, 0.35f, 0.72f), 0.72f);

            // Title & Instruction positioned cleanly with >= 18px gap above divider and >= 24px gap above cards.
            Text titleText = panelTransform.Find("Title")?.GetComponent<Text>();
            if (titleText != null)
            {
                StyleHeaderText(titleText, 38, GothicUiChrome.BrightGold, isTitle: true);
                PlaceCentered(titleText.rectTransform, new Vector2(0f, 294f), new Vector2(1160f, 54f));
            }

            Text instructionText = panelTransform.Find("Instruction")?.GetComponent<Text>();
            if (instructionText != null)
            {
                StyleHeaderText(instructionText, 21, GothicUiChrome.Bone, isTitle: false);
                PlaceCentered(instructionText.rectTransform, new Vector2(0f, 240f), new Vector2(1160f, 34f));
            }

            // Replace legacy HeaderDivider + colliding rotated HeaderGem with clean GothicUiChrome hairline divider.
            Transform legacyGem = panelTransform.Find("HeaderGem");
            if (legacyGem != null)
                legacyGem.gameObject.SetActive(false);

            Transform legacyDivider = panelTransform.Find("HeaderDivider");
            if (legacyDivider != null)
                legacyDivider.gameObject.SetActive(false);

            RectTransform dividerRect = GothicUiChrome.CreateHairlineDivider(
                panelTransform,
                "GothicHeaderDivider",
                1080f,
                GothicUiChrome.TarnishedGold);
            dividerRect.anchoredPosition = new Vector2(0f, 202f);

            LayoutOptionCards();
            BuildFooterControls(panelTransform);
        }

        private void EnforceScrollCanvasSettings()
        {
            Canvas canvas = _panel.transform.parent != null
                ? _panel.transform.parent.GetComponentInParent<Canvas>(true)
                : _panel.GetComponentInParent<Canvas>(true);
            if (canvas == null)
                return;

            Canvas rootCanvas = canvas.rootCanvas != null ? canvas.rootCanvas : canvas;
            CanvasScaler scaler = rootCanvas.GetComponent<CanvasScaler>() ?? rootCanvas.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
            scaler.matchWidthOrHeight = 0.5f;

            // Keep the shared gameplay HUD root Canvas at its natural sorting order so FullMapOverlay (80)
            // always renders above PlayerHUD; isolate ScrollUpgradeMenu on its own overrideSorting Canvas (90),
            // inheriting rootCanvas.sortingLayerID & relative sortingOrder for ScreenSpaceCamera compatibility.
            Canvas panelCanvas = _panel.GetComponent<Canvas>();
            if (panelCanvas == null)
                panelCanvas = _panel.AddComponent<Canvas>();
            panelCanvas.overrideSorting = true;
            panelCanvas.sortingLayerID = rootCanvas.sortingLayerID;
            panelCanvas.sortingOrder = Mathf.Max(ScrollCanvasSortingOrder, rootCanvas.sortingOrder + ScrollCanvasSortingOrder);
            if (_panel.GetComponent<GraphicRaycaster>() == null)
                _panel.AddComponent<GraphicRaycaster>();
        }

        private void LayoutOptionCards()
        {
            if (_options == null || _options.Length == 0)
                return;

            const float cardWidth = 390f;
            const float cardHeight = 470f;
            const float cardGap = 30f;
            const float cardY = -62f; // Top edge = +173 (29px below divider at +202 >= 24px!)

            int count = _options.Length;
            float stride = cardWidth + cardGap;
            float startX = -0.5f * (count - 1) * stride;

            for (int i = 0; i < count; i++)
            {
                StatUpgradeOption option = _options[i];
                if (option == null)
                    continue;

                option.BindMenu(this);
                if (option.transform is RectTransform cardRect)
                    PlaceCentered(cardRect, new Vector2(startX + i * stride, cardY), new Vector2(cardWidth, cardHeight));

                if (option.Button != null)
                {
                    int prevIdx = (i - 1 + count) % count;
                    int nextIdx = (i + 1) % count;
                    var nav = new Navigation
                    {
                        mode = Navigation.Mode.Explicit,
                        selectOnLeft = _options[prevIdx]?.Button,
                        selectOnRight = _options[nextIdx]?.Button
                    };
                    option.Button.navigation = nav;
                }
            }
        }

        private void BuildFooterControls(Transform panelTransform)
        {
            Transform existing = panelTransform.Find("FooterControls");
            GameObject footerGo = existing != null
                ? existing.gameObject
                : new GameObject("FooterControls", typeof(RectTransform), typeof(Text));
            if (existing == null)
                footerGo.transform.SetParent(panelTransform, false);

            var footerRect = (RectTransform)footerGo.transform;
            PlaceCentered(footerRect, new Vector2(0f, -322f), new Vector2(1160f, 30f));

            _footerControlsText = footerGo.GetComponent<Text>();
            _footerControlsText.font = GothicUiChrome.ResolveBodyFont();
            _footerControlsText.fontSize = 18;
            _footerControlsText.fontStyle = FontStyle.Bold;
            _footerControlsText.color = GothicUiChrome.MutedAsh;
            _footerControlsText.alignment = TextAnchor.MiddleCenter;
            _footerControlsText.raycastTarget = false;
            RefreshFooterControls();
        }

        private static void PlaceCentered(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void StyleHeaderText(Text text, int size, Color color, bool isTitle)
        {
            if (text == null)
                return;

            text.font = isTitle ? GothicUiChrome.ResolveDisplayFont() : GothicUiChrome.ResolveBodyFont();
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.color = color;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = Mathf.Max(18, size - 6);
            text.resizeTextMaxSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            if (!text.TryGetComponent(out Shadow _))
            {
                var shadow = text.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.88f);
                shadow.effectDistance = new Vector2(1.5f, -2f);
            }
        }
    }
}
