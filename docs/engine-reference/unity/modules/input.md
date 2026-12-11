# Unity 6.3 LTS — Input System Reference (`com.unity.inputsystem`)

**Last verified:** 2026-12-05

## Action Asset Workflow
- Author `.inputactions` assets with distinct Action Maps (`Gameplay`, `UI`, `Vehicle`) and Control Schemes (`KeyboardMouse`, `Gamepad`, `Touch`).
- Subscribe to `InputAction.performed` / `canceled` callbacks or poll `action.ReadValue<Vector2>()` — NEVER call legacy `UnityEngine.Input.GetKey`.

## Rebinding, Deadzones & Glyph Hot-Swap
- Configure `StickDeadzoneProcessor` (`min=0.15, max=0.925`) on analog sticks, unsmoothed raw delta on mouse/gyro look, and `PerformInteractiveRebinding()` persisted via `SaveBindingOverridesAsJson()` in user prefs.
- Listen to `InputUser.onChange` / `PlayerInput.onControlsChanged` to swap Xbox, DualSense, Switch, and KBM prompt icons instantaneously without scene reload.

**Sources:** https://docs.unity3d.com/Packages/com.unity.inputsystem@1.11/manual/index.html
