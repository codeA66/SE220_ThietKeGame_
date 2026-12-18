using System;
using DeadCells.Combat;
using DeadCells.Core;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeadCells.Player
{
    /// <summary>A placed starter item or weapon variant. Ownership lives in the player loadout.</summary>
    public sealed class StarterWeaponPickup : MonoBehaviour
    {
        private const float CollectDuration = 0.32f;
        public const float MinPromptLocalY = 2.50f;

        [SerializeField] private PlayerWeaponSlot _slot;
        [SerializeField, Min(0.1f)] private float _range = 1.25f;
        [SerializeField] private SpriteRenderer _icon;
        [SerializeField] private Light2D _light;
        [SerializeField] private GameObject _prompt;
        [SerializeField] private MeleeVariant _swordVariant;
        [SerializeField] private RangedVariant _bowVariant;

        private Vector3 _iconOrigin;
        private Vector3 _iconScale;
        private Color _iconColor;
        private float _lightIntensity;
        private float _collectedAt;
        private bool _collected;
        private bool _focused;
        private bool _deviceSubscribed;
        private TextMesh _promptMesh;
        private string _promptTemplate;

        public PlayerWeaponSlot Slot => _slot;
        public bool IsImpactSword => _slot == PlayerWeaponSlot.Sword && _swordVariant == MeleeVariant.Impact;
        public bool IsShortstringBow => _slot == PlayerWeaponSlot.Bow && _bowVariant == RangedVariant.Shortstring;
        public bool IsVariant => IsImpactSword || IsShortstringBow;
        public bool IsAvailable => isActiveAndEnabled && !_collected;
        public event Action<Vector3> Collected;

        private void Awake()
        {
            if (_icon != null)
            {
                _iconOrigin = _icon.transform.localPosition;
                _iconScale = _icon.transform.localScale;
                _iconColor = _icon.color;
            }
            if (_light != null)
                _lightIntensity = _light.intensity;

            InitializePromptVisuals();
            if (_prompt != null)
                _prompt.SetActive(false);
        }

        private void OnEnable()
        {
            InitializePromptVisuals();
            SubscribeDeviceChanges();
            RefreshPromptText();
        }

        private void OnDisable()
        {
            UnsubscribeDeviceChanges();
        }

        private void OnDestroy()
        {
            UnsubscribeDeviceChanges();
        }

        public bool TryGetDistance(Vector2 position, out float distanceSquared)
        {
            distanceSquared = ((Vector2)transform.position - position).sqrMagnitude;
            return IsAvailable && distanceSquared <= _range * _range;
        }

        public void SetFocused(bool focused)
        {
            _focused = focused && !_collected;
            bool show = _focused && !MenuPauseState.IsPaused && !PowerScrollInteraction.AnyHasFocusedScroll;
            if (show)
                RefreshPromptText();
            if (_prompt != null && _prompt.activeSelf != show)
                _prompt.SetActive(show);
        }

        public bool TryCollect(PlayerWeaponLoadout loadout)
        {
            if (!IsAvailable || loadout == null || MenuPauseState.IsPaused || PowerScrollInteraction.AnyHasFocusedScroll)
                return false;
            if (!TryEquip(loadout))
                return false;

            _collected = true;
            _collectedAt = Time.time;
            SetFocused(false);
            Collected?.Invoke(_icon != null ? _icon.transform.position : transform.position);
            return true;
        }

        private bool TryEquip(PlayerWeaponLoadout loadout)
        {
            if (IsImpactSword)
                return loadout.TryEquipImpactSword();
            if (IsShortstringBow)
                return loadout.TryEquipShortstringBow();
            return loadout.TryAcquire(_slot);
        }

        private void Update()
        {
            if (!_collected)
            {
                if (_prompt != null)
                {
                    bool shouldShow = _focused && !MenuPauseState.IsPaused && !PowerScrollInteraction.AnyHasFocusedScroll;
                    if (_prompt.activeSelf != shouldShow)
                    {
                        if (shouldShow)
                            RefreshPromptText();
                        _prompt.SetActive(shouldShow);
                    }
                }

                float wave = Mathf.Sin(Time.time * 3f + (int)_slot * 1.5f);
                if (_icon != null)
                    _icon.transform.localPosition = _iconOrigin + Vector3.up * (0.12f * wave);
                if (_light != null)
                    _light.intensity = _lightIntensity * (1f + 0.18f * wave);
                return;
            }

            float progress = Mathf.Clamp01((Time.time - _collectedAt) / CollectDuration);
            if (_icon != null)
            {
                _icon.transform.localPosition = _iconOrigin + Vector3.up * (0.7f * progress);
                _icon.transform.localScale = _iconScale * (1f + 0.35f * progress);
                _icon.color = new Color(_iconColor.r, _iconColor.g, _iconColor.b, 1f - progress);
            }
            if (_light != null)
                _light.intensity = _lightIntensity * (1f - progress) * (2f - progress);
            if (progress >= 1f)
            {
                if (_icon != null)
                    _icon.enabled = false;
                if (_light != null)
                    _light.enabled = false;
                enabled = false;
            }
        }

        private void InitializePromptVisuals()
        {
            if (_prompt == null)
                return;

            Vector3 localPos = _prompt.transform.localPosition;
            if (localPos.y < MinPromptLocalY)
            {
                localPos.y = MinPromptLocalY;
                _prompt.transform.localPosition = localPos;
            }

            if (_promptMesh == null)
                _promptMesh = _prompt.GetComponentInChildren<TextMesh>(true);

            if (_promptMesh == null)
                return;

            if (string.IsNullOrEmpty(_promptTemplate))
                _promptTemplate = PlayerWorldPromptUtility.BuildPromptTemplate(_promptMesh.text, prependBadgeIfMissing: false);

            RefreshPromptText();
            PlayerWorldPromptUtility.EnsureTextMeshDarkBacking(_promptMesh);
        }

        private void RefreshPromptText()
        {
            if (_promptMesh == null)
                return;

            if (string.IsNullOrEmpty(_promptTemplate))
                _promptTemplate = PlayerWorldPromptUtility.BuildPromptTemplate(_promptMesh.text, prependBadgeIfMissing: false);

            string formatted = PlayerWorldPromptUtility.FormatPromptFromTemplate(_promptTemplate);
            if (!string.Equals(_promptMesh.text, formatted, StringComparison.Ordinal))
            {
                _promptMesh.text = formatted;
                PlayerWorldPromptUtility.EnsureTextMeshDarkBacking(_promptMesh);
            }
        }

        private void HandleDeviceChanged(bool _)
        {
            RefreshPromptText();
        }

        private void SubscribeDeviceChanges()
        {
            if (_deviceSubscribed)
                return;

            PlayerWorldPromptUtility.SubscribeDeviceChanged(HandleDeviceChanged);
            _deviceSubscribed = true;
        }

        private void UnsubscribeDeviceChanges()
        {
            if (!_deviceSubscribed)
                return;

            PlayerWorldPromptUtility.UnsubscribeDeviceChanged(HandleDeviceChanged);
            _deviceSubscribed = false;
        }
    }
}
