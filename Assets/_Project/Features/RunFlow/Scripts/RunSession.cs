using System;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadCells.RunFlow
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    public sealed class RunSession : MonoBehaviour
    {
        public const string FirstStagePath = "Assets/_Project/Scenes/NhaGiamGiengChuong.unity";
        public const string SecondStagePath = "Assets/_Project/Scenes/Main_Level.unity";
        public const string ThirdStagePath = "Assets/_Project/Scenes/DeathArena.unity";

        public readonly struct StageContinuationPayload
        {
            public readonly string OriginScenePath;
            public readonly string TargetScenePath;
            public readonly PlayerController.RunProgress Progress;
            public readonly string ArrivalCinematicId;
            public readonly bool RestoreWallet;
            public readonly int WalletGold;
            public readonly int WalletGems;

            public StageContinuationPayload(
                string originScenePath,
                string targetScenePath,
                PlayerController.RunProgress progress,
                string arrivalCinematicId,
                bool restoreWallet = false,
                int walletGold = 0,
                int walletGems = 0)
            {
                OriginScenePath = originScenePath;
                TargetScenePath = targetScenePath;
                Progress = progress;
                ArrivalCinematicId = arrivalCinematicId;
                RestoreWallet = restoreWallet;
                WalletGold = Math.Max(0, walletGold);
                WalletGems = Math.Max(0, walletGems);
            }
        }

        private static readonly Func<DamageInfo, bool> BlockAllDamage = static _ => false;
        private static StageContinuationPayload? _pendingContinuation;

        [SerializeField] private Health _playerHealth;
        private string _activeScenePath;
        private StageContinuationPayload? _incomingContinuation;
        private StageContinuationPayload? _stageEntrySnapshot;
        private int _stageEntryGold;
        private int _stageEntryGems;
        private bool _stageEntryHealthNormalized;

        private string ActiveScenePath => !string.IsNullOrEmpty(_activeScenePath) ? _activeScenePath : gameObject.scene.path;

        public string RunOriginScenePath { get; private set; }
        public string RestartScenePath => !string.IsNullOrEmpty(RunOriginScenePath) ? RunOriginScenePath : ActiveScenePath;
        public string IncomingArrivalCinematicId { get; private set; }
        public bool ContinuedFromFirstStage => RunOriginScenePath == FirstStagePath && ActiveScenePath != FirstStagePath;
        public bool HasStageEntryContinuation => _stageEntrySnapshot.HasValue;

        public bool IsDefeated { get; private set; }
        public bool IsCompleted { get; private set; }
        public bool IsEnded => IsDefeated || IsCompleted;

        public event Action Defeated;
        public event Action Completed;

        public static bool TryGetNextStage(string currentScenePath, out string nextScenePath)
        {
            if (currentScenePath == FirstStagePath)
            {
                nextScenePath = SecondStagePath;
                return true;
            }

            if (currentScenePath == SecondStagePath)
            {
                nextScenePath = ThirdStagePath;
                return true;
            }

            nextScenePath = null;
            return false;
        }

        public static bool TryAdvanceStage(
            string currentScenePath,
            string runOriginScenePath,
            PlayerController.RunProgress progress,
            string arrivalCinematicId = null)
        {
            if (!TryGetNextStage(currentScenePath, out string targetScenePath)
                || progress.Stats.CurrentHealth <= 0
                || _pendingContinuation.HasValue)
                return false;

            string origin = string.IsNullOrEmpty(runOriginScenePath) ? currentScenePath : runOriginScenePath;
            _pendingContinuation = new StageContinuationPayload(origin, targetScenePath, progress, arrivalCinematicId);
            SceneManager.sceneLoaded -= OnContinuationSceneLoaded;
            SceneManager.sceneLoaded += OnContinuationSceneLoaded;
            return true;
        }

        public static bool TryStageContinuation(string originPath, PlayerController.RunProgress progress)
        {
            return originPath == FirstStagePath
                && TryAdvanceStage(FirstStagePath, FirstStagePath, progress, null);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ClearContinuation()
        {
            _pendingContinuation = null;
            SceneManager.sceneLoaded -= OnContinuationSceneLoaded;
        }

        private static void OnContinuationSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // A matching session claims the payload during Awake, before this event.
            ClearContinuation();
        }

        public static StageContinuationPayload? TakeContinuationPayload(string scenePath)
        {
            StageContinuationPayload? payload =
                _pendingContinuation.HasValue && _pendingContinuation.Value.TargetScenePath == scenePath
                    ? _pendingContinuation
                    : null;
            ClearContinuation();
            return payload;
        }

        private static PlayerController.RunProgress? TakeContinuation(string scenePath) => TakeContinuationPayload(scenePath)?.Progress;

        public void InitializeForScene(string scenePath)
        {
            _activeScenePath = scenePath ?? string.Empty;
            _incomingContinuation = TakeContinuationPayload(_activeScenePath);
            if (_incomingContinuation.HasValue)
            {
                StageContinuationPayload payload = _incomingContinuation.Value;
                if (payload.RestoreWallet)
                    Wallet.Restore(payload.WalletGold, payload.WalletGems);
                RunOriginScenePath = !string.IsNullOrEmpty(payload.OriginScenePath) ? payload.OriginScenePath : ActiveScenePath;
                IncomingArrivalCinematicId = payload.ArrivalCinematicId;
                _stageEntrySnapshot = payload;
                _stageEntryGold = Wallet.Gold;
                _stageEntryGems = Wallet.Gems;
                _stageEntryHealthNormalized = false;
            }
            else
            {
                RunOriginScenePath = ActiveScenePath;
                IncomingArrivalCinematicId = null;
                _stageEntrySnapshot = null;
                _stageEntryGold = 0;
                _stageEntryGems = 0;
                _stageEntryHealthNormalized = false;
                Wallet.Reset();
            }

            KillCounter.Reset();
        }

        private void Awake() => InitializeForScene(gameObject.scene.path);

        private void Start()
        {
            if (!_incomingContinuation.HasValue)
                return;

            PlayerController.RunProgress progress = _incomingContinuation.Value.Progress;
            _incomingContinuation = null;
            if (_playerHealth != null && _playerHealth.TryGetComponent<PlayerController>(out var player) && player.RunStats != null)
            {
                player.RestoreRunProgress(progress);
                if (_stageEntrySnapshot.HasValue)
                {
                    StageContinuationPayload entry = _stageEntrySnapshot.Value;
                    _stageEntrySnapshot = new StageContinuationPayload(
                        entry.OriginScenePath,
                        entry.TargetScenePath,
                        BuildStageRetryProgress(entry.Progress, _playerHealth.Max),
                        arrivalCinematicId: null,
                        restoreWallet: true,
                        walletGold: _stageEntryGold,
                        walletGems: _stageEntryGems);
                    _stageEntryHealthNormalized = true;
                }
            }
            else
            {
                RunOriginScenePath = ActiveScenePath;
                IncomingArrivalCinematicId = null;
                _stageEntrySnapshot = null;
                _stageEntryGold = 0;
                _stageEntryGems = 0;
                _stageEntryHealthNormalized = false;
                Wallet.Reset();
                GameDebug.LogWarning("Could not restore stage progress without the destination player.", LogTopic.Gameplay);
            }
        }

        /// <summary>
        /// Stages the carried stage-entry run progress (with full HP and full max Flasks, and stage-entry currency)
        /// for reloading the current stage cleanly via "Chơi lại màn này" without dropping prior-stage upgrades
        /// or allowing mid-stage scroll/currency farming.
        /// </summary>
        public bool TryPrepareCurrentStageRetry()
        {
            if (IsEnded || string.IsNullOrEmpty(ActiveScenePath) || !_stageEntrySnapshot.HasValue)
                return false;

            StageContinuationPayload entry = _stageEntrySnapshot.Value;
            PlayerController.RunProgress retryProgress = _stageEntryHealthNormalized
                ? entry.Progress
                : BuildStageRetryProgress(entry.Progress, int.MaxValue);

            ClearContinuation();
            _pendingContinuation = new StageContinuationPayload(
                !string.IsNullOrEmpty(RunOriginScenePath) ? RunOriginScenePath : ActiveScenePath,
                ActiveScenePath,
                retryProgress,
                arrivalCinematicId: null,
                restoreWallet: true,
                walletGold: _stageEntryGold,
                walletGems: _stageEntryGems);
            SceneManager.sceneLoaded -= OnContinuationSceneLoaded;
            SceneManager.sceneLoaded += OnContinuationSceneLoaded;
            return true;
        }

        private static PlayerController.RunProgress BuildStageRetryProgress(
            PlayerController.RunProgress entryProgress,
            int fullHealthValue)
        {
            int maxFlasks = entryProgress.Flasks.MaxFlasks > 0
                ? entryProgress.Flasks.MaxFlasks
                : PlayerFlaskInventory.DefaultStartingFlasks;
            return new PlayerController.RunProgress(
                new PlayerRunStats.Progress(
                    entryProgress.Stats.Brutality,
                    entryProgress.Stats.Tactics,
                    entryProgress.Stats.Survival,
                    Mathf.Max(1, fullHealthValue)),
                entryProgress.Weapons,
                new PlayerFlaskInventory.Progress(maxFlasks, maxFlasks));
        }

        private void OnEnable()
        {
            if (_playerHealth != null)
                _playerHealth.Died += OnPlayerDied;
        }

        private void OnDisable()
        {
            if (_playerHealth != null)
            {
                _playerHealth.Died -= OnPlayerDied;
                if (ReferenceEquals(_playerHealth.DamageFilter, BlockAllDamage))
                    _playerHealth.DamageFilter = null;
            }
        }

        public bool CompleteRun()
        {
            if (IsEnded || (_playerHealth != null && !_playerHealth.IsAlive))
                return false;

            IsCompleted = true;
            if (_playerHealth != null)
            {
                _playerHealth.DamageFilter = BlockAllDamage;
                LockPlayerGameplay(_playerHealth.gameObject);
            }
            Completed?.Invoke();
            return true;
        }

        private static void LockPlayerGameplay(GameObject playerGo)
        {
            if (playerGo.TryGetComponent<PlayerInputReader>(out var input))
                input.enabled = false;
            if (playerGo.TryGetComponent<PlayerController>(out var player))
                player.enabled = false;

            if (playerGo.TryGetComponent<Rigidbody2D>(out var rb))
            {
                rb.linearVelocity = Vector2.zero;
                rb.angularVelocity = 0f;
                rb.simulated = false;
            }
        }

        private void OnPlayerDied(DamageInfo damage)
        {
            if (IsEnded)
                return;

            IsDefeated = true;
            Defeated?.Invoke();
        }
    }
}
