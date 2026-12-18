using System;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.VFX;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeadCells.NhaGiamGiengChuong
{
    /// <summary>
    /// Flask-refill chest with one free use, or two with the supply reserve. A configured gold cost enables
    /// one extra flask refill after the free stock is exhausted. Revalidates the interacting player at grant time.
    /// </summary>
    public sealed class HealingChest : MonoBehaviour
    {
        public const string FullHealthMessage = "Đầy máu";
        public const string FullFlasksMessage = "Bình máu đã đầy";
        private const string LegacyPromptVerb = "Hồi đầy máu";
        private const string DefaultFlaskPromptVerb = "Hồi bình máu";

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
        [SerializeField] private GameObject _fullHealthFeedback;
        [SerializeField] private SpriteRenderer _visualRenderer;
        [SerializeField] private Sprite _openedSprite;
        [SerializeField] private Color _openedTint = new Color(0.55f, 0.58f, 0.62f, 1f);
        [SerializeField] private VfxSpawner _vfx;
        [SerializeField] private VfxDefinition _healVfx;
        [Tooltip("Gold price for one extra heal after free stock runs out. Zero disables the purchase.")]
        [SerializeField, Min(0)] private int _paidHealGoldCost;

        private InputAction _interactAction;
        private PlayerFlaskInventory _playerFlasks;
        private int _usesSpent;
        private bool _paidHealUsed;
        private bool _isGranting;
        private bool _promptVisible;
        private bool _glowVisible = true;
        private string _lastFeedbackMessage = string.Empty;
        private Text _promptLabel;
        private Text _keycapGlyph;
        private GameObject _keycapPlate;
        private string _basePromptVerb;
        private bool _deviceSubscribed;

        private bool HasSupplyReserve => _run != null && _run.HasSupplyReserve;
        public int RemainingUses => Mathf.Max(0, (HasSupplyReserve ? 2 : 1) - _usesSpent);
        public bool IsConsumed => RemainingUses == 0;
        public bool HasReward => !IsConsumed;
        public int PaidHealGoldCost => Mathf.Max(0, _paidHealGoldCost);
        public bool HasPaidHeal => IsConsumed && !_paidHealUsed && PaidHealGoldCost > 0;
        public bool PromptVisible => _promptVisible;
        public bool GlowVisible => _glowVisible;
        public string LastFeedbackMessage => _lastFeedbackMessage;
        public InputActionAsset InputActions => _inputActions;
        public BoxCollider2D TriggerZone => _triggerZone;
        public GameObject PromptIndicator => _promptIndicator;
        public GameObject GlowHighlight => _glowHighlight;
        public GameObject FullHealthFeedback => _fullHealthFeedback;

        public event Action Healed;
        public event Action<string> FeedbackShown;

        public void Configure(
            LevelRunController run,
            PlayerController player,
            BoxCollider2D triggerZone,
            InputActionAsset inputActions = null,
            GameObject promptIndicator = null,
            GameObject glowHighlight = null,
            Health playerHealth = null,
            BoxCollider2D playerCollider = null,
            GameObject fullHealthFeedback = null,
            PlayerFlaskInventory playerFlasks = null)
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
            _fullHealthFeedback = fullHealthFeedback;
            _playerFlasks = playerFlasks;
            _usesSpent = 0;
            _paidHealUsed = false;
            _isGranting = false;
            _lastFeedbackMessage = string.Empty;
            if (isActiveAndEnabled)
            {
                SubscribeInput();
                SubscribeDeviceChanges();
            }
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
            SubscribeDeviceChanges();
            RefreshVisualState();
        }

        private void OnDisable()
        {
            UnsubscribeInput();
            UnsubscribeDeviceChanges();
        }

        private void OnDestroy()
        {
            UnsubscribeInput();
            UnsubscribeDeviceChanges();
        }

        private void Update()
        {
            RefreshVisualState();
        }

        /// <summary>
        /// Refreshes prompt and glow visibility from live Player, run, and reward state.
        /// </summary>
        public void RefreshVisualState()
        {
            int remainingUses = RemainingUses;
            bool hasReward = remainingUses > 0;
            _glowVisible = hasReward;

            var health = ResolvePlayerHealth();
            var flasks = ResolvePlayerFlasks();
            var col = ResolvePlayerCollider();
            bool canInteract = (hasReward || HasPaidHeal)
                && _run != null && _run.IsPlaying
                && !IsInputBlocked()
                && health != null && health.IsAlive
                && flasks != null
                && IsColliderInTrigger(col);
            _promptVisible = canInteract && !flasks.IsFull;

            if (_fullHealthFeedback != null && (!canInteract || _promptVisible))
            {
                _fullHealthFeedback.SetActive(false);
            }

            string badge = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Interact);
            if (_keycapGlyph != null)
                _keycapGlyph.text = InputPromptGlyphProvider.GetKeyLabel(PromptAction.Interact);

            if (_promptLabel != null && hasReward)
            {
                if (_keycapPlate != null)
                    _keycapPlate.SetActive(true);

                string verb = HasSupplyReserve
                    ? (remainingUses == 2 ? "Hồi bình máu (còn 2)" : "Hồi bình máu (còn 1)")
                    : (string.IsNullOrEmpty(_basePromptVerb) || string.Equals(_basePromptVerb, LegacyPromptVerb, StringComparison.Ordinal)
                        ? DefaultFlaskPromptVerb
                        : _basePromptVerb);
                _promptLabel.text = _keycapGlyph != null ? verb : $"{badge} {verb}";
            }
            else if (_promptLabel != null && _promptVisible)
            {
                int price = PaidHealGoldCost;
                bool affordable = Wallet.Gold >= price;
                if (_keycapPlate != null)
                    _keycapPlate.SetActive(affordable);

                _promptLabel.text = affordable
                    ? (_keycapGlyph != null ? $"Hồi bình máu · {price} vàng" : $"{badge} Hồi bình máu · {price} vàng")
                    : $"Cần {price} vàng";
            }
            if (_promptIndicator != null)
                _promptIndicator.SetActive(_promptVisible);
            if (_glowHighlight != null)
                _glowHighlight.SetActive(_glowVisible);

            if (!hasReward && _visualRenderer != null)
            {
                if (_openedSprite != null)
                    _visualRenderer.sprite = _openedSprite;
                _visualRenderer.color = _openedTint;
            }
        }

        /// <summary>
        /// Attempts to interact as the assigned Player.
        /// </summary>
        public bool TryInteract()
        {
            var p = ResolvePlayer();
            var actorGo = p != null ? p.gameObject : (ResolvePlayerCollider() != null ? ResolvePlayerCollider().gameObject : null);
            return TryInteract(actorGo, ResolvePlayerHealth(), ResolvePlayerCollider());
        }

        /// <summary>
        /// Creates a deferred grant delegate that re-validates all conditions when invoked (U06).
        /// </summary>
        public Func<bool> CreateDeferredGrant(GameObject actor, Health actorHealth, Collider2D actorCollider) =>
            () => TryInteract(actor, actorHealth, actorCollider);

        /// <summary>
        /// Validates all conditions at grant time, reports "Bình máu đã đầy" if flasks are full, or refills flasks to MaxFlasks.
        /// Guards against re-entrancy from the wallet, flask and feedback callbacks.
        /// </summary>
        public bool TryInteract(GameObject actor, Health actorHealth, Collider2D actorCollider)
        {
            bool useFreeHeal = HasReward;
            if (_isGranting || (!useFreeHeal && !HasPaidHeal))
                return false;

            if (_run == null || !_run.IsPlaying || IsInputBlocked())
                return false;

            var expectedCollider = ResolvePlayerCollider();
            var expectedPlayer = ResolvePlayer();
            var expectedActor = expectedPlayer != null
                ? expectedPlayer.gameObject
                : (expectedCollider != null ? expectedCollider.gameObject : null);
            var expectedHealth = ResolvePlayerHealth();
            var expectedFlasks = ResolvePlayerFlasks();
            if (expectedActor == null || actor != expectedActor || expectedCollider == null || actorCollider != expectedCollider ||
                expectedHealth == null || actorHealth != expectedHealth || !actorHealth.IsAlive ||
                expectedFlasks == null || !IsColliderInTrigger(actorCollider))
                return false;

            _isGranting = true;
            try
            {
                if (expectedFlasks.IsFull)
                {
                    _lastFeedbackMessage = FullFlasksMessage;
                    if (_fullHealthFeedback != null)
                    {
                        var feedbackLabel = _fullHealthFeedback.GetComponentInChildren<Text>(true);
                        if (feedbackLabel != null)
                            feedbackLabel.text = FullFlasksMessage;
                        _fullHealthFeedback.SetActive(true);
                    }
                    FeedbackShown?.Invoke(FullFlasksMessage);
                    RefreshVisualState();
                    return false;
                }

                if (useFreeHeal)
                    _usesSpent++;
                else
                {
                    _paidHealUsed = true;
                    if (!Wallet.TrySpendGold(PaidHealGoldCost))
                    {
                        _paidHealUsed = false;
                        RefreshVisualState();
                        return false;
                    }
                }

                expectedFlasks.RefillToFull();
                _lastFeedbackMessage = string.Empty;
                if (_fullHealthFeedback != null)
                    _fullHealthFeedback.SetActive(false);
                if (_vfx != null && _healVfx != null)
                    _vfx.Play(_healVfx, transform.position + Vector3.up * 0.8f);
                CombatAudioHub.Play(SfxId.ChestHeal);
                RefreshVisualState();
                Healed?.Invoke();
                return true;
            }
            finally
            {
                _isGranting = false;
            }
        }

        private void CachePromptLabel()
        {
            _keycapGlyph = null;
            _keycapPlate = null;
            Text primaryLabel = null;

            if (_promptIndicator != null)
            {
                Text[] texts = _promptIndicator.GetComponentsInChildren<Text>(true);
                for (int i = 0; i < texts.Length; i++)
                {
                    Text candidate = texts[i];
                    if (candidate == null)
                        continue;

                    if (string.Equals(candidate.gameObject.name, "KeycapGlyph", StringComparison.Ordinal))
                    {
                        _keycapGlyph = candidate;
                    }
                    else if (primaryLabel == null)
                    {
                        primaryLabel = candidate;
                    }
                }

                Transform plate = _promptIndicator.transform.Find("KeycapPlate");
                if (plate != null)
                    _keycapPlate = plate.gameObject;
            }

            if (_promptLabel == primaryLabel && _basePromptVerb != null)
                return;

            _promptLabel = primaryLabel;
            string raw = primaryLabel != null ? primaryLabel.text : null;
            if (!string.IsNullOrWhiteSpace(raw))
            {
                _basePromptVerb = InteractablePromptGlyphHelper.TryStripLeadingBadge(raw, out string suffix)
                    ? suffix.Trim()
                    : raw.Trim();
            }
            else
            {
                _basePromptVerb = null;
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

        private void OnInteractStarted(InputAction.CallbackContext context)
        {
            TryInteract();
        }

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

        private void HandleInputDeviceChanged(bool _)
        {
            RefreshVisualState();
        }

        private void SubscribeDeviceChanges()
        {
            if (_deviceSubscribed)
                return;

            InputPromptGlyphProvider.EnsureListening();
            InputPromptGlyphProvider.DeviceChanged += HandleInputDeviceChanged;
            _deviceSubscribed = true;
        }

        private void UnsubscribeDeviceChanges()
        {
            if (!_deviceSubscribed)
                return;

            InputPromptGlyphProvider.DeviceChanged -= HandleInputDeviceChanged;
            _deviceSubscribed = false;
        }

        private PlayerController ResolvePlayer() =>
            _player != null ? _player : (_run != null ? _run.Player : null);

        private bool IsInputBlocked()
        {
            if (MenuPauseState.IsPaused || PowerScrollInteraction.AnyHasFocusedScroll)
                return true;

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
