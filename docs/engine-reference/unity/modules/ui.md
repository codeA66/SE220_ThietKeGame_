# Unity 6.3 LTS — UI Module Reference (UI Toolkit & uGUI)

**Last verified:** 2026-12-05

## Choosing UI Toolkit vs uGUI + TextMeshPro
Both systems are **fully supported** in Unity 6.3 LTS:
- **UI Toolkit (`UIDocument`, UXML, USS)**: Best for data-heavy menus, inventories, settings, HUDs with Unity 6 runtime `[CreateProperty]` data binding, clean text/diff-friendly `.uxml`/`.uss` files, and crisp vector/SDF rendering.
- **uGUI (`Canvas` + `TextMeshProUGUI`)**: Best for world-space diegetic 3D canvases, custom shader/mesh effects on widgets, and Animator-driven screen-space VFX. (Never use legacy `UnityEngine.UI.Text`.)

## Performance & Accessibility Rules
1. **uGUI Canvas Splitting**: Separate static frames from rapidly changing bars/damage numbers onto distinct child `Canvas` components; uncheck `Raycast Target` on decorative `Image`/`TMP_Text` elements.
2. **UI Toolkit Binding**: Bind view-models via `[GeneratePropertyBag]` + `[CreateProperty]` instead of querying `rootVisualElement.Q()` inside `Update()`.
3. **Gamepad + KBM Parity**: Wire `InputSystemUIInputModule`, set explicit `firstSelectedGameObject` / `FocusController` targets on modal open, and localize all copy via Unity Localization (`LocalizedString`).

**Sources:** https://docs.unity3d.com/6000.0/Documentation/Manual/UIElements.html
