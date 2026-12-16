"""Pixel-exact Phase 2 remodeling core for Boss Death (Storm-Crowned Eclipse).

Strictly single-threaded (zero multiprocessing / ThreadPoolExecutor) for OOM hygiene.
Preserves design/art/anchors/anchor_death_phase2_idle.png at strict 1:1 native 32 PPU Point scale:
- Extracts the 5-prong Storm Crown AND left/right spiked crimson-gold pauldrons + normals
  directly from the approved idle anchor.
- Tracks skull/brow and head/torso tilt across the full sprite bbox (with per-clip temporal
  fallback for occluded frames such as lanceFauxDash_charge or stun).
- Composites rotated pauldrons at (skull_cx +/- shoulderOffset, brow_y + 10), adds 1px
  crown crackle on charge/attack/overdrive frames and 1px scorched-gold lower cloak hem tips.
- Tight-crops every frame to opaque bbox + 2px pad (enclosing Adele's exact footY center pivot
  so Unity SpriteAlignment.Custom normalized pivot stays within [0, 1] with 0.0px drift).
- Enforces binary alpha (0 or 255) on both albedo and paired *_normal.png maps.
"""

from __future__ import annotations

import argparse
import gc
import math
import random
import re
from collections import deque
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable, Sequence

from PIL import Image, ImageChops, ImageDraw, ImageFont


ROOT = Path(__file__).resolve().parents[2]
ADELE_DIR = ROOT / "Assets/_Project/Art/Characters/Bosses/Death/Adele"
ANCHOR_DIR = ROOT / "design/art/anchors"
PHASE2_DIR = ROOT / "Assets/_Project/Art/Characters/Bosses/Death/Phase2"
FRAMES_DIR = PHASE2_DIR / "Frames"
CONTACT_DIR = ROOT / "production/qa/evidence/story-boss-death-phase2/anim_contacts"

TRANSPARENT = (0, 0, 0, 0)
FLAT_NORMAL = (128, 128, 255, 0)

BONE = (212, 222, 255)
BONE_SHADOW = (97, 84, 162)
BONE_SHADOW_SOURCE = (85, 64, 137)
BONE_BLUE_SHADOW = (157, 166, 212)
SCYTHE_IVORY_SOURCE = (202, 215, 181)
SCYTHE_SHADOW_SOURCE = (142, 132, 109)
SCYTHE_IVORY = (220, 215, 196)
SCYTHE_SHADOW = (152, 138, 118)
SOCKET = (4, 2, 25)
INK = (13, 10, 14)
GOLD = (217, 167, 74)
BRONZE = (110, 75, 40)
PLASMA_GOLD = (255, 204, 122)
STORM_CRIMSON = (242, 71, 71)
ECLIPSE_RED = (209, 47, 63)

HAT_SOURCE = {(75, 17, 96), (105, 34, 127)}
PURPLE_SOURCE = {
    (43, 11, 61),
    (53, 16, 78),
    (75, 17, 96),
    (105, 34, 127),
}
PURPLE_TARGET = {
    (43, 11, 61): (46, 14, 27),
    (53, 16, 78): (72, 20, 36),
    (75, 17, 96): (105, 24, 42),
    (105, 34, 127): (148, 32, 54),
}
PURPLE_LUMA = tuple(
    (0.299 * r + 0.587 * g + 0.114 * b, target)
    for (r, g, b), target in PURPLE_TARGET.items()
)
CLOAK_COLORS = set(PURPLE_TARGET.values()) | {(118, 22, 42)}
PRESERVED_BONE = {BONE, BONE_SHADOW, BONE_BLUE_SHADOW}
SCYTHE_COLORS = {SCYTHE_IVORY, SCYTHE_SHADOW}
PHASE2_PALETTE = (
    CLOAK_COLORS
    | PRESERVED_BONE
    | SCYTHE_COLORS
    | {INK, BRONZE, GOLD, PLASMA_GOLD, STORM_CRIMSON, ECLIPSE_RED}
)

# Anchor skull brow reference in design/art/anchors/anchor_death_phase2_idle.png (165x179)
ANCHOR_SKULL_CX = 81
ANCHOR_BROW_Y = 37


@dataclass(frozen=True)
class PauldronPatch:
    albedo: Image.Image
    normal: Image.Image
    seat_local: tuple[int, int]
    offset_from_brow: tuple[int, int]


def _rgba(path_or_image: str | Path | Image.Image) -> Image.Image:
    if isinstance(path_or_image, Image.Image):
        return path_or_image.convert("RGBA")
    with Image.open(path_or_image) as img:
        return img.convert("RGBA")


def _binary_rgba(image: Image.Image, transparent_fill: tuple[int, int, int, int] = TRANSPARENT) -> Image.Image:
    image = image.convert("RGBA")
    out = Image.new("RGBA", image.size, transparent_fill)
    out.info.update(image.info)
    src = image.load()
    dst = out.load()
    for y in range(image.height):
        for x in range(image.width):
            r, g, b, a = src[x, y]
            if a >= 128:
                dst[x, y] = (r, g, b, 255)
    return out


def _opaque_bbox(image: Image.Image) -> tuple[int, int, int, int] | None:
    alpha = image.getchannel("A")
    return alpha.point(lambda value: 255 if value >= 128 else 0).getbbox()


def _components(mask: list[list[bool]], connectivity: int = 8) -> list[list[tuple[int, int]]]:
    height = len(mask)
    width = len(mask[0]) if height else 0
    seen = [[False] * width for _ in range(height)]
    if connectivity == 4:
        offsets = ((-1, 0), (1, 0), (0, -1), (0, 1))
    else:
        offsets = tuple(
            (dx, dy)
            for dy in (-1, 0, 1)
            for dx in (-1, 0, 1)
            if dx or dy
        )

    result: list[list[tuple[int, int]]] = []
    for y in range(height):
        for x in range(width):
            if not mask[y][x] or seen[y][x]:
                continue
            seen[y][x] = True
            queue = deque([(x, y)])
            component: list[tuple[int, int]] = []
            while queue:
                cx, cy = queue.popleft()
                component.append((cx, cy))
                for dx, dy in offsets:
                    nx, ny = cx + dx, cy + dy
                    if 0 <= nx < width and 0 <= ny < height and mask[ny][nx] and not seen[ny][nx]:
                        seen[ny][nx] = True
                        queue.append((nx, ny))
            result.append(component)
    return result


def _is_purple(pixel: tuple[int, int, int, int]) -> bool:
    r, g, b, a = pixel
    if a < 128 or (r, g, b) in PRESERVED_BONE or (r, g, b) == BONE_SHADOW_SOURCE:
        return False
    return b > g + 8 and r < 145


def _rotate_normal_vectors(normal_img: Image.Image, angle_deg: float) -> Image.Image:
    """Rotate tangent-space normal RGB vectors (+Y up) by CCW angle_deg."""
    if abs(angle_deg) < 0.01:
        return normal_img
    out = normal_img.copy()
    px = out.load()
    rad = math.radians(angle_deg)
    co, si = math.cos(rad), math.sin(rad)
    for y in range(out.height):
        for x in range(out.width):
            r, g, b, a = px[x, y]
            if a < 128:
                px[x, y] = FLAT_NORMAL
                continue
            nx = (r - 127.5) / 127.5
            ny = (g - 127.5) / 127.5
            nz = (b - 127.5) / 127.5
            rx = co * nx - si * ny
            ry = si * nx + co * ny
            length = math.sqrt(rx * rx + ry * ry + nz * nz)
            if length > 1e-6:
                rx, ry, nz = rx / length, ry / length, nz / length
            px[x, y] = (
                max(0, min(255, round((rx * 0.5 + 0.5) * 255.0))),
                max(0, min(255, round((ry * 0.5 + 0.5) * 255.0))),
                max(0, min(255, round((nz * 0.5 + 0.5) * 255.0))),
                255,
            )
    return out


def _flip_normal_x(normal_img: Image.Image) -> Image.Image:
    out = normal_img.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
    px = out.load()
    for y in range(out.height):
        for x in range(out.width):
            r, g, b, a = px[x, y]
            if a < 128:
                px[x, y] = FLAT_NORMAL
            else:
                px[x, y] = (255 - r, g, b, 255)
    return out


def extract_storm_crown_patch(
    anchor_path: str | Path,
    anchor_norm_path: str | Path,
) -> tuple[Image.Image, Image.Image]:
    """Extract non-bone opaque 5-prong Storm Crown pixels + normals from the approved anchor."""
    anchor = _rgba(anchor_path)
    normal = _rgba(anchor_norm_path)
    if anchor.size != normal.size:
        raise ValueError("Crown anchor and normal map sizes differ")

    crown_mask = [[False] * anchor.width for _ in range(anchor.height)]
    pixels = anchor.load()
    for y in range(15, min(36, anchor.height - 1) + 1):
        for x in range(68, min(96, anchor.width - 1) + 1):
            r, g, b, a = pixels[x, y]
            if a >= 128 and (r, g, b) not in PRESERVED_BONE:
                crown_mask[y][x] = True
    selected = max(_components(crown_mask), key=len, default=[])
    if not selected:
        raise ValueError("Storm crown anchor patch is empty")

    min_x = min(x for x, _ in selected)
    max_x = max(x for x, _ in selected)
    min_y = min(y for _, y in selected)
    max_y = max(y for _, y in selected)
    size = (max_x - min_x + 1, max_y - min_y + 1)
    crown = Image.new("RGBA", size, TRANSPARENT)
    crown_normal = Image.new("RGBA", size, FLAT_NORMAL)
    crown_px = crown.load()
    crown_norm_px = crown_normal.load()
    normal_px = normal.load()
    for x, y in selected:
        crown_px[x - min_x, y - min_y] = (*pixels[x, y][:3], 255)
        crown_norm_px[x - min_x, y - min_y] = (*normal_px[x, y][:3], 255)
    anchor.close()
    normal.close()
    return crown, crown_normal


def extract_pauldron_patches(
    anchor_path: str | Path,
    anchor_norm_path: str | Path,
) -> tuple[PauldronPatch, PauldronPatch]:
    """Extract left and right spiked crimson-gold pauldrons + normals from the approved anchor."""
    anchor = _rgba(anchor_path)
    normal = _rgba(anchor_norm_path)
    if anchor.size != normal.size:
        raise ValueError("Pauldron anchor and normal map sizes differ")

    pixels = anchor.load()
    normal_px = normal.load()

    def _build_side(
        x_range: range,
        y_range: range,
        seat_anchor_xy: tuple[int, int],
        exclude_left_sleeve: bool,
    ) -> PauldronPatch:
        mask = [[False] * anchor.width for _ in range(anchor.height)]
        for y in y_range:
            if not (0 <= y < anchor.height):
                continue
            for x in x_range:
                if not (0 <= x < anchor.width):
                    continue
                r, g, b, a = pixels[x, y]
                if a < 128 or (r, g, b) in PRESERVED_BONE:
                    continue
                if exclude_left_sleeve and y >= 52 and x <= 59:
                    continue
                mask[y][x] = True

        selected = max(_components(mask), key=len, default=[])
        if not selected:
            raise ValueError("Extracted pauldron patch is empty")

        min_x = min(x for x, _ in selected)
        max_x = max(x for x, _ in selected)
        min_y = min(y for _, y in selected)
        max_y = max(y for _, y in selected)
        # Pad 1px so we can add crisp #0D0A0E ink along inner bevel without clipping
        size = (max_x - min_x + 3, max_y - min_y + 3)
        patch = Image.new("RGBA", size, TRANSPARENT)
        patch_norm = Image.new("RGBA", size, FLAT_NORMAL)
        p_px = patch.load()
        pn_px = patch_norm.load()
        for x, y in selected:
            lx, ly = x - min_x + 1, y - min_y + 1
            rgb = pixels[x, y][:3]
            if rgb not in PHASE2_PALETTE:
                rgb = (105, 24, 42)
            p_px[lx, ly] = (*rgb, 255)
            pn_px[lx, ly] = (*normal_px[x, y][:3], 255)

        # Crisp 1px #0D0A0E ink edge on upper/outer silhouette border adjacent to gold/crimson
        # Keep minimal so silhouette matches anchor cleanly while reading crisp over cloak
        ink_points: list[tuple[int, int]] = []
        for ly in range(1, size[1] - 1):
            for lx in range(1, size[0] - 1):
                if p_px[lx, ly][3] >= 128:
                    continue
                below_gold = p_px[lx, ly + 1][3] >= 128 and p_px[lx, ly + 1][:3] in {GOLD, PLASMA_GOLD}
                above_gold = p_px[lx, ly - 1][3] >= 128 and p_px[lx, ly - 1][:3] in {GOLD, PLASMA_GOLD, BRONZE}
                if above_gold and not below_gold:
                    ink_points.append((lx, ly))
        for lx, ly in ink_points:
            p_px[lx, ly] = (*INK, 255)
            pn_px[lx, ly] = (128, 128, 255, 255)

        seat_local = (seat_anchor_xy[0] - min_x + 1, seat_anchor_xy[1] - min_y + 1)
        offset_from_brow = (seat_anchor_xy[0] - ANCHOR_SKULL_CX, seat_anchor_xy[1] - ANCHOR_BROW_Y)
        return PauldronPatch(patch, patch_norm, seat_local, offset_from_brow)

    left = _build_side(range(50, 73), range(37, 56), (ANCHOR_SKULL_CX - 11, ANCHOR_BROW_Y + 10), True)
    right = _build_side(range(87, 105), range(37, 53), (ANCHOR_SKULL_CX + 10, ANCHOR_BROW_Y + 10), False)
    anchor.close()
    normal.close()
    return left, right


def estimate_hat_tilt_deg(orig_rgba: Image.Image, skull_cx: int, brow_y: int) -> float:
    """Estimate head/witch-hat CCW tilt angle in degrees from hat pixels near brow."""
    pixels = orig_rgba.load()
    w, h = orig_rgba.size
    hat_pts: list[tuple[int, int]] = []
    for y in range(max(0, brow_y - 34), min(h, brow_y + 12)):
        for x in range(max(0, skull_cx - 28), min(w, skull_cx + 29)):
            r, g, b, a = pixels[x, y]
            if a >= 128 and (r, g, b) in HAT_SOURCE:
                hat_pts.append((x, y))
    if len(hat_pts) < 12:
        return 0.0
    # Focus on upper 60% of hat points farthest from brow for clean cone axis
    dists = [((x - skull_cx) ** 2 + (y - brow_y) ** 2, x, y) for x, y in hat_pts if y <= brow_y + 4]
    if len(dists) < 6:
        return 0.0
    dists.sort(reverse=True)
    top_pts = dists[: max(6, len(dists) // 2)]
    vx = sum(x - skull_cx for _, x, _ in top_pts) / len(top_pts)
    vy = sum(y - brow_y for _, _, y in top_pts) / len(top_pts)
    if math.hypot(vx, vy) < 3.0:
        return 0.0
    # In image coords (+y down), straight up is (0, -1). CCW tilt moves top left (vx < 0).
    angle = math.degrees(math.atan2(-vx, -vy))
    return max(-36.0, min(36.0, round(angle, 1)))


def detect_skull_and_brow(
    orig_rgba: Image.Image,
    fallback_hint: tuple[int, int] | None = None,
) -> tuple[int, int, bool]:
    """Find Adele skull center and brow across the full bbox before palette remodeling."""
    image = _rgba(orig_rgba)
    pixels = image.load()
    bbox = _opaque_bbox(image)
    if bbox is None:
        return 0, 0, False
    min_x, min_y, max_x_exclusive, max_y_exclusive = bbox
    max_x = max_x_exclusive - 1
    max_y = max_y_exclusive - 1

    red_points: list[tuple[int, int]] = []
    socket_points: list[tuple[int, int]] = []
    hat_points: list[tuple[int, int]] = []

    for y in range(min_y, max_y + 1):
        for x in range(min_x, max_x + 1):
            r, g, b, a = pixels[x, y]
            if a < 128:
                continue
            rgb = (r, g, b)
            if r > 200 and g < 45 and b < 45:
                red_points.append((x, y))
            elif rgb in HAT_SOURCE:
                hat_points.append((x, y))
            elif rgb == SOCKET:
                adjacent_bone = any(
                    0 <= x + dx < image.width
                    and 0 <= y + dy < image.height
                    and pixels[x + dx, y + dy][3] >= 128
                    and pixels[x + dx, y + dy][:3] in {BONE, BONE_SHADOW, BONE_SHADOW_SOURCE}
                    for dx in (-1, 0, 1)
                    for dy in (-1, 0, 1)
                    if dx or dy
                )
                if adjacent_bone:
                    socket_points.append((x, y))

    # Pass 1: Pure red eye pixels (never restricted to upper_70 — handles raised scythe frames!)
    eye_points = red_points
    if not eye_points and socket_points:
        if hat_points:
            hat_cx = sum(x for x, _ in hat_points) / len(hat_points)
            hat_bot = max(y for _, y in hat_points)
            near_hat = [p for p in socket_points if math.hypot(p[0] - hat_cx, p[1] - hat_bot) <= 32]
            eye_points = near_hat or socket_points
        else:
            eye_points = socket_points

    if eye_points:
        skull_cx = int(round(sorted(x for x, _ in eye_points)[len(eye_points) // 2]))
        eye_y = int(round(sorted(y for _, y in eye_points)[len(eye_points) // 2]))
        bone_mask = [
            [
                pixels[x, y][3] >= 128 and pixels[x, y][:3] in {BONE, BONE_SHADOW, BONE_SHADOW_SOURCE}
                for x in range(image.width)
            ]
            for y in range(image.height)
        ]
        best_points: list[tuple[int, int]] = []
        for component in _components(bone_mask):
            nearby = [
                (x, y)
                for x, y in component
                if abs(x - skull_cx) <= 13 and abs(y - eye_y) <= 14 and y <= eye_y + 5
            ]
            if len(nearby) > len(best_points):
                best_points = nearby
        if best_points:
            return skull_cx, min(y for _, y in best_points), True
        return skull_cx, max(0, eye_y - 3), True

    # Pass 2: Bone cluster directly beneath the witch hat
    if hat_points:
        hat_cx = sum(x for x, _ in hat_points) / len(hat_points)
        hat_by = sum(y for _, y in hat_points) / len(hat_points)
        bone_mask = [
            [
                pixels[x, y][3] >= 128 and pixels[x, y][:3] in {BONE, BONE_SHADOW, BONE_SHADOW_SOURCE}
                for x in range(image.width)
            ]
            for y in range(image.height)
        ]
        candidates = []
        for component in _components(bone_mask):
            if len(component) < 8:
                continue
            xs = [x for x, _ in component]
            ys = [y for _, y in component]
            w_c = max(xs) - min(xs) + 1
            h_c = max(ys) - min(ys) + 1
            cx_c = (min(xs) + max(xs)) * 0.5
            cy_c = (min(ys) + max(ys)) * 0.5
            if 5 <= w_c <= 34 and 5 <= h_c <= 36:
                dist = math.hypot(cx_c - hat_cx, cy_c - (hat_by + 14))
                if dist <= 34.0:
                    candidates.append((dist, min(ys), int(round(cx_c)), min(ys)))
        if candidates:
            _, _, cx_best, brow_best = min(candidates)
            return cx_best, brow_best, True

    # Pass 3: Fallback hint from temporal clip track
    if fallback_hint is not None:
        hx, hy = fallback_hint
        if 0 <= hx < image.width and 0 <= hy < image.height:
            return hx, hy, True

    # Pass 4: Upper bone component heuristic
    upper_60 = min_y + (max_y - min_y) * 0.60
    bone_mask = [
        [
            pixels[x, y][3] >= 128 and pixels[x, y][:3] == BONE and y <= upper_60
            for x in range(image.width)
        ]
        for y in range(image.height)
    ]
    candidates2 = []
    sprite_center = (min_x + max_x) * 0.5
    for component in _components(bone_mask):
        if not component:
            continue
        xs = [x for x, _ in component]
        ys = [y for _, y in component]
        w_c = max(xs) - min(xs) + 1
        h_c = max(ys) - min(ys) + 1
        if 6 <= w_c <= 28 and 8 <= h_c <= 32:
            center = (min(xs) + max(xs)) * 0.5
            candidates2.append((min(ys), abs(center - sprite_center), component))
    if candidates2:
        _, _, component = min(candidates2, key=lambda item: (item[0], item[1]))
        xs = [x for x, _ in component]
        return int(round((min(xs) + max(xs)) * 0.5)), min(y for _, y in component), True
    return 0, 0, False


def compute_clip_skull_track(frame_paths: Sequence[Path]) -> list[tuple[float, float, float] | None]:
    """Single-threaded pass over a clip's source frames to build smooth (rel_cx, rel_brow_y, tilt) hints."""
    raw: list[tuple[float, float, float] | None] = []
    for path in frame_paths:
        img = _rgba(path)
        cx, brow, ok = detect_skull_and_brow(img)
        if ok:
            tilt = estimate_hat_tilt_deg(img, cx, brow)
            raw.append((cx - img.width / 2.0, brow - img.height / 2.0, tilt))
        else:
            raw.append(None)
        img.close()

    # Fill any missing entries by linear interpolation from nearest valid neighbors
    filled: list[tuple[float, float, float] | None] = list(raw)
    valid_indices = [i for i, item in enumerate(raw) if item is not None]
    if valid_indices:
        for i, item in enumerate(filled):
            if item is not None:
                continue
            prev_i = max((v for v in valid_indices if v < i), default=None)
            next_i = min((v for v in valid_indices if v > i), default=None)
            if prev_i is not None and next_i is not None:
                t = (i - prev_i) / float(next_i - prev_i)
                a, b = raw[prev_i], raw[next_i]
                assert a is not None and b is not None
                filled[i] = (
                    a[0] + (b[0] - a[0]) * t,
                    a[1] + (b[1] - a[1]) * t,
                    a[2] + (b[2] - a[2]) * t,
                )
            elif prev_i is not None:
                filled[i] = raw[prev_i]
            elif next_i is not None:
                filled[i] = raw[next_i]
    return filled


def erase_phase1_witch_hat(
    orig_rgba: Image.Image,
    norm_rgba: Image.Image,
    skull_cx: int,
    brow_y: int,
    tilt_deg: float = 0.0,
) -> tuple[Image.Image, Image.Image]:
    """Erase the Phase 1 purple witch hat along its tilted axis without cutting crossing blades."""
    albedo = _rgba(orig_rgba)
    normal = _rgba(norm_rgba)
    if normal.size != albedo.size:
        normal = _normal_from_alpha(albedo)
    albedo_px = albedo.load()
    normal_px = normal.load()

    rad = math.radians(tilt_deg)
    co, si = math.cos(rad), math.sin(rad)

    # 1. Directional cone erase for hat facets (preserves dark cloak folds & crossing blades)
    seeds: list[tuple[int, int]] = []
    for j in range(-36, 10):
        y = brow_y + j
        if not (0 <= y < albedo.height):
            continue
        for i in range(-32, 33):
            x = skull_cx + i
            if not (0 <= x < albedo.width):
                continue
            side = i * co - j * si
            rise = -i * si - j * co
            if -2.0 <= rise <= 35.0 and abs(side) <= 11.5 - 0.14 * rise:
                px = albedo_px[x, y]
                if px[3] >= 128 and (px[:3] in HAT_SOURCE or _is_purple(px)):
                    if rise < 2.0 and abs(side) <= 4.0 and px[:3] in HAT_SOURCE:
                        albedo_px[x, y] = (*BONE, 255)
                    else:
                        albedo_px[x, y] = TRANSPARENT
                        normal_px[x, y] = FLAT_NORMAL
                        seeds.append((x, y))

    # 2. Bounded flood-fill for any connected hat brim/tip purple above tilted brow plane
    visited = set(seeds)
    queue = deque(seeds)
    while queue:
        x, y = queue.popleft()
        for dx, dy in ((-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, -1), (-1, 1), (1, 1)):
            nx, ny = x + dx, y + dy
            if not (0 <= nx < albedo.width and 0 <= ny < albedo.height) or (nx, ny) in visited:
                continue
            i, j = nx - skull_cx, ny - brow_y
            side = i * co - j * si
            rise = -i * si - j * co
            if rise >= -2.5 and abs(side) <= 24.0 and _is_purple(albedo_px[nx, ny]):
                visited.add((nx, ny))
                albedo_px[nx, ny] = TRANSPARENT
                normal_px[nx, ny] = FLAT_NORMAL
                queue.append((nx, ny))

    # 3. Clean tiny disconnected hat crumbs above the brow
    opaque_mask = [
        [albedo_px[x, y][3] >= 128 for x in range(albedo.width)]
        for y in range(albedo.height)
    ]
    for component in _components(opaque_mask):
        if len(component) <= 14 and all(
            ((-(x - skull_cx) * si - (y - brow_y) * co) >= -1.0) and abs(x - skull_cx) <= 28
            for x, y in component
        ):
            for x, y in component:
                albedo_px[x, y] = TRANSPARENT
                normal_px[x, y] = FLAT_NORMAL
    return albedo, normal


def _quantize_purple(rgb: tuple[int, int, int]) -> tuple[int, int, int]:
    luma = 0.299 * rgb[0] + 0.587 * rgb[1] + 0.114 * rgb[2]
    return min(PURPLE_LUMA, key=lambda item: abs(item[0] - luma))[1]


def remap_adele_colors(albedo_rgba: Image.Image) -> Image.Image:
    """Apply the approved Phase 2 crimson-gold palette and enforce binary alpha."""
    source = _rgba(albedo_rgba)
    src = source.load()
    out = Image.new("RGBA", source.size, TRANSPARENT)
    dst = out.load()
    mapped: list[list[tuple[int, int, int] | None]] = [[None] * source.width for _ in range(source.height)]

    for y in range(source.height):
        for x in range(source.width):
            r, g, b, a = src[x, y]
            if a < 128:
                continue
            rgb = (r, g, b)
            if rgb in PURPLE_TARGET:
                mapped[y][x] = PURPLE_TARGET[rgb]
            elif rgb == BONE:
                mapped[y][x] = BONE
            elif rgb in {BONE_SHADOW, BONE_SHADOW_SOURCE}:
                mapped[y][x] = BONE_SHADOW
            elif rgb == BONE_BLUE_SHADOW:
                mapped[y][x] = BONE_BLUE_SHADOW
            elif rgb == SCYTHE_IVORY_SOURCE:
                mapped[y][x] = SCYTHE_IVORY
            elif rgb == SCYTHE_SHADOW_SOURCE:
                mapped[y][x] = SCYTHE_SHADOW
            elif rgb == SOCKET:
                mapped[y][x] = INK
            elif r > 200 and g < 45 and b < 45:
                mapped[y][x] = PLASMA_GOLD
            elif r > 190 and g < 70 and b > 190:
                mapped[y][x] = STORM_CRIMSON
            elif b > g + 8 and r < 150 and rgb not in PRESERVED_BONE:
                mapped[y][x] = _quantize_purple(rgb)
            elif rgb in PHASE2_PALETTE:
                mapped[y][x] = rgb
            else:
                # Map any unexpected Phase 1 dark/purple intermediate cleanly into cloak/bone
                luma = 0.299 * r + 0.587 * g + 0.114 * b
                if b >= r and luma < 140:
                    mapped[y][x] = _quantize_purple(rgb)
                elif luma > 180:
                    mapped[y][x] = SCYTHE_IVORY if g > b - 10 else BONE
                else:
                    mapped[y][x] = (72, 20, 36)

    for y in range(source.height):
        for x in range(source.width):
            rgb = mapped[y][x]
            if rgb is None:
                continue
            source_rgb = src[x, y][:3]
            if source_rgb[0] > 190 and source_rgb[1] < 70 and source_rgb[2] > 190:
                adjacent_ivory = any(
                    0 <= x + dx < source.width
                    and 0 <= y + dy < source.height
                    and mapped[y + dy][x + dx] in SCYTHE_COLORS
                    for dx in (-1, 0, 1)
                    for dy in (-1, 0, 1)
                    if dx or dy
                )
                rgb = PLASMA_GOLD if adjacent_ivory else STORM_CRIMSON
            dst[x, y] = (*rgb, 255)
    return out


def _normal_from_alpha(image: Image.Image) -> Image.Image:
    alpha = image.getchannel("A")
    width, height = image.size
    a_px = alpha.load()
    mask = [[1.0 if a_px[x, y] >= 128 else 0.0 for x in range(width)] for y in range(height)]
    result = Image.new("RGBA", image.size, FLAT_NORMAL)
    pixels = result.load()
    for y in range(height):
        for x in range(width):
            if mask[y][x] == 0.0:
                pixels[x, y] = FLAT_NORMAL
                continue
            left = mask[y][x - 1] if x else 0.0
            right = mask[y][x + 1] if x + 1 < width else 0.0
            up = mask[y - 1][x] if y else 0.0
            down = mask[y + 1][x] if y + 1 < height else 0.0
            nx = -(right - left) * 1.5
            ny = (down - up) * 1.5
            nz = 1.0
            length = math.sqrt(nx * nx + ny * ny + nz * nz)
            pixels[x, y] = (
                round((nx / length * 0.5 + 0.5) * 255),
                round((ny / length * 0.5 + 0.5) * 255),
                round((nz / length * 0.5 + 0.5) * 255),
                255,
            )
    return result


def _expand_canvas(
    albedo: Image.Image,
    normal: Image.Image,
    x: int,
    y: int,
    width: int,
    height: int,
) -> tuple[Image.Image, Image.Image, int, int]:
    min_x = min(0, x)
    min_y = min(0, y)
    max_x = max(albedo.width, x + width)
    max_y = max(albedo.height, y + height)
    if min_x == 0 and min_y == 0 and max_x == albedo.width and max_y == albedo.height:
        return albedo, normal, 0, 0
    size = (max_x - min_x, max_y - min_y)
    expanded = Image.new("RGBA", size, TRANSPARENT)
    expanded_normal = Image.new("RGBA", size, FLAT_NORMAL)
    expanded.paste(albedo, (-min_x, -min_y), albedo.getchannel("A"))
    expanded_normal.paste(normal, (-min_x, -min_y), normal.getchannel("A"))
    return expanded, expanded_normal, -min_x, -min_y


def _stamp_rotated_patch(
    patch_albedo: Image.Image,
    patch_normal: Image.Image,
    seat_local: tuple[int, int],
    angle_deg: float,
    facing_left: bool = False,
) -> tuple[Image.Image, Image.Image, int]:
    """Place a patch with its seat_local at the center of a square stamp and rotate cleanly."""
    albedo = _binary_rgba(patch_albedo)
    normal = _binary_rgba(patch_normal, FLAT_NORMAL)
    sx, sy = seat_local
    if facing_left:
        albedo = albedo.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
        normal = _flip_normal_x(normal)
        sx = albedo.width - 1 - sx
    radius = max(sx, albedo.width - sx, sy, albedo.height - sy) + 8
    side = radius * 2
    stamp_a = Image.new("RGBA", (side, side), TRANSPARENT)
    stamp_n = Image.new("RGBA", (side, side), FLAT_NORMAL)
    stamp_a.paste(albedo, (radius - sx, radius - sy), albedo.getchannel("A"))
    stamp_n.paste(normal, (radius - sx, radius - sy), albedo.getchannel("A"))
    if abs(angle_deg) >= 1.5:
        stamp_a = stamp_a.rotate(angle_deg, resample=Image.Resampling.NEAREST, expand=False)
        stamp_n = stamp_n.rotate(angle_deg, resample=Image.Resampling.NEAREST, expand=False)
        stamp_n = _rotate_normal_vectors(stamp_n, angle_deg)
        stamp_a = _binary_rgba(stamp_a)
        stamp_n = _binary_rgba(stamp_n, FLAT_NORMAL)
    return stamp_a, stamp_n, radius


def _composite_pauldrons(
    albedo: Image.Image,
    normal: Image.Image,
    skull_cx: int,
    brow_y: int,
    torso_tilt_deg: float,
    pauldrons: tuple[PauldronPatch, PauldronPatch],
    facing_left: bool = False,
) -> tuple[Image.Image, Image.Image, int, int]:
    """Composite anchor-extracted left/right spiked crimson-gold pauldrons onto shoulders."""
    tilt = max(-32.0, min(32.0, torso_tilt_deg * 0.80))
    rad = math.radians(tilt)
    co, si = math.cos(rad), math.sin(rad)

    total_ox = 0
    total_oy = 0

    for patch in pauldrons:
        dx0, dy0 = patch.offset_from_brow
        if facing_left:
            dx0 = -dx0
        # Rotate shoulder anchor vector about brow (image +y down, CCW positive)
        rdx = round(dx0 * co + dy0 * si)
        rdy = round(-dx0 * si + dy0 * co)
        seat_x = skull_cx + rdx
        seat_y = brow_y + rdy

        stamp_a, stamp_n, radius = _stamp_rotated_patch(
            patch.albedo, patch.normal, patch.seat_local, tilt, facing_left=facing_left
        )
        paste_x = seat_x - radius
        paste_y = seat_y - radius
        albedo, normal, ox, oy = _expand_canvas(albedo, normal, paste_x, paste_y, stamp_a.width, stamp_a.height)
        if ox or oy:
            skull_cx += ox
            brow_y += oy
            seat_x += ox
            seat_y += oy
            paste_x += ox
            paste_y += oy
            total_ox += ox
            total_oy += oy

        a_px = albedo.load()
        n_px = normal.load()
        sa_px = stamp_a.load()
        sn_px = stamp_n.load()

        for sy in range(stamp_a.height):
            ty = paste_y + sy
            if not (0 <= ty < albedo.height):
                continue
            for sx in range(stamp_a.width):
                sp = sa_px[sx, sy]
                if sp[3] < 128:
                    continue
                tx = paste_x + sx
                if not (0 <= tx < albedo.width):
                    continue
                dst = a_px[tx, ty]
                # Never overwrite skull/eyes or foreground scythe blade pixels
                if dst[3] >= 128:
                    if dst[:3] in SCYTHE_COLORS:
                        continue
                    if dst[:3] in PRESERVED_BONE | {PLASMA_GOLD} and abs(tx - skull_cx) <= 9 and brow_y - 2 <= ty <= brow_y + 11:
                        continue
                a_px[tx, ty] = (*sp[:3], 255)
                sn = sn_px[sx, sy]
                n_px[tx, ty] = (*sn[:3], 255) if sn[3] >= 128 else (128, 128, 255, 255)

        stamp_a.close()
        stamp_n.close()

    return albedo, normal, total_ox, total_oy


def _draw_crown_crackle(
    albedo: Image.Image,
    normal: Image.Image,
    crown_bbox_xywh: tuple[int, int, int, int],
    pulse_phase: float,
    storm_intensity: float,
) -> None:
    """Draw crisp 1px #FFCC7A/#F24747 lightning crackle connecting the 5 crown prongs."""
    if storm_intensity <= 0.05:
        return
    cx0, cy0, cw, ch = crown_bbox_xywh
    px = albedo.load()
    npx = normal.load()

    # Locate top-most opaque gold/plasma pixels across the crown span (prong tips)
    tips: list[tuple[int, int]] = []
    for band in range(5):
        bx0 = cx0 + int(band * cw / 5.0)
        bx1 = cx0 + int((band + 1) * cw / 5.0)
        best: tuple[int, int] | None = None
        for x in range(max(0, bx0), min(albedo.width, bx1)):
            for y in range(max(0, cy0), min(albedo.height, cy0 + ch)):
                if px[x, y][3] >= 128 and px[x, y][:3] in {GOLD, PLASMA_GOLD, BRONZE, INK}:
                    if best is None or y < best[1]:
                        best = (x, y)
                    break
        if best is not None:
            tips.append(best)

    if len(tips) < 2:
        return

    rng = random.Random(int(round(pulse_phase * 100000.0)) ^ 0xE1C1)

    def _draw_pixel(x: int, y: int, rgb: tuple[int, int, int]) -> None:
        if 0 <= x < albedo.width and 0 <= y < albedo.height:
            px[x, y] = (*rgb, 255)
            npx[x, y] = (128, 128, 255, 255)

    # Connect adjacent prong pairs with crisp 1px stepped plasma-gold/crimson crackle
    pairs = list(range(len(tips) - 1))
    rng.shuffle(pairs)
    arc_links = 1 if storm_intensity < 0.55 else min(len(pairs), 2 if storm_intensity < 0.85 else 3)
    for idx in pairs[:arc_links]:
        x0, y0 = tips[idx]
        x1, y1 = tips[idx + 1]
        steps = max(abs(x1 - x0), abs(y1 - y0), 1)
        prev = (x0, y0)
        for s in range(1, steps + 1):
            t = s / float(steps)
            bx = round(x0 + (x1 - x0) * t)
            by = round(y0 + (y1 - y0) * t)
            # Small 1-2px upward zigzag at mid-arc so it stays connected (8-neighbor!)
            if 0 < s < steps:
                jag = -1 - rng.randrange(2) if (s % 2 == 1) else -rng.randrange(2)
                by = max(0, by + jag)
            # Ensure 8-connectivity from prev -> (bx, by) so zero detached 1px pixels!
            cx, cy = prev
            while (cx, cy) != (bx, by):
                if cx < bx:
                    cx += 1
                elif cx > bx:
                    cx -= 1
                if cy < by:
                    cy += 1
                elif cy > by:
                    cy -= 1
                col = PLASMA_GOLD if (cx + cy + idx) % 3 != 0 else STORM_CRIMSON
                _draw_pixel(cx, cy, col)
            prev = (bx, by)


def _apply_scorched_gold_hem(albedo: Image.Image) -> None:
    """Paint crisp 1px scorched-gold (#D9A74A/#6E4B28/#FFCC7A) accents on lower cloak tips."""
    bbox = _opaque_bbox(albedo)
    if bbox is None:
        return
    min_x, min_y, max_x_ex, max_y_ex = bbox
    height = max_y_ex - min_y
    if height < 48:
        return
    hem_start_y = min_y + int(height * 0.78)
    px = albedo.load()

    tips: list[tuple[int, int, int]] = []
    for y in range(hem_start_y, max_y_ex):
        for x in range(min_x, max_x_ex):
            p = px[x, y]
            if p[3] < 128 or p[:3] not in CLOAK_COLORS:
                continue
            below_empty = (y + 1 >= albedo.height) or (px[x, y + 1][3] < 128)
            if not below_empty:
                continue
            left_empty = (x - 1 < 0) or (px[x - 1, y][3] < 128)
            right_empty = (x + 1 >= albedo.width) or (px[x + 1, y][3] < 128)
            # Highlight sharp downward cloak points & frayed hem bevels
            if left_empty or right_empty:
                tips.append((x, y, 2 if (left_empty and right_empty) else 1))

    for x, y, tier in tips:
        px[x, y] = (*(PLASMA_GOLD if tier == 2 else GOLD), 255)
        if y - 1 >= hem_start_y and px[x, y - 1][3] >= 128 and px[x, y - 1][:3] in CLOAK_COLORS:
            px[x, y - 1] = (*BRONZE, 255)


def rotate_frame_pair_with_pivot(
    albedo: Image.Image,
    normal: Image.Image,
    angle_deg: float,
) -> tuple[Image.Image, Image.Image]:
    """Rotate a whole frame + normal vectors by angle_deg (CCW) while tracking source_pivot."""
    if abs(angle_deg) < 0.1:
        return albedo, normal
    px_orig, py_orig = albedo.info.get("source_pivot", (albedo.width / 2.0, albedo.height / 2.0))
    w, h = albedo.size
    # Embed in centered canvas large enough to avoid any clipping
    diag = math.ceil(math.hypot(w, h)) + 8
    pad_x = (diag - w) // 2
    pad_y = (diag - h) // 2
    ca = Image.new("RGBA", (diag, diag), TRANSPARENT)
    cn = Image.new("RGBA", (diag, diag), FLAT_NORMAL)
    ca.paste(albedo, (pad_x, pad_y), albedo.getchannel("A"))
    cn.paste(normal, (pad_x, pad_y), albedo.getchannel("A"))

    ra = ca.rotate(angle_deg, resample=Image.Resampling.NEAREST, expand=False)
    rn = cn.rotate(angle_deg, resample=Image.Resampling.NEAREST, expand=False)
    rn = _rotate_normal_vectors(rn, angle_deg)
    ra = _binary_rgba(ra)
    rn = _binary_rgba(rn, FLAT_NORMAL)
    rn.putalpha(ra.getchannel("A"))

    # Transform source_pivot around canvas center (diag/2, diag/2)
    cx, cy = diag / 2.0, diag / 2.0
    dx = (px_orig + pad_x) - cx
    dy = (py_orig + pad_y) - cy
    rad = math.radians(angle_deg)
    co, si = math.cos(rad), math.sin(rad)
    new_px = cx + (dx * co + dy * si)
    new_py = cy + (-dx * si + dy * co)
    ra.info["source_pivot"] = (new_px, new_py)
    rn.info["source_pivot"] = (new_px, new_py)
    ca.close()
    cn.close()
    return ra, rn


def remodel_frame(
    albedo_path: str | Path,
    normal_path: str | Path | None,
    crown_patch: Image.Image,
    crown_norm: Image.Image,
    pulse_phase: float = 0.0,
    storm_intensity: float = 0.0,
    crown_tilt_deg: float | None = None,
    facing_left: bool = False,
    pauldrons: tuple[PauldronPatch, PauldronPatch] | None = None,
    skull_hint_rel: tuple[float, float, float] | None = None,
    add_hem_accents: bool = True,
    pitch_deg: float = 0.0,
) -> tuple[Image.Image, Image.Image]:
    """Remodel one Phase 1 Adele frame into a 1:1 native Phase 2 frame + paired normal map."""
    original = _rgba(albedo_path)
    source_pivot = (original.width / 2.0, original.height / 2.0)

    if normal_path is None or not Path(normal_path).exists():
        original_normal = _normal_from_alpha(original)
    else:
        original_normal = _rgba(normal_path)
    if original_normal.size != original.size:
        original_normal = _normal_from_alpha(original)

    fallback_xy: tuple[int, int] | None = None
    fallback_tilt = 0.0
    if skull_hint_rel is not None:
        fallback_xy = (
            int(round(original.width / 2.0 + skull_hint_rel[0])),
            int(round(original.height / 2.0 + skull_hint_rel[1])),
        )
        fallback_tilt = skull_hint_rel[2]

    skull_cx, brow_y, has_skull = detect_skull_and_brow(original, fallback_hint=fallback_xy)
    if crown_tilt_deg is None:
        tilt_deg = estimate_hat_tilt_deg(original, skull_cx, brow_y) if has_skull else fallback_tilt
        if abs(tilt_deg) < 0.5 and abs(fallback_tilt) >= 2.0:
            tilt_deg = fallback_tilt
    else:
        tilt_deg = crown_tilt_deg

    erased, erased_normal = (
        erase_phase1_witch_hat(original, original_normal, skull_cx, brow_y, tilt_deg=tilt_deg)
        if has_skull
        else (original.copy(), original_normal.copy())
    )
    out = remap_adele_colors(erased)
    normal = _binary_rgba(erased_normal, FLAT_NORMAL)
    if normal.size != out.size:
        normal = _normal_from_alpha(out)

    # Preserve red eye pixels even if crown circlet overlaps edge of brow
    orig_px = original.load()
    eye_coords = [
        (x, y)
        for y in range(max(0, brow_y - 2), min(original.height, brow_y + 12))
        for x in range(max(0, skull_cx - 10), min(original.width, skull_cx + 11))
        if orig_px[x, y][3] >= 128 and orig_px[x, y][0] > 200 and orig_px[x, y][1] < 45 and orig_px[x, y][2] < 45
    ]

    if has_skull:
        # 1. Composite spiked crimson-gold pauldrons FIRST (so crown sits crisply above collar)
        if pauldrons is not None:
            out, normal, ox_p, oy_p = _composite_pauldrons(
                out, normal, skull_cx, brow_y, tilt_deg, pauldrons, facing_left=facing_left
            )
            if ox_p or oy_p:
                skull_cx += ox_p
                brow_y += oy_p
                source_pivot = (source_pivot[0] + ox_p, source_pivot[1] + oy_p)
                eye_coords = [(x + ox_p, y + oy_p) for x, y in eye_coords]

        # 2. Composite 5-prong Storm Crown rotated about brow seat
        crown_seat = (crown_patch.width // 2, crown_patch.height - 3)
        stamp_ca, stamp_cn, c_rad = _stamp_rotated_patch(
            crown_patch, crown_norm, crown_seat, tilt_deg, facing_left=facing_left
        )
        paste_x = skull_cx - c_rad
        paste_y = brow_y - c_rad
        out, normal, ox_c, oy_c = _expand_canvas(out, normal, paste_x, paste_y, stamp_ca.width, stamp_ca.height)
        if ox_c or oy_c:
            skull_cx += ox_c
            brow_y += oy_c
            paste_x += ox_c
            paste_y += oy_c
            source_pivot = (source_pivot[0] + ox_c, source_pivot[1] + oy_c)
            eye_coords = [(x + ox_c, y + oy_c) for x, y in eye_coords]

        out.paste(stamp_ca, (paste_x, paste_y), stamp_ca.getchannel("A"))
        normal.paste(stamp_cn, (paste_x, paste_y), stamp_ca.getchannel("A"))
        crown_bbox = stamp_ca.getbbox()
        stamp_ca.close()
        stamp_cn.close()

        # Re-assert glowing molten eyes so circlet never obscures eyes
        out_px = out.load()
        for ex, ey in eye_coords:
            if 0 <= ex < out.width and 0 <= ey < out.height:
                out_px[ex, ey] = (*PLASMA_GOLD, 255)

        # 3. Eclipse Heart in ribcage
        rib_bones: list[tuple[int, int]] = []
        for y in range(max(0, brow_y + 14), min(out.height, brow_y + 46)):
            for x in range(max(0, skull_cx - 18), min(out.width, skull_cx + 19)):
                pixel = out_px[x, y]
                if pixel[3] >= 128 and pixel[:3] in {BONE, BONE_SHADOW}:
                    rib_bones.append((x, y))
        if len(rib_bones) >= 14:
            heart_x = round(sum(x for x, _ in rib_bones) / len(rib_bones))
            heart_y = round(sum(y for _, y in rib_bones) / len(rib_bones))
            rx = 4 + int(pulse_phase > 0.5)
            ry = 6 + int(pulse_phase > 0.5)
            for y in range(max(0, heart_y - ry), min(out.height, heart_y + ry + 1)):
                for x in range(max(0, heart_x - rx), min(out.width, heart_x + rx + 1)):
                    distance = abs(x - heart_x) / float(rx) + abs(y - heart_y) / float(ry)
                    pixel = out_px[x, y]
                    if distance <= 1.0 and pixel[3] >= 128 and (pixel[:3] in CLOAK_COLORS or pixel[:3] in {BONE, BONE_SHADOW}):
                        color = (
                            PLASMA_GOLD
                            if distance <= 0.34
                            else STORM_CRIMSON
                            if distance <= 0.68
                            else ECLIPSE_RED
                        )
                        out_px[x, y] = (*color, 255)

        # 4. Crisp 1px crown crackle on charge/attack/overdrive frames
        if crown_bbox is not None and storm_intensity > 0.05:
            world_crown = (
                paste_x + crown_bbox[0],
                paste_y + crown_bbox[1],
                crown_bbox[2] - crown_bbox[0],
                crown_bbox[3] - crown_bbox[1],
            )
            _draw_crown_crackle(out, normal, world_crown, pulse_phase, storm_intensity)

    # 5. Crisp 1px scorched-gold hem accents on lower cloak tips
    if add_hem_accents:
        _apply_scorched_gold_hem(out)

    # Remove stray 1px orphan noise pixels
    out_px = out.load()
    opaque_mask = [
        [out_px[x, y][3] >= 128 for x in range(out.width)]
        for y in range(out.height)
    ]
    for component in _components(opaque_mask):
        if len(component) == 1:
            out_px[component[0][0], component[0][1]] = TRANSPARENT

    # Finalize paired binary alpha + valid tangent-space normals
    generated_normals = _normal_from_alpha(out)
    normal_px = normal.load()
    generated_px = generated_normals.load()
    for y in range(out.height):
        for x in range(out.width):
            if out_px[x, y][3] < 128:
                out_px[x, y] = TRANSPARENT
                normal_px[x, y] = FLAT_NORMAL
            else:
                out_px[x, y] = (*out_px[x, y][:3], 255)
                if normal_px[x, y][3] < 128:
                    normal_px[x, y] = (*generated_px[x, y][:3], 255)
                else:
                    normal_px[x, y] = (*normal_px[x, y][:3], 255)

    out.info["source_pivot"] = source_pivot
    normal.info["source_pivot"] = source_pivot

    original.close()
    original_normal.close()
    erased.close()
    erased_normal.close()
    generated_normals.close()

    # Optional whole-frame plunge pitch (e.g., -8 deg on Guillotine Dive plunge frames)
    if abs(pitch_deg) >= 0.5:
        out, normal = rotate_frame_pair_with_pivot(out, normal, pitch_deg)

    return out, normal


def tight_crop_with_pivot(
    albedo: Image.Image,
    normal: Image.Image,
    pad: int = 2,
) -> tuple[Image.Image, Image.Image, dict[str, object]]:
    """Tight-crop frame to opaque bbox + pad while enclosing Adele's footY pivot inside [0, 1]."""
    bbox = _opaque_bbox(albedo)
    if bbox is None:
        raise ValueError("Cannot tight-crop an empty transparent frame")

    px, py = albedo.info.get("source_pivot", (albedo.width / 2.0, albedo.height / 2.0))
    # Minimally include exact source_pivot so Unity TextureImporter never clamps Custom pivot
    x0 = min(bbox[0] - pad, math.floor(px))
    y0 = min(bbox[1] - pad, math.floor(py))
    x1 = max(bbox[2] + pad, math.ceil(px))
    y1 = max(bbox[3] + pad, math.ceil(py))
    crop_w = max(4, x1 - x0)
    crop_h = max(4, y1 - y0)

    out_a = Image.new("RGBA", (crop_w, crop_h), TRANSPARENT)
    out_n = Image.new("RGBA", (crop_w, crop_h), FLAT_NORMAL)
    # Copy intersecting rectangle cleanly
    src_l = max(0, x0)
    src_t = max(0, y0)
    src_r = min(albedo.width, x1)
    src_b = min(albedo.height, y1)
    sub_a = albedo.crop((src_l, src_t, src_r, src_b))
    sub_n = normal.crop((src_l, src_t, src_r, src_b))
    out_a.paste(sub_a, (src_l - x0, src_t - y0), sub_a.getchannel("A"))
    out_n.paste(sub_n, (src_l - x0, src_t - y0), sub_a.getchannel("A"))
    sub_a.close()
    sub_n.close()

    # Exact Unity SpriteAlignment.Custom normalized pivot (bottom-left origin, +y up)
    piv_px_x = px - x0
    piv_px_y_top = py - y0
    piv_px_y_bottom = crop_h - piv_px_y_top
    norm_x = max(0.0, min(1.0, piv_px_x / float(crop_w)))
    norm_y = max(0.0, min(1.0, piv_px_y_bottom / float(crop_h)))

    meta = {
        "width": crop_w,
        "height": crop_h,
        "pivotX": round(norm_x, 6),
        "pivotY": round(norm_y, 6),
        "pivotPxX": round(piv_px_x, 3),
        "pivotPxYFromBottom": round(piv_px_y_bottom, 3),
        "alignment": "Custom",
        "ppu": 32,
    }
    return out_a, out_n, meta


def save_hero_frame_pair(
    albedo: Image.Image,
    normal: Image.Image,
    out_albedo: Path,
    out_normal: Path,
) -> None:
    """Validate binary alpha parity and save tight-cropped albedo + _normal.png."""
    if albedo.size != normal.size:
        raise ValueError(f"{out_albedo.name}: albedo/normal size mismatch {albedo.size} vs {normal.size}")
    a_chan = albedo.getchannel("A")
    n_chan = normal.getchannel("A")
    if ImageChops.difference(a_chan, n_chan).getbbox() is not None:
        raise ValueError(f"{out_albedo.name}: normal alpha differs from albedo alpha")
    if any(v not in (0, 255) for _, v in a_chan.getcolors()):
        raise ValueError(f"{out_albedo.name}: non-binary alpha detected")

    out_albedo.parent.mkdir(parents=True, exist_ok=True)
    out_normal.parent.mkdir(parents=True, exist_ok=True)
    albedo.save(out_albedo, format="PNG", optimize=True)
    normal.save(out_normal, format="PNG", optimize=True)


def _natural_key(path: Path) -> list[object]:
    return [int(part) if part.isdigit() else part.lower() for part in re.split(r"(\d+)", path.name)]


def list_adele_sequence(prefix: str) -> list[Path]:
    """Return strictly numeric Adele frames for an exact prefix (no _toIdle / _load bleed)."""
    return sorted(
        (
            path
            for path in ADELE_DIR.glob(f"{prefix}_*.png")
            if not path.stem.endswith("_n") and path.stem[len(prefix) + 1 :].isdigit()
        ),
        key=_natural_key,
    )


def sample_adele_range(
    prefix: str,
    count: int,
    start: int = 0,
    end: int | None = None,
) -> list[tuple[Path, Path | None]]:
    """Evenly sample strictly numeric Adele frames within [start, end] inclusive."""
    if count <= 0:
        return []
    seq = list_adele_sequence(prefix)
    if not seq:
        raise FileNotFoundError(f"No Adele source frames found for prefix '{prefix}'")
    seq = seq[start : end + 1] if end is not None else seq[start:]
    if not seq:
        raise ValueError(f"Empty slice [{start}:{end}] for prefix '{prefix}'")
    if count == 1:
        selected = [seq[0]]
    elif count >= len(seq):
        selected = list(seq[:count])
    else:
        selected = [seq[round(i * (len(seq) - 1) / (count - 1))] for i in range(count)]
    return [
        (p, p.with_name(f"{p.stem}_n.png") if p.with_name(f"{p.stem}_n.png").exists() else None)
        for p in selected
    ]


def sample_adele_sequence(prefix: str, count: int) -> list[tuple[Path, Path | None]]:
    """Backward-compatible helper sampling an entire numeric Adele sequence."""
    return sample_adele_range(prefix, count)


def apply_dissolve_ember_edge(
    albedo: Image.Image,
    normal: Image.Image,
    step: int,
    total_dissolve_steps: int,
    crown_height: int,
) -> None:
    """Apply stepped diagonal ash/ember disintegration on True Defeat frames while keeping crown."""
    bbox = _opaque_bbox(albedo)
    if bbox is None or step <= 0:
        return
    left, top, right, bottom = bbox
    face = min(bottom - 1, top + crown_height + 2)
    frac = min(0.95, step / float(max(1, total_dissolve_steps)))
    cut = bottom - round((bottom - face) * frac)
    px = albedo.load()
    npx = normal.load()
    for y in range(face, bottom):
        for x in range(left, right):
            if px[x, y][3] < 128:
                continue
            shard = ((x // 3) * 17 + (y // 3) * 31) % 13
            distance = cut + shard - 6 - y
            if distance < 0:
                px[x, y] = TRANSPARENT
                npx[x, y] = FLAT_NORMAL
            elif distance < 3:
                px[x, y] = (*(PLASMA_GOLD if distance == 0 else STORM_CRIMSON), 255)


def build_contact_sheet(
    labeled_sheets: Iterable[tuple[str, Image.Image | str | Path]],
    out_path: str | Path,
    bg: tuple[int, int, int, int] = (24, 16, 26, 255),
) -> Image.Image:
    """Create a dark, bordered, labeled visual review grid."""
    entries = [(label, _rgba(image)) for label, image in labeled_sheets]
    if not entries:
        raise ValueError("Contact sheet requires at least one labeled image")
    border = (74, 53, 72, 255)
    label_h = 18
    tile_w = max(image.width for _, image in entries) + 8
    tile_h = max(image.height for _, image in entries) + label_h + 8
    columns = max(1, math.ceil(math.sqrt(len(entries))))
    rows = math.ceil(len(entries) / columns)
    sheet = Image.new("RGBA", (columns * tile_w, rows * tile_h), bg)
    draw = ImageDraw.Draw(sheet)
    font = ImageFont.load_default()
    for index, (label, image) in enumerate(entries):
        row, column = divmod(index, columns)
        x = column * tile_w + 4
        y = row * tile_h + label_h + 2
        sheet.paste(image, (x, y), image.getchannel("A"))
        draw.rectangle((x - 1, y - 1, x + image.width, y + image.height), outline=border, width=1)
        draw.text((x, row * tile_h + 2), label, fill=(220, 205, 220, 255), font=font)
        image.close()
    out_path = Path(out_path)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out_path, format="PNG", optimize=True)
    return sheet


def smoke_single_frame() -> None:
    """Quick single-frame sanity check verifying anchor crown + pauldrons + tight-crop pivot."""
    anc = ANCHOR_DIR / "anchor_death_phase2_idle.png"
    anc_n = ANCHOR_DIR / "anchor_death_phase2_idle_normal.png"
    crown = extract_storm_crown_patch(anc, anc_n)
    pauldrons = extract_pauldron_patches(anc, anc_n)
    src = ADELE_DIR / "idle_00.png"
    src_n = ADELE_DIR / "idle_00_n.png"
    albedo, normal = remodel_frame(
        src, src_n, crown[0], crown[1],
        pulse_phase=0.0, storm_intensity=0.0, pauldrons=pauldrons,
    )
    ca, cn, meta = tight_crop_with_pivot(albedo, normal, pad=2)
    albedo.close()
    normal.close()
    print(f"smoke_single_frame PASS: size={ca.size}, pivot=({meta['pivotX']}, {meta['pivotY']})")
    ca.close()
    cn.close()
    gc.collect()


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--smoke", action="store_true", help="Run single-frame remodel smoke check")
    args = parser.parse_args()
    if args.smoke:
        smoke_single_frame()
    else:
        parser.error("use --smoke")


if __name__ == "__main__":
    main()
