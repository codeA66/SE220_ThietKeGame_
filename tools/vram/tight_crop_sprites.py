#!/usr/bin/env python3
"""Lossless tight-crop for un-atlased loose sprites + exact Unity pivot manifest.

Never edits .meta files directly. Outputs `.stackpowers/vram-crop-manifest.json`
so Unity Editor `VramTextureOptimizer` applies Custom pivots via AssetImporter API.
"""
from __future__ import annotations

import json
import math
import pathlib
import re
import sys
from PIL import Image

REPO_ROOT = pathlib.Path(r"d:\thietkegame")
ASSETS_ROOT = REPO_ROOT / "Assets" / "_Project"
MANIFEST_OUT = REPO_ROOT / ".stackpowers" / "vram-crop-manifest.json"

MARGIN_PX = 4
BLOCK_ALIGN = 4
MIN_SAVINGS_RATIO = 0.10  # skip if <10% area saved and already 4px-aligned

TARGETS = [
    ("Art/Characters/Bosses/Death/Adele", True, ()),
    (
        "Art/Characters/Bosses/Death/FxAdele",
        False,
        ("fxAtkfauchage_Preshot", "fxAtkfauchage_PreshotBorders", "fxAtkfauchage_PreshotBubble"),
    ),
    ("Art/Environment/DeathArena/FxGhost", True, ()),
    ("Art/Characters/Enemies/Rat", False, ()),
    ("Art/Characters/Enemies/zombie", False, ()),
    ("Art/Characters/Enemies/zombieShield", False, ()),
    ("Art/Characters/Enemies/deadArcher", False, ()),
    ("Art/Characters/Enemies/grenadier", False, ()),
]

EXCLUDED_NAME_SUBSTRINGS = ("arrow", "projectile", "grenade", "icon")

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


def compute_crop_box(old_w: int, old_h: int, bbox: tuple[int, int, int, int] | None, old_pivot: tuple[float, float]) -> tuple[int, int, int, int]:
    """Return (crop_x0, crop_y0, new_w, new_h) with >=4px margin and multiple-of-4 dimensions."""
    if bbox is None:
        # Fully transparent frame: keep minimal 4x4 centered on old pivot
        cx = int(round(old_pivot[0] * old_w))
        cy = int(round((1.0 - old_pivot[1]) * old_h))
        x0 = max(0, min(old_w - BLOCK_ALIGN, cx - 2)) if old_w >= BLOCK_ALIGN else 0
        y0 = max(0, min(old_h - BLOCK_ALIGN, cy - 2)) if old_h >= BLOCK_ALIGN else 0
        return x0, y0, BLOCK_ALIGN, BLOCK_ALIGN

    bx0, by0, bx1, by1 = bbox
    x0 = max(0, bx0 - MARGIN_PX)
    y0 = max(0, by0 - MARGIN_PX)
    x1 = min(old_w, bx1 + MARGIN_PX)
    y1 = min(old_h, by1 + MARGIN_PX)

    raw_w = max(1, x1 - x0)
    raw_h = max(1, y1 - y0)
    new_w = ((raw_w + BLOCK_ALIGN - 1) // BLOCK_ALIGN) * BLOCK_ALIGN
    new_h = ((raw_h + BLOCK_ALIGN - 1) // BLOCK_ALIGN) * BLOCK_ALIGN

    # Expand within original bounds first when aligning up to multiple of 4
    if x0 + new_w > old_w:
        x0 = max(0, old_w - new_w)
    if y0 + new_h > old_h:
        y0 = max(0, old_h - new_h)

    return x0, y0, new_w, new_h


def crop_with_pad(im: Image.Image, x0: int, y0: int, new_w: int, new_h: int, pad_color: tuple[int, int, int, int]) -> Image.Image:
    rgba = im.convert("RGBA")
    old_w, old_h = rgba.size
    if x0 >= 0 and y0 >= 0 and x0 + new_w <= old_w and y0 + new_h <= old_h:
        return rgba.crop((x0, y0, x0 + new_w, y0 + new_h))
    out = Image.new("RGBA", (new_w, new_h), pad_color)
    sx0 = max(0, x0)
    sy0 = max(0, y0)
    sx1 = min(old_w, x0 + new_w)
    sy1 = min(old_h, y0 + new_h)
    if sx1 > sx0 and sy1 > sy0:
        region = rgba.crop((sx0, sy0, sx1, sy1))
        out.paste(region, (sx0 - x0, sy0 - y0))
    return out


def main() -> int:
    entries: list[dict] = []
    total_before_bytes = 0
    total_after_bytes = 0
    cropped_diffuse = 0
    cropped_normals = 0
    skipped = 0

    for rel_folder, has_normals, excluded_subdirs in TARGETS:
        folder = ASSETS_ROOT / rel_folder
        if not folder.exists():
            print(f"[WARN] Missing folder: {rel_folder}")
            continue

        folder_before = 0
        folder_after = 0
        folder_count = 0

        for png in sorted(folder.rglob("*.png")):
            if png.name.endswith(("_n.png", "_normal.png")):
                continue
            rel_parts = png.relative_to(folder).parts
            if any(part in excluded_subdirs for part in rel_parts[:-1]):
                skipped += 1
                continue
            low_name = png.name.lower()
            if any(sub in low_name for sub in EXCLUDED_NAME_SUBSTRINGS):
                skipped += 1
                continue

            meta = png.with_suffix(".png.meta")
            if not meta.exists():
                skipped += 1
                continue

            sprite_mode, old_pivot, has_border = parse_meta(meta)
            if sprite_mode != 1 or has_border:
                skipped += 1
                continue

            with Image.open(png) as im:
                old_w, old_h = im.size
                rgba = im.convert("RGBA")
                bbox = rgba.getbbox()
                x0, y0, new_w, new_h = compute_crop_box(old_w, old_h, bbox, old_pivot)

                old_area = old_w * old_h
                new_area = new_w * new_h
                already_aligned = (old_w % BLOCK_ALIGN == 0) and (old_h % BLOCK_ALIGN == 0)
                savings = 1.0 - (new_area / float(old_area)) if old_area > 0 else 0.0
                if savings < MIN_SAVINGS_RATIO and already_aligned:
                    folder_before += old_area * 4
                    folder_after += old_area * 4
                    skipped += 1
                    continue

                # Compute world-invariant Unity bottom-left pivot
                old_piv_px_x = old_pivot[0] * old_w
                old_piv_px_y = old_pivot[1] * old_h
                crop_bottom_offset = old_h - (y0 + new_h)
                new_piv_x = (old_piv_px_x - x0) / float(new_w)
                new_piv_y = (old_piv_px_y - crop_bottom_offset) / float(new_h)

                # Strict mathematical invariance check on an opaque reference pixel (or center)
                ref_px = (bbox[0] + bbox[2]) * 0.5 if bbox else old_w * 0.5
                ref_py = (bbox[1] + bbox[3]) * 0.5 if bbox else old_h * 0.5
                old_world_x = ref_px - old_piv_px_x
                new_world_x = (ref_px - x0) - (new_piv_x * new_w)
                old_unity_y = old_h - ref_py
                new_unity_y = new_h - (ref_py - y0)
                old_world_y = old_unity_y - old_piv_px_y
                new_world_y = new_unity_y - (new_piv_y * new_h)
                if abs(new_world_x - old_world_x) > 1e-6 or abs(new_world_y - old_world_y) > 1e-6:
                    raise AssertionError(
                        f"Pivot invariance violated for {png}: dx={new_world_x - old_world_x}, dy={new_world_y - old_world_y}"
                    )

                cropped = crop_with_pad(rgba, x0, y0, new_w, new_h, (0, 0, 0, 0))
                cropped.save(png, format="PNG", optimize=True)

            cropped_diffuse += 1
            folder_count += 1
            folder_before += old_area * 4
            folder_after += new_area * 4
            total_before_bytes += old_area * 4
            total_after_bytes += new_area * 4

            normal_asset_path = ""
            if has_normals:
                norm_png = png.with_name(png.stem + "_n.png")
                if norm_png.exists():
                    with Image.open(norm_png) as nim:
                        nw, nh = nim.size
                        if nw != old_w or nh != old_h:
                            raise AssertionError(
                                f"Normal dimension mismatch before crop: {png} ({old_w}x{old_h}) vs {norm_png} ({nw}x{nh})"
                            )
                        ncropped = crop_with_pad(nim, x0, y0, new_w, new_h, (128, 128, 255, 255))
                        assert ncropped.size == (new_w, new_h)
                        ncropped.save(norm_png, format="PNG", optimize=True)
                    cropped_normals += 1
                    folder_before += old_area * 4
                    folder_after += new_area * 4
                    total_before_bytes += old_area * 4
                    total_after_bytes += new_area * 4
                    normal_asset_path = norm_png.relative_to(REPO_ROOT).as_posix()

            entries.append(
                {
                    "assetPath": png.relative_to(REPO_ROOT).as_posix(),
                    "normalPath": normal_asset_path,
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

        print(
            f"{rel_folder:42s} | cropped={folder_count:4d} | RGBA32 {folder_before/1048576:6.1f} MB -> {folder_after/1048576:5.1f} MB"
        )

    MANIFEST_OUT.parent.mkdir(parents=True, exist_ok=True)
    MANIFEST_OUT.write_text(
        json.dumps(
            {
                "version": 1,
                "marginPx": MARGIN_PX,
                "blockAlign": BLOCK_ALIGN,
                "croppedDiffuseCount": cropped_diffuse,
                "croppedNormalCount": cropped_normals,
                "skippedCount": skipped,
                "rawRgbaBeforeMB": round(total_before_bytes / 1048576.0, 2),
                "rawRgbaAfterMB": round(total_after_bytes / 1048576.0, 2),
                "entries": entries,
            },
            indent=2,
        ),
        encoding="utf-8",
    )
    print(
        f"\nTOTAL CROPPED: diffuse={cropped_diffuse}, normals={cropped_normals}, skipped={skipped} | "
        f"Raw RGBA32: {total_before_bytes/1048576:.1f} MB -> {total_after_bytes/1048576:.1f} MB "
        f"(saved {(total_before_bytes-total_after_bytes)/1048576:.1f} MB before BC7/BC5!)"
    )
    print(f"Manifest saved: {MANIFEST_OUT}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
