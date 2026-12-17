using DeadCells.Combat;
using DeadCells.Core;
using UnityEngine;

namespace DeadCells.HUD
{
    [DisallowMultipleComponent]
    public sealed class PlayerHealthHud : MonoBehaviour
    {
        [SerializeField] private Health _health;
        [SerializeField] private HealthBarView _view;

        private void OnEnable()
        {
            if (_health == null || _view == null)
            {
                GameDebug.LogError("Assign the player health and health bar view.", LogTopic.UI);
                return;
            }

            _health.Changed += Refresh;
            _health.RallyChanged += RefreshRally;
            Refresh(_health.Current, _health.Max);
        }

        private void Start()
        {
            // All scene objects have run Awake by this point, including Health.
            if (_health != null && _view != null)
                Refresh(_health.Current, _health.Max);
        }

        private void OnDisable()
        {
            if (_health != null)
            {
                _health.Changed -= Refresh;
                _health.RallyChanged -= RefreshRally;
            }
        }

        private void Refresh(int current, int max)
        {
            if (_view == null)
                return;
            _view.Render(current, max);
            if (_health != null)
                _view.RenderRally(_health.RallyFraction);
        }

        private void RefreshRally(float rallyFraction)
        {
            if (_view != null)
                _view.RenderRally(rallyFraction);
        }
    }
}
