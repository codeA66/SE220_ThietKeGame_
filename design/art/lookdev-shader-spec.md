# Look-Dev, Shader & Lighting Technical Specification (`SE220_ThietKeGame_`)

**Engine:** Unity `6000.6.9f1` (URP 2D `17.6.0`, Linear Color Space, HDR + ACES Tonemapping)  
**Target Platforms:** Windows (D3D11) & WebGL2  
**Authority:** Locked to [style-bible.yaml](style-bible.yaml) and `.ags/rules/shader-code.md`, `.ags/rules/lighting-postprocess.md`.

---

## 1. Project Shader Registry (`11 / 11` Shaders)

Every custom shader compiles cleanly under URP 2D HLSL (`CGPROGRAM` / `UnityCG.cginc` banned), passes `python .ags/cli.py media check shader <path> --no-receipt` with `0 errors / 0 warnings`, and maintains SRP Batcher compatibility (`UnityPerMaterial` CBUFFER parity across all passes).

| Shader Name | Source Path | Passes | SRP Batcher | Safety & Style Guarantees |
| :--- | :--- | :--- | :---: | :--- |
| `DeadCells/PaletteSwapLit2D` | `Assets/_Project/Art/Shaders/PaletteSwapLit2D.shader` | `Universal2D`, `NormalsRendering` | Yes | Point-clamp 256-entry LUT; `max(_PaletteRows, 1.0)` div-0 guard; `_SelfLitWeight` `[0.35..0.55]`; post-lit `_Flash` |
| `DeadCells/MobFleshSwapLit2D` | `Assets/_Project/Art/Shaders/MobFleshSwapLit2D.shader` | `Universal2D`, `NormalsRendering` | Yes | Exact magenta flesh replacement (`step(0.99,r)*step(g,0.01)*step(0.99,b)`); `_SelfLitWeight`; post-lit `_FlashColor` |
| `DeadCells/PaletteSwapGlow2D` | `Assets/_Project/Art/Shaders/PaletteSwapGlow2D.shader` | `Universal2D` | Yes | `GetDimensions` texel size (SRP Batcher clean); `max(_PaletteRows, 1.0)` guard; default `_PulseSpeed = 2.0 Hz` (`<= 2.5 Hz` WCAG safe) |
| `DeadCells/ParallaxGradientMap2D` | `Assets/_Project/Art/Shaders/ParallaxGradientMap2D.shader` | `Universal2D`, `NormalsRendering` | Yes | `"CanUseSpriteAtlas" = "False"` for UV-scrolling `frac()`; 4-stop perceptual sRGB gradient ramp; `_LitBlend <= 0.001h` unlit fast path |
| `DeadCells/VertexSway2D` | `Assets/_Project/Art/Shaders/VertexSway2D.shader` | `Universal2D`, `NormalsRendering` | Yes | `[MainColor] _Color`; top-pinned world-Y or UV sinusoidal sway synchronized across lit and normal passes (`max(_SwaySpanY, 1e-4)`) |
| `DeadCells/AdditiveGodRay2D` | `Assets/_Project/Art/Shaders/AdditiveGodRay2D.shader` | `Universal2D` | Yes | `[MainColor] _Color`; additive `SrcAlpha One`; animated shimmer + vertical soft edge fade |
| `DeadCells/EmissiveHdr2D` | `Assets/_Project/Art/Shaders/EmissiveHdr2D.shader` | `Universal2D` | Yes | `[MainColor][HDR] _EmissionColor`; unclamped linear HDR `[1.5..3.0]` for selective bloom above `1.05` threshold; configurable `_DstBlend` |
| `DeadCells/GroundMist2D` | `Assets/_Project/Art/Shaders/GroundMist2D.shader` | `Universal2D` | Yes | `[MainColor] _MistColor`; `"CanUseSpriteAtlas" = "False"`; counter-drifting 3-octave FBM (`fbmA`, `fbmB`) + clamped `pow(max(..., 1e-4), p)` |
| `DeadCells/SpawnSpark2D` | `Assets/_Project/Art/Shaders/SpawnSpark2D.shader` | `Universal2D` | Yes | Textureless quantized square-core + halo spark; `max(_Pixels, 1.0)` div-0 guard |
| `DeadCells/VfxBlueRamp2D` | `Assets/_Project/Art/Shaders/VfxBlueRamp2D.shader` | `Universal2D` | Yes | Zero-`ReadPixels` GPU 3-stop saturated cobalt-cyan ramp (`_BlueDark`/`_BlueMid`/`_BlueLight`) for enemy blood VFX; clamped `pow(max(peak, 1e-4h), 0.72h)` NaN guard |
| `DeadCells/UI/Scroll Focus Blur` | `Assets/_Project/Features/HUD/Shaders/ScrollFocusBlur.shader` | Pass 0 (Vertical UI + Tint), Pass 1 (Horizontal Blit) | Yes | Two-pass separable 5-tap Gaussian blur on a 1/4-res `RenderTexture` (`ScrollPickupPresentation.cs`), eliminating `ScreenCapture` WebGL2 `glReadPixels` stalls |

---

## 2. PSO Warmup & Variant Stripping

- **Always Included Shaders:** All 11 `DeadCells/*` shaders plus `Universal Render Pipeline/2D/Sprite-Unlit-Default` are registered in `ProjectSettings/GraphicsSettings.asset` (`m_AlwaysIncludedShaders`) via `VisualStyleLockAndLightingAuditFixer.RunAllFromCli()` / `RunWave2VisualRemediationFromCli()`.
- **Preloaded Variant Collection:** `Assets/_Project/Settings/PrewarmShaders.shadervariants` is generated and linked into `GraphicsSettings.m_PreloadedShaders` to prevent first-hit shader compilation hitches.
- **URP Variant Stripping:** `Assets/UniversalRenderPipelineGlobalSettings.asset` locks:
  - `m_StripUnusedPostProcessingVariantsAndResources: 1`
  - `m_StripUnusedPostProcessingVariants: 1`
  - `m_Strip2DUnusedVariants: 1`
  - `m_StripUnusedVariants: 1`

---

## 3. Lighting, Shadows & WebGL2 Budgets

- **Color Temperature Polarity:** Warm amber torches/braziers (`~3400 K`, `#FFCC7A` / `#F69F00`) against cool dungeon slate/teal/indigo fill (`~7600 K`, `#080C12`..`#1D2E42`).
- **Tonemapper & Bloom:** Linear HDR pipeline (`UniversalRP.asset` `m_ColorGradingMode: 1`, ACES Tonemapping, Bloom threshold `1.05`, clipped highlight pixels `<= 5.0%`, foreground-vs-background luma delta `>= 0.14`).
- **2D Shadow RenderTexture Budget:**
  - `Assets/Settings/Renderer2D.asset` sets `m_MaxShadowRenderTextureCount: 2` (`m_LightRenderTextureScale: 0.5`).
  - Decorative point lights, global lights, ambient fills, and rim lights across `NhaGiamGiengChuong.unity`, all 10 room prefabs, `Main_Level.unity`, `DeathArena.unity`, and `Boss_Death.prefab` keep `m_ShadowsEnabled: 0`. Only explicitly tagged `ShadowCasterLight` hero lights may cast 2D shadows.
- **Torch Flicker Mesh-Rebuild Throttle (`TorchFlicker2D.cs`):**
  - Intensity modulates smoothly every frame within `[1 - amp, 1 + amp]` (off-screen torches culled against `Camera.main` bounds + `4u` pad).
  - `pointLightOuterRadius` updates are throttled to `~12 Hz` on desktop and skipped under `#if UNITY_WEBGL` so 94 room torches never rebuild URP 2D light meshes every frame.
- **Texture Compression Policy:**
  - Small crisp `24/32 PPU` `FilterMode.Point` sprites and linear normal maps remain `Uncompressed`.
  - Oversized painted/Bilinear assets (`WallTapestry_04.png`, all 9 `VaultA_*` high-craft props, `T_GothicDungeon_TerrainAndRuins_4x.png`, and `DeathArena` `FxGhost`) use `TextureImporterCompression.CompressedHQ` (`BC7`).
