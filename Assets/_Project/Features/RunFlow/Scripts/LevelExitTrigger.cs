using System;
using System.Collections.Generic;
using System.Reflection;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.HUD;
using DeadCells.Player;
using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.RunFlow
{
    /// <summary>
    /// Stage 2 exit portal trigger. Displays a dark-backed dynamic Interact prompt when the living Player
    /// enters the trigger and triggers stage exit only on explicit Interact input (never instant touch).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider2D))]
    public sealed class LevelExitTrigger : MonoBehaviour
    {
        public const string PromptActionSuffix = "Kết thúc Cốt Đường";
        private static readonly Vector3 DefaultPromptLocalPosition = new Vector3(0f, 3.65f, 0f);
        private static readonly Color32 ObsidianBacking = new Color32(13, 15, 22, 236);

        private static bool s_inputFallbackResolved;
        private static PropertyInfo s_keyboardCurrentProp;
        private static PropertyInfo s_keyboardEKeyProp;
        private static PropertyInfo s_gamepadCurrentProp;
        private static PropertyInfo s_gamepadNorthProp;
        private static PropertyInfo s_buttonPressedProp;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetInputFallbackCache()
        {
            s_inputFallbackResolved = false;
            s_keyboardCurrentProp = null;
            s_keyboardEKeyProp = null;
            s_gamepadCurrentProp = null;
            s_gamepadNorthProp = null;
            s_buttonPressedProp = null;
        }

        [SerializeField] private RunSession _session;
        [SerializeField] private GameObject _promptIndicator;
        [SerializeField] private bool _requireExplicitInteract;

        private readonly HashSet<Collider2D> _overlappingPlayerColliders = new HashSet<Collider2D>();
        private BoxCollider2D _triggerZone;
        private PlayerController _player;
        private Health _playerHealth;
        private BoxCollider2D _playerCollider;
        private PlayerInputReader _playerInput;
        private Text _promptLabel;
        private bool _playerInside;
        private bool _promptVisible;
        private bool _deviceSubscribed;

        public RunSession Session => _session;
        public Func<RunSession, bool> CustomTransitionHandler { get; private set; }
        public bool RequireExplicitInteract => _requireExplicitInteract;
        public bool PlayerInside => _playerInside;
        public bool PromptVisible => _promptVisible;
        public GameObject PromptIndicator => _promptIndicator;

        public void Configure(RunSession session)
        {
            _session = session;
            RefreshVisualState();
        }

        public void SetRequireExplicitInteract(bool requireExplicitInteract)
        {
            _requireExplicitInteract = requireExplicitInteract;
            RefreshVisualState();
        }

        public void SetCustomTransitionHandler(Func<RunSession, bool> handler) => CustomTransitionHandler = handler;

        private void Reset()
        {
            var box = GetComponent<BoxCollider2D>();
            if (box != null)
                box.isTrigger = true;
        }

        private void Awake()
        {
            _triggerZone = GetComponent<BoxCollider2D>();
            if (_promptIndicator != null)
                _promptLabel = _promptIndicator.GetComponentInChildren<Text>(true);
            RefreshVisualState();
        }

        private void OnEnable()
        {
            SubscribeDeviceChanges();
            RefreshVisualState();
        }

        private void OnDisable()
        {
            UnsubscribeDeviceChanges();
            _overlappingPlayerColliders.Clear();
            _playerInside = false;
            SetPromptVisible(false);
        }

        private void OnDestroy()
        {
            UnsubscribeDeviceChanges();
        }

        private void LateUpdate()
        {
            RefreshVisualState();

            if (!_requireExplicitInteract || !_promptVisible)
                return;

            if (WasInteractPressedThisFrame())
                TryTriggerExit();
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!IsPlayerCollider(other))
                return;

            _overlappingPlayerColliders.Add(other);
            CachePlayerFromCollider(other);
            _playerInside = true;

            if (!_requireExplicitInteract)
            {
                TryTriggerExit();
                return;
            }

            RefreshVisualState();
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (other == null)
                return;

            if (_overlappingPlayerColliders.Remove(other))
                RefreshVisualState();
        }

        public void RefreshVisualState()
        {
            PruneOverlappingColliders();
            bool inTrigger = _overlappingPlayerColliders.Count > 0 || IsResolvedPlayerInsideBounds();
            _playerInside = inTrigger;

            bool canShow = _requireExplicitInteract
                && inTrigger
                && _session != null && !_session.IsEnded
                && !MenuPauseState.IsPaused
                && !PowerScrollInteraction.AnyHasFocusedScroll
                && IsPlayerAliveAndFree();

            if (canShow)
            {
                EnsurePromptIndicator();
                RefreshPromptText();
            }

            SetPromptVisible(canShow);
        }

        public bool TryTriggerExit()
        {
            RefreshVisualState();

            if (_session == null || _session.IsEnded)
                return false;

            if (!_playerInside || MenuPauseState.IsPaused || PowerScrollInteraction.AnyHasFocusedScroll)
                return false;

            if (!IsPlayerAliveAndFree())
                return false;

            if (CustomTransitionHandler != null && CustomTransitionHandler(_session))
            {
                SetPromptVisible(false);
                return true;
            }

            bool completed = _session.CompleteRun();
            if (completed)
                SetPromptVisible(false);
            return completed;
        }

        private void SetPromptVisible(bool visible)
        {
            _promptVisible = visible;
            if (_promptIndicator != null && _promptIndicator.activeSelf != visible)
                _promptIndicator.SetActive(visible);
        }

        private void EnsurePromptIndicator()
        {
            if (_promptIndicator != null)
            {
                if (_promptLabel == null)
                    _promptLabel = _promptIndicator.GetComponentInChildren<Text>(true);
                return;
            }

            Transform existing = transform.Find("PromptIndicator");
            if (existing != null)
            {
                _promptIndicator = existing.gameObject;
                _promptLabel = _promptIndicator.GetComponentInChildren<Text>(true);
                return;
            }

            if (!Application.isPlaying)
                return;

            var promptGo = new GameObject("PromptIndicator", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            promptGo.transform.SetParent(transform, false);
            promptGo.transform.localPosition = DefaultPromptLocalPosition;
            promptGo.transform.localScale = new Vector3(0.01f, 0.01f, 1f);

            var rect = (RectTransform)promptGo.transform;
            rect.sizeDelta = new Vector2(360f, 62f);

            var canvas = promptGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.overrideSorting = true;
            int vfxLayerId = SortingLayer.NameToID("VFX");
            if (vfxLayerId != 0)
                canvas.sortingLayerID = vfxLayerId;
            canvas.sortingOrder = 25;

            var group = promptGo.GetComponent<CanvasGroup>();
            group.alpha = 1f;
            group.blocksRaycasts = false;
            group.interactable = false;

            var backingGo = new GameObject("DarkBacking", typeof(RectTransform), typeof(Image));
            backingGo.transform.SetParent(promptGo.transform, false);
            var backingRect = (RectTransform)backingGo.transform;
            backingRect.anchorMin = Vector2.zero;
            backingRect.anchorMax = Vector2.one;
            backingRect.offsetMin = new Vector2(3f, 3f);
            backingRect.offsetMax = new Vector2(-3f, -3f);
            var backingImg = backingGo.GetComponent<Image>();
            backingImg.color = ObsidianBacking;
            backingImg.raycastTarget = false;

            var frameGo = new GameObject("OuterGoldFrame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(promptGo.transform, false);
            var frameRect = (RectTransform)frameGo.transform;
            frameRect.anchorMin = Vector2.zero;
            frameRect.anchorMax = Vector2.one;
            frameRect.offsetMin = Vector2.zero;
            frameRect.offsetMax = Vector2.zero;
            var frameImg = frameGo.GetComponent<Image>();
            GothicUiChrome.ApplyNineSliceFrame(frameImg, new Color(1f, 1f, 1f, 0.96f), pixelsPerUnitMultiplier: 4.85f, raycastTarget: false);
            frameImg.fillCenter = false;

            var textGo = new GameObject("ActionLabel", typeof(RectTransform), typeof(Text), typeof(Shadow));
            textGo.transform.SetParent(promptGo.transform, false);
            var textRect = (RectTransform)textGo.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(18f, 6f);
            textRect.offsetMax = new Vector2(-18f, -6f);

            var label = textGo.GetComponent<Text>();
            Font displayFont = GothicUiChrome.ResolveDisplayFont();
            if (displayFont != null)
                label.font = displayFont;
            label.fontSize = 20;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = GothicUiChrome.BrightGold;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;

            var shadow = textGo.GetComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.92f);
            shadow.effectDistance = new Vector2(1.2f, -1.2f);

            _promptIndicator = promptGo;
            _promptLabel = label;
            _promptIndicator.SetActive(false);
        }

        private void RefreshPromptText()
        {
            if (_promptLabel == null)
                return;

            string badge = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Interact);
            _promptLabel.text = $"{badge} {PromptActionSuffix}";
        }

        private bool IsPlayerAliveAndFree()
        {
            Health health = ResolvePlayerHealth();
            if (health != null && !health.IsAlive)
                return false;

            PlayerController player = ResolvePlayer();
            if (player != null)
            {
                if (player.IsInScriptedSequence)
                    return false;
                if (player.RunStats != null && player.RunStats.BlocksGameplayInput)
                    return false;
            }

            return true;
        }

        private bool IsResolvedPlayerInsideBounds()
        {
            if (_triggerZone == null)
                _triggerZone = GetComponent<BoxCollider2D>();
            if (_triggerZone == null)
                return false;

            BoxCollider2D playerCol = ResolvePlayerCollider();
            if (playerCol == null)
                return false;

            Bounds tb = ColliderBoundsUtility.GetWorldBounds(_triggerZone);
            Bounds ab = ColliderBoundsUtility.GetWorldBounds(playerCol);
            return ab.max.x >= tb.min.x && ab.min.x <= tb.max.x
                && ab.max.y >= tb.min.y && ab.min.y <= tb.max.y;
        }

        private void PruneOverlappingColliders()
        {
            if (_overlappingPlayerColliders.Count == 0)
                return;

            _overlappingPlayerColliders.RemoveWhere(c => c == null || !c.gameObject.activeInHierarchy);
        }

        private static bool IsPlayerCollider(Collider2D other)
        {
            if (other == null)
                return false;

            // Player layer is index 7.
            return other.gameObject.layer == 7 || other.CompareTag("Player");
        }

        private void CachePlayerFromCollider(Collider2D other)
        {
            if (other == null)
                return;

            if (_player == null)
                _player = other.GetComponent<PlayerController>() ?? other.GetComponentInParent<PlayerController>();
            if (_playerHealth == null)
                _playerHealth = other.GetComponent<Health>() ?? other.GetComponentInParent<Health>();
            if (_playerInput == null)
                _playerInput = other.GetComponent<PlayerInputReader>() ?? other.GetComponentInParent<PlayerInputReader>();
            if (_playerCollider == null && _player != null)
                _playerCollider = _player.GetComponent<BoxCollider2D>();
        }

        private PlayerController ResolvePlayer()
        {
            if (_player == null && Application.isPlaying)
                _player = FindAnyObjectByType<PlayerController>();
            return _player;
        }

        private Health ResolvePlayerHealth()
        {
            if (_playerHealth != null)
                return _playerHealth;

            PlayerController p = ResolvePlayer();
            if (p != null)
                _playerHealth = p.Health != null ? p.Health : p.GetComponent<Health>();
            return _playerHealth;
        }

        private BoxCollider2D ResolvePlayerCollider()
        {
            if (_playerCollider != null)
                return _playerCollider;

            PlayerController p = ResolvePlayer();
            if (p != null)
                _playerCollider = p.GetComponent<BoxCollider2D>();
            return _playerCollider;
        }

        private bool WasInteractPressedThisFrame()
        {
            if (_playerInput == null)
            {
                PlayerController p = ResolvePlayer();
                if (p != null)
                    _playerInput = p.GetComponent<PlayerInputReader>();
            }

            if (_playerInput != null && _playerInput.isActiveAndEnabled && _playerInput.InteractPressed)
                return true;

            return WasRawInteractKeyPressedFallback();
        }

        private static bool WasRawInteractKeyPressedFallback()
        {
            EnsureInputFallbackResolved();
            if (s_buttonPressedProp == null)
                return false;

            try
            {
                object kb = s_keyboardCurrentProp?.GetValue(null);
                if (kb != null && s_keyboardEKeyProp != null)
                {
                    object eKey = s_keyboardEKeyProp.GetValue(kb);
                    if (eKey != null && (bool)s_buttonPressedProp.GetValue(eKey))
                        return true;
                }

                object gp = s_gamepadCurrentProp?.GetValue(null);
                if (gp != null && s_gamepadNorthProp != null)
                {
                    object north = s_gamepadNorthProp.GetValue(gp);
                    if (north != null && (bool)s_buttonPressedProp.GetValue(north))
                        return true;
                }
            }
            catch
            {
                // Ignore InputSystem teardown edge cases.
            }

            return false;
        }

        private static void EnsureInputFallbackResolved()
        {
            if (s_inputFallbackResolved)
                return;
            s_inputFallbackResolved = true;

            Type kbType = Type.GetType("UnityEngine.InputSystem.Keyboard, Unity.InputSystem", throwOnError: false);
            Type gpType = Type.GetType("UnityEngine.InputSystem.Gamepad, Unity.InputSystem", throwOnError: false);
            Type btnType = Type.GetType("UnityEngine.InputSystem.Controls.ButtonControl, Unity.InputSystem", throwOnError: false);

            s_keyboardCurrentProp = kbType?.GetProperty("current", BindingFlags.Public | BindingFlags.Static);
            s_keyboardEKeyProp = kbType?.GetProperty("eKey", BindingFlags.Public | BindingFlags.Instance);
            s_gamepadCurrentProp = gpType?.GetProperty("current", BindingFlags.Public | BindingFlags.Static);
            s_gamepadNorthProp = gpType?.GetProperty("buttonNorth", BindingFlags.Public | BindingFlags.Instance);
            s_buttonPressedProp = btnType?.GetProperty("wasPressedThisFrame", BindingFlags.Public | BindingFlags.Instance);
        }

        private void HandleInputDeviceChanged(bool _)
        {
            RefreshPromptText();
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
    }
}
