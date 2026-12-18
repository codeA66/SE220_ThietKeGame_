using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.HUD
{
    [DisallowMultipleComponent]
    public sealed class WeaponSlotView : MonoBehaviour
    {
        private static readonly Color EmptySilhouetteTint = new Color(0.62f, 0.65f, 0.74f, 0.45f);
        private static readonly Color OwnedInactiveIconTint = new Color(0.84f, 0.84f, 0.88f, 0.88f);
        private static readonly Color EmptyNameTint = GothicUiChrome.MutedAsh;

        [SerializeField] private Graphic _frame;
        [SerializeField] private Image _icon;
        [SerializeField] private Color _emptyColor = new Color32(114, 112, 126, 255);
        [SerializeField] private Color _ownedColor = new Color32(176, 138, 64, 255);
        [SerializeField] private Color _selectedColor = new Color32(236, 190, 86, 255);

        private bool _owned;
        private bool _equipped;
        private Color? _baseIconColor;
        private Color? _variantIconTint;

        private Image _nineSliceFrame;
        private Text _weaponNameText;
        private Text _variantBadgeText;
        private Image _variantBadgePlate;
        private Text _keycapText;
        private string _displayName = string.Empty;
        private string _variantBadge = string.Empty;
        private Color _variantBadgeAccent = GothicUiChrome.BrightGold;

        public Graphic Frame => _frame;
        public Image Icon => _icon;
        public bool IsOwned => _owned;
        public bool IsEquipped => _equipped;
        public string DisplayName => _displayName;

        public void ConfigureChrome(
            Image nineSliceFrame,
            Text weaponNameText,
            Text variantBadgeText,
            Image variantBadgePlate,
            Text keycapText)
        {
            _nineSliceFrame = nineSliceFrame;
            _weaponNameText = weaponNameText;
            _variantBadgeText = variantBadgeText;
            _variantBadgePlate = variantBadgePlate;
            _keycapText = keycapText;
            RefreshVisuals();
        }

        public void SetKeycap(string keyLabel)
        {
            if (_keycapText != null && !string.IsNullOrEmpty(keyLabel))
                _keycapText.text = keyLabel;
        }

        public void SetWeaponDetails(string displayName, string variantBadge, Color? badgeAccentColor = null)
        {
            _displayName = displayName ?? string.Empty;
            _variantBadge = variantBadge ?? string.Empty;
            if (badgeAccentColor.HasValue)
                _variantBadgeAccent = badgeAccentColor.Value;
            RefreshVisuals();
        }

        public void SetIconTint(Color? tint)
        {
            _variantIconTint = tint;
            if (_icon != null)
                _baseIconColor ??= _icon.color;
            RefreshVisuals();
        }

        public void ApplyPalette(Color empty, Color owned, Color selected)
        {
            _emptyColor = empty;
            _ownedColor = owned;
            _selectedColor = selected;
            Render(_owned, _equipped);
        }

        public void Render(bool owned, bool equipped)
        {
            _owned = owned;
            _equipped = equipped;
            RefreshVisuals();
        }

        private void RefreshVisuals()
        {
            Color rimColor = _equipped ? _selectedColor : _owned ? _ownedColor : _emptyColor;

            if (_frame != null)
                _frame.color = _nineSliceFrame != null ? GothicUiChrome.ObsidianPanel : rimColor;

            if (_nineSliceFrame != null)
                _nineSliceFrame.color = rimColor;

            if (_icon != null)
            {
                _baseIconColor ??= _icon.color;
                // Keep empty slot silhouette visible as a dimmed watermark so Stage 2 unarmed spawn never vanishes.
                _icon.enabled = _icon.sprite != null;
                if (!_owned)
                {
                    _icon.color = EmptySilhouetteTint;
                }
                else
                {
                    Color activeBase = _variantIconTint ?? _baseIconColor.Value;
                    _icon.color = _equipped ? activeBase : activeBase * OwnedInactiveIconTint;
                }
            }

            if (_weaponNameText != null)
            {
                if (!string.IsNullOrEmpty(_displayName))
                    _weaponNameText.text = _displayName;
                _weaponNameText.color = _equipped
                    ? GothicUiChrome.BoneBright
                    : _owned ? GothicUiChrome.Bone : EmptyNameTint;
            }

            bool showBadge = _owned && !string.IsNullOrEmpty(_variantBadge);
            if (_variantBadgePlate != null)
            {
                _variantBadgePlate.gameObject.SetActive(showBadge);
                if (showBadge)
                    _variantBadgePlate.color = new Color32(18, 14, 24, 235);
            }

            if (_variantBadgeText != null)
            {
                _variantBadgeText.enabled = showBadge;
                if (showBadge)
                {
                    _variantBadgeText.text = _variantBadge;
                    _variantBadgeText.color = _variantBadgeAccent;
                }
            }
        }
    }
}
