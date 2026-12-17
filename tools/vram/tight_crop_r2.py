#!/usr/bin/env python3
"""Round 2 VRAM optimization pass:
1. Lossless tight-crop + exact pivot manifest for palette-indexed Player/Sprites
   and Weapons/Bows/PlayerFrames (kept Uncompressed RGBA32, zero palette loss).
2. Minimal 1-3px transparent padding to multiple-of-4 dimensions for large BC7/BC5
   textures that silently fell back to RGBA32 due to non-multiple-of-4 sizes
   (WallTapestry_04, T_GothicDungeon_DungeonProps, DeathArena/Background,
   DeathArena/Tiles/exitDoor, FxAdele/fxAtkfauchage_PreshotBorders).

Never edits .meta files directly; outputs `.stackpowers/vram-crop-manifest-r2.json`
for Unity Editor `VramTextureOptimizer` to apply pivots via AssetImporter API.
"""
from __future__ import annotations

import json
import pathlib
import re
import sys
from PIL import Image

REPO_ROOT = pathlib.Path(r"d:\thietkegame")
ASSETS_ROOT = REPO_ROOT / "Assets" / "_Project"
MANIFEST_OUT = REPO_ROOT / ".stackpowers" / "vram-crop-manifest-r2.json"

UNITY_ALIGNMENT_PIVOTS = {
    0: (0.5, 0.5),
    1: (0.0, 1.0),
    2: (0.5, 1.0),
    3: (1.0, 1.0),
    4: (0.0, 0.5),
    5: (1.0, 0.5),
    6: (0.0, 0.0),
    7: (0.5, 0.0),
    8: (1.0, 0.0),
}


def parse_meta(meta_path: pathlib.Path) -> tuple[int, tuple[float, float], bool]:
    txt = meta_path.read_text(encoding="utf-8", errors="replace")
    sm = re.search(r"^\s*spriteMode:\s*(\d+)", txt, re.M)
    sprite_mode = int(sm.group(1)) if sm else 0
    al = re.search(r"^\s*alignment:\s*(\d+)", txt, re.M)
    align = int(al.group(1)) if al else 0
    pv = re.search(r"^\s*spritePivot:\s*\{x:\s*([^,]+),\s*y:\s*([^}]+)\}", txt, re.M)
    if align in UNITY_ALIGNMENT_PIVOTS:
        pivot = UNITY_ALIGNMENT_PIVOTS[align]
    elif pv:
        pivot = (float(pv.group(1)), float(pv.group(2)))
    else:
        pivot = (0.5, 0.5)
    bd = re.search(
        r"^\s*spriteBorder:\s*\{x:\s*([^,]+),\s*y:\s*([^,]+),\s*z:\s*([^,]+),\s*w:\s*([^}]+)\}",
        txt,
        re.M,
    )
    has_border = bool(bd and any(abs(float(bd.group(i))) > 1e-6 for i in range(1, 5)))
    return sprite_mode, pivot, has_border


def pad_to_mult4_single(
    png: pathlib.Path,
    has_normal: bool,
    symmetric: bool,
    entries: list[dict],
) -> None:
    meta = png.with_suffix(".png.meta")
    if not meta.exists():
        return
    sprite_mode, old_pivot, has_border = parse_meta(meta)
    if sprite_mode != 1 or has_border:
        return
    with Image.open(png) as im:
        old_w, old_h = im.size
        new_w = ((old_w + 3) // 4) * 4
        new_h = ((old_h + 3) // 4) * 4
        if new_w == old_w and new_h == old_h:
            return
        pad_w = new_w - old_w
        pad_h = new_h - old_h
        pad_left = pad_w // 2 if symmetric else 0
        pad_top = pad_h // 2 if symmetric else pad_h  # top-pad preserves bottom-left Y=0
        pad_bottom = pad_h - pad_top

        rgba = im.convert("RGBA")
        out = Image.new("RGBA", (new_w, new_h), (0, 0, 0, 0))
        out.paste(rgba, (pad_left, pad_top))
        out.save(png, format="PNG", optimize=True)

    normal_asset_path = ""
    if has_normal:
        norm_png = png.with_name(png.stem + "_n.png")
        if norm_png.exists():
            with Image.open(norm_png) as nim:
                nrgba = nim.convert("RGBA")
                assert nrgba.size == (old_w, old_h), f"Normal mismatch {norm_png}"
                nout = Image.new("RGBA", (new_w, new_h), (128, 128, 255, 255))
                nout.paste(nrgba, (pad_left, pad_top))
                nout.save(norm_png, format="PNG", optimize=True)
            normal_asset_path = norm_png.relative_to(REPO_ROOT).as_posix()

    new_piv_x = (old_pivot[0] * old_w + pad_left) / float(new_w)
    new_piv_y = (old_pivot[1] * old_h + pad_bottom) / float(new_h)

    # Exact invariance check on pixel (0, old_h-1) [Unity (0, 0)]
    old_wx = 0.0 - old_pivot[0] * old_w
    new_wx = pad_left - new_piv_x * new_w
    old_wy = 0.0 - old_pivot[1] * old_h
    new_wy = pad_bottom - new_piv_y * new_h
    assert abs(old_wx - new_wx) < 1e-6 and abs(old_wy - new_wy) < 1e-6

    entries.append(
        {
            "assetPath": png.relative_to(REPO_ROOT).as_posix(),
            "normalPath": normal_asset_path,
            "oldW": old_w,
            "oldH": old_h,
            "newW": new_w,
            "newH": new_h,
            "cropX0": -pad_left,
            "cropY0": -pad_top,
            "pivotX": round(new_piv_x, 7),
            "pivotY": round(new_piv_y, 7),
        }
    )
    print(f"  PAD-M4: {png.relative_to(ASSETS_ROOT).as_posix()} {old_w}x{old_h} -> {new_w}x{new_h}")


def main() -> int:
    entries: list[dict] = []

    # 1. Lossless tight-crop palette-indexed Player & Bows (margin=2, RGBA32 uncompressed)
    for rel_folder in ("Art/Characters/Player/Sprites", "Art/Weapons/Bows/PlayerFrames"):
        folder = ASSETS_ROOT / rel_folder
        before_b = 0
        after_b = 0
        count = 0
        for png in sorted(folder.rglob("*.png")):
            meta = png.with_suffix(".png.meta")
            if not meta.exists():
                continue
            sprite_mode, old_pivot, has_border = parse_meta(meta)
            if sprite_mode != 1 or has_border:
                continue
            with Image.open(png) as im:
                old_w, old_h = im.size
                rgba = im.convert("RGBA")
                bbox = rgba.getbbox()
                if bbox is None:
                    x0, y0, new_w, new_h = 0, 0, 4, 4
                else:
                    x0 = max(0, bbox[0] - 2)
                    y0 = max(0, bbox[1] - 2)
                    x1 = min(old_w, bbox[2] + 2)
                    y1 = min(old_h, bbox[3] + 2)
                    new_w = max(4, x1 - x0)
                    new_h = max(4, y1 - y0)
                if new_w * new_h >= int(old_w * old_h * 0.90):
                    continue
                old_piv_px_x = old_pivot[0] * old_w
                old_piv_px_y = old_pivot[1] * old_h
                crop_bottom_offset = old_h - (y0 + new_h)
                new_piv_x = (old_piv_px_x - x0) / float(new_w)
                new_piv_y = (old_piv_px_y - crop_bottom_offset) / float(new_h)

                ref_px = (bbox[0] + bbox[2]) * 0.5 if bbox else old_w * 0.5
                ref_py = (bbox[1] + bbox[3]) * 0.5 if bbox else old_h * 0.5
                assert abs(((ref_px - x0) - new_piv_x * new_w) - (ref_px - old_piv_px_x)) < 1e-6
                assert abs(((new_h - (ref_py - y0)) - new_piv_y * new_h) - ((old_h - ref_py) - old_piv_px_y)) < 1e-6

                # Preserve exact RGBA palette index bytes (no color transform, lossless PNG!)
                cropped = rgba.crop((x0, y0, x0 + new_w, y0 + new_h))
                cropped.save(png, format="PNG", optimize=True)

            before_b += old_w * old_h * 4
            after_b += new_w * new_h * 4
            count += 1
            entries.append(
                {
                    "assetPath": png.relative_to(REPO_ROOT).as_posix(),
                    "normalPath": "",
                    "oldW": old_w,
                    "oldH": old_h,
                    "newW": new_w,
                    "newH": new_h,
                    "cropX0": x0,
                    "cropY0": y0,
                    "pivotX": round(new_piv_x, 7),
                    "pivotY": round(new_piv_y, 7),
                }
            )
        print(f"{rel_folder:42s} | cropped={count:4d} | RGBA32 {before_b/1048576:5.1f} MB -> {after_b/1048576:4.1f} MB")

    # 2. Pad T_GothicDungeon_DungeonProps (spriteMode=2) at TOP/RIGHT ONLY so all bottom-left sprite rects stay 100% identical!
    gd_props = ASSETS_ROOT / "Art/Environment/GothicDungeon/Textures/T_GothicDungeon_DungeonProps.png"
    if gd_props.exists():
        with Image.open(gd_props) as im:
            ow, oh = im.size
            nw = ((ow + 3) // 4) * 4
            nh = ((oh + 3) // 4) * 4
            if (nw, nh) != (ow, oh):
                pad_top = nh - oh
                out = Image.new("RGBA", (nw, nh), (0, 0, 0, 0))
                out.paste(im.convert("RGBA"), (0, pad_top))
                out.save(gd_props, format="PNG", optimize=True)
                print(f"  PAD-M4 (spriteMode=2 top-pad): T_GothicDungeon_DungeonProps {ow}x{oh} -> {nw}x{nh}")

    # 3. Pad WallTapestry_04 symmetrically (1px each side -> keeps pivot 0.5,0.5)
    wt = ASSETS_ROOT / "Art/Environment/Prison/Sprites/WallTapestry_04.png"
    if wt.exists():
        pad_to_mult4_single(wt, has_normal=False, symmetric=True, entries=entries)

    # 4. Pad DeathArena/Background (paired diffuse + _n.png)
    bg_dir = ASSETS_ROOT / "Art/Environment/DeathArena/Background"
    if bg_dir.exists():
        for png in sorted(bg_dir.glob("*.png")):
            if png.name.endswith("_n.png"):
                continue
            pad_to_mult4_single(png, has_normal=True, symmetric=False, entries=entries)

    # 5. Pad DeathArena/Tiles/exitDoor (paired) & FxAdele/fxAtkfauchage_PreshotBorders (width 239->240, same height!)
    ed = ASSETS_ROOT / "Art/Environment/DeathArena/Tiles/exitDoor.png"
    if ed.exists():
        pad_to_mult4_single(ed, has_normal=True, symmetric=False, entries=entries)

    pb_dir = ASSETS_ROOT / "Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBorders"
    if pb_dir.exists():
        for png in sorted(pb_dir.glob("*.png")):
            pad_to_mult4_single(png, has_normal=False, symmetric=False, entries=entries)

    MANIFEST_OUT.parent.mkdir(parents=True, exist_ok=True)
    MANIFEST_OUT.write_text(json.dumps({"version": 2, "entries": entries}, indent=2), encoding="utf-8")
    print(f"\nRound 2 manifest saved: {MANIFEST_OUT} ({len(entries)} pivot entries)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
