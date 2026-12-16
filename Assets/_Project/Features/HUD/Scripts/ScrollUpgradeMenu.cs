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
        private int _pendingPrice;
        private string _defaultChoiceHint;

        private void Start() => Bind();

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
                option.RenderPreview(_stats, _player.Health.Max);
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
    }
}
