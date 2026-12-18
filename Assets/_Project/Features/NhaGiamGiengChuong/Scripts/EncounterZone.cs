using System;
using System.Collections.Generic;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Enemies;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.VFX;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeadCells.NhaGiamGiengChuong
{
    /// <summary>
    /// Keeps assigned enemies visible at spawn yet dormant and damage-immune until the living assigned
    /// Player's feet enter the inclusive [MinBounds, MaxBounds] rect during Playing phase.
    /// Opens at most once per run; preserves each enemy's original Health.DamageFilter (e.g. Shield).
    /// </summary>
    public sealed class EncounterZone : MonoBehaviour, IMinimapMarkerSource
    {
        [SerializeField] private string _zoneId;
        [SerializeField] private Vector2 _minBounds;
        [SerializeField] private Vector2 _maxBounds;
        [SerializeField] private LevelRunController _run;
        [SerializeField] private PlayerController _player;
        [SerializeField] private Health _playerHealth;
        [SerializeField] private BoxCollider2D _playerCollider;
        [SerializeField] private EnemyController[] _enemies = Array.Empty<EnemyController>();
        [SerializeField] private bool _sleepEnemiesOnStart = true;
        [SerializeField] private EncounterClearReward _clearReward;

        private Func<DamageInfo, bool>[] _savedDamageFilters;
        private bool _asleep;
        private bool _activated;
        private bool _formationSelected;
        private bool _deviceSubscribed;
        private EnemyController _excludedEnemy;

        public string ZoneId => _zoneId;
        public Vector2 MinBounds => _minBounds;
        public Vector2 MaxBounds => _maxBounds;
        public bool IsActivated => _activated;
        public bool IsAsleep => _asleep;
        public IReadOnlyList<EnemyController> Enemies => _enemies;
        public bool HasClearReward => _clearReward?.IsConfigured == true;
        public bool IsClearRewardClaimed => _clearReward?.IsClaimed == true;

        bool IMinimapMarkerSource.TryGetMarker(out MinimapMarker marker)
        {
            marker = default;
            if (!HasClearReward || IsClearRewardClaimed)
                return false;

            marker = new MinimapMarker(_clearReward.MarkerPosition, MinimapMarkerKind.Chest);
            return true;
        }

        public event Action<EncounterZone> ZoneActivated;
        public event Action<EnemyController> EnemyWoken;

        public void Configure(
            string zoneId,
            Vector2 minBounds,
            Vector2 maxBounds,
            LevelRunController run,
            PlayerController player,
            BoxCollider2D playerCollider,
            EnemyController[] enemies,
            Health playerHealth = null)
        {
            _zoneId = zoneId;
            _minBounds = minBounds;
            _maxBounds = maxBounds;
            _run = run;
            _player = player;
            _playerCollider = playerCollider;
            _playerHealth = playerHealth;
            _enemies = enemies ?? Array.Empty<EnemyController>();
            _activated = false;
            _asleep = false;
            _savedDamageFilters = null;
            _formationSelected = false;
            _excludedEnemy = null;
        }

        private void OnEnable()
        {
            SubscribeDeviceChanges();
        }

        private void Start()
        {
            SelectFormation();
            if (_sleepEnemiesOnStart && !_activated)
                PutEnemiesToSleep();
        }

        private void Update()
        {
            if (!_activated)
                Evaluate();

            if (HasClearReward)
                UpdateClearReward();
        }

        private void UpdateClearReward()
        {
            var player = ResolvePlayer();
            var collider = ResolvePlayerCollider();
            bool canInteract = _run != null && _run.IsPlaying && !_run.GameplayLocked &&
                !MenuPauseState.IsPaused && !PowerScrollInteraction.AnyHasFocusedScroll &&
                player != null && !player.IsInScriptedSequence && player.RunStats?.BlocksGameplayInput != true &&
                collider != null && ResolvePlayerHealth()?.IsAlive == true;
            bool nearby = canInteract && _clearReward.IsNear(GetColliderFeet(collider));
            int required = _enemies.Length - (_excludedEnemy != null ? 1 : 0);
            int defeated = 0;
            if (_activated)
            {
                // Defeated enemies are deactivated, and their controller retains its Dead state.
                foreach (var enemy in _enemies)
                    if (enemy != null && enemy != _excludedEnemy && enemy.IsDead)
                        defeated++;
            }
            _clearReward.Tick(nearby, defeated, required);
        }

        private void OnDisable()
        {
            UnsubscribeDeviceChanges();
            _clearReward?.HidePrompt();
        }

        private void OnDestroy()
        {
            UnsubscribeDeviceChanges();
        }

        private void HandleInputDeviceChanged(bool _)
        {
            _clearReward?.InvalidatePromptCache();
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

        private void FixedUpdate()
        {
            if (!_activated)
                Evaluate();
        }

        /// <summary>
        /// Captures each enemy's post-Awake DamageFilter (preserving Shield's FilterShieldBlock),
        /// disables AI and physics simulation, and blocks all incoming damage until the zone activates.
        /// </summary>
        public void PutEnemiesToSleep()
        {
            if (_activated || _asleep)
                return;

            SelectFormation();
            int count = _enemies != null ? _enemies.Length : 0;
            _savedDamageFilters = new Func<DamageInfo, bool>[count];

            for (int i = 0; i < count; i++)
            {
                var enemy = _enemies[i];
                if (enemy == null || enemy == _excludedEnemy)
                    continue;

                _savedDamageFilters[i] = PutEnemyToSleep(enemy);
            }

            _asleep = true;
        }

        private void SelectFormation()
        {
            if (_formationSelected)
                return;
            _formationSelected = true;

            // Q1's authored order is Zombie, Rat, Archer. Leave the authored roster intact.
            if (_zoneId != "Q1" || _run == null || _enemies == null || _enemies.Length != 3 ||
                !HasEnemyKind(_enemies[0], "Zombie") || !HasEnemyKind(_enemies[1], "Rat") || !HasEnemyKind(_enemies[2], "Archer"))
                return;

            int excludedIndex = (_run.FormationSeed & 1) == 0 ? 2 : 1;
            _excludedEnemy = _enemies[excludedIndex];
            PutEnemyToSleep(_excludedEnemy);
            _excludedEnemy.gameObject.SetActive(false);
        }

        private static bool HasEnemyKind(EnemyController enemy, string id) =>
            enemy != null && enemy.Data != null && enemy.Data.DcId == id;

        private static Func<DamageInfo, bool> PutEnemyToSleep(EnemyController enemy)
        {
            enemy.enabled = false;
            if (enemy.TryGetComponent<Rigidbody2D>(out var body))
            {
                body.linearVelocity = Vector2.zero;
                body.angularVelocity = 0f;
                body.simulated = false;
            }

            if (!enemy.TryGetComponent<Health>(out var health))
                return null;

            var savedFilter = health.DamageFilter;
            health.DamageFilter = static _ => false;
            return savedFilter;
        }

        public bool ContainsPoint(Vector2 feet) =>
            feet.x >= _minBounds.x && feet.x <= _maxBounds.x &&
            feet.y >= _minBounds.y && feet.y <= _maxBounds.y;

        public static Vector2 GetColliderFeet(BoxCollider2D collider)
        {
            float scaleSignY = collider.transform.lossyScale.y < 0f ? -1f : 1f;
            float localHalfHeight = (collider.size.y * 0.5f + collider.edgeRadius) * scaleSignY;
            Vector3 localFeet = new Vector3(collider.offset.x, collider.offset.y - localHalfHeight, 0f);
            return collider.transform.TransformPoint(localFeet);
        }

        /// <summary>
        /// Evaluates the assigned Player's main collider feet against the inclusive zone bounds.
        /// </summary>
        public bool Evaluate()
        {
            var expectedCollider = ResolvePlayerCollider();
            var expectedHealth = ResolvePlayerHealth();
            return TryActivateFor(expectedCollider, expectedHealth);
        }

        /// <summary>
        /// Validates that candidateCollider is the exact assigned Player main collider, Player is alive,
        /// run is Playing, and feet are inside [MinBounds, MaxBounds].
        /// </summary>
        public bool TryActivateFor(Collider2D candidateCollider, Health candidateHealth = null)
        {
            if (_activated)
                return false;

            if (_run == null || !_run.IsPlaying)
                return false;

            var expectedCollider = ResolvePlayerCollider();
            if (expectedCollider == null || candidateCollider != expectedCollider)
                return false;

            var health = candidateHealth != null ? candidateHealth : ResolvePlayerHealth();
            if (health == null || !health.IsAlive)
                return false;

            Vector2 feet = GetColliderFeet(expectedCollider);
            if (!ContainsPoint(feet))
                return false;

            WakeEnemies();
            return true;
        }

        private void WakeEnemies()
        {
            SelectFormation();
            // Mark opened BEFORE enabling any enemy (Plan §4 W1).
            _activated = true;
            _asleep = false;

            int count = _enemies != null ? _enemies.Length : 0;
            for (int i = 0; i < count; i++)
            {
                var enemy = _enemies[i];
                if (enemy == null || enemy == _excludedEnemy)
                    continue;

                if (enemy.TryGetComponent<Health>(out var health))
                {
                    if (_savedDamageFilters != null && i < _savedDamageFilters.Length)
                        health.DamageFilter = _savedDamageFilters[i];
                    else
                        health.DamageFilter = null;
                }

                if (enemy.TryGetComponent<Rigidbody2D>(out var body))
                    body.simulated = true;

                enemy.enabled = true;
                EnemyWoken?.Invoke(enemy);
            }

            ZoneActivated?.Invoke(this);
        }

        private PlayerController ResolvePlayer() =>
            _player != null ? _player : (_run != null ? _run.Player : null);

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
    }

    [Serializable]
    internal sealed class EncounterClearReward
    {
        [SerializeField, Min(1)] private int _gold;
        [SerializeField] private Transform _anchor;
        [SerializeField] private SpriteRenderer _chest;
        [SerializeField] private Sprite _openedSprite;
        [SerializeField] private GameObject _prompt;
        [SerializeField] private Text _label;
        [SerializeField] private GameObject _readyGlow;
        [SerializeField] private InputActionAsset _inputActions;
        [SerializeField] private VfxSpawner _vfx;
        [SerializeField] private VfxDefinition _claimVfx;

        private InputAction _interact;
        private int _displayedCount = -1;
        private int _displayedRequired = -1;
        private bool _displayedGamepad;
        private bool _hasDisplayed;

        public bool IsConfigured => _gold > 0 && _anchor != null && _chest != null;
        public bool IsClaimed { get; private set; }
        public Vector2 MarkerPosition => (Vector2)_anchor.position + Vector2.up * 0.6f;

        public void InvalidatePromptCache() => _hasDisplayed = false;

        public bool IsNear(Vector2 feet)
        {
            Vector2 offset = feet - (Vector2)_anchor.position;
            return Mathf.Abs(offset.x) <= 1.4f && Mathf.Abs(offset.y) <= 0.75f;
        }

        public void Tick(bool nearby, int defeated, int required)
        {
            bool ready = !IsClaimed && required > 0 && defeated == required;
            if (_prompt != null && _prompt.activeSelf != nearby)
                _prompt.SetActive(nearby);
            if (_readyGlow != null && _readyGlow.activeSelf != ready)
                _readyGlow.SetActive(ready);
            if (!nearby || IsClaimed)
                return;

            bool isGamepad = InputPromptGlyphProvider.IsGamepadActive;
            if (_label != null && (!_hasDisplayed || _displayedCount != defeated || _displayedRequired != required || _displayedGamepad != isGamepad))
            {
                _displayedCount = defeated;
                _displayedRequired = required;
                _displayedGamepad = isGamepad;
                _hasDisplayed = true;
                string badge = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Interact);
                _label.text = ready ? $"{badge} Nhận {_gold} vàng" : $"Dọn khu chứa · {defeated}/{required}";
            }

            if (MenuPauseState.IsPaused || PowerScrollInteraction.AnyHasFocusedScroll)
                return;

            _interact ??= _inputActions?.FindActionMap("Player")?.FindAction("Interact");
            if (ready && _interact != null && _interact.enabled && _interact.WasPressedThisFrame())
                Claim();
        }

        public void HidePrompt()
        {
            if (_prompt != null)
                _prompt.SetActive(false);
            if (_readyGlow != null)
                _readyGlow.SetActive(false);
        }

        private void Claim()
        {
            IsClaimed = true;
            if (_openedSprite != null)
                _chest.sprite = _openedSprite;
            _chest.color = new Color(0.55f, 0.58f, 0.62f, 1f);
            if (_readyGlow != null)
                _readyGlow.SetActive(false);
            if (_label != null)
                _label.text = "Đã nhận";
            Wallet.AddGold(_gold);
            if (_vfx != null && _claimVfx != null)
                _vfx.Play(_claimVfx, _chest.transform.position + Vector3.up * 0.65f);
        }
    }

    internal static class InteractablePromptGlyphHelper
    {
        private static readonly string[] LeadingBadges =
        {
            "[E / △ / Y]",
            "[E/△/Y]",
            "[E / Y]",
            "[E/Y]",
            "[E]",
            "[Y]"
        };

        public static void ResetCache(ref Text keycapGlyph, ref Text singleLabel, ref string cachedSuffix, ref bool initialized)
        {
            keycapGlyph = null;
            singleLabel = null;
            cachedSuffix = null;
            initialized = false;
        }

        public static void RefreshInteractBadge(
            GameObject promptIndicator,
            ref Text keycapGlyph,
            ref Text singleLabel,
            ref string cachedSuffix,
            ref bool initialized)
        {
            if (promptIndicator == null)
                return;

            if (!initialized)
            {
                initialized = true;
                Text[] texts = promptIndicator.GetComponentsInChildren<Text>(true);
                for (int i = 0; i < texts.Length; i++)
                {
                    Text candidate = texts[i];
                    if (candidate == null)
                        continue;

                    if (string.Equals(candidate.gameObject.name, "KeycapGlyph", StringComparison.Ordinal))
                    {
                        keycapGlyph = candidate;
                        break;
                    }
                }

                if (keycapGlyph == null && texts.Length > 0)
                {
                    singleLabel = texts[0];
                    if (singleLabel != null && TryStripLeadingBadge(singleLabel.text, out string suffix))
                        cachedSuffix = suffix;
                }
            }

            if (keycapGlyph != null)
            {
                keycapGlyph.text = InputPromptGlyphProvider.GetKeyLabel(PromptAction.Interact);
                return;
            }

            if (singleLabel != null && !string.IsNullOrEmpty(cachedSuffix))
                singleLabel.text = $"{InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Interact)}{cachedSuffix}";
        }

        public static bool TryStripLeadingBadge(string text, out string suffix)
        {
            suffix = null;
            if (string.IsNullOrEmpty(text))
                return false;

            string trimmed = text.TrimStart();
            for (int i = 0; i < LeadingBadges.Length; i++)
            {
                string prefix = LeadingBadges[i];
                if (trimmed.StartsWith(prefix, StringComparison.Ordinal))
                {
                    suffix = trimmed.Substring(prefix.Length);
                    return true;
                }
            }

            return false;
        }
    }
}
