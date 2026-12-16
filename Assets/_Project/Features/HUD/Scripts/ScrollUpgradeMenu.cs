using System.Collections;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeadCells.HUD
{
    public sealed class ScrollUpgradeMenu : MonoBehaviour
    {
        [SerializeField] private PlayerController _player;
        [SerializeField] private HitStop _gameplayTime;
        [SerializeField] private GameObject _panel;
        [SerializeField] private StatUpgradeOption[] _options;
        [SerializeField] private ScrollPickupPresentation _presentation;
        [SerializeField] private Text _choiceHint;

        private PlayerRunStats _stats;
        private PlayerInputReader _playerInput;
        private Coroutine _reveal;
        private bool _hasPause;
        private bool _hasHitStopPause;
        private bool _disabledPlayerInput;
        private bool _windowStyled;
        private int _pendingPrice;
        private string _defaultChoiceHint;

        private void Start()
        {
            StyleChoiceWindow();
            Bind();
        }

        private void OnEnable()
        {
            if (_player != null && _player.RunStats != null)
                Bind();
        }

        private void OnDisable()
        {
            if (_stats != null)
            {
                _stats.ChoiceOpened -= Open;
                _stats.Changed -= RefreshLevels;
                _stats.CancelChoice();
                _stats = null;
                Close(false);
            }
            else if (_hasPause || _disabledPlayerInput || _reveal != null)
            {
                Close(false);
            }
        }

        public void ChooseBrutality() => Choose(CombatStat.Brutality);
        public void ChooseTactics() => Choose(CombatStat.Tactics);
        public void ChooseSurvival() => Choose(CombatStat.Survival);

        private void Update()
        {
            if (_pendingPrice == 0)
                return;

            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
                Gamepad.current?.buttonEast.wasPressedThisFrame == true)
            {
                if (_stats != null && _stats.CancelChoice())
                    Close(false);
            }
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
            _pendingPrice = pickup.GoldCost;
            if (_pendingPrice > 0 && _choiceHint != null)
            {
                _defaultChoiceHint = _choiceHint.text;
                UpdatePaidHint();
            }

            foreach (var option in _options)
                option.RenderPreview(_stats, _player.Health.Current, _player.Health.Max);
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
            _panel.SetActive(true);
            _options[0].Button.Select();
        }

        private void Close(bool completed)
        {
            if (_reveal != null)
                StopCoroutine(_reveal);
            _reveal = null;
            if (_panel != null)
                _panel.SetActive(false);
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
                if (_pendingPrice > 0)
                    UpdatePaidHint();
                return;
            }

            Close(true);
            if (_presentation != null)
                _presentation.Confirm(stat);
        }

        private void UpdatePaidHint()
        {
            if (_choiceHint == null)
                return;

            _choiceHint.text = Wallet.Gold < _pendingPrice
                ? $"Cần {_pendingPrice} vàng · Esc/B để hủy"
                : $"Giá: {_pendingPrice} vàng · Esc/B để hủy";
        }

        private void RefreshLevels()
        {
            foreach (var option in _options)
                option.RenderLevel(_stats);
        }

        private void StyleChoiceWindow()
        {
            if (_windowStyled || _panel == null)
                return;

            Transform panelTransform = _panel.transform.Find("Upgrade panel");
            if (panelTransform == null)
                return;
            _windowStyled = true;

            var backdrop = _panel.GetComponent<Image>();
            if (backdrop != null)
                backdrop.color = new Color(0.015f, 0.02f, 0.03f, 0.84f);

            var panelImage = panelTransform.GetComponent<Image>();
            if (panelImage != null)
            {
                panelImage.color = new Color32(16, 19, 28, 248);
                panelImage.raycastTarget = false;
            }

            var frame = panelTransform.GetComponent<Outline>() ?? panelTransform.gameObject.AddComponent<Outline>();
            frame.effectColor = new Color32(176, 138, 64, 205);
            frame.effectDistance = new Vector2(2f, -2f);

            StyleHeaderText(panelTransform.Find("Title")?.GetComponent<Text>(), 30, new Color32(236, 190, 86, 255));
            StyleHeaderText(panelTransform.Find("Instruction")?.GetComponent<Text>(), 20, new Color32(226, 212, 184, 255));

            if (panelTransform.Find("HeaderDivider") == null)
            {
                var lineGo = new GameObject("HeaderDivider", typeof(RectTransform), typeof(Image));
                lineGo.transform.SetParent(panelTransform, false);
                var lineRect = (RectTransform)lineGo.transform;
                lineRect.anchorMin = lineRect.anchorMax = new Vector2(0.5f, 0.5f);
                lineRect.anchoredPosition = new Vector2(0f, 140f);
                lineRect.sizeDelta = new Vector2(480f, 2f);
                var line = lineGo.GetComponent<Image>();
                line.color = new Color32(176, 138, 64, 180);
                line.raycastTarget = false;

                var gemGo = new GameObject("HeaderGem", typeof(RectTransform), typeof(Image));
                gemGo.transform.SetParent(panelTransform, false);
                var gemRect = (RectTransform)gemGo.transform;
                gemRect.anchorMin = gemRect.anchorMax = new Vector2(0.5f, 0.5f);
                gemRect.anchoredPosition = new Vector2(0f, 140f);
                gemRect.sizeDelta = new Vector2(9f, 9f);
                gemRect.localRotation = Quaternion.Euler(0f, 0f, 45f);
                var gem = gemGo.GetComponent<Image>();
                gem.color = new Color32(236, 190, 86, 255);
                gem.raycastTarget = false;
            }
        }

        private static readonly string[] AllowedHeaderSerifFonts = { "Georgia", "Palatino Linotype", "Cambria" };

        private static Font ResolveHeaderFont(int size)
        {
            Font font = size >= 26
                ? HudFontCatalog.LoadDisplayFont() ?? HudFontCatalog.LoadBodyFont()
                : HudFontCatalog.LoadBodyFont() ?? HudFontCatalog.LoadDisplayFont();
#if !UNITY_WEBGL
            if (font == null)
                font = Font.CreateDynamicFontFromOSFont(AllowedHeaderSerifFonts, size);
#endif
            return font;
        }

        private static void StyleHeaderText(Text text, int size, Color color)
        {
            if (text == null)
                return;

            Font headerFont = ResolveHeaderFont(size);
            if (headerFont != null)
                text.font = headerFont;
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.color = color;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = Mathf.Max(14, size - 6);
            text.resizeTextMaxSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            if (!text.TryGetComponent(out Shadow _))
            {
                var shadow = text.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
                shadow.effectDistance = new Vector2(1f, -2f);
            }
        }
    }
}
