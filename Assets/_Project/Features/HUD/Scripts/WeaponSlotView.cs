using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.HUD
{
    [DisallowMultipleComponent]
    public sealed class WeaponSlotView : MonoBehaviour
    {
        [SerializeField] private Graphic _frame;
        [SerializeField] private Image _icon;
        [SerializeField] private Color _emptyColor;
        [SerializeField] private Color _ownedColor;
        [SerializeField] private Color _selectedColor;

        private bool _owned;
        private bool _equipped;
        private Color? _baseIconColor;

        public void SetIconTint(Color? tint)
        {
            _baseIconColor ??= _icon.color;
            _icon.color = tint ?? _baseIconColor.Value;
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
            _icon.enabled = owned;
            _frame.color = equipped ? _selectedColor : owned ? _ownedColor : _emptyColor;
        }
    }
}
