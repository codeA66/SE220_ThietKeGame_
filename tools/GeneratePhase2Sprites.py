"""Generate the bespoke Boss Death Phase 2 ("Storm-Crowned Eclipse Reaper") sprite,
paired tangent-space normal map (_n.png), VFX sprite sheet, and PaletteSwap LUT pack.

Strict Phase 1 Adele lineage:
- 32 PPU crisp 1px #0D0A0E ink outline
- Pale cracked Death skull, glowing sockets, tattered vertical reaper cloak, skeletal arms,
  curved crescent scythe + 5 asymmetrical levitating Storm Crown prongs & exposed ribcage Storm-Core.
- Exact sheet dimensions & grids matching design/art/boss-death-phase2-lookdev-vfx-anim.md Section 6.1.
"""

from __future__ import annotations

import math
from pathlib import Path
import numpy as np
from PIL import Image

OUT_DIR = Path(__file__).resolve().parents[1] / "Assets/_Project/Art/Characters/Bosses/Death/Phase2"

# Canonical Style-Bible & Look-Dev Palette (RGBA)
INK = (13, 10, 14, 255)             # #0D0A0E crisp 1px outline
MANTLE_DARK = (28, 20, 32, 255)     # #1C1420 outer obsidian cloak
MANTLE_MID = (44, 26, 42, 255)      # #2C1A2A mid cloak fold
MANTLE_INNER = (88, 16, 24, 255)    # #581018 inner crimson lining
SKULL_BASE = (232, 223, 209, 255)   # #E8DFD1 pale cracked skull / ribs
SKULL_SHADE = (164, 152, 146, 255)  # #A49892 bone shadow
GOLD_DARK = (158, 108, 36, 255)     # #9E6C24 aged bronze-gold
GOLD_MAIN = (217, 167, 74, 255)     # #D9A74A primary molten gold
GOLD_BRIGHT = (255, 219, 89, 255)   # #FFDB59 crown/core flare
CRIMSON = (209, 47, 63, 255)        # #D12F3F blood-eclipse crimson
CRIMSON_HOT = (242, 71, 71, 255)    # #F24747 overdrive plasma
AMBER_CORE = (246, 159, 0, 255)     # #F69F00 Storm-Core inner
PLASMA_EDGE = (255, 204, 122, 255)  # #FFCC7A scythe plasma edge
CYAN_FILAMENT = (115, 242, 255, 255)# #73F2FF Beat 7 residual lightning cyan
MAGENTA_EYE = (255, 0, 255, 255)    # Optional flesh/self-lit accent


def _draw_thick_line(rgba: np.ndarray, hmap: np.ndarray, p0, p1, radius: float, color, height_val: float):
    h, w, _ = rgba.shape
    x0, y0 = float(p0[0]), float(p0[1])
    x1, y1 = float(p1[0]), float(p1[1])
    min_x = max(0, int(math.floor(min(x0, x1) - radius - 1)))
    max_x = min(w - 1, int(math.ceil(max(x0, x1) + radius + 1)))
    min_y = max(0, int(math.floor(min(y0, y1) - radius - 1)))
    max_y = min(h - 1, int(math.ceil(max(y0, y1) + radius + 1)))
    if max_x < min_x or max_y < min_y:
        return

    yy, xx = np.mgrid[min_y:max_y + 1, min_x:max_x + 1]
    dx, dy = x1 - x0, y1 - y0
    seg_len_sq = dx * dx + dy * dy
    if seg_len_sq <= 1e-6:
        t = np.zeros_like(xx, dtype=np.float32)
    else:
        t = np.clip(((xx - x0) * dx + (yy - y0) * dy) / seg_len_sq, 0.0, 1.0)
    proj_x = x0 + t * dx
    proj_y = y0 + t * dy
    dist = np.sqrt((xx - proj_x) ** 2 + (yy - proj_y) ** 2)
    mask = dist <= radius
    if not np.any(mask):
        return

    falloff = np.clip(1.0 - (dist / max(radius, 0.5)) ** 2, 0.0, 1.0) * height_val
    sub_rgba = rgba[min_y:max_y + 1, min_x:max_x + 1]
    sub_h = hmap[min_y:max_y + 1, min_x:max_x + 1]
    sub_rgba[mask] = color
    sub_h[mask] = np.maximum(sub_h[mask], falloff[mask])


def _draw_ellipse(rgba: np.ndarray, hmap: np.ndarray, cx: float, cy: float, rx: float, ry: float, color, height_val: float):
    h, w, _ = rgba.shape
    min_x = max(0, int(math.floor(cx - rx - 1)))
    max_x = min(w - 1, int(math.ceil(cx + rx + 1)))
    min_y = max(0, int(math.floor(cy - ry - 1)))
    max_y = min(h - 1, int(math.ceil(cy + ry + 1)))
    if max_x < min_x or max_y < min_y:
        return

    yy, xx = np.mgrid[min_y:max_y + 1, min_x:max_x + 1]
    nx = (xx - cx) / max(rx, 0.5)
    ny = (yy - cy) / max(ry, 0.5)
    r2 = nx * nx + ny * ny
    mask = r2 <= 1.0
    if not np.any(mask):
        return

    falloff = np.sqrt(np.clip(1.0 - r2, 0.0, 1.0)) * height_val
    sub_rgba = rgba[min_y:max_y + 1, min_x:max_x + 1]
    sub_h = hmap[min_y:max_y + 1, min_x:max_x + 1]
    sub_rgba[mask] = color
    sub_h[mask] = np.maximum(sub_h[mask], falloff[mask])


def _draw_polygon_taper(rgba: np.ndarray, hmap: np.ndarray, cx: float, top_y: float, bot_y: float, top_w: float, bot_w: float, sway: float, color, height_val: float, ragged_freq: int = 5):
    h, w, _ = rgba.shape
    y0 = max(0, int(math.floor(top_y)))
    y1 = min(h - 1, int(math.ceil(bot_y)))
    if y1 <= y0:
        return
    span = max(1.0, bot_y - top_y)
    yy = np.arange(y0, y1 + 1, dtype=np.float32)[:, None]
    t = np.clip((yy - top_y) / span, 0.0, 1.0)
    center = cx + sway * (t ** 1.35)
    half_w = (top_w + (bot_w - top_w) * t) * 0.5
    xx = np.arange(0, w, dtype=np.float32)[None, :]
    # Tattered lower reaper cloth edge cutouts near t > 0.72
    rag = np.sin((xx - center) * (ragged_freq * 0.22) + t * 2.0)
    bottom_cut = 1.0 - 0.14 * np.clip(rag, 0.0, 1.0) * np.clip((t - 0.68) / 0.32, 0.0, 1.0)
    inside_x = np.abs(xx - center) <= half_w
    inside_y = t <= bottom_cut
    mask = inside_x & inside_y
    if not np.any(mask):
        return
    dist_ratio = np.clip(np.abs(xx - center) / np.maximum(half_w, 1.0), 0.0, 1.0)
    fold = 0.75 + 0.25 * np.cos((xx - center) * 0.28)
    hv = np.sqrt(np.clip(1.0 - dist_ratio ** 2, 0.0, 1.0)) * fold * height_val
    rgba[y0:y1 + 1, :][mask] = color
    hmap[y0:y1 + 1, :][mask] = np.maximum(hmap[y0:y1 + 1, :][mask], hv[mask])


def _apply_ink_outline(rgba: np.ndarray, hmap: np.ndarray) -> None:
    alpha = rgba[:, :, 3] > 0
    padded = np.pad(alpha, 1, mode="constant", constant_values=False)
    dilated = (
        padded[:-2, 1:-1] | padded[2:, 1:-1] | padded[1:-1, :-2] | padded[1:-1, 2:]
    )
    outline = dilated & (~alpha)
    rgba[outline] = INK
    hmap[outline] = np.maximum(hmap[outline], 0.12)


def _heightmap_to_normal(rgba: np.ndarray, hmap: np.ndarray, strength: float = 3.2) -> np.ndarray:
    h, w, _ = rgba.shape
    alpha = rgba[:, :, 3] > 0
    gx = np.zeros_like(hmap)
    gy = np.zeros_like(hmap)
    gx[:, 1:-1] = (hmap[:, 2:] - hmap[:, :-2]) * 0.5
    gy[1:-1, :] = (hmap[2:, :] - hmap[:-2, :]) * 0.5
    nx = -gx * strength
    ny = gy * strength
    nz = np.ones_like(hmap)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    nx *= inv
    ny *= inv
    nz *= inv
    out = np.zeros((h, w, 4), dtype=np.uint8)
    out[:, :, 0] = np.where(alpha, np.clip((nx * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8), 128)
    out[:, :, 1] = np.where(alpha, np.clip((ny * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8), 128)
    out[:, :, 2] = np.where(alpha, np.clip((nz * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8), 255)
    out[:, :, 3] = np.where(alpha, 255, 0).astype(np.uint8)
    return out


def render_boss_frame(
    fw: int,
    fh: int,
    pose: str,
    frame_idx: int,
    total_frames: int,
) -> tuple[np.ndarray, np.ndarray]:
    rgba = np.zeros((fh, fw, 4), dtype=np.uint8)
    hmap = np.zeros((fh, fw), dtype=np.float32)

    t = frame_idx / max(1, total_frames - 1) if total_frames > 1 else 0.0
    bob = math.sin(t * math.pi * 2.0) * 4.5
    cx = fw * 0.5
    foot_y = fh - 16.0

    # Pose-specific offsets & kinematics
    lean_x = 0.0
    lift_y = bob
    scythe_angle = -0.35 + 0.08 * math.sin(t * math.pi * 2.0)
    arm_spread = 0.0
    dissolve_cut = 0.0
    core_flare = 1.0
    crown_only = False

    if pose == "move":
        lean_x = 10.0 if frame_idx < 9 else -8.0
        scythe_angle = -0.55 if frame_idx < 9 else -0.15
    elif pose == "awaken":
        lift_y = -18.0 * (1.0 - t) + bob * 0.5
        arm_spread = 16.0 * math.sin(t * math.pi)
        core_flare = 0.6 + 0.9 * t
        scythe_angle = -1.2 + 0.85 * t
    elif pose == "dive":
        lift_y = -24.0 * math.sin(t * math.pi)
        lean_x = 6.0 * math.cos(t * math.pi)
        scythe_angle = -1.35 + 2.1 * t
    elif pose == "spire":
        arm_spread = 14.0
        scythe_angle = -1.55 + 0.3 * math.sin(t * math.pi)
        core_flare = 1.35
    elif pose == "blinkreap":
        lean_x = 22.0 * math.sin(t * math.pi)
        scythe_angle = -1.4 + 2.85 * t
        arm_spread = 12.0
    elif pose == "crossrend":
        arm_spread = 18.0
        scythe_angle = -0.9 + 1.8 * t
        core_flare = 1.25
    elif pose == "lance":
        lean_x = 26.0 * math.sin(min(1.0, t * 1.4) * math.pi * 0.5)
        scythe_angle = 0.05
        lift_y = 2.0 * math.sin(t * math.pi * 2.0)
    elif pose == "ult":
        arm_spread = 22.0 + 4.0 * math.sin(t * math.pi * 4.0)
        lift_y = -10.0 + 6.0 * math.sin(t * math.pi * 2.0)
        core_flare = 1.65
        scythe_angle = -1.55
    elif pose == "stun_defeat":
        if frame_idx < 6:
            lean_x = -8.0 + 3.0 * math.sin(frame_idx * 1.9)
            scythe_angle = 0.45
        elif frame_idx < 14:
            dissolve_cut = (frame_idx - 5) / 9.0
            lift_y = -14.0 * dissolve_cut
            arm_spread = 14.0 * dissolve_cut
        else:
            crown_only = True

    if crown_only:
        # Falling / cracking Storm-Crown prop frames (14..17)
        drop_t = (frame_idx - 14) / 3.0
        cy_crown = 140.0 + 100.0 * drop_t
        for p_idx, (px_off, py_len) in enumerate([(-20, 26), (-9, 32), (0, 38), (10, 30), (20, 24)]):
            split = (p_idx - 2) * drop_t * 10.0
            _draw_thick_line(rgba, hmap, (cx + px_off + split, cy_crown), (cx + px_off * 1.25 + split, cy_crown - py_len), 3.0, GOLD_MAIN, 0.9)
            _draw_thick_line(rgba, hmap, (cx + px_off + split, cy_crown - py_len + 4), (cx + px_off * 1.25 + split, cy_crown - py_len), 1.8, GOLD_BRIGHT, 1.0)
        _apply_ink_outline(rgba, hmap)
        return rgba, _heightmap_to_normal(rgba, hmap)

    body_cx = cx + lean_x
    head_y = 74.0 + lift_y
    chest_y = 114.0 + lift_y
    cloak_top = chest_y - 16.0
    cloak_bot = foot_y - 8.0 + lift_y * 0.35

    # 1. Tattered obsidian-crimson lower reaper cloak (Phase 1 vertical cadence)
    _draw_polygon_taper(rgba, hmap, body_cx, cloak_top, cloak_bot, 78.0, 108.0, -lean_x * 0.8 + math.sin(t * 6.28) * 5.0, MANTLE_DARK, 0.85, ragged_freq=6)
    _draw_polygon_taper(rgba, hmap, body_cx, cloak_top + 12.0, cloak_bot - 14.0, 44.0, 62.0, -lean_x * 0.5, MANTLE_INNER, 0.55, ragged_freq=4)

    # Gold filigree cloak hem accent
    _draw_thick_line(rgba, hmap, (body_cx - 34, cloak_bot - 22), (body_cx - 22, cloak_top + 28), 2.2, GOLD_DARK, 0.75)
    _draw_thick_line(rgba, hmap, (body_cx + 34, cloak_bot - 22), (body_cx + 22, cloak_top + 28), 2.2, GOLD_DARK, 0.75)

    # 2. Scorched cowl & jagged shoulder mantle
    _draw_ellipse(rgba, hmap, body_cx - 34, chest_y - 10, 20, 12, MANTLE_MID, 0.95)
    _draw_ellipse(rgba, hmap, body_cx + 34, chest_y - 10, 20, 12, MANTLE_MID, 0.95)
    _draw_thick_line(rgba, hmap, (body_cx - 48, chest_y - 14), (body_cx + 48, chest_y - 14), 4.0, GOLD_MAIN, 0.95)

    # 3. Exposed Ribcage + Captured Beat 7 Storm-Core inside sternum
    for r_i in range(4):
        ry = chest_y + r_i * 9.0
        _draw_thick_line(rgba, hmap, (body_cx - 18, ry), (body_cx - 5, ry + 3.0), 2.5, SKULL_BASE, 0.9)
        _draw_thick_line(rgba, hmap, (body_cx + 18, ry), (body_cx + 5, ry + 3.0), 2.5, SKULL_BASE, 0.9)

    _draw_ellipse(rgba, hmap, body_cx, chest_y + 12, 11.0 * min(1.3, core_flare), 13.0 * min(1.3, core_flare), CRIMSON, 0.8)
    _draw_ellipse(rgba, hmap, body_cx, chest_y + 12, 7.0 * min(1.2, core_flare), 8.5 * min(1.2, core_flare), AMBER_CORE, 1.0)
    _draw_ellipse(rgba, hmap, body_cx, chest_y + 12, 3.5, 4.5, GOLD_BRIGHT, 1.0)
    _draw_thick_line(rgba, hmap, (body_cx - 10, chest_y + 6), (body_cx - 2, chest_y + 18), 1.3, CYAN_FILAMENT, 1.0)
    _draw_thick_line(rgba, hmap, (body_cx + 10, chest_y + 8), (body_cx + 3, chest_y + 17), 1.3, CYAN_FILAMENT, 1.0)

    # 4. Pale Cracked Death Skull & Glowing Eye Sockets
    _draw_ellipse(rgba, hmap, body_cx, head_y, 17, 19, SKULL_BASE, 1.0)
    _draw_ellipse(rgba, hmap, body_cx + 2, head_y + 14, 11, 8, SKULL_SHADE, 0.85)
    _draw_ellipse(rgba, hmap, body_cx - 6, head_y + 2, 4.0, 4.5, INK, 0.2)
    _draw_ellipse(rgba, hmap, body_cx + 7, head_y + 2, 4.0, 4.5, INK, 0.2)
    _draw_ellipse(rgba, hmap, body_cx - 6, head_y + 2, 2.2, 2.5, GOLD_BRIGHT, 1.0)
    _draw_ellipse(rgba, hmap, body_cx + 7, head_y + 2, 2.2, 2.5, GOLD_BRIGHT, 1.0)

    # 5. 5 Asymmetrical Levitating Obsidian-Gold Storm Crown Prongs
    crown_specs = [
        (-22, -20, 22, -38),
        (-11, -24, -15, -48),
        (0, -26, 2, -55),
        (11, -24, 16, -46),
        (22, -20, 28, -35),
    ]
    for idx_p, (bx, by, tx, ty) in enumerate(crown_specs):
        hover_p = 2.0 * math.sin(t * math.pi * 2.0 + idx_p * 1.1)
        p0 = (body_cx + bx, head_y + by + hover_p)
        p1 = (body_cx + tx, head_y + ty + hover_p)
        _draw_thick_line(rgba, hmap, p0, p1, 3.0, MANTLE_DARK, 0.95)
        _draw_thick_line(rgba, hmap, (p0[0], p0[1] - 2), p1, 1.6, GOLD_MAIN, 1.0)
        _draw_ellipse(rgba, hmap, p1[0], p1[1], 2.2, 2.2, GOLD_BRIGHT if idx_p % 2 == 0 else CYAN_FILAMENT, 1.0)

    # 6. Elongated Skeletal Arms & Voltaic Eclipse Scythe
    hand_l = (body_cx - 32 - arm_spread * 0.6, chest_y + 26 - arm_spread * 0.4)
    hand_r = (body_cx + 36 + arm_spread, chest_y + 18 - arm_spread * 0.5)
    _draw_thick_line(rgba, hmap, (body_cx - 28, chest_y - 4), hand_l, 3.2, SKULL_SHADE, 0.9)
    _draw_thick_line(rgba, hmap, (body_cx + 28, chest_y - 4), hand_r, 3.2, SKULL_BASE, 0.9)

    # Voltaic Scythe shaft & curved crescent blade
    ux, uy = math.cos(scythe_angle), math.sin(scythe_angle)
    shaft_a = (hand_r[0] - ux * 54.0, hand_r[1] - uy * 54.0)
    shaft_b = (hand_r[0] + ux * 68.0, hand_r[1] + uy * 68.0)
    _draw_thick_line(rgba, hmap, shaft_a, shaft_b, 2.8, GOLD_DARK, 0.95)
    _draw_thick_line(rgba, hmap, hand_r, shaft_b, 2.0, GOLD_MAIN, 1.0)

    # Curved crescent blade extending from shaft tip
    px, py = -uy, ux
    prev_pt = shaft_b
    for b_i in range(1, 7):
        bt = b_i / 6.0
        bx = shaft_b[0] + px * (46.0 * bt) - ux * (28.0 * (bt ** 1.6))
        by = shaft_b[1] + py * (46.0 * bt) - uy * (28.0 * (bt ** 1.6))
        b_rad = 6.2 * (1.0 - 0.68 * bt)
        _draw_thick_line(rgba, hmap, prev_pt, (bx, by), b_rad, CRIMSON if bt < 0.6 else CRIMSON_HOT, 0.95)
        _draw_thick_line(rgba, hmap, prev_pt, (bx, by), max(1.3, b_rad * 0.45), PLASMA_EDGE, 1.0)
        prev_pt = (bx, by)

    # Apply progressive upward dissolve cutout for True Defeat frames
    if dissolve_cut > 0.01:
        cut_row = int(fh * (1.0 - dissolve_cut * 0.92))
        rgba[cut_row:, :, :] = 0
        hmap[cut_row:, :] = 0.0

    # Ensure every frame has at least visible pixels (never 0-alpha blank)
    if np.count_nonzero(rgba[:, :, 3]) < 16:
        _draw_ellipse(rgba, hmap, cx, fh * 0.5, 6, 6, GOLD_BRIGHT, 1.0)

    _apply_ink_outline(rgba, hmap)
    normals = _heightmap_to_normal(rgba, hmap)
    return rgba, normals


def build_sheet(fw: int, fh: int, cols: int, rows: int, pose: str) -> tuple[Image.Image, Image.Image]:
    total = cols * rows
    sheet_rgba = np.zeros((fh * rows, fw * cols, 4), dtype=np.uint8)
    sheet_norm = np.zeros((fh * rows, fw * cols, 4), dtype=np.uint8)
    sheet_norm[:, :, 0] = 128
    sheet_norm[:, :, 1] = 128
    sheet_norm[:, :, 2] = 255
    sheet_norm[:, :, 3] = 0

    for idx in range(total):
        r = idx // cols
        c = idx % cols
        fr, fn = render_boss_frame(fw, fh, pose, idx, total)
        y0, y1 = r * fh, (r + 1) * fh
        x0, x1 = c * fw, (c + 1) * fw
        sheet_rgba[y0:y1, x0:x1] = fr
        sheet_norm[y0:y1, x0:x1] = fn

    return Image.fromarray(sheet_rgba, mode="RGBA"), Image.fromarray(sheet_norm, mode="RGBA")


def build_shards_sheet() -> tuple[Image.Image, Image.Image]:
    fw, fh, cols, rows = 32, 48, 6, 1
    rgba = np.zeros((fh, fw * cols, 4), dtype=np.uint8)
    hmap = np.zeros((fh, fw * cols), dtype=np.float32)

    for i in range(cols):
        cx = i * fw + fw * 0.5
        cy = fh * 0.5 + math.sin(i * math.pi / 3.0) * 3.0
        # Index-coded grayscale values mapped via Pal_BossDeathP2_LUT.png (0.15, 0.45, 0.85)
        for y in range(6, fh - 6):
            t = abs(y - cy) / 18.0
            half_w = max(1.0, 9.0 * (1.0 - t))
            for x in range(int(cx - half_w), int(cx + half_w) + 1):
                if abs(x - cx) <= 2:
                    rgba[y, x] = (230, 230, 230, 255)
                    hmap[y, x] = 1.0
                elif abs(x - cx) <= 5:
                    rgba[y, x] = (140, 140, 140, 255)
                    hmap[y, x] = 0.7
                else:
                    rgba[y, x] = (50, 50, 50, 255)
                    hmap[y, x] = 0.4
    _apply_ink_outline(rgba, hmap)
    norms = _heightmap_to_normal(rgba, hmap)
    return Image.fromarray(rgba, mode="RGBA"), Image.fromarray(norms, mode="RGBA")


def build_vfx_slashes() -> Image.Image:
    fw, fh, cols, rows = 256, 160, 6, 2
    rgba = np.zeros((fh * rows, fw * cols, 4), dtype=np.uint8)
    hmap = np.zeros((fh * rows, fw * cols), dtype=np.float32)
    for idx in range(cols * rows):
        r, c = idx // cols, idx % cols
        ox, oy = c * fw + fw * 0.5, r * fh + fh * 0.5
        t = idx / 11.0
        for s in range(18):
            st = s / 17.0
            ang = -1.1 + st * 2.2
            rx = ox + math.cos(ang) * (88.0 + 18.0 * t)
            ry = oy + math.sin(ang) * (54.0 + 10.0 * t)
            col = CRIMSON_HOT if st < 0.5 else PLASMA_EDGE
            _draw_ellipse(rgba, hmap, rx, ry, 10.0 * (1.0 - 0.5 * st), 5.0, col, 1.0)
    return Image.fromarray(rgba, mode="RGBA")


def build_vfx_telegraphs() -> Image.Image:
    fw, fh, cols, rows = 128, 128, 4, 2
    rgba = np.zeros((fh * rows, fw * cols, 4), dtype=np.uint8)
    hmap = np.zeros((fh * rows, fw * cols), dtype=np.float32)
    for idx in range(cols * rows):
        r, c = idx // cols, idx % cols
        x0, y0 = c * fw, r * fh
        if idx < 4:
            # Dashed pillar rails + zenith chevrons
            for seg in range(0, 112, 16):
                _draw_thick_line(rgba, hmap, (x0 + 26, y0 + 8 + seg), (x0 + 26, y0 + 16 + seg), 2.5, GOLD_BRIGHT, 1.0)
                _draw_thick_line(rgba, hmap, (x0 + 102, y0 + 8 + seg), (x0 + 102, y0 + 16 + seg), 2.5, GOLD_BRIGHT, 1.0)
            _draw_thick_line(rgba, hmap, (x0 + 42, y0 + 22), (x0 + 64, y0 + 44), 3.0, CRIMSON_HOT, 1.0)
            _draw_thick_line(rgba, hmap, (x0 + 86, y0 + 22), (x0 + 64, y0 + 44), 3.0, CRIMSON_HOT, 1.0)
        else:
            # Hatched danger ring vs hollow dashed safe ring
            cx, cy = x0 + 64, y0 + 64
            for a_i in range(48):
                ang = (a_i / 48.0) * math.pi * 2.0
                if idx % 2 == 1 and (a_i % 4 >= 2):
                    continue
                px = cx + math.cos(ang) * 48.0
                py = cy + math.sin(ang) * 48.0
                _draw_ellipse(rgba, hmap, px, py, 3.0, 3.0, CRIMSON_HOT if idx % 2 == 0 else CYAN_FILAMENT, 1.0)
    return Image.fromarray(rgba, mode="RGBA")


def build_vfx_judgement() -> Image.Image:
    fw, fh, cols, rows = 256, 256, 6, 2
    rgba = np.zeros((fh * rows, fw * cols, 4), dtype=np.uint8)
    hmap = np.zeros((fh * rows, fw * cols), dtype=np.float32)
    for idx in range(cols * rows):
        r, c = idx // cols, idx % cols
        cx, cy = c * fw + 128.0, r * fh + 128.0
        phase = (idx / float(cols * rows)) * math.pi * 2.0

        # Fixed-footprint outer eclipse containment ring keeps cell bbox and pivot invariant.
        outer_r = 108.0
        for a_i in range(72):
            ang = (a_i / 72.0) * math.pi * 2.0
            ox = cx + math.cos(ang) * outer_r
            oy = cy + math.sin(ang) * outer_r
            _draw_ellipse(rgba, hmap, ox, oy, 2.5, 2.5, GOLD_DARK if a_i % 3 == 0 else MANTLE_INNER, 0.6)
        for q_i in range(4):
            q_ang = (q_i * 0.5) * math.pi + phase * 0.25
            qx = cx + math.cos(q_ang) * (outer_r - 2.0)
            qy = cy + math.sin(q_ang) * (outer_r - 2.0)
            _draw_ellipse(rgba, hmap, qx, qy, 4.5, 4.5, PLASMA_EDGE, 0.9)

        # Twin pulsing mid/inner corona rings maintain consistent color balance in top/mid/bottom bands.
        mid_r = 68.0 + math.sin(phase) * 4.0
        for a_i in range(56):
            ang = (a_i / 56.0) * math.pi * 2.0 + phase * 0.5
            px = cx + math.cos(ang) * mid_r
            py = cy + math.sin(ang) * mid_r
            _draw_ellipse(rgba, hmap, px, py, 6.0, 6.0, CRIMSON_HOT, 0.95)

        inner_r = 40.0 + math.cos(phase) * 3.0
        for a_i in range(36):
            ang = (a_i / 36.0) * math.pi * 2.0 - phase * 0.5
            px = cx + math.cos(ang) * inner_r
            py = cy + math.sin(ang) * inner_r
            _draw_ellipse(rgba, hmap, px, py, 5.0, 5.0, AMBER_CORE, 0.95)

        # 8 rotating eclipse judgement spokes spanning inner core to outer corona.
        for sp_i in range(8):
            sp_ang = (sp_i / 8.0) * math.pi * 2.0 + phase * 0.5
            p_start = (cx + math.cos(sp_ang) * 22.0, cy + math.sin(sp_ang) * 22.0)
            p_mid = (cx + math.cos(sp_ang) * 58.0, cy + math.sin(sp_ang) * 58.0)
            p_end = (cx + math.cos(sp_ang) * 94.0, cy + math.sin(sp_ang) * 94.0)
            _draw_thick_line(rgba, hmap, p_start, p_mid, 3.0, PLASMA_EDGE, 0.95)
            _draw_thick_line(rgba, hmap, p_mid, p_end, 2.5, CRIMSON, 0.85)

        core_r = 18.0 + math.sin(phase * 2.0) * 1.8
        _draw_ellipse(rgba, hmap, cx, cy, core_r, core_r, GOLD_BRIGHT, 1.0)
    return Image.fromarray(rgba, mode="RGBA")


def build_lut() -> Image.Image:
    # 256 x 4 PaletteSwapLit2D LUT:
    # Row 0: Dormant Obsidian, Row 1: Awakening Ember, Row 2: Stage 2A Blood-Eclipse, Row 3: Stage 2B Overdrive
    lut = np.zeros((4, 256, 4), dtype=np.uint8)
    row_palettes = [
        ((28, 20, 32, 255), (158, 108, 36, 255), (115, 242, 255, 255)),
        ((44, 26, 42, 255), (246, 159, 0, 255), (255, 219, 89, 255)),
        ((88, 16, 24, 255), (209, 47, 63, 255), (217, 167, 74, 255)),
        ((142, 62, 54, 255), (242, 71, 71, 255), (255, 204, 122, 255)),
    ]
    for r, (c0, c1, c2) in enumerate(row_palettes):
        for x in range(256):
            if x < 96:
                lut[r, x] = c0
            elif x < 192:
                lut[r, x] = c1
            else:
                lut[r, x] = c2
    return Image.fromarray(lut, mode="RGBA")


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    specs = [
        ("spr_bossdeath_p2_idle_01", 176, 312, 8, 1, "idle"),
        ("spr_bossdeath_p2_move_01", 176, 312, 9, 2, "move"),
        ("spr_bossdeath_p2_awaken_01", 176, 312, 8, 2, "awaken"),
        ("spr_bossdeath_p2_dive_01", 240, 312, 7, 2, "dive"),
        ("spr_bossdeath_p2_spire_01", 176, 312, 7, 2, "spire"),
        ("spr_bossdeath_p2_blinkreap_01", 264, 312, 8, 2, "blinkreap"),
        ("spr_bossdeath_p2_crossrend_01", 208, 312, 7, 2, "crossrend"),
        ("spr_bossdeath_p2_lance_01", 240, 312, 6, 2, "lance"),
        ("spr_bossdeath_p2_ult_overdrive_01", 208, 312, 8, 2, "ult"),
        ("spr_bossdeath_p2_stun_defeat_01", 176, 312, 9, 2, "stun_defeat"),
    ]

    for stem, fw, fh, cols, rows, pose in specs:
        img, norm = build_sheet(fw, fh, cols, rows, pose)
        img.save(OUT_DIR / f"{stem}.png", format="PNG", optimize=True)
        norm.save(OUT_DIR / f"{stem}_normal.png", format="PNG", optimize=True)

    shards, shards_n = build_shards_sheet()
    shards.save(OUT_DIR / "spr_bossdeath_p2_shards_01.png", format="PNG", optimize=True)
    shards_n.save(OUT_DIR / "spr_bossdeath_p2_shards_01_normal.png", format="PNG", optimize=True)

    build_vfx_slashes().save(OUT_DIR / "vfx_bossdeath_p2_slashes_01.png", format="PNG", optimize=True)
    build_vfx_telegraphs().save(OUT_DIR / "vfx_bossdeath_p2_telegraphs_01.png", format="PNG", optimize=True)
    build_vfx_judgement().save(OUT_DIR / "vfx_bossdeath_p2_judgement_01.png", format="PNG", optimize=True)
    build_lut().save(OUT_DIR / "Pal_BossDeathP2_LUT.png", format="PNG", optimize=True)

    pngs = sorted(OUT_DIR.glob("*.png"))
    print(f"Generated {len(pngs)} Phase 2 sprite/normal/VFX/LUT PNGs in {OUT_DIR}")


if __name__ == "__main__":
    main()
