using DeadCells.Player;
using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.HUD
{
    /// <summary>
    /// Shows the player's flask charges. Subscribes in Start because the flask is created in
    /// PlayerController.Awake, which may run after this component's OnEnable.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FlaskHud : MonoBehaviour
    {
        [SerializeField] private PlayerController _player;
        [SerializeField] private Text _count;
        [SerializeField] private Image _icon;
        [SerializeField] private Color _emptyTint = new Color(0.4f, 0.4f, 0.4f, 1f);

        private PlayerFlask _flask;

        private void Start()
        {
            if (_player == null || _player.Flask == null)
                return;
            _flask = _player.Flask;
            _flask.Changed += Render;
            Render(_flask.Charges, _flask.MaxCharges);
        }

        private void OnDestroy()
        {
            if (_flask != null)
                _flask.Changed -= Render;
        }

        private void Render(int charges, int max)
        {
            if (_count != null)
                _count.text = charges.ToString();
            if (_icon != null)
                _icon.color = charges > 0 ? Color.white : _emptyTint;
        }
    }
}
