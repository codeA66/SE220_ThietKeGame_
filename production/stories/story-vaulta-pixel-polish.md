# Story 002: VaultA Hidden Sanctuary — 24-PPU Pixel-Art & UI Polish (Umbrella Story)

- **Epic**: `vaulta-pixel-ui-polish`
- **Layer**: `Feature`
- **Type**: `Visual/Feel`
- **Status**: `In Progress`
- **Story Approval**: `2026-12-09` *(Swarm worktree `feat/vaulta-pixel-ui-polish` authorized by user)*
- **Handoff Class**: `Player-facing`
- **Estimate**: `M` *(13 pixel-art sprites @ 24 PPU + VaultA UI/builder polish + EditMode guard tests)*
- **Manifest Version**: `2026-12-09`
- **Last Updated**: `2026-12-09`

---

## Context

- **Goal**: Rebuild all 13 `VaultA_*.png` environment/prop sprites into authentic Dead Cells-harmonized **24-PPU `FilterMode.Point`** sunlit warm-sandstone gothic pixel art (eliminating HD Bilinear 48–220 PPU mixel clashes and 296–481 B flat placeholders), preserve the sacred centerpiece `WallTapestry_04.png` byte-for-byte inside a carved pixel-art cathedral niche, and upgrade all VaultA world-space prompts, `InscriptionBanner`, `ScreenFadeOverlay`, and `ChamberFramingSequence` UI craft to curated Vietnamese OFL typography (`crimson_pro_bold.ttf` / `crimson_pro_regular.ttf` / `jetbrains_mono_regular.ttf`) with zero `LegacyRuntime.ttf` and zero tapestry occlusion.
- **Asset & UI Spec**: `design/assets/specs/vaulta-pixel-polish-assets.md`
- **Art / Style Bible**: `design/art/style-bible.yaml` (`style_bible_version: 1`, `max_delta_e: 28`, curated Vietnamese OFL fonts)
- **Workspace Isolation**: Strictly scoped to `D:\thietkegame\.fortress-workspaces\vaulta-pixel-polish` (`feat/vaulta-pixel-ui-polish`). Never modify files or run git/Unity commands against `d:\thietkegame`.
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
- **Phase 3 (`@ui-engineer`)**: Updates `NhaGiamGiengChuongBuilder.VaultA.cs`, `Scripts/VaultA/*.cs`, and `Tests/EditMode/VaultAChamberTests.cs` (and rebuilds `VaultA.prefab`/`NhaGiamGiengChuong.unity` only if Unity batchmode runs safely inside the isolated worktree).
- **Phase 4 (`@critic`)**: Strictly read-only `VC-VISUAL-QA`, `AD-VISUAL`, `UX-FLOW`, `LP-CODE-REVIEW`, `ags media check`, and `dotnet build` gate sign-off.

## Out of Scope

- Modifying `WallTapestry_04.png` or its `135 PPU` centerpiece placement.
- Refactoring non-VaultA rooms or pre-existing non-VaultA `LegacyRuntime.ttf` calls in `NhaGiamGiengChuongBuilder.cs` (`lines 1697, 1801, 1861, 5350, 5400` used by other rooms).
- Any changes in root workspace `d:\thietkegame` or Boss Death files.

## QA Test Cases

- **[TC-1]** (`Media / Visual`): `python .ags/cli.py media check sprite <path> --no-receipt` across all 13 `VaultA_*.png` (`0 FAIL`) + visual inspection of BEFORE vs AFTER contact sheets & Room_VaultA composite.
- **[TC-2]** (`Font / UX`): `python .ags/cli.py media check font` on modified VaultA C# files (`PASS`, zero `LegacyRuntime.ttf`) + geometry check confirming `InscriptionBanner` top `< 32.215u`.
- **[TC-3]** (`Build / Unit`): `dotnet build D:\thietkegame\.fortress-workspaces\vaulta-pixel-polish\thietkegame.slnx` (`0 errors`) + `VaultA*Tests` / `A23_RoomVaultAWiring` contract checks.

## Test Evidence

- **Verification Method**: `ags media check sprite/font` + `dotnet build` + read-only `@critic` (`VC-VISUAL-QA`, `AD-VISUAL`, `UX-FLOW`, `LP-CODE-REVIEW`).
- **Story Type**: `Visual/Feel`
- **Status**: `In Progress (Phase 1 Audit & Spec Complete — handing off to @artist and @ui-engineer)`
- **BEFORE Evidence**: `C:\Users\habayakka\.gemini\antigravity\brain\e48b4697-0ad8-4bff-a053-d8e03ec6389f\vaulta_before_contact_sheet.png` (all 13 VaultA sprites + WallTapestry_04 + 8 Prison 24-PPU references measured).
