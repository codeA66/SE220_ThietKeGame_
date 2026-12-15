"""Pixel-exact Phase 2 remodeling tools for Adele animation frames."""

from __future__ import annotations

import argparse
import math
import random
import re
from collections import deque
from pathlib import Path
from typing import Iterable, Sequence

from PIL import Image, ImageDraw, ImageFont


ROOT = Path(__file__).resolve().parents[2]
ADELE_DIR = ROOT / "Assets/_Project/Art/Characters/Bosses/Death/Adele"
ANCHOR_DIR = ROOT / "design/art/anchors"
PHASE2_DIR = ROOT / "Assets/_Project/Art/Characters/Bosses/Death/Phase2"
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


def _rgba(path_or_image: str | Path | Image.Image) -> Image.Image:
    if isinstance(path_or_image, Image.Image):
        return path_or_image.convert("RGBA")
    return Image.open(path_or_image).convert("RGBA")


def _binary_rgba(image: Image.Image) -> Image.Image:
    image = image.convert("RGBA")
    out = Image.new("RGBA", image.size, TRANSPARENT)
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
    bbox = alpha.point(lambda value: 255 if value >= 128 else 0).getbbox()
    return bbox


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

    result = []
    for y in range(height):
        for x in range(width):
            if not mask[y][x] or seen[y][x]:
                continue
            seen[y][x] = True
            queue = deque([(x, y)])
            component = []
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


def _is_opaque_pixel(pixel: tuple[int, int, int, int]) -> bool:
    return pixel[3] >= 128


def _is_purple(pixel: tuple[int, int, int, int]) -> bool:
    r, g, b, a = pixel
    if a < 128 or (r, g, b) in PRESERVED_BONE or (r, g, b) in {BONE_SHADOW_SOURCE}:
        return False
    return b > g + 8 and r < 145


def extract_storm_crown_patch(
    anchor_path: str | Path,
    anchor_norm_path: str | Path,
) -> tuple[Image.Image, Image.Image]:
    """Extract non-bone opaque crown pixels from the approved idle anchor."""
    anchor = _rgba(anchor_path)
    normal = _rgba(anchor_norm_path)
    if anchor.size != normal.size:
        raise ValueError("Crown anchor and normal map sizes differ")

    crown_mask = [[False] * anchor.width for _ in range(anchor.height)]
    pixels = anchor.load()
    for y in range(15, min(36, anchor.height - 1) + 1):
        for x in range(68, min(96, anchor.width - 1) + 1):
            r, g, b, a = pixels[x, y]
            if a >= 128 and (r, g, b) not in {BONE, BONE_BLUE_SHADOW, BONE_SHADOW}:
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
    return crown, crown_normal


def detect_skull_and_brow(orig_rgba: Image.Image) -> tuple[int, int, bool]:
    """Find Adele skull center and brow before any palette remodeling."""
    image = _rgba(orig_rgba)
    pixels = image.load()
    bbox = _opaque_bbox(image)
    if bbox is None:
        return 0, 0, False
    min_x, min_y, max_x_exclusive, max_y_exclusive = bbox
    max_x = max_x_exclusive - 1
    max_y = max_y_exclusive - 1
    upper_70 = min_y + (max_y - min_y) * 0.70

    red_points = []
    socket_points = []
    for y in range(min_y, max_y + 1):
        if y > upper_70:
            break
        for x in range(min_x, max_x + 1):
            r, g, b, a = pixels[x, y]
            if a < 128:
                continue
            if r > 200 and g < 45 and b < 45:
                red_points.append((x, y))
            elif (r, g, b) == SOCKET:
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

    eye_points = red_points or socket_points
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
        best_points = []
        for component in _components(bone_mask):
            nearby = [
                (x, y)
                for x, y in component
                if abs(x - skull_cx) <= 12 and y <= eye_y + 4
            ]
            if len(nearby) > len(best_points):
                best_points = nearby
        if best_points:
            return skull_cx, min(y for _, y in best_points), True

    upper_60 = min_y + (max_y - min_y) * 0.60
    bone_mask = [
        [
            pixels[x, y][3] >= 128 and pixels[x, y][:3] == BONE and y <= upper_60
            for x in range(image.width)
        ]
        for y in range(image.height)
    ]
    candidates = []
    sprite_center = (min_x + max_x) * 0.5
    for component in _components(bone_mask):
        if not component:
            continue
        xs = [x for x, _ in component]
        ys = [y for _, y in component]
        width = max(xs) - min(xs) + 1
        height = max(ys) - min(ys) + 1
        if 6 <= width <= 28 and 8 <= height <= 32:
            center = (min(xs) + max(xs)) * 0.5
            candidates.append((min(ys), abs(center - sprite_center), component))
    if candidates:
        _, _, component = min(candidates, key=lambda item: (item[0], item[1]))
        xs = [x for x, _ in component]
        return int(round((min(xs) + max(xs)) * 0.5)), min(y for _, y in component), True
    return 0, 0, False


def erase_phase1_witch_hat(
    orig_rgba: Image.Image,
    norm_rgba: Image.Image,
    skull_cx: int,
    brow_y: int,
) -> tuple[Image.Image, Image.Image]:
    """Erase the Phase 1 purple hat and disconnected remnants above the skull brow."""
    albedo = _rgba(orig_rgba)
    normal = _rgba(norm_rgba)
    if normal.size != albedo.size:
        normal = _normal_from_alpha(albedo)
    albedo_px = albedo.load()
    normal_px = normal.load()
    seeds = []
    for y in range(max(0, brow_y - 6), min(albedo.height - 1, brow_y + 1) + 1):
        for x in range(max(0, skull_cx - 12), min(albedo.width - 1, skull_cx + 12) + 1):
            if _is_purple(albedo_px[x, y]):
                seeds.append((x, y))

    visited = set(seeds)
    queue = deque(seeds)
    while queue:
        x, y = queue.popleft()
        albedo_px[x, y] = TRANSPARENT
        normal_px[x, y] = FLAT_NORMAL
        for dx, dy in ((-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, -1), (-1, 1), (1, 1)):
            nx, ny = x + dx, y + dy
            if (
                0 <= nx < albedo.width
                and 0 <= ny < albedo.height
                and ny <= brow_y + 2
                and abs(nx - skull_cx) <= 22
                and (nx, ny) not in visited
                and _is_purple(albedo_px[nx, ny])
            ):
                visited.add((nx, ny))
                queue.append((nx, ny))

    for y in range(max(0, min(albedo.height, brow_y + 1))):
        for x in range(max(0, skull_cx - 26), min(albedo.width - 1, skull_cx + 26) + 1):
            if _is_purple(albedo_px[x, y]):
                albedo_px[x, y] = TRANSPARENT
                normal_px[x, y] = FLAT_NORMAL
    opaque_mask = [
        [albedo_px[x, y][3] >= 128 for x in range(albedo.width)]
        for y in range(albedo.height)
    ]
    for component in _components(opaque_mask):
        if len(component) <= 12 and all(
            y < brow_y + 1 and abs(x - skull_cx) <= 26 for x, y in component
        ):
            for x, y in component:
                albedo_px[x, y] = TRANSPARENT
                normal_px[x, y] = FLAT_NORMAL
    return albedo, normal


def _quantize_purple(rgb: tuple[int, int, int]) -> tuple[int, int, int]:
    luma = 0.299 * rgb[0] + 0.587 * rgb[1] + 0.114 * rgb[2]
    return min(PURPLE_LUMA, key=lambda item: abs(item[0] - luma))[1]


def remap_adele_colors(albedo_rgba: Image.Image) -> Image.Image:
    """Apply the approved Phase 2 palette and force binary alpha."""
    source = _rgba(albedo_rgba)
    src = source.load()
    out = Image.new("RGBA", source.size, TRANSPARENT)
    dst = out.load()
    mapped = [[None] * source.width for _ in range(source.height)]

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
            elif rgb == BONE_SHADOW:
                mapped[y][x] = BONE_SHADOW
            elif rgb == BONE_SHADOW_SOURCE:
                mapped[y][x] = BONE_SHADOW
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
            else:
                mapped[y][x] = rgb

    ivory = {SCYTHE_IVORY, SCYTHE_SHADOW}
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
                    and mapped[y + dy][x + dx] in ivory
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
    mask = [[1.0 if alpha.getpixel((x, y)) >= 128 else 0.0 for x in range(width)] for y in range(height)]
    result = Image.new("RGBA", image.size, FLAT_NORMAL)
    pixels = result.load()
    for y in range(height):
        for x in range(width):
            if mask[y][x] == 0:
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
) -> tuple[Image.Image, Image.Image, int, int, int, int]:
    min_x = min(0, x)
    min_y = min(0, y)
    max_x = max(albedo.width, x + width)
    max_y = max(albedo.height, y + height)
    if min_x == 0 and min_y == 0 and max_x == albedo.width and max_y == albedo.height:
        return albedo, normal, 0, 0, 0, 0
    size = (max_x - min_x, max_y - min_y)
    expanded = Image.new("RGBA", size, TRANSPARENT)
    expanded_normal = Image.new("RGBA", size, FLAT_NORMAL)
    expanded.paste(albedo, (-min_x, -min_y), albedo.getchannel("A"))
    expanded_normal.paste(normal, (-min_x, -min_y), normal.getchannel("A"))
    return expanded, expanded_normal, -min_x, -min_y, min_x, min_y


def _paste_added(mask: Image.Image, patch: Image.Image, xy: tuple[int, int]) -> None:
    white = Image.new("1", patch.size, 1)
    mask.paste(white, xy, patch.getchannel("A"))


def _set_pixel(image: Image.Image, added: Image.Image, x: int, y: int, color: tuple[int, int, int, int]) -> None:
    if 0 <= x < image.width and 0 <= y < image.height:
        image.putpixel((x, y), color)
        added.putpixel((x, y), 1)


def _draw_storm_arcs(
    albedo: Image.Image,
    added: Image.Image,
    crown_origin: tuple[int, int],
    crown: Image.Image,
    pulse_phase: float,
    storm_intensity: float,
) -> None:
    if storm_intensity <= 0:
        return
    rng = random.Random(int(round(pulse_phase * 100000.0)) ^ 0xD34D)
    crown_px = crown.load()
    origins = []
    for fraction in (0.30, 0.70):
        x = min(crown.width - 1, max(0, round((crown.width - 1) * fraction)))
        candidates = [y for y in range(crown.height) if crown_px[x, y][3] >= 128]
        if candidates:
            origins.append((crown_origin[0] + x, crown_origin[1] + min(candidates)))
    if not origins:
        return
    arc_count = 1 + (rng.randrange(2) if storm_intensity >= 0.5 else 0)
    for arc_index in range(arc_count):
        ox, oy = origins[arc_index % len(origins)]
        direction = -1 if arc_index % 2 == 0 else 1
        x, y = ox, oy
        length = 4 + int(round(max(0.0, min(1.0, storm_intensity)) * 6.0))
        for step in range(length):
            _set_pixel(albedo, added, x, y, (*(
                PLASMA_GOLD if (step + arc_index) % 3 else STORM_CRIMSON
            ), 255))
            x += direction * (1 + rng.randrange(2))
            y -= 1 + rng.randrange(2)
            if rng.randrange(3) == 0:
                y += 1


def remodel_frame(
    albedo_path: str | Path,
    normal_path: str | Path | None,
    crown_patch: Image.Image,
    crown_norm: Image.Image,
    pulse_phase: float = 0.0,
    storm_intensity: float = 0.0,
    crown_tilt_deg: float = 0.0,
    facing_left: bool = False,
) -> tuple[Image.Image, Image.Image]:
    """Remodel one Phase 1 frame into a Phase 2 frame and paired normal map."""
    original = _rgba(albedo_path)
    # Adele PNGs have variable transparent padding. Unity imports their pivots at
    # Center; BottomCenter is the *destination* cell pivot, not the source pivot.
    source_pivot = (original.width / 2.0, original.height / 2.0)
    if normal_path is None or not Path(normal_path).exists():
        original_normal = _normal_from_alpha(original)
    else:
        original_normal = _rgba(normal_path)
    if original_normal.size != original.size:
        original_normal = _normal_from_alpha(original)

    skull_cx, brow_y, has_skull = detect_skull_and_brow(original)
    erased, erased_normal = erase_phase1_witch_hat(original, original_normal, skull_cx, brow_y)
    out = remap_adele_colors(erased)
    normal = erased_normal.convert("RGBA")
    if normal.size != out.size:
        normal = _normal_from_alpha(out)
    normal = _binary_rgba(normal)

    crown_origin = (0, 0)
    transformed_crown = _binary_rgba(crown_patch)
    transformed_norm = _binary_rgba(crown_norm)
    if transformed_norm.size != transformed_crown.size:
        transformed_norm = _normal_from_alpha(transformed_crown)
    if facing_left:
        transformed_crown = transformed_crown.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
        transformed_norm = transformed_norm.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
    if abs(crown_tilt_deg) >= 2.0:
        transformed_crown = transformed_crown.rotate(
            crown_tilt_deg,
            resample=Image.Resampling.NEAREST,
            expand=True,
        )
        transformed_norm = transformed_norm.rotate(
            crown_tilt_deg,
            resample=Image.Resampling.NEAREST,
            expand=True,
        )
        transformed_crown = _binary_rgba(transformed_crown)
        transformed_norm = _binary_rgba(transformed_norm)

    if has_skull:
        crown_left = skull_cx - transformed_crown.width // 2
        crown_top = brow_y + 2 - transformed_crown.height + 1
        out, normal, offset_x, offset_y, _, _ = _expand_canvas(
            out,
            normal,
            crown_left,
            crown_top,
            transformed_crown.width,
            transformed_crown.height,
        )
        skull_cx += offset_x
        brow_y += offset_y
        source_pivot = (source_pivot[0] + offset_x, source_pivot[1] + offset_y)
        added = Image.new("1", out.size, 0)
        crown_origin = (crown_left + offset_x, crown_top + offset_y)
        out.paste(transformed_crown, crown_origin, transformed_crown.getchannel("A"))
        normal.paste(transformed_norm, crown_origin, transformed_crown.getchannel("A"))
        _paste_added(added, transformed_crown, crown_origin)

        cloak_mask = [
            [out.getpixel((x, y))[3] >= 128 and out.getpixel((x, y))[:3] in CLOAK_COLORS for x in range(out.width)]
            for y in range(out.height)
        ]
        # Only the upper collar carries gold. Lower exposed cloak ridges belong
        # to the sleeves; long level runs behind the neck are not spikes either.
        trim_points = []
        collar_bottom = min(out.height - 1, brow_y + 16)
        for y in range(max(1, brow_y + 5), collar_bottom + 1):
            for x in range(max(0, skull_cx - 21), min(out.width - 1, skull_cx + 21) + 1):
                if abs(x - skull_cx) < 7 or not cloak_mask[y][x] or out.getpixel((x, y - 1))[3] != 0:
                    continue
                spike = (
                    x > 0
                    and x + 1 < out.width
                    and y + 1 < out.height
                    and out.getpixel((x - 1, y))[3] == 0
                    and out.getpixel((x + 1, y))[3] == 0
                    and cloak_mask[y + 1][x - 1]
                    and cloak_mask[y + 1][x + 1]
                )
                trim_points.append((x, y, PLASMA_GOLD if spike else GOLD))
        rim = {(x, y) for x, y, _ in trim_points}
        for x, y, color in trim_points:
            if any(all((start + dx, y) in rim for dx in range(4)) for start in range(x - 3, x + 1)):
                continue
            _set_pixel(out, added, x, y, (*color, 255))
            if y < collar_bottom and cloak_mask[y + 1][x]:
                _set_pixel(out, added, x, y + 1, (*BRONZE, 255))

        rib_bones = []
        for y in range(max(0, brow_y + 15), min(out.height - 1, brow_y + 44) + 1):
            for x in range(max(0, skull_cx - 16), min(out.width - 1, skull_cx + 16) + 1):
                pixel = out.getpixel((x, y))
                if pixel[3] >= 128 and pixel[:3] in {BONE, BONE_SHADOW}:
                    rib_bones.append((x, y))
        if len(rib_bones) >= 20:
            heart_x = round(sum(x for x, _ in rib_bones) / len(rib_bones))
            heart_y = round(sum(y for _, y in rib_bones) / len(rib_bones))
            rx = 4 + int(pulse_phase > 0.5)
            ry = 6 + int(pulse_phase > 0.5)
            for y in range(max(0, math.floor(heart_y - ry)), min(out.height - 1, math.ceil(heart_y + ry)) + 1):
                for x in range(max(0, math.floor(heart_x - rx)), min(out.width - 1, math.ceil(heart_x + rx)) + 1):
                    distance = abs(x - heart_x) / rx + abs(y - heart_y) / ry
                    pixel = out.getpixel((x, y))
                    if distance <= 1.0 and pixel[3] >= 128 and (pixel[:3] in CLOAK_COLORS or pixel[:3] in {BONE, BONE_SHADOW}):
                        color = (
                            PLASMA_GOLD
                            if distance <= 0.34
                            else STORM_CRIMSON
                            if distance <= 0.68
                            else (209, 47, 63)
                        )
                        _set_pixel(out, added, x, y, (*color, 255))

        _draw_storm_arcs(out, added, crown_origin, transformed_crown, pulse_phase, storm_intensity)

    opaque_mask = [
        [out.getpixel((x, y))[3] >= 128 for x in range(out.width)]
        for y in range(out.height)
    ]
    for component in _components(opaque_mask):
        if len(component) == 1:
            out.putpixel(component[0], TRANSPARENT)

    generated_normals = _normal_from_alpha(out)
    out_px = out.load()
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
    return out, normal


def _natural_key(path: Path) -> list[object]:
    return [int(part) if part.isdigit() else part.lower() for part in re.split(r"(\d+)", path.name)]


def sample_adele_sequence(prefix: str, count: int) -> list[tuple[Path, Path | None]]:
    """Evenly sample natural-sorted Adele albedo frames for a sequence prefix."""
    if count <= 0:
        return []
    paths = sorted(
        (
            path
            for path in ADELE_DIR.glob(f"{prefix}_*.png")
            if not path.stem.endswith("_n")
        ),
        key=_natural_key,
    )
    if not paths:
        return []
    if count >= len(paths):
        selected = paths
    elif count == 1:
        selected = [paths[0]]
    else:
        selected = [paths[round(i * (len(paths) - 1) / (count - 1))] for i in range(count)]
    return [(path, path.with_name(f"{path.stem}_n.png") if path.with_name(f"{path.stem}_n.png").exists() else None) for path in selected]


def _load_frame_pair(pair: tuple[Image.Image | str | Path, Image.Image | str | Path | None]) -> tuple[Image.Image, Image.Image]:
    albedo = _rgba(pair[0])
    normal = _rgba(pair[1]) if pair[1] is not None else _normal_from_alpha(albedo)
    if normal.size != albedo.size:
        normal = _normal_from_alpha(albedo)
    return _binary_rgba(albedo), _binary_rgba(normal)


def build_sprite_sheet(
    frames_albedo_normal: Sequence[tuple[Image.Image | str | Path, Image.Image | str | Path | None]],
    cell_w: int,
    cell_h: int,
    cols: int,
    rows: int,
    out_albedo: str | Path,
    out_normal: str | Path,
    cloak_bottom_pad: int = 16,
) -> tuple[Image.Image, Image.Image]:
    """Pack remodeled frames into the top-row-first Unity SheetSpec layout."""
    sheet = Image.new("RGBA", (cell_w * cols, cell_h * rows), TRANSPARENT)
    sheet_normal = Image.new("RGBA", sheet.size, FLAT_NORMAL)
    max_w = cell_w - 6
    max_h = cell_h - cloak_bottom_pad - 5
    frames = [_load_frame_pair(pair) for pair in frames_albedo_normal[: cols * rows]]
    bounds = []
    for albedo, _ in frames:
        bbox = _opaque_bbox(albedo)
        if bbox is not None:
            src_cx, src_bottom = albedo.info.get("source_pivot", (albedo.width / 2.0, albedo.height))
            bounds.append((bbox[0] - src_cx, bbox[1] - src_bottom, bbox[2] - src_cx, bbox[3] - src_bottom))
    if bounds:
        half_width = math.ceil(max(max(-left, right) for left, _, right, _ in bounds))
        top = math.floor(min(top for _, top, _, _ in bounds))
        bottom = math.ceil(max(bottom for _, _, _, bottom in bounds))
        shared_size = (2 * half_width, bottom - top)
        scale = min(1.0, max_w / shared_size[0], max_h / shared_size[1])
        scaled_size = (max(1, int(shared_size[0] * scale)), max(1, int(shared_size[1] * scale)))
    for index, (source, source_normal) in enumerate(frames):
        bbox = _opaque_bbox(source)
        if bbox is None:
            continue
        src_cx, src_bottom = source.info.get("source_pivot", (source.width / 2.0, source.height))
        offset = (round(half_width - src_cx), round(-top - src_bottom))
        albedo = Image.new("RGBA", shared_size, TRANSPARENT)
        normal = Image.new("RGBA", shared_size, FLAT_NORMAL)
        albedo.paste(source, offset, source.getchannel("A"))
        normal.paste(source_normal, offset, source.getchannel("A"))
        if scaled_size != shared_size:
            albedo = albedo.resize(scaled_size, Image.Resampling.NEAREST)
            normal = normal.resize(scaled_size, Image.Resampling.NEAREST)
        width, height = albedo.size
        row, column = divmod(index, cols)
        x = column * cell_w + (cell_w - width) // 2
        y = row * cell_h + cell_h - cloak_bottom_pad - height
        if not (column * cell_w <= x and x + width <= (column + 1) * cell_w):
            raise ValueError("Sprite frame exceeds cell width")
        if not (row * cell_h <= y and y + height <= (row + 1) * cell_h - cloak_bottom_pad):
            raise ValueError("Sprite frame exceeds cell height")
        sheet.paste(albedo, (x, y), albedo.getchannel("A"))
        sheet_normal.paste(normal, (x, y), albedo.getchannel("A"))

    out_albedo = Path(out_albedo)
    out_normal = Path(out_normal)
    out_albedo.parent.mkdir(parents=True, exist_ok=True)
    out_normal.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out_albedo, format="PNG", optimize=True)
    sheet_normal.save(out_normal, format="PNG", optimize=True)
    return sheet, sheet_normal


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
    out_path = Path(out_path)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out_path, format="PNG", optimize=True)
    return sheet


def _assert_smoke_output(image: Image.Image) -> None:
    if image.size != (1408, 312):
        raise AssertionError(f"Idle smoke sheet has size {image.size}, expected (1408, 312)")
    forbidden = PURPLE_SOURCE | {(255, 0, 255)}
    has_gold = False
    pixels = image.load()
    for y in range(image.height):
        for x in range(image.width):
            pixel = pixels[x, y]
            rgb = pixel[:3]
            if pixel[3] >= 128 and rgb in forbidden:
                raise AssertionError(f"Phase 1 purple or magenta remains: {rgb}")
            if pixel[3] >= 128 and rgb in {GOLD, PLASMA_GOLD}:
                has_gold = True
            if pixel[3] >= 128 and rgb[0] > 190 and rgb[1] < 70 and rgb[2] > 190:
                raise AssertionError(f"Magenta remains: {rgb}")
    if not has_gold:
        raise AssertionError("Idle smoke sheet has no crown or gold pixels")


def smoke_idle() -> tuple[Image.Image, Image.Image]:
    """Generate and gate the exact idle pair used by Batch A."""
    crown, crown_normal = extract_storm_crown_patch(
        ANCHOR_DIR / "anchor_death_phase2_idle.png",
        ANCHOR_DIR / "anchor_death_phase2_idle_normal.png",
    )
    sampled = sample_adele_sequence("idle", 8)
    if len(sampled) != 8:
        raise AssertionError(f"Expected 8 idle source frames, found {len(sampled)}")
    frames = [
        remodel_frame(
            albedo,
            normal,
            crown,
            crown_normal,
            pulse_phase=index / 8.0,
            storm_intensity=0.0,  # No detached lightning on the approved idle silhouette.
        )
        for index, (albedo, normal) in enumerate(sampled)
    ]
    output_albedo = PHASE2_DIR / "spr_bossdeath_p2_idle_01.png"
    output_normal = PHASE2_DIR / "spr_bossdeath_p2_idle_01_normal.png"
    sheet, normal_sheet = build_sprite_sheet(frames, 176, 312, 8, 1, output_albedo, output_normal)
    _assert_smoke_output(sheet)
    cells = [sheet.crop((i * 176, 0, (i + 1) * 176, 312)) for i in range(8)]
    build_contact_sheet(
        [(f"idle_{i:02d} / {path.stem}", cell) for i, ((path, _), cell) in enumerate(zip(sampled, cells))],
        CONTACT_DIR / "smoke_idle_contact.png",
    )

    # Idle fits at native resolution. Derive a single target pivot independently
    # from the Phase 1 lower envelope, then check the packed Phase 2 eye pixels.
    # Red-eye detection on the gold sheet otherwise falls back to an arm or rib.
    sources = [_rgba(path) for path, _ in sampled]
    bottom = max(src.getbbox()[3] - src.height // 2 for src in sources)
    pivot_y = 312 - 16 - bottom
    brow_positions = []
    for i, (src, cell) in enumerate(zip(sources, cells)):
        cx, brow, has_skull = detect_skull_and_brow(src)
        if not has_skull:
            raise AssertionError(f"Idle source {i} has no detectable skull")
        dx, dy = 88 - src.width // 2, pivot_y - src.height // 2
        eyes = [
            (x + dx, y + dy)
            for y in range(brow, brow + 9)
            for x in range(cx - 6, cx + 7)
            if src.getpixel((x, y)) == (255, 0, 0, 255)
        ]
        if not eyes or any(cell.getpixel(p) != (*PLASMA_GOLD, 255) for p in eyes):
            raise AssertionError(f"Idle {i}: gold eyes misaligned with Adele at {eyes}")
        if cell.getbbox()[1] != brow + dy + 3 - crown.height:
            raise AssertionError(f"Idle {i}: shifted crown or stray pixels above it")
        brow_positions.append(brow + dy)
        print(f"idle_{i:02d} skull in cell: {(cx + dx, brow + dy)}, gold eyes: {eyes}")
    if max(cell.getbbox()[3] for cell in cells) != 296:
        raise AssertionError("Idle cloak bottom must align to y=296 (exclusive)")
    skull_y_span = max(brow_positions) - min(brow_positions)
    if skull_y_span > 8:
        raise AssertionError(f"Idle skull vertical span is {skull_y_span}px, expected <= 8px")
    print(f"smoke-idle PASS: 1408x312, 8 frames, skull span {skull_y_span}px <= 8px, "
          f"shared Adele pivot (88, {pivot_y}), gold eyes aligned, no Phase 1 purple/magenta")
    return sheet, normal_sheet


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--smoke-idle", action="store_true", help="Build and verify the idle smoke sheet")
    args = parser.parse_args()
    if args.smoke_idle:
        smoke_idle()
    else:
        parser.error("use --smoke-idle")


if __name__ == "__main__":
    main()
