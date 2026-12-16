"""Single-threaded Phase 1 Boss Death Prone Corpse & Ground Impact Dust Art Generator.

Produces crisp 1px pixel art (hard alpha 0/255, zero semi-transparent mud, 32 PPU):
- Assets/_Project/Art/Characters/Bosses/Death/CorpseProne/spr_bossdeath_p1_corpse_prone_00..05.png
  (192x96 px @ 32 PPU = 6.0u x 3.0u, BottomCenter aligned, 6 looping frames of gentle breeze sway)
- Assets/_Project/Art/Characters/Bosses/Death/CorpseProne/spr_bossdeath_p1_corpse_dust_00..09.png
  (192x64 px @ 32 PPU = 6.0u x 2.0u, BottomCenter aligned, 10 frames bilateral dust cloud + pebbles)

Matches Phase 1 Death (Adele) palette extracted from death_loop_00..05.png:
deep indigo/midnight-navy tattered cloak (#0B0B1E..#35104E..#4B1160), dark teal/violet spectral
shadow, pale bone skull/horns/spine/ribs (#6154A2..#CBD4EE..#D4DEFF..#FFFFFF).

Strictly single-threaded with gc.collect() for OOM hygiene.
NEVER creates, modifies, or deletes any Unity .meta file.
"""

from __future__ import annotations

import gc
import math
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
OUT_DIR = ROOT / "Assets/_Project/Art/Characters/Bosses/Death/CorpseProne"

# Phase 1 Death palette (exact match to death_loop_00..05.png + gothic shadow/bone ramp)
TRANSPARENT = (0, 0, 0, 0)
INK_OUTLINE = (4, 2, 25, 255)        # #040219 (exact death_loop ink)
CLOAK_VOID = (11, 11, 30, 255)       # #0B0B1E (deepest midnight-navy shadow)
CLOAK_NAVY = (24, 21, 56, 255)       # #181538 (dark midnight-navy fold)
CLOAK_INDIGO = (36, 31, 82, 255)     # #241F52 (indigo-navy under-cloak)
CLOAK_DARK = (43, 11, 61, 255)       # #2B0B3D (exact death_loop dark plum)
CLOAK_MID = (53, 16, 78, 255)        # #35104E (exact death_loop core cloak)
CLOAK_HI = (75, 17, 96, 255)         # #4B1160 (exact death_loop cloak highlight)
CLOAK_RIM = (105, 34, 127, 255)      # #69227F (exact death_loop cloak edge)
SPECTRAL_TEAL = (34, 58, 84, 255)    # #223A54 (dark teal spectral shadow)
SPECTRAL_MIST = (58, 94, 122, 255)   # #3A5E7A (subtle spectral edge glint)

BONE_DEEP = (72, 62, 128, 255)       # #483E80 (deep socket/crevice bone shadow)
BONE_SHADOW = (97, 84, 162, 255)     # #6154A2 (exact death_loop bone shadow)
BONE_MID = (166, 174, 216, 255)      # #A6AED8 (bone midtone)
BONE_PALE = (203, 212, 238, 255)     # #CBD4EE (pale bone)
BONE_LIGHT = (212, 222, 255, 255)    # #D4DEFF (exact death_loop skull/bone)
BONE_SPEC = (242, 246, 255, 255)     # #F2F6FF (crisp bone ridge highlight)
BONE_WHITE = (255, 255, 255, 255)    # #FFFFFF (horn tip / brow specular)

# Ground impact dust palette (muted gothic stone-gray / bone-slate, zero neon)
DUST_OUTLINE = (22, 20, 30, 255)     # #16141E
DUST_DARK = (44, 41, 56, 255)        # #2C2938
DUST_SHADOW = (72, 69, 86, 255)      # #484556
DUST_MID = (108, 104, 122, 255)      # #6C687A
DUST_LIGHT = (154, 150, 166, 255)    # #9A96A6
DUST_CHALK = (198, 195, 208, 255)    # #C6C3D0
PEBBLE_DARK = (52, 48, 62, 255)      # #34303E
PEBBLE_MID = (94, 90, 106, 255)      # #5E5A6A
PEBBLE_HI = (146, 142, 158, 255)     # #928E9E

BAYER_4X4 = np.array(
    [
        [0, 8, 2, 10],
        [12, 4, 14, 6],
        [3, 11, 1, 9],
        [15, 7, 13, 5],
    ],
    dtype=np.float32,
) / 16.0


def _apply_outline(arr: np.ndarray, outline_col: tuple[int, int, int, int]) -> np.ndarray:
    """Apply crisp 1px 4-connected dark pixel outline without touching interior colors."""
    alpha = arr[:, :, 3] >= 128
    padded = np.pad(alpha, 1, mode="constant", constant_values=False)
    dilated = padded[:-2, 1:-1] | padded[2:, 1:-1] | padded[1:-1, :-2] | padded[1:-1, 2:]
    out = arr.copy()
    out[dilated & (~alpha)] = outline_col
    # Enforce strictly binary alpha (0 or 255)
    out[:, :, 3] = np.where(out[:, :, 3] >= 128, 255, 0).astype(np.uint8)
    return out


def _draw_ellipse(
    arr: np.ndarray,
    cx: float,
    cy: float,
    rx: float,
    ry: float,
    col: tuple[int, int, int, int],
    angle_rad: float = 0.0,
) -> None:
    h, w, _ = arr.shape
    pad = int(max(rx, ry)) + 2
    x0 = max(0, int(cx - pad))
    x1 = min(w, int(cx + pad) + 1)
    y0 = max(0, int(cy - pad))
    y1 = min(h, int(cy + pad) + 1)
    if x0 >= x1 or y0 >= y1:
        return
    yy, xx = np.mgrid[y0:y1, x0:x1]
    dx = xx - cx
    dy = yy - cy
    if angle_rad != 0.0:
        ca = math.cos(-angle_rad)
        sa = math.sin(-angle_rad)
        lx = dx * ca - dy * sa
        ly = dx * sa + dy * ca
    else:
        lx, ly = dx, dy
    mask = (lx / max(rx, 0.5)) ** 2 + (ly / max(ry, 0.5)) ** 2 <= 1.0
    sub = arr[y0:y1, x0:x1]
    sub[mask] = col


def _draw_capsule(
    arr: np.ndarray,
    x0: float,
    y0: float,
    x1: float,
    y1: float,
    r0: float,
    r1: float,
    col: tuple[int, int, int, int],
) -> None:
    h, w, _ = arr.shape
    rmax = max(r0, r1)
    bx0 = max(0, int(min(x0, x1) - rmax - 2))
    bx1 = min(w, int(max(x0, x1) + rmax + 3))
    by0 = max(0, int(min(y0, y1) - rmax - 2))
    by1 = min(h, int(max(y0, y1) + rmax + 3))
    if bx0 >= bx1 or by0 >= by1:
        return
    yy, xx = np.mgrid[by0:by1, bx0:bx1]
    vx = x1 - x0
    vy = y1 - y0
    seg_len2 = vx * vx + vy * vy
    if seg_len2 < 1e-6:
        t = np.zeros_like(xx, dtype=np.float32)
    else:
        t = np.clip(((xx - x0) * vx + (yy - y0) * vy) / seg_len2, 0.0, 1.0)
    px = x0 + t * vx
    py = y0 + t * vy
    r = r0 + (r1 - r0) * t
    mask = (xx - px) ** 2 + (yy - py) ** 2 <= r * r
    arr[by0:by1, bx0:bx1][mask] = col


def _draw_bezier_ribbon(
    arr: np.ndarray,
    pts: list[tuple[float, float, float]],
    col: tuple[int, int, int, int],
    steps: int = 36,
) -> None:
    """Draw tapered pixel ribbon along polyline with per-node radius."""
    if len(pts) < 2:
        return
    n_seg = len(pts) - 1
    for s in range(n_seg):
        x0, y0, r0 = pts[s]
        x1, y1, r1 = pts[s + 1]
        _draw_capsule(arr, x0, y0, x1, y1, r0, r1, col)


def _set_px(arr: np.ndarray, x: int, y: int, col: tuple[int, int, int, int]) -> None:
    h, w, _ = arr.shape
    if 0 <= x < w and 0 <= y < h:
        arr[y, x] = col


def _render_corpse_prone_frame(frame_idx: int, total_frames: int = 6) -> Image.Image:
    """Render 192x96 Phase 1 Death collapsed prone on floor with gentle wind-breeze sway."""
    w, h = 192, 96
    arr = np.zeros((h, w, 4), dtype=np.uint8)
    phase = 2.0 * math.pi * (frame_idx / float(total_frames))

    # Ground plane: floor contact rests at y = 93..94, with 1px dark outline at y = 95 (BottomCenter).
    floor_y = 94

    # -------------------------------------------------------------------------
    # 1. FAR-LEFT TRAILING SHREDDED CLOAK RIBBONS (smooth horizontal breeze sway)
    # -------------------------------------------------------------------------
    # 5 layered cloth tongues draped flat across the floor on the left (x = 12..78).
    ribbons = [
        # (start_x, start_y, mid_x, mid_y, tip_x, tip_y, r_start, r_tip, phase_off, sway_x, sway_y, col_main, col_hi)
        (74, 88, 46, 90, 15, 92, 5.2, 1.4, 0.0, 2.6, 0.7, CLOAK_DARK, CLOAK_MID),
        (76, 82, 48, 84, 19, 86, 5.5, 1.3, 0.9, 3.0, 1.2, CLOAK_MID, CLOAK_HI),
        (80, 75, 54, 77, 27, 80, 5.0, 1.2, 1.8, 2.8, 1.5, CLOAK_NAVY, CLOAK_INDIGO),
        (84, 68, 60, 71, 37, 74, 4.4, 1.1, 2.7, 2.4, 1.6, CLOAK_MID, CLOAK_RIM),
        (70, 91, 42, 92, 22, 93, 3.5, 1.1, 3.6, 1.8, 0.4, SPECTRAL_TEAL, CLOAK_INDIGO),
    ]
    for sx, sy, mx, my, tx, ty, rs, rt, poff, swx, swy, col_m, col_h in ribbons:
        dmx = math.sin(phase - 0.8 + poff) * (swx * 0.45)
        dmy = math.cos(phase - 0.8 + poff) * (swy * 0.45)
        dtx = math.sin(phase - 1.7 + poff) * swx
        dty = math.cos(phase - 1.7 + poff) * swy
        # Keep bottom ribbons pressed to ground plane (never dip below floor_y)
        my_clamped = min(floor_y - 1.2, my + dmy)
        ty_clamped = min(floor_y - 1.0, ty + dty)
        _draw_bezier_ribbon(
            arr,
            [
                (sx, sy, rs),
                (mx + dmx, my_clamped, (rs + rt) * 0.55),
                (tx + dtx, ty_clamped, rt),
            ],
            col_m,
        )
        # Upper crisp cloth highlight strand along the top ridge of each ribbon
        _draw_bezier_ribbon(
            arr,
            [
                (sx, sy - rs * 0.45, max(1.0, rs * 0.35)),
                (mx + dmx, my_clamped - (rs + rt) * 0.22, max(0.9, rs * 0.22)),
                (tx + dtx + 1.0, ty_clamped - 0.6, 0.8),
            ],
            col_h,
        )

    # -------------------------------------------------------------------------
    # 2. GROUNDED MAIN COLLAPSED CLOAK BODY & POOLED DRAPERY (x = 46..164)
    # -------------------------------------------------------------------------
    # Deep floor pool silhouette (heavy dark navy/void base anchoring body firmly to floor)
    _draw_ellipse(arr, 102, 87, 56, 8.2, CLOAK_VOID)
    _draw_ellipse(arr, 72, 89, 34, 6.0, CLOAK_NAVY)
    _draw_ellipse(arr, 134, 89, 28, 5.8, CLOAK_VOID)

    # Collapsed horizontal torso mass (hunched upper back sloping down toward hip & slumped head)
    _draw_ellipse(arr, 94, 75, 36, 17.5, CLOAK_DARK, angle_rad=-0.08)
    _draw_ellipse(arr, 108, 72, 28, 16.5, CLOAK_MID, angle_rad=0.05)
    _draw_ellipse(arr, 80, 80, 26, 12.5, CLOAK_MID, angle_rad=-0.12)
    _draw_ellipse(arr, 64, 85, 20, 8.5, CLOAK_DARK, angle_rad=-0.06)

    # Layered diagonal gothic drapery folds across torso & pooled hem
    fold_curves = [
        ([(62, 86, 3.2), (82, 80, 4.0), (104, 76, 4.2), (124, 79, 3.5)], CLOAK_HI),
        ([(54, 89, 2.5), (74, 86, 3.0), (96, 85, 3.2), (118, 86, 2.8)], CLOAK_INDIGO),
        ([(74, 66, 3.4), (94, 61, 4.0), (114, 63, 3.8), (128, 69, 3.2)], CLOAK_HI),
        ([(80, 62, 2.0), (98, 58, 2.3), (116, 61, 2.0)], CLOAK_RIM),
        ([(60, 82, 2.2), (76, 75, 2.6), (92, 72, 2.4)], CLOAK_NAVY),
        ([(88, 88, 2.6), (108, 87, 2.8), (128, 89, 2.4)], CLOAK_DARK),
        # Subtle dark spectral teal accent tucked only along outer left frayed hem & deep under-shadow
        ([(42, 92, 1.4), (54, 92, 1.5), (66, 93, 1.2)], SPECTRAL_TEAL),
        ([(76, 92, 1.6), (100, 92, 1.8), (124, 92, 1.6)], CLOAK_NAVY),
    ]
    for pts, col in fold_curves:
        _draw_bezier_ribbon(arr, pts, col)

    # -------------------------------------------------------------------------
    # 3. TORN FLANK & EXPOSED SKELETAL SPINE + CURVED RIBS (rock-solid dead anchor)
    # -------------------------------------------------------------------------
    # Dark shadowed tear inside torso flank revealing curved ribs
    _draw_ellipse(arr, 94, 74, 18.5, 8.8, CLOAK_VOID, angle_rad=-0.06)
    _draw_ellipse(arr, 94, 74, 15.5, 6.8, INK_OUTLINE, angle_rad=-0.06)

    # 4 curved pale bone ribs arcing downward from spine across the torn cloak cavity
    rib_xs = [81, 88, 96, 104]
    for idx, rx in enumerate(rib_xs):
        top_y = 65.5 + abs(idx - 1.5) * 1.1
        bot_y = 79.5 + (idx - 1.5) * 0.5
        # Shadowed inner rib edge
        _draw_bezier_ribbon(
            arr,
            [(rx + 1, top_y, 1.6), (rx - 2.2, (top_y + bot_y) * 0.5, 1.7), (rx + 0.5, bot_y, 1.2)],
            BONE_SHADOW,
        )
        # Pale bone rib face
        _draw_bezier_ribbon(
            arr,
            [(rx + 1.4, top_y, 1.1), (rx - 1.5, (top_y + bot_y) * 0.5, 1.2), (rx + 0.8, bot_y - 0.8, 0.9)],
            BONE_LIGHT,
        )
        # Crisp bright top highlight pixel on upper curve
        _set_px(arr, int(round(rx)), int(round(top_y + 2)), BONE_SPEC)
        _set_px(arr, int(round(rx - 1)), int(round(top_y + 4)), BONE_PALE)

    # Exposed curved skeletal spine vertebrae along top ridge (6 articulated pale bone segments)
    spine_nodes = [
        (73, 66.5, 2.1),
        (80, 62.5, 2.4),
        (88, 59.8, 2.6),
        (96, 58.6, 2.7),
        (104, 59.2, 2.6),
        (112, 61.5, 2.4),
        (119, 64.5, 2.1),
    ]
    # Dark recess line beneath spine
    _draw_bezier_ribbon(
        arr,
        [(x, y + 2.2, r * 0.85) for x, y, r in spine_nodes],
        CLOAK_VOID,
    )
    for idx, (vx, vy, vr) in enumerate(spine_nodes):
        # Vertebra bone base shadow
        _draw_ellipse(arr, vx, vy + 0.8, vr * 1.05, vr * 0.88, BONE_SHADOW)
        # Pale vertebra cap
        _draw_ellipse(arr, vx, vy - 0.2, vr * 0.92, vr * 0.72, BONE_LIGHT)
        # Dorsal spinous tip jutting subtly upward
        _draw_capsule(arr, vx, vy - 0.8, vx - 1.2, vy - vr - 1.1, 1.2, 0.7, BONE_PALE)
        _set_px(arr, int(round(vx - 0.5)), int(round(vy - vr * 0.8)), BONE_SPEC)
        if idx in (2, 3, 4):
            _set_px(arr, int(round(vx)), int(round(vy - 1)), BONE_WHITE)

    # Torn cloak lapel edge framing the ribs (subtle 1px breeze flutter on tip)
    flutter_lapel = math.sin(phase - 0.5) * 1.4
    flutter_lapel_y = math.cos(phase - 0.5) * 0.9
    _draw_bezier_ribbon(
        arr,
        [
            (114, 65, 3.0),
            (103, 72 + flutter_lapel_y * 0.4, 2.4),
            (92 + flutter_lapel * 0.6, 78 + flutter_lapel_y * 0.7, 1.8),
            (80 + flutter_lapel, 83 + flutter_lapel_y, 1.2),
        ],
        CLOAK_HI,
    )
    _draw_bezier_ribbon(
        arr,
        [
            (113, 64, 1.6),
            (102, 71 + flutter_lapel_y * 0.4, 1.2),
            (91 + flutter_lapel * 0.6, 77 + flutter_lapel_y * 0.7, 0.9),
        ],
        CLOAK_RIM,
    )

    # Upper back loose shroud pennant fluttering softly in breeze
    shroud_dx = math.sin(phase - 1.2) * 2.3
    shroud_dy = math.cos(phase - 1.2) * 1.3
    _draw_bezier_ribbon(
        arr,
        [
            (118, 60, 2.8),
            (104 + shroud_dx * 0.35, 55 + shroud_dy * 0.4, 2.1),
            (89 + shroud_dx * 0.75, 53 + shroud_dy * 0.8, 1.5),
            (76 + shroud_dx, 55 + shroud_dy, 0.9),
        ],
        CLOAK_MID,
    )
    _draw_bezier_ribbon(
        arr,
        [
            (116, 59, 1.4),
            (102 + shroud_dx * 0.35, 54 + shroud_dy * 0.4, 1.1),
            (88 + shroud_dx * 0.75, 52 + shroud_dy * 0.8, 0.8),
        ],
        CLOAK_RIM,
    )

    # -------------------------------------------------------------------------
    # 4. HEAVY SLUMPED HOOD & COLLAPSED HORNED SKULL ON RIGHT (x = 118..166)
    # -------------------------------------------------------------------------
    # Slumped hood back & shoulder cowl pooling down to floor_y
    _draw_ellipse(arr, 134, 74, 19, 16.5, CLOAK_DARK, angle_rad=0.18)
    _draw_ellipse(arr, 132, 71, 16, 13.5, CLOAK_MID, angle_rad=0.14)
    _draw_ellipse(arr, 128, 65, 13, 7.5, CLOAK_HI, angle_rad=0.12)
    _draw_bezier_ribbon(arr, [(118, 62, 2.6), (132, 58, 3.2), (146, 61, 2.6)], CLOAK_HI)
    _draw_bezier_ribbon(arr, [(122, 60, 1.4), (135, 57, 1.6), (145, 59, 1.2)], CLOAK_RIM)

    # Hood cowl hanging drape edge (gentle breeze flutter)
    cowl_dx = math.sin(phase - 2.1) * 1.5
    cowl_dy = math.cos(phase - 2.1) * 0.8
    _draw_bezier_ribbon(
        arr,
        [
            (142, 62, 2.8),
            (136 + cowl_dx * 0.4, 75, 2.6),
            (126 + cowl_dx * 0.8, 86 + cowl_dy * 0.5, 2.4),
            (116 + cowl_dx, 92, 1.6),
        ],
        CLOAK_HI,
    )
    _draw_bezier_ribbon(
        arr,
        [
            (141, 63, 1.2),
            (135 + cowl_dx * 0.4, 75, 1.1),
            (125 + cowl_dx * 0.8, 86 + cowl_dy * 0.5, 1.0),
        ],
        CLOAK_RIM,
    )

    # Deep void shadow inside slumped hood opening framing the skull
    _draw_ellipse(arr, 146, 77, 13.5, 13.0, INK_OUTLINE, angle_rad=0.20)
    _draw_ellipse(arr, 147, 78, 11.5, 11.5, CLOAK_VOID, angle_rad=0.20)

    # Far curved horn (behind skull, slightly darker bone tone for depth)
    _draw_bezier_ribbon(
        arr,
        [
            (150, 67, 2.6),
            (154, 59, 2.3),
            (151, 52, 1.8),
            (144, 48, 1.1),
            (139, 47, 0.7),
        ],
        BONE_SHADOW,
    )
    _draw_bezier_ribbon(
        arr,
        [
            (151, 65, 1.4),
            (154, 58, 1.3),
            (151, 52, 1.0),
            (144, 48, 0.7),
        ],
        BONE_PALE,
    )

    # Iconic Death skull slumped sideways/cheek-down on the stone floor (x = 138..163, y = 66..93)
    # Cranium dome & cheekbone
    _draw_ellipse(arr, 148, 76, 11.2, 9.8, BONE_SHADOW, angle_rad=0.35)
    _draw_ellipse(arr, 148.5, 74.5, 9.8, 8.2, BONE_PALE, angle_rad=0.32)
    _draw_ellipse(arr, 149.5, 72.5, 8.2, 6.2, BONE_LIGHT, angle_rad=0.28)
    # Upper cranium specular highlight
    _draw_ellipse(arr, 148.5, 70.0, 5.2, 2.5, BONE_SPEC, angle_rad=0.22)
    _draw_capsule(arr, 145, 69, 151, 69.5, 1.2, 0.9, BONE_WHITE)

    # Slumped jaw & cheekbone resting against the floor
    _draw_ellipse(arr, 154, 84.5, 6.8, 5.2, BONE_SHADOW, angle_rad=0.25)
    _draw_ellipse(arr, 155, 83.2, 5.4, 4.0, BONE_LIGHT, angle_rad=0.20)
    # Notched teeth / maxilla detail near bottom right of skull
    for tx, ty in [(153, 87), (155, 88), (157, 87), (159, 86)]:
        _set_px(arr, tx, ty, BONE_DEEP)
        _set_px(arr, tx, ty - 1, BONE_SPEC)
    _draw_capsule(arr, 151, 88.5, 158, 88.0, 1.0, 0.8, BONE_SHADOW)

    # Hollow dark eye socket & nasal cavity
    _draw_ellipse(arr, 152.5, 77.5, 3.2, 2.6, INK_OUTLINE, angle_rad=0.25)
    _draw_ellipse(arr, 158.0, 81.2, 1.7, 1.4, INK_OUTLINE, angle_rad=0.3)
    # Faint dying spectral teal-violet trace inside hollow eye socket (dim, non-neon)
    _set_px(arr, 152, 77, SPECTRAL_TEAL)
    _set_px(arr, 153, 77, SPECTRAL_MIST)
    # Brow ridge shadow + crisp bone rim above socket
    _draw_capsule(arr, 149, 74.2, 155.5, 75.5, 1.1, 0.9, BONE_WHITE)

    # Near curved horn (foreground, bold sweeping ivory curve matching death_loop twin horns!)
    _draw_bezier_ribbon(
        arr,
        [
            (143, 68, 3.1),
            (142, 58, 2.7),
            (137, 49, 2.1),
            (129, 44, 1.4),
            (122, 43, 0.8),
        ],
        BONE_SHADOW,
    )
    _draw_bezier_ribbon(
        arr,
        [
            (143.5, 66.5, 2.0),
            (142.5, 57.5, 1.8),
            (137.5, 48.8, 1.4),
            (129.5, 44.0, 0.95),
            (122.5, 43.0, 0.6),
        ],
        BONE_LIGHT,
    )
    _draw_bezier_ribbon(
        arr,
        [
            (143.2, 62.0, 0.9),
            (141.5, 54.0, 0.9),
            (136.5, 47.6, 0.8),
            (128.5, 43.6, 0.7),
            (123.0, 42.8, 0.5),
        ],
        BONE_WHITE,
    )

    # -------------------------------------------------------------------------
    # 5. LIMP SKELETAL CLAW HAND SPRAWLED ON FLOOR IN FRONT OF SKULL (x = 158..181)
    # -------------------------------------------------------------------------
    # Sleeve cuff extending from hood onto floor
    _draw_bezier_ribbon(arr, [(145, 89, 4.2), (156, 90, 3.4), (163, 91, 2.6)], CLOAK_DARK)
    _draw_bezier_ribbon(arr, [(148, 87, 2.0), (157, 88, 1.7), (162, 89, 1.3)], CLOAK_HI)
    # Bony wrist & splayed curled fingers resting on floor_y
    _draw_ellipse(arr, 166, 90.5, 3.2, 2.2, BONE_SHADOW)
    _draw_ellipse(arr, 166, 89.8, 2.4, 1.5, BONE_LIGHT)
    fingers = [
        [(168, 89.5, 1.2), (173, 88.5, 1.0), (177, 90.5, 0.8)],
        [(168, 91.0, 1.2), (175, 91.5, 1.0), (180, 93.0, 0.8)],
        [(167, 92.2, 1.1), (172, 93.2, 0.9), (176, 93.5, 0.7)],
    ]
    for fpts in fingers:
        _draw_bezier_ribbon(arr, fpts, BONE_SHADOW)
        _draw_bezier_ribbon(arr, [(x, y - 0.5, max(0.6, r * 0.65)) for x, y, r in fpts], BONE_PALE)
        tx, ty, _ = fpts[-1]
        _set_px(arr, int(round(tx)), int(round(ty - 0.5)), BONE_WHITE)

    # -------------------------------------------------------------------------
    # 6. SUBTLE WIND-DRIFTING WISPY CLOTH SHREDS & FLOOR FLATTENING
    # -------------------------------------------------------------------------
    # Periodic drifting tiny wisps off the tattered left hem (2 small crisp tufts looping cleanly)
    wisp_t = (frame_idx / float(total_frames))
    for w_idx, (bx, by, span_x, amp_y) in enumerate([(20, 77, 10.0, 2.0), (34, 67, 9.0, 1.6)]):
        u = (wisp_t + w_idx * 0.5) % 1.0
        wx = bx - u * span_x
        wy = by - math.sin(u * math.pi) * amp_y
        if 0.08 < u < 0.92:
            col = SPECTRAL_MIST if w_idx == 0 else CLOAK_RIM
            _set_px(arr, int(round(wx)), int(round(wy)), col)
            _set_px(arr, int(round(wx + 1)), int(round(wy)), SPECTRAL_TEAL)

    # Flatten strictly below floor_y so BottomCenter pivot aligns corpse flush on ground (outline at y=95)
    arr[floor_y + 1 :, :, :] = 0

    # Crisp 1px dark outline around entire silhouette (bottom contact sits cleanly on y = 95!)
    arr = _apply_outline(arr, INK_OUTLINE)

    # Re-enforce floor flatness (no stray pixel leaks below y = 95)
    return Image.fromarray(arr, mode="RGBA")


def _hash2d(ix: np.ndarray, iy: np.ndarray, seed: int) -> np.ndarray:
    n = (ix * 374761393 + iy * 668265263 + seed * 1442695041) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((n ^ (n >> 16)) & 0xFFFF).astype(np.float32) / 65535.0


def _value_noise_2d(w: int, h: int, cell: float, seed: int) -> np.ndarray:
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    gx = xx / cell
    gy = yy / cell
    ix = np.floor(gx).astype(np.int64)
    iy = np.floor(gy).astype(np.int64)
    fx = gx - ix
    fy = gy - iy
    ux = fx * fx * (3.0 - 2.0 * fx)
    uy = fy * fy * (3.0 - 2.0 * fy)
    v00 = _hash2d(ix, iy, seed)
    v10 = _hash2d(ix + 1, iy, seed)
    v01 = _hash2d(ix, iy + 1, seed)
    v11 = _hash2d(ix + 1, iy + 1, seed)
    top = v00 + (v10 - v00) * ux
    bot = v01 + (v11 - v01) * ux
    return top + (bot - top) * uy


def _render_corpse_dust_frame(frame_idx: int, total_frames: int = 10) -> Image.Image:
    """Render 192x64 bilateral ground impact dust cloud + flying stone pebbles (hard pixel alpha)."""
    w, h = 192, 64
    arr = np.zeros((h, w, 4), dtype=np.uint8)
    t = frame_idx / float(total_frames - 1)  # 0.0 .. 1.0
    floor_y = 62  # outline lands cleanly on y = 63

    # Precompute smooth multi-octave pixel erosion noise + Bayer matrix
    noise_coarse = _value_noise_2d(w, h, cell=7.5, seed=101 + frame_idx * 7)
    noise_fine = _value_noise_2d(w, h, cell=3.2, seed=313 + frame_idx * 13)
    erosion_field = 0.65 * noise_coarse + 0.35 * noise_fine
    bayer_tiled = np.tile(BAYER_4X4, (h // 4 + 1, w // 4 + 1))[:h, :w]

    # Bilateral puff definitions: each puff erupts symmetrically left (-1) and right (+1) from x = 96
    # Tuple: (side, vx, vy_peak, r_start, r_peak, r_end, delay, drift_up, seed_off)
    puff_specs = [
        # Inner floor compression waves (fast horizontal blast, dissolve earliest)
        (-1, 28.0, 7.0, 9.5, 13.5, 4.5, 0.00, 3.0, 0),
        (1, 28.0, 7.0, 9.5, 13.5, 4.5, 0.00, 3.0, 1),
        # Main billowing shoulder plumes curling up & outward
        (-1, 52.0, 18.0, 7.0, 15.5, 7.0, 0.04, 10.0, 2),
        (1, 52.0, 18.0, 7.0, 15.5, 7.0, 0.04, 10.0, 3),
        # Mid-outer rolling curls
        (-1, 68.0, 24.0, 5.0, 13.8, 6.5, 0.08, 14.0, 4),
        (1, 68.0, 24.0, 5.0, 13.8, 6.5, 0.08, 14.0, 5),
        # Far-outer low floor skim wisps
        (-1, 80.0, 10.5, 4.0, 10.2, 5.2, 0.12, 5.5, 6),
        (1, 80.0, 10.5, 4.0, 10.2, 5.2, 0.12, 5.5, 7),
        # High curling secondary cloud crests
        (-1, 44.0, 30.0, 3.5, 11.0, 5.0, 0.10, 18.0, 8),
        (1, 44.0, 30.0, 3.5, 11.0, 5.0, 0.10, 18.0, 9),
        # Low center impact shock collar (only visible frames 00..04)
        (-1, 14.0, 5.5, 10.5, 11.0, 0.0, 0.00, 2.0, 10),
        (1, 14.0, 5.5, 10.5, 11.0, 0.0, 0.00, 2.0, 11),
    ]

    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    density = np.zeros((h, w), dtype=np.float32)
    light_acc = np.zeros((h, w), dtype=np.float32)

    for side, vx, vy_peak, r_start, r_peak, r_end, delay, drift_up, s_off in puff_specs:
        u = max(0.0, (t - delay) / max(1e-4, 1.0 - delay))
        if u <= 0.0 and delay > 0.0:
            continue
        # Decelerating outward horizontal expansion (punchy burst then slow coast)
        ease_out = 1.0 - (1.0 - u) ** 2.3
        # Asymmetric slight offset so left & right feel organic rather than robotic mirror
        asym_x = (1.0 + (0.04 if s_off % 2 == 0 else -0.03))
        asym_y = (1.0 + (0.06 if s_off % 3 == 0 else -0.04))

        cx = 96.0 + side * (10.0 + vx * ease_out * asym_x)
        cy = (floor_y - 3.0) - (math.sin(min(1.0, u * 1.15) * math.pi * 0.5) * vy_peak + u * drift_up * 0.45) * asym_y

        # Radius swells rapidly to peak around u=0.35, then thins as it dissipates
        if u < 0.35:
            ru = u / 0.35
            rad = r_start + (r_peak - r_start) * (1.0 - (1.0 - ru) ** 2)
        else:
            ru = (u - 0.35) / 0.65
            rad = r_peak + (r_end - r_peak) * ru

        if rad <= 1.2:
            continue

        # Elliptical puff (wider horizontally near floor, rounder higher up)
        rx = rad * 1.28
        ry = rad * 0.92
        dx = (xx - cx) / rx
        dy = (yy - cy) / ry
        d2 = dx * dx + dy * dy
        contrib = np.clip(1.0 - d2, 0.0, 1.0)
        # Weight early-frame density high, erode progressively in frames 05..09
        life_fade = 1.0 if t < 0.42 else max(0.18, 1.0 - ((t - 0.42) / 0.58) * 0.82)
        density = np.maximum(density, contrib * life_fade)

        # Directional light score: top-outer crest receives bright chalk highlight, bottom receives stone shadow
        shade = np.clip(0.55 - dy * 0.48 + (dx * side) * 0.18, 0.0, 1.0)
        light_acc = np.where(contrib * life_fade >= density - 1e-4, shade, light_acc)

    # Organic pixel alpha erosion threshold ramps up smoothly over frames 00..09
    if frame_idx <= 2:
        erode_cut = 0.12
    elif frame_idx <= 5:
        erode_cut = 0.15 + (frame_idx - 2) * 0.065
    else:
        erode_cut = 0.345 + (frame_idx - 5) * 0.072

    # Combine puff density with crisp pixel cellular erosion + subtle Bayer stepping
    solid_score = density + (erosion_field - 0.5) * (0.26 + 0.38 * t) - (bayer_tiled - 0.5) * 0.08
    cloud_mask = (density > 0.04) & (solid_score >= erode_cut) & (yy <= floor_y)

    # Quantize lit cloud mask into 4 crisp gothic stone-gray / bone-slate bands (zero neon)
    # Early slam frames (00..02) carry brighter bone-chalk crest; late frames settle into cooler stone-slate
    chalk_boost = max(0.0, 0.18 * (1.0 - t * 1.6))
    lit_val = light_acc + chalk_boost + (noise_fine - 0.5) * 0.12

    arr[cloud_mask & (lit_val < 0.30)] = DUST_DARK
    arr[cloud_mask & (lit_val >= 0.30) & (lit_val < 0.52)] = DUST_SHADOW
    arr[cloud_mask & (lit_val >= 0.52) & (lit_val < 0.74)] = DUST_MID
    arr[cloud_mask & (lit_val >= 0.74) & (lit_val < 0.90)] = DUST_LIGHT
    arr[cloud_mask & (lit_val >= 0.90)] = DUST_CHALK

    # Ground impact compression flash bar on frame 00 & 01 right along the floor
    if frame_idx == 0:
        _draw_ellipse(arr, 96, floor_y - 3, 52, 6.2, DUST_MID)
        _draw_ellipse(arr, 96, floor_y - 3, 40, 4.5, DUST_LIGHT)
        _draw_ellipse(arr, 96, floor_y - 4, 26, 2.8, DUST_CHALK)
    elif frame_idx == 1:
        _draw_ellipse(arr, 64, floor_y - 3, 24, 4.5, DUST_LIGHT)
        _draw_ellipse(arr, 128, floor_y - 3, 24, 4.5, DUST_LIGHT)
        _draw_ellipse(arr, 62, floor_y - 4, 14, 2.4, DUST_CHALK)
        _draw_ellipse(arr, 130, floor_y - 4, 14, 2.4, DUST_CHALK)

    # -------------------------------------------------------------------------
    # FLYING STONE PEBBLES ON PARABOLIC GRAVITY ARCS (left & right eruption)
    # -------------------------------------------------------------------------
    # Each pebble: (x0, vx, vy0, gravity, size_w, size_h, bounce_damp)
    pebbles = [
        (82, -56.0, -52.0, 128.0, 3, 2, 0.38),
        (110, 58.0, -56.0, 132.0, 3, 2, 0.35),
        (76, -74.0, -40.0, 118.0, 2, 2, 0.30),
        (116, 76.0, -42.0, 120.0, 2, 2, 0.32),
        (86, -42.0, -68.0, 146.0, 3, 3, 0.40),
        (106, 44.0, -64.0, 142.0, 3, 3, 0.38),
        (72, -88.0, -28.0, 108.0, 2, 1, 0.25),
        (120, 86.0, -30.0, 110.0, 2, 1, 0.25),
        (88, -32.0, -46.0, 130.0, 2, 2, 0.28),
        (104, 34.0, -48.0, 134.0, 2, 2, 0.28),
        (78, -64.0, -62.0, 140.0, 2, 2, 0.33),
        (114, 62.0, -58.0, 138.0, 2, 2, 0.33),
    ]
    # Keep pebbles active through frame 08; only tiny settled chips remain on frame 09
    for p_idx, (x0, vx, vy0, grav, pw, ph, bounce) in enumerate(pebbles):
        if frame_idx == 9 and p_idx >= 6:
            continue
        pt = t * 1.05
        px = x0 + vx * pt
        y_rel = vy0 * pt + 0.5 * grav * pt * pt
        if y_rel > 0.0:
            # Simple single bounce on floor_y
            t_hit = max(0.05, -2.0 * vy0 / grav)
            dt_after = max(0.0, pt - t_hit)
            vy_bounce = vy0 * bounce
            y_rel = min(0.0, vy_bounce * dt_after + 0.5 * grav * dt_after * dt_after)
        py = (floor_y - 1.0) + y_rel

        ix = int(round(px))
        iy = int(round(py))
        if 3 <= ix < w - 4 and 3 <= iy <= floor_y:
            for dy_p in range(ph):
                for dx_p in range(pw):
                    col = PEBBLE_HI if (dy_p == 0 and dx_p == 0) else (PEBBLE_MID if dy_p == 0 else PEBBLE_DARK)
                    _set_px(arr, ix + dx_p, iy - dy_p, col)

    # Guarantee frame 09 still has subtle crisp settling specks along outer floor (never empty)
    if frame_idx == 9:
        for sx, sy in [(26, floor_y - 2), (34, floor_y - 4), (158, floor_y - 3), (166, floor_y - 2)]:
            _set_px(arr, sx, sy, DUST_MID)
            _set_px(arr, sx + 1, sy, DUST_SHADOW)

    arr[floor_y + 1 :, :, :] = 0
    arr = _apply_outline(arr, DUST_OUTLINE)
    return Image.fromarray(arr, mode="RGBA")


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)

    # 1. Generate 6 looping prone corpse frames (192x96)
    for i in range(6):
        img = _render_corpse_prone_frame(i, total_frames=6)
        out_path = OUT_DIR / f"spr_bossdeath_p1_corpse_prone_{i:02d}.png"
        img.save(out_path, format="PNG")
        img.close()
    gc.collect()

    # 2. Generate 10 bilateral ground impact dust burst frames (192x64)
    for i in range(10):
        img = _render_corpse_dust_frame(i, total_frames=10)
        out_path = OUT_DIR / f"spr_bossdeath_p1_corpse_dust_{i:02d}.png"
        img.save(out_path, format="PNG")
        img.close()
    gc.collect()

    print(f"Generated 6 prone corpse frames + 10 ground dust frames in {OUT_DIR}")


if __name__ == "__main__":
    main()
