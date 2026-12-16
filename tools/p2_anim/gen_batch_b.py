"""Generate Batch B tight-cropped Phase 2 Hero attack frames (15 clips, strictly single-threaded).

5 Attack Families x 3 Phases (load -> charge loop -> strike/end):
- Guillotine Dive:  p2_dive_load (6f), p2_dive_charge (2f), p2_dive (12f w/ -8 deg plunge pitch)
- Spire Lattice:    p2_spire_load (8f), p2_spire_charge (2f), p2_spire (8f)
- Blink Reap:       p2_blink_load (6f), p2_blink_charge (2f), p2_blink_reap (11f)
- Cross Rend:       p2_cross_load (8f), p2_cross_charge (4f), p2_cross_rend (10f)
- Voltaic Lance:    p2_lance_load (7f), p2_lance_charge (3f), p2_lance_strike (7f)
"""

from __future__ import annotations

import gc
import json
from dataclasses import dataclass
from pathlib import Path

if __package__:
    from . import remodel_core as core
else:
    import remodel_core as core


ANCHOR = core.ANCHOR_DIR / "anchor_death_phase2_idle.png"
ANCHOR_NORMAL = core.ANCHOR_DIR / "anchor_death_phase2_idle_normal.png"
BATCH_B_META = Path(__file__).resolve().parent / "_batch_b_meta.json"


@dataclass(frozen=True)
class AttackClipPlan:
    clip_name: str
    file_prefix: str
    loop: bool
    next_state: str
    storm_start: float
    storm_end: float
    frame_durations: tuple[float, ...]
    plunge_pitch_indices: tuple[int, ...] = ()
    plunge_pitch_deg: float = 0.0


def _cum_times(durations: tuple[float, ...]) -> list[float]:
    t = 0.0
    out: list[float] = []
    for d in durations:
        out.append(round(t, 4))
        t += d
    return out


def _rel_asset_path(path: Path) -> str:
    return path.resolve().relative_to(core.ROOT.resolve()).as_posix()


def build_batch_b() -> dict[str, object]:
    """Generate all 15 Batch B attack clips one frame at a time with strict GC hygiene."""
    crown = core.extract_storm_crown_patch(ANCHOR, ANCHOR_NORMAL)
    pauldrons = core.extract_pauldron_patches(ANCHOR, ANCHOR_NORMAL)

    clip_sources: list[tuple[AttackClipPlan, list[tuple[Path, Path | None]]]] = [
        # --- P2_01 Guillotine Dive ---
        (
            AttackClipPlan(
                "p2_dive_load", "spr_bossdeath_p2_dive_load", False, "p2_dive_charge",
                0.35, 0.70,
                (0.065, 0.065, 0.070, 0.070, 0.075, 0.075),  # 0.420s
            ),
            core.sample_adele_range("fauchageDown_load", 6),
        ),
        (
            AttackClipPlan(
                "p2_dive_charge", "spr_bossdeath_p2_dive_charge", True, "",
                0.85, 0.95,
                (0.080, 0.080),  # 0.160s
            ),
            core.sample_adele_range("fauchageDown_charge", 2),
        ),
        (
            AttackClipPlan(
                "p2_dive", "spr_bossdeath_p2_dive_end", False, "p2_idle",
                0.95, 0.25,
                (0.030, 0.025, 0.025, 0.030, 0.035, 0.065, 0.075, 0.080, 0.085, 0.090, 0.090, 0.090),  # 0.720s
                plunge_pitch_indices=(0, 1, 2, 3, 4, 5, 6),
                plunge_pitch_deg=-8.0,
            ),
            core.sample_adele_range("fauchageDown_end", 9, 0, 20)
            + core.sample_adele_range("fauchageDown_deleteSythe", 3, 0, 8),
        ),
        # --- P2_02 Spire Lattice ---
        (
            AttackClipPlan(
                "p2_spire_load", "spr_bossdeath_p2_spire_load", False, "p2_spire_charge",
                0.40, 0.80,
                (0.060, 0.060, 0.065, 0.065, 0.070, 0.070, 0.075, 0.075),  # 0.540s
            ),
            core.sample_adele_range("explosion_load", 8),
        ),
        (
            AttackClipPlan(
                "p2_spire_charge", "spr_bossdeath_p2_spire_charge", True, "",
                0.95, 1.00,
                (0.080, 0.080),  # 0.160s
            ),
            core.sample_adele_range("explosion_charge", 2),
        ),
        (
            AttackClipPlan(
                "p2_spire", "spr_bossdeath_p2_spire_end", False, "p2_idle",
                1.00, 0.30,
                (0.035, 0.030, 0.045, 0.085, 0.105, 0.115, 0.120, 0.125),  # 0.660s
            ),
            core.sample_adele_range("explosion_end", 8),
        ),
        # --- P2_03 Blink Reap ---
        (
            AttackClipPlan(
                "p2_blink_load", "spr_bossdeath_p2_blinkreap_load", False, "p2_blink_charge",
                0.40, 0.75,
                (0.055, 0.060, 0.060, 0.065, 0.070, 0.070),  # 0.380s
            ),
            core.sample_adele_range("fauchageUp_load", 6),
        ),
        (
            AttackClipPlan(
                "p2_blink_charge", "spr_bossdeath_p2_blinkreap_charge", True, "",
                0.90, 0.95,
                (0.070, 0.070),  # 0.140s
            ),
            core.sample_adele_range("fauchageUp_charge", 2),
        ),
        (
            AttackClipPlan(
                "p2_blink_reap", "spr_bossdeath_p2_blinkreap_end", False, "p2_idle",
                0.95, 0.20,
                (0.028, 0.024, 0.026, 0.032, 0.055, 0.065, 0.075, 0.080, 0.085, 0.085, 0.085),  # 0.640s
            ),
            core.sample_adele_range("fauchageUp_end", 8, 0, 18)
            + core.sample_adele_range("fauchageUp_deleteSythe", 3, 0, 6),
        ),
        # --- P2_04 Cross Rend ---
        (
            AttackClipPlan(
                "p2_cross_load", "spr_bossdeath_p2_crossrend_load", False, "p2_cross_charge",
                0.40, 0.75,
                (0.055, 0.060, 0.060, 0.065, 0.065, 0.070, 0.070, 0.075),  # 0.520s
            ),
            core.sample_adele_range("hacheMenu_load", 8),
        ),
        (
            AttackClipPlan(
                "p2_cross_charge", "spr_bossdeath_p2_crossrend_charge", True, "",
                0.85, 0.95,
                (0.065, 0.065, 0.065, 0.065),  # 0.260s
            ),
            core.sample_adele_range("hacheMenu", 4, 0, 3),
        ),
        (
            AttackClipPlan(
                "p2_cross_rend", "spr_bossdeath_p2_crossrend_end", False, "p2_idle",
                0.95, 0.20,
                (0.030, 0.028, 0.030, 0.035, 0.072, 0.085, 0.095, 0.100, 0.100, 0.105),  # 0.680s
            ),
            core.sample_adele_range("hacheMenu", 7, 4, 32)
            + core.sample_adele_range("hacheMenu_deleteSythe", 3, 0, 10),
        ),
        # --- P2_05 Voltaic Lance ---
        (
            AttackClipPlan(
                "p2_lance_load", "spr_bossdeath_p2_lance_load", False, "p2_lance_charge",
                0.45, 0.85,
                (0.060, 0.065, 0.065, 0.070, 0.070, 0.075, 0.075),  # 0.480s
            ),
            core.sample_adele_range("lanceFauxDash_load", 7),
        ),
        (
            AttackClipPlan(
                "p2_lance_charge", "spr_bossdeath_p2_lance_charge", True, "",
                0.95, 1.00,
                (0.060, 0.060, 0.060),  # 0.180s
            ),
            core.sample_adele_range("lanceFauxDash_charge", 3, 0, 3),
        ),
        (
            AttackClipPlan(
                "p2_lance_strike", "spr_bossdeath_p2_lance_strike", False, "p2_idle",
                1.00, 0.30,
                (0.030, 0.032, 0.038, 0.090, 0.115, 0.125, 0.130),  # 0.560s
            ),
            core.sample_adele_range("lanceFauxDash_charge", 7, 4, 21),
        ),
    ]

    pivots: dict[str, dict[str, object]] = {}
    clips_meta: list[dict[str, object]] = []
    total_albedo_bytes = 0
    total_normal_bytes = 0

    for plan, pairs in clip_sources:
        assert len(pairs) == len(plan.frame_durations), f"{plan.clip_name}: count mismatch"
        track = core.compute_clip_skull_track([p for p, _ in pairs])
        clip_dir = core.FRAMES_DIR / plan.clip_name
        clip_dir.mkdir(parents=True, exist_ok=True)
        for stale in clip_dir.glob("*.png"):
            stale.unlink()

        frame_paths: list[str] = []
        clip_albedo_bytes = 0
        count = len(pairs)

        for idx, ((src_a, src_n), hint) in enumerate(zip(pairs, track, strict=True)):
            frac = idx / float(max(1, count - 1))
            storm = plan.storm_start + (plan.storm_end - plan.storm_start) * frac
            pulse = 1.0 if (idx % 2 == 0 or storm >= 0.7) else 0.35
            pitch = plan.plunge_pitch_deg if idx in plan.plunge_pitch_indices else 0.0

            albedo, normal = core.remodel_frame(
                src_a,
                src_n,
                crown[0],
                crown[1],
                pulse_phase=pulse,
                storm_intensity=storm,
                pauldrons=pauldrons,
                skull_hint_rel=hint,
                add_hem_accents=True,
                pitch_deg=pitch,
            )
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
            total_normal_bytes += w * h * 1

            ca.close()
            cn.close()

        clips_meta.append(
            {
                "clipName": plan.clip_name,
                "folder": f"Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/{plan.clip_name}",
                "loop": plan.loop,
                "nextState": plan.next_state,
                "pingPong": False,
                "uniqueFrameCount": len(frame_paths),
                "frameCount": len(frame_paths),
                "duration": round(sum(plan.frame_durations), 4),
                "frames": frame_paths,
                "frameDurations": list(plan.frame_durations),
                "frameTimes": _cum_times(plan.frame_durations),
            }
        )
        print(
            f"BatchB {plan.clip_name:20s}: {len(frame_paths):2d}f | "
            f"albedo={clip_albedo_bytes / 1048576:.2f} MB | normal={clip_albedo_bytes / 4 / 1048576:.2f} MB",
            flush=True,
        )
        gc.collect()

    crown[0].close()
    crown[1].close()
    for p in pauldrons:
        p.albedo.close()
        p.normal.close()
    gc.collect()

    result = {
        "batch": "B",
        "uniqueFrameCount": len(pivots),
        "albedoBytes": total_albedo_bytes,
        "normalBytesCompressedHQ": total_normal_bytes,
        "pivots": pivots,
        "clips": clips_meta,
    }
    BATCH_B_META.write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(
        f"Batch B DONE: {len(pivots)} unique frames | "
        f"albedo={total_albedo_bytes / 1048576:.2f} MB | normal_hq={total_normal_bytes / 1048576:.2f} MB"
    )
    return result


def main() -> None:
    build_batch_b()


if __name__ == "__main__":
    main()
