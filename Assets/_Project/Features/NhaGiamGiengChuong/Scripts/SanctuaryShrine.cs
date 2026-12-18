using System;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeadCells.NhaGiamGiengChuong
{
    /// <summary>
    /// Gold &amp; Gem Reliquary Shrine sink. Prefers spending Gems (Cells) when affordable and falls back
    /// to Gold, permanently increasing max HP while preserving health ratio, healing a fraction of max HP,
    /// and optionally refilling +1 health flask charge up to <see cref="MaxUses"/> times per run.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SanctuaryShrine : MonoBehaviour, IMinimapMarkerSource
    {
        public const string GemSacrificeCaption = "[Hiến tế Ngọc — Phục hồi & Tăng Máu]";
        public const string GoldSacrificeCaption = "[Hiến tế Vàng — Phục hồi & Tăng Máu]";
        public const float DefaultTriggerWidth = 3.6f;
        public const float TwoLinePromptWidth = 476f;
        public const float TwoLinePromptHeight = 66f;
        public const float TwoLinePromptLocalY = 2.42f;

        private static readonly Color DepletedTint = new Color(0.56f, 0.58f, 0.64f, 1f);
        private static readonly Color32 PromptObsidianFill = new Color32(13, 15, 22, 236);

        [SerializeField] private string _shrineId = "SanctuaryShrine";
        [SerializeField, Min(0)] private int _gemCost = 3;
        [SerializeField, Min(0)] private int _goldCost = 45;
        [SerializeField, Min(1)] private int _maxUses = 2;
        [SerializeField, Range(0f, 1f)] private float _healFraction = 0.35f;
        [SerializeField, Range(0f, 1f)] private float _maxHpBonusFraction = 0.12f;
        [SerializeField] private bool _grantFlaskCharge = true;
        [SerializeField] private PlayerController _player;
        [SerializeField] private Health _playerHealth;
        [SerializeField] private BoxCollider2D _playerCollider;
        [SerializeField] private BoxCollider2D _triggerZone;
        [SerializeField] private InputActionAsset _inputActions;
        [SerializeField] private string _actionMapName = "Player";
        [SerializeField] private string _interactActionName = "Interact";
        [SerializeField] private GameObject _promptIndicator;
        [SerializeField] private SpriteRenderer _shrineRenderer;

        private InputAction _interactAction;
        private PlayerFlaskInventory _playerFlasksOverride;
        private Text _promptLabel;
        private Color _initialShrineColor = Color.white;
        private bool _capturedInitialColor;
        private int _usesCompleted;
        private bool _isActivating;
        private int _cachedPromptGems = -1;
        private int _cachedPromptGold = -1;
        private int _cachedPromptRemaining = -1;
        private bool _cachedPromptGamepad;
        private bool _hasCachedPrompt;
        private string _cachedPromptText;
        private bool _promptVisible;
        private bool _deviceSubscribed;

        public string ShrineId => _shrineId;
        public int GemCost => Mathf.Max(0, _gemCost);
        public int GoldCost => Mathf.Max(0, _goldCost);
        public int MaxUses => Mathf.Max(1, _maxUses);
        public int UsesCompleted => _usesCompleted;
        public int RemainingUses => Mathf.Max(0, MaxUses - _usesCompleted);
        public bool IsDepleted => RemainingUses <= 0;
        public bool PromptVisible => _promptVisible;
        public BoxCollider2D TriggerZone => _triggerZone;
        public GameObject PromptIndicator => _promptIndicator;
        public SpriteRenderer ShrineRenderer => _shrineRenderer;
        public InputActionAsset InputActions => _inputActions;

        /// <summary>Arguments: shrine instance, true when paid with Gems / false when paid with Gold.</summary>
        public event Action<SanctuaryShrine, bool> Activated;

        bool IMinimapMarkerSource.TryGetMarker(out MinimapMarker marker)
        {
            if (RemainingUses <= 0)
            {
                marker = default;
                return false;
            }

            marker = new MinimapMarker(transform.position, MinimapMarkerKind.Chest);
            return true;
        }

        public void Configure(
            string shrineId,
            PlayerController player,
            BoxCollider2D triggerZone,
            int gemCost = 3,
            int goldCost = 45,
            int maxUses = 2,
            float healFraction = 0.35f,
            float maxHpBonusFraction = 0.12f,
            bool grantFlaskCharge = true,
            Health playerHealth = null,
            BoxCollider2D playerCollider = null,
            InputActionAsset inputActions = null,
            GameObject promptIndicator = null,
            SpriteRenderer shrineRenderer = null,
            PlayerFlaskInventory playerFlasks = null)
        {
            UnsubscribeInput();
            _shrineId = string.IsNullOrEmpty(shrineId) ? "SanctuaryShrine" : shrineId;
            _player = player;
            _triggerZone = triggerZone;
            _gemCost = Mathf.Max(0, gemCost);
            _goldCost = Mathf.Max(0, goldCost);
            _maxUses = Mathf.Max(1, maxUses);
            _healFraction = Mathf.Clamp01(healFraction);
            _maxHpBonusFraction = Mathf.Clamp01(maxHpBonusFraction);
            _grantFlaskCharge = grantFlaskCharge;
            _playerHealth = playerHealth;
            _playerCollider = playerCollider;
            _inputActions = inputActions;
            _promptIndicator = promptIndicator;
            _shrineRenderer = shrineRenderer;
            _playerFlasksOverride = playerFlasks;

            _usesCompleted = 0;
            _isActivating = false;
            _promptLabel = null;
            _hasCachedPrompt = false;
            _capturedInitialColor = false;

            CaptureVisualDefaults();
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

            EnsureGenerousTriggerWidth();
            CaptureVisualDefaults();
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

        public void RefreshVisualState()
        {
            bool depleted = IsDepleted;
            Health health = ResolvePlayerHealth();
            BoxCollider2D col = ResolvePlayerCollider();

            bool canShowPrompt = !depleted
                && !MenuPauseState.IsPaused
                && !IsInputBlocked()
                && health != null && health.IsAlive
                && IsColliderInTrigger(col);

            _promptVisible = canShowPrompt;

            if (_promptLabel != null && canShowPrompt)
                _promptLabel.text = GetCachedPromptText();

            if (_promptIndicator != null)
                _promptIndicator.SetActive(_promptVisible);

            if (_shrineRenderer != null)
            {
                if (!_capturedInitialColor)
                    CaptureVisualDefaults();
                _shrineRenderer.color = depleted ? DepletedTint : _initialShrineColor;
            }
        }

        public bool TryInteract()
        {
            if (_isActivating || IsDepleted || MenuPauseState.IsPaused || IsInputBlocked())
                return false;

            Health health = ResolvePlayerHealth();
            if (health == null || !health.IsAlive)
                return false;

            BoxCollider2D col = ResolvePlayerCollider();
            if (!IsColliderInTrigger(col))
                return false;

            _isActivating = true;
            try
            {
                int gemCost = GemCost;
                int goldCost = GoldCost;

                bool paidWithGems;
                if (gemCost > 0 && Wallet.Gems >= gemCost && Wallet.TrySpendGems(gemCost))
                {
                    paidWithGems = true;
                }
                else if (goldCost > 0 && Wallet.Gold >= goldCost && Wallet.TrySpendGold(goldCost))
                {
                    paidWithGems = false;
                }
                else
                {
                    CombatAudioHub.Play(SfxId.UiCancel, 0.7f);
                    RefreshVisualState();
                    return false;
                }

                _usesCompleted++;

                if (_maxHpBonusFraction > 0f)
                {
                    int boostedMax = Mathf.RoundToInt(health.Max * (1f + _maxHpBonusFraction));
                    if (boostedMax > health.Max)
                        health.SetMaxPreservingHealthRatio(boostedMax);
                }

                int healAmount = Mathf.RoundToInt(health.Max * Mathf.Clamp01(_healFraction));
                if (healAmount > 0)
                    health.Heal(healAmount);

                if (_grantFlaskCharge)
                {
                    PlayerFlaskInventory flasks = ResolvePlayerFlasks();
                    if (flasks != null)
                        flasks.RefillCharges(1);
                }

                CombatAudioHub.Play(SfxId.ChestHeal, 0.85f);
                AudioSettingsService.EmitCaption(
                    paidWithGems ? "shrine.sacrifice.gems" : "shrine.sacrifice.gold",
                    paidWithGems ? GemSacrificeCaption : GoldSacrificeCaption,
                    AudioBus.SfxGameplay,
                    AudioPriority.Normal);

                RefreshVisualState();
                Activated?.Invoke(this, paidWithGems);
                return true;
            }
            finally
            {
                _isActivating = false;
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

        private string GetCachedPromptText()
        {
            int gems = Wallet.Gems;
            int gold = Wallet.Gold;
            int remaining = RemainingUses;
            bool isGamepad = InputPromptGlyphProvider.IsGamepadActive;

            if (_hasCachedPrompt
                && _cachedPromptGems == gems
                && _cachedPromptGold == gold
                && _cachedPromptRemaining == remaining
                && _cachedPromptGamepad == isGamepad)
            {
                return _cachedPromptText;
            }

            _cachedPromptGems = gems;
            _cachedPromptGold = gold;
            _cachedPromptRemaining = remaining;
            _cachedPromptGamepad = isGamepad;
            _hasCachedPrompt = true;
            _cachedPromptText = BuildPromptText(gems, gold, remaining);
            return _cachedPromptText;
        }

        private string BuildPromptText(int gems, int gold, int remaining)
        {
            int gemCost = GemCost;
            int goldCost = GoldCost;
            string interactBadge = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Interact);
            int hpPct = Mathf.RoundToInt(Mathf.Clamp01(_maxHpBonusFraction) * 100f);
            int healPct = Mathf.RoundToInt(Mathf.Clamp01(_healFraction) * 100f);
            string fullReward = _grantFlaskCharge
                ? $"+{hpPct}% Máu tối đa · Hồi {healPct}% HP · +1 Bình máu"
                : $"+{hpPct}% Máu tối đa · Hồi {healPct}% HP";
            string shortReward = _grantFlaskCharge
                ? $"+{hpPct}% Máu · Hồi {healPct}% HP · +1 Bình máu"
                : $"+{hpPct}% Máu · Hồi {healPct}% HP";

            if (gemCost > 0 && gems >= gemCost)
                return $"{interactBadge} Hiến tế {gemCost} Ngọc ({remaining} lượt)\n{fullReward}";
            if (goldCost > 0 && gold >= goldCost)
                return $"{interactBadge} Hiến tế {goldCost} Vàng ({remaining} lượt)\n{fullReward}";
            if (gemCost > 0 && goldCost > 0)
                return $"Cần {gemCost} Ngọc / {goldCost} Vàng\n{shortReward}";
            if (gemCost > 0)
                return $"Cần {gemCost} Ngọc · {shortReward}";
            return $"Cần {goldCost} Vàng · {shortReward}";
        }

        private void EnsureGenerousTriggerWidth()
        {
            if (_triggerZone == null)
                return;

            // Widen legacy 2.6u shrine triggers (half-width 1.3u -> 1.8u, total 3.6u) for reliable approach detection.
            if (_triggerZone.size.x < DefaultTriggerWidth && Mathf.Abs(_triggerZone.size.x - 2.6f) < 0.05f)
                _triggerZone.size = new Vector2(DefaultTriggerWidth, _triggerZone.size.y);
        }

        private void CaptureVisualDefaults()
        {
            if (_promptIndicator != null && _promptLabel == null)
                _promptLabel = _promptIndicator.GetComponentInChildren<Text>(true);

            EnsureTwoLinePromptPanelLayout();

            if (_shrineRenderer != null && !_capturedInitialColor)
            {
                _initialShrineColor = _shrineRenderer.color;
                _capturedInitialColor = true;
            }
        }

        private void EnsureTwoLinePromptPanelLayout()
        {
            if (_promptIndicator == null)
                return;

            if (!_promptIndicator.TryGetComponent<Canvas>(out var canvas) || canvas.renderMode != RenderMode.WorldSpace)
                return;

            if (_promptIndicator.transform is RectTransform promptRect)
            {
                float targetWidth = Mathf.Max(promptRect.sizeDelta.x, TwoLinePromptWidth);
                if (Mathf.Abs(promptRect.sizeDelta.x - targetWidth) > 0.5f ||
                    Mathf.Abs(promptRect.sizeDelta.y - TwoLinePromptHeight) > 0.5f)
                {
                    promptRect.sizeDelta = new Vector2(targetWidth, TwoLinePromptHeight);
                }

                // Float cleanly above the hero's full FlameHead tip (~1.95-2.05u) and below Room G alchemy shelf brackets (~3.05u).
                Vector3 lp = promptRect.localPosition;
                if (Mathf.Abs(lp.y - TwoLinePromptLocalY) > 0.02f)
                {
                    lp.y = TwoLinePromptLocalY;
                    promptRect.localPosition = lp;
                }
            }

            if (_promptIndicator.transform.Find("DarkBacking") == null)
            {
                var backingGo = new GameObject("DarkBacking", typeof(RectTransform), typeof(Image));
                backingGo.transform.SetParent(_promptIndicator.transform, false);
                backingGo.transform.SetSiblingIndex(0);
                var backingRect = (RectTransform)backingGo.transform;
                backingRect.anchorMin = Vector2.zero;
                backingRect.anchorMax = Vector2.one;
                backingRect.offsetMin = new Vector2(3f, 3f);
                backingRect.offsetMax = new Vector2(-3f, -3f);
                var backingImg = backingGo.GetComponent<Image>();
                backingImg.color = PromptObsidianFill;
                backingImg.raycastTarget = false;
            }

            if (_promptLabel != null)
            {
                if (_promptLabel.transform is RectTransform labelRect)
                {
                    labelRect.offsetMin = new Vector2(14f, 4f);
                    labelRect.offsetMax = new Vector2(-14f, -4f);
                }

                if (_promptLabel.fontSize <= 0 || _promptLabel.fontSize > 17)
                    _promptLabel.fontSize = 17;
                _promptLabel.lineSpacing = 1.06f;
                _promptLabel.alignment = TextAnchor.MiddleCenter;
                _promptLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
                _promptLabel.verticalOverflow = VerticalWrapMode.Overflow;
            }
        }

        private void OnInteractStarted(InputAction.CallbackContext context)
        {
            TryInteract();
        }

        private void HandleInputDeviceChanged(bool _)
        {
            _hasCachedPrompt = false;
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

        private void SubscribeInput()
        {
            if (_inputActions == null || _interactAction != null)
                return;

            InputActionMap map = _inputActions.FindActionMap(_actionMapName, throwIfNotFound: false);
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

        private PlayerController ResolvePlayer()
        {
            if (_player != null)
                return _player;
            if (_playerHealth == null && _playerCollider == null && Application.isPlaying)
                _player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            return _player;
        }

        private bool IsInputBlocked()
        {
            if (PowerScrollInteraction.AnyHasFocusedScroll)
                return true;

            PlayerController player = ResolvePlayer();
            if (player == null)
                return false;
            return (player.RunStats != null && player.RunStats.BlocksGameplayInput) || player.IsInScriptedSequence;
        }

        private BoxCollider2D ResolvePlayerCollider()
        {
            if (_playerCollider != null)
                return _playerCollider;
            PlayerController player = ResolvePlayer();
            return player != null ? player.GetComponent<BoxCollider2D>() : null;
        }

        private Health ResolvePlayerHealth()
        {
            if (_playerHealth != null)
                return _playerHealth;
            PlayerController player = ResolvePlayer();
            if (player != null)
                return player.Health != null ? player.Health : player.GetComponent<Health>();
            return null;
        }

        private PlayerFlaskInventory ResolvePlayerFlasks()
        {
            if (_playerFlasksOverride != null)
                return _playerFlasksOverride;
            PlayerController player = ResolvePlayer();
            return player != null ? player.Flasks : null;
        }
    }
}
