#!/usr/bin/env python3
"""Curated 24-PPU Dead Cells Ossuary asset extractor for Bellwell Stage 2 (Main_Level).

Extracts strictly read-only from Dead Cells v35 res.pak:
  - 35 curated 24-PPU Ossuary architectural & storytelling props from atlas/ossuary.png
    with exact paired same-dimension tangent-space normal maps from atlas/ossuary_n.png
    (0 raw #FF00FF chromakey pixels, clean neutral (128, 128, 255, 255) transparent normal padding).
  - 11 Ossuary parallax scroller textures from scroller/ossuary/*.png.
  - 3 Ossuary palette gradient ramps from gradients/ossuary*.png.

Never creates, modifies, or deletes Unity .meta files.
"""

from __future__ import annotations

import argparse
import io
import struct
import sys
from pathlib import Path
from typing import Dict, List, Tuple

from PIL import Image

DEFAULT_PAK = Path(
    r"D:\decompile\Dead.Cells.v35_LinkNeverDie.Com\Dead.Cells.v35_LinkNeverDie.Com\res.pak"
)
DEFAULT_PAK_TOOL_DIR = Path(r"D:\decompile\DeadCellsDecomp\extracted")

# Curated 35 authentic 24-PPU Dead Cells Ossuary sprites:
# (output_stem, atlas_entry_name, pivot_kind)
# pivot_kind:
#   "bottom" -> bottom-center (0.5, 0.0) for floor-grounded arches, alcoves, sarcophagi, pikes, bone mounds
#   "center" -> center (0.5, 0.5) for wall masonry reliefs, hanging chains/hooks, corner braces, torches
CURATED_OSSUARY_SPRITES: List[Tuple[str, str, str]] = [
    # Architectural arches, portals & crypt alcoves (8)
    ("ossuary_arch_grand_0", "arche_0", "bottom"),
    ("ossuary_arch_chained_1", "arche_1", "bottom"),
    ("ossuary_arch_small", "archeSmall", "bottom"),
    ("ossuary_door_meta", "smallDoorMetaFront", "bottom"),
    ("ossuary_alcove_grate", "alcove_0", "bottom"),
    ("ossuary_alcove_vault", "alcove_1", "bottom"),
    ("ossuary_alcove_chained", "alcove_2", "bottom"),
    ("ossuary_exit_arch", "exitDoor", "bottom"),
    # Grounded crypt storytelling props: iron maiden, coffin, cages, caskets, reliquaries, bone mounds, pikes (16)
    ("ossuary_iron_maiden", "floorJunk/dameDefer", "bottom"),
    ("ossuary_coffin", "floorJunk/filler_44", "bottom"),
    ("ossuary_stocks_rack", "floorJunk/brisegenoux", "bottom"),
    ("ossuary_torture_table", "floorJunk/torture", "bottom"),
    ("ossuary_wood_stand", "floorJunk/fillerp_0", "bottom"),
    ("ossuary_iron_cage", "floorJunk/filler_3", "bottom"),
    ("ossuary_reliquary_bust", "floorJunk/filler_17", "bottom"),
    ("ossuary_stone_casket", "floorJunk/filler_25", "bottom"),
    ("ossuary_armor_pedestal", "floorJunk/filler_27", "bottom"),
    ("ossuary_tomb_chest", "floorJunk/filler_28", "bottom"),
    ("ossuary_crypt_urns", "floorJunk/filler_30", "bottom"),
    ("ossuary_bone_cart", "floorJunk/filler_45", "bottom"),
    ("ossuary_bone_mound_big", "bodyGroundBackBig_1", "bottom"),
    ("ossuary_bone_mound_mid_0", "bodyGroundBackMid_0", "bottom"),
    ("ossuary_bone_mound_mid_1", "bodyGroundBackMid_2", "bottom"),
    ("ossuary_bone_mound_small", "bodyGroundBackSmall_1", "bottom"),
    # Ossuary pikes (2)
    ("ossuary_pike_medium_0", "pikeMedium_0", "bottom"),
    ("ossuary_pike_small_0", "pikeSmall_0", "bottom"),
    # Wall reliefs, hanging iron chains/shrouds, timber braces & wall torch (9)
    ("ossuary_wall_slab_big_0", "stampWallBig_1", "center"),
    ("ossuary_wall_slab_big_1", "stampWallBig_3", "center"),
    ("ossuary_wall_slab_med_0", "stampWallMedium_3", "center"),
    ("ossuary_hanging_shroud_0", "chainBot_0", "center"),
    ("ossuary_hanging_shroud_1", "chainBot_3", "center"),
    ("ossuary_chain_link", "cageChain", "center"),
    ("ossuary_torch_sconce", "torch_0", "center"),
    ("ossuary_brace_left", "woodenCornerLeft", "center"),
    ("ossuary_brace_right", "woodenCornerRight", "center"),
]

PARALLAX_ENTRIES: List[str] = [
    "scroller/ossuary/archeBigBg0.png",
    "scroller/ossuary/archeBigBg1.png",
    "scroller/ossuary/archeBigBg2.png",
    "scroller/ossuary/archeBigFg.png",
    "scroller/ossuary/archeSmallBg_0.png",
    "scroller/ossuary/archeSmallBg_1.png",
    "scroller/ossuary/archeSmallBg_2.png",
    "scroller/ossuary/archeSmallFg_0.png",
    "scroller/ossuary/archeSmallFg_1.png",
    "scroller/ossuary/archeSmallFg_2.png",
    "scroller/ossuary/fog.png",
]

GRADIENT_ENTRIES: List[str] = [
    "gradients/ossuaryMain.png",
    "gradients/ossuaryFrontWalls.png",
    "gradients/ossuaryProps.png",
]


# Exact 2:1 static wide props (e.g. 96x48) are padded cleanly at the top by +4px
# (bottom-anchored, preserving BottomCenter (0.5, 0.0) grounding and mult-4 size)
# so AGS `media check` treats them as single-frame static props (cols=1, rows=1)
# instead of auto-inferring a 2-frame animation strip.
STATIC_TOP_PAD_PX: Dict[str, int] = {
    "ossuary_bone_mound_big": 4,
}


def pad_top_bottom_anchored(img: Image.Image, pad_top: int, fill: Tuple[int, int, int, int]) -> Image.Image:
    if pad_top <= 0:
        return img
    w, h = img.size
    padded = Image.new("RGBA", (w, h + pad_top), fill)
    padded.paste(img, (0, pad_top))
    return padded


def load_pak_tool():
    if str(DEFAULT_PAK_TOOL_DIR) not in sys.path:
        sys.path.insert(0, str(DEFAULT_PAK_TOOL_DIR))
    import pak_tool  # type: ignore

    return pak_tool


def read_pak_bytes(pak_path: Path, data_pos: int, entry) -> bytes:
    with pak_path.open("rb") as fp:
        fp.seek(data_pos + entry.offset)
        return fp.read(entry.size)


def parse_batl(data: bytes) -> Dict[str, Tuple[int, int, int, int, int, int, int, int]]:
    """Parses Dead Cells binary BATL atlas into {name: (x, y, w, h, ox, oy, ow, oh)}."""
    if data[:4] != b"BATL":
        raise ValueError(f"Expected BATL magic header, got {data[:4]!r}")

    pos = 4
    entries: Dict[str, Tuple[int, int, int, int, int, int, int, int]] = {}
    while pos < len(data):
        page_len = data[pos]
        pos += 1
        if page_len == 0:
            break
        pos += page_len  # page texture name
        while pos < len(data):
            name_len = data[pos]
            pos += 1
            if name_len == 0:
                break
            name = data[pos : pos + name_len].decode("utf-8")
            pos += name_len
            _index, x, y, w, h, ox, oy, ow, oh = struct.unpack_from("<HHHHHHHHH", data, pos)
            pos += 18
            entries[name] = (x, y, w, h, ox, oy, ow, oh)

    if pos != len(data):
        raise ValueError(f"BATL parse ended at byte {pos}/{len(data)}")
    return entries


def is_raw_magenta(r: int, g: int, b: int, a: int) -> bool:
    return a > 16 and r >= 200 and b >= 190 and g <= 175 and (r - g) >= 45 and (b - g) >= 35


def build_clean_normal(diff_crop: Image.Image, norm_crop: Image.Image) -> Image.Image:
    """Produces a clean opaque tangent-space normal map matching diffuse dimensions."""
    w, h = diff_crop.size
    if norm_crop.size != (w, h):
        raise ValueError(f"Diffuse/normal size mismatch: {diff_crop.size} vs {norm_crop.size}")

    dpx = list(diff_crop.get_flattened_data())
    npx = list(norm_crop.get_flattened_data())
    out_px = []
    non_flat_count = 0

    for (dr, dg, db, da), (nr, ng, nb, na) in zip(dpx, npx):
        if da <= 8 or na <= 8:
            out_px.append((128, 128, 255, 255))
        else:
            if abs(nr - 128) > 3 or abs(ng - 128) > 3:
                non_flat_count += 1
            out_px.append((nr, ng, max(nb, 128), 255))

    if non_flat_count == 0:
        raise ValueError("Extracted normal crop contains zero directional relief pixels.")

    out = Image.new("RGBA", (w, h))
    out.putdata(out_px)
    return out


def extract_ossuary(pak_path: Path, out_root: Path) -> None:
    pak_tool = load_pak_tool()
    idx = pak_tool.read_pak_index(pak_path)
    by_path = {e.path: e for e in idx.entries}

    sprites_dir = out_root / "Sprites"
    normals_dir = out_root / "Normals"
    parallax_dir = out_root / "Parallax"
    gradients_dir = out_root / "Gradients"

    for d in (sprites_dir, normals_dir, parallax_dir, gradients_dir):
        d.mkdir(parents=True, exist_ok=True)

    atlas_bytes = read_pak_bytes(pak_path, idx.data_pos, by_path["atlas/ossuary.atlas"])
    atlas_entries = parse_batl(atlas_bytes)

    diff_atlas = Image.open(
        io.BytesIO(read_pak_bytes(pak_path, idx.data_pos, by_path["atlas/ossuary.png"]))
    ).convert("RGBA")
    norm_atlas = Image.open(
        io.BytesIO(read_pak_bytes(pak_path, idx.data_pos, by_path["atlas/ossuary_n.png"]))
    ).convert("RGBA")

    if diff_atlas.size != norm_atlas.size:
        raise ValueError(
            f"atlas/ossuary.png ({diff_atlas.size}) != atlas/ossuary_n.png ({norm_atlas.size})"
        )

    print(f"Extracting {len(CURATED_OSSUARY_SPRITES)} curated 24-PPU Ossuary sprites + normals...")
    for stem, atlas_name, pivot_kind in CURATED_OSSUARY_SPRITES:
        if atlas_name not in atlas_entries:
            raise KeyError(f"Missing '{atlas_name}' in atlas/ossuary.atlas")
        x, y, w, h, _ox, _oy, _ow, _oh = atlas_entries[atlas_name]
        box = (x, y, x + w, y + h)
        diff_crop = diff_atlas.crop(box)
        norm_crop = norm_atlas.crop(box)

        # Verify zero raw #FF00FF chromakey pixels on every extracted sprite
        magenta_px = sum(1 for px in diff_crop.get_flattened_data() if is_raw_magenta(*px))
        if magenta_px > 0:
            raise ValueError(
                f"Curated sprite '{stem}' ({atlas_name}) contains {magenta_px} raw magenta pixels!"
            )

        clean_norm = build_clean_normal(diff_crop, norm_crop)

        top_pad = STATIC_TOP_PAD_PX.get(stem, 0)
        if top_pad > 0:
            diff_crop = pad_top_bottom_anchored(diff_crop, top_pad, (0, 0, 0, 0))
            clean_norm = pad_top_bottom_anchored(clean_norm, top_pad, (128, 128, 255, 255))
            w, h = diff_crop.size

        diff_out = sprites_dir / f"{stem}.png"
        norm_out = normals_dir / f"{stem}_n.png"
        diff_crop.save(diff_out, format="PNG", optimize=True)
        clean_norm.save(norm_out, format="PNG", optimize=True)

        print(
            f"  [OK] {stem:26s} <- {atlas_name:24s} {w:3d}x{h:<3d} "
            f"({w / 24.0:5.2f}u x {h / 24.0:5.2f}u) pivot={pivot_kind}"
        )

    print(f"\nExtracting {len(PARALLAX_ENTRIES)} Ossuary parallax scroller layers...")
    for rel_path in PARALLAX_ENTRIES:
        raw = read_pak_bytes(pak_path, idx.data_pos, by_path[rel_path])
        im = Image.open(io.BytesIO(raw))
        dest = parallax_dir / Path(rel_path).name
        dest.write_bytes(raw)
        print(f"  [OK] Parallax/{dest.name:24s} {im.size[0]:3d}x{im.size[1]:<3d} mode={im.mode}")

    print(f"\nExtracting {len(GRADIENT_ENTRIES)} Ossuary gradient ramps...")
    for rel_path in GRADIENT_ENTRIES:
        raw = read_pak_bytes(pak_path, idx.data_pos, by_path[rel_path])
        im = Image.open(io.BytesIO(raw))
        dest = gradients_dir / Path(rel_path).name
        dest.write_bytes(raw)
        print(f"  [OK] Gradients/{dest.name:23s} {im.size[0]:3d}x{im.size[1]:<3d} mode={im.mode}")

    # Final parity & hygiene check
    meta_files = list(out_root.rglob("*.meta"))
    if meta_files:
        raise RuntimeError(f"Unexpected .meta files detected under {out_root}: {meta_files}")

    sprite_pngs = sorted(sprites_dir.glob("*.png"))
    normal_pngs = sorted(normals_dir.glob("*_n.png"))
    if len(sprite_pngs) != len(CURATED_OSSUARY_SPRITES) or len(normal_pngs) != len(CURATED_OSSUARY_SPRITES):
        raise RuntimeError(
            f"Parity mismatch: sprites={len(sprite_pngs)}, normals={len(normal_pngs)}, expected={len(CURATED_OSSUARY_SPRITES)}"
        )

    for sp in sprite_pngs:
        np_file = normals_dir / f"{sp.stem}_n.png"
        if not np_file.exists():
            raise FileNotFoundError(f"Missing paired normal map: {np_file}")
        with Image.open(sp) as s_im, Image.open(np_file) as n_im:
            if s_im.size != n_im.size:
                raise ValueError(f"Dimension mismatch for {sp.name}: {s_im.size} vs {n_im.size}")

    print(
        f"\nSUCCESS: Extracted {len(sprite_pngs)} sprites + {len(normal_pngs)} paired normals "
        f"+ {len(PARALLAX_ENTRIES)} parallax + {len(GRADIENT_ENTRIES)} gradients into {out_root}"
    )


def main() -> int:
    repo_root = Path(__file__).resolve().parent.parent
    default_out = repo_root / "Assets" / "_Project" / "Art" / "Environment" / "Ossuary"

    parser = argparse.ArgumentParser(description="Extract curated 24-PPU Dead Cells Ossuary assets.")
    parser.add_argument("--pak", type=Path, default=DEFAULT_PAK, help="Path to Dead Cells res.pak")
    parser.add_argument("--out", type=Path, default=default_out, help="Output Ossuary asset root")
    args = parser.parse_args()

    extract_ossuary(args.pak, args.out)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
