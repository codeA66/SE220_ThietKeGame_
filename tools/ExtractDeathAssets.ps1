param(
    [string]$GameDir = "D:\decompile\Dead.Cells.v35_LinkNeverDie.Com\Dead.Cells.v35_LinkNeverDie.Com",
    [string]$ProjectRoot = "d:\thietkegame",
    [string]$FontSourceDir = "C:\Users\habayakka\.gemini\config\skills\ui-styling\canvas-fonts",
    [switch]$Force,
    [switch]$OnlyArenaAndWallCleanup
)

$ErrorActionPreference = "Stop"

$ModToolsDir = Join-Path $GameDir "ModTools"
$PakTool = Join-Path $ModToolsDir "PAKTool.exe"
$CdbTool = Join-Path $ModToolsDir "CDBTool.exe"
$AtlasTool = Join-Path $ModToolsDir "AtlasTool.exe"
$ResPak = Join-Path $GameDir "res.pak"

if (-not $OnlyArenaAndWallCleanup) {
    foreach ($required in @($PakTool, $CdbTool, $AtlasTool, $ResPak)) {
        if (-not (Test-Path -LiteralPath $required)) {
            throw "Required extraction dependency missing: $required"
        }
    }
}

$RawOutDir = Join-Path $ProjectRoot ".stackpowers\cache\deadcells_raw"
$PakOutDir = Join-Path $RawOutDir "pak"
$CdbOutDir = Join-Path $RawOutDir "cdb"
$StageAdeleDir = Join-Path $RawOutDir "stage_adele"
$ExpandedDir = Join-Path $RawOutDir "expanded"
$ProbeDir = Join-Path $RawOutDir "probe"

if (Test-Path -LiteralPath $ProbeDir) {
    Remove-Item -LiteralPath $ProbeDir -Recurse -Force
}

New-Item -ItemType Directory -Force -Path $PakOutDir, $CdbOutDir, $StageAdeleDir, $ExpandedDir | Out-Null

$PyPreFile = Join-Path $RawOutDir "run_pre_extract.py"
if (-not $OnlyArenaAndWallCleanup) {
    $DataCdbPath = Join-Path $PakOutDir "data.cdb"
    if ($Force -or -not (Test-Path -LiteralPath $DataCdbPath)) {
        Write-Host "[1/6] Expanding res.pak to $PakOutDir ..."
        & $PakTool -Expand -outdir $PakOutDir -refpak $ResPak -s
        if ($LASTEXITCODE -ne 0) {
            throw "PAKTool failed with exit code $LASTEXITCODE"
        }
    } else {
        Write-Host "[1/6] Reusing unpacked res.pak at $PakOutDir"
    }

    $BiomeDirCheck = Join-Path $CdbOutDir "biome"
    if ($Force -or -not (Test-Path -LiteralPath $BiomeDirCheck)) {
        Write-Host "[2/6] Expanding data.cdb to $CdbOutDir ..."
        & $CdbTool -Expand -outDir $CdbOutDir -refCDB $DataCdbPath -s
        if ($LASTEXITCODE -ne 0) {
            throw "CDBTool failed with exit code $LASTEXITCODE"
        }
    } else {
        Write-Host "[2/6] Reusing unpacked data.cdb at $CdbOutDir"
    }

    Write-Host "[3/6] Extracting CDB Death/DeathArena JSON and baking Adele_default_s.png 16x1 skin LUT ..."
    $PyPreScript = @'
import json
import pathlib
import shutil
import sys
from PIL import Image

raw_dir = pathlib.Path(sys.argv[1])
pak_dir = raw_dir / "pak"
stage_adele = raw_dir / "stage_adele"

cdb_data = json.loads((pak_dir / "data.cdb").read_text(encoding="utf-8"))
extract = {"mob_Death": None, "level_DeathArena": None, "biome_DeathArena": None}
for sheet in cdb_data.get("sheets", []):
    sname = sheet.get("name")
    if sname == "mob":
        for row in sheet.get("lines", []):
            if row.get("id") == "Death":
                extract["mob_Death"] = row
                break
    elif sname == "level":
        for row in sheet.get("lines", []):
            if row.get("id") == "DeathArena":
                extract["level_DeathArena"] = row
                break
    elif sname == "biome":
        for row in sheet.get("lines", []):
            if row.get("id") == "DeathArena":
                extract["biome_DeathArena"] = row
                break

if extract["mob_Death"] is None:
    raise RuntimeError("mob['Death'] entry not found in data.cdb")

(raw_dir / "death_cdb_extract.json").write_text(
    json.dumps(extract, indent=2, ensure_ascii=False),
    encoding="utf-8",
)

atlas_dir = pak_dir / "atlas"
lut_img = Image.open(atlas_dir / "Adele_default_s.png").convert("RGBA")
lut = [lut_img.getpixel((x, 0)) for x in range(16)]

shutil.copy2(atlas_dir / "Adele.atlas", stage_adele / "Adele.atlas")
shutil.copy2(atlas_dir / "Adele0_n.png", stage_adele / "Adele0_n.png")
shutil.copy2(atlas_dir / "Adele1_n.png", stage_adele / "Adele1_n.png")

for page_name in ("Adele0.png", "Adele1.png"):
    src = Image.open(atlas_dir / page_name).convert("RGBA")
    raw_bytes = bytearray(src.tobytes())
    for idx in range(0, len(raw_bytes), 4):
        src_a = raw_bytes[idx + 3]
        if src_a == 0:
            raw_bytes[idx] = 0
            raw_bytes[idx + 1] = 0
            raw_bytes[idx + 2] = 0
            continue
        src_r = raw_bytes[idx]
        lut_x = min(15, src_r >> 4)
        lr, lg, lb, la = lut[lut_x]
        raw_bytes[idx] = lr
        raw_bytes[idx + 1] = lg
        raw_bytes[idx + 2] = lb
        raw_bytes[idx + 3] = int(round(src_a * la / 255.0))
    baked = Image.frombytes("RGBA", src.size, bytes(raw_bytes))
    baked.save(stage_adele / page_name, format="PNG")
'@

    Set-Content -LiteralPath $PyPreFile -Value $PyPreScript -Encoding UTF8
    python $PyPreFile $RawOutDir
    if ($LASTEXITCODE -ne 0) {
        throw "Python LUT bake / CDB extract failed with exit code $LASTEXITCODE"
    }

    Write-Host "[4/6] Expanding Death & DeathArena atlases via AtlasTool.exe ..."
    $AtlasJobs = @(
        @{ Name = "Adele"; Atlas = (Join-Path $StageAdeleDir "Adele.atlas") },
        @{ Name = "AdeleSythe"; Atlas = (Join-Path $PakOutDir "atlas\AdeleSythe.atlas") },
        @{ Name = "AdeleSytheProjectile"; Atlas = (Join-Path $PakOutDir "atlas\AdeleSytheProjectile.atlas") },
        @{ Name = "FxAdele"; Atlas = (Join-Path $PakOutDir "atlas\fxAdele.atlas") },
        @{ Name = "GameElements"; Atlas = (Join-Path $PakOutDir "atlas\gameElements.atlas") },
        @{ Name = "AdeleArena"; Atlas = (Join-Path $PakOutDir "atlas\adeleArena.atlas") }
    )

    foreach ($job in $AtlasJobs) {
        $outSub = Join-Path $ExpandedDir $job.Name
        if ($Force -and (Test-Path -LiteralPath $outSub)) {
            Remove-Item -LiteralPath $outSub -Recurse -Force
        }
        if (-not (Test-Path -LiteralPath $outSub) -or ((Get-ChildItem -LiteralPath $outSub -Recurse -Filter *.png -ErrorAction SilentlyContinue | Measure-Object).Count -eq 0)) {
            New-Item -ItemType Directory -Force -Path $outSub | Out-Null
            & $AtlasTool -Expand -outdir $outSub -Atlas $job.Atlas -s
            if ($LASTEXITCODE -ne 0) {
                throw "AtlasTool failed on $($job.Name) with exit code $LASTEXITCODE"
            }
        }
    }
} else {
    Write-Host "[1-4/6] Skipping PAK/CDB/AtlasTool expansion (-OnlyArenaAndWallCleanup); reusing $ExpandedDir\AdeleArena"
}

Write-Host "[5/6] Filtering & copying LUT-baked sprites, normal maps, fonts, and transcoding 23 PCM16 RIFF/WAVE SFX ..."
$PyPostScript = @'
import math
import pathlib
import re
import shutil
import struct
import subprocess
import sys
import wave
from PIL import Image

project_root = pathlib.Path(sys.argv[1])
raw_dir = pathlib.Path(sys.argv[2])
font_src_dir = pathlib.Path(sys.argv[3])
only_arena_and_wall = len(sys.argv) > 4 and sys.argv[4] == "1"

pak_dir = raw_dir / "pak"
exp_dir = raw_dir / "expanded"

death_art_dir = project_root / "Assets" / "_Project" / "Art" / "Characters" / "Bosses" / "Death"
arena_art_dir = project_root / "Assets" / "_Project" / "Art" / "Environment" / "DeathArena"
fonts_dir = project_root / "Assets" / "_Project" / "Art" / "Fonts"
audio_dir = project_root / "Assets" / "_Project" / "Features" / "BossDeath" / "Audio"

DURATION_TOKEN_RE = re.compile(r"-=-\d+-=-(_n)?\.png$", re.IGNORECASE)
NECRO_EYE_GLOW_RGB = (0x52, 0x8C, 0x38)  # #528C38 spectral necro-green replacing #FF00FF glow mask


def clean_png_name(filename: str) -> str:
    return DURATION_TOKEN_RE.sub(lambda m: f"{m.group(1) or ''}.png", filename)


def copy_exact_pair_group(src_dir: pathlib.Path, dst_dir: pathlib.Path) -> tuple[int, int]:
    """Copy top-level RGBA diffuse PNGs and matching *_n.png without cropping (preserves exact 24 PPU tile/parallax bounds)."""
    if not src_dir.is_dir():
        raise FileNotFoundError(f"Missing adeleArena source directory: {src_dir}")
    dst_dir.mkdir(parents=True, exist_ok=True)
    diffuse_copied = 0
    normal_copied = 0
    diffuse_files = sorted(p for p in src_dir.glob("*.png") if not p.name.lower().endswith("_n.png"))
    for diff_path in diffuse_files:
        out_diff = dst_dir / clean_png_name(diff_path.name)
        shutil.copy2(diff_path, out_diff)
        diffuse_copied += 1

        norm_path = diff_path.with_name(diff_path.name[:-4] + "_n.png")
        if norm_path.is_file():
            out_norm = dst_dir / clean_png_name(norm_path.name)
            shutil.copy2(norm_path, out_norm)
            normal_copied += 1
    return diffuse_copied, normal_copied


def clean_wall_corps_magenta(chain_wall_dir: pathlib.Path) -> int:
    """Replace pure magenta (255, 0, 255) glow-mask pixels on WallCorps*.png with #528C38 necro-green."""
    total_replaced = 0
    for png_path in sorted(chain_wall_dir.glob("WallCorps*.png")):
        if png_path.name.lower().endswith("_n.png"):
            continue
        im = Image.open(png_path).convert("RGBA")
        raw = bytearray(im.tobytes())
        replaced_in_file = 0
        for idx in range(0, len(raw), 4):
            if raw[idx + 3] > 0 and raw[idx] == 255 and raw[idx + 1] == 0 and raw[idx + 2] == 255:
                raw[idx] = NECRO_EYE_GLOW_RGB[0]
                raw[idx + 1] = NECRO_EYE_GLOW_RGB[1]
                raw[idx + 2] = NECRO_EYE_GLOW_RGB[2]
                replaced_in_file += 1
        if replaced_in_file > 0:
            cleaned = Image.frombytes("RGBA", im.size, bytes(raw))
            cleaned.save(png_path, format="PNG")
            total_replaced += replaced_in_file
    # Deterministically verify zero pure magenta pixels remain
    for png_path in sorted(chain_wall_dir.glob("WallCorps*.png")):
        if png_path.name.lower().endswith("_n.png"):
            continue
        verify_im = Image.open(png_path).convert("RGBA")
        raw_v = verify_im.tobytes()
        for idx in range(0, len(raw_v), 4):
            if raw_v[idx + 3] > 0 and raw_v[idx] == 255 and raw_v[idx + 1] == 0 and raw_v[idx + 2] == 255:
                raise RuntimeError(f"Residual #FF00FF magenta pixel detected in {png_path}")
    return total_replaced


if only_arena_and_wall:
    tiles_diff, tiles_norm = copy_exact_pair_group(exp_dir / "AdeleArena", arena_art_dir / "Tiles")
    bg_diff, bg_norm = copy_exact_pair_group(exp_dir / "AdeleArena" / "arena" / "bg", arena_art_dir / "Background")
    magenta_cleaned = clean_wall_corps_magenta(death_art_dir / "ChainAndWall")
    print(
        f"Arena+Wall update: Tiles={tiles_diff}+{tiles_norm}_n ({tiles_diff + tiles_norm} files), "
        f"Background={bg_diff}+{bg_norm}_n ({bg_diff + bg_norm} files), "
        f"TotalArena={tiles_diff + tiles_norm + bg_diff + bg_norm}, WallCorpsMagentaCleaned={magenta_cleaned}"
    )
    sys.exit(0)

for d in (death_art_dir, arena_art_dir, fonts_dir, audio_dir):
    d.mkdir(parents=True, exist_ok=True)

shutil.copy2(pak_dir / "atlas" / "Adele_tracks.json", death_art_dir / "Adele_tracks.json")
shutil.copy2(pak_dir / "anims" / "adeleArena" / "skeleton.png", arena_art_dir / "skeleton.png")

font_map = {
    "CrimsonPro-Bold.ttf": "crimson_pro_bold.ttf",
    "CrimsonPro-Regular.ttf": "crimson_pro_regular.ttf",
    "JetBrainsMono-Regular.ttf": "jetbrains_mono_regular.ttf",
}
for src_name, dst_name in font_map.items():
    src_font = font_src_dir / src_name
    if not src_font.is_file():
        raise FileNotFoundError(f"Missing curated OFL font: {src_font}")
    shutil.copy2(src_font, fonts_dir / dst_name)


def copy_filtered_group(src_root: pathlib.Path, dst_root: pathlib.Path, predicate=None) -> int:
    copied = 0
    diffuse_files = sorted(p for p in src_root.rglob("*.png") if not p.name.lower().endswith("_n.png"))
    for diff_path in diffuse_files:
        rel = diff_path.relative_to(src_root)
        if predicate is not None and not predicate(rel):
            continue
        im = Image.open(diff_path).convert("RGBA")
        alpha_chan = im.getchannel("A")
        if alpha_chan.getextrema()[1] == 0:
            # Skip 0-alpha blank spacer frames so ags media check all remains 0 FAIL.
            continue
        clean_rel_parent = rel.parent
        clean_diff_name = clean_png_name(diff_path.name)
        target_dir = dst_root / clean_rel_parent
        target_dir.mkdir(parents=True, exist_ok=True)

        w, h = im.size
        crop_box = None
        if w > 64 and h > 64 and (w % 2 == 0) and (h % 2 == 0):
            bbox = alpha_chan.getbbox()
            if bbox is not None:
                cx, cy = w // 2, h // 2
                hw = min(cx, max(16, ((max(cx - bbox[0], bbox[2] - cx) + 5) // 4) * 4))
                hh = min(cy, max(16, ((max(cy - bbox[1], bbox[3] - cy) + 5) // 4) * 4))
                if (2 * hw) < w or (2 * hh) < h:
                    crop_box = (cx - hw, cy - hh, cx + hw, cy + hh)

        out_diff = target_dir / clean_diff_name
        if crop_box is not None:
            im.crop(crop_box).save(out_diff, format="PNG")
        else:
            shutil.copy2(diff_path, out_diff)
        copied += 1

        raw_norm_name = diff_path.name[:-4] + "_n.png"
        norm_path = diff_path.with_name(raw_norm_name)
        if norm_path.is_file():
            clean_norm_name = clean_png_name(norm_path.name)
            out_norm = target_dir / clean_norm_name
            if crop_box is not None:
                Image.open(norm_path).convert("RGBA").crop(crop_box).save(out_norm, format="PNG")
            else:
                shutil.copy2(norm_path, out_norm)
    return copied


adele_count = copy_filtered_group(exp_dir / "Adele", death_art_dir / "Adele")
scythe_count = copy_filtered_group(exp_dir / "AdeleSythe", death_art_dir / "AdeleSythe")
sickle_count = copy_filtered_group(exp_dir / "AdeleSytheProjectile", death_art_dir / "AdeleSytheProjectile")
fx_count = copy_filtered_group(exp_dir / "FxAdele", death_art_dir / "FxAdele")

allowed_ge_prefixes = ("RottingCorps", "RottingHand", "WallCorps", "WallHands", "whiteGradient")
chain_wall_count = copy_filtered_group(
    exp_dir / "GameElements",
    death_art_dir / "ChainAndWall",
    predicate=lambda rel: any(rel.name.startswith(pref) for pref in allowed_ge_prefixes),
)
# Flatten ChainAndWall DLCPurple subfolder if present so lookups are uniform
dlc_sub = death_art_dir / "ChainAndWall" / "DLCPurple"
if dlc_sub.is_dir():
    for item in list(dlc_sub.glob("*.png")):
        shutil.move(str(item), str((death_art_dir / "ChainAndWall") / item.name))
    dlc_sub.rmdir()

ghost_src = exp_dir / "AdeleArena" / "arena" / "fx" / "fx_ghost"
if not ghost_src.is_dir():
    raise FileNotFoundError(f"Missing adeleArena fx_ghost directory: {ghost_src}")
ghost_count = copy_filtered_group(ghost_src, arena_art_dir / "FxGhost")

tiles_diff, tiles_norm = copy_exact_pair_group(exp_dir / "AdeleArena", arena_art_dir / "Tiles")
bg_diff, bg_norm = copy_exact_pair_group(exp_dir / "AdeleArena" / "arena" / "bg", arena_art_dir / "Background")
magenta_cleaned = clean_wall_corps_magenta(death_art_dir / "ChainAndWall")

# Verify zero raw olive LUT pixels remain in sampled Adele frames
sample_adele = next((death_art_dir / "Adele").glob("idle_*.png"))
sample_im = Image.open(sample_adele).convert("RGBA")
olive_leaks = [
    (r, g, b)
    for (r, g, b, a) in sample_im.getdata()
    if a > 0 and g == 127 and b == 0
]
if olive_leaks:
    raise RuntimeError(f"Raw unbaked LUT pixels detected in {sample_adele}: {olive_leaks[:5]}")

music_rel_paths = [
    "music/default/DeathArena_intro.ogg",
    "music/default/DeathArena_loop.ogg",
    "music/default/death_arena_amb.ogg",
]
for mrel in music_rel_paths:
    msrc = pak_dir / mrel
    shutil.copy2(msrc, audio_dir / msrc.name)

sfx_rel_paths = [
    "sfx/enm/purpleDLC_Death_interphaseScream.wav",
    "sfx/enm/purpleDLC_Death_scytheSmall_spawn.wav",
    "sfx/enm/purpleDLC_Death_scytheSmall_break.wav",
    "sfx/enm/enm_beholder_die.wav",
    "sfx/enm/enm_mamatick_side_charge.wav",
    "sfx/env/purpleDLC_DeathChain_LoopChain.wav",
    "sfx/env/purpleDLC_DeathChain_Grab.wav",
    "sfx/cine/rtc_death_die1.wav",
    "sfx/cine/rtc_death_die2.wav",
    "sfx/cine/rtc_death_intro.wav",
    "sfx/cine/rtc_death_hook.wav",
    "sfx/gpfeedback/jingle_boss_win.wav",
    "sfx/enm/purpleDLC_Death_scytheCharge01.wav",
    "sfx/enm/purpleDLC_Death_scytheCombo_release.wav",
    "sfx/enm/purpleDLC_Death_scytheDown_release.wav",
    "sfx/enm/purpleDLC_Death_scytheUp_release.wav",
    "sfx/enm/purpleDLC_Death_scytheThrow_release.wav",
    "sfx/enm/purpleDLC_Death_soulShot_charge.wav",
    "sfx/enm/purpleDLC_Death_soulShot_release.wav",
    "sfx/enm/purpleDLC_Death_soulShot_hit.wav",
    "sfx/enm/purpleDLC_Death_soulBlast_load.wav",
    "sfx/enm/purpleDLC_Death_soulBlast_end.wav",
    "sfx/enm/purpleDLC_Death_soulUltimate_release.wav",
]

# Peak ceiling <= -1.05 dBFS (~29040 / 32767) and silence threshold |pcm16| >= 164 (0.005 * 32768)
MAX_PEAK_PCM16 = 29000
SILENCE_THRESH_PCM16 = 164
PREROLL_FRAMES = 88  # 2.0 ms at 44.1 kHz (well within <= 25 ms limit)

tmp_wav_dir = raw_dir / "tmp_wav"
tmp_wav_dir.mkdir(parents=True, exist_ok=True)

for srel in sfx_rel_paths:
    ssrc = pak_dir / srel
    tmp_out = tmp_wav_dir / ssrc.name
    dst_out = audio_dir / ssrc.name
    is_loop = "_loop" in ssrc.stem.lower()

    subprocess.run(
        [
            "ffmpeg",
            "-y",
            "-loglevel",
            "error",
            "-i",
            str(ssrc),
            "-ar",
            "44100",
            "-sample_fmt",
            "s16",
            "-f",
            "wav",
            str(tmp_out),
        ],
        check=True,
    )

    with wave.open(str(tmp_out), "rb") as wf:
        channels = wf.getnchannels()
        sampwidth = wf.getsampwidth()
        framerate = wf.getframerate()
        nframes = wf.getnframes()
        raw_pcm = wf.readframes(nframes)

    if sampwidth != 2 or framerate != 44100:
        raise RuntimeError(f"Unexpected PCM format on {ssrc.name}: width={sampwidth}, rate={framerate}")

    total_samples = nframes * channels
    samples = list(struct.unpack(f"<{total_samples}h", raw_pcm))

    if nframes > 0:
        for c in range(channels):
            chan_mean = int(round(sum(samples[c::channels]) / float(nframes)))
            if abs(chan_mean) > 16:
                for idx in range(c, total_samples, channels):
                    samples[idx] = max(-32767, min(32767, samples[idx] - chan_mean))

    peak = max((abs(s) for s in samples), default=0)
    if peak > MAX_PEAK_PCM16 and peak > 0:
        gain = MAX_PEAK_PCM16 / float(peak)
        samples = [max(-32767, min(32767, int(round(s * gain)))) for s in samples]

    if not is_loop:
        first_active_frame = 0
        for f_idx in range(nframes):
            base = f_idx * channels
            if any(abs(samples[base + c]) >= SILENCE_THRESH_PCM16 for c in range(channels)):
                first_active_frame = f_idx
                break
        start_frame = max(0, first_active_frame - PREROLL_FRAMES)
        if start_frame > 0:
            samples = samples[start_frame * channels :]
            nframes = len(samples) // channels
    else:
        # Check wrap-around loop seam delta across channels (must be <= 0.15 normalized)
        max_seam = 0.0
        if nframes >= 2:
            for c in range(channels):
                delta = abs(samples[c] - samples[(nframes - 1) * channels + c]) / 32768.0
                if delta > max_seam:
                    max_seam = delta
        if max_seam > 0.12 and nframes > 352:
            taper_frames = 176  # 4 ms micro-taper at both endpoints so seam meets cleanly at 0
            for t_idx in range(taper_frames):
                w = 0.5 * (1.0 - math.cos(math.pi * t_idx / float(taper_frames)))
                left_base = t_idx * channels
                right_base = (nframes - 1 - t_idx) * channels
                for c in range(channels):
                    samples[left_base + c] = int(round(samples[left_base + c] * w))
                    samples[right_base + c] = int(round(samples[right_base + c] * w))

    packed = struct.pack(f"<{len(samples)}h", *samples)
    with wave.open(str(dst_out), "wb") as out_wf:
        out_wf.setnchannels(channels)
        out_wf.setsampwidth(2)
        out_wf.setframerate(44100)
        out_wf.writeframes(packed)

print(
    f"Extracted sprites: Adele={adele_count}, Scythe={scythe_count}, Sickle={sickle_count}, "
    f"FxAdele={fx_count}, ChainWall={chain_wall_count}, FxGhost={ghost_count}, "
    f"ArenaTiles={tiles_diff}+{tiles_norm}_n, ArenaBG={bg_diff}+{bg_norm}_n, "
    f"WallCorpsMagentaCleaned={magenta_cleaned}, "
    f"SFX={len(sfx_rel_paths)}, Music={len(music_rel_paths)}, Fonts={len(font_map)}"
)
'@

$PyPostFile = Join-Path $RawOutDir "run_post_extract.py"
Set-Content -LiteralPath $PyPostFile -Value $PyPostScript -Encoding UTF8
$OnlyFlag = if ($OnlyArenaAndWallCleanup) { "1" } else { "0" }
python $PyPostFile $ProjectRoot $RawOutDir $FontSourceDir $OnlyFlag
if ($LASTEXITCODE -ne 0) {
    throw "Python post-extraction / audio transcode failed with exit code $LASTEXITCODE"
}

Remove-Item -LiteralPath $PyPreFile, $PyPostFile -Force -ErrorAction SilentlyContinue
$TmpWavCleanup = Join-Path $RawOutDir "tmp_wav"
if (Test-Path -LiteralPath $TmpWavCleanup) {
    Remove-Item -LiteralPath $TmpWavCleanup -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "[6/6] Extraction complete."
