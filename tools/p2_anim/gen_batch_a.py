"""Build the four T09 Phase 2 locomotion, awakening and defeat sheets.

Run from the checkout: python tools/p2_anim/gen_batch_a.py
Source indices are explicit: a glob for walk_* would also pick walk_flipSide_* and
walk_toIdle_*. Keep the clip boundaries in BossDeathAssetImporter, not the old
6-stun/12-defeat split in the early art proposal.
"""
from __future__ import annotations

from PIL import Image, ImageChops, ImageDraw, ImageFont

if __package__:
    from . import remodel_core as core
else:
    import remodel_core as core


CELL = (176, 312)
LAYOUTS = {"idle": (8, 1), "move": (9, 2), "awaken": (8, 2), "stun_defeat": (9, 2)}
ANCHOR = core.ANCHOR_DIR / "anchor_death_phase2_idle.png"
ANCHOR_NORMAL = core.ANCHOR_DIR / "anchor_death_phase2_idle_normal.png"
FramePair = tuple[Image.Image, Image.Image]
ECLIPSE_RED = (209, 47, 63)
PHASE2_COLORS = set(core.PURPLE_TARGET.values()) | core.PRESERVED_BONE | {
    core.INK, core.BRONZE, core.GOLD, core.PLASMA_GOLD, core.STORM_CRIMSON,
    core.SCYTHE_IVORY, core.SCYTHE_SHADOW, ECLIPSE_RED,
}

# Continuous forward lean -> brake -> backdrift -> turn back into the loop.
MOVE = (
    "walk_00", "walk_01", "walk_02",
    "walk_toIdle_00", "walk_toIdle_01", "walk_toIdle_02", "walk_toIdle_03", "walk_toIdle_04",
    "walkBack_05", "walkBack_07", "walkBack_09", "walkBack_11", "walkBack_13", "walkBack_16",
    "walk_flipSide_04", "walk_flipSide_05", "walk_flipSide_07", "walk_flipSide_09",
)
AWAKEN = (11, 12, 13, 14, 15, 16, 17, 20, 21, 22, 23, 24, 25, 29, 30, 32)
LIFT = (0, 1, 3, 5, 8, 11, 14, 16, 17, 17, 16, 15, 14, 13, 12, 12)
# Hand closing over the eclipse heart; then the crown drops alone, no corpse.
FRACTURE = (25, 26, 27, 28, 29, 30)


def _remodel(name: str, crown: FramePair, pulse: float) -> FramePair:
    path = core.ADELE_DIR / f"{name}.png"
    normal = path.with_name(f"{name}_n.png")
    if not normal.is_file():
        raise FileNotFoundError(normal)
    image, normal_map = core.remodel_frame(path, normal, *crown, pulse_phase=pulse)
    # On a forward lean the second rim below the collar belongs to a sleeve.
    # Keep that cloth crimson, and show an eye even if it meets the circlet.
    source = core._rgba(path)
    cx, brow, ok = core.detect_skull_and_brow(source)
    if not ok:
        raise ValueError(f"{name}: missing Adele landmark")
    px, py = image.info["source_pivot"]
    dx, dy = round(px - source.width / 2), round(py - source.height / 2)
    for y in range(brow, brow + 17):
        for x in range(cx - 6, cx + 22):
            color = source.getpixel((x, y))
            if color == (255, 0, 0, 255):
                image.putpixel((x + dx, y + dy), (*core.PLASMA_GOLD, 255))
            elif (
                name.startswith(("walk", "stun_")) and x >= cx + 7 and y >= brow + 10
                and color[:3] in core.PURPLE_TARGET
                and image.getpixel((x + dx, y + dy))[:3] in {core.GOLD, core.PLASMA_GOLD, core.BRONZE}
            ):
                image.putpixel((x + dx, y + dy), (*core.PURPLE_TARGET[color[:3]], 255))
    if name == "walk_02":
        # Foreshortening leaves 15 visible rib pixels, below the generic
        # detector's 20. Key the same 4x6-radius pulse to the visible sternum.
        hx, hy = cx + dx - 11, brow + dy + 15
        for y in range(hy - 6, hy + 7):
            for x in range(hx - 4, hx + 5):
                radius = 3 * abs(x - hx) + 2 * abs(y - hy)
                if radius <= 12 and image.getpixel((x, y))[3]:
                    rgb = core.PLASMA_GOLD if radius <= 4 else core.STORM_CRIMSON if radius <= 8 else ECLIPSE_RED
                    image.putpixel((x, y), (*rgb, 255))
    return image, normal_map


def _offset(pair: FramePair, dx: int = 0, dy: int = 0) -> None:
    # Both layers must receive the same transform, including crown expansion.
    for image in pair:
        cx, cy = image.info["source_pivot"]
        image.info["source_pivot"] = cx - dx, cy - dy


def _ignite(crown: FramePair, index: int) -> FramePair:
    """Sweep the approved highlight ramp from the circlet to the prongs."""
    image, normal = crown
    glow = image.copy()
    dim = {core.PLASMA_GOLD: core.GOLD, core.GOLD: core.BRONZE}
    line = image.height - (index - 6) * 5
    for y in range(image.height):
        for x in range(image.width):
            r, g, b, a = image.getpixel((x, y))
            if a and y < line and (r, g, b) in dim:
                glow.putpixel((x, y), (*dim[r, g, b], 255))
            elif a and line <= y < line + 4 and (r, g, b) in (core.GOLD, core.BRONZE):
                glow.putpixel((x, y), (*core.PLASMA_GOLD, 255))
    return glow, normal


def _dissolve(pair: FramePair, step: int, crown_height: int) -> None:
    """A rising, stepped ember edge. Keep crown and paired normal mask intact."""
    image, normal = pair
    left, top, right, bottom = image.getbbox()
    face = top + crown_height
    cut = bottom - round((bottom - face) * (0, .14, .34, .56, .76, .94)[step])
    pixels = image.load()
    for y in range(face, bottom):
        for x in range(left, right):
            if not pixels[x, y][3]:
                continue
            # Fixed 3x3 blocks, not fresh noise every frame.
            shard = ((x // 3) * 17 + (y // 3) * 31) % 13
            distance = cut + shard - 6 - y
            if distance < 0:
                pixels[x, y] = core.TRANSPARENT
            elif distance < 3:
                pixels[x, y] = (*(core.PLASMA_GOLD if distance == 0 else core.STORM_CRIMSON), 255)
    normal.putalpha(image.getchannel("A"))


def _defeat(crown: FramePair):
    # The bowed stun pose hides the face. Register the approved anchor skull
    # directly to the circlet instead of placing it on the neighbouring arm.
    face = [core._rgba(p).crop((75, 37, 85, 46)) for p in (ANCHOR, ANCHOR_NORMAL)]
    for i, frame in enumerate((0, 4, 7, 12, 16, 20, 24, 28)):
        name = f"stun_{frame:02d}"
        pair = _remodel(name, crown, i / 8)
        top = pair[0].getbbox()[1]
        x = pair[0].crop((0, top, pair[0].width, top + 1)).getbbox()[0]
        y = top + crown[0].height
        for image, patch in zip(pair, face):
            image.paste(patch, (x - 5, y), face[0].getchannel("A"))
        yield name, pair
    for step, frame in enumerate(FRACTURE):
        name = f"implosion_{frame:02d}"
        pair = _remodel(name, crown, 1.0)
        if step:
            _dissolve(pair, step, crown[0].height)
        yield name, pair
    # The source center sits 32px above the deepest trailing edge in this clip.
    # Accelerate from the skull position and land at the shared robe baseline.
    for step, (x, bottom) in enumerate(((17, -89), (14, -63), (10, -22), (6, 32))):
        pair = tuple(layer.copy() for layer in crown)
        for layer in pair:
            layer.info["source_pivot"] = layer.width // 2 - x, layer.height - bottom
        yield f"crown_drop_{step:02d}", pair


def _frames(key: str, crown: FramePair):
    if key == "idle":
        for i, (path, normal) in enumerate(core.sample_adele_sequence("idle", 8)):
            yield path.stem, core.remodel_frame(path, normal, *crown, pulse_phase=i / 8)
    elif key == "move":
        for i, name in enumerate(MOVE):
            pair = _remodel(name, crown, i / len(MOVE))
            # One translation for the entire loop lets the long leftward cloak
            # fit at 1:1 without scaling each pose to a different bounding box.
            _offset(pair, dx=9)
            yield name, pair
    elif key == "awaken":
        for i, (frame, lift) in enumerate(zip(AWAKEN, LIFT, strict=True)):
            name = f"invocation_start_{frame:02d}"
            pair = _remodel(name, _ignite(crown, i), float(7 <= i <= 12))
            _offset(pair, dy=-lift)
            yield name, pair
    elif key == "stun_defeat":
        yield from _defeat(crown)
    else:
        raise ValueError(key)


def check_sheet(key: str, sheet: Image.Image, normal: Image.Image) -> list[Image.Image]:
    cols, rows = LAYOUTS[key]
    w, h = CELL
    if sheet.size != (cols * w, rows * h) or normal.size != sheet.size:
        raise ValueError(f"{key}: incorrect pair dimensions {sheet.size}, {normal.size}")
    alpha = sheet.getchannel("A")
    if ImageChops.difference(alpha, normal.getchannel("A")).getbbox():
        raise ValueError(f"{key}: normal mask does not match albedo")
    if any(0 < value < 255 for _, value in alpha.getcolors()):
        raise ValueError(f"{key}: non-binary alpha")
    cells = []
    for i in range(cols * rows):
        r, col = divmod(i, cols)
        cell = sheet.crop((col * w, r * h, (col + 1) * w, (r + 1) * h))
        box = cell.getbbox()
        if not box or min(box[0], box[1], w - box[2], h - box[3]) < 1:
            raise ValueError(f"{key}_{i:02d}: empty or clipped cell {box}")
        colors = {rgba[:3] for _, rgba in cell.getcolors(w * h) if rgba[3]}
        if colors - PHASE2_COLORS:
            raise ValueError(f"{key}_{i:02d}: off-palette {colors - PHASE2_COLORS}")
        if not {core.BRONZE, core.GOLD} <= colors:
            raise ValueError(f"{key}_{i:02d}: missing crown")
        if key == "move":
            # Count the chest only: the crown also contains three red pixels.
            chest = cell.crop((0, box[1] + 21, w, box[1] + 66))
            red = sum(n for n, color in chest.getcolors(w * h) if color == (*ECLIPSE_RED, 255))
            if red < 20:
                raise ValueError(f"move_{i:02d}: Eclipse Heart missing or incomplete ({red} red pixels)")
        cells.append(cell)
    if max(cell.getbbox()[3] for cell in cells) != h - 16:
        raise ValueError(f"{key}: expected shared lower envelope at y=296")
    return cells


def main() -> None:
    crown = core.extract_storm_crown_patch(ANCHOR, ANCHOR_NORMAL)
    w, h = CELL
    # Keep full 1:1 cells in the same top-down order Unity imports.
    pitch_x, pitch_y = w + 8, h + 26
    total_rows = sum(rows for _, rows in LAYOUTS.values())
    contact = Image.new("RGBA", (9 * pitch_x, total_rows * pitch_y), (24, 16, 26, 255))
    draw = ImageDraw.Draw(contact)
    font = ImageFont.load_default()
    start_row = 0
    for key, (cols, rows) in LAYOUTS.items():
        names, pairs = zip(*_frames(key, crown))
        if len(pairs) != rows * cols:
            raise ValueError(f"{key}: expected {rows * cols} frames; got {len(pairs)}")
        stem = f"spr_bossdeath_p2_{key}_01"
        albedo_path = core.PHASE2_DIR / f"{stem}.png"
        normal_path = core.PHASE2_DIR / f"{stem}_normal.png"
        core.build_sprite_sheet(pairs, w, h, cols, rows, albedo_path, normal_path)
        cells = check_sheet(key, core._rgba(albedo_path), core._rgba(normal_path))
        for i, (name, cell) in enumerate(zip(names, cells, strict=True)):
            r, col = divmod(i, cols)
            x = col * pitch_x + 4
            y = (start_row + r) * pitch_y + 20
            contact.paste(cell, (x, y), cell.getchannel("A"))
            draw.rectangle((x - 1, y - 1, x + w, y + h), outline=(74, 53, 72, 255))
            draw.text((x, y - 18), f"{key}_{i:02d} / {name}", font=font, fill=(220, 205, 220, 255))
        start_row += rows
        print(f"{key}: {cols}x{rows}, {len(cells)} active frames, exact alpha pair, 0 off-palette pixels")
    core.CONTACT_DIR.mkdir(parents=True, exist_ok=True)
    contact.save(core.CONTACT_DIR / "batch_a_contact.png", optimize=True)


if __name__ == "__main__":
    main()
