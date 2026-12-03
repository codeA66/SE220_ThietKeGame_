using System;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadCells.RunFlow
{
    [DisallowMultipleComponent]
    public sealed class RunSession : MonoBehaviour
    {
        public const string FirstStagePath = "Assets/_Project/Scenes/NhaGiamGiengChuong.unity";
        public const string SecondStagePath = "Assets/_Project/Scenes/Main_Level.unity";

        private static readonly Func<DamageInfo, bool> BlockAllDamage = static _ => false;
        private static PlayerController.RunProgress? _pendingProgress;

        [SerializeField] private Health _playerHealth;
        private PlayerController.RunProgress? _incomingProgress;

        public string RestartScenePath => ContinuedFromFirstStage ? FirstStagePath : gameObject.scene.path;
        public bool ContinuedFromFirstStage { get; private set; }

        public bool IsDefeated { get; private set; }
        public bool IsCompleted { get; private set; }
        public bool IsEnded => IsDefeated || IsCompleted;

        public event Action Defeated;
        public event Action Completed;

        public static bool TryStageContinuation(string originPath, PlayerController.RunProgress progress)
        {
            if (originPath != FirstStagePath || progress.Stats.CurrentHealth <= 0 || _pendingProgress.HasValue)
                return false;

            _pendingProgress = progress;
            SceneManager.sceneLoaded += OnContinuationSceneLoaded;
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ClearContinuation()
        {
            _pendingProgress = null;
            SceneManager.sceneLoaded -= OnContinuationSceneLoaded;
        }

        private static void OnContinuationSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // A matching session claims the payload during Awake, before this event.
            ClearContinuation();
        }

        private static PlayerController.RunProgress? TakeContinuation(string scenePath)
        {
            var progress = scenePath == SecondStagePath ? _pendingProgress : null;
            ClearContinuation();
            return progress;
        }

        private void Awake()
        {
            _incomingProgress = TakeContinuation(gameObject.scene.path);
            if (!_incomingProgress.HasValue)
                Wallet.Reset();
            KillCounter.Reset();
        }

        private void Start()
        {
            if (!_incomingProgress.HasValue)
                return;

            var progress = _incomingProgress.Value;
            _incomingProgress = null;
            if (_playerHealth != null && _playerHealth.TryGetComponent<PlayerController>(out var player) && player.RunStats != null)
            {
                player.RestoreRunProgress(progress);
                ContinuedFromFirstStage = true;
            }
            else
            {
                Wallet.Reset();
                GameDebug.LogWarning("Could not restore stage progress without the destination player.", LogTopic.Gameplay);
            }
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
