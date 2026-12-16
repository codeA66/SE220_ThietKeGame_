"""Generate Batch A tight-cropped Phase 2 Hero frames (9 clips, strictly single-threaded).

Clips: p2_idle (16f), p2_walk (10f), p2_walkBack (10f), p2_awaken (12f),
p2_overdrive_scream (10f), p2_ult_conduct (6f), p2_ult_overheat (2f custom droop
reused with 6 p2_stun frames for the 8f 0.80s clip), p2_stun (8f), p2_true_defeat (10f).
"""

from __future__ import annotations

import gc
import json
from dataclasses import dataclass
from pathlib import Path
from PIL import Image

if __package__:
    from . import remodel_core as core
else:
    import remodel_core as core


ANCHOR = core.ANCHOR_DIR / "anchor_death_phase2_idle.png"
ANCHOR_NORMAL = core.ANCHOR_DIR / "anchor_death_phase2_idle_normal.png"
BATCH_A_META = Path(__file__).resolve().parent / "_batch_a_meta.json"


@dataclass(frozen=True)
class ClipPlan:
    clip_name: str
    file_prefix: str
    loop: bool
    next_state: str
    ping_pong: bool
    frame_durations: tuple[float, ...]


def _cum_times(durations: tuple[float, ...]) -> list[float]:
    t = 0.0
    out: list[float] = []
    for d in durations:
        out.append(round(t, 4))
        t += d
    return out


def _ignite_crown(crown: tuple[Image.Image, Image.Image], index: int, total: int) -> tuple[Image.Image, Image.Image]:
    """Sweep molten highlight ramp from circlet to prong tips during awakening."""
    image, normal = crown
    glow = image.copy()
    px = glow.load()
    src = image.load()
    dim = {core.PLASMA_GOLD: core.GOLD, core.GOLD: core.BRONZE}
    frac = index / float(max(1, total - 1))
    line = round(image.height * (1.15 - frac * 1.35))
    for y in range(image.height):
        for x in range(image.width):
            r, g, b, a = src[x, y]
            if a < 128:
                continue
            if y < line and (r, g, b) in dim:
                px[x, y] = (*dim[(r, g, b)], 255)
            elif line <= y < line + 4 and (r, g, b) in (core.GOLD, core.BRONZE):
                px[x, y] = (*core.PLASMA_GOLD, 255)
    return glow, normal


def _dim_crown(crown: tuple[Image.Image, Image.Image]) -> tuple[Image.Image, Image.Image]:
    """Subtle exhausted bronze-gold dimming for Overheat droop frames."""
    image, normal = crown
    dimmed = image.copy()
    px = dimmed.load()
    src = image.load()
    remap = {core.PLASMA_GOLD: core.GOLD, core.GOLD: core.BRONZE}
    for y in range(image.height):
        for x in range(image.width):
            r, g, b, a = src[x, y]
            if a >= 128 and (r, g, b) in remap:
                px[x, y] = (*remap[(r, g, b)], 255)
    return dimmed, normal


def _rel_asset_path(path: Path) -> str:
    return path.resolve().relative_to(core.ROOT.resolve()).as_posix()


def build_batch_a() -> dict[str, object]:
    """Generate all 9 Batch A clips one frame at a time with strict GC hygiene."""
    crown = core.extract_storm_crown_patch(ANCHOR, ANCHOR_NORMAL)
    pauldrons = core.extract_pauldron_patches(ANCHOR, ANCHOR_NORMAL)
    dim_crown = _dim_crown(crown)

    # Extract anchor skull face patch once for bowed stun poses
    anc_a = core._rgba(ANCHOR)
    anc_n = core._rgba(ANCHOR_NORMAL)
    stun_face_a = anc_a.crop((75, 37, 85, 46))
    stun_face_n = anc_n.crop((75, 37, 85, 46))
    anc_a.close()
    anc_n.close()

    def _pair_from_names(stems: list[str]) -> list[tuple[Path, Path | None]]:
        out: list[tuple[Path, Path | None]] = []
        for stem in stems:
            p = core.ADELE_DIR / f"{stem}.png"
            pn = core.ADELE_DIR / f"{stem}_n.png"
            if not p.is_file():
                raise FileNotFoundError(p)
            out.append((p, pn if pn.is_file() else None))
        return out

    clip_sources: list[tuple[ClipPlan, list[tuple[Path, Path | None]]]] = [
        (
            ClipPlan(
                "p2_idle", "spr_bossdeath_p2_idle", True, "", False,
                tuple([0.0833] * 15 + [0.0835]),  # 1.333s (~12fps)
            ),
            core.sample_adele_range("idle", 16),
        ),
        (
            ClipPlan(
                "p2_walk", "spr_bossdeath_p2_walk", True, "", False,
                tuple([0.070] * 10),  # 0.700s
            ),
            core.sample_adele_range("walk", 10),
        ),
        (
            ClipPlan(
                "p2_walkBack", "spr_bossdeath_p2_walkBack", True, "", False,
                tuple([0.070] * 10),  # 0.700s
            ),
            core.sample_adele_range("walkBack", 10),
        ),
        (
            ClipPlan(
                "p2_awaken", "spr_bossdeath_p2_awaken", False, "p2_idle", False,
                (0.085, 0.085, 0.080, 0.075, 0.065, 0.055, 0.055, 0.065, 0.075, 0.080, 0.090, 0.090),  # 0.900s
            ),
            core.sample_adele_range("invocation_start", 12, 11, 32),
        ),
        (
            ClipPlan(
                "p2_overdrive_scream", "spr_bossdeath_p2_overdrive_scream", False, "p2_idle", False,
                (0.075, 0.065, 0.050, 0.050, 0.085, 0.120, 0.130, 0.130, 0.125, 0.120),  # 0.950s exact
            ),
            core.sample_adele_range("scream", 10, 0, 35),
        ),
        (
            ClipPlan(
                "p2_ult_conduct", "spr_bossdeath_p2_ult_conduct", True, "", True,
                (0.100, 0.095, 0.095, 0.100, 0.105, 0.105),  # 0.600s base (ping-ponged by importer)
            ),
            core.sample_adele_range("teteChercheuse_load", 6, 14, 30),
        ),
        (
            ClipPlan(
                "p2_ult_overheat", "spr_bossdeath_p2_ult_overheat", True, "", False,
                tuple([0.100] * 8),  # 0.800s (reuses 6 p2_stun + 2 custom droop frames)
            ),
            _pair_from_names(["drain_end_92", "drain_end_98"]),
        ),
        (
            ClipPlan(
                "p2_stun", "spr_bossdeath_p2_stun", True, "", False,
                tuple([0.080] * 8),  # 0.640s
            ),
            core.sample_adele_range("stun", 8),
        ),
        (
            ClipPlan(
                "p2_true_defeat", "spr_bossdeath_p2_true_defeat", False, "", False,
                (0.090, 0.095, 0.100, 0.110, 0.115, 0.120, 0.125, 0.130, 0.130, 0.135),  # 1.150s EXACT Beat F3
            ),
            core.sample_adele_range("implosion", 10, 18, 42),
        ),
    ]

    pivots: dict[str, dict[str, object]] = {}
    clips_meta: list[dict[str, object]] = []
    unique_frames_by_clip: dict[str, list[str]] = {}
    total_albedo_bytes = 0
    total_normal_bytes = 0

    for plan, pairs in clip_sources:
        track = core.compute_clip_skull_track([p for p, _ in pairs])
        clip_dir = core.FRAMES_DIR / plan.clip_name
        clip_dir.mkdir(parents=True, exist_ok=True)
        # Clean any stale frames in this clip folder (PNG only, never .meta)
        for stale in clip_dir.glob("*.png"):
            stale.unlink()

        frame_paths: list[str] = []
        clip_albedo_bytes = 0
        count = len(pairs)

        for idx, ((src_a, src_n), hint) in enumerate(zip(pairs, track, strict=True)):
            pulse = idx / float(max(1, count))
            storm = 0.0
            active_crown = crown
            ignited_tmp: Image.Image | None = None

            if plan.clip_name == "p2_awaken":
                ignited_tmp, norm_c = _ignite_crown(crown, idx, count)
                active_crown = (ignited_tmp, norm_c)
                storm = 0.0 if idx < 5 else min(0.95, 0.35 + (idx - 5) * 0.12)
                pulse = 1.0 if 5 <= idx <= 9 else 0.0
            elif plan.clip_name == "p2_overdrive_scream":
                storm = 0.65 if idx < 2 else 1.0
                pulse = 1.0
            elif plan.clip_name == "p2_ult_conduct":
                storm = 0.95
                pulse = 1.0 if idx % 2 == 0 else 0.3
            elif plan.clip_name == "p2_ult_overheat":
                active_crown = dim_crown
                storm = 0.0
                pulse = 0.2
            elif plan.clip_name == "p2_true_defeat":
                storm = 0.75 if idx < 4 else 0.0
                pulse = 1.0 if idx < 6 else 0.0

            albedo, normal = core.remodel_frame(
                src_a,
                src_n,
                active_crown[0],
                active_crown[1],
                pulse_phase=pulse,
                storm_intensity=storm,
                pauldrons=pauldrons,
                skull_hint_rel=hint,
                add_hem_accents=(plan.clip_name != "p2_true_defeat" or idx < 4),
            )
            if ignited_tmp is not None:
                ignited_tmp.close()

            if plan.clip_name == "p2_stun":
                # Keep bowed stun skull readable beneath crown circlet
                bbox = core._opaque_bbox(albedo)
                if bbox is not None:
                    top_y = bbox[1]
                    top_row = albedo.crop((0, top_y, albedo.width, top_y + 1)).getbbox()
                    if top_row is not None:
                        fx = max(0, min(albedo.width - stun_face_a.width, top_row[0] - 4))
                        fy = max(0, min(albedo.height - stun_face_a.height, top_y + crown[0].height))
                        albedo.paste(stun_face_a, (fx, fy), stun_face_a.getchannel("A"))
                        normal.paste(stun_face_n, (fx, fy), stun_face_a.getchannel("A"))

            if plan.clip_name == "p2_true_defeat" and idx >= 3:
                core.apply_dissolve_ember_edge(albedo, normal, idx - 2, count - 3, crown[0].height)

            ca, cn, meta = core.tight_crop_with_pivot(albedo, normal, pad=2)
            albedo.close()
            normal.close()

            stem = f"{plan.file_prefix}_{idx:02d}"
            out_a = clip_dir / f"{stem}.png"
            out_n = clip_dir / f"{stem}_normal.png"
            core.save_hero_frame_pair(ca, cn, out_a, out_n)

            rel_a = _rel_asset_path(out_a)
            rel_n = _rel_asset_path(out_n)
            meta["normalPath"] = rel_n
            meta["sourceAdele"] = src_a.stem
            meta["clipName"] = plan.clip_name
            pivots[rel_a] = meta
            frame_paths.append(rel_a)

            w, h = ca.size
            clip_albedo_bytes += w * h * 4
            total_albedo_bytes += w * h * 4
            total_normal_bytes += w * h * 1  # WebGL2 CompressedHQ 1 B/px

            ca.close()
            cn.close()

        unique_frames_by_clip[plan.clip_name] = frame_paths
        print(
            f"BatchA {plan.clip_name:20s}: {len(frame_paths):2d}f | "
            f"albedo={clip_albedo_bytes / 1048576:.2f} MB | normal={clip_albedo_bytes / 4 / 1048576:.2f} MB",
            flush=True,
        )
        gc.collect()

    # Build final clip timeline entries (note p2_ult_overheat combines 6 p2_stun + 2 custom droop = 8f / 0.80s)
    for plan, _ in clip_sources:
        if plan.clip_name == "p2_ult_overheat":
            stun_f = unique_frames_by_clip["p2_stun"]
            droop_f = unique_frames_by_clip["p2_ult_overheat"]
            clip_frames = [
                stun_f[0], stun_f[1], droop_f[0], droop_f[1],
                stun_f[4], stun_f[5], droop_f[1], stun_f[7],
            ]
        elif plan.clip_name == "p2_ult_conduct":
            base_f = unique_frames_by_clip["p2_ult_conduct"]
            clip_frames = base_f + list(reversed(base_f[1:-1]))  # 10f smooth ping-pong loop
        else:
            clip_frames = unique_frames_by_clip[plan.clip_name]

        durations = (
            tuple([0.080] * len(clip_frames))
            if plan.clip_name == "p2_ult_conduct"
            else plan.frame_durations
        )
        assert len(durations) == len(clip_frames), f"{plan.clip_name}: durations/frames mismatch"
        clips_meta.append(
            {
                "clipName": plan.clip_name,
                "folder": f"Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/{plan.clip_name}",
                "loop": plan.loop,
                "nextState": plan.next_state,
                "pingPong": plan.ping_pong,
                "uniqueFrameCount": len(unique_frames_by_clip[plan.clip_name]),
                "frameCount": len(clip_frames),
                "duration": round(sum(durations), 4),
                "frames": clip_frames,
                "frameDurations": list(durations),
                "frameTimes": _cum_times(durations),
            }
        )

    crown[0].close()
    crown[1].close()
    dim_crown[0].close()
    stun_face_a.close()
    stun_face_n.close()
    for p in pauldrons:
        p.albedo.close()
        p.normal.close()
    gc.collect()

    result = {
        "batch": "A",
        "uniqueFrameCount": len(pivots),
        "albedoBytes": total_albedo_bytes,
        "normalBytesCompressedHQ": total_normal_bytes,
        "pivots": pivots,
        "clips": clips_meta,
    }
    BATCH_A_META.write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(
        f"Batch A DONE: {len(pivots)} unique frames | "
        f"albedo={total_albedo_bytes / 1048576:.2f} MB | normal_hq={total_normal_bytes / 1048576:.2f} MB"
    )
    return result


def main() -> None:
    build_batch_a()


if __name__ == "__main__":
    main()
