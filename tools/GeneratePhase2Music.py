"""Entrypoint to generate all 4 Boss Death Phase 2 V5 OGG assets
("Requiem of the Eclipse" — F Natural/Harmonic Minor, 150.000 BPM, 4/4, 44100 Hz)
+ 3-Layer 85Hz-HPF Gothic Storm Bed.

Delegates strictly single-threaded to `tools/score_boss_phase2_v5.py` + `tools/dsp_studio_v5.py`:
- mus_boss2_eclipse_intro_01.ogg   :  2 bars =   141,120 samples ( 3.200000s), -17.2 LUFS, <= -2.5 dBTP
- mus_boss2_eclipse_loop_01.ogg    : 48 bars = 3,386,880 samples (76.800000s), -16.5 LUFS, <= -2.5 dBTP
- mus_boss2_overdrive_stem_01.ogg  : 48 bars = 3,386,880 samples (76.800000s), -17.5 LUFS, <= -4.0 dBTP, 140 Hz HPF
- amb_boss2_eclipse_storm_01.ogg   : 20 bars = 1,411,200 samples (32.000000s), -23.5 LUFS, <= -4.0 dBTP, 85 Hz HPF
"""

from __future__ import annotations

import json
import sys
from pathlib import Path

TOOLS_DIR = Path(__file__).resolve().parent
if str(TOOLS_DIR) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIR))

import score_boss_phase2_v5 as v5  # noqa: E402


def main() -> None:
    summary = v5.render_all_v5_music()
    print(json.dumps(summary, indent=2))


if __name__ == "__main__":
    main()
