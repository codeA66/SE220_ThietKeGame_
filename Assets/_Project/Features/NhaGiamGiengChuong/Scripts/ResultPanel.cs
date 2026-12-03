using System;
using UnityEngine;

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

        private int _showCount;
        private LevelOutcome? _displayedOutcome;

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
            if (_panelRoot != null)
                _panelRoot.SetActive(false);
            if (isActiveAndEnabled)
                Subscribe();
        }

        private void Awake()
        {
            if (_panelRoot != null && (_run == null || !_run.HasOutcome))
                _panelRoot.SetActive(false);
        }

        private void OnEnable()
        {
            Subscribe();
            if (_run != null && _run.HasOutcome && _showCount == 0)
                OnRunFinished(_run.Outcome);
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnRunFinished(LevelOutcome outcome)
        {
            _showCount++;
            _displayedOutcome = outcome;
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

                _subtitleText.text = route != null || unlockedReserve ? $"<size=21>{details}</size>" : details;
            }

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
