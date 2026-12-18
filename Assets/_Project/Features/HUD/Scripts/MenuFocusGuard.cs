using System;
using System.Collections.Generic;
using DeadCells.Core.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace DeadCells.HUD
{
    /// <summary>
    /// Guarantees unbroken keyboard and gamepad UI focus inside any active menu or modal.
    /// Prevents EventSystem deselection on background clicks, restores focus if selection drops
    /// to null/inactive, plays UiHover SFX on selection transitions, and triggers optional
    /// auto-pause on window focus loss or active gamepad disconnect.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MenuFocusGuard : MonoBehaviour
    {
        [SerializeField] private Selectable _defaultSelection;

        private Action _onAutoPauseTrigger;
        private Func<bool> _isFocusActive;
        private Selectable _lastValidSelectable;
        private GameObject _lastSelectedObject;
        private bool _deviceSubscribed;
        private readonly List<Selectable> _selectableScratch = new List<Selectable>(16);

        public Selectable DefaultSelection => _defaultSelection;
        public Selectable LastValidSelectable => _lastValidSelectable;

        public static MenuFocusGuard Attach(
            GameObject host,
            Selectable defaultSelection,
            Action onAutoPauseTrigger = null,
            Func<bool> isFocusActive = null)
        {
            if (host == null)
                return null;

            if (!host.TryGetComponent(out MenuFocusGuard guard))
                guard = host.AddComponent<MenuFocusGuard>();

            guard._defaultSelection = defaultSelection;
            guard._onAutoPauseTrigger = onAutoPauseTrigger;
            guard._isFocusActive = isFocusActive;
            if (IsUsableSelectable(defaultSelection))
                guard._lastValidSelectable = defaultSelection;

            if (host.activeInHierarchy && guard.enabled && guard.ShouldManageFocus())
                guard.RestoreFocusNow();

            return guard;
        }

        public void SetDefaultSelection(Selectable selectable)
        {
            _defaultSelection = selectable;
            if (IsUsableSelectable(selectable) && !IsUsableSelectable(_lastValidSelectable))
                _lastValidSelectable = selectable;

            if (isActiveAndEnabled)
            {
                EventSystem eventSystem = EventSystem.current;
                if (eventSystem != null && !IsUsableSelectedObject(eventSystem.currentSelectedGameObject))
                    RestoreFocusNow();
            }
        }

        public void RestoreFocusNow()
        {
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null)
                return;

            EnforceInputModuleRules(eventSystem);

            Selectable target = ResolveBestSelectable();
            if (target == null)
                return;

            _lastValidSelectable = target;
            _lastSelectedObject = target.gameObject;
            eventSystem.SetSelectedGameObject(target.gameObject);
        }

        private void OnEnable()
        {
            InputPromptGlyphProvider.EnsureListening();
            SubscribeDeviceChanges();
            if (ShouldManageFocus())
                RestoreFocusNow();
        }

        private void OnDisable()
        {
            UnsubscribeDeviceChanges();
            _lastSelectedObject = null;
        }

        private void OnDestroy()
        {
            UnsubscribeDeviceChanges();
        }

        private void LateUpdate()
        {
            if (!isActiveAndEnabled)
                return;

            if (!ShouldManageFocus())
            {
                _lastSelectedObject = null;
                return;
            }

            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null)
                return;

            EnforceInputModuleRules(eventSystem);

            GameObject current = eventSystem.currentSelectedGameObject;
            if (!IsUsableSelectedObject(current))
            {
                RestoreFocusNow();
                return;
            }

            if (current != _lastSelectedObject)
            {
                if (_lastSelectedObject != null && current.transform.IsChildOf(transform))
                    CombatAudioHub.Play(SfxId.UiHover);

                _lastSelectedObject = current;
                if (current.transform.IsChildOf(transform) && current.TryGetComponent(out Selectable currentSelectable))
                    _lastValidSelectable = currentSelectable;
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus && Application.isPlaying)
                _onAutoPauseTrigger?.Invoke();
        }

        private void HandleDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (!Application.isPlaying)
                return;

            if (device is Gamepad &&
                (change == InputDeviceChange.Disconnected || change == InputDeviceChange.Removed) &&
                InputPromptGlyphProvider.IsGamepadActive)
            {
                _onAutoPauseTrigger?.Invoke();
            }
        }

        private void SubscribeDeviceChanges()
        {
            if (_deviceSubscribed)
                return;

            try
            {
                InputSystem.onDeviceChange += HandleDeviceChange;
                _deviceSubscribed = true;
            }
            catch (Exception)
            {
                _deviceSubscribed = false;
            }
        }

        private void UnsubscribeDeviceChanges()
        {
            if (!_deviceSubscribed)
                return;

            _deviceSubscribed = false;
            try
            {
                InputSystem.onDeviceChange -= HandleDeviceChange;
            }
            catch (Exception)
            {
                // InputSystem may already be torn down.
            }
        }

        private bool ShouldManageFocus()
        {
            return _isFocusActive == null || _isFocusActive();
        }

        private Selectable ResolveBestSelectable()
        {
            if (IsUsableSelectable(_lastValidSelectable) && _lastValidSelectable.transform.IsChildOf(transform))
                return _lastValidSelectable;

            if (IsUsableSelectable(_defaultSelection))
                return _defaultSelection;

            _selectableScratch.Clear();
            GetComponentsInChildren(includeInactive: false, _selectableScratch);
            for (int i = 0; i < _selectableScratch.Count; i++)
            {
                if (IsUsableSelectable(_selectableScratch[i]))
                    return _selectableScratch[i];
            }

            return null;
        }

        private static void EnforceInputModuleRules(EventSystem eventSystem)
        {
            if (eventSystem == null)
                return;

            eventSystem.sendNavigationEvents = true;

            if (eventSystem.currentInputModule is InputSystemUIInputModule activeModule)
            {
                activeModule.deselectOnBackgroundClick = false;
            }
            else if (eventSystem.TryGetComponent(out InputSystemUIInputModule attachedModule))
            {
                attachedModule.deselectOnBackgroundClick = false;
            }
        }

        private static bool IsUsableSelectable(Selectable selectable)
        {
            return selectable != null &&
                   selectable.gameObject != null &&
                   selectable.gameObject.activeInHierarchy &&
                   selectable.IsInteractable();
        }

        private static bool IsUsableSelectedObject(GameObject selected)
        {
            if (selected == null || !selected.activeInHierarchy)
                return false;

            if (selected.TryGetComponent(out Selectable selectable))
                return selectable.IsInteractable();

            return true;
        }
    }
}
