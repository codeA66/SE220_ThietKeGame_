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
    /// Interactive lore tablet that toggles an in-world/UI lore banner when a living Player
    /// interacts inside its trigger during Playing, and auto-closes when walking away or when the run ends.
    /// </summary>
    public sealed class LoreTablet : MonoBehaviour
    {
        private const float FadeDurationSeconds = 0.15f;
        private const string DefaultDismissSuffix = " Đóng";

        [SerializeField] private string _tabletId;
        [SerializeField] private string _loreTitle;
        [SerializeField, TextArea] private string _loreBody;
        [SerializeField] private LevelRunController _run;
        [SerializeField] private PlayerController _player;
        [SerializeField] private Health _playerHealth;
        [SerializeField] private BoxCollider2D _playerCollider;
        [SerializeField] private BoxCollider2D _triggerZone;
        [SerializeField] private InputActionAsset _inputActions;
        [SerializeField] private string _actionMapName = "Player";
        [SerializeField] private string _interactActionName = "Interact";
        [SerializeField] private GameObject _promptIndicator;
        [SerializeField] private GameObject _loreBannerRoot;
        [SerializeField] private Text _loreBannerText;

        private InputAction _interactAction;
        private CanvasGroup _promptCanvasGroup;
        private CanvasGroup _bannerCanvasGroup;
        private Text _bannerTitleText;
        private Text _promptKeycapText;
        private Text _promptSingleLabel;
        private string _promptCachedSuffix;
        private bool _promptLabelCached;
        private Text _dismissHintText;
        private string _dismissHintSuffix;
        private bool _deviceSubscribed;
        private bool _isReading;
        private int _readCount;
        private bool _promptVisible;

        public string TabletId => _tabletId;
        public string LoreTitle => _loreTitle;
        public string LoreBody => _loreBody;
        public bool IsReading => _isReading;
        public int ReadCount => _readCount;
        public bool PromptVisible => _promptVisible;
        public BoxCollider2D TriggerZone => _triggerZone;
        public GameObject PromptIndicator => _promptIndicator;
        public GameObject LoreBannerRoot => _loreBannerRoot;
        public InputActionAsset InputActions => _inputActions;

        public event Action<LoreTablet, bool> ReadingStateChanged;

        public void Configure(
            string tabletId,
            string loreTitle,
            string loreBody,
            LevelRunController run,
            PlayerController player,
            BoxCollider2D triggerZone,
            InputActionAsset inputActions = null,
            GameObject promptIndicator = null,
            GameObject loreBannerRoot = null,
            Text loreBannerText = null,
            Health playerHealth = null,
            BoxCollider2D playerCollider = null)
        {
            UnsubscribeInput();
            _tabletId = tabletId;
            _loreTitle = loreTitle;
            _loreBody = loreBody;
            _run = run;
            _player = player;
            _triggerZone = triggerZone;
            _inputActions = inputActions;
            _promptIndicator = promptIndicator;
            _loreBannerRoot = loreBannerRoot;
            _loreBannerText = loreBannerText;
            _playerHealth = playerHealth;
            _playerCollider = playerCollider;
            _isReading = false;
            _readCount = 0;

            CacheVisualRefs();
            RefreshInputGlyphs();
            if (isActiveAndEnabled)
            {
                SubscribeInput();
                SubscribeDeviceChanges();
            }
            RefreshVisualState(snapImmediate: true);
        }

        private void Awake()
        {
            if (_triggerZone == null)
                _triggerZone = GetComponent<BoxCollider2D>();
            CacheVisualRefs();
            RefreshInputGlyphs();
            RefreshVisualState(snapImmediate: true);
        }

        private void OnEnable()
        {
            CacheVisualRefs();
            SubscribeInput();
            SubscribeDeviceChanges();
            RefreshInputGlyphs();
            RefreshVisualState(snapImmediate: !Application.isPlaying);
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
            RefreshVisualState(snapImmediate: !Application.isPlaying);
        }

        public void RefreshVisualState()
        {
            RefreshVisualState(snapImmediate: !Application.isPlaying);
        }

        private void RefreshVisualState(bool snapImmediate)
        {
            var health = ResolvePlayerHealth();
            var col = ResolvePlayerCollider();
            bool canInteract = _run != null && _run.IsPlaying
                && !IsInputBlocked()
                && health != null && health.IsAlive
                && IsColliderInTrigger(col);

            bool autoClosed = false;
            if (_isReading && !canInteract)
            {
                _isReading = false;
                autoClosed = true;
            }

            _promptVisible = !_isReading && canInteract;
            ApplyVisibility(_promptIndicator, _promptCanvasGroup, _promptVisible, snapImmediate);
            ApplyVisibility(_loreBannerRoot, _bannerCanvasGroup, _isReading, snapImmediate);

            if (autoClosed)
            {
                if (Application.isPlaying)
                    CombatAudioHub.Play(SfxId.UiCancel);
                ReadingStateChanged?.Invoke(this, false);
            }
        }

        public bool TryInteract()
        {
            if (_run == null || !_run.IsPlaying || IsInputBlocked())
                return false;

            var health = ResolvePlayerHealth();
            if (health == null || !health.IsAlive)
                return false;

            var col = ResolvePlayerCollider();
            if (!IsColliderInTrigger(col))
                return false;

            _isReading = !_isReading;
            if (_isReading)
            {
                _readCount++;
                ApplyBannerCopy();
                RefreshInputGlyphs();
            }

            if (Application.isPlaying)
                CombatAudioHub.Play(_isReading ? SfxId.UiConfirm : SfxId.UiCancel);

            RefreshVisualState(snapImmediate: !Application.isPlaying);
            ReadingStateChanged?.Invoke(this, _isReading);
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

        private void OnInteractStarted(InputAction.CallbackContext context)
        {
            TryInteract();
        }

        private void HandleInputDeviceChanged(bool _)
        {
            RefreshInputGlyphs();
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

        private void CacheVisualRefs()
        {
            _promptCanvasGroup = ResolveCanvasGroup(_promptIndicator);
            _bannerCanvasGroup = ResolveCanvasGroup(_loreBannerRoot);
            _bannerTitleText = FindDescendantText(_loreBannerRoot, "TitleText");
            _promptKeycapText = FindDescendantText(_promptIndicator, "KeycapGlyph");
            InteractablePromptGlyphHelper.ResetCache(ref _promptKeycapText, ref _promptSingleLabel, ref _promptCachedSuffix, ref _promptLabelCached);
            _dismissHintText = FindDescendantText(_loreBannerRoot, "DismissHint");
            _dismissHintSuffix = ExtractDismissSuffix(_dismissHintText != null ? _dismissHintText.text : null);
        }

        private void ApplyBannerCopy()
        {
            if (_bannerTitleText == null && _loreBannerRoot != null)
                _bannerTitleText = FindDescendantText(_loreBannerRoot, "TitleText");

            Text bodyText = _loreBannerText != null
                ? _loreBannerText
                : FindDescendantText(_loreBannerRoot, "LoreText");

            if (_bannerTitleText != null && bodyText != null && _bannerTitleText != bodyText)
            {
                _bannerTitleText.text = _loreTitle ?? string.Empty;
                bodyText.text = _loreBody ?? string.Empty;
                return;
            }

            if (_loreBannerText != null)
                _loreBannerText.text = $"{_loreTitle}\n{_loreBody}";
            else if (bodyText != null)
                bodyText.text = $"{_loreTitle}\n{_loreBody}";
        }

        private void RefreshInputGlyphs()
        {
            InteractablePromptGlyphHelper.RefreshInteractBadge(
                _promptIndicator,
                ref _promptKeycapText,
                ref _promptSingleLabel,
                ref _promptCachedSuffix,
                ref _promptLabelCached);

            if (_dismissHintText != null)
            {
                string suffix = string.IsNullOrEmpty(_dismissHintSuffix) ? DefaultDismissSuffix : _dismissHintSuffix;
                _dismissHintText.text = $"{InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Interact)}{suffix}";
            }
        }

        private static CanvasGroup ResolveCanvasGroup(GameObject target)
        {
            if (target == null)
                return null;

            if (target.TryGetComponent(out CanvasGroup group))
                return group;

            if (!Application.isPlaying)
                return null;

            group = target.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            return group;
        }

        private static void ApplyVisibility(GameObject target, CanvasGroup group, bool visible, bool snapImmediate)
        {
            if (target == null)
                return;

            if (!Application.isPlaying || snapImmediate || group == null)
            {
                if (group != null)
                    group.alpha = visible ? 1f : 0f;
                if (target.activeSelf != visible)
                    target.SetActive(visible);
                return;
            }

            float step = Time.unscaledDeltaTime > 0f ? Time.unscaledDeltaTime / FadeDurationSeconds : 0f;
            if (visible)
            {
                if (!target.activeSelf)
                {
                    group.alpha = 0f;
                    target.SetActive(true);
                }

                if (step > 0f)
                    group.alpha = Mathf.MoveTowards(group.alpha, 1f, step);
            }
            else
            {
                if (!target.activeSelf)
                {
                    group.alpha = 0f;
                    return;
                }

                if (step > 0f)
                    group.alpha = Mathf.MoveTowards(group.alpha, 0f, step);

                if (group.alpha <= 0.001f)
                {
                    group.alpha = 0f;
                    target.SetActive(false);
                }
            }
        }

        private static Text FindDescendantText(GameObject root, string childName)
        {
            if (root == null || string.IsNullOrEmpty(childName))
                return null;

            Text[] texts = root.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] != null && string.Equals(texts[i].gameObject.name, childName, StringComparison.Ordinal))
                    return texts[i];
            }

            return null;
        }

        private static string ExtractDismissSuffix(string currentText)
        {
            if (string.IsNullOrWhiteSpace(currentText))
                return DefaultDismissSuffix;

            string trimmed = currentText.Trim();
            if (trimmed.StartsWith("[", StringComparison.Ordinal))
            {
                int closing = trimmed.IndexOf(']');
                if (closing > 0 && closing < trimmed.Length - 1)
                    return trimmed.Substring(closing + 1);
            }

            return DefaultDismissSuffix;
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
    }
}
