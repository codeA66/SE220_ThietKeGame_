#!/usr/bin/env python3
"""Extract authentic Dead Cells v35 UI chrome, stat icons, and menu flame/ember VFX
from res.pak into Assets/_Project/Art/UI/DeadCellsExtracted/Resources/DeadCellsUi/.

Strictly read-only against res.pak; writes clean RGBA PNGs only (ZERO .meta files —
Unity's DeadCellsUiAssetImporter configures sprite borders, filtering, and PPU).
"""

from __future__ import annotations

import io
import json
import struct
import sys
from pathlib import Path
from typing import Dict, List, Tuple

from PIL import Image

PAK_PATH = Path(
    r"D:\decompile\Dead.Cells.v35_LinkNeverDie.Com\Dead.Cells.v35_LinkNeverDie.Com\res.pak"
)
PAK_TOOL_DIR = Path(r"D:\decompile\DeadCellsDecomp\extracted")
REPO_ROOT = Path(__file__).resolve().parent.parent
OUT_DIR = REPO_ROOT / "Assets" / "_Project" / "Art" / "UI" / "DeadCellsExtracted" / "Resources" / "DeadCellsUi"
MANIFEST_PATH = REPO_ROOT / "Assets" / "_Project" / "Art" / "UI" / "DeadCellsExtracted" / "deadcells-ui-manifest.json"

sys.path.insert(0, str(PAK_TOOL_DIR))
import pak_tool  # noqa: E402


SpriteRecord = Tuple[str, int, int, int, int, int, int, int, int, int]


def parse_batl(data: bytes) -> List[Tuple[str, List[SpriteRecord]]]:
    if data[:4] != b"BATL":
        raise ValueError(f"Expected BATL magic header, got {data[:4]!r}")
    pos = 4
    pages: List[Tuple[str, List[SpriteRecord]]] = []
    while pos < len(data):
        page_len = data[pos]
        pos += 1
        if page_len == 0:
            break
        page_name = data[pos : pos + page_len].decode("utf-8")
        pos += page_len
        sprites: List[SpriteRecord] = []
        while pos < len(data):
            name_len = data[pos]
            pos += 1
            if name_len == 0:
                break
            name = data[pos : pos + name_len].decode("utf-8")
            pos += name_len
            idx, x, y, w, h, ox, oy, ow, oh = struct.unpack_from("<HHHHHHHHH", data, pos)
            pos += 18
            sprites.append((name, idx, x, y, w, h, ox, oy, ow, oh))
        pages.append((page_name, sprites))
    return pages


def read_pak_file(pak_file, idx: pak_tool.PakIndex, by_path: Dict[str, pak_tool.PakEntry], rel_path: str) -> bytes:
    entry = by_path.get(rel_path)
    if entry is None:
        raise FileNotFoundError(f"Missing entry '{rel_path}' in {idx.pak_path}")
    pak_file.seek(idx.data_pos + entry.offset)
    return pak_file.read(entry.size)


def crop_sprite(sheet: Image.Image, rec: SpriteRecord, preserve_orig_canvas: bool = True) -> Image.Image:
    _, _, x, y, w, h, ox, oy, ow, oh = rec
    cropped = sheet.crop((x, y, x + w, y + h)).convert("RGBA")
    if preserve_orig_canvas and (ow > w or oh > h):
        canvas = Image.new("RGBA", (ow, oh), (0, 0, 0, 0))
        canvas.paste(cropped, (ox, oy))
        return canvas
    return cropped


def extract_sequence_tight(
    sheet: Image.Image,
    records: List[SpriteRecord],
    sample_indices: List[int],
    out_prefix: str,
    category: str,
    manifest_entries: List[dict],
) -> None:
    frames = [crop_sprite(sheet, records[i], preserve_orig_canvas=True) for i in sample_indices]
    # Compute shared union non-transparent bbox across all sampled frames for zero jitter.
    min_x, min_y = 10**9, 10**9
    max_x, max_y = 0, 0
    for img in frames:
        bbox = img.getbbox()
        if bbox:
            min_x = min(min_x, bbox[0])
            min_y = min(min_y, bbox[1])
            max_x = max(max_x, bbox[2])
            max_y = max(max_y, bbox[3])
    if max_x <= min_x or max_y <= min_y:
        raise RuntimeError(f"Empty frame sequence for {out_prefix}")

    for out_i, img in enumerate(frames):
        trimmed = img.crop((min_x, min_y, max_x, max_y))
        file_name = f"{out_prefix}_{out_i:02d}.png"
        out_path = OUT_DIR / file_name
        trimmed.save(out_path, format="PNG", optimize=True)
        manifest_entries.append(
            {
                "file": file_name,
                "resource": f"DeadCellsUi/{out_prefix}_{out_i:02d}",
                "category": category,
                "width": trimmed.width,
                "height": trimmed.height,
                "filter": "Point",
                "border": [0, 0, 0, 0],
            }
        )


def iter_pixels(img: Image.Image):
    if hasattr(img, "get_flattened_data"):
        return img.get_flattened_data()
    return img.getdata()


def normalize_low_alpha(img: Image.Image) -> Image.Image:
    """Dead Cells stores Big scroll watermarks with alpha==15; lift max alpha to 255 while keeping full RGB art."""
    pixels = list(iter_pixels(img))
    max_a = max((p[3] for p in pixels), default=0)
    if max_a <= 0 or max_a >= 200:
        return img
    scale = 255.0 / max_a
    lifted = [(p[0], p[1], p[2], min(255, int(round(p[3] * scale)))) if p[3] > 0 else (0, 0, 0, 0) for p in pixels]
    out = Image.new("RGBA", img.size)
    out.putdata(lifted)
    return out


def make_tintable_white(img: Image.Image) -> Image.Image:
    """Convert a bright colored Dead Cells UI sprite (e.g. cyan selectLeftRight) into a white-tintable RGBA sprite."""
    pixels = list(iter_pixels(img))
    peak = max((max(p[0], p[1], p[2]) for p in pixels if p[3] > 0), default=255)
    inv_peak = 255.0 / max(1, peak)
    out_pixels = []
    for r, g, b, a in pixels:
        if a == 0:
            out_pixels.append((0, 0, 0, 0))
        else:
            v = min(255, int(round(max(r, g, b) * inv_peak)))
            out_pixels.append((v, v, v, a))
    out = Image.new("RGBA", img.size)
    out.putdata(out_pixels)
    return out


def analyze_rgba_stats(img: Image.Image) -> str:
    px = [p for p in iter_pixels(img) if p[3] > 20]
    if not px:
        return "empty"
    avg_r = sum(p[0] for p in px) / len(px)
    avg_g = sum(p[1] for p in px) / len(px)
    avg_b = sum(p[2] for p in px) / len(px)
    max_c = max(max(p[0], p[1], p[2]) for p in px)
    sat = sum(max(p[0], p[1], p[2]) - min(p[0], p[1], p[2]) for p in px) / len(px)
    return f"avgRGB=({avg_r:.0f},{avg_g:.0f},{avg_b:.0f}) max={max_c} avgSat={sat:.1f} opaquePx={len(px)}"


def main() -> int:
    if not PAK_PATH.exists():
        print(f"ERROR: res.pak not found at {PAK_PATH}", file=sys.stderr)
        return 1

    OUT_DIR.mkdir(parents=True, exist_ok=True)
    idx = pak_tool.read_pak_index(PAK_PATH)
    by_path = {e.path: e for e in idx.entries}
    manifest_entries: List[dict] = []

    with open(PAK_PATH, "rb") as pak_file:
        # 1. Load ui.atlas + ui.png
        ui_pages = parse_batl(read_pak_file(pak_file, idx, by_path, "atlas/ui.atlas"))
        ui_sheet = Image.open(io.BytesIO(read_pak_file(pak_file, idx, by_path, "atlas/ui.png"))).convert("RGBA")
        ui_map: Dict[str, SpriteRecord] = {rec[0]: rec for _, sprites in ui_pages for rec in sprites}

        # (atlas_key, out_stem, category, preserve_orig, 9-slice border [L, B, R, T], filter)
        ui_specs = [
            # Authentic Dead Cells UIBox 9-slice frames (exact UIBox.hx border widths)
            ("ui/boxMain", "dc_box_main", "frame", True, [3, 3, 3, 3], "Point"),
            ("ui/boxInfo", "dc_box_info", "frame", True, [5, 5, 5, 5], "Point"),
            ("ui/boxLine", "dc_box_line", "frame", True, [4, 3, 4, 3], "Point"),
            ("ui/boxHud", "dc_box_hud", "frame", True, [2, 2, 2, 2], "Point"),
            ("ui/boxSelect", "dc_box_select", "frame", True, [8, 8, 8, 8], "Point"),
            ("ui/boxSelectRed", "dc_box_select_red", "frame", True, [8, 8, 8, 8], "Point"),
            ("ui/boxCollecorDialog", "dc_box_collector", "frame", True, [20, 20, 20, 20], "Point"),
            ("ui/boxValidation", "dc_box_validation", "frame", True, [8, 8, 8, 8], "Point"),
            ("ui/frameBg", "dc_frame_bg", "frame", False, [8, 6, 8, 6], "Point"),
            # Selection highlight bars, chevrons & crisp horizontal divider
            ("ui/selectLeftRight", "dc_select_leftright", "selection", True, [18, 4, 18, 4], "Bilinear"),
            ("ui/selectMid", "dc_select_mid", "selection", True, [18, 4, 18, 4], "Bilinear"),
            ("ui/arrow", "dc_arrow_right", "chevron", True, [0, 0, 0, 0], "Point"),
            ("ui/arrowLight", "dc_arrow_light", "chevron", True, [0, 0, 0, 0], "Point"),
            ("ui/arrowReverse", "dc_arrow_left", "chevron", True, [0, 0, 0, 0], "Point"),
            ("ui/listArrowROn", "dc_list_arrow_right", "chevron", True, [0, 0, 0, 0], "Point"),
            ("ui/miniMapLine", "dc_divider_line", "divider", True, [6, 0, 6, 0], "Point"),
            ("ui/TranchesPopUpWindow/leftCorner", "dc_corner_left", "ornament", True, [0, 0, 0, 0], "Point"),
            ("ui/TranchesPopUpWindow/rightCorner", "dc_corner_right", "ornament", True, [0, 0, 0, 0], "Point"),
            ("ui/gradientCorner", "dc_gradient_corner", "ornament", True, [0, 0, 0, 0], "Bilinear"),
            # Authentic Brutality / Tactics / Survival emblems & scroll medallion
            ("ui/iconBrutalityBig", "dc_icon_brutality_big", "stat_icon", True, [0, 0, 0, 0], "Point"),
            ("ui/iconTacticBig", "dc_icon_tactics_big", "stat_icon", True, [0, 0, 0, 0], "Point"),
            ("ui/iconSurviveBig", "dc_icon_survival_big", "stat_icon", True, [0, 0, 0, 0], "Point"),
            ("ui/affixes/iconBrutality", "dc_icon_brutality", "stat_icon", True, [0, 0, 0, 0], "Point"),
            ("ui/affixes/iconTactic", "dc_icon_tactics", "stat_icon", True, [0, 0, 0, 0], "Point"),
            ("ui/affixes/iconSurvive", "dc_icon_survival", "stat_icon", True, [0, 0, 0, 0], "Point"),
            ("ui/affixes/scrollUpBg", "dc_scroll_up_bg", "stat_icon", True, [0, 0, 0, 0], "Point"),
        ]

        for atlas_key, stem, category, preserve_orig, border, filt in ui_specs:
            rec = ui_map.get(atlas_key)
            if rec is None:
                raise KeyError(f"Sprite '{atlas_key}' not found in atlas/ui.atlas")
            img = crop_sprite(ui_sheet, rec, preserve_orig_canvas=preserve_orig)
            if stem.endswith("_big"):
                img = normalize_low_alpha(img)
            file_name = f"{stem}.png"
            img.save(OUT_DIR / file_name, format="PNG", optimize=True)
            print(f"[ui] {file_name:28s} {img.width:3d}x{img.height:<3d} border={border} {analyze_rgba_stats(img)}")
            manifest_entries.append(
                {
                    "file": file_name,
                    "resource": f"DeadCellsUi/{stem}",
                    "source": f"atlas/ui.atlas:{atlas_key}",
                    "category": category,
                    "width": img.width,
                    "height": img.height,
                    "filter": filt,
                    "border": border,
                }
            )

        # Generate neutral white-tintable variants of cyan Dead Cells highlight chrome for gold/crimson/violet/emerald tinting
        tint_specs = [
            ("ui/boxSelect", "dc_box_select_tint", "frame", True, [8, 8, 8, 8], "Point"),
            ("ui/selectLeftRight", "dc_select_leftright_tint", "selection", True, [18, 4, 18, 4], "Bilinear"),
            ("ui/selectMid", "dc_select_mid_tint", "selection", True, [18, 4, 18, 4], "Bilinear"),
            ("ui/listArrowROn", "dc_list_arrow_tint", "chevron", True, [0, 0, 0, 0], "Point"),
            ("ui/miniMapLine", "dc_divider_line_tint", "divider", True, [6, 0, 6, 0], "Point"),
        ]
        for atlas_key, stem, category, preserve_orig, border, filt in tint_specs:
            rec = ui_map[atlas_key]
            img = make_tintable_white(crop_sprite(ui_sheet, rec, preserve_orig_canvas=preserve_orig))
            file_name = f"{stem}.png"
            img.save(OUT_DIR / file_name, format="PNG", optimize=True)
            print(f"[tint] {file_name:26s} {img.width:3d}x{img.height:<3d} border={border} {analyze_rgba_stats(img)}")
            manifest_entries.append(
                {
                    "file": file_name,
                    "resource": f"DeadCellsUi/{stem}",
                    "source": f"atlas/ui.atlas:{atlas_key}:tintable",
                    "category": category,
                    "width": img.width,
                    "height": img.height,
                    "filter": filt,
                    "border": border,
                }
            )

        # 2. Load titleScreen.atlas + titleScreen.png for ember glow spark
        ts_pages = parse_batl(read_pak_file(pak_file, idx, by_path, "atlas/titleScreen.atlas"))
        ts_sheet = Image.open(io.BytesIO(read_pak_file(pak_file, idx, by_path, "atlas/titleScreen.png"))).convert("RGBA")
        ts_map: Dict[str, SpriteRecord] = {rec[0]: rec for _, sprites in ts_pages for rec in sprites}

        for atlas_key, stem, filt in [
            ("title/Dlcp/lightPixel", "dc_title_ember", "Bilinear"),
            ("title/titleLeaves", "dc_title_leaves", "Point"),
        ]:
            rec = ts_map.get(atlas_key)
            if rec is None:
                raise KeyError(f"Sprite '{atlas_key}' not found in atlas/titleScreen.atlas")
            img = crop_sprite(ts_sheet, rec, preserve_orig_canvas=True)
            file_name = f"{stem}.png"
            img.save(OUT_DIR / file_name, format="PNG", optimize=True)
            print(f"[ts] {file_name:28s} {img.width:3d}x{img.height:<3d} {analyze_rgba_stats(img)}")
            manifest_entries.append(
                {
                    "file": file_name,
                    "resource": f"DeadCellsUi/{stem}",
                    "source": f"atlas/titleScreen.atlas:{atlas_key}",
                    "category": "vfx",
                    "width": img.width,
                    "height": img.height,
                    "filter": filt,
                    "border": [0, 0, 0, 0],
                }
            )

        # 3. Load fxLevelFire.atlas + fxLevelFire.png (torch & title flame VFX)
        fire_pages = parse_batl(read_pak_file(pak_file, idx, by_path, "atlas/fxLevelFire.atlas"))
        fire_sheet = Image.open(io.BytesIO(read_pak_file(pak_file, idx, by_path, "atlas/fxLevelFire.png"))).convert("RGBA")
        fire_groups: Dict[str, List[SpriteRecord]] = {}
        for _, sprites in fire_pages:
            for rec in sprites:
                grp = rec[0].split("/", 1)[0]
                fire_groups.setdefault(grp, []).append(rec)

        torch_frames = sorted(fire_groups["fxDistilleryTorches"], key=lambda r: r[0])
        extract_sequence_tight(
            fire_sheet,
            torch_frames,
            sample_indices=[0, 3, 6, 9, 12, 15],
            out_prefix="dc_fx_torch",
            category="vfx_flame",
            manifest_entries=manifest_entries,
        )
        little_fire_frames = sorted(fire_groups["fxLittleFire"], key=lambda r: r[0])
        extract_sequence_tight(
            fire_sheet,
            little_fire_frames,
            sample_indices=[0, 5, 10, 15, 20, 25, 30, 35],
            out_prefix="dc_fx_fire",
            category="vfx_flame",
            manifest_entries=manifest_entries,
        )

        # 4. Load fxLevelCandle.atlas + fxLevelCandle.png (vault candle flame)
        candle_pages = parse_batl(read_pak_file(pak_file, idx, by_path, "atlas/fxLevelCandle.atlas"))
        candle_sheet = Image.open(io.BytesIO(read_pak_file(pak_file, idx, by_path, "atlas/fxLevelCandle.png"))).convert("RGBA")
        candle_groups: Dict[str, List[SpriteRecord]] = {}
        for _, sprites in candle_pages:
            for rec in sprites:
                grp = rec[0].split("/", 1)[0]
                candle_groups.setdefault(grp, []).append(rec)

        vault_candle_frames = sorted(candle_groups["fxCandleVault"], key=lambda r: r[0])
        extract_sequence_tight(
            candle_sheet,
            vault_candle_frames,
            sample_indices=list(range(len(vault_candle_frames))),
            out_prefix="dc_fx_candle",
            category="vfx_flame",
            manifest_entries=manifest_entries,
        )

    manifest = {
        "schemaVersion": 1,
        "sourcePak": str(PAK_PATH),
        "resourcesSubfolder": "DeadCellsUi",
        "spriteCount": len(manifest_entries),
        "sprites": manifest_entries,
    }
    MANIFEST_PATH.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(f"\nExtracted {len(manifest_entries)} Dead Cells UI/VFX sprites -> {OUT_DIR}")
    print(f"Wrote manifest -> {MANIFEST_PATH}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
