# Unity Engine — Version Reference

| Field | Value |
|-------|-------|
| **Engine Version** | Unity 6.3 LTS |
| **Installed at pin time** | NOT DETERMINED — `ags-settings` §3 probes the installed editor and records the result here. |
| **Release Date** | December 4, 2025 |
| **Project Pinned** | 2026-02-13 |
| **Last Docs Verified** | 2026-11-27 |
| **LLM Knowledge Cutoff** | May 2025 |

## Knowledge Gap Warning

The LLM's training data likely covers Unity up to ~2022 LTS (2022.3). The entire
Unity 6 release series (formerly Unity 2023 Tech Stream) introduced significant
changes that the model does NOT know about. Always cross-reference this directory
before suggesting Unity API calls.

## Installed-Version Gap Warning

The warning above is one-directional — it covers the **model** knowing less than
this pin. The reverse gap is real and `ags-settings` §3 creates it deliberately
("pin the newer one and upgrade later"): this reference can sit **ahead of the
installed editor**, and an agent citing it correctly then emits APIs that do not
compile locally. **Check `Installed at pin time` above before trusting a
version-qualified claim** — `NOT DETERMINED` means the gap is unknown, not absent.

## Post-Cutoff Version Timeline

Unity 6 (`6000.x` internal numbering) combines Long-Term Support (LTS) releases (`6.0`, `6.3`) with Supported Update releases (`6.1`, `6.2`). `6.0` (Oct 17, 2024) and `6.1` (Apr 24, 2025) predate the May 2025 cutoff as baseline context; `6.2` and `6.3 LTS` are post-cutoff releases requiring explicit reference checks:

| Version | Release | Risk Level | Key Theme |
|---------|---------|------------|-----------|
| 6.0 LTS (`6000.0`) | Oct 17, 2024 *(pre-cutoff baseline)* | MEDIUM | Unity 6 rebrand, GPU Resident Drawer, Render Graph in URP, Entities 1.3 |
| 6.1 (`6000.1`) | Apr 24, 2025 *(pre-cutoff baseline)* | MEDIUM | Deferred+ rendering, Variable Rate Shading, stability & build profile refinements |
| 6.2 (`6000.2`) | Aug 12, 2025 *(post-cutoff)* | MEDIUM | Mesh LODs, Sprite Atlas & Input System refinements, diagnostics upgrades |
| 6.3 LTS (`6000.3`) | Dec 4, 2025 *(post-cutoff)* | HIGH | Second Unity 6 LTS (supported through Dec 2027), production-ready DOTS, platform/URP updates |

## Major Changes from 2022 LTS to Unity 6.3 LTS

### Breaking Changes
- **Entities/DOTS**: Major API overhaul in Entities 1.0+, complete redesign of ECS patterns
- **Input System**: Legacy Input Manager deprecated, new Input System is default
- **Rendering**: URP/HDRP significant upgrades, SRP Batcher improvements
- **Addressables**: Asset management workflow changes
- **Scripting**: C# 9 support, new API patterns

### New Features (Post-Cutoff)
- **DOTS**: Production-ready Entity Component System (Entities 1.3+)
- **Graphics**: Enhanced URP/HDRP pipelines, GPU Resident Drawer
- **Multiplayer**: Netcode for GameObjects improvements
- **UI Toolkit**: Production-ready for runtime UI (replaces UGUI for new projects)
- **Async Asset Loading**: Improved Addressables performance
- **Web**: WebGPU support

### Deprecated & Superseded Systems
- **Legacy Input Manager (`UnityEngine.Input`)**: Superseded by Input System package (`com.unity.inputsystem`) for new projects
- **Built-in Render Pipeline & URP Compatibility Mode**: Use URP (Render Graph) or HDRP for new Unity 6 projects
- **Particle Systems (Selection Note)**: Shuriken (`ParticleSystem`) is **not** deprecated and remains standard for CPU-driven/mobile/collision particles; use Visual Effect Graph for high-count GPU compute-shader effects
- **UGUI vs UI Toolkit**: Both remain supported; UI Toolkit recommended for scalable screen/HUD UI, UGUI for world-space canvases
- **Old ECS (`GameObjectEntity`) & UNet**: Replaced by Entities 1.3+ (DOTS) and Netcode for GameObjects
- **`BinaryFormatter` Save Serialization**: Unsafe (RCE risk); use `JsonUtility` or `System.Text.Json` (see `modules/serialization.md`)

## Verified Sources

- Official docs: https://docs.unity3d.com/6000.0/Documentation/Manual/index.html
- Unity 6 release: https://unity.com/releases/unity-6
- Unity 6.3 LTS announcement: https://unity.com/blog/unity-6-3-lts-is-now-available
- Migration guide: https://docs.unity3d.com/6000.0/Documentation/Manual/upgrade-guides.html
- Unity 6 support: https://unity.com/releases/unity-6/support
- C# API reference: https://docs.unity3d.com/6000.0/Documentation/ScriptReference/index.html
