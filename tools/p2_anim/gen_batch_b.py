"""T09: remodel Adele's attack poses into the six Phase 2 Unity sheets.

Run from the project with python -B tools/p2_anim/gen_batch_b.py.
Coordinates below are relative to the imported Adele Center, +y downward.
Only the destination cells use BottomCenter. All angles are CCW in degrees.
"""

from __future__ import annotations

from collections import deque
from dataclasses import dataclass
from math import cos, radians, sin
from typing import NamedTuple

from PIL import Image, ImageChops, ImageDraw, ImageFont

if __package__:
    from . import remodel_core as core
else:
    import remodel_core as core


class Key(NamedTuple):
    source: str
    x: int
    y: int
    tilt: int
    heart: tuple[int, int] | None


def poses(prefix, *keys):
    return tuple(Key(f"{prefix}_{i:02d}", x, y, tilt, heart)
                 for i, x, y, tilt, heart in keys)


@dataclass(frozen=True)
class Attack:
    name: str
    width: int
    cols: int
    keys: tuple[Key, ...]


# Use exact stems, never a prefix wildcard (e.g. hacheMenu_* includes load).
# The tip axis and skull seat are keyed on the ORIGINAL pose, not inferred
# from the sheet's gold: arms cross the skull, some poses have no visible eye,
# and lance turns its back to the viewer until the scythe whips around.
ATTACKS = (
    # 0..5 hoist, 6..9 downstroke, 10..13 impact and trailing cloth.
    Attack("dive", 240, 7,
           poses("fauchageDown_load",
                 (0, -27, -112, 35, (-6, -95)),
                 (2, -28, -128, 32, (-8, -111)),
                 (4, -29, -143, 28, (-10, -126)),
                 (6, -30, -153, 25, (-12, -137)),
                 (8, -29, -155, 24, (-11, -138))) +
           poses("fauchageDown_charge", (1, -30, -154, 24, (-12, -138))) +
           poses("fauchageDown_end",
                 (2, -16, -150, 10, (-5, -127)),
                 (3, -9, -141, 4, (-2, -120)),
                 (4, -2, -129, -4, (0, -109)),
                 (5, 6, -110, -16, (1, -90)),
                 (6, 11, -92, -22, (-1, -73)),
                 (7, 14, -67, -27, (-5, -47)),
                 (8, 13, -53, -30, (-6, -34)),
                 (10, 13, -53, -30, (-6, -34)))),
    # 0..7 raise, 8..10 cast, 11..13 recover.
    Attack("spire", 176, 7,
           poses("hacheMenu_load",
                 (0, -1, -113, 0, (-1, -92)),
                 (1, -1, -114, 0, (-1, -93)),
                 (2, -1, -114, 0, (-1, -93)),
                 (3, -2, -115, 0, (-1, -94)),
                 (5, -3, -116, 0, (-2, -95)),
                 (6, -3, -117, 0, (-2, -96)),
                 (7, -3, -117, 0, (-2, -96)),
                 (8, -3, -118, 0, (-3, -97)),
                 (9, -3, -119, 0, (-3, -98)),
                 (10, -4, -119, 0, (-3, -98)),
                 (11, -4, -120, 0, (-3, -99)),
                 (12, -4, -120, 0, (-3, -99)),
                 (13, -4, -121, 0, (-3, -100)),
                 (14, -5, -122, 0, (-4, -101)))),
    # 0..7 coil, 8..10 rising crescent, 11..15 follow-through.
    Attack("blinkreap", 264, 8,
           poses("fauchageUp_load",
                 (0, 6, -99, -31, (0, -77)),
                 (2, 7, -97, -32, (0, -75)),
                 (4, 7, -94, -34, (0, -72)),
                 (6, 8, -91, -35, (-1, -69)),
                 (8, 9, -88, -36, (-1, -66)),
                 (10, 9, -86, -37, (-1, -64)),
                 (11, 9, -86, -37, (-1, -64))) +
           poses("fauchageUp_charge", (1, 8, -86, -37, (-2, -64))) +
           poses("fauchageUp_end",
                 (0, 10, -91, -35, (0, -69)),
                 (1, 9, -97, -33, (2, -76)),
                 (2, 7, -104, -29, (3, -83)),
                 (3, 5, -111, -22, (4, -89)),
                 (4, 4, -117, -14, (6, -95)),
                 (5, 3, -122, -7, (7, -101)),
                 (7, 0, -128, -3, (5, -107)),
                 (10, 0, -132, -3, (5, -111)))),
    # 0..6 coil, 7..9 release, 10..13 brake the rotation.
    Attack("crossrend", 208, 7,
           poses("hacheMenu",
                 (3, 23, -75, -35, (6, -58)),
                 (4, 22, -74, -36, (6, -57)),
                 (5, 22, -78, -36, (6, -61)),
                 (6, 22, -83, -35, (6, -66)),
                 (7, 21, -88, -34, (6, -70)),
                 (8, 21, -95, -32, (6, -76)),
                 (9, 20, -101, -30, (6, -81)),
                 (10, 19, -106, -28, (6, -86)),
                 (11, 18, -110, -26, (6, -89)),
                 (12, 17, -113, -25, (6, -92)),
                 (13, 17, -111, -25, (6, -90)),
                 (14, 17, -106, -26, (6, -85)),
                 (15, 17, -100, -27, (6, -79)),
                 (16, 17, -94, -29, (6, -74)))),
    # Importer: load [0,6), strike [6,12). The back hides the heart.
    Attack("lance", 240, 6,
           poses("lanceFaux_load",
                 (0, -2, -105, 14, None),
                 (2, 1, -110, 14, None),
                 (4, 4, -114, 14, None),
                 (7, 9, -120, 15, None),
                 (11, 11, -122, 16, None)) +
           poses("lanceFaux_charge", (0, 9, -120, 16, None)) +
           poses("lanceFaux_end",
                 (1, 16, -120, 13, None),
                 (2, 20, -119, 10, None),
                 (3, 23, -119, 6, None),
                 (4, 29, -118, 1, (18, -97)),
                 (5, 33, -121, -25, (22, -100)),
                 (6, 27, -123, -23, (22, -102)))),
    # Three separate clips: scream [0,6), conduct loop [6,12), spent loop [12,16).
    Attack("ult_overdrive", 208, 8,
           poses("scream",
                 (0, 0, -111, 0, (1, -90)),
                 (1, -5, -112, 27, (0, -91)),
                 (16, -3, -107, 29, (1, -87)),
                 (17, 9, -84, -10, (5, -64)),
                 (18, 10, -82, -10, (5, -62)),
                 (20, 13, -76, -10, (5, -56))) +
           poses("teteChercheuse_load",
                 (19, -10, -124, 0, (-7, -103)),
                 (22, -11, -125, 0, (-7, -104)),
                 (26, -11, -127, 0, (-7, -106)),
                 (30, -10, -126, 0, (-7, -105)),
                 (27, -11, -127, 0, (-7, -106)),
                 (23, -11, -126, 0, (-7, -105))) +
           poses("invocation_start",
                 (26, 0, -101, 0, (0, -79)),
                 (29, 0, -100, 0, (0, -78)),
                 (32, 0, -99, 0, (0, -77)),
                 (30, 0, -99, 0, (0, -77)))),
)


CELL_H = 312
PAD = 16
# Hat facets only. Darker cloak folds behind a leaning skull must survive.
HAT = {(75, 17, 96), (105, 34, 127)}


def crown_pose(albedo, normal, seat, tilt, patch):
    """Remove the tapered hood along its own axis. Never cut a crossing blade."""
    x, y = seat
    co, si = cos(radians(tilt)), sin(radians(tilt))
    px = albedo.load()
    for j in range(-34, 9):
        for i in range(-30, 31):
            side, rise = i * co - j * si, -i * si - j * co
            if -1 <= rise <= 33 and abs(side) <= 9 - 0.15 * rise:
                if px[x + i, y + j][:3] in HAT:
                    if rise < 4 and abs(side) <= 5:
                        px[x + i, y + j] = (*core.BONE, 255)
                    else:
                        px[x + i, y + j] = core.TRANSPARENT
                        normal.putpixel((x + i, y + j), core.FLAT_NORMAL)

    # Rotate the crown and its normal together about the brow, never about
    # the centre of the patch. Keep all five prongs connected at the brim.
    for layer, sprite in zip((albedo, normal), patch, strict=True):
        stamp = Image.new("RGBA", (52, 52))
        stamp.paste(sprite, (26 - sprite.width // 2, 23 - sprite.height))
        if tilt:
            stamp = stamp.rotate(tilt, resample=Image.Resampling.NEAREST)
            if layer is normal:
                # A spatial rotation alone leaves the tangent vectors pointing
                # at the previous angle. Normals use +Y up, unlike image rows.
                for u in range(stamp.width):
                    for v in range(stamp.height):
                        r, g, b, a = stamp.getpixel((u, v))
                        if a:
                            nx, ny = r - 127.5, g - 127.5
                            stamp.putpixel((u, v), (round(127.5 + co * nx - si * ny),
                                                   round(127.5 + si * nx + co * ny), b, a))
        layer.paste(stamp, (x - 26, y - 26), stamp)


def collar(image, eye):
    """Gild only short, rising collar bevels, never a flat sleeve edge."""
    x, y = eye
    for direction in (-1, 1):
        last_y = None
        for distance in range(7, 20):
            u = x + distance * direction
            edge = next((v for v in range(y + 2, y + 12)
                         if image.getpixel((u, v))[:3] in core.CLOAK_COLORS
                         and image.getpixel((u, v - 1))[3] == 0), None)
            if edge is not None and last_y is not None and edge == last_y - 1:
                image.putpixel((u, edge), (*core.GOLD, 255))
                if image.getpixel((u, edge + 1))[:3] in core.CLOAK_COLORS:
                    image.putpixel((u, edge + 1), (*core.BRONZE, 255))
            last_y = edge


def paint_heart(image, center):
    x, y = center
    for j in range(-6, 7):
        for i in range(-4, 5):
            d = abs(i) * 3 + abs(j) * 2
            if d > 12:
                continue
            p = x + i, y + j
            if image.getpixel(p)[:3] in core.PRESERVED_BONE | core.CLOAK_COLORS:
                rgb = core.PLASMA_GOLD if d <= 4 else core.STORM_CRIMSON if d <= 8 else (209, 47, 63)
                image.putpixel(p, (*rgb, 255))


def remodel(key, patch):
    # Transparent padding varies on every Adele frame. Add headroom before
    # rotating the crown, recording the exact source pivot offset.
    frames = []
    for suffix in (".png", "_n.png"):
        with Image.open(core.ADELE_DIR / (key.source + suffix)) as src:
            img = Image.new("RGBA", (src.width + 72, src.height + 72))
            img.paste(src.convert("RGBA"), (36, 36))
            frames.append(img)
    albedo, normal = frames
    if albedo.size != normal.size:
        raise ValueError(f"{key.source}: source normal size mismatch")
    cx, cy = albedo.width // 2, albedo.height // 2
    crown_pose(albedo, normal, (cx + key.x, cy + key.y), key.tilt, patch)
    albedo = core.remap_adele_colors(albedo)
    if key.heart is not None:
        collar(albedo, (cx + key.x, cy + key.y))
        paint_heart(albedo, (cx + key.heart[0], cy + key.heart[1]))
    normal.putalpha(albedo.getchannel("A"))
    l, t, r, b = albedo.getbbox()
    frame = albedo.crop((l, t, r, b)), normal.crop((l, t, r, b))
    for layer in frame:
        layer.info["source_pivot"] = cx - l, cy - t
    return frame


BLADE_COLORS = {core.SCYTHE_IVORY, core.SCYTHE_SHADOW, core.STORM_CRIMSON, core.PLASMA_GOLD}


def _islands(image):
    alpha = image.getchannel("A").tobytes()
    return core._components([alpha[i:i + image.width] for i in range(0, len(alpha), image.width)])


def _detached_pixels(image, colors):
    """Count detached 8-connected islands containing at least one weapon pixel."""
    px = image.load()
    islands = sorted(_islands(image), key=len, reverse=True)
    return sum(len(g) for g in islands[1:] if any(px[p][:3] in colors for p in g))


def _check_blade(key, cell):
    with Image.open(core.ADELE_DIR / f"{key.source}.png") as source:
        old = _detached_pixels(source.convert("RGBA"), {
            core.SCYTHE_IVORY_SOURCE, core.SCYTHE_SHADOW_SOURCE, (255, 0, 255),
        })
    new = _detached_pixels(cell, BLADE_COLORS)
    if new > old:
        raise ValueError(f"{key.source}: detached blade pixels increased from {old} to {new}")


def _forward_axis(src, dst):
    """Project each source pixel center using the exact sheet transform."""
    return [lo + round(k * (hi - lo - 1) / (b - a - 1))
            for a, b, lo, hi in zip(src, src[1:], dst, dst[1:])
            for k in range(b - a)]


def _restore_tips(source, projected, map_x, map_y):
    """Keep thin scythes connected without dilating, crossing cloth or adding new tips."""
    albedo, normal = source
    out, out_normal = projected
    px, src = out.load(), albedo.load()
    islands = _islands(out)
    if len(islands) < 2:
        return
    labels = {p: i for i, group in enumerate(islands) for p in group
              if px[p][:3] in BLADE_COLORS}
    if len(set(labels.values())) < 2:
        return

    # A pixel is eligible only if it was opaque on this same continuous blade
    # BEFORE projection and was skipped in the packed sampling. Keep the exact
    # source normal. Never span a genuine hole or overwrite a single body pixel.
    mask = [[src[x, y][3] and src[x, y][:3] in BLADE_COLORS
             for x in range(albedo.width)] for y in range(albedo.height)]
    for blade in core._components(mask):
        if not any(src[p][:3] in (core.SCYTHE_IVORY, core.SCYTHE_SHADOW) for p in blade):
            continue
        projected_blade = {(map_x[x], map_y[y]): (x, y) for x, y in blade}
        ends = {p: labels[p] for p in projected_blade if p in labels}
        if len(set(ends.values())) < 2:
            continue
        # Simultaneous breadth-first search from both sides of every break.
        # A diagonal can lose several rows of a one-pixel edge. Restore the
        # shortest source-supported chain once; never widen it into a strip.
        queue = deque(ends)
        paths = {p: () for p in ends}
        groups = {i: i for i in ends.values()}
        while queue and len(set(groups.values())) > 1:
            p = queue.popleft()
            x, y = p
            for u in (x - 1, x, x + 1):
                for v in (y - 1, y, y + 1):
                    q = u, v
                    if q not in projected_blade:
                        continue
                    if q not in ends:
                        if not px[q][3]:
                            ends[q] = ends[p]
                            paths[q] = paths[p] + (q,)
                            queue.append(q)
                        continue
                    first, second = groups[ends[p]], groups[ends[q]]
                    if first == second:
                        continue
                    for point in paths[p] + paths[q]:
                        original = projected_blade[point]
                        px[point] = src[original]
                        out_normal.putpixel(point, normal.getpixel(original))
                    groups = {k: first if g == second else g for k, g in groups.items()}


def fit_poses(attack, frames):
    """Apply a single projection to both channels of every pose in the clip.

    A horizontal sweep can extend 175 pixels from the actor, while the largest
    destination only has 129 per side. Keep the face, heart and hands at native
    resolution. Foreshorten the outer reaches of the swing together, never fit
    an individual bbox (that would pump the entire body from frame to frame).
    """
    pivots = [a.info["source_pivot"] for a, _ in frames]
    left = max(x for x, _ in pivots)
    right = max(a.width - x for (a, _), (x, _) in zip(frames, pivots))
    top = max(y for _, y in pivots)
    bottom = max(a.height - y for (a, _), (_, y) in zip(frames, pivots))
    half = attack.width // 2 - 3
    ox = min(half, left)
    max_h = CELL_H - PAD - 5
    # Retain an unscaled 88px body and the 43px landing tip across the sheet. Only dive and blink
    # need additional headroom to clear both the high arc and its landing.
    x_in = (0, left - 44, left + 44, left + right)
    x_out = (0, ox - 44, ox + 44, ox + min(half, right))
    if top + bottom <= max_h:
        y_in = y_out = (0, top + bottom)
        oy = top
    else:
        y_in = (0, top - 158, top - 45, top + bottom)
        excess = top + bottom - max_h
        oy = top - round(excess * (top - 158) / (top + bottom - 113))
        y_out = (0, oy - 158, oy - 45, max_h)

    def project(layer, pivot):
        x, y = pivot
        full = Image.new("RGBA", (x_in[-1], y_in[-1]))
        full.paste(layer, (left - x, top - y))
        target = Image.new("RGBA", (x_out[-1], y_out[-1]))
        for i in range(3):
            for j in range(len(y_in) - 1):
                box = (x_in[i], y_in[j], x_in[i + 1], y_in[j + 1])
                size = (x_out[i + 1] - x_out[i], y_out[j + 1] - y_out[j])
                # Sample first/last pixel centers exactly so a one-pixel
                # plasma tip at the outer extreme isn't lost to rounding.
                part = full.crop(box)
                sx, sy = (part.width - 1) / (size[0] - 1), (part.height - 1) / (size[1] - 1)
                tile = part.transform(size, Image.Transform.AFFINE,
                                      (sx, 0, (1 - sx) / 2, 0, sy, (1 - sy) / 2),
                                      resample=Image.Resampling.NEAREST)
                target.paste(tile, (x_out[i], y_out[j]))
        target.info["source_pivot"] = ox, oy
        return target

    map_x = _forward_axis(x_in, x_out)
    map_y = _forward_axis(y_in, y_out)
    result = []
    for pair, pivot in zip(frames, pivots, strict=True):
        x, y = pivot
        projected = project(pair[0], pivot), project(pair[1], pivot)
        _restore_tips(pair, projected, map_x[left - x:], map_y[top - y:])
        result.append(projected)
    return result


def validate(attack, sheet, normal, frames):
    w, cols = attack.width, attack.cols
    if sheet.size != (cols * w, CELL_H * 2) or normal.size != sheet.size:
        raise ValueError(f"{attack.name}: incorrect sheet dimensions")
    alpha = sheet.getchannel("A")
    if ImageChops.difference(alpha, normal.getchannel("A")).getbbox():
        raise ValueError(f"{attack.name}: albedo and normal masks differ")
    if any(value not in (0, 255) for _, value in alpha.getcolors()):
        raise ValueError(f"{attack.name}: non-binary alpha")
    palette = set(core.PURPLE_TARGET.values()) | core.PRESERVED_BONE | {
        core.GOLD, core.BRONZE, core.PLASMA_GOLD, core.INK, core.STORM_CRIMSON,
        core.SCYTHE_IVORY, core.SCYTHE_SHADOW, (209, 47, 63),
    }
    cells = []
    for i, (key, (frame, _)) in enumerate(zip(attack.keys, frames, strict=True)):
        row, col = divmod(i, cols)
        box = (w * col, CELL_H * row, w * (col + 1), CELL_H * (row + 1))
        cell = sheet.crop(box)
        bounds = cell.getbbox()
        if (not bounds or bounds[0] < 3 or bounds[1] < 5
                or bounds[2] > w - 3 or bounds[3] > CELL_H - PAD):
            raise ValueError(f"{key.source}: empty or clipped cell {bounds}")
        colors = {rgb[:3] for _, rgb in cell.getcolors(w * CELL_H) if rgb[3]}
        if colors - palette or not {core.GOLD, core.BRONZE} <= colors:
            raise ValueError(f"{key.source}: missing crown or wrong palette {colors - palette}")
        if attack.name != "ult_overdrive" and core.SCYTHE_IVORY not in colors:
            raise ValueError(f"{key.source}: missing blade")
        if attack.name != "ult_overdrive":
            _check_blade(key, cell)
        # Exact center registration of the final, top-row-first packed pixels.
        px, py = frame.info["source_pivot"]
        dx, dy = w // 2 - px, CELL_H - PAD - frame.height
        expected = Image.new("RGBA", cell.size)
        expected.paste(frame, (dx, dy), frame)
        if cell.tobytes() != expected.tobytes():
            raise ValueError(f"{key.source}: packed pivot or cell order changed")
        # The native central band includes the crown and all visible eye pixels.
        x, y = w // 2 + key.x, dy + py + key.y
        head = cell.crop((x - 26, y - 30, x + 26, y + 12))
        pixels = head.load()
        groups = core._components([[pixels[u, v][3] > 0 for u in range(head.width)]
                                   for v in range(head.height)])
        # Collar accents start two pixels below the eye and are not prongs.
        crowns = [group for group in groups
                  if any(v < 32 and pixels[u, v][:3] == core.GOLD for u, v in group)]
        if len(crowns) != 1 or not any(pixels[p][:3] == core.BONE for p in crowns[0]):
            raise ValueError(f"{key.source}: detached crown")
        cells.append(cell)
    if max(cell.getbbox()[3] for cell in cells) != CELL_H - PAD:
        raise ValueError(f"{attack.name}: lower envelope off y=296")
    return cells


def main():
    patch = core.extract_storm_crown_patch(
        core.ANCHOR_DIR / "anchor_death_phase2_idle.png",
        core.ANCHOR_DIR / "anchor_death_phase2_idle_normal.png",
    )
    pitch_y = CELL_H + 26
    width = max((s.width + 8) * s.cols for s in ATTACKS)
    contact = Image.new("RGBA", (width, len(ATTACKS) * 2 * pitch_y), (24, 16, 26, 255))
    draw = ImageDraw.Draw(contact)
    font = ImageFont.load_default()
    for index, attack in enumerate(ATTACKS):
        if len(attack.keys) != attack.cols * 2:
            raise ValueError(f"{attack.name}: expected {attack.cols * 2} keys")
        frames = fit_poses(attack, [remodel(key, patch) for key in attack.keys])
        stem = f"spr_bossdeath_p2_{attack.name}_01"
        albedo_path = core.PHASE2_DIR / f"{stem}.png"
        normal_path = core.PHASE2_DIR / f"{stem}_normal.png"
        core.build_sprite_sheet(frames, attack.width, CELL_H, attack.cols, 2,
                                albedo_path, normal_path, cloak_bottom_pad=PAD)
        cells = validate(attack, core._rgba(albedo_path), core._rgba(normal_path), frames)
        # The contact shows the actual exported cells, 1:1, in importer order.
        for i, (key, cell) in enumerate(zip(attack.keys, cells, strict=True)):
            row, col = divmod(i, attack.cols)
            x = 4 + col * (attack.width + 8)
            y = 20 + (index * 2 + row) * pitch_y
            contact.paste(cell, (x, y), cell.getchannel("A"))
            draw.rectangle((x - 1, y - 1, x + attack.width, y + CELL_H), outline=(74, 53, 72))
            draw.text((x, y - 18), f"{attack.name}_{i:02d} / {key.source}",
                      font=font, fill=(220, 205, 220))
        print(f"{attack.name}: {attack.cols}x2, {len(cells)} packed cells, "
              "paired binary alpha, attached crowns, no off-palette pixels", flush=True)
    core.CONTACT_DIR.mkdir(parents=True, exist_ok=True)
    contact.save(core.CONTACT_DIR / "batch_b_contact.png", optimize=True)


if __name__ == "__main__":
    main()
