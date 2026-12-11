using System;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.Player;
using DeadCells.VFX;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeadCells.NhaGiamGiengChuong
{
    /// <summary>
    /// One-time Room S alchemy shrine pickup that upgrades PlayerFlaskInventory capacity
    /// from 2 -> 3 and fills flasks to 3/3 immediately on claim.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FlaskCapacityPickup : MonoBehaviour
    {
        public const string DefaultPromptText = "[E] Nhặt Bình Máu (+1 tối đa)";

        [SerializeField] private LevelRunController _run;
        [SerializeField] private PlayerController _player;
        [SerializeField] private Health _playerHealth;
        [SerializeField] private BoxCollider2D _playerCollider;
        [SerializeField] private BoxCollider2D _triggerZone;
        [SerializeField] private InputActionAsset _inputActions;
        [SerializeField] private string _actionMapName = "Player";
        [SerializeField] private string _interactActionName = "Interact";
        [SerializeField] private GameObject _promptIndicator;
        [SerializeField] private GameObject _glowHighlight;
        [SerializeField] private GameObject _visualObject;
        [SerializeField] private SpriteRenderer _visualRenderer;
        [SerializeField] private VfxSpawner _vfx;
        [SerializeField] private VfxDefinition _pickupVfx;

        private InputAction _interactAction;
        private PlayerFlaskInventory _playerFlasks;
        private Text _promptLabel;
        private bool _collected;
        private bool _isClaiming;
        private bool _promptVisible;
        private bool _glowVisible = true;

        public bool IsCollected => _collected;
        public bool IsAvailable => !_collected;
        public bool PromptVisible => _promptVisible;
        public bool GlowVisible => _glowVisible;
        public BoxCollider2D TriggerZone => _triggerZone;
        public GameObject PromptIndicator => _promptIndicator;
        public GameObject GlowHighlight => _glowHighlight;

        public event Action Collected;

        public void Configure(
            LevelRunController run,
            PlayerController player,
            BoxCollider2D triggerZone,
            InputActionAsset inputActions = null,
            GameObject promptIndicator = null,
            GameObject glowHighlight = null,
            Health playerHealth = null,
            BoxCollider2D playerCollider = null,
            PlayerFlaskInventory playerFlasks = null,
            GameObject visualObject = null,
            VfxSpawner vfx = null,
            VfxDefinition pickupVfx = null)
        {
            UnsubscribeInput();
            _run = run;
            _player = player;
            _triggerZone = triggerZone;
            _inputActions = inputActions;
            if (_promptIndicator != promptIndicator)
            {
                _promptIndicator = promptIndicator;
                CachePromptLabel();
            }

            _glowHighlight = glowHighlight;
            _playerHealth = playerHealth;
            _playerCollider = playerCollider;
            _playerFlasks = playerFlasks;
            _visualObject = visualObject;
            if (_visualRenderer == null && visualObject != null)
                _visualRenderer = visualObject.GetComponent<SpriteRenderer>();
            _vfx = vfx;
            _pickupVfx = pickupVfx;
            _collected = false;
            _isClaiming = false;

            if (isActiveAndEnabled)
                SubscribeInput();
            RefreshVisualState();
        }

        private void Awake()
        {
            if (_triggerZone == null)
                _triggerZone = GetComponent<BoxCollider2D>();
            CachePromptLabel();
            RefreshVisualState();
        }

        private void OnEnable()
        {
            SubscribeInput();
            RefreshVisualState();
        }

        private void OnDisable() => UnsubscribeInput();

        private void OnDestroy() => UnsubscribeInput();

        private void Update() => RefreshVisualState();

        public void RefreshVisualState()
        {
            bool hasReward = !_collected;
            _glowVisible = hasReward;

            var health = ResolvePlayerHealth();
            var flasks = ResolvePlayerFlasks();
            var col = ResolvePlayerCollider();
            bool canInteract = hasReward
                && _run != null && _run.IsPlaying
                && !IsInputBlocked()
                && health != null && health.IsAlive
                && flasks != null
                && IsColliderInTrigger(col);
            _promptVisible = canInteract;

            if (_promptLabel != null && hasReward && string.IsNullOrWhiteSpace(_promptLabel.text))
                _promptLabel.text = DefaultPromptText;

            if (_promptIndicator != null)
                _promptIndicator.SetActive(_promptVisible);
            if (_glowHighlight != null)
                _glowHighlight.SetActive(_glowVisible);

            if (_collected)
            {
                if (_visualObject != null && _visualObject != gameObject)
                    _visualObject.SetActive(false);
                if (_visualRenderer != null)
                    _visualRenderer.enabled = false;
            }
        }

        public bool TryInteract()
        {
            var p = ResolvePlayer();
            var col = ResolvePlayerCollider();
            var actorGo = p != null ? p.gameObject : (col != null ? col.gameObject : null);
            return TryInteract(actorGo, ResolvePlayerHealth(), col);
        }

        public bool TryInteract(GameObject actor, Health actorHealth, Collider2D actorCollider)
        {
            if (_isClaiming || _collected)
                return false;

            if (_run == null || !_run.IsPlaying || IsInputBlocked())
                return false;

            var expectedCol = ResolvePlayerCollider();
            var expectedPlayer = ResolvePlayer();
            var expectedActor = expectedPlayer != null
                ? expectedPlayer.gameObject
                : (expectedCol != null ? expectedCol.gameObject : null);
            var expectedHealth = ResolvePlayerHealth();
            var expectedFlasks = ResolvePlayerFlasks();
            if (expectedActor == null || actor != expectedActor || expectedCol == null || actorCollider != expectedCol ||
                expectedHealth == null || actorHealth != expectedHealth || !actorHealth.IsAlive ||
                expectedFlasks == null || !IsColliderInTrigger(actorCollider))
                return false;

            _isClaiming = true;
            try
            {
                if (!expectedFlasks.UpgradeCapacityTo(PlayerFlaskInventory.UpgradedMaxFlasks))
                    return false;

                _collected = true;
                if (_vfx != null && _pickupVfx != null)
                    _vfx.Play(_pickupVfx, transform.position + Vector3.up * 0.8f);
                CombatAudioHub.Play(SfxId.ChestHeal);
                RefreshVisualState();
                Collected?.Invoke();
                return true;
            }
            finally
            {
                _isClaiming = false;
            }
        }

        public bool IsColliderInTrigger(Collider2D candidate)
        {
            if (candidate == null || _triggerZone == null)
                return false;

            Bounds triggerBounds = ColliderBoundsUtility.GetWorldBounds(_triggerZone);
            Bounds actorBounds = ColliderBoundsUtility.GetWorldBounds(candidate);

            return actorBounds.max.x >= triggerBounds.min.x && actorBounds.min.x <= triggerBounds.max.x
                && actorBounds.max.y >= triggerBounds.min.y && actorBounds.min.y <= triggerBounds.max.y;
        }

        private void CachePromptLabel()
        {
            _promptLabel = _promptIndicator != null ? _promptIndicator.GetComponentInChildren<Text>(true) : null;
            if (_promptLabel != null && string.IsNullOrWhiteSpace(_promptLabel.text))
                _promptLabel.text = DefaultPromptText;
        }

        private void OnInteractStarted(InputAction.CallbackContext context) => TryInteract();

        private void SubscribeInput()
        {
            if (_inputActions == null || _interactAction != null)
                return;

            var map = _inputActions.FindActionMap(_actionMapName, throwIfNotFound: false);
            if (map == null)
                return;

            _interactAction = map.FindAction(_interactActionName, throwIfNotFound: false);
            if (_interactAction != null)
                _interactAction.started += OnInteractStarted;
        }

        private void UnsubscribeInput()
        {
            if (_interactAction == null)
                return;

            _interactAction.started -= OnInteractStarted;
            _interactAction = null;
        }

        private PlayerController ResolvePlayer() =>
            _player != null ? _player : (_run != null ? _run.Player : null);

        private bool IsInputBlocked()
        {
            var p = ResolvePlayer();
            return p != null && ((p.RunStats != null && p.RunStats.BlocksGameplayInput) || p.IsInScriptedSequence);
        }

        private BoxCollider2D ResolvePlayerCollider()
        {
            if (_playerCollider != null)
                return _playerCollider;
            var p = ResolvePlayer();
            return p != null ? p.GetComponent<BoxCollider2D>() : null;
        }

        private Health ResolvePlayerHealth()
        {
            if (_playerHealth != null)
                return _playerHealth;
            var p = ResolvePlayer();
            if (p != null)
                return p.Health != null ? p.Health : p.GetComponent<Health>();
            return _run != null ? _run.PlayerHealth : null;
        }

        private PlayerFlaskInventory ResolvePlayerFlasks()
        {
            if (_playerFlasks != null)
                return _playerFlasks;
            var p = ResolvePlayer();
            return p != null ? p.Flasks : null;
        }
    }
}
