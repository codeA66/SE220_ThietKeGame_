using System;
using System.Collections.Generic;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.VFX;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadCells.NhaGiamGiengChuong
{
    /// <summary>
    /// Fast-travel stone. Auto-discovers on proximity during Playing; pairs 1-to-1 when &lt;= 2 discovered gates
    /// exist in the scene, and routes across a deterministic interconnected ring once 3+ gates are discovered.
    /// Enforces a shared cooldown across origin and destination gates to prevent bounce-back loops.
    /// </summary>
    public sealed class TeleportGate : MonoBehaviour, IMinimapMarkerSource
    {
        public const float TeleportCooldownSeconds = 0.25f;

        private static readonly List<TeleportGate> s_activeGates = new List<TeleportGate>();
        private static readonly List<TeleportGate> s_scratch = new List<TeleportGate>();

        private static readonly Comparison<TeleportGate> GateOrderComparison = CompareGateOrder;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry()
        {
            s_activeGates.Clear();
            s_scratch.Clear();
        }

        private static readonly SparkBurst ArrivalSparksWithFlash = new SparkBurst(
            30,
            SparkBurst.Shield.SpeedMin, SparkBurst.Shield.SpeedMax,
            SparkBurst.Shield.ConeMin, SparkBurst.Shield.ConeMax,
            SparkBurst.Shield.LifeMin, SparkBurst.Shield.LifeMax,
            SparkBurst.Shield.SizeMin, SparkBurst.Shield.SizeMax,
            SparkBurst.Shield.Bounce,
            SparkBurst.Shield.FlashRadius,
            SparkBurst.Shield.GravityScale,
            SparkBurst.Shield.Monotone);

        private static readonly SparkBurst ArrivalSparksNoFlash = new SparkBurst(
            30,
            SparkBurst.Shield.SpeedMin, SparkBurst.Shield.SpeedMax,
            SparkBurst.Shield.ConeMin, SparkBurst.Shield.ConeMax,
            SparkBurst.Shield.LifeMin, SparkBurst.Shield.LifeMax,
            SparkBurst.Shield.SizeMin, SparkBurst.Shield.SizeMax,
            SparkBurst.Shield.Bounce,
            0f,
            SparkBurst.Shield.GravityScale,
            SparkBurst.Shield.Monotone);

        [SerializeField] private string _gateId;
        [SerializeField] private LevelRunController _run;
        [SerializeField] private PlayerController _player;
        [SerializeField] private Health _playerHealth;
        [SerializeField] private BoxCollider2D _playerCollider;
        [SerializeField] private BoxCollider2D _triggerZone;
        [SerializeField] private TeleportGate _pairedGate;
        [SerializeField] private bool _startsDiscovered;
        [SerializeField] private Vector2 _arrivalOffset;
        [SerializeField] private InputActionAsset _inputActions;
        [SerializeField] private string _actionMapName = "Player";
        [SerializeField] private string _interactActionName = "Interact";
        [SerializeField] private GameObject _promptIndicator;
        [SerializeField] private GameObject _lockedHintIndicator;
        [SerializeField] private CameraFollow2D _camera;
        [SerializeField] private PowerScrollInteraction _powerScrolls;
        [SerializeField] private SpriteRenderer _stoneRenderer;
        [SerializeField] private Sprite _inactiveSprite;
        [SerializeField] private Sprite _activeSprite;

        private InputAction _interactAction;
        private VfxSpawner _vfx;
        private bool _isDiscovered;
        private bool _promptVisible;
        private bool _lockedHintVisible;
        private int _teleportCount;
        private float _cooldownUntilTime = -10f;
        private Text _promptKeycapGlyph;
        private Text _promptSingleLabel;
        private string _promptCachedSuffix;
        private bool _promptLabelCached;
        private bool _deviceSubscribed;

        public string GateId => _gateId;
        public TeleportGate PairedGate => _pairedGate;
        public bool IsDiscovered => _isDiscovered;
        public bool CanTeleport => _isDiscovered && ResolveDestinationGate() != null;
        public Vector2 ArrivalFeetPosition => (Vector2)transform.position + _arrivalOffset;
        public int TeleportCount => _teleportCount;
        public bool PromptVisible => _promptVisible;
        public bool LockedHintVisible => _lockedHintVisible;
        public BoxCollider2D TriggerZone => _triggerZone;
        public GameObject PromptIndicator => _promptIndicator;
        public GameObject LockedHintIndicator => _lockedHintIndicator;
        public InputActionAsset InputActions => _inputActions;

        bool IMinimapMarkerSource.TryGetMarker(out MinimapMarker marker)
        {
            var kind = MinimapMarkerKind.TeleportUnvisited;
            if (IsDiscovered)
                kind = CanTeleport ? MinimapMarkerKind.Teleport : MinimapMarkerKind.TeleportLocked;
            marker = new MinimapMarker(transform.position, kind);
            return true;
        }

        public event Action<TeleportGate> Discovered;
        public event Action<TeleportGate, TeleportGate> Teleported;

        public void Configure(
            string gateId,
            LevelRunController run,
            PlayerController player,
            BoxCollider2D triggerZone,
            TeleportGate pairedGate,
            bool startsDiscovered,
            Vector2 arrivalOffset,
            InputActionAsset inputActions = null,
            GameObject promptIndicator = null,
            SpriteRenderer stoneRenderer = null,
            Sprite inactiveSprite = null,
            Sprite activeSprite = null,
            Health playerHealth = null,
            BoxCollider2D playerCollider = null)
        {
            UnsubscribeInput();
            _gateId = gateId;
            _run = run;
            _player = player;
            _triggerZone = triggerZone;
            _pairedGate = pairedGate;
            _startsDiscovered = startsDiscovered;
            _arrivalOffset = arrivalOffset;
            _inputActions = inputActions;
            _promptIndicator = promptIndicator;
            _stoneRenderer = stoneRenderer;
            _inactiveSprite = inactiveSprite;
            _activeSprite = activeSprite;
            _playerHealth = playerHealth;
            _playerCollider = playerCollider;

            _isDiscovered = startsDiscovered;
            _teleportCount = 0;
            _cooldownUntilTime = -10f;
            InteractablePromptGlyphHelper.ResetCache(ref _promptKeycapGlyph, ref _promptSingleLabel, ref _promptCachedSuffix, ref _promptLabelCached);

            ApplyStoneSprite();
            if (isActiveAndEnabled)
            {
                RegisterActiveGate(this);
                SubscribeInput();
                SubscribeDeviceChanges();
            }
            RefreshVisualState();
        }

        private void Awake()
        {
            if (_triggerZone == null)
                _triggerZone = GetComponent<BoxCollider2D>();

            if (_startsDiscovered)
                _isDiscovered = true;

            ApplyStoneSprite();
            RefreshVisualState();
        }

        private void OnEnable()
        {
            RegisterActiveGate(this);
            SubscribeInput();
            SubscribeDeviceChanges();
            RefreshVisualState();
        }

        private void OnDisable()
        {
            UnregisterActiveGate(this);
            UnsubscribeInput();
            UnsubscribeDeviceChanges();
        }

        private void OnDestroy()
        {
            UnregisterActiveGate(this);
            UnsubscribeInput();
            UnsubscribeDeviceChanges();
        }

        private void Update()
        {
            RefreshVisualState();
        }

        public void Discover()
        {
            if (_isDiscovered)
                return;

            _isDiscovered = true;
            ApplyStoneSprite();
            Discovered?.Invoke(this);
        }

        public void RefreshVisualState()
        {
            var health = ResolvePlayerHealth();
            var col = ResolvePlayerCollider();
            bool inTrigger = IsColliderInTrigger(col);
            bool playingAndAlive = _run != null && _run.IsPlaying
                && !MenuPauseState.IsPaused
                && !IsInputBlocked()
                && health != null && health.IsAlive;

            if (!_isDiscovered && playingAndAlive && inTrigger)
                Discover();

            ApplyStoneSprite();

            _promptVisible = playingAndAlive
                && CanTeleport
                && inTrigger
                && Time.unscaledTime >= _cooldownUntilTime;

            if (_promptIndicator != null)
            {
                if (_promptVisible)
                    RefreshPromptGlyph();
                _promptIndicator.SetActive(_promptVisible);
            }

            bool showLockedHint = playingAndAlive
                && inTrigger
                && _isDiscovered
                && !CanTeleport;
            _lockedHintVisible = showLockedHint;
            if (_lockedHintIndicator != null)
                _lockedHintIndicator.SetActive(showLockedHint);
        }

        public int GetDiscoveredNetworkGates(List<TeleportGate> results)
        {
            if (results == null)
                return 0;

            results.Clear();
            Scene localScene = gameObject.scene;
            for (int i = s_activeGates.Count - 1; i >= 0; i--)
            {
                TeleportGate gate = s_activeGates[i];
                if (gate == null)
                {
                    s_activeGates.RemoveAt(i);
                    continue;
                }

                if (gate.isActiveAndEnabled && gate._isDiscovered && gate.gameObject.scene == localScene)
                    results.Add(gate);
            }

            if (_isDiscovered && isActiveAndEnabled && !results.Contains(this))
                results.Add(this);

            results.Sort(GateOrderComparison);
            return results.Count;
        }

        public TeleportGate ResolveDestinationGate()
        {
            if (!_isDiscovered)
                return null;

            GetDiscoveredNetworkGates(s_scratch);
            if (s_scratch.Count <= 2)
                return _pairedGate != null && _pairedGate != this && _pairedGate._isDiscovered ? _pairedGate : null;

            int idx = s_scratch.IndexOf(this);
            if (idx >= 0)
            {
                TeleportGate next = s_scratch[(idx + 1) % s_scratch.Count];
                return next != this ? next : null;
            }

            return _pairedGate != null && _pairedGate != this && _pairedGate._isDiscovered ? _pairedGate : null;
        }

        private static void RegisterActiveGate(TeleportGate gate)
        {
            if (gate != null && !s_activeGates.Contains(gate))
                s_activeGates.Add(gate);
        }

        private static void UnregisterActiveGate(TeleportGate gate)
        {
            if (gate != null)
                s_activeGates.Remove(gate);
        }

        private static int CompareGateOrder(TeleportGate a, TeleportGate b)
        {
            if (ReferenceEquals(a, b))
                return 0;
            if (a == null)
                return -1;
            if (b == null)
                return 1;

            int cmp = string.Compare(a._gateId ?? string.Empty, b._gateId ?? string.Empty, StringComparison.Ordinal);
            if (cmp != 0)
                return cmp;

            cmp = string.Compare(a.gameObject.name, b.gameObject.name, StringComparison.Ordinal);
            if (cmp != 0)
                return cmp;

            Vector3 posA = a.transform.position;
            Vector3 posB = b.transform.position;
            cmp = posA.x.CompareTo(posB.x);
            return cmp != 0 ? cmp : posA.y.CompareTo(posB.y);
        }

        public bool TryTeleport() => TryTeleport(Time.unscaledTime);

        public bool TryTeleport(float currentTime)
        {
            if (_run == null || !_run.IsPlaying || MenuPauseState.IsPaused || IsInputBlocked())
                return false;

            var health = ResolvePlayerHealth();
            if (health == null || !health.IsAlive)
                return false;

            var col = ResolvePlayerCollider();
            if (!IsColliderInTrigger(col))
                return false;

            if (!_isDiscovered)
                Discover();

            TeleportGate dest = ResolveDestinationGate();
            if (dest == null || currentTime < _cooldownUntilTime)
                return false;

            var player = ResolvePlayer();
            Transform actorTransform = player != null ? player.transform : col.transform;

            Vector2 currentFeet = EncounterZone.GetColliderFeet(col);
            Vector2 delta = dest.ArrivalFeetPosition - currentFeet;
            actorTransform.position += (Vector3)delta;
            // Only the arrival: the camera snaps away, so a burst at this gate would never be on screen.
            if (Application.isPlaying)
            {
                if (_vfx == null)
                    _vfx = UnityEngine.Object.FindAnyObjectByType<VfxSpawner>();
                Vector2 arrival = dest.ArrivalFeetPosition;
                Vector2 burstOrigin = arrival + Vector2.up * 0.9f;
                if (_vfx != null)
                {
                    _vfx.Play(GeneratedVfx.WarpIn, burstOrigin, false, 0f, 1.3f);
                    _vfx.Play(GeneratedVfx.AscendBeam, arrival);
                }
                LayerMask groundMask = ResolveGroundMask(player);
                Sparks.Emit(burstOrigin, 1, ArrivalSparksWithFlash, groundMask, 50f);
                Sparks.Emit(burstOrigin, -1, ArrivalSparksNoFlash, groundMask, 50f);
            }

            if (actorTransform.TryGetComponent<Rigidbody2D>(out var rb))
            {
                rb.position = (Vector2)actorTransform.position;
                rb.linearVelocity = Vector2.zero;
            }

            Physics2D.SyncTransforms();

            if (_camera == null)
                _camera = UnityEngine.Object.FindAnyObjectByType<CameraFollow2D>();
            if (_camera != null)
            {
                _camera.SnapToTarget();
                if (Application.isPlaying)
                    _camera.Shake(0.25f, 0.3f);
            }
            CombatAudioHub.Play(SfxId.TeleportWarp);

            float cooldownUntil = currentTime + TeleportCooldownSeconds;
            _cooldownUntilTime = cooldownUntil;
            dest._cooldownUntilTime = cooldownUntil;
            _teleportCount++;

            RefreshVisualState();
            dest.RefreshVisualState();
            Teleported?.Invoke(this, dest);
            return true;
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

        private void ApplyStoneSprite()
        {
            if (_stoneRenderer == null)
                return;

            Sprite target = _isDiscovered ? _activeSprite : _inactiveSprite;
            if (target != null)
                _stoneRenderer.sprite = target;
        }

        private void OnInteractStarted(InputAction.CallbackContext context)
        {
            TryTeleport();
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

        private PlayerController ResolvePlayer() =>
            _player != null ? _player : (_run != null ? _run.Player : null);

        private static LayerMask ResolveGroundMask(PlayerController player)
        {
            if (player != null && player.Context != null && player.Context.GroundMask.value != 0)
                return player.Context.GroundMask;
            return LayerMask.GetMask("Ground", "OneWayPlatform");
        }

        private void RefreshPromptGlyph()
        {
            InteractablePromptGlyphHelper.RefreshInteractBadge(
                _promptIndicator,
                ref _promptKeycapGlyph,
                ref _promptSingleLabel,
                ref _promptCachedSuffix,
                ref _promptLabelCached);
        }

        private void HandleInputDeviceChanged(bool _)
        {
            RefreshPromptGlyph();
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

        private bool IsInputBlocked()
        {
            if (PowerScrollInteraction.AnyHasFocusedScroll)
                return true;

            var p = ResolvePlayer();
            if (p != null && p.RunStats != null && p.RunStats.BlocksGameplayInput)
                return true;

            if (_powerScrolls == null)
            {
                if (p != null)
                    _powerScrolls = p.GetComponentInChildren<PowerScrollInteraction>();
                if (_powerScrolls == null)
                    _powerScrolls = UnityEngine.Object.FindAnyObjectByType<PowerScrollInteraction>();
            }

            if (_powerScrolls != null)
                return _powerScrolls.HasFocusedScroll;

            return false;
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
    }
}
