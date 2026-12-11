# Story 002: VaultA Hidden Sanctuary — 24-PPU Pixel-Art & UI Polish (Umbrella Story)

- **Epic**: `vaulta-pixel-ui-polish`
- **Layer**: `Feature`
- **Type**: `Visual/Feel`
- **Status**: `Complete`
- **Story Approval**: `2026-12-09` *(Authorized by user; originally developed on `feat/vaulta-pixel-ui-polish` and integrated onto `plan/new-boss-death`; Checkpoint #2 accepted `2026-12-11`)*
- **Handoff Class**: `Player-facing`
- **Estimate**: `M` *(13 pixel-art sprites @ 24 PPU + VaultA UI/builder polish + EditMode guard tests)*
- **Manifest Version**: `2026-12-11`
- **Last Updated**: `2026-12-11`

---

## Context

- **Goal**: Rebuild all 13 `VaultA_*.png` environment/prop sprites (plus aligned `VaultA_CandleFlames.png` HDR flame overlay) into authentic Dead Cells / Castlevania-harmonized **24-PPU `FilterMode.Point`** Gothic sanctuary pixel art harmonized to sacred centerpiece `WallTapestry_04.png` (`mean_lum=0.164`), pair all 12 lit/glass sprites with `FilterMode.Point` URP 2D `_NormalMap` textures, author 3 `NaN`-safe custom URP 2D sanctuary shaders (`VaultASanctuaryGodRay2D`, `VaultAStainedGlass2D`, `VaultACandleFlame2D`) + 7 dedicated sanctuary materials (`VertexSway2D` banners/ivy, `GroundMist2D` warm floor mist & cool prison mist spill), sculpt a 9-light Warm-Key / Cool-Twilight-Fill lighting rig, eliminate stray `TM_VaultDecals` overlap, and upgrade all VaultA world-space prompts, `InscriptionBanner` (balanced 2-line Vietnamese typography), `ScreenFadeOverlay`, and `ChamberFramingSequence` UI craft to curated Vietnamese OFL typography (`crimson_pro_bold.ttf` / `crimson_pro_regular.ttf` / `jetbrains_mono_regular.ttf`).
- **Asset & UI Spec**: `design/assets/specs/vaulta-pixel-polish-assets.md`
- **Look-Dev & Shader Spec (Round 2)**: `design/art/vaulta-lookdev-shader-spec.md`
- **AGS Sound Bible (Audio Overhaul)**: `design/audio/sound-bible.md`
- **Art / Style Bible**: `design/art/style-bible.yaml` (`style_bible_version: 1`, `max_delta_e: 28`, curated Vietnamese OFL fonts, `44100 Hz` audio standard)
- **Integration Branch**: `plan/new-boss-death` *(integrated from `feat/vaulta-pixel-ui-polish`, with VaultA audio mix gains calibrated during Playtest Polish pass)*.
- **Engine | Risk**: `Unity 6000.6.9f1 (URP 2D)` | `MEDIUM`
- **Engine Notes**: Never manually create/edit/delete `.meta` files; overwrite the 13 existing `VaultA_*.png` files in place so all Unity GUIDs remain intact; never touch `WallTapestry_04.png`.

## Acceptance Criteria

1. **[AC-1 / Native 24-PPU Pixel Art]**: All 13 `VaultA_*.png` sprites are rebuilt to exact spec dimensions in `design/assets/specs/vaulta-pixel-polish-assets.md` with crisp 1px dark outlines, pixel-dithered gothic stonework/velvet/gold/ivy clusters, binary alpha (`0/255`, zero bright fringes) on all 12 solid sprites, pixel-stepped translucent shafts on `VaultA_SunbeamShaft.png`, Room A brick-palette harmony on `VaultA_CrackedWallPatch.png`, and pass `python .ags/cli.py media check sprite <file> --no-receipt` with `0 FAIL`.
2. **[AC-2 / Sacred Tapestry & Pixel-Exact Layout]**: `WallTapestry_04.png` is 100% unmodified (`git diff` empty, `135 PPU`, `(190.0, 37.6)`) and framed seamlessly by the pixel-art sandstone sanctuary niche embedded in `VaultA_CathedralBackdrop.png`. All 13 `VaultA_*.png` import at `24f PPU / FilterMode.Point / Uncompressed` with zero non-uniform scale distortion in `BuildRoomVaultA()`.
3. **[AC-3 / Anti-Slop Pixel-Gothic UI & Typography]**: VaultA prompts (`[E] Vào`, `[E] Quay lại`, `[E] Quan sát`) and `InscriptionBanner` (`Bức Họa Không Đề Tên`) use curated `crimson_pro_bold.ttf` / `crimson_pro_regular.ttf` / `jetbrains_mono_regular.ttf` (zero `LegacyRuntime.ttf`), pixel-gothic obsidian/iron/tarnished-gold double frames matching `DarkFantasyHud.cs`, clean Vietnamese diacritic spacing (`lineSpacing >= 1.24f`), and non-occluding placement strictly below `WallTapestry_04` (`banner top < 32.215u`).
4. **[AC-4 / Runtime UI Robustness & Zero Regressions]**: `ScreenFadeOverlay` uses `matchWidthOrHeight = 0.5f`, ease-out/smoothstep transitions, and gold-hairline obsidian letterbox bars; `WallInscription` & `PassageTransition` guard against pause/fullmap; `ChamberFramingSequence` toggles `MinimapHud.SetSequenceBlocked`; `dotnet build` compiles with `0 errors` and all VaultA EditMode test contracts stay green.
5. **[AC-5 / Independent Critic Sign-Off]**: Read-only `@critic` approves `VC-VISUAL-QA`, `AD-VISUAL`, `UX-FLOW`, and `LP-CODE-REVIEW` on AFTER contact sheets, `git diff`, `ags media check`, and `dotnet build`.

## Implementation Notes

- **Phase 1 (`@auditor-2`)**: Completed BEFORE visual contact sheet (`vaulta_before_contact_sheet.png`), measured all 13 `VaultA_*.png` + `WallTapestry_04.png` + 8 native 24-PPU Prison references, ran `ags media check sprite` & `font`, and authored `design/assets/specs/vaulta-pixel-polish-assets.md`.
- **Phase 2 (`@artist`)**: Rebuilds all 13 `VaultA_*.png` in place (raw staging in `design/assets/raw/vaulta/`), passes `ags media check sprite` on all 13, and delivers AFTER contact sheet + Room_VaultA composite preview.
- **Phase 3 (`@ui-engineer`)**: Updated `NhaGiamGiengChuongBuilder.VaultA.cs`, `Scripts/VaultA/*.cs`, and `Tests/EditMode/VaultAChamberTests.cs`, and rebuilt `VaultA.prefab` & `NhaGiamGiengChuong.unity` (with VaultA sanctuary music/ambience/SFX/UI gains calibrated on `plan/new-boss-death` in the Playtest Polish pass).
- **Phase 4 (`@critic`)**: Strictly read-only `VC-VISUAL-QA`, `AD-VISUAL`, `UX-FLOW`, `LP-CODE-REVIEW`, `ags media check`, and `dotnet build` gate sign-off.

## Out of Scope

- Modifying `WallTapestry_04.png` or its `135 PPU` centerpiece placement.
- Refactoring non-VaultA rooms or pre-existing non-VaultA `LegacyRuntime.ttf` calls in `NhaGiamGiengChuongBuilder.cs` (`lines 1697, 1801, 1861, 5350, 5400` used by other rooms).
- Altering Boss Death encounter files (tracked separately in `production/stories/story-boss-death-phase1.md`).

## QA Test Cases

- **[TC-1]** (`Media / Visual`): `python .ags/cli.py media check sprite <path> --no-receipt` across all 13 `VaultA_*.png` (`0 FAIL`) + visual inspection of BEFORE vs AFTER contact sheets & Room_VaultA composite.
- **[TC-2]** (`Font / UX`): `python .ags/cli.py media check font` on modified VaultA C# files (`PASS`, zero `LegacyRuntime.ttf`) + geometry check confirming `InscriptionBanner` top `< 32.215u`.
- **[TC-3]** (`Build / Unit`): `dotnet build d:/thietkegame/thietkegame.slnx` (`0 errors`) + `VaultA*Tests` / `A23_RoomVaultAWiring` contract checks.

## Test Evidence

- **Verification Method**: Live RTX 2050 D3D11 URP 2D GPU captures (5 BEFORE vs 7 AFTER `1280x720`, incl. dais `[E] Quan sát` and West return fissure `[E] Quay lại` shots) + real Unity `ShaderData.Pass.CompileVariant` `GLES3x/WebGL` shader verification (`4/4` shaders, all passes & `INSTANCING_ON`, `0 errors, 0 warnings`) + `ags media check sprite/shader/font/value/all` + `dotnet build` (`0 errors`, `0 warnings` in modified VaultA files) + FULL unfiltered Unity EditMode suite (`269/269`, incl. `A12` volumetric cap, zero intra-flame phase seam, mirrored garland unified wind direction, live GPU motion assertions, GLES3/WebGL compile guard, and elevated world-canvas prompt guards) + Unity PlayMode (`1/1` `VaultAPlayTests`) + `ags verify` (`FULL`).
- **Story Type**: `Visual/Feel`
- **Status**: `Complete (Integrated on plan/new-boss-death at 9fccb778 + Playtest Polish audio calibration complete + Stage1And2VisualQaTests InputTestFixture isolation verified at 342/342 EditMode & 21/21 unfiltered PlayMode PASS; Checkpoint #2 accepted 2026-12-11)`
- **BEFORE/AFTER Live GPU Comparison**: `production/qa/evidence/vaulta-polish/vaulta_before_vs_after_contact.png`
- **6-Shot Live GPU Review Sheet**: `production/qa/evidence/vaulta-polish/r3_review_6up_contact.png`
- **7-Shot Live GPU Grid**: `production/qa/evidence/vaulta-polish/after_gpu_grid_contact.png`
- **AFTER Live GPU Shots**: `production/qa/evidence/vaulta-polish/after_01_sanctuary_wide.png` .. `after_07_west_return_fissure.png` (`7/7` `ags media check value` PASS, `0.000%` clip>=250, `0` shader errors and `0` shader warnings on D3D11).
- **AFTER Sprite Sheet**: `production/qa/evidence/vaulta-polish/after_r2_sprites_contact.png` (`15/15` `ags media check sprite` PASS, `100.0%` palette match, `0` bright fringes, incl. `VaultA_UiFrame9Slice.png` 9-slice Gothic UI frame).
