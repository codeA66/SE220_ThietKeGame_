"""Single-threaded Phase 2 Art Pipeline Orchestrator & Prop/UI/Atmosphere/LUT Builder.

Produces:
- Hero Phase 2 tight-cropped frames + *_normal.png via tools/p2_anim/{gen_batch_a,gen_batch_b}.py
- 8 FxAdele-derived 5-layer pixel VFX packs via tools/p2_vfx/build_p2_vfx.py
- spr_bossdeath_p2_crown_prop_01.png + _normal.png (192x48, 4x1 of 48x48, BottomCenter)
- spr_bossdeath_vitality_remnant_01.png (128x32, 4x1 of 32x32, Teal/Gold filigree)
- UI/UI_StormPip_{Frame,Fill,Glow}.png (24x24 pixel diamonds)
- tex_deatharena_fogband_neutral.png (2x421 pure white w/ parallax_fogBG alpha)
- tex_p2_dashed_rail_8x32.png (8x32 crisp pixel dashed telegraph rail)
- Assets/_Project/Features/BossDeath/Data/Pal_BossDeathP2_LUT.png (vertically flipped for Unity UV)
- tools/p2_anim/phase2_pivots.json & tools/phase2_sprite_manifest.json (with WebGL2 VRAM audit)

Strictly single-threaded (zero multiprocessing / ThreadPoolExecutor) for OOM hygiene.
Never creates, modifies, or deletes any Unity .meta file.
"""

from __future__ import annotations

import argparse
import gc
import json
import math
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageChops

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools/p2_anim"))
sys.path.insert(0, str(ROOT / "tools/p2_vfx"))

import remodel_core as core  # noqa: E402
import gen_batch_a  # noqa: E402
import gen_batch_b  # noqa: E402
import build_p2_vfx  # noqa: E402

PHASE2_DIR = ROOT / "Assets/_Project/Art/Characters/Bosses/Death/Phase2"
UI_DIR = PHASE2_DIR / "UI"
DATA_DIR = ROOT / "Assets/_Project/Features/BossDeath/Data"
FOG_SOURCE_PATH = ROOT / "Assets/_Project/Art/Environment/DeathArena/Background/parallax_fogBG.png"
ANCHOR_PATH = ROOT / "design/art/anchors/anchor_death_phase2_idle.png"
ANCHOR_NORM_PATH = ROOT / "design/art/anchors/anchor_death_phase2_idle_normal.png"

PIVOTS_JSON_PATH = ROOT / "tools/p2_anim/phase2_pivots.json"
MANIFEST_JSON_PATH = ROOT / "tools/phase2_sprite_manifest.json"

# Style-Bible aligned RGBA colors
TRANSPARENT = (0, 0, 0, 0)
FLAT_NORMAL = (128, 128, 255, 0)
INK = (13, 10, 14, 255)            # #0D0A0E
VOID_DARK = (7, 4, 12, 255)        # #07040C
UI_SLATE = (46, 40, 48, 255)       # #2E2830
UI_GOLD_DARK = (176, 138, 64, 255) # #B08A40
UI_GOLD_HI = (236, 190, 86, 255)   # #ECBE56
BRONZE = (110, 75, 40, 255)        # #6E4B28
GOLD_MAIN = (217, 167, 74, 255)    # #D9A74A
PLASMA_GOLD = (255, 204, 122, 255) # #FFCC7A
GOLD_BRIGHT = (255, 219, 89, 255)  # #FFDB59
CRIMSON_DEEP = (88, 16, 24, 255)   # #581018
CRIMSON_ECLIPSE = (209, 47, 63, 255) # #D12F3F
CRIMSON_HOT = (242, 71, 71, 255)   # #F24747
TEAL_DEEP = (10, 153, 112, 255)    # #0A9970
TEAL_MID = (45, 212, 191, 255)     # #2DD4BF
TEAL_CORE = (76, 230, 200, 255)    # #4CE6C8
CYAN_BRIGHT = (115, 242, 255, 255) # #73F2FF
IVORY = (232, 223, 209, 255)       # #E8DFD1

LEGACY_PNGS_TO_DELETE = [
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_idle_01.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_idle_01_normal.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_move_01.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_move_01_normal.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_awaken_01.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_awaken_01_normal.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_dive_01.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_dive_01_normal.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_spire_01.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_spire_01_normal.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_blinkreap_01.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_blinkreap_01_normal.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_crossrend_01.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_crossrend_01_normal.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_lance_01.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_lance_01_normal.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_ult_overdrive_01.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_ult_overdrive_01_normal.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_stun_defeat_01.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_stun_defeat_01_normal.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/vfx_bossdeath_p2_slashes_01.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/vfx_bossdeath_p2_telegraphs_01.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/vfx_bossdeath_p2_judgement_01.png",
    "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Pal_BossDeathP2_LUT.png",
]


def _rel(path: Path) -> str:
    return path.resolve().relative_to(ROOT.resolve()).as_posix()


def _apply_outline(arr: np.ndarray, outline_col: tuple[int, int, int, int] = INK) -> np.ndarray:
    alpha = arr[:, :, 3] >= 128
    padded = np.pad(alpha, 1, mode="constant", constant_values=False)
    dilated = padded[:-2, 1:-1] | padded[2:, 1:-1] | padded[1:-1, :-2] | padded[1:-1, 2:]
    out = arr.copy()
    out[dilated & (~alpha)] = outline_col
    return out


def _seat_cell_bottom_center(
    patch_a: Image.Image,
    patch_n: Image.Image,
    cell_w: int = 48,
    cell_h: int = 48,
    foot_y: int = 44,
) -> tuple[Image.Image, Image.Image]:
    """Place a patch cleanly inside a cell so its opaque bottom sits strictly at foot_y and centered X."""
    bbox = core._opaque_bbox(patch_a)
    if bbox is None:
        raise ValueError("Empty patch passed to _seat_cell_bottom_center")
    crop_a = patch_a.crop(bbox)
    crop_n = patch_n.crop(bbox)
    w, h = crop_a.size
    x = (cell_w - w) // 2
    y = foot_y - h
    cell_a = Image.new("RGBA", (cell_w, cell_h), TRANSPARENT)
    cell_n = Image.new("RGBA", (cell_w, cell_h), FLAT_NORMAL)
    cell_a.paste(crop_a, (x, y), crop_a.getchannel("A"))
    cell_n.paste(crop_n, (x, y), crop_a.getchannel("A"))
    crop_a.close()
    crop_n.close()
    return cell_a, cell_n


def build_crown_prop_sheet() -> tuple[Path, Path]:
    """Build 192x48 (4x1 of 48x48, BottomCenter) pixel Crown prop 1:1 matching Boss head crown.

    Frame 0: Intact crown
    Frame 1: Impact tilt (+8 deg CCW + subtle rim glint)
    Frame 2: Glowing fracture crack splitting center prong
    Frame 3: Split halves separated by glowing 2px cleft (same height, mass, foot_y!)
    """
    crown_a, crown_n = core.extract_storm_crown_patch(ANCHOR_PATH, ANCHOR_NORM_PATH)
    cw, ch = crown_a.size  # 25x21 exact anchor crown
    cell_w, cell_h, foot_y = 48, 48, 44

    sheet_a = Image.new("RGBA", (cell_w * 4, cell_h), TRANSPARENT)
    sheet_n = Image.new("RGBA", (cell_w * 4, cell_h), FLAT_NORMAL)

    # Frame 0: Intact
    f0_a, f0_n = _seat_cell_bottom_center(crown_a, crown_n, cell_w, cell_h, foot_y)

    # Frame 1: Impact tilt (+8 deg CCW, keeping exact foot_y=44 and cx=24)
    rot_a = crown_a.rotate(8.0, resample=Image.Resampling.NEAREST, expand=True)
    rot_n = crown_n.rotate(8.0, resample=Image.Resampling.NEAREST, expand=True)
    rot_n = core._rotate_normal_vectors(rot_n, 8.0)
    rot_a = core._binary_rgba(rot_a)
    rot_n = core._binary_rgba(rot_n, FLAT_NORMAL)
    rot_n.putalpha(rot_a.getchannel("A"))
    f1_a, f1_n = _seat_cell_bottom_center(rot_a, rot_n, cell_w, cell_h, foot_y)
    # Add 2-pixel impact spark at right contact corner
    f1_px = f1_a.load()
    f1_npx = f1_n.load()
    for sx, sy, col in ((34, foot_y - 2, PLASMA_GOLD), (35, foot_y - 3, CRIMSON_HOT)):
        f1_px[sx, sy] = col
        f1_npx[sx, sy] = (128, 128, 255, 255)
    rot_a.close()
    rot_n.close()

    # Frame 2: Crack glow down center prong (preserves exact silhouette, height, mass, foot_y)
    f2_a = f0_a.copy()
    f2_n = f0_n.copy()
    f2_px = f2_a.load()
    bbox2 = core._opaque_bbox(f2_a)
    assert bbox2 is not None
    mid_x = (bbox2[0] + bbox2[2]) // 2
    for y in range(bbox2[1] + 2, bbox2[3] - 1):
        jag = (y // 3) % 2
        cx = mid_x + jag
        if f2_px[cx, y][3] >= 128:
            f2_px[cx, y] = PLASMA_GOLD if y % 2 == 0 else CRIMSON_HOT
        if cx - 1 >= 0 and f2_px[cx - 1, y][3] >= 128 and y > bbox2[1] + 8:
            f2_px[cx - 1, y] = CRIMSON_ECLIPSE if y % 3 == 0 else f2_px[cx - 1, y]

    # Frame 3: Split halves separated by clean 2px cleft resting on exact same foot_y=44
    split_x = cw // 2
    left_a = crown_a.crop((0, 0, split_x, ch))
    left_n = crown_n.crop((0, 0, split_x, ch))
    right_a = crown_a.crop((split_x, 0, cw, ch))
    right_n = crown_n.crop((split_x, 0, cw, ch))

    # Slight outward crack tilt (+4 deg left, -4 deg right)
    la_r = core._binary_rgba(left_a.rotate(4.0, resample=Image.Resampling.NEAREST, expand=True))
    ln_r = core._rotate_normal_vectors(core._binary_rgba(left_n.rotate(4.0, resample=Image.Resampling.NEAREST, expand=True), FLAT_NORMAL), 4.0)
    ln_r.putalpha(la_r.getchannel("A"))
    ra_r = core._binary_rgba(right_a.rotate(-4.0, resample=Image.Resampling.NEAREST, expand=True))
    rn_r = core._rotate_normal_vectors(core._binary_rgba(right_n.rotate(-4.0, resample=Image.Resampling.NEAREST, expand=True), FLAT_NORMAL), -4.0)
    rn_r.putalpha(ra_r.getchannel("A"))

    f3_a = Image.new("RGBA", (cell_w, cell_h), TRANSPARENT)
    f3_n = Image.new("RGBA", (cell_w, cell_h), FLAT_NORMAL)
    lb = core._opaque_bbox(la_r)
    rb = core._opaque_bbox(ra_r)
    assert lb is not None and rb is not None
    la_c, ln_c = la_r.crop(lb), ln_r.crop(lb)
    ra_c, rn_c = ra_r.crop(rb), rn_r.crop(rb)
    gap = 2
    total_w = la_c.width + gap + ra_c.width
    start_x = (cell_w - total_w) // 2
    f3_a.paste(la_c, (start_x, foot_y - la_c.height), la_c.getchannel("A"))
    f3_n.paste(ln_c, (start_x, foot_y - la_c.height), la_c.getchannel("A"))
    f3_a.paste(ra_c, (start_x + la_c.width + gap, foot_y - ra_c.height), ra_c.getchannel("A"))
    f3_n.paste(rn_c, (start_x + la_c.width + gap, foot_y - ra_c.height), ra_c.getchannel("A"))
    # Glowing ember bridge pixels at split edge
    f3_px = f3_a.load()
    f3_npx = f3_n.load()
    cleft_x = start_x + la_c.width
    for y in range(foot_y - 10, foot_y - 1):
        if y % 2 == 0:
            f3_px[cleft_x, y] = PLASMA_GOLD if y % 4 == 0 else CRIMSON_HOT
            f3_npx[cleft_x, y] = (128, 128, 255, 255)

    for idx, (fa, fn) in enumerate(((f0_a, f0_n), (f1_a, f1_n), (f2_a, f2_n), (f3_a, f3_n))):
        sheet_a.paste(fa, (idx * cell_w, 0), fa.getchannel("A"))
        sheet_n.paste(fn, (idx * cell_w, 0), fa.getchannel("A"))
        fa.close()
        fn.close()

    for tmp in (crown_a, crown_n, left_a, left_n, right_a, right_n, la_r, ln_r, ra_r, rn_r, la_c, ln_c, ra_c, rn_c):
        tmp.close()

    # Exact binary alpha parity
    sheet_n.putalpha(sheet_a.getchannel("A"))
    if ImageChops.difference(sheet_a.getchannel("A"), sheet_n.getchannel("A")).getbbox() is not None:
        raise AssertionError("Crown prop normal alpha mismatch")

    out_a = PHASE2_DIR / "spr_bossdeath_p2_crown_prop_01.png"
    out_n = PHASE2_DIR / "spr_bossdeath_p2_crown_prop_01_normal.png"
    sheet_a.save(out_a, format="PNG", optimize=True)
    sheet_n.save(out_n, format="PNG", optimize=True)
    sheet_a.close()
    sheet_n.close()
    return out_a, out_n


def build_vitality_remnant_sheet() -> Path:
    """Build 128x32 (4x1 of 32x32) Vitality Remnant Orb (Teal #4CE6C8 core + #D9A74A gold filigree + #07040C outline)."""
    fw, fh, cols = 32, 32, 4
    sheet = np.zeros((fh, fw * cols, 4), dtype=np.uint8)

    for idx in range(cols):
        cell = np.zeros((fh, fw, 4), dtype=np.uint8)
        cx, cy = 16.0, 16.0
        yy, xx = np.mgrid[0:fh, 0:fw]
        dx = xx - cx
        dy = yy - cy
        d = np.sqrt(dx * dx + dy * dy)
        man = np.abs(dx) + np.abs(dy)

        # Base teal crystal orb (constant outer radius 9.2 for 0% scale/foot jitter)
        orb = d <= 9.2
        cell[orb] = TEAL_DEEP
        cell[d <= 7.4] = TEAL_MID
        # Subtle breathing inner core brightness across 4 frames
        core_r = 5.4 if idx in (1, 2) else 4.6
        cell[d <= core_r] = TEAL_CORE
        cell[d <= (2.8 if idx == 1 else 2.2)] = CYAN_BRIGHT
        if idx in (1, 2):
            cell[14:16, 14:16] = IVORY

        # Ornate Gothic Gold Filigree Halo & Cradle (constant outer envelope, shifting glints)
        ring = (d >= 8.4) & (d <= 10.6) & ((np.abs(dx) >= 3) | (np.abs(dy) >= 3))
        cell[ring] = GOLD_MAIN
        # 4 cardinal Gothic finial points (locks consistent height 25px & bottom at y=28)
        finials = (
            ((np.abs(dx) <= 1) & (np.abs(dy) >= 9) & (np.abs(dy) <= 12))
            | ((np.abs(dy) <= 1) & (np.abs(dx) >= 9) & (np.abs(dx) <= 12))
        )
        cell[finials] = GOLD_MAIN
        # Diagonal filigree clasps
        clasps = (np.abs(np.abs(dx) - np.abs(dy)) <= 1) & (man >= 11) & (man <= 14)
        cell[clasps] = BRONZE
        # Animated rotating gold specular highlight on filigree
        glint_angles = (0.0, math.pi * 0.5, math.pi, math.pi * 1.5)
        ga = glint_angles[idx]
        gx = int(round(cx + math.cos(ga) * 10.0))
        gy = int(round(cy + math.sin(ga) * 10.0))
        cell[max(1, gy - 1) : min(fh - 1, gy + 2), max(1, gx - 1) : min(fw - 1, gx + 2)] = PLASMA_GOLD
        # Opposite secondary glint
        gx2 = int(round(cx - math.cos(ga) * 9.5))
        gy2 = int(round(cy - math.sin(ga) * 9.5))
        cell[gy2, gx2] = GOLD_BRIGHT

        # Crisp 1px #07040C outline
        cell = _apply_outline(cell, VOID_DARK)
        sheet[:, idx * fw : (idx + 1) * fw] = cell

    out_path = PHASE2_DIR / "spr_bossdeath_vitality_remnant_01.png"
    im = Image.fromarray(sheet, mode="RGBA")
    im.save(out_path, format="PNG", optimize=True)
    im.close()
    return out_path


def build_storm_pip_ui() -> list[Path]:
    """Build 3 crisp 24x24 pixel diamond sprites for the 5-pip StormChargeArc HUD."""
    UI_DIR.mkdir(parents=True, exist_ok=True)
    yy, xx = np.mgrid[0:24, 0:24]
    dx = np.abs(xx - 11.5)
    dy = np.abs(yy - 11.5)
    man = dx + dy
    paths: list[Path] = []

    # 1. UI_StormPip_Frame.png (ornate hollow gothic diamond bezel)
    frame = np.zeros((24, 24, 4), dtype=np.uint8)
    outer = man <= 10.5
    inner_hole = man <= 5.5
    bezel = outer & (~inner_hole)
    frame[bezel] = UI_SLATE
    frame[bezel & (man >= 7.5) & (man <= 9.5)] = UI_GOLD_DARK
    frame[bezel & (man >= 6.0) & (man <= 7.5)] = GOLD_MAIN
    # Bright top-left bevel highlight
    frame[bezel & (xx <= 11) & (yy <= 11) & (man >= 6.5) & (man <= 8.5)] = UI_GOLD_HI
    # Crisp 1px outer & inner #0D0A0E ink edge
    frame[bezel & (man > 9.5)] = INK
    frame[bezel & (man <= 6.2)] = INK
    p_frame = UI_DIR / "UI_StormPip_Frame.png"
    Image.fromarray(frame, mode="RGBA").save(p_frame, format="PNG", optimize=True)
    paths.append(p_frame)

    # 2. UI_StormPip_Fill.png (molten gold-crimson faceted diamond core)
    fill = np.zeros((24, 24, 4), dtype=np.uint8)
    gem = man <= 6.2
    fill[gem] = CRIMSON_ECLIPSE
    fill[gem & (yy <= 12)] = CRIMSON_HOT
    fill[gem & (man <= 4.2)] = GOLD_MAIN
    fill[gem & (man <= 2.6)] = PLASMA_GOLD
    fill[gem & (xx <= 11) & (yy <= 11) & (man <= 2.0)] = GOLD_BRIGHT
    fill = _apply_outline(fill, INK)
    p_fill = UI_DIR / "UI_StormPip_Fill.png"
    Image.fromarray(fill, mode="RGBA").save(p_fill, format="PNG", optimize=True)
    paths.append(p_fill)

    # 3. UI_StormPip_Glow.png (crisp pixel diamond starburst aura)
    glow = np.zeros((24, 24, 4), dtype=np.uint8)
    star = (man <= 9.5) | ((dx <= 1.0) & (dy <= 11.0)) | ((dy <= 1.0) & (dx <= 11.0))
    glow[star] = CRIMSON_HOT
    glow[star & (man <= 7.5)] = GOLD_MAIN
    glow[star & (man <= 5.5)] = PLASMA_GOLD
    glow[star & (man <= 3.2)] = GOLD_BRIGHT
    glow[star & (man <= 1.6)] = IVORY
    p_glow = UI_DIR / "UI_StormPip_Glow.png"
    Image.fromarray(glow, mode="RGBA").save(p_glow, format="PNG", optimize=True)
    paths.append(p_glow)

    return paths


def build_neutral_fogband() -> Path:
    """Create 2x421 pure white RGB(255,255,255) fog band carrying exact alpha of parallax_fogBG.png."""
    with Image.open(FOG_SOURCE_PATH) as src:
        rgba = src.convert("RGBA")
        arr = np.array(rgba, dtype=np.uint8)
    out = np.empty_like(arr)
    out[:, :, 0] = 255
    out[:, :, 1] = 255
    out[:, :, 2] = 255
    out[:, :, 3] = arr[:, :, 3]
    out_path = PHASE2_DIR / "tex_deatharena_fogband_neutral.png"
    im = Image.fromarray(out, mode="RGBA")
    im.save(out_path, format="PNG", optimize=True)
    im.close()
    return out_path


def build_dashed_rail() -> Path:
    """Create 8x32 crisp pixel dashed telegraph rail texture (tileable along V)."""
    arr = np.zeros((32, 8, 4), dtype=np.uint8)
    # 20px crisp dash (rows 2..21), 12px clean gap (rows 0..1, 22..31)
    for y in range(2, 22):
        arr[y, 0] = INK
        arr[y, 7] = INK
        arr[y, 1] = CRIMSON_ECLIPSE
        arr[y, 6] = CRIMSON_ECLIPSE
        arr[y, 2] = CRIMSON_HOT
        arr[y, 5] = CRIMSON_HOT
        arr[y, 3] = PLASMA_GOLD
        arr[y, 4] = PLASMA_GOLD
    # Crisp ink caps + bright gold pulse core inside dash
    arr[2, 1:7] = INK
    arr[21, 1:7] = INK
    arr[9:15, 3:5] = GOLD_BRIGHT
    out_path = PHASE2_DIR / "tex_p2_dashed_rail_8x32.png"
    im = Image.fromarray(arr, mode="RGBA")
    im.save(out_path, format="PNG", optimize=True)
    im.close()
    return out_path


def build_flipped_lut() -> Path:
    """Build 256x4 PaletteSwap LUT with vertically flipped rows so Unity UV row matches spec.

    Unity UV v = (_PaletteRow + 0.5) / 4 samples from bottom (PIL row 3) to top (PIL row 0):
      Unity row 0 (PIL row 3): Dormant
      Unity row 1 (PIL row 2): Awakening
      Unity row 2 (PIL row 1): Stage2A
      Unity row 3 (PIL row 0): Stage2B
    """
    DATA_DIR.mkdir(parents=True, exist_ok=True)
    lut = np.zeros((4, 256, 4), dtype=np.uint8)
    row_palettes = [
        ((28, 20, 32, 255), (158, 108, 36, 255), (115, 242, 255, 255)),   # Unity row 0 = Dormant
        ((44, 26, 42, 255), (246, 159, 0, 255), (255, 219, 89, 255)),     # Unity row 1 = Awakening
        ((88, 16, 24, 255), (209, 47, 63, 255), (217, 167, 74, 255)),     # Unity row 2 = Stage2A
        ((142, 62, 54, 255), (242, 71, 71, 255), (255, 204, 122, 255)),   # Unity row 3 = Stage2B
    ]
    for r, (c0, c1, c2) in enumerate(row_palettes):
        for x in range(256):
            if x <= 128:
                u = x / 128.0
                col = tuple(int(round(c0[k] * (1.0 - u) + c1[k] * u)) for k in range(4))
            else:
                u = (x - 128) / 127.0
                col = tuple(int(round(c1[k] * (1.0 - u) + c2[k] * u)) for k in range(4))
            lut[3 - r, x] = col
    out_path = DATA_DIR / "Pal_BossDeathP2_LUT.png"
    im = Image.fromarray(lut, mode="RGBA")
    im.save(out_path, format="PNG", optimize=True)
    im.close()
    return out_path


def _img_bytes(path: Path, bpp: int) -> tuple[int, int, int]:
    with Image.open(path) as im:
        w, h = im.size
    return w, h, w * h * bpp


def run_all(skip_hero: bool = False, skip_vfx: bool = False) -> None:
    if skip_hero and gen_batch_a.BATCH_A_META.is_file() and gen_batch_b.BATCH_B_META.is_file():
        meta_a = json.loads(gen_batch_a.BATCH_A_META.read_text(encoding="utf-8"))
        meta_b = json.loads(gen_batch_b.BATCH_B_META.read_text(encoding="utf-8"))
    else:
        meta_a = gen_batch_a.build_batch_a()
        gc.collect()
        meta_b = gen_batch_b.build_batch_b()
        gc.collect()

    if skip_vfx and build_p2_vfx.VFX_META_PATH.is_file():
        meta_vfx = json.loads(build_p2_vfx.VFX_META_PATH.read_text(encoding="utf-8"))
    else:
        meta_vfx = build_p2_vfx.build_all_vfx_packs()
        gc.collect()

    crown_a, crown_n = build_crown_prop_sheet()
    remnant = build_vitality_remnant_sheet()
    pip_paths = build_storm_pip_ui()
    fog_path = build_neutral_fogband()
    rail_path = build_dashed_rail()
    lut_path = build_flipped_lut()
    shards_a = PHASE2_DIR / "spr_bossdeath_p2_shards_01.png"
    shards_n = PHASE2_DIR / "spr_bossdeath_p2_shards_01_normal.png"
    gc.collect()

    # Merge pivots for Unity BossDeathPhase2TextureConfig.cs
    all_pivots: dict[str, dict[str, object]] = {}
    all_pivots.update(meta_a["pivots"])
    all_pivots.update(meta_b["pivots"])
    all_pivots.update(meta_vfx["pivots"])
    for p in pip_paths:
        w, h, _ = _img_bytes(p, 4)
        all_pivots[_rel(p)] = {"width": w, "height": h, "pivotX": 0.5, "pivotY": 0.5, "alignment": "Center", "ppu": 32}

    PIVOTS_JSON_PATH.write_text(json.dumps(all_pivots, indent=2), encoding="utf-8")

    # Compute exact WebGL2 VRAM budget
    hero_albedo_bytes = int(meta_a["albedoBytes"]) + int(meta_b["albedoBytes"])
    hero_normal_bytes = int(meta_a["normalBytesCompressedHQ"]) + int(meta_b["normalBytesCompressedHQ"])
    vfx_bytes = int(meta_vfx["totalVramBytesRGBA32"])

    aux_specs = [
        (shards_a, 4), (shards_n, 1),
        (crown_a, 4), (crown_n, 1),
        (remnant, 4),
        (fog_path, 4), (rail_path, 4), (lut_path, 4),
        *[(p, 4) for p in pip_paths],
    ]
    aux_bytes = sum(_img_bytes(p, bpp)[2] for p, bpp in aux_specs)
    total_bytes = hero_albedo_bytes + hero_normal_bytes + vfx_bytes + aux_bytes
    total_mb = total_bytes / 1048576.0

    # Collect exact new_asset_paths list (every newly created PNG under Assets/_Project/**)
    new_assets: list[str] = []
    for k, v in meta_a["pivots"].items():
        new_assets.append(k)
        new_assets.append(v["normalPath"])
    for k, v in meta_b["pivots"].items():
        new_assets.append(k)
        new_assets.append(v["normalPath"])
    for k in meta_vfx["pivots"].keys():
        new_assets.append(k)
    for p in (crown_a, crown_n, remnant, *pip_paths, fog_path, rail_path, lut_path):
        new_assets.append(_rel(p))
    new_assets = sorted(set(new_assets))

    manifest = {
        "schemaVersion": 2,
        "ppu": 32,
        "visualLocalPositionY": -2.1875,
        "heroUniqueFrameCount": int(meta_a["uniqueFrameCount"]) + int(meta_b["uniqueFrameCount"]),
        "clipCount": len(meta_a["clips"]) + len(meta_b["clips"]),
        "clips": list(meta_a["clips"]) + list(meta_b["clips"]),
        "vfxPacks": meta_vfx["packs"],
        "props": {
            "shards": {
                "albedo": _rel(shards_a),
                "normal": _rel(shards_n),
                "cols": 6, "rows": 1, "cellW": 32, "cellH": 48,
                "alignment": "Center", "pivot": [0.5, 0.5], "sRGB": False,
            },
            "crownProp": {
                "albedo": _rel(crown_a),
                "normal": _rel(crown_n),
                "cols": 4, "rows": 1, "cellW": 48, "cellH": 48,
                "alignment": "BottomCenter", "pivot": [0.5, 0.0], "sRGB": True,
            },
            "vitalityRemnant": {
                "albedo": _rel(remnant),
                "cols": 4, "rows": 1, "cellW": 32, "cellH": 32,
                "alignment": "Center", "pivot": [0.5, 0.5], "sRGB": True,
            },
        },
        "ui": {
            "stormPipFrame": _rel(UI_DIR / "UI_StormPip_Frame.png"),
            "stormPipFill": _rel(UI_DIR / "UI_StormPip_Fill.png"),
            "stormPipGlow": _rel(UI_DIR / "UI_StormPip_Glow.png"),
        },
        "atmosphere": {
            "neutralFogBand": _rel(fog_path),
            "dashedRail": _rel(rail_path),
        },
        "lut": {
            "path": _rel(lut_path),
            "width": 256,
            "height": 4,
            "unityUvRowOrder": ["Dormant", "Awakening", "Stage2A", "Stage2B"],
            "flippedVerticallyForUnityUV": True,
        },
        "vramBudgetWebGL2": {
            "budgetLimitMB": 32.0,
            "heroAlbedoRGBA32Bytes": hero_albedo_bytes,
            "heroAlbedoRGBA32MB": round(hero_albedo_bytes / 1048576.0, 3),
            "heroNormalsCompressedHQBytes": hero_normal_bytes,
            "heroNormalsCompressedHQMB": round(hero_normal_bytes / 1048576.0, 3),
            "vfx8PacksRGBA32Bytes": vfx_bytes,
            "vfx8PacksRGBA32MB": round(vfx_bytes / 1048576.0, 3),
            "propsUiAtmosphereLutBytes": aux_bytes,
            "propsUiAtmosphereLutMB": round(aux_bytes / 1048576.0, 3),
            "totalBytes": total_bytes,
            "totalMB": round(total_mb, 3),
            "withinBudget": total_mb <= 32.0,
        },
        "new_asset_paths": new_assets,
        "legacy_pngs_to_delete": LEGACY_PNGS_TO_DELETE,
    }

    MANIFEST_JSON_PATH.write_text(json.dumps(manifest, indent=2), encoding="utf-8")

    # Clean temporary intermediate batch meta files
    for tmp_json in (gen_batch_a.BATCH_A_META, gen_batch_b.BATCH_B_META, build_p2_vfx.VFX_META_PATH):
        if tmp_json.is_file():
            tmp_json.unlink()

    print("=== PHASE 2 ART MANIFEST SUMMARY ===")
    print(f"  Hero unique frames : {manifest['heroUniqueFrameCount']} (+ {manifest['heroUniqueFrameCount']} _normal.png)")
    print(f"  Clips              : {manifest['clipCount']}")
    print(f"  VFX packs / frames : {len(meta_vfx['packs'])} packs / {meta_vfx['totalFrames']} frames")
    print(f"  New PNGs on disk   : {len(new_assets)}")
    print(f"  Hero Albedo RGBA32 : {hero_albedo_bytes / 1048576.0:.3f} MB (<= 23.0 MB)")
    print(f"  Hero Normals HQ    : {hero_normal_bytes / 1048576.0:.3f} MB (<= 6.0 MB)")
    print(f"  8 VFX Packs RGBA32 : {vfx_bytes / 1048576.0:.3f} MB")
    print(f"  Props+UI+Fog+LUT   : {aux_bytes / 1048576.0:.3f} MB")
    print(f"  TOTAL WebGL2 VRAM  : {total_mb:.3f} MB (limit 32.0 MB)")
    if total_mb > 32.0:
        raise AssertionError(f"WebGL2 VRAM {total_mb:.3f} MB exceeds 32.0 MB limit!")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--reuse-hero", action="store_true", help="Reuse cached batch A/B outputs")
    parser.add_argument("--reuse-vfx", action="store_true", help="Reuse cached VFX outputs")
    args = parser.parse_args()
    run_all(skip_hero=args.reuse_hero, skip_vfx=args.reuse_vfx)


if __name__ == "__main__":
    main()
