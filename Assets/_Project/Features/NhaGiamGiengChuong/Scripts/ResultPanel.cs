using System;
using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.NhaGiamGiengChuong
{
    /// <summary>
    /// uGUI result overlay controller. Stays active on its root GameObject to receive LevelRunController.Finished,
    /// toggles only its visual PanelRoot and offers the action for the final outcome and exit.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ResultPanel : MonoBehaviour
    {
        public const string WinTitle = "Thắng";
        public const string LossTitle = "Thua";
        public const string StageCompleteTitle = "Xong chặng 1";
        public const string ContinueLabel = "Tiếp tục";
        private static readonly Color WinTitleColor = new Color(1f, 0.86f, 0.35f, 1f);
        private static readonly Color LossTitleColor = new Color(0.95f, 0.28f, 0.28f, 1f);

        [SerializeField] private LevelRunController _run;
        [SerializeField] private GameObject _panelRoot;
        [SerializeField] private UnityEngine.UI.Text _titleText;
        [SerializeField] private UnityEngine.UI.Text _subtitleText;
        [SerializeField] private UnityEngine.UI.Button _replayButton;

        [Tooltip("Seconds after death before the panel appears; long enough to see the scarf get shredded.")]
        [SerializeField, Min(0f)] private float _lossRevealDelay = 2.5f;

        private int _showCount;
        private LevelOutcome? _displayedOutcome;
        private bool _pendingReveal;
        private LevelOutcome _pendingOutcome;
        private string _pendingActionLabel;
        private float _revealElapsedUnscaled;

        public LevelRunController Run => _run;
        public GameObject PanelRoot => _panelRoot;
        public UnityEngine.UI.Text TitleText => _titleText;
        public UnityEngine.UI.Text SubtitleText => _subtitleText;
        public UnityEngine.UI.Button ReplayButton => _replayButton;
        public bool IsVisible => _panelRoot != null && _panelRoot.activeSelf;
        public int ShowCount => _showCount;
        public LevelOutcome? DisplayedOutcome => _displayedOutcome;

        public event Action<LevelOutcome> PanelShown;

        public void Configure(
            LevelRunController run,
            GameObject panelRoot,
            UnityEngine.UI.Text titleText,
            UnityEngine.UI.Button replayButton,
            UnityEngine.UI.Text subtitleText = null)
        {
            Unsubscribe();
            _run = run;
            _panelRoot = panelRoot;
            _titleText = titleText;
            _subtitleText = subtitleText;
            _replayButton = replayButton;
            _showCount = 0;
            _displayedOutcome = null;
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

        private void ApplyResponsiveStyle()
        {
            if (_panelRoot == null)
                return;

            SetCenteredRect(_panelRoot.transform.Find("CardBorder") as RectTransform, new Vector2(860f, 440f), Vector2.zero);
            var fill = _panelRoot.transform.Find("CardBorder/CardFill");
            SetCenteredRect(fill as RectTransform, new Vector2(852f, 432f), Vector2.zero);
            SetCenteredRect(fill != null ? fill.Find("TitleText") as RectTransform : null, new Vector2(740f, 96f), new Vector2(0f, 136f));
            SetCenteredRect(fill != null ? fill.Find("Divider") as RectTransform : null, new Vector2(640f, 2f), new Vector2(0f, 70f));
            SetCenteredRect(fill != null ? fill.Find("SubtitleText") as RectTransform : null, new Vector2(780f, 156f), new Vector2(0f, -28f));
            SetCenteredRect(fill != null ? fill.Find("ReplayButton") as RectTransform : null, new Vector2(320f, 68f), new Vector2(0f, -168f));

            if (_titleText != null)
            {
                _titleText.resizeTextForBestFit = true;
                _titleText.resizeTextMinSize = 36;
                _titleText.resizeTextMaxSize = 64;
                _titleText.color = new Color32(236, 190, 86, 255);
            }
            if (_subtitleText != null)
            {
                _subtitleText.alignment = TextAnchor.MiddleCenter;
                _subtitleText.resizeTextForBestFit = true;
                _subtitleText.resizeTextMinSize = 16;
                _subtitleText.resizeTextMaxSize = 24;
                _subtitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
                _subtitleText.verticalOverflow = VerticalWrapMode.Overflow;
                _subtitleText.color = new Color32(226, 212, 184, 255);
            }
            if (_replayButton != null)
            {
                var colors = _replayButton.colors;
                colors.normalColor = new Color32(48, 40, 36, 255);
                colors.highlightedColor = new Color32(236, 190, 86, 255);
                colors.selectedColor = colors.highlightedColor;
                colors.pressedColor = new Color32(150, 16, 26, 255);
                colors.fadeDuration = 0.12f;
                _replayButton.colors = colors;
                _replayButton.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            }
        }

        private static void SetCenteredRect(RectTransform rect, Vector2 size, Vector2 position)
        {
            if (rect == null)
                return;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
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
        }

        private void Update()
        {
            if (!_pendingReveal)
                return;

            _revealElapsedUnscaled += Mathf.Max(0f, Time.unscaledDeltaTime);
            if (_revealElapsedUnscaled < _lossRevealDelay)
                return;

            LevelOutcome outcome = _pendingOutcome;
            string actionLabel = _pendingActionLabel;
            ClearPendingReveal();
            Reveal(outcome, actionLabel);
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

            if (_subtitleText != null)
            {
                string elapsed = FormatTime(_run != null ? _run.ElapsedRunSeconds : 0);
                string exitId = _run?.CompletedExitId;
                string route = exitId switch
                {
                    LevelRunController.MainExitId => "Lối chính",
                    LevelRunController.SewerExitId => "Toxic Sewers",
                    LevelRunController.PromenadeExitId => "Promenade of the Condemned",
                    _ => null
                };
                int? bestSeconds = route != null ? _run.BestClearSecondsForExit(exitId) : _run?.BestClearSeconds;
                string best = bestSeconds.HasValue ? FormatTime(bestSeconds.Value) : "—";
                string recordLabel = route != null ? "Kỷ lục tuyến" : "Kỷ lục";
                string details = $"Thời gian {elapsed}  •  {recordLabel} {best}  •  {actionLabel} [R]/Enter";
                bool unlockedReserve = _run?.UnlockedSupplyReserveThisRun == true;
                if (route != null)
                    details = $"Lối ra · {route}\n{details}";
                if (unlockedReserve)
                    details += "\nĐã mở Dự trữ tiếp tế. Rương hồi máu thêm 1 lượt từ lần sau.";

                _subtitleText.text = details;
            }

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

            if (_replayButton != null)
            {
                var label = _replayButton.GetComponentInChildren<UnityEngine.UI.Text>(true);
                if (label != null)
                    label.text = actionLabel;
                _replayButton.interactable = true;
                _replayButton.Select();
            }

            PanelShown?.Invoke(outcome);
        }

        private static string FormatTime(int totalSeconds) => $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";

        private void OnReplayClicked()
        {
            if (_run != null && _run.TryResultAction() && _replayButton != null)
                _replayButton.interactable = false;
        }

        private void Subscribe()
        {
            if (_run != null)
                _run.Finished += OnRunFinished;
            if (_replayButton != null)
                _replayButton.onClick.AddListener(OnReplayClicked);
        }

        private void Unsubscribe()
        {
            if (_run != null)
                _run.Finished -= OnRunFinished;
            if (_replayButton != null)
                _replayButton.onClick.RemoveListener(OnReplayClicked);
        }
    }
}
