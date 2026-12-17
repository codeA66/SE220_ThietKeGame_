# Unity 6.3 LTS — UI Module Reference (UI Toolkit & uGUI)

**Last verified:** 2026-12-05 | **Engine:** Unity 6.3 LTS (`6000.3`)

## Choosing UI Toolkit vs uGUI + TextMeshPro
Both systems are **fully supported** in Unity 6.3 LTS — select by architectural strength rather than forcing one everywhere:
- **UI Toolkit (`UIDocument`, UXML, USS)**: Best for data-heavy menus, inventories, settings, HUDs, and tool overlays. Uses text/diff-friendly `.uxml`/`.uss` stylesheets, Flexbox layout, crisp SDF vector/text rendering, and Unity 6's runtime data-binding system (`[CreateProperty]` / `DataBinding`).
- **uGUI (`Canvas` + `TextMeshProUGUI`)**: Best for world-space diegetic 3D canvases, custom shader/mesh effects on widgets, particle-over-UI overlays, and Animator-driven screen VFX. (Never use legacy `UnityEngine.UI.Text` — always `TMP_Text` / `TextMeshProUGUI`.)

## Current API Patterns

### Unity 6 UI Toolkit Runtime Data Binding (Zero Per-Frame `Q<T>()` Queries)
```csharp
using Unity.Properties;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class HudViewModel : ScriptableObject
{
    private int _health = 100;

    [CreateProperty]
    public string HealthLabel => $"{_health} / 100";

    [CreateProperty]
    public float HealthRatio => Mathf.Clamp01(_health / 100f);

    public void SetHealth(int value) => _health = Mathf.Max(0, value);
}

// Bind once in OnEnable() instead of polling VisualElement.Q() inside Update()
public sealed class HudBinder : MonoBehaviour
{
    [SerializeField] private UIDocument uiDocument;
    [SerializeField] private HudViewModel viewModel;

    private void OnEnable()
    {
        VisualElement root = uiDocument.rootVisualElement;
        root.dataSource = viewModel;
        Label hpLabel = root.Q<Label>("hp-label");
        hpLabel.SetBinding("text", new DataBinding
        {
            dataSourcePath = new PropertyPath(nameof(HudViewModel.HealthLabel)),
            bindingMode = BindingMode.ToTarget,
        });
    }
}
```

### Gamepad Focus & Localization Parity
- **uGUI**: Wire `InputSystemUIInputModule` on `EventSystem`; explicitly assign `EventSystem.current.SetSelectedGameObject(firstButton)` (or `firstSelectedGameObject`) whenever opening a modal or switching from mouse back to gamepad.
- **UI Toolkit**: Set `focusable = true` on interactive controls and call `firstButton.Focus()` on panel activation; bind `NavigationMoveEvent` / `NavigationCancelEvent` cleanly for back-button stack unwinding.
- **Localization**: Bind player-facing text via `com.unity.localization` (`LocalizedString`, String Tables) and configure fallback SDF font assets for CJK/Vietnamese/Cyrillic glyph coverage so zero `□□□` tofu boxes ship.

## Performance & Layout Budgets
| Concern | Production Standard | Gotcha |
|---|---|---|
| uGUI Canvas Splitting | Separate static chrome from dynamic HUD (health bars, damage popups) onto nested child `Canvas` components | One dirty `TextMeshProUGUI` rebuilds the ENTIRE parent `Canvas` mesh batch |
| Raycast Targets | Uncheck `Raycast Target` on decorative `Image` / `TMP_Text`; set `PickingMode.Ignore` in UI Toolkit | Hundreds of raycastable labels stall `GraphicRaycaster` every pointer move |
| Layout Groups | Disable `HorizontalLayoutGroup` / `ContentSizeFitter` after initial populate on static lists | Active layout groups cascade `SetDirty` recalculations every animated frame |
| Safe Areas & Scaling | Honor `Screen.safeArea` + `3.5–5%` console overscan margin; test `16:9`, `16:10`, `21:9`, and `4:3` | Hardcoded pixel offsets clip HUD elements on ultrawide and Steam Deck |

## Common Mistakes & Gotchas
- Mutating gameplay state directly from UI button click handlers instead of firing read-only view intents/events.
- Querying `rootVisualElement.Q<Label>("...")` inside `Update()` or allocating interpolated strings (`$"HP: {hp}"`) every frame even when the value did not change.
- Leaving `EventSystem` using legacy `StandaloneInputModule` instead of `InputSystemUIInputModule` (breaks gamepad navigation when New Input System is active).
- Using `CanvasScaler` Constant Pixel Size instead of `Scale With Screen Size` (`1920x1080` reference, `Match = 0.5`).

**Sources:** https://docs.unity3d.com/6000.0/Documentation/Manual/UIElements.html
