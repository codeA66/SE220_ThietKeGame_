using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace DeadCells.HUD
{
    public enum PromptAction
    {
        Interact = 0,
        Flask = 1,
        Map = 2,
        Pause = 3,
        Roll = 4,
        Attack = 5,
        Bow = 6,
        Weapon1 = 7,
        Weapon2 = 8,
        Confirm = 9,
        Cancel = 10,
        Retry = 11,
        Zoom = 12
    }

    /// <summary>
    /// Tracks active input device family (Keyboard/Mouse vs Gamepad) via Unity InputSystem events
    /// and resolves localized/unified control glyphs across HUD, menus, and world-space prompts.
    /// Also coordinates per-frame UI Cancel consumption so nested modals never double-close.
    /// </summary>
    public static class InputPromptGlyphProvider
    {
        private const float GamepadStickDeadzone = 0.25f;
        private const float MouseMoveDeadzoneSq = 16f;

        private static bool s_isGamepadActive;
        private static bool s_isListening;
        private static int s_lastUiCancelFrame = -1;

        public static bool IsGamepadActive => s_isGamepadActive;
        public static int LastUiCancelFrame => s_lastUiCancelFrame;

        public static event Action<bool> DeviceChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetForDomainReload()
        {
            if (s_isListening)
            {
                try
                {
                    InputSystem.onEvent -= HandleInputEvent;
                }
                catch (Exception)
                {
                    // InputSystem may already be torn down during domain reload or headless EditMode.
                }
            }

            s_isListening = false;
            s_isGamepadActive = false;
            s_lastUiCancelFrame = -1;
            DeviceChanged = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InitializeOnBoot()
        {
            EnsureListening();
        }

        public static void EnsureListening()
        {
            if (s_isListening)
                return;

            try
            {
                InputSystem.onEvent += HandleInputEvent;
                s_isListening = true;
            }
            catch (Exception)
            {
                s_isListening = false;
            }
        }

        public static void SetGamepadActiveForTests(bool isGamepadActive)
        {
            SetGamepadActive(isGamepadActive);
        }

        public static void ConsumeUiCancelFrame()
        {
            s_lastUiCancelFrame = Time.frameCount;
        }

        public static bool WasUiCancelConsumedThisFrame()
        {
            return s_lastUiCancelFrame == Time.frameCount;
        }

        public static string GetKeyLabel(PromptAction action)
        {
            if (s_isGamepadActive)
            {
                return action switch
                {
                    PromptAction.Interact => "Y",
                    PromptAction.Flask => "LB",
                    PromptAction.Map => "View",
                    PromptAction.Pause => "Start",
                    PromptAction.Roll => "B",
                    PromptAction.Attack => "X",
                    PromptAction.Bow => "D-Right",
                    PromptAction.Weapon1 => "D-Left",
                    PromptAction.Weapon2 => "D-Right",
                    PromptAction.Confirm => "A",
                    PromptAction.Cancel => "B",
                    PromptAction.Retry => "X",
                    PromptAction.Zoom => "LT/RT",
                    _ => "A"
                };
            }

            return action switch
            {
                PromptAction.Interact => "E",
                PromptAction.Flask => "F",
                PromptAction.Map => "Tab",
                PromptAction.Pause => "Esc",
                PromptAction.Roll => "Shift",
                PromptAction.Attack => "LMB",
                PromptAction.Bow => "2",
                PromptAction.Weapon1 => "1",
                PromptAction.Weapon2 => "2",
                PromptAction.Confirm => "Enter",
                PromptAction.Cancel => "Esc",
                PromptAction.Retry => "R",
                PromptAction.Zoom => "Scroll/+-",
                _ => "E"
            };
        }

        public static string FormatKeyBadge(PromptAction action)
        {
            return $"[{GetKeyLabel(action)}]";
        }

        public static bool WasCancelPressedThisFrame()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
                return true;

            Gamepad gp = Gamepad.current;
            return gp != null && gp.buttonEast.wasPressedThisFrame;
        }

        public static bool WasRetryPressedThisFrame()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.rKey.wasPressedThisFrame)
                return true;

            Gamepad gp = Gamepad.current;
            return gp != null && gp.buttonWest.wasPressedThisFrame;
        }

        private static void HandleInputEvent(InputEventPtr eventPtr, InputDevice device)
        {
            if (device == null || !eventPtr.valid)
                return;

            if (eventPtr.type != StateEvent.Type && eventPtr.type != DeltaStateEvent.Type)
                return;

            if (device is Gamepad gamepad)
            {
                if (s_isGamepadActive)
                    return;

                if (eventPtr.HasButtonPress())
                {
                    SetGamepadActive(true);
                    return;
                }

                float deadzoneSq = GamepadStickDeadzone * GamepadStickDeadzone;
                if (gamepad.leftStick != null &&
                    gamepad.leftStick.ReadValueFromEvent(eventPtr, out Vector2 leftStick) &&
                    leftStick.sqrMagnitude >= deadzoneSq)
                {
                    SetGamepadActive(true);
                    return;
                }

                if (gamepad.rightStick != null &&
                    gamepad.rightStick.ReadValueFromEvent(eventPtr, out Vector2 rightStick) &&
                    rightStick.sqrMagnitude >= deadzoneSq)
                {
                    SetGamepadActive(true);
                    return;
                }

                if (gamepad.dpad != null &&
                    gamepad.dpad.ReadValueFromEvent(eventPtr, out Vector2 dpad) &&
                    dpad.sqrMagnitude >= deadzoneSq)
                {
                    SetGamepadActive(true);
                }

                return;
            }

            if (!s_isGamepadActive)
                return;

            if (device is Keyboard)
            {
                if (eventPtr.HasButtonPress())
                    SetGamepadActive(false);
                return;
            }

            if (device is Mouse mouse)
            {
                if (eventPtr.HasButtonPress())
                {
                    SetGamepadActive(false);
                    return;
                }

                if (mouse.delta != null &&
                    mouse.delta.ReadValueFromEvent(eventPtr, out Vector2 delta) &&
                    delta.sqrMagnitude >= MouseMoveDeadzoneSq)
                {
                    SetGamepadActive(false);
                    return;
                }

                if (mouse.scroll != null &&
                    mouse.scroll.ReadValueFromEvent(eventPtr, out Vector2 scroll) &&
                    scroll.sqrMagnitude > 0.01f)
                {
                    SetGamepadActive(false);
                }
            }
        }

        private static void SetGamepadActive(bool active)
        {
            if (s_isGamepadActive == active)
                return;

            s_isGamepadActive = active;
            DeviceChanged?.Invoke(active);
        }
    }
}
