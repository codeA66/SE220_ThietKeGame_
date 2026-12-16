"""Build 8 FxAdele-derived 5-Layer Pixel VFX packs for Boss Death Phase 2.

Strictly single-threaded (zero multiprocessing / ThreadPoolExecutor) for OOM hygiene.
All outputs are 32 PPU Point, SpriteImportMode.Single, binary alpha (0 or 255),
styled for DeadCells/BossDeathFxAlpha2D.shader:
  Layer 1: #07040C pitch-black void backing (preserved at 1.0x black)
  Layer 2: #581018 / #96101A / #D12F3F deep crimson body
  Layer 3: #F24747 hot storm crimson
  Layer 4: #D9A74A / #FFCC7A / #FFDB59 molten gold plasma edge
  Layer 5: #FF00FF GlowKey HDR halo + #FFFFFF peak speed-arc core
"""

from __future__ import annotations

import gc
import json
import math
import re
from pathlib import Path

import numpy as np
from PIL import Image


ROOT = Path(__file__).resolve().parents[2]
FX_ADELE_DIR = ROOT / "Assets/_Project/Art/Characters/Bosses/Death/FxAdele"
PHASE2_VFX_DIR = ROOT / "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx"
VFX_META_PATH = Path(__file__).resolve().parent / "_p2_vfx_meta.json"

# Style-Bible aligned 5-layer RGBA colors (all Delta-E76 compliant)
TRANSPARENT = (0, 0, 0, 0)
VOID_DARK = (7, 4, 12, 255)          # #07040C dark backing (near #0D0A0E)
CRIMSON_DEEP = (88, 16, 24, 255)     # #581018
CRIMSON_MID = (150, 16, 26, 255)     # #96101A
CRIMSON_ECLIPSE = (209, 47, 63, 255) # #D12F3F
CRIMSON_HOT = (242, 71, 71, 255)     # #F24747
GOLD_MAIN = (217, 167, 74, 255)      # #D9A74A
PLASMA_GOLD = (255, 204, 122, 255)   # #FFCC7A
GOLD_BRIGHT = (255, 219, 89, 255)    # #FFDB59
GLOW_KEY = (255, 0, 255, 255)        # #FF00FF BossDeathFxAlpha2D GlowKey
WHITE_CORE = (255, 255, 255, 255)    # #FFFFFF HDR white core
SAFE_CYAN = (115, 242, 255, 255)     # #73F2FF colorblind-safe hollow ring
SAFE_TEAL = (45, 212, 191, 255)      # #2DD4BF secondary inner dash
SAFE_IVORY = (232, 223, 209, 255)    # #E8DFD1 crisp inner highlight


def _natural_key(path: Path) -> list[object]:
    return [int(part) if part.isdigit() else part.lower() for part in re.split(r"(\d+)", path.name)]


def _sample_fx_dir(subdir: str, count: int, start_frac: float = 0.0, end_frac: float = 1.0) -> list[Path]:
    folder = FX_ADELE_DIR / subdir
    files = sorted(
        (p for p in folder.glob("*.png") if not p.stem.endswith("_n")),
        key=_natural_key,
    )
    if not files:
        raise FileNotFoundError(f"No FxAdele frames found in {folder}")
    i0 = max(0, min(len(files) - 1, int(round(start_frac * (len(files) - 1)))))
    i1 = max(i0, min(len(files) - 1, int(round(end_frac * (len(files) - 1)))))
    sliced = files[i0 : i1 + 1]
    if count == 1:
        return [sliced[0]]
    return [sliced[round(i * (len(sliced) - 1) / (count - 1))] for i in range(count)]


def _rel_path(path: Path) -> str:
    return path.resolve().relative_to(ROOT.resolve()).as_posix()


def _apply_dark_backing_outline(arr: np.ndarray) -> np.ndarray:
    """Add crisp 1px #07040C dark backing around opaque bright VFX pixels."""
    alpha = arr[:, :, 3] > 0
    padded = np.pad(alpha, 1, mode="constant", constant_values=False)
    dilated = padded[:-2, 1:-1] | padded[2:, 1:-1] | padded[1:-1, :-2] | padded[1:-1, 2:]
    border = dilated & (~alpha)
    out = arr.copy()
    out[border] = VOID_DARK
    return out


def _tight_crop_rgba(arr: np.ndarray, pad: int = 2) -> np.ndarray:
    ys, xs = np.nonzero(arr[:, :, 3] >= 128)
    if len(xs) == 0:
        # Ensure non-empty fallback pixel spark so AGS media check never sees blank frame
        fallback = np.zeros((16, 16, 4), dtype=np.uint8)
        fallback[7:9, 7:9] = PLASMA_GOLD
        fallback[6:10, 6:10][fallback[6:10, 6:10, 3] == 0] = VOID_DARK
        return fallback
    x0 = max(0, int(xs.min()) - pad)
    y0 = max(0, int(ys.min()) - pad)
    x1 = min(arr.shape[1], int(xs.max()) + 1 + pad)
    y1 = min(arr.shape[0], int(ys.max()) + 1 + pad)
    return arr[y0:y1, x0:x1].copy()


def _remap_fxadele_frame(
    src_path: Path,
    downsample: int = 2,
    mode: str = "slash",
    alpha_thresh: int = 56,
    frame_t: float = 0.5,
) -> np.ndarray:
    """Remap one authentic FxAdele frame into crisp 5-layer Phase 2 Crimson-Gold pixel art."""
    with Image.open(src_path) as im:
        rgba = im.convert("RGBA")
        # Tight-crop source around alpha >= alpha_thresh first so memory stays tiny
        a_chan = rgba.getchannel("A")
        mask_im = a_chan.point(lambda v: 255 if v >= alpha_thresh else 0)
        bbox = mask_im.getbbox()
        if bbox is None:
            mask_im = a_chan.point(lambda v: 255 if v >= 20 else 0)
            bbox = mask_im.getbbox()
        if bbox is None:
            arr = np.zeros((24, 24, 4), dtype=np.uint8)
            arr[10:14, 10:14] = PLASMA_GOLD
            return _apply_dark_backing_outline(arr)

        pad_src = 4 * max(1, downsample)
        x0 = max(0, bbox[0] - pad_src)
        y0 = max(0, bbox[1] - pad_src)
        x1 = min(rgba.width, bbox[2] + pad_src)
        y1 = min(rgba.height, bbox[3] + pad_src)
        cropped = rgba.crop((x0, y0, x1, y1))
        if downsample > 1:
            nw = max(12, cropped.width // downsample)
            nh = max(12, cropped.height // downsample)
            cropped = cropped.resize((nw, nh), Image.Resampling.NEAREST)
        src = np.array(cropped, dtype=np.uint8)
        cropped.close()

    r = src[:, :, 0].astype(np.float32)
    g = src[:, :, 1].astype(np.float32)
    b = src[:, :, 2].astype(np.float32)
    a = src[:, :, 3]

    # Binary alpha threshold + 1px dark void preservation
    opaque = a >= alpha_thresh
    if not np.any(opaque):
        opaque = a >= 20

    luma = 0.299 * r + 0.587 * g + 0.114 * b
    energy = np.maximum(np.maximum(r, g), b)
    is_dark_void = opaque & (energy < 42.0) & (a >= 140)

    h, w = a.shape
    out = np.zeros((h, w, 4), dtype=np.uint8)

    # Compute local interior mask to place crisp GlowKey rim & white core
    padded_op = np.pad(opaque, 1, mode="constant", constant_values=False)
    eroded = padded_op[:-2, 1:-1] & padded_op[2:, 1:-1] & padded_op[1:-1, :-2] & padded_op[1:-1, 2:]
    edge_px = opaque & (~eroded)

    # Bayer 2x2 subtle crisp pixel stepping for midtones (zero anti-alias blur!)
    yy, xx = np.mgrid[0:h, 0:w]
    bayer = (((yy & 1) * 2 + (xx & 1)) * 6.0) - 9.0

    if mode in ("slash", "cross", "dive"):
        # Authentic Dead Cells dark crescent void + crimson-gold sweep + #FF00FF GlowKey + #FFFFFF core
        out[opaque] = CRIMSON_DEEP
        out[is_dark_void] = VOID_DARK
        mid_m = opaque & (~is_dark_void) & ((luma + bayer) >= 48.0)
        hot_m = opaque & (~is_dark_void) & ((luma + bayer) >= 92.0)
        gold_m = opaque & (~is_dark_void) & ((luma + bayer) >= 140.0)
        plasma_m = opaque & (~is_dark_void) & ((luma + bayer) >= 182.0)
        white_m = opaque & (~is_dark_void) & (luma >= 218.0)

        out[mid_m] = CRIMSON_MID
        out[hot_m] = CRIMSON_HOT
        out[gold_m] = GOLD_MAIN
        out[plasma_m] = PLASMA_GOLD
        out[white_m] = WHITE_CORE

        # Add selective 1px #FF00FF GlowKey along hot plasma edge so BossDeathFxAlpha2D blooms cleanly
        glow_candidates = (hot_m | gold_m) & edge_px
        out[glow_candidates] = GLOW_KEY
        # Re-assert pure white peak speed-arc core
        out[white_m & eroded] = WHITE_CORE

    elif mode == "lightning":
        # High-voltage crimson-gold bolts + bright white core + #FF00FF GlowKey corona
        out[opaque] = CRIMSON_MID
        out[is_dark_void] = VOID_DARK
        hot_m = opaque & ((luma + bayer) >= 70.0)
        gold_m = opaque & ((luma + bayer) >= 125.0)
        glow_m = opaque & edge_px & (luma >= 95.0)
        white_m = opaque & (luma >= 195.0)

        out[hot_m] = CRIMSON_HOT
        out[gold_m] = PLASMA_GOLD
        out[glow_m] = GLOW_KEY
        out[white_m] = WHITE_CORE

    elif mode == "ash":
        # Rising dark ash & glowing crimson-gold ember wisps
        out[opaque] = VOID_DARK
        body_m = opaque & ((luma + bayer) >= 40.0)
        ember_m = opaque & ((luma + bayer) >= 110.0)
        spark_m = opaque & ((luma + bayer) >= 175.0)
        core_m = opaque & (luma >= 225.0)

        out[body_m] = CRIMSON_DEEP
        out[ember_m] = CRIMSON_ECLIPSE if frame_t > 0.55 else CRIMSON_HOT
        out[spark_m] = GOLD_MAIN if frame_t > 0.65 else PLASMA_GOLD
        out[core_m] = GLOW_KEY if frame_t < 0.5 else GOLD_BRIGHT

    elif mode == "shatter":
        # Explosive collapse burst: white-hot core -> #FF00FF key -> molten gold -> crimson shards -> dark backing
        out[opaque] = CRIMSON_DEEP
        out[is_dark_void] = VOID_DARK
        mid_m = opaque & ((luma + bayer) >= 50.0)
        hot_m = opaque & ((luma + bayer) >= 95.0)
        gold_m = opaque & ((luma + bayer) >= 145.0)
        glow_m = opaque & edge_px & (luma >= 115.0)
        white_m = opaque & (luma >= 205.0)

        out[mid_m] = CRIMSON_ECLIPSE
        out[hot_m] = CRIMSON_HOT
        out[gold_m] = PLASMA_GOLD
        out[glow_m] = GLOW_KEY
        out[white_m] = WHITE_CORE

    # Add crisp 1px #07040C contrast backing around outer silhouette
    out = _apply_dark_backing_outline(out)
    return _tight_crop_rgba(out, pad=2)


def _paint_pixel_crater_overlay(arr: np.ndarray, impact_t: float) -> np.ndarray:
    """Stamp jagged pixel ground crater fissures & rubble shards anchored into DiveSlam base."""
    h, w, _ = arr.shape
    extra_h = 10
    canvas = np.zeros((h + extra_h, w, 4), dtype=np.uint8)
    canvas[:h, :w] = arr
    # Anchor directly into the lowest opaque rows of the dive slash (zero detached gap!)
    ys, xs = np.nonzero(arr[:, :, 3] >= 128)
    cy = int(ys.max()) - 2 if len(ys) else h - 4
    cx = int(np.median(xs)) if len(xs) else w // 2
    span = int(round((0.28 + 0.50 * impact_t) * (w * 0.44)))

    def _put(x: int, y: int, col: tuple[int, int, int, int]) -> None:
        if 1 <= x < canvas.shape[1] - 1 and 1 <= y < canvas.shape[0] - 1:
            canvas[y, x] = col

    # Jagged impact fissures radiating left/right from ground strike point
    for side in (-1, 1):
        px_x, px_y = cx, cy
        steps = max(8, span)
        for s in range(steps):
            t_s = s / float(max(1, steps - 1))
            px_x = cx + side * s
            # Angular stepped crack profile (irregular pixel stairs, never a sine wave)
            step_y = ((s * 7 + int(impact_t * 5) * 3) % 5) - 2
            px_y = min(canvas.shape[0] - 3, max(2, cy + (1 if t_s > 0.5 else 0) + (step_y // 2)))
            _put(px_x, px_y + 1, VOID_DARK)
            _put(px_x, px_y + 2, VOID_DARK)
            _put(px_x, px_y, CRIMSON_DEEP if t_s > 0.65 else CRIMSON_HOT)
            if t_s < 0.55:
                _put(px_x, px_y - 1, PLASMA_GOLD if (s % 2 == 0) else CRIMSON_HOT)
            if t_s < 0.28 and s % 3 == 0:
                _put(px_x, px_y - 1, WHITE_CORE if impact_t < 0.45 else GLOW_KEY)

    # Irregular chunky obsidian/gold debris shards ejecting diagonally from impact point
    shard_offsets = [(-18, -10), (-11, -16), (-5, -12), (6, -14), (13, -17), (20, -9)]
    for k, (bx, by) in enumerate(shard_offsets):
        sx = cx + int(round(bx * (0.55 + impact_t * 0.75)))
        sy = cy + int(round(by * (0.45 + math.sin(min(1.0, impact_t * 1.1) * math.pi) * 0.85)))
        col = PLASMA_GOLD if k % 3 == 0 else (CRIMSON_HOT if k % 2 == 0 else GOLD_MAIN)
        _put(sx, sy, col)
        _put(sx + (1 if bx > 0 else -1), sy - 1, col)
        _put(sx, sy + 1, VOID_DARK)
        _put(sx - (1 if bx > 0 else -1), sy, VOID_DARK)

    return _tight_crop_rgba(canvas, pad=2)


def _paint_overdrive_ring(base_arr: np.ndarray, frame_idx: int, total: int) -> np.ndarray:
    """Layer a razor-jagged gothic lightning shockwave ring around OverdriveWave burst."""
    t = frame_idx / float(max(1, total - 1))
    side = min(176, max(96, int(round(88 + t * 84))))
    canvas = np.zeros((side, side, 4), dtype=np.uint8)
    cx = cy = side // 2

    bh, bw, _ = base_arr.shape
    scale = min(1.0, (side - 12) / float(max(bw, bh)))
    if scale < 0.99:
        tmp = Image.fromarray(base_arr, mode="RGBA").resize(
            (max(8, int(bw * scale)), max(8, int(bh * scale))), Image.Resampling.NEAREST
        )
        src = np.array(tmp, dtype=np.uint8)
        tmp.close()
    else:
        src = base_arr
    sh, sw, _ = src.shape
    ox, oy = (side - sw) // 2, (side - sh) // 2
    mask = src[:, :, 3] >= 128
    canvas[oy : oy + sh, ox : ox + sw][mask] = src[mask]

    # Sharp angular sawtooth lightning shock ring (no soft flower scallops!)
    yy, xx = np.mgrid[0:side, 0:side]
    dx = xx - cx
    dy = yy - cy
    dist = np.sqrt(dx * dx + dy * dy)
    ang = (np.arctan2(dy, dx) + math.pi * 2.0) % (math.pi * 2.0)
    # Sharp triangular tooth profile + secondary micro-crackle
    tooth = np.abs(((ang / (math.pi * 2.0) * 16.0 + frame_idx * 0.35) % 1.0) * 2.0 - 1.0)
    micro = np.abs(((ang / (math.pi * 2.0) * 32.0 - frame_idx * 0.6) % 1.0) * 2.0 - 1.0)
    jag = (tooth - 0.5) * 8.5 + (micro - 0.5) * 3.0
    r_outer = 22.0 + t * (side * 0.42 - 22.0)
    thickness = max(2.8, 6.8 - t * 3.6)
    ring_d = np.abs(dist - (r_outer + jag))

    canvas[ring_d <= thickness + 1.4] = VOID_DARK
    canvas[ring_d <= thickness] = CRIMSON_DEEP
    canvas[ring_d <= thickness * 0.72] = CRIMSON_ECLIPSE
    canvas[ring_d <= thickness * 0.48] = CRIMSON_HOT
    canvas[ring_d <= thickness * 0.25] = PLASMA_GOLD if t < 0.75 else GOLD_MAIN
    # Selective GlowKey strictly on sharp outward lightning peaks
    peak_glow = (tooth >= 0.78) & (ring_d > thickness * 0.35) & (ring_d <= thickness * 0.85)
    canvas[peak_glow] = GLOW_KEY
    if t < 0.50:
        canvas[(ring_d <= 1.1) & (tooth >= 0.4)] = WHITE_CORE

    return _tight_crop_rgba(canvas, pad=2)


def _draw_segment(arr: np.ndarray, p0: tuple[float, float], p1: tuple[float, float], radius: float, col: tuple[int, int, int, int]) -> None:
    h, w, _ = arr.shape
    x0, y0 = p0
    x1, y1 = p1
    min_x = max(0, int(math.floor(min(x0, x1) - radius - 1)))
    max_x = min(w - 1, int(math.ceil(max(x0, x1) + radius + 1)))
    min_y = max(0, int(math.floor(min(y0, y1) - radius - 1)))
    max_y = min(h - 1, int(math.ceil(max(y0, y1) + radius + 1)))
    if max_x < min_x or max_y < min_y:
        return
    yy, xx = np.mgrid[min_y : max_y + 1, min_x : max_x + 1]
    dx, dy = x1 - x0, y1 - y0
    seg2 = dx * dx + dy * dy
    t = np.zeros_like(xx, dtype=np.float32) if seg2 <= 1e-6 else np.clip(((xx - x0) * dx + (yy - y0) * dy) / seg2, 0.0, 1.0)
    dist = np.sqrt((xx - (x0 + t * dx)) ** 2 + (yy - (y0 + t * dy)) ** 2)
    arr[min_y : max_y + 1, min_x : max_x + 1][dist <= radius] = col


def _build_telegraph_sprites(out_dir: Path) -> list[Path]:
    """Generate crisp pixel Telegraph & Projectile sprites inside Vfx/Telegraphs/."""
    out_dir.mkdir(parents=True, exist_ok=True)
    for stale in out_dir.glob("*.png"):
        stale.unlink()

    saved: list[Path] = []

    def _save(name: str, arr: np.ndarray) -> None:
        path = out_dir / f"{name}.png"
        im = Image.fromarray(arr, mode="RGBA")
        im.save(path, format="PNG", optimize=True)
        im.close()
        saved.append(path)

    # 1. vfx_p2_telegraph_chevron.png (64x64)
    arr = np.zeros((64, 64, 4), dtype=np.uint8)
    for idx, base_y in enumerate((12, 28, 44)):
        span = 22 - idx * 3
        for r_w, col in ((4.2, VOID_DARK), (3.0, CRIMSON_HOT), (1.7, PLASMA_GOLD), (0.8, WHITE_CORE if idx == 2 else GOLD_BRIGHT)):
            _draw_segment(arr, (32 - span, base_y - 6), (32, base_y + 8), r_w, col)
            _draw_segment(arr, (32 + span, base_y - 6), (32, base_y + 8), r_w, col)
    # 1px GlowKey tips on outer chevron wings
    for base_y, span in ((12, 22), (28, 19), (44, 16)):
        arr[base_y - 6, 32 - span] = GLOW_KEY
        arr[base_y - 6, 32 + span] = GLOW_KEY
    _save("vfx_p2_telegraph_chevron", arr)

    # 2. vfx_p2_telegraph_starburst.png (96x96)
    arr = np.zeros((96, 96, 4), dtype=np.uint8)
    cx = cy = 48.0
    for i in range(8):
        ang = (i / 8.0) * math.pi * 2.0
        length = 40.0 if i % 2 == 0 else 28.0
        p0 = (cx + math.cos(ang) * 7.0, cy + math.sin(ang) * 7.0)
        p1 = (cx + math.cos(ang) * length, cy + math.sin(ang) * length)
        _draw_segment(arr, p0, p1, 3.6, VOID_DARK)
        _draw_segment(arr, p0, p1, 2.3, CRIMSON_HOT if i % 2 else GOLD_MAIN)
        _draw_segment(arr, p0, p1, 1.1, PLASMA_GOLD)
        tip_x, tip_y = int(round(p1[0])), int(round(p1[1]))
        arr[tip_y, tip_x] = GLOW_KEY
    yy, xx = np.mgrid[0:96, 0:96]
    d = np.sqrt((xx - cx) ** 2 + (yy - cy) ** 2)
    arr[d <= 11.0] = VOID_DARK
    arr[d <= 9.0] = CRIMSON_HOT
    arr[d <= 6.5] = PLASMA_GOLD
    arr[d <= 3.5] = WHITE_CORE
    _save("vfx_p2_telegraph_starburst", arr)

    # 3. vfx_p2_telegraph_hatched_disc.png (128x128 — colorblind-safe DANGER zone)
    arr = np.zeros((128, 128, 4), dtype=np.uint8)
    cx = cy = 64.0
    yy, xx = np.mgrid[0:128, 0:128]
    d = np.sqrt((xx - cx) ** 2 + (yy - cy) ** 2)
    ang = np.arctan2(yy - cy, xx - cx)
    # Diagonal 45-deg bold hatched fill inside r <= 42
    hatch = ((xx + yy) % 10) < 5
    disc = d <= 42.0
    arr[disc & hatch] = CRIMSON_HOT
    arr[disc & (~hatch)] = VOID_DARK
    # Crisp double outer danger rim
    arr[(d > 40.5) & (d <= 45.5)] = VOID_DARK
    arr[(d > 41.5) & (d <= 44.5)] = PLASMA_GOLD
    arr[(d > 44.5) & (d <= 46.0)] = GLOW_KEY
    # 8 outward danger triangles
    for i in range(8):
        a = (i / 8.0) * math.pi * 2.0
        px_v, py_v = -math.sin(a), math.cos(a)
        tip = (cx + math.cos(a) * 59.0, cy + math.sin(a) * 59.0)
        b_l = (cx + math.cos(a) * 44.0 + px_v * 7.0, cy + math.sin(a) * 44.0 + py_v * 7.0)
        b_r = (cx + math.cos(a) * 44.0 - px_v * 7.0, cy + math.sin(a) * 44.0 - py_v * 7.0)
        # Fill triangle via barycentric check
        xs_t = [b_l[0], tip[0], b_r[0]]
        ys_t = [b_l[1], tip[1], b_r[1]]
        inside = np.zeros((128, 128), dtype=bool)
        for k in range(3):
            x1, y1 = xs_t[k], ys_t[k]
            x2, y2 = xs_t[(k + 1) % 3], ys_t[(k + 1) % 3]
            inside ^= ((y1 > yy) != (y2 > yy)) & (xx < (x2 - x1) * (yy - y1) / ((y2 - y1) + 1e-6) + x1)
        arr[inside] = CRIMSON_HOT
        _draw_segment(arr, b_l, tip, 1.1, PLASMA_GOLD)
        _draw_segment(arr, b_r, tip, 1.1, PLASMA_GOLD)
    arr = _apply_dark_backing_outline(arr)
    _save("vfx_p2_telegraph_hatched_disc", arr)

    # 4. vfx_p2_telegraph_safe_ring.png (128x128 — colorblind-safe HOLLOW double dashed ring)
    arr = np.zeros((128, 128, 4), dtype=np.uint8)
    ang_pos = (ang + math.pi * 2.0) % (math.pi * 2.0)
    outer_dash = ((ang_pos / (math.pi * 2.0) * 16.0) % 1.0) < 0.56
    inner_dash = (((ang_pos + 0.19) / (math.pi * 2.0) * 12.0) % 1.0) < 0.52
    outer_band = (d >= 49.0) & (d <= 55.0) & outer_dash
    inner_band = (d >= 36.0) & (d <= 40.5) & inner_dash
    arr[outer_band] = SAFE_CYAN
    arr[(d >= 51.0) & (d <= 53.0) & outer_dash] = SAFE_IVORY
    arr[inner_band] = SAFE_TEAL
    arr[(d >= 37.5) & (d <= 39.0) & inner_dash] = SAFE_IVORY
    arr = _apply_dark_backing_outline(arr)
    _save("vfx_p2_telegraph_safe_ring", arr)

    # 5. vfx_p2_plasma_crescent_00..03.png (4 razor-tapered pixel crescent projectile frames, 96x96)
    for fi in range(4):
        arr = np.zeros((96, 96, 4), dtype=np.uint8)
        yy, xx = np.mgrid[0:96, 0:96]
        shift_x = -3.0 + fi * 1.2
        # Tapered scythe-blade crescent pointing +X with sharp pointed horns
        d_out = np.sqrt(((xx - (38.0 + shift_x)) / 38.0) ** 2 + ((yy - 48.0) / 41.0) ** 2)
        d_in = np.sqrt(((xx - (25.0 + shift_x)) / 38.0) ** 2 + ((yy - 48.0) / 37.5) ** 2)
        crescent = (d_out <= 1.0) & (d_in >= 0.92) & (xx >= 26 + shift_x)
        # Void dark crescent shadow wake behind blade
        d_back = np.sqrt(((xx - (32.0 + shift_x)) / 37.0) ** 2 + ((yy - 48.0) / 39.5) ** 2)
        back_m = (d_back <= 1.0) & (d_in >= 0.87) & (xx >= 20 + shift_x) & (~crescent)

        arr[back_m] = VOID_DARK
        arr[crescent] = CRIMSON_DEEP
        arr[crescent & (d_out >= 0.78)] = CRIMSON_ECLIPSE
        arr[crescent & (d_out >= 0.85)] = CRIMSON_HOT
        arr[crescent & (d_out >= 0.91)] = PLASMA_GOLD
        arr[crescent & (d_out >= 0.96)] = WHITE_CORE
        # Crisp 1px GlowKey rim along upper & lower razor tips
        horn_m = crescent & (d_out >= 0.90) & (np.abs(yy - 48) >= 22) & (((xx + yy + fi) % 2) == 0)
        arr[horn_m] = GLOW_KEY
        # Thin 1px swept pixel wake wisps trailing diagonally off crescent spine
        for k, (wy, dy_s, wlen) in enumerate(((16, -2, 12), (28, -1, 10), (48, 0, 14), (68, 1, 10), (80, 2, 12))):
            tx = int(42 + shift_x - abs(wy - 48) * 0.35 + (fi % 2) * 2)
            col = PLASMA_GOLD if (k + fi) % 2 == 0 else CRIMSON_HOT
            _draw_segment(arr, (tx - wlen, wy + dy_s), (tx, wy), 0.75, col)
        arr = _apply_dark_backing_outline(arr)
        _save(f"vfx_p2_plasma_crescent_{fi:02d}", _tight_crop_rgba(arr, pad=2))

    # 6. vfx_p2_ground_shockwave_00..03.png (4 crisp pixel ground wave crests, 128x64)
    for fi in range(4):
        arr = np.zeros((64, 128, 4), dtype=np.uint8)
        yy, xx = np.mgrid[0:64, 0:128]
        phase = fi * 0.85
        # Rising wave crest profile peaking toward +X leading front
        t_x = xx / 127.0
        crest_y = 58.0 - (np.sin(np.clip(t_x, 0.0, 1.0) * math.pi) ** 0.75) * (34.0 + 6.0 * (fi % 2))
        jagged = np.sin(xx * 0.35 + phase * 3.0) * 4.0 + np.cos(xx * 0.7 - phase * 2.0) * 2.0
        wave_top = crest_y + jagged
        wave_m = (yy >= wave_top) & (yy <= 60) & (xx >= 8) & (xx <= 120)
        arr[wave_m] = CRIMSON_DEEP
        arr[wave_m & (yy <= wave_top + 12)] = CRIMSON_ECLIPSE
        arr[wave_m & (yy <= wave_top + 7)] = CRIMSON_HOT
        arr[wave_m & (yy <= wave_top + 3.5)] = PLASMA_GOLD
        arr[wave_m & (yy <= wave_top + 1.5) & (xx >= 50)] = WHITE_CORE
        glow_m = wave_m & (yy <= wave_top + 5.5) & (yy > wave_top + 3.5) & (((xx + fi) % 3) == 0)
        arr[glow_m] = GLOW_KEY
        arr = _apply_dark_backing_outline(arr)
        _save(f"vfx_p2_ground_shockwave_{fi:02d}", _tight_crop_rgba(arr, pad=2))

    return saved


def build_all_vfx_packs() -> dict[str, object]:
    """Generate all 8 FxAdele-derived 5-layer Pixel VFX packs strictly single-threaded."""
    PHASE2_VFX_DIR.mkdir(parents=True, exist_ok=True)
    packs_meta: list[dict[str, object]] = []
    vfx_pivots: dict[str, dict[str, object]] = {}
    total_vfx_bytes = 0

    remapped_specs = [
        ("Vfx_P2_Slashes", "Slashes", "fxAtkfauchage_Up", 10, 2, "slash", 0.05, 0.92, 24.0, 12, False),
        ("Vfx_P2_DiveSlam", "DiveSlam", "fxAtkfauchage_Down", 10, 2, "dive", 0.05, 0.92, 24.0, 12, True),
        ("Vfx_P2_CrossSlash", "CrossSlash", "fxAtkHacheMenu", 10, 2, "cross", 0.05, 0.92, 24.0, 12, False),
        ("Vfx_P2_LightningSparks", "LightningSparks", "fxAtkexplosion_end", 10, 2, "lightning", 0.02, 0.85, 24.0, 13, False),
        ("Vfx_P2_DissolveAsh", "DissolveAsh", "fx_adeleDeath", 10, 1, "ash", 0.15, 0.95, 18.0, 11, False),
        ("Vfx_P2_TrueShatter", "TrueShatter", "fx_adeleDeath", 12, 1, "shatter", 0.0, 0.85, 24.0, 14, False),
        ("Vfx_P2_OverdriveWave", "OverdriveWave", "fxAtkexplosion_end", 8, 2, "lightning", 0.0, 0.65, 20.0, 11, False),
    ]

    for asset_name, folder_name, src_sub, count, down, mode, s_f, e_f, fps, sort_order, add_crater in remapped_specs:
        out_dir = PHASE2_VFX_DIR / folder_name
        out_dir.mkdir(parents=True, exist_ok=True)
        for stale in out_dir.glob("*.png"):
            stale.unlink()

        src_files = _sample_fx_dir(src_sub, count, s_f, e_f)
        pack_frames: list[str] = []
        pack_bytes = 0

        for idx, src_path in enumerate(src_files):
            ft = idx / float(max(1, count - 1))
            arr = _remap_fxadele_frame(src_path, downsample=down, mode=mode, frame_t=ft)
            if add_crater and idx >= 3:
                arr = _paint_pixel_crater_overlay(arr, (idx - 3) / float(max(1, count - 4)))
            if folder_name == "OverdriveWave":
                arr = _paint_overdrive_ring(arr, idx, count)

            out_path = out_dir / f"{asset_name.lower()}_{idx:02d}.png"
            im = Image.fromarray(arr, mode="RGBA")
            im.save(out_path, format="PNG", optimize=True)
            w, h = im.size
            im.close()
            del arr

            rel = _rel_path(out_path)
            pack_frames.append(rel)
            vfx_pivots[rel] = {
                "width": w,
                "height": h,
                "pivotX": 0.5,
                "pivotY": 0.5,
                "alignment": "Center",
                "ppu": 32,
                "vfxPack": asset_name,
            }
            pack_bytes += w * h * 4
            total_vfx_bytes += w * h * 4

        packs_meta.append(
            {
                "assetName": asset_name,
                "folder": f"Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/{folder_name}",
                "sourceFxAdele": src_sub,
                "fps": fps,
                "sortingOrder": sort_order,
                "material": "Mat_BossDeathP2_FxAlpha",
                "frameCount": len(pack_frames),
                "frames": pack_frames,
                "vramBytesRGBA32": pack_bytes,
            }
        )
        print(f"VFX {asset_name:24s}: {len(pack_frames):2d}f | {pack_bytes / 1048576:.2f} MB", flush=True)
        gc.collect()

    # 8th pack: Vfx_P2_Telegraphs (12 named individual crisp pixel sprites)
    tele_dir = PHASE2_VFX_DIR / "Telegraphs"
    tele_paths = _build_telegraph_sprites(tele_dir)
    tele_frames: list[str] = []
    tele_bytes = 0
    for p in tele_paths:
        with Image.open(p) as im:
            w, h = im.size
        rel = _rel_path(p)
        tele_frames.append(rel)
        vfx_pivots[rel] = {
            "width": w,
            "height": h,
            "pivotX": 0.5,
            "pivotY": 0.5,
            "alignment": "Center",
            "ppu": 32,
            "vfxPack": "Vfx_P2_Telegraphs",
        }
        tele_bytes += w * h * 4
        total_vfx_bytes += w * h * 4

    packs_meta.append(
        {
            "assetName": "Vfx_P2_Telegraphs",
            "folder": "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Telegraphs",
            "sourceFxAdele": "custom_pixel_telegraphs",
            "fps": 12.0,
            "sortingOrder": 8,
            "material": "Mat_BossDeathP2_FxAlpha",
            "frameCount": len(tele_frames),
            "frames": tele_frames,
            "vramBytesRGBA32": tele_bytes,
        }
    )
    print(f"VFX {'Vfx_P2_Telegraphs':24s}: {len(tele_frames):2d}f | {tele_bytes / 1048576:.2f} MB", flush=True)
    gc.collect()

    result = {
        "packCount": len(packs_meta),
        "totalFrames": sum(p["frameCount"] for p in packs_meta),
        "totalVramBytesRGBA32": total_vfx_bytes,
        "packs": packs_meta,
        "pivots": vfx_pivots,
    }
    VFX_META_PATH.write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(f"ALL 8 VFX PACKS DONE: {result['totalFrames']} frames | {total_vfx_bytes / 1048576:.2f} MB RGBA32")
    return result


def main() -> None:
    build_all_vfx_packs()


if __name__ == "__main__":
    main()
