using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.HUD
{
    [DisallowMultipleComponent]
    public sealed class BowAmmoView : MonoBehaviour
    {
        [SerializeField] private Text _label;
        [SerializeField] private Color _emptyColor = new Color32(222, 40, 44, 255);
        [SerializeField] private Color _availableColor = new Color32(255, 244, 220, 255);

        private Image _pillBackground;
        private bool _owned;
        private int _current;
        private int _max;

        public Text Label => _label;

        public void ConfigureChrome(Image pillBackground)
        {
            _pillBackground = pillBackground;
            Render(_owned, _current, _max);
        }

        public void ApplyPalette(Color empty, Color available)
        {
            _emptyColor = empty;
            _availableColor = available;
            Render(_owned, _current, _max);
        }

        public void Render(bool owned, int current, int max)
        {
            _owned = owned;
            _current = current;
            _max = max;

            if (_pillBackground != null)
                _pillBackground.enabled = owned;

            if (_label != null)
            {
                _label.enabled = owned;
                _label.text = $"{current}/{max}";
                _label.color = current > 0 ? _availableColor : _emptyColor;
            }
        }
    }
}
