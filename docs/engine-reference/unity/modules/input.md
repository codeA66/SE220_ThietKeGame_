# Unity 6.3 LTS — Input System Reference (`com.unity.inputsystem`)

**Last verified:** 2026-12-05 | **Engine:** Unity 6.3 LTS (`6000.3`)

## Action Asset Architecture & Default Mode
- **Project-Wide Default**: Unity 6 ships with the Input System (`com.unity.inputsystem` 1.11+) as the default active backend (`ProjectSettings -> Player -> Active Input Handling = Input System Package (New)`). Never call legacy `UnityEngine.Input.GetKey` / `GetAxis` in new code.
- **Generated C# Wrapper Class**: Enable **Generate C# Class** on your `.inputactions` asset (e.g., `GameControls.cs`) for compile-time safe action references, zero string lookups, and clean separation of Action Maps (`Gameplay`, `UI`, `Vehicle`, `PhotoMode`).
- **Action Map Switching**: Disable `Gameplay` and enable `UI` atomically when opening pause/inventory modals so gameplay attacks never fire behind menus; use `PlayerInput.SwitchCurrentActionMap("UI")` or manual `controls.Gameplay.Disable(); controls.UI.Enable();`.

## Current API Patterns

### C# Action Callbacks, Input Buffer & Rebind Persistence
```csharp
public sealed class PlayerInputRouter : MonoBehaviour
{
    private GameControls _controls;
    private float _jumpBufferUntil;

    private void Awake() => _controls = new GameControls();

    private void OnEnable()
    {
        _controls.Gameplay.Jump.performed += OnJump;
        _controls.Gameplay.Enable();
    }

    private void OnDisable()
    {
        _controls.Gameplay.Jump.performed -= OnJump;
        _controls.Gameplay.Disable();
    }

    private void OnDestroy() => _controls.Dispose();

    private void OnJump(InputAction.CallbackContext ctx) => _jumpBufferUntil = Time.time + 0.12f;
    public Vector2 MoveAxis => _controls.Gameplay.Move.ReadValue<Vector2>();
    public bool ConsumeBufferedJump() => Time.time <= _jumpBufferUntil && ((_jumpBufferUntil = 0f) == 0f);
}
```

### Runtime Rebinding & Dynamic Prompt Glyph Hot-Swap
```csharp
// Persist rebind overrides cleanly as JSON in user settings
action.PerformInteractiveRebinding(bindingIndex)
    .WithControlsExcluding("Mouse")
    .OnMatchWaitForAnother(0.1f)
    .OnComplete(op => {
        op.Dispose();
        string json = asset.SaveBindingOverridesAsJson();
        // Save json to local user settings; reload via asset.LoadBindingOverridesFromJson(json)
    })
    .Start();
```
- Listen to `PlayerInput.onControlsChanged` (or `InputSystem.onActionChange` / `InputUser.onChange`) to detect active device (`DualSenseGamepadHID`, `XInputController`, `SwitchProControllerHID`, `Keyboard`) and swap button prompt glyphs live without reloading scenes.

## Deadzones, Timing & Haptics Budgets
| Concern | Recommended Setting | Gotcha |
|---|---|---|
| Analog Stick Deadzone | `StickDeadzoneProcessor` (`min = 0.15`, `max = 0.925`, radial) | Never clamp X/Y independently (axial deadzones break diagonal aim) |
| Mouse / Camera Look | `<Pointer>/delta` unsmoothed, sensitivity scaled independently of `Time.deltaTime` | Multiplying mouse pixel delta by `deltaTime` breaks aim feel on variable FPS |
| Update Mode | `Process Events In Dynamic Update` (default) for crisp input; `FixedUpdate` only if reading inside deterministic lockstep | Polling `WasPressedThisFrame()` inside `FixedUpdate()` misses taps when Update Mode is Dynamic! |
| Dual-Motor Haptics | `Gamepad.current?.SetMotorSpeeds(low, high)` + guaranteed reset `(0f, 0f)` in `OnDisable`/`OnApplicationFocus(false)` | Never leave rumble stuck on alt-tab, pause, or controller disconnect |

## Common Mistakes & Gotchas
- Forgetting to unsubscribe callbacks in `OnDisable()` and call `_controls.Dispose()` in `OnDestroy()` (leaks native input hooks and throws `MissingReferenceException` on scene reload).
- Calling `action.WasPressedThisFrame()` inside `FixedUpdate()` under Dynamic Update mode (buffer pressed edges in `performed` callback instead).
- Hardcoding `Gamepad.current` in local co-op — bind per-player devices via `PlayerInputManager` / `InputUser.PerformPairingWithDevice`.
- Leaving `InputSystemUIInputModule` pointing at a different `.inputactions` instance than the one holding user rebinds.

**Sources:** https://docs.unity3d.com/Packages/com.unity.inputsystem@1.11/manual/index.html
