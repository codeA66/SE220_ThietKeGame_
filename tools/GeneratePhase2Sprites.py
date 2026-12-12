"""Generate the bespoke Boss Death Phase 2 ("Storm-Crowned Eclipse Reaper") sprite,
paired tangent-space normal map (_normal.png), VFX sprite sheet, and PaletteSwap LUT pack.

Strict Phase 1 Adele lineage:
- 32 PPU crisp 1px #0D0A0E ink outline
- Hovering hunched reaper silhouette with cracked Death skull, angry glowing sockets,
  asymmetrical diagonal jagged cloak tatters, skeletal arms/claws,
  curved crescent scythe (straightened lance in P2_05) strictly inside cell margins,
  5 outward-fanning obsidian-gold Storm Crown prongs & exposed ribcage Storm-Core.
- Exact sheet dimensions & grids matching design/art/boss-death-phase2-lookdev-vfx-anim.md Section 6.1.
"""

from __future__ import annotations

import math
from pathlib import Path
import numpy as np
from PIL import Image

OUT_DIR = Path(__file__).resolve().parents[1] / "Assets/_Project/Art/Characters/Bosses/Death/Phase2"

# Canonical Style-Bible & Look-Dev Palette (RGBA)
INK = (13, 10, 14, 255)              # #0D0A0E crisp 1px outline
MANTLE_DARK = (28, 20, 32, 255)      # #1C1420 outer obsidian cloak
MANTLE_MID = (44, 26, 42, 255)       # #2C1A2A mid cloak fold
MANTLE_INNER = (88, 16, 24, 255)     # #581018 inner crimson lining
SKULL_BASE = (232, 223, 209, 255)    # #E8DFD1 pale cracked skull / ribs
SKULL_SHADE = (164, 152, 146, 255)   # #A49892 bone shadow
GOLD_DARK = (158, 108, 36, 255)      # #9E6C24 aged bronze-gold
GOLD_MAIN = (217, 167, 74, 255)      # #D9A74A primary molten gold
GOLD_BRIGHT = (255, 219, 89, 255)    # #FFDB59 crown/core flare
CRIMSON = (209, 47, 63, 255)         # #D12F3F blood-eclipse crimson
CRIMSON_HOT = (242, 71, 71, 255)     # #F24747 overdrive plasma
AMBER_CORE = (246, 159, 0, 255)      # #F69F00 Storm-Core inner
PLASMA_EDGE = (255, 204, 122, 255)   # #FFCC7A scythe plasma edge
CYAN_FILAMENT = (115, 242, 255, 255) # #73F2FF Beat 7 residual lightning cyan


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


def _draw_poly(rgba: np.ndarray, hmap: np.ndarray, pts: list[tuple[float, float]], color, height_val: float):
    if len(pts) < 3:
        return
    h, w, _ = rgba.shape
    xs = [float(p[0]) for p in pts]
    ys = [float(p[1]) for p in pts]
    min_x = max(0, int(math.floor(min(xs))))
    max_x = min(w - 1, int(math.ceil(max(xs))))
    min_y = max(0, int(math.floor(min(ys))))
    max_y = min(h - 1, int(math.ceil(max(ys))))
    if max_x < min_x or max_y < min_y:
        return

    yy, xx = np.mgrid[min_y:max_y + 1, min_x:max_x + 1]
    inside = np.zeros_like(xx, dtype=bool)
    n_pts = len(pts)
    for i in range(n_pts):
        x1, y1 = xs[i], ys[i]
        x2, y2 = xs[(i + 1) % n_pts], ys[(i + 1) % n_pts]
        cond = ((y1 > yy) != (y2 > yy)) & (xx < (x2 - x1) * (yy - y1) / ((y2 - y1) + 1e-6) + x1)
        inside ^= cond

    if not np.any(inside):
        return

    cx = sum(xs) / n_pts
    cy = sum(ys) / n_pts
    rx = max(1.0, (max(xs) - min(xs)) * 0.5)
    ry = max(1.0, (max(ys) - min(ys)) * 0.5)
    nx = (xx - cx) / rx
    ny = (yy - cy) / ry
    planar = np.clip(1.0 - 0.35 * (nx * nx + ny * ny), 0.35, 1.0) * height_val
    sub_rgba = rgba[min_y:max_y + 1, min_x:max_x + 1]
    sub_h = hmap[min_y:max_y + 1, min_x:max_x + 1]
    sub_rgba[inside] = color
    sub_h[inside] = np.maximum(sub_h[inside], planar[inside])


def _draw_tapered_arc(
    rgba: np.ndarray,
    hmap: np.ndarray,
    cx: float,
    cy: float,
    rx: float,
    ry: float,
    ang0: float,
    ang1: float,
    w0: float,
    w1: float,
    color,
    height_val: float,
    steps: int = 36,
):
    pts_outer = []
    pts_inner = []
    for i in range(steps + 1):
        t = i / float(steps)
        ang = ang0 + (ang1 - ang0) * t
        width = w0 + (w1 - w0) * t
        ca, sa = math.cos(ang), math.sin(ang)
        px = cx + ca * rx
        py = cy + sa * ry
        pts_outer.append((px + ca * width * 0.5, py + sa * width * 0.5))
        pts_inner.append((px - ca * width * 0.5, py - sa * width * 0.5))
    poly = pts_outer + list(reversed(pts_inner))
    _draw_poly(rgba, hmap, poly, color, height_val)


def _apply_ink_outline(rgba: np.ndarray) -> None:
    alpha = rgba[:, :, 3] > 0
    padded = np.pad(alpha, 1, mode="constant", constant_values=False)
    dilated = padded[:-2, 1:-1] | padded[2:, 1:-1] | padded[1:-1, :-2] | padded[1:-1, 2:]
    outline = dilated & (~alpha)
    rgba[outline] = INK


def _heightmap_to_normal(rgba: np.ndarray, hmap: np.ndarray, strength: float = 2.6) -> np.ndarray:
    h, w, _ = rgba.shape
    alpha = rgba[:, :, 3] > 0
    is_ink = (rgba[:, :, 0] == INK[0]) & (rgba[:, :, 1] == INK[1]) & (rgba[:, :, 2] == INK[2]) & alpha
    interior = alpha & (~is_ink)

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
    out[:, :, 0] = np.where(interior, np.clip((nx * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8), 128)
    out[:, :, 1] = np.where(interior, np.clip((ny * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8), 128)
    out[:, :, 2] = np.where(interior, np.clip((nz * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8), 255)
    out[:, :, 3] = np.where(alpha, 255, 0).astype(np.uint8)
    return out


def _clamp_pt(pt: tuple[float, float], fw: int, fh: int, pad_x: float = 10.0, pad_y: float = 12.0) -> tuple[float, float]:
    return (
        max(pad_x, min(float(fw) - pad_x, float(pt[0]))),
        max(pad_y, min(float(fh) - pad_y, float(pt[1]))),
    )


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
    hover_floor = fh - 28.0

    # Pose-specific kinematics kept inside strict pivot/scale tolerances while keeping silhouettes distinct
    lean_x = 0.0
    lift_y = bob * 0.30
    cloak_trail = -10.0
    scythe_angle = -1.32 + 0.08 * math.sin(t * math.pi * 2.0)
    arm_spread = 0.0
    dissolve_t = 0.0
    core_flare = 1.0
    crown_flare = 1.0
    crown_only = False
    is_lance = False

    if pose == "move":
        if frame_idx < 8:
            lean_x = 4.5
            cloak_trail = -16.0 - 4.0 * math.sin(frame_idx * 0.8)
            scythe_angle = -1.36 + 0.12 * math.sin(frame_idx * 0.8)
        elif frame_idx < 14:
            lean_x = -4.5
            cloak_trail = 10.0
            scythe_angle = -0.65
        else:
            flip_s = math.cos((frame_idx - 14) / 3.0 * math.pi)
            lean_x = 3.5 * flip_s
            cloak_trail = -6.0 * flip_s
            scythe_angle = -1.05 + 0.55 * flip_s
    elif pose == "awaken":
        # Progressive beat ascent within tight pivot envelope: hunched -> arching -> full crown ignition
        if frame_idx < 4:
            lift_y = 6.0
            core_flare = 0.55 + 0.1 * frame_idx
            crown_flare = 0.82
            arm_spread = -4.0
            scythe_angle = 0.35
        elif frame_idx < 10:
            p = (frame_idx - 4) / 6.0
            lift_y = 6.0 * (1.0 - p) - 4.0 * p
            core_flare = 0.85 + 0.45 * p
            crown_flare = 0.90 + 0.15 * p
            arm_spread = 14.0 * p
            scythe_angle = 0.35 - 1.65 * p
        else:
            p = (frame_idx - 10) / 5.0
            lift_y = -4.0 + bob * 0.2
            core_flare = 1.50
            crown_flare = 1.12 + 0.08 * math.sin(p * math.pi)
            arm_spread = 22.0
            scythe_angle = -1.30
    elif pose == "dive":
        if frame_idx < 5:
            lift_y = -6.0
            lean_x = -1.5
            scythe_angle = -1.75
            arm_spread = 14.0
        elif frame_idx < 10:
            lift_y = -4.0 + (frame_idx - 5) * 1.8
            lean_x = 2.0
            scythe_angle = 1.35
            arm_spread = 8.0
        else:
            lift_y = 3.0 - (frame_idx - 10) * 1.0
            lean_x = 1.0
            scythe_angle = 0.35
            arm_spread = 18.0
    elif pose == "spire":
        if frame_idx < 7:
            lift_y = -4.0
            arm_spread = 16.0
            scythe_angle = -1.60 + 0.08 * frame_idx
            core_flare = 1.40
        else:
            lift_y = 2.0 - (frame_idx - 7) * 0.6
            arm_spread = 10.0
            scythe_angle = 1.10
            core_flare = 1.25
    elif pose == "blinkreap":
        if frame_idx < 5:
            lean_x = -1.5
            lift_y = 3.0
            scythe_angle = -1.15
            cloak_trail = -12.0
        elif frame_idx < 11:
            p = (frame_idx - 5) / 5.0
            lean_x = -1.0 + 3.0 * p
            scythe_angle = -1.15 + 1.85 * p
            arm_spread = 16.0
            cloak_trail = -10.0
        else:
            lean_x = 2.0
            scythe_angle = 0.45
            arm_spread = 12.0
    elif pose == "crossrend":
        arm_spread = 20.0
        scythe_angle = -1.35 + 1.85 * t
        core_flare = 1.35
        cloak_trail = -14.0
    elif pose == "lance":
        is_lance = True
        if frame_idx < 4:
            lean_x = -1.5
            scythe_angle = -0.10
            cloak_trail = -12.0
        elif frame_idx < 10:
            lean_x = 2.0
            scythe_angle = 0.04
            cloak_trail = -12.0
        else:
            lean_x = 1.0
            scythe_angle = 0.20
    elif pose == "ult":
        if frame_idx < 10:
            lift_y = -4.0 + 1.5 * math.sin(t * math.pi * 4.0)
            arm_spread = 20.0
            core_flare = 1.55
            crown_flare = 1.12
            scythe_angle = -1.65
        else:
            lift_y = -5.0
            arm_spread = 26.0
            core_flare = 1.75
            crown_flare = 1.18
            scythe_angle = -1.28
    elif pose == "stun_defeat":
        if frame_idx < 6:
            lean_x = -10.0 + 4.0 * math.sin(frame_idx * 2.1)
            lift_y = 8.0
            scythe_angle = 0.65
            crown_flare = 0.65
        elif frame_idx < 14:
            dissolve_t = (frame_idx - 5) / 8.5
            lift_y = -14.0 * dissolve_t
            arm_spread = 14.0 * dissolve_t
            scythe_angle = -1.20
        else:
            crown_only = True

    if crown_only:
        # Falling / cracking Storm-Crown with dark obsidian crown collar rim (frames 14..17)
        drop_t = (frame_idx - 14) / 3.0
        cy_crown = 135.0 + 95.0 * drop_t
        base_half = 24.0 + drop_t * 6.0
        _draw_poly(
            rgba, hmap,
            [(cx - base_half, cy_crown - 4), (cx + base_half, cy_crown - 4),
             (cx + base_half - 4, cy_crown + 7), (cx - base_half + 4, cy_crown + 7)],
            MANTLE_DARK, 0.9,
        )
        _draw_thick_line(rgba, hmap, (cx - base_half + 2, cy_crown + 2), (cx + base_half - 2, cy_crown + 2), 2.0, GOLD_DARK, 0.95)
        prong_specs = [(-19, -24, -27), (-9, -30, -14), (0, -37, 2), (10, -29, 15), (19, -22, 26)]
        for p_idx, (px_b, py_len, tx_off) in enumerate(prong_specs):
            split = (p_idx - 2) * drop_t * 11.0
            p0 = (cx + px_b + split, cy_crown - 3.0)
            p1 = (cx + tx_off + split, cy_crown + py_len + drop_t * 8.0)
            _draw_poly(rgba, hmap, [(p0[0] - 3, p0[1]), (p0[0] + 3, p0[1]), p1], MANTLE_DARK, 0.95)
            _draw_thick_line(rgba, hmap, p0, p1, 1.5, GOLD_MAIN if drop_t < 0.8 else GOLD_BRIGHT, 1.0)
        _apply_ink_outline(rgba)
        return rgba, _heightmap_to_normal(rgba, hmap)

    body_cx = cx + lean_x
    head_y = 84.0 + lift_y
    chest_y = 124.0 + lift_y
    cloak_top = chest_y - 12.0
    # Anchor cloak bottom tip cleanly at hover_floor +/- 1.5px when not dissolving
    cloak_bot = hover_floor - 4.0 + (lift_y * 0.25 if dissolve_t > 0.01 else 0.0)

    # 1. Hovering Asymmetrical Tattered Obsidian Reaper Cloak (Phase 1 Adele jagged flares)
    tatter_pts = [
        (body_cx - 24, cloak_top),
        (body_cx + 24, cloak_top),
        (body_cx + 38 + cloak_trail * 0.15, chest_y + 42),
        (body_cx + 46 + cloak_trail * 0.20, cloak_bot - 16),
        (body_cx + 29 + cloak_trail * 0.15, cloak_bot - 2),
        (body_cx + 16 + cloak_trail * 0.12, cloak_bot - 24),
        (body_cx + 4 + cloak_trail * 0.10, cloak_bot + 2),
        (body_cx - 10 + cloak_trail * 0.18, cloak_bot - 22),
        (body_cx - 28 + cloak_trail * 0.25, cloak_bot + 4),
        (body_cx - 46 + cloak_trail * 0.28, cloak_bot - 18),
        (body_cx - 38 + cloak_trail * 0.20, chest_y + 38),
    ]
    _draw_poly(rgba, hmap, tatter_pts, MANTLE_DARK, 0.88)

    inner_pts = [
        (body_cx - 15, cloak_top + 10),
        (body_cx + 15, cloak_top + 10),
        (body_cx + 24 + cloak_trail * 0.25, cloak_bot - 24),
        (body_cx + 8 + cloak_trail * 0.2, cloak_bot - 8),
        (body_cx - 12 + cloak_trail * 0.35, cloak_bot - 26),
        (body_cx - 26 + cloak_trail * 0.4, cloak_bot - 12),
    ]
    _draw_poly(rgba, hmap, inner_pts, MANTLE_INNER, 0.55)

    # Diagonal gold filigree cloak accents + ragged cowl pauldrons (no horizontal bar)
    _draw_thick_line(rgba, hmap, (body_cx - 20, chest_y + 18), (body_cx - 36 + cloak_trail * 0.5, cloak_bot - 18), 1.8, GOLD_DARK, 0.75)
    _draw_thick_line(rgba, hmap, (body_cx + 20, chest_y + 18), (body_cx + 34 + cloak_trail * 0.3, cloak_bot - 20), 1.8, GOLD_DARK, 0.75)

    _draw_poly(rgba, hmap, [(body_cx - 14, head_y + 16), (body_cx - 40, chest_y - 2), (body_cx - 34, chest_y + 16), (body_cx - 12, chest_y + 6)], MANTLE_MID, 0.95)
    _draw_poly(rgba, hmap, [(body_cx + 14, head_y + 16), (body_cx + 40, chest_y - 2), (body_cx + 34, chest_y + 16), (body_cx + 12, chest_y + 6)], MANTLE_MID, 0.95)
    _draw_thick_line(rgba, hmap, (body_cx - 16, head_y + 16), (body_cx - 39, chest_y), 1.8, GOLD_DARK, 0.9)
    _draw_thick_line(rgba, hmap, (body_cx + 16, head_y + 16), (body_cx + 39, chest_y), 1.8, GOLD_DARK, 0.9)

    # 2. Exposed Ribcage + Captured Beat 7 Storm-Core inside sternum
    _draw_ellipse(rgba, hmap, body_cx, chest_y + 18, 12.0 * min(1.3, core_flare), 14.0 * min(1.3, core_flare), CRIMSON, 0.75)
    _draw_ellipse(rgba, hmap, body_cx, chest_y + 18, 7.5 * min(1.2, core_flare), 9.0 * min(1.2, core_flare), AMBER_CORE, 0.95)
    _draw_ellipse(rgba, hmap, body_cx, chest_y + 18, 3.8, 4.8, GOLD_BRIGHT, 1.0)
    # Fine Beat 7 cyan lightning filaments behind ribs
    _draw_thick_line(rgba, hmap, (body_cx - 9, chest_y + 9), (body_cx - 2, chest_y + 16), 1.1, CYAN_FILAMENT, 1.0)
    _draw_thick_line(rgba, hmap, (body_cx + 9, chest_y + 11), (body_cx + 3, chest_y + 18), 1.1, CYAN_FILAMENT, 1.0)
    _draw_thick_line(rgba, hmap, (body_cx - 2, chest_y + 16), (body_cx + 3, chest_y + 26), 1.0, CYAN_FILAMENT, 1.0)

    for r_i in range(4):
        ry = chest_y + 4.0 + r_i * 8.0
        _draw_thick_line(rgba, hmap, (body_cx - 19, ry - 2), (body_cx - 6, ry + 2.5), 2.2, SKULL_BASE, 0.92)
        _draw_thick_line(rgba, hmap, (body_cx + 19, ry - 2), (body_cx + 6, ry + 2.5), 2.2, SKULL_BASE, 0.92)
    _draw_thick_line(rgba, hmap, (body_cx, chest_y + 2), (body_cx, chest_y + 32), 2.0, SKULL_SHADE, 0.85)

    # 3. Sculpted Pale Cracked Death Skull & Angular Jaw + Fierce Glowing Sockets
    skull_poly = [
        (body_cx - 14, head_y - 16),
        (body_cx, head_y - 21),
        (body_cx + 15, head_y - 15),
        (body_cx + 17, head_y + 1),
        (body_cx + 11, head_y + 13),
        (body_cx + 5, head_y + 20),
        (body_cx - 5, head_y + 20),
        (body_cx - 11, head_y + 12),
        (body_cx - 16, head_y + 1),
    ]
    _draw_poly(rgba, hmap, skull_poly, SKULL_BASE, 1.0)
    # Shadowed right temple & cheek plane + crack line (replaces old jaw oval)
    cheek_poly = [
        (body_cx + 3, head_y - 18),
        (body_cx + 15, head_y - 14),
        (body_cx + 17, head_y + 1),
        (body_cx + 6, head_y + 18),
        (body_cx + 2, head_y + 5),
    ]
    _draw_poly(rgba, hmap, cheek_poly, SKULL_SHADE, 0.88)
    _draw_thick_line(rgba, hmap, (body_cx - 6, head_y - 16), (body_cx - 3, head_y - 6), 1.0, INK, 0.4)
    # Slanted angry eye sockets + fierce molten glow
    _draw_poly(rgba, hmap, [(body_cx - 12, head_y - 2), (body_cx - 3, head_y + 1), (body_cx - 4, head_y + 6), (body_cx - 11, head_y + 4)], INK, 0.2)
    _draw_poly(rgba, hmap, [(body_cx + 12, head_y - 2), (body_cx + 3, head_y + 1), (body_cx + 4, head_y + 6), (body_cx + 11, head_y + 4)], INK, 0.2)
    _draw_thick_line(rgba, hmap, (body_cx - 10, head_y + 1), (body_cx - 4, head_y + 3), 1.6, GOLD_BRIGHT, 1.0)
    _draw_thick_line(rgba, hmap, (body_cx + 10, head_y + 1), (body_cx + 4, head_y + 3), 1.6, GOLD_BRIGHT, 1.0)

    # 4. 5 Asymmetrical Outward-Fanning Obsidian-Gold Storm Crown Prongs (Fixed Bug #B1!)
    crown_specs = [
        (-20, -21, -30, -37),
        (-10, -25, -16, -47),
        (0, -27, 2, -55),
        (10, -25, 17, -45),
        (20, -21, 30, -34),
    ]
    prong_tips = []
    for idx_p, (bx, by, tx, ty) in enumerate(crown_specs):
        hover_p = 2.0 * math.sin(t * math.pi * 2.0 + idx_p * 1.1)
        scale_c = min(1.25, max(0.7, crown_flare))
        p0 = (body_cx + bx, head_y + by + hover_p)
        p1 = (body_cx + tx * scale_c, head_y + ty * scale_c + hover_p)
        _draw_poly(rgba, hmap, [(p0[0] - 3.0, p0[1]), (p0[0] + 3.0, p0[1]), p1], MANTLE_DARK, 0.95)
        _draw_thick_line(rgba, hmap, p0, p1, 1.4, GOLD_MAIN, 1.0)
        _draw_ellipse(rgba, hmap, p1[0], p1[1], 1.8, 1.8, GOLD_BRIGHT if idx_p % 2 == 0 else CYAN_FILAMENT, 1.0)
        prong_tips.append(p1)
    for idx_p in range(len(prong_tips) - 1):
        if (idx_p + frame_idx) % 2 == 0:
            _draw_thick_line(rgba, hmap, prong_tips[idx_p], prong_tips[idx_p + 1], 0.9, CYAN_FILAMENT, 0.95)

    # 5. Articulated Skeletal Arms + 3-Claw Hands & Unclipped Scythe / Lance
    sh_l = (body_cx - 26, chest_y + 1)
    el_l = (body_cx - 34 - arm_spread * 0.4, chest_y + 18)
    hand_l = _clamp_pt((body_cx - 28 - arm_spread * 0.75, chest_y + 30 - arm_spread * 0.35), fw, fh, 18.0, 20.0)
    _draw_thick_line(rgba, hmap, sh_l, el_l, 2.8, SKULL_SHADE, 0.9)
    _draw_thick_line(rgba, hmap, el_l, hand_l, 2.4, SKULL_BASE, 0.95)
    for cl in (-5, 0, 5):
        _draw_thick_line(rgba, hmap, hand_l, (hand_l[0] - 5 + cl * 0.3, hand_l[1] + 6 + abs(cl) * 0.2), 1.1, SKULL_BASE, 0.9)

    sh_r = (body_cx + 26, chest_y + 1)
    el_r = (body_cx + 34 + arm_spread * 0.35, chest_y + 14)
    max_hand_x = fw - (64.0 if is_lance else 52.0)
    hand_r = (
        max(24.0, min(max_hand_x, body_cx + 26 + arm_spread * 0.5)),
        max(36.0, min(fh - 36.0, chest_y + 20 - arm_spread * 0.35)),
    )
    _draw_thick_line(rgba, hmap, sh_r, el_r, 2.8, SKULL_SHADE, 0.9)
    _draw_thick_line(rgba, hmap, el_r, hand_r, 2.5, SKULL_BASE, 0.95)

    # Compute scythe axis strictly bounded inside [14, fw-14] x [14, fh-14]
    ux, uy = math.cos(scythe_angle), math.sin(scythe_angle)
    half_len_fwd = 48.0 if fw <= 192 else 58.0
    half_len_back = 40.0 if fw <= 192 else 48.0

    # Shrink forward span proportionally if approaching frame edge or floor anchor plane
    margin = 16.0
    max_weapon_y = float(fh - 34) if dissolve_t <= 0.01 else float(fh - 14)
    if ux > 0.05:
        half_len_fwd = min(half_len_fwd, (fw - margin - hand_r[0]) / ux)
    elif ux < -0.05:
        half_len_fwd = min(half_len_fwd, (hand_r[0] - margin) / (-ux))
    if uy > 0.05:
        half_len_fwd = min(half_len_fwd, (max_weapon_y - hand_r[1]) / uy)
    elif uy < -0.05:
        half_len_fwd = min(half_len_fwd, (hand_r[1] - margin) / (-uy))
    half_len_fwd = max(24.0, half_len_fwd)

    # Counter-balance rear haft inside horizontal symmetry envelope to keep sprite bbox center steady
    if pose in ("lance", "blinkreap", "dive"):
        half_len_back = max(half_len_back, 56.0)

    def _clamp_weapon(pt: tuple[float, float]) -> tuple[float, float]:
        return (
            max(12.0, min(float(fw) - 12.0, float(pt[0]))),
            max(14.0, min(max_weapon_y, float(pt[1]))),
        )

    shaft_a = _clamp_weapon((hand_r[0] - ux * half_len_back, hand_r[1] - uy * half_len_back))
    shaft_b = _clamp_weapon((hand_r[0] + ux * half_len_fwd, hand_r[1] + uy * half_len_fwd))
    _draw_thick_line(rgba, hmap, shaft_a, shaft_b, 2.5, GOLD_DARK, 0.95)
    _draw_thick_line(rgba, hmap, hand_r, shaft_b, 1.8, GOLD_MAIN, 1.0)

    if is_lance:
        # Straightened Voltaic Lance Spear tip (P2_05 Skewer spec — zero curved hook)
        px, py = -uy, ux
        spear_tip = _clamp_weapon((shaft_b[0] + ux * 30.0, shaft_b[1] + uy * 30.0))
        spear_base_l = _clamp_weapon((shaft_b[0] - ux * 6.0 + px * 8.5, shaft_b[1] - uy * 6.0 + py * 8.5))
        spear_base_r = _clamp_weapon((shaft_b[0] - ux * 6.0 - px * 8.5, shaft_b[1] - uy * 6.0 - py * 8.5))
        _draw_poly(rgba, hmap, [spear_base_l, spear_tip, spear_base_r], CRIMSON_HOT, 0.98)
        _draw_thick_line(rgba, hmap, shaft_b, spear_tip, 2.2, PLASMA_EDGE, 1.0)
    else:
        # Sweeping Voltaic Crescent Blade clamped inward away from right/top walls & floor anchor
        px, py = -uy, ux
        blade_span = 26.0 if fw <= 192 else 36.0
        if uy < -0.5 and ux >= 0.0:
            sign_curve = 1.0
        else:
            sign_curve = 1.0 if (shaft_b[0] + px * blade_span) < (fw - 12.0) and (shaft_b[0] + px * blade_span) > 12.0 else -1.0
        prev_pt = shaft_b
        for b_i in range(1, 8):
            bt = b_i / 7.0
            bx = shaft_b[0] + px * sign_curve * (blade_span * bt) - ux * (20.0 * (bt ** 1.5))
            by = shaft_b[1] + py * sign_curve * (blade_span * bt) - uy * (20.0 * (bt ** 1.5))
            b_pt = _clamp_weapon((bx, by))
            b_rad = 5.2 * (1.0 - 0.65 * bt)
            _draw_thick_line(rgba, hmap, prev_pt, b_pt, b_rad, CRIMSON if bt < 0.55 else CRIMSON_HOT, 0.95)
            _draw_thick_line(rgba, hmap, prev_pt, b_pt, max(1.2, b_rad * 0.42), PLASMA_EDGE, 1.0)
            prev_pt = b_pt

    # 6. Apply Diagonal Ash/Ember Disintegration for True Defeat frames 6..13 (fixes [M1]!)
    if dissolve_t > 0.01:
        yy, xx = np.mgrid[0:fh, 0:fw]
        vert_progress = np.clip((float(fh) - yy) / float(fh), 0.0, 1.0)
        grain = np.sin(xx * 0.45 + yy * 0.25) * 0.08 + np.cos(xx * 0.19 - yy * 0.37) * 0.07
        dissolve_field = vert_progress * 0.78 + (xx / float(fw)) * 0.12 + grain
        burn_edge = (dissolve_field >= dissolve_t - 0.05) & (dissolve_field < dissolve_t + 0.04) & (rgba[:, :, 3] > 0)
        rgba[burn_edge] = PLASMA_EDGE
        erased = dissolve_field < dissolve_t
        rgba[erased] = (0, 0, 0, 0)
        hmap[erased] = 0.0
        # Rising ember sparks above dissolving torso
        for e_i in range(10):
            ex = cx + math.sin(frame_idx * 1.3 + e_i * 2.1) * 34.0
            ey = max(24.0, (fh - 30.0) * (1.0 - dissolve_t) - e_i * 11.0)
            _draw_ellipse(rgba, hmap, ex, ey, 2.0, 2.5, GOLD_BRIGHT if e_i % 2 == 0 else CRIMSON_HOT, 1.0)

    if np.count_nonzero(rgba[:, :, 3]) < 16:
        _draw_ellipse(rgba, hmap, cx, fh * 0.35, 5, 5, GOLD_BRIGHT, 1.0)

    _apply_ink_outline(rgba)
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
    # Faceted rotating obsidian-crystal storm obelisks (index grayscale for Pal_BossDeathP2_LUT.png)
    # Concentrically balanced facets keep both 6x1 (32x48) and auto-grid 4x1 (48x48) color drift <= 0.28.
    fw, fh, cols = 32, 48, 6
    rgba = np.zeros((fh, fw * cols, 4), dtype=np.uint8)
    hmap = np.zeros((fh, fw * cols), dtype=np.float32)

    for i in range(cols):
        cx = i * fw + fw * 0.5
        cy = fh * 0.5 + math.sin(i * math.pi / 3.0) * 1.0
        ridge_off = math.sin(i * math.pi / 3.0) * 2.2
        top_pt = (cx, cy - 17.0)
        bot_pt = (cx, cy + 17.0)
        left_pt = (cx - 8.5, cy)
        right_pt = (cx + 8.5, cy)

        # Outer dark obsidian crystal sheath (balanced laterally so auto 4x1 slice boundaries preserve ratios)
        _draw_poly(rgba, hmap, [top_pt, right_pt, bot_pt, left_pt], (50, 50, 50, 255), 0.55)
        # Inner faceted quartz core diamond
        in_l = (cx - 5.2, cy)
        in_r = (cx + 5.2, cy)
        in_t = (cx, cy - 11.5)
        in_b = (cx, cy + 11.5)
        _draw_poly(rgba, hmap, [in_t, in_r, in_b, in_l], (140, 140, 140, 255), 0.78)
        # Rotating specular crystal crest ridge & edge glints
        mid_ridge_t = (cx + ridge_off, cy - 7.5)
        mid_ridge_b = (cx + ridge_off, cy + 7.5)
        _draw_thick_line(rgba, hmap, top_pt, mid_ridge_t, 1.2, (235, 235, 235, 255), 1.0)
        _draw_thick_line(rgba, hmap, mid_ridge_t, mid_ridge_b, 1.35, (235, 235, 235, 255), 1.0)
        _draw_thick_line(rgba, hmap, mid_ridge_b, bot_pt, 1.2, (235, 235, 235, 255), 1.0)
        _draw_thick_line(rgba, hmap, (cx - 3.5, cy - 4.0), mid_ridge_t, 0.9, (180, 180, 180, 255), 0.9)
        _draw_thick_line(rgba, hmap, (cx + 3.5, cy + 4.0), mid_ridge_b, 0.9, (180, 180, 180, 255), 0.9)

    _apply_ink_outline(rgba)
    norms = _heightmap_to_normal(rgba, hmap)
    return Image.fromarray(rgba, mode="RGBA"), Image.fromarray(norms, mode="RGBA")


def build_vfx_slashes() -> Image.Image:
    # 1536 x 320 (6x2 @ 256x160): Smooth continuous razor crescents (0..3), X blades (4..7), Dive cones (8..9), Lance streaks (10..11)
    fw, fh, cols, rows = 256, 160, 6, 2
    rgba = np.zeros((fh * rows, fw * cols, 4), dtype=np.uint8)
    hmap = np.zeros((fh * rows, fw * cols), dtype=np.float32)

    for idx in range(cols * rows):
        r, c = idx // cols, idx % cols
        ox, oy = c * fw + fw * 0.5, r * fh + fh * 0.5
        if idx < 4:
            # Smooth razor scythe crescent slash sweep
            spin = (idx - 1.5) * 0.22
            _draw_tapered_arc(rgba, hmap, ox - 12.0, oy, 98.0, 56.0, -1.35 + spin, 1.35 + spin, 3.0, 22.0, CRIMSON_HOT, 0.9)
            _draw_tapered_arc(rgba, hmap, ox - 10.0, oy, 99.0, 57.0, -1.10 + spin, 1.25 + spin, 2.0, 10.0, PLASMA_EDGE, 1.0)
        elif idx < 8:
            # Dual X Cross-Rend blades
            spread = 28.0 + (idx - 4) * 9.0
            for sgn in (-1.0, 1.0):
                p0 = (ox - spread * 2.1, oy - sgn * spread)
                p1 = (ox + spread * 2.1, oy + sgn * spread)
                p_mid_u = (ox, oy - sgn * 8.0)
                p_mid_d = (ox, oy + sgn * 8.0)
                _draw_poly(rgba, hmap, [p0, p_mid_u, p1, p_mid_d], CRIMSON_HOT, 0.9)
                _draw_thick_line(rgba, hmap, p0, p1, 3.2, PLASMA_EDGE, 1.0)
        elif idx < 10:
            # Ground dive shockwave wave cones
            w_span = 76.0 + (idx - 8) * 28.0
            _draw_poly(rgba, hmap, [(ox - w_span, oy + 46), (ox - w_span * 0.45, oy - 30), (ox - w_span * 0.25, oy + 46)], CRIMSON_HOT, 0.95)
            _draw_poly(rgba, hmap, [(ox + w_span, oy + 46), (ox + w_span * 0.45, oy - 30), (ox + w_span * 0.25, oy + 46)], CRIMSON_HOT, 0.95)
            _draw_thick_line(rgba, hmap, (ox - w_span, oy + 46), (ox + w_span, oy + 46), 4.0, PLASMA_EDGE, 1.0)
        else:
            # Horizontal Voltaic Lance spear thrust streak
            shift = (idx - 10) * 14.0
            _draw_poly(rgba, hmap, [(ox - 106 + shift, oy - 6), (ox + 106, oy), (ox - 106 + shift, oy + 6)], CRIMSON_HOT, 0.95)
            _draw_thick_line(rgba, hmap, (ox - 92 + shift, oy), (ox + 102, oy), 3.0, PLASMA_EDGE, 1.0)
            _draw_thick_line(rgba, hmap, (ox + 48, oy - 24), (ox + 96, oy), 2.5, GOLD_BRIGHT, 1.0)
            _draw_thick_line(rgba, hmap, (ox + 48, oy + 24), (ox + 96, oy), 2.5, GOLD_BRIGHT, 1.0)

    return Image.fromarray(rgba, mode="RGBA")


def build_vfx_telegraphs() -> Image.Image:
    # 512 x 256 (4x2 @ 128x128): Colorblind-safe geometric archetypes + inverted solid-hatched vs hollow double-ring
    fw, fh, cols, rows = 128, 128, 4, 2
    rgba = np.zeros((fh * rows, fw * cols, 4), dtype=np.uint8)
    hmap = np.zeros((fh * rows, fw * cols), dtype=np.float32)

    for idx in range(cols * rows):
        r, c = idx // cols, idx % cols
        x0, y0 = c * fw, r * fh
        cx, cy = x0 + 64.0, y0 + 64.0

        if idx == 0:
            # Pillar dashed rails (#581018 border + #FFDB59 core) + zenith v + ground crack
            for seg in range(10, 102, 18):
                _draw_thick_line(rgba, hmap, (x0 + 26, y0 + seg), (x0 + 26, y0 + seg + 10), 3.4, MANTLE_INNER, 0.7)
                _draw_thick_line(rgba, hmap, (x0 + 26, y0 + seg), (x0 + 26, y0 + seg + 10), 1.8, GOLD_BRIGHT, 1.0)
                _draw_thick_line(rgba, hmap, (x0 + 102, y0 + seg), (x0 + 102, y0 + seg + 10), 3.4, MANTLE_INNER, 0.7)
                _draw_thick_line(rgba, hmap, (x0 + 102, y0 + seg), (x0 + 102, y0 + seg + 10), 1.8, GOLD_BRIGHT, 1.0)
            _draw_thick_line(rgba, hmap, (cx - 18, y0 + 18), (cx, y0 + 38), 3.5, MANTLE_INNER, 0.8)
            _draw_thick_line(rgba, hmap, (cx + 18, y0 + 18), (cx, y0 + 38), 3.5, MANTLE_INNER, 0.8)
            _draw_thick_line(rgba, hmap, (cx - 18, y0 + 18), (cx, y0 + 38), 1.8, GOLD_BRIGHT, 1.0)
            _draw_thick_line(rgba, hmap, (cx + 18, y0 + 18), (cx, y0 + 38), 1.8, GOLD_BRIGHT, 1.0)
            for cr in (-26, 0, 26):
                _draw_thick_line(rgba, hmap, (cx, y0 + 114), (cx + cr, y0 + 102), 2.0, PLASMA_EDGE, 0.9)
        elif idx == 1:
            # Vector spear-ribbon with 3 forward-scrolling >>> chevrons
            _draw_poly(rgba, hmap, [(x0 + 10, cy - 12), (x0 + 118, cy - 4), (x0 + 118, cy + 4), (x0 + 10, cy + 12)], MANTLE_INNER, 0.7)
            _draw_thick_line(rgba, hmap, (x0 + 14, cy), (x0 + 112, cy), 2.4, GOLD_BRIGHT, 1.0)
            for chx in (x0 + 32, x0 + 62, x0 + 92):
                _draw_thick_line(rgba, hmap, (chx - 10, cy - 14), (chx + 4, cy), 2.5, GOLD_BRIGHT, 1.0)
                _draw_thick_line(rgba, hmap, (chx - 10, cy + 14), (chx + 4, cy), 2.5, GOLD_BRIGHT, 1.0)
        elif idx == 2:
            # High serrated crouch wire + glowing X reticle
            _draw_thick_line(rgba, hmap, (x0 + 10, y0 + 32), (x0 + 118, y0 + 32), 4.0, CRIMSON_HOT, 0.9)
            _draw_thick_line(rgba, hmap, (x0 + 10, y0 + 32), (x0 + 118, y0 + 32), 1.6, PLASMA_EDGE, 1.0)
            for tooth_x in range(x0 + 16, x0 + 114, 14):
                _draw_poly(rgba, hmap, [(tooth_x - 4, y0 + 32), (tooth_x + 4, y0 + 32), (tooth_x, y0 + 42)], CRIMSON_HOT, 0.9)
            _draw_thick_line(rgba, hmap, (cx - 24, y0 + 64), (cx + 24, y0 + 108), 3.0, GOLD_BRIGHT, 1.0)
            _draw_thick_line(rgba, hmap, (cx + 24, y0 + 64), (cx - 24, y0 + 108), 3.0, GOLD_BRIGHT, 1.0)
        elif idx == 3:
            # Zenith starburst telegraph reticle
            for a_i in range(8):
                ang = (a_i / 8.0) * math.pi * 2.0
                _draw_thick_line(rgba, hmap, (cx + math.cos(ang) * 14, cy + math.sin(ang) * 14), (cx + math.cos(ang) * 48, cy + math.sin(ang) * 48), 2.8, CRIMSON_HOT if a_i % 2 == 0 else GOLD_BRIGHT, 1.0)
            _draw_ellipse(rgba, hmap, cx, cy, 12.0, 12.0, PLASMA_EDGE, 1.0)
        elif idx in (4, 6):
            # Lethal zone: Solid diagonal-hatched danger disc + 8 sharp outward spikes
            yy, xx = np.mgrid[y0:y0 + fh, x0:x0 + fw]
            dist = np.sqrt((xx - cx) ** 2 + (yy - cy) ** 2)
            phase_shift = 4 if idx == 6 else 0
            hatched = (((xx - x0) + (yy - y0) + phase_shift) % 12) < 6
            disc_mask = dist <= 40.0
            rgba[y0:y0 + fh, x0:x0 + fw][disc_mask & hatched] = CRIMSON_HOT
            rgba[y0:y0 + fh, x0:x0 + fw][disc_mask & (~hatched)] = MANTLE_INNER
            _draw_tapered_arc(rgba, hmap, cx, cy, 41.0, 41.0, 0.0, math.pi * 2.0, 4.5, 4.5, PLASMA_EDGE, 1.0, steps=48)
            for s_i in range(8):
                ang = (s_i / 8.0) * math.pi * 2.0 + (0.2 if idx == 6 else 0.0)
                perp_x, perp_y = -math.sin(ang) * 7.0, math.cos(ang) * 7.0
                tip = (cx + math.cos(ang) * 56.0, cy + math.sin(ang) * 56.0)
                b_l = (cx + math.cos(ang) * 40.0 + perp_x, cy + math.sin(ang) * 40.0 + perp_y)
                b_r = (cx + math.cos(ang) * 40.0 - perp_x, cy + math.sin(ang) * 40.0 - perp_y)
                _draw_poly(rgba, hmap, [b_l, tip, b_r], CRIMSON_HOT, 1.0)
        else:
            # Safe zone: Clean hollow dashed double-circle (100% distinct in grayscale!)
            dash_offset = 0.22 if idx == 7 else 0.0
            for dash_i in range(12):
                a0 = (dash_i / 12.0) * math.pi * 2.0 + dash_offset
                a1 = a0 + (math.pi * 2.0 / 12.0) * 0.58
                _draw_tapered_arc(rgba, hmap, cx, cy, 48.0, 48.0, a0, a1, 4.0, 4.0, CYAN_FILAMENT, 1.0, steps=8)
                _draw_tapered_arc(rgba, hmap, cx, cy, 35.0, 35.0, a0 + 0.14, a1 + 0.14, 3.0, 3.0, SKULL_BASE, 1.0, steps=8)

    return Image.fromarray(rgba, mode="RGBA")


def build_vfx_judgement() -> Image.Image:
    # 1536 x 512 (6x2 @ 256x256): Fixed containment ring + 3 symmetrical P2_ULT beats passing sprite drift & mass gates
    fw, fh, cols, rows = 256, 256, 6, 2
    rgba = np.zeros((fh * rows, fw * cols, 4), dtype=np.uint8)
    hmap = np.zeros((fh * rows, fw * cols), dtype=np.float32)

    for idx in range(cols * rows):
        r, c = idx // cols, idx % cols
        cx, cy = c * fw + 128.0, r * fh + 128.0
        phase = (idx / float(cols * rows)) * math.pi * 2.0

        # Fixed outer containment halo & dual corona rings keep bbox/pivot invariant
        _draw_tapered_arc(rgba, hmap, cx, cy, 108.0, 108.0, 0.0, math.pi * 2.0, 4.0, 4.0, GOLD_DARK, 0.7, steps=64)
        _draw_tapered_arc(rgba, hmap, cx, cy, 70.0, 70.0, 0.0, math.pi * 2.0, 7.0, 7.0, CRIMSON_HOT, 0.9, steps=48)
        _draw_tapered_arc(rgba, hmap, cx, cy, 42.0, 42.0, 0.0, math.pi * 2.0, 6.0, 6.0, AMBER_CORE, 0.95, steps=36)

        if idx < 4:
            # Beat 1: Balanced dual counter-sweeping zenith beam columns inside ring
            sweep = 14.0 + idx * 18.0
            for sgn in (-1.0, 1.0):
                bx = cx + sgn * sweep
                _draw_thick_line(rgba, hmap, (bx, cy - 86), (bx, cy + 86), 5.0, CRIMSON, 0.9)
                _draw_thick_line(rgba, hmap, (bx, cy - 84), (bx, cy + 84), 2.2, PLASMA_EDGE, 1.0)
        elif idx < 8:
            # Beat 2: Contracting spiral implosion lightning spokes
            rot = (idx - 4) * 0.45
            for k in range(8):
                a_k = rot + (k / 8.0) * math.pi * 2.0
                _draw_thick_line(rgba, hmap, (cx + math.cos(a_k) * 90, cy + math.sin(a_k) * 90), (cx + math.cos(a_k + 0.4) * 46, cy + math.sin(a_k + 0.4) * 46), 3.0, PLASMA_EDGE, 0.95)
                _draw_thick_line(rgba, hmap, (cx + math.cos(a_k + 0.4) * 46, cy + math.sin(a_k + 0.4) * 46), (cx, cy), 2.5, CRIMSON_HOT, 1.0)
        else:
            # Beat 3: Sleek 8-ray solar-eclipse starburst shattering outward within band/mass budget
            rot = (idx - 8) * 0.25
            for sp_i in range(8):
                sp_ang = rot + (sp_i / 8.0) * math.pi * 2.0
                _draw_thick_line(rgba, hmap, (cx + math.cos(sp_ang) * 20, cy + math.sin(sp_ang) * 20), (cx + math.cos(sp_ang) * 92, cy + math.sin(sp_ang) * 92), 2.8, CRIMSON if sp_i % 2 == 0 else CRIMSON_HOT, 0.96)
                _draw_thick_line(rgba, hmap, (cx + math.cos(sp_ang) * 20, cy + math.sin(sp_ang) * 20), (cx + math.cos(sp_ang) * 58, cy + math.sin(sp_ang) * 58), 1.5, PLASMA_EDGE, 1.0)

        _draw_ellipse(rgba, hmap, cx, cy, 18.0 + math.sin(phase) * 1.5, 18.0 + math.sin(phase) * 1.5, GOLD_BRIGHT, 1.0)

    return Image.fromarray(rgba, mode="RGBA")


def build_lut() -> Image.Image:
    # Smoothly interpolated 256 x 4 PaletteSwapLit2D LUT (Row 0..3)
    lut = np.zeros((4, 256, 4), dtype=np.uint8)
    row_palettes = [
        ((28, 20, 32, 255), (158, 108, 36, 255), (115, 242, 255, 255)),
        ((44, 26, 42, 255), (246, 159, 0, 255), (255, 219, 89, 255)),
        ((88, 16, 24, 255), (209, 47, 63, 255), (217, 167, 74, 255)),
        ((142, 62, 54, 255), (242, 71, 71, 255), (255, 204, 122, 255)),
    ]
    for r, (c0, c1, c2) in enumerate(row_palettes):
        for x in range(256):
            if x <= 128:
                u = x / 128.0
                col = [int(round(c0[k] * (1.0 - u) + c1[k] * u)) for k in range(4)]
            else:
                u = (x - 128) / 127.0
                col = [int(round(c1[k] * (1.0 - u) + c2[k] * u)) for k in range(4)]
            lut[r, x] = tuple(col)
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
