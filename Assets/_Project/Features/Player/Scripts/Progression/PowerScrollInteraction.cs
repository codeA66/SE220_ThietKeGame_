using System.Collections.Generic;
using DeadCells.Core;
using UnityEngine;

namespace DeadCells.Player
{
    public sealed class PowerScrollInteraction : MonoBehaviour
    {
        private static readonly List<PowerScrollInteraction> s_activeInstances = new List<PowerScrollInteraction>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            s_activeInstances.Clear();
        }

        [SerializeField] private PowerScrollPickup[] _scrolls;

        private PowerScrollPickup _focused;

        public bool HasFocusedScroll => isActiveAndEnabled && _focused != null && _focused.IsAvailable;

        public static bool AnyHasFocusedScroll
        {
            get
            {
                for (int i = s_activeInstances.Count - 1; i >= 0; i--)
                {
                    PowerScrollInteraction inst = s_activeInstances[i];
                    if (inst == null)
                    {
                        s_activeInstances.RemoveAt(i);
                        continue;
                    }

                    if (inst.HasFocusedScroll)
                        return true;
                }

                return false;
            }
        }

        private void OnEnable()
        {
            RegisterInstance(this);
        }

        private void OnDisable()
        {
            ClearFocus();
            s_activeInstances.Remove(this);
        }

        private void OnDestroy()
        {
            ClearFocus();
            s_activeInstances.Remove(this);
        }

        public bool Tick(Vector2 position, bool canInteract, bool pressed, PlayerRunStats stats)
        {
            if (isActiveAndEnabled)
                RegisterInstance(this);

            if (MenuPauseState.IsPaused)
            {
                canInteract = false;
                pressed = false;
            }

            var nearest = canInteract ? FindNearest(position) : null;
            if (_focused != nearest)
            {
                if (_focused != null)
                    _focused.SetFocused(false);
                _focused = nearest;
                if (_focused != null)
                    _focused.SetFocused(true);
            }

            if (!pressed || _focused == null || !stats.TryBeginChoice(_focused))
                return false;

            _focused.SetFocused(false);
            _focused = null;
            return true;
        }

        private void ClearFocus()
        {
            if (_focused != null)
            {
                _focused.SetFocused(false);
                _focused = null;
            }
        }

        private static void RegisterInstance(PowerScrollInteraction instance)
        {
            if (instance != null && !s_activeInstances.Contains(instance))
                s_activeInstances.Add(instance);
        }

        private PowerScrollPickup FindNearest(Vector2 position)
        {
            if (_scrolls == null)
                return null;

            PowerScrollPickup nearest = null;
            float closest = float.PositiveInfinity;
            foreach (var scroll in _scrolls)
            {
                if (scroll == null || !scroll.TryGetDistance(position, out float distance) || distance >= closest)
                    continue;

                nearest = scroll;
                closest = distance;
            }
            return nearest;
        }
    }
}
