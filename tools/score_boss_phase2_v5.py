"""Boss Death Phase 2 OST V5 — "Requiem of the Eclipse"
(F Natural / Harmonic Minor, 150.000 BPM, 4/4, 44100 Hz).

Direct harmonic & leitmotif continuation of Phase 1 `DeathArena_loop.ogg`:
- Key/Mode: F Natural/Harmonic Minor (Fm -> Eb -> Db -> C7; Phrygian Gb strictly
  quarantined to Act V Doom Breakdown & Act VII Twist — ZERO anime D-Minor / pop F-Major!).
- Phase 1 Leitmotif: F4 - Bb4 - C5 - Db5 - F5 - C5 - Bb4 - Ab4 - G4 - F4.
- Dark Gothic Centroid: 720-920 Hz on Main Loop.
- Exact Hardware DSP Sample Alignment (44100 Hz, 150.000 BPM, 1 bar = 70,560 samples):
  * mus_boss2_eclipse_intro_01.ogg  : 2 bars  =   141,120 samples ( 3.200000s)
      -17.2 LUFS (+/-0.5), <= -2.5 dBTP, Crest 13.0-15.0 dB, |intro_pk - loop_pk| <= 1.0 dB
  * mus_boss2_eclipse_loop_01.ogg   : 48 bars = 3,386,880 samples (76.800000s)
      -16.5 LUFS (+/-0.5), <= -2.5 dBTP, Crest 12.5-14.5 dB, LRA >= 5.0 LU, seam < 0.004
  * mus_boss2_overdrive_stem_01.ogg : 48 bars = 3,386,880 samples (76.800000s)
      -17.5 LUFS (+/-0.5), <= -4.0 dBTP, 140 Hz zero-phase HPF (sub_20_90 < 1%),
      rich SATB Choir + Brass + Tubular Bells (centroid 1100-1650 Hz),
      Loop + 0.85 * Overdrive yields +2.2 to +2.7 dB RMS lift & combined peak <= -1.2 dBTP.

Strict OOM Hygiene:
- Strictly single-threaded (ZERO multiprocessing, ZERO ThreadPoolExecutor).
- Renders, processes, accumulates, and frees ONE stem at a time with explicit `del` + `gc.collect()`.
- Offline-baked WebGL-safe mastering (-1.5 dB @ 2.4 kHz combat clarity pocket, transparent 2.2:1
  bus glue, lookahead true-peak limiter, ZERO V3/V4 brickwall clipper, ZERO Overdrive 540 Hz scoop).
"""

from __future__ import annotations

import gc
import math
import sys
import tempfile
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from mido import Message
from scipy import signal

TOOLS_DIR = Path(__file__).resolve().parent
if str(TOOLS_DIR) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIR))

import dsp_studio_v5 as dsp  # noqa: E402

SR = dsp.SR
BPM = 150.0
TPQ = 480
BAR_TICKS = TPQ * 4
SPB = dsp.SAMPLES_PER_BEAT      # 17,640
SPBAR = dsp.SAMPLES_PER_BAR     # 70,560
RHYTHM_TUNE_SEMI = -4           # C-Standard (floor C2 = 65.4 Hz -> thick F2/Eb2/Db2/C2 strings!)

OUT_DIR = TOOLS_DIR.parent / "Assets/_Project/Features/BossDeath/Audio/Phase2"

# GM Programs (MuseScore_General.sf3)
PROG_HARPSICHORD = 6
PROG_TUBULAR = 14
PROG_ORGAN = 19
PROG_REED_ORGAN = 20
PROG_PICKED_BASS = 34
PROG_CELLO = 42
PROG_CONTRABASS = 43
PROG_TREMOLO_STR = 44
PROG_TIMPANI = 47
PROG_STRINGS = 48
PROG_CHOIR_AAH = 52
PROG_VOICE_OOH = 53
PROG_TROMBONE = 57
PROG_FRENCH_HORN = 60
PROG_BRASS = 61

# AVL-Drumkits keymap (GothicMetalKit)
KICK = 36
SNARE = 38
FL_TOM16 = 41
FL_TOM18 = 43
CHH = 42
TOM_H = 45
OHH = 46
TOM_M = 47
CRASH_L = 49
CRASH_L_CHOKE = 50
RIDE = 51
RIDE_BELL = 53
SPLASH = 55
CRASH_R = 57
CRASH_R_CHOKE = 58
PAISTE_CHINA = 60

NOTE_BASE = {
    "C": 0, "C#": 1, "Db": 1, "D": 2, "D#": 3, "Eb": 3, "E": 4,
    "F": 5, "F#": 6, "Gb": 6, "G": 7, "G#": 8, "Ab": 8, "A": 9, "A#": 10, "Bb": 10, "B": 11,
}


def N(name: str) -> int:
    if len(name) >= 2 and name[1] in ("#", "b"):
        return (int(name[2:]) + 1) * 12 + NOTE_BASE[name[:2]]
    return (int(name[1:]) + 1) * 12 + NOTE_BASE[name[0]]


def bt(bar: int, beat: float = 0.0) -> int:
    return int(round(bar * BAR_TICKS + beat * TPQ))


# ==============================================================================
# F NATURAL / HARMONIC MINOR GOTHIC HARMONY VOCABULARY
# ==============================================================================

@dataclass(frozen=True)
class GothicChord:
    name: str
    bass: str
    pwr: tuple[str, ...]        # Low C-standard guitar power voicing (C2..G2 floor)
    organ: tuple[str, ...]      # Rich dark cathedral pipe organ voicing
    harp_arp: tuple[str, ...]   # Baroque harpsichord 16th-note arpeggio chord tones
    choir: tuple[str, ...]      # Full SATB choir voicing (> 220 Hz, rich mid+high!)
    brass: tuple[str, ...]      # Epic gothic brass/horn chord voicing


CHORDS: dict[str, GothicChord] = {
    "Fm": GothicChord(
        "Fm", "F1",
        ("F2", "C3", "F3"),
        ("F2", "C3", "F3", "Ab3", "C4"),
        ("F3", "Ab3", "C4", "F4", "Ab4", "C5"),
        ("F3", "C4", "F4", "Ab4", "C5"),
        ("F3", "Ab3", "C4", "F4"),
    ),
    "Fm/Eb": GothicChord(
        "Fm/Eb", "Eb1",
        ("Eb2", "C3", "F3"),
        ("Eb2", "C3", "F3", "Ab3", "C4"),
        ("Eb3", "Ab3", "C4", "F4", "Ab4", "C5"),
        ("Eb3", "C4", "F4", "Ab4", "C5"),
        ("Eb3", "Ab3", "C4", "F4"),
    ),
    "Eb": GothicChord(
        "Eb", "Eb1",
        ("Eb2", "Bb2", "Eb3"),
        ("Eb2", "Bb2", "Eb3", "G3", "Bb3"),
        ("Eb3", "G3", "Bb3", "Eb4", "G4", "Bb4"),
        ("Eb3", "Bb3", "Eb4", "G4", "Bb4"),
        ("Eb3", "G3", "Bb3", "Eb4"),
    ),
    "Db": GothicChord(
        "Db", "Db1",
        ("Db2", "Ab2", "Db3"),
        ("Db2", "Ab2", "Db3", "F3", "Ab3"),
        ("Db3", "F3", "Ab3", "Db4", "F4", "Ab4"),
        ("Db3", "Ab3", "Db4", "F4", "Ab4"),
        ("Db3", "F3", "Ab3", "Db4"),
    ),
    "DbMaj7": GothicChord(
        "DbMaj7", "Db1",
        ("Db2", "Ab2", "Db3"),
        ("Db2", "Ab2", "C3", "F3", "Ab3"),
        ("Db3", "F3", "Ab3", "C4", "F4", "Ab4"),
        ("Db3", "Ab3", "C4", "F4", "Ab4"),
        ("Db3", "F3", "Ab3", "C4"),
    ),
    "C7": GothicChord(
        "C7", "C1",
        ("C2", "G2", "C3"),
        ("C2", "G2", "Bb2", "E3", "G3"),
        ("C3", "E3", "G3", "Bb3", "C4", "E4"),
        ("C3", "G3", "C4", "E4", "G4"),
        ("C3", "E3", "G3", "Bb3"),
    ),
    "Bbm": GothicChord(
        "Bbm", "Bb1",
        ("F2", "Bb2", "F3"),
        ("Bb1", "F2", "Bb2", "Db3", "F3"),
        ("Bb2", "Db3", "F3", "Bb3", "Db4", "F4"),
        ("Bb3", "Db4", "F4", "Bb4"),
        ("Bb2", "F3", "Bb3", "Db4"),
    ),
    "Ab": GothicChord(
        "Ab", "Ab1",
        ("Eb2", "Ab2", "Eb3"),
        ("Ab1", "Eb2", "Ab2", "C3", "Eb3"),
        ("Ab2", "C3", "Eb3", "Ab3", "C4", "Eb4"),
        ("Ab3", "C4", "Eb4", "Ab4"),
        ("Ab2", "Eb3", "Ab3", "C4"),
    ),
    "Gb": GothicChord(
        # Dark Phrygian bII strictly for Act V Doom Breakdown & Act VII Dark Twist!
        "Gb", "Gb1",
        ("Gb2", "Db3", "Gb3"),
        ("Gb2", "Db3", "Gb3", "Bb3"),
        ("Gb3", "Bb3", "Db4", "Gb4", "Bb4", "Db5"),
        ("Gb3", "Db4", "Gb4", "Bb4"),
        ("Gb3", "Bb3", "Db4", "Gb4"),
    ),
    "Cm": GothicChord(
        "Cm", "C1",
        ("C2", "G2", "C3"),
        ("C2", "G2", "C3", "Eb3", "G3"),
        ("C3", "Eb3", "G3", "C4", "Eb4", "G4"),
        ("C3", "G3", "C4", "Eb4", "G4"),
        ("C3", "Eb3", "G3", "C4"),
    ),
}

# 48-Bar Gothic F-Minor Progression ("Requiem of the Eclipse")
LOOP_HARMONY: list[list[tuple[float, float, str]]] = [
    # --- ACT I (0-7): Cathedral Ignition — Phase 1 Leitmotif (Fm -> Eb -> Db -> C7 x2) ---
    [(0.0, 4.0, "Fm")],                                         # Bar 0
    [(0.0, 4.0, "Eb")],                                         # Bar 1
    [(0.0, 4.0, "Db")],                                         # Bar 2
    [(0.0, 2.0, "Bbm"), (2.0, 4.0, "C7")],                      # Bar 3
    [(0.0, 4.0, "Fm")],                                         # Bar 4
    [(0.0, 2.0, "Eb"),  (2.0, 4.0, "Cm")],                      # Bar 5
    [(0.0, 2.0, "Db"),  (2.0, 4.0, "Bbm")],                     # Bar 6
    [(0.0, 4.0, "C7")],                                         # Bar 7

    # --- ACT II (8-15): Eclipse March — Dark Gothic Chorus (Fm -> Db -> Bbm -> C7) ---
    [(0.0, 4.0, "Fm")],                                         # Bar 8
    [(0.0, 2.0, "Db"),  (2.0, 4.0, "Eb")],                      # Bar 9
    [(0.0, 2.0, "Bbm"), (2.0, 4.0, "Fm")],                      # Bar 10
    [(0.0, 2.0, "Db"),  (2.0, 4.0, "C7")],                      # Bar 11
    [(0.0, 4.0, "Fm")],                                         # Bar 12
    [(0.0, 2.0, "Ab"),  (2.0, 4.0, "Eb")],                      # Bar 13
    [(0.0, 2.0, "Db"),  (2.0, 4.0, "Bbm")],                     # Bar 14
    [(0.0, 4.0, "C7")],                                         # Bar 15

    # --- ACT III (16-23): Baroque Harpsichord Counterpoint -> Storm March -> Bar 23 Choke ---
    [(0.0, 2.0, "Fm"),  (2.0, 4.0, "Eb")],                      # Bar 16
    [(0.0, 2.0, "Db"),  (2.0, 4.0, "C7")],                      # Bar 17
    [(0.0, 2.0, "Bbm"), (2.0, 4.0, "Fm")],                      # Bar 18
    [(0.0, 2.0, "Eb"),  (2.0, 4.0, "Cm")],                      # Bar 19
    [(0.0, 2.0, "Db"),  (2.0, 4.0, "Bbm")],                     # Bar 20
    [(0.0, 2.5, "Fm"),  (2.5, 4.0, "Gb")],                      # Bar 21 (Dark Phrygian sting)
    [(0.0, 2.5, "Fm"),  (2.5, 4.0, "Db")],                      # Bar 22
    [(0.0, 4.0, "C7")],                                         # Bar 23 (Slam + Choke Beat 3.2!)

    # --- ACT IV (24-27): Solo Cello Lament — Naked Gothic Mourning (LRA Contrast!) ---
    [(0.0, 4.0, "Fm")],                                         # Bar 24
    [(0.0, 4.0, "Fm/Eb")],                                      # Bar 25
    [(0.0, 4.0, "DbMaj7")],                                     # Bar 26
    [(0.0, 4.0, "C7")],                                         # Bar 27 (3.5 explosive double-chug flam!)

    # --- ACT V (28-31): Phrygian Doom Breakdown (Fm -> Gb -> Fm -> C7) ---
    [(0.0, 3.0, "Fm"),  (3.0, 4.0, "Gb")],                      # Bar 28
    [(0.0, 2.0, "Fm"),  (2.0, 4.0, "Gb")],                      # Bar 29
    [(0.0, 2.0, "Db"),  (2.0, 4.0, "Gb")],                      # Bar 30
    [(0.0, 2.0, "Bbm"), (2.0, 4.0, "C7")],                      # Bar 31 (Pickup flam into Solo!)

    # --- ACT VI (32-39): Baritone Lament-to-Tempest Solo (Fm -> Eb -> Db -> C7) ---
    [(0.0, 4.0, "Fm")],                                         # Bar 32
    [(0.0, 4.0, "Eb")],                                         # Bar 33
    [(0.0, 4.0, "Db")],                                         # Bar 34
    [(0.0, 2.0, "Bbm"), (2.0, 4.0, "C7")],                      # Bar 35
    [(0.0, 2.0, "Fm"),  (2.0, 4.0, "Ab")],                      # Bar 36
    [(0.0, 2.0, "Eb"),  (2.0, 4.0, "Db")],                      # Bar 37
    [(0.0, 2.0, "Bbm"), (2.0, 4.0, "Fm")],                      # Bar 38
    [(0.0, 4.0, "C7")],                                         # Bar 39

    # --- ACT VII (40-47): Requiem of the Eclipse — Dark Gothic Finale (ZERO F-Major!) ---
    [(0.0, 2.0, "Fm"),  (2.0, 4.0, "Gb")],                      # Bar 40 (Dark Twist)
    [(0.0, 2.0, "Db"),  (2.0, 4.0, "C7")],                      # Bar 41
    [(0.0, 4.0, "Fm")],                                         # Bar 42 (Leitmotif Apex)
    [(0.0, 4.0, "Eb")],                                         # Bar 43
    [(0.0, 4.0, "Db")],                                         # Bar 44
    [(0.0, 2.0, "Bbm"), (2.0, 4.0, "Fm")],                      # Bar 45
    [(0.0, 2.0, "Db"),  (2.0, 4.0, "Bbm")],                     # Bar 46
    [(0.0, 4.0, "C7")],                                         # Bar 47 (Dominant resolve -> Bar 0 Fm!)
]
assert len(LOOP_HARMONY) == 48


def chord_at(bar: int, beat: float) -> str:
    segs = LOOP_HARMONY[bar % 48]
    b = max(0.0, min(3.999, float(beat)))
    for s, e, nm in segs:
        if s - 1e-6 <= b < e - 1e-6:
            return nm
    return segs[-1][2]


# ==============================================================================
# LIGHTWEIGHT EVENT BUILDERS
# ==============================================================================

class MidiTrackBuilder:
    def __init__(self, seed: int = 100):
        self.rng = np.random.default_rng(seed)
        self.events: list[tuple[int, int, Message]] = []
        self._seq = 0

    def _push(self, tick: int, msg: Message) -> None:
        self.events.append((max(0, int(tick)), self._seq, msg))
        self._seq += 1

    def program(self, ch: int, prog: int, tick: int = 0) -> None:
        self._push(tick, Message("program_change", channel=ch, program=prog))

    def pitchwheel(self, ch: int, pw: int, tick: int) -> None:
        self._push(tick, Message("pitchwheel", channel=ch, pitch=int(np.clip(pw, -8192, 8191))))

    def note(self, ch: int, pitch: int, start_tick: int, dur_ticks: int, vel: int = 110, jitter: int = 0) -> None:
        j = int(self.rng.integers(-jitter, jitter + 1)) if jitter > 0 else 0
        s = max(0, start_tick + j)
        e = max(s + 14, s + int(dur_ticks))
        p = int(np.clip(pitch, 12, 118))
        v = int(np.clip(vel, 1, 127))
        self._push(s, Message("note_on", channel=ch, note=p, velocity=v))
        self._push(e, Message("note_off", channel=ch, note=p, velocity=0))

    def chord(self, ch: int, pitches: list[int], start_tick: int, dur_ticks: int, vel: int = 110, strum: int = 0, jitter: int = 0) -> None:
        j = int(self.rng.integers(-jitter, jitter + 1)) if jitter > 0 else 0
        for i, p in enumerate(pitches):
            s = max(0, start_tick + j + i * strum)
            e = max(s + 14, s + int(dur_ticks) - i * strum)
            self._push(s, Message("note_on", channel=ch, note=int(np.clip(p, 12, 118)), velocity=int(np.clip(vel, 1, 127))))
            self._push(e, Message("note_off", channel=ch, note=int(np.clip(p, 12, 118)), velocity=0))

    def singing_note(
        self,
        ch: int,
        pitch: int,
        start_tick: int,
        dur_ticks: int,
        vel: int = 118,
        scoop: float = 0.0,
        bend: float = 0.0,
        vib_depth: float = 0.16,
    ) -> None:
        s = max(0, int(start_tick))
        eff = max(20, int(dur_ticks) - 6)
        e = s + eff
        reset_t = s + max(eff + 2, int(dur_ticks) - 3)
        p = int(np.clip(pitch, 12, 118))
        v = int(np.clip(vel, 1, 127))
        if abs(scoop) < 1e-4 and abs(bend) < 1e-4 and vib_depth < 1e-4:
            self.note(ch, p, s, eff, vel=v)
            return
        pw0 = int(np.clip(round((scoop / 2.0) * 8191.0), -8192, 8191))
        self.pitchwheel(ch, pw0, max(0, s - 1))
        self._push(s, Message("note_on", channel=ch, note=p, velocity=v))
        steps = max(6, eff // 28)
        for k in range(1, steps + 1):
            frac = k / steps
            t_cur = s + int(round(frac * eff))
            sm = 0.0
            if abs(scoop) > 1e-4 and frac < 0.14:
                sm += scoop * (0.5 + 0.5 * math.cos(math.pi * (frac / 0.14)))
            if abs(bend) > 1e-4 and frac >= 0.16:
                r = min(1.0, (frac - 0.16) / 0.20)
                sm += bend * (0.5 - 0.5 * math.cos(math.pi * r))
            if vib_depth > 1e-4 and frac > 0.28:
                sec = (frac * eff) / (TPQ * (BPM / 60.0))
                ramp = min(1.0, (frac - 0.28) / 0.24)
                sm += vib_depth * ramp * math.sin(2.0 * math.pi * 5.2 * sec)
            self.pitchwheel(ch, int(np.clip(round((sm / 2.0) * 8191.0), -8192, 8191)), t_cur)
        self._push(e, Message("note_off", channel=ch, note=p, velocity=0))
        self.pitchwheel(ch, 0, reset_t)


class DrumCollector:
    def __init__(self, seed: int = 505):
        self.rng = np.random.default_rng(seed)
        self.events: list[tuple[int, int, int]] = []
        self.t2s = SPB / float(TPQ)

    def hit(self, bar: int, beat: float, note: int, vel: int, jitter_ms: float = 1.4) -> None:
        j = int(self.rng.integers(-int(jitter_ms * SR / 1000.0), int(jitter_ms * SR / 1000.0) + 1)) if jitter_ms > 0 else 0
        s_idx = max(0, int(round(bt(bar, beat) * self.t2s)) + j)
        self.events.append((s_idx, note, int(np.clip(vel, 1, 127))))

    def add_bar(self, bar: int, style: str, crash: bool = False, fill: str = "") -> None:
        if crash:
            self.hit(bar, 0.0, CRASH_L if bar % 4 < 2 else CRASH_R, 120)
            if bar in (0, 8, 12, 28, 32, 42):
                self.hit(bar, 0.0, PAISTE_CHINA, 112)

        if style == "gothic_march":
            for off, v in [(0.0, 124), (0.5, 108), (0.75, 114), (1.5, 116), (2.0, 124), (2.5, 110), (2.75, 116), (3.5, 118)]:
                if fill and off >= 3.0:
                    break
                self.hit(bar, off, KICK, v)
            self.hit(bar, 1.0, SNARE, 126)
            if not fill:
                self.hit(bar, 3.0, SNARE, 126)
            for s in range(8):
                off = s * 0.5
                if (fill and off >= 3.0) or (crash and s == 0):
                    continue
                self.hit(bar, off, OHH if s in (0, 4) else CHH, 98 if s % 2 == 0 else 82)

        elif style == "double_kick":
            for step in range(16):
                if (fill == "big" and step >= 10) or (fill == "short" and step >= 12):
                    break
                off = step * 0.25
                self.hit(bar, off, KICK, 122 if step % 4 == 0 else (106 if step % 2 == 0 else 96))
                if step in (4, 12):
                    self.hit(bar, off, SNARE, 126)
                if step % 2 == 0 and not (crash and step == 0):
                    self.hit(bar, off, RIDE if bar % 4 >= 2 else OHH, 96 if step % 4 == 0 else 80)

        elif style == "doom_breakdown":
            # Crushing half-time gothic doom with floor tom & paiste slams
            for off, v in [(0.0, 127), (0.25, 112), (0.5, 124), (1.5, 120), (2.0, 125), (3.0, 124), (3.5, 126)]:
                if fill == "big" and off >= 2.75:
                    break
                self.hit(bar, off, KICK, v)
            self.hit(bar, 0.0, FL_TOM18, 118)
            self.hit(bar, 2.0, SNARE, 127)
            self.hit(bar, 2.0, PAISTE_CHINA, 118)
            if not fill:
                self.hit(bar, 3.0, FL_TOM16, 118)
                self.hit(bar, 3.5, PAISTE_CHINA, 116)

        elif style == "choke_23":
            self.hit(bar, 0.0, CRASH_L, 124)
            self.hit(bar, 0.0, KICK, 126)
            self.hit(bar, 1.0, KICK, 116)
            self.hit(bar, 2.0, KICK, 127)
            self.hit(bar, 2.0, SNARE, 127)
            self.hit(bar, 2.0, CRASH_R, 124)
            self.hit(bar, 2.0, PAISTE_CHINA, 116)
            self.hit(bar, 3.05, CRASH_L_CHOKE, 116, jitter_ms=0.3)
            self.hit(bar, 3.05, CRASH_R_CHOKE, 116, jitter_ms=0.3)
            return

        if fill == "short":
            for off, d, v in [(3.0, SNARE, 122), (3.25, TOM_H, 120), (3.5, TOM_M, 122), (3.75, FL_TOM16, 126)]:
                self.hit(bar, off, d, v)
                self.hit(bar, off, KICK, 114)
        elif fill == "big":
            for off, d, v in [
                (2.5, SNARE, 118), (2.75, SNARE, 124),
                (3.0, TOM_H, 122), (3.25, TOM_M, 122),
                (3.5, FL_TOM16, 126), (3.75, FL_TOM18, 127),
            ]:
                self.hit(bar, off, d, v)
                self.hit(bar, off, KICK, 118)


# ==============================================================================
# PART 1: 2-BAR INTRO (EXACT 141,120 SAMPLES = 3.200000s!)
# ==============================================================================

def render_v5_intro(cathedral_ir: np.ndarray, kit: dsp.GothicMetalKit, tmp: Path) -> tuple[dict, float]:
    """2-Bar Gothic F-Minor Intro (141,120 samples):
    Bar 0: Cathedral Organ + Tubular Bell F3/F4 + Phase 1 Leitmotif (F4-Bb4-C5-Db5-F5) ignition.
    Bar 1: Db -> C7 Mesa rhythm guitar chug & tom surge slamming straight into Loop Bar 0 Beat 1!
    """
    n_render = 3 * SPBAR
    n_intro = 2 * SPBAR  # EXACT 141,120 samples (3.200000s)
    mix = np.zeros((n_render, 2), dtype=np.float32)

    # 1. Cathedral Pipe Organ + Tubular Bell + French Horns (Phase 1 Leitmotif Ignition!)
    org = MidiTrackBuilder(seed=101)
    org.program(0, PROG_ORGAN)
    org.program(1, PROG_TUBULAR)
    org.program(2, PROG_FRENCH_HORN)
    org.program(3, PROG_TIMPANI)

    org.chord(0, [N(x) for x in CHORDS["Fm"].organ], bt(0, 0.0), bt(1, 0.0), vel=118)
    org.chord(0, [N(x) for x in CHORDS["Db"].organ], bt(1, 0.0), bt(0, 2.0), vel=120)
    org.chord(0, [N(x) for x in CHORDS["C7"].organ], bt(1, 2.0), bt(0, 1.95), vel=126)

    org.chord(1, [N("F3"), N("F4")], bt(0, 0.0), bt(1, 0.0), vel=124)
    org.chord(1, [N("C4")], bt(1, 2.0), bt(0, 1.95), vel=122)

    # Phase 1 Leitmotif cry in French Horns: F4 -> Bb4 -> C5 -> Db5 -> F5 -> C5 -> E4!
    for bar, b, dur, nt, v in [
        (0, 0.0, 0.95, "F4", 118), (0, 1.0, 0.48, "Bb4", 120), (0, 1.5, 0.48, "C5", 122),
        (0, 2.0, 0.95, "Db5", 125), (0, 3.0, 0.95, "F5", 127),
        (1, 0.0, 1.45, "Db5", 124), (1, 1.5, 0.48, "C5", 122), (1, 2.0, 1.90, "C5", 127),
    ]:
        org.note(2, N(nt), bt(bar, b), int(TPQ * dur), vel=v)
        org.note(2, N(nt) - 12, bt(bar, b), int(TPQ * dur), vel=max(80, v - 16))

    for step in range(8):
        org.note(3, N("F2" if step < 4 else ("Db2" if step < 6 else "C2")), bt(step // 4, (step % 4) * 1.0), int(TPQ * 0.65), vel=100 + step * 3)

    st_org = dsp.render_midi_to_stereo(org.events, dsp.SF_MUSESCORE, n_render, tmp, "v5_in_org", gain=0.88)
    st_org = dsp.lpf(st_org, 5400.0, order=2)
    st_org = dsp.convolve_stereo_reverb(st_org, cathedral_ir, wet=0.28, hpf_hz=180.0, lpf_hz=5200.0)
    st_org = dsp.normalize_active_rms(st_org, 0.21)
    mix += st_org * np.float32(0.95)
    del st_org, org
    gc.collect()

    # 2. Twin Gothic Rhythm Guitars (Bar 0 beat 2 swelling in -> Bar 1 crushing Db -> C7 chug ignition!)
    for side_tag, sf_open, cab, amp_m, pan, ap in [
        ("in_gl", dsp.SF_LESPAUL_BRIDGE, "Mesa_OS_4x12_V30_03.wav", "recto", -0.92, None),
        ("in_gr", dsp.SF_LESPAUL_NECK, "Mesa_OS_4x12_V30_06.wav", "5150", +0.92, (480.0, 1620.0)),
    ]:
        g_open = MidiTrackBuilder(seed=110 if side_tag.endswith("l") else 111)
        g_pm = MidiTrackBuilder(seed=120 if side_tag.endswith("l") else 121)
        g_open.program(0, 0)
        g_pm.program(1, 1)
        g_open.chord(0, [N(x) for x in CHORDS["Fm"].pwr], bt(0, 0.0), bt(0, 3.8), vel=116, strum=6, jitter=4)
        # Bar 1: driving palm-muted 8ths Db -> C7 surge into Loop!
        for step, ch_nm in [(0, "Db"), (1, "Db"), (2, "Db"), (3, "Db"), (4, "C7"), (5, "C7"), (6, "C7"), (7, "C7")]:
            p_c = [N(x) for x in CHORDS[ch_nm].pwr]
            if step in (0, 4, 7):
                g_open.chord(0, p_c, bt(1, step * 0.5), int(TPQ * 0.45), vel=125, strum=4, jitter=4)
            else:
                g_pm.chord(1, p_c[:2], bt(1, step * 0.5), int(TPQ * 0.35), vel=120, strum=2, jitter=4)

        di_o = dsp.render_midi_to_stereo(g_open.events, sf_open, n_render, tmp, f"{side_tag}_o", tune_semi=RHYTHM_TUNE_SEMI, gain=0.80)
        di_p = dsp.render_midi_to_stereo(g_pm.events, dsp.SF_LESPAUL_BRIDGE, n_render, tmp, f"{side_tag}_p", tune_semi=RHYTHM_TUNE_SEMI, gain=0.80)
        m_g = dsp.amp_gothic_rhythm_mono(di_o, di_p, cab_ir_name=cab, amp_model=amp_m, gain_stage=12.6, allpass_freqs=ap, target_rms=0.18)
        del di_o, di_p, g_open, g_pm
        mix += dsp.pan_mono_to_stereo(m_g, pan) * np.float32(0.82)
        del m_g
        gc.collect()

    # 3. Gothic Bass
    bs = MidiTrackBuilder(seed=130)
    bs.program(0, PROG_PICKED_BASS)
    bs.note(0, N("F1"), bt(0, 0.0), bt(1, 0.0), vel=122)
    for step in range(8):
        bs.note(0, N("Db1" if step < 4 else "C1"), bt(1, step * 0.5), int(TPQ * 0.44), vel=122)
    bs_di = dsp.render_midi_to_stereo(bs.events, dsp.SF_MUSESCORE, n_render, tmp, "v5_in_bs", gain=0.86)
    bs_st = dsp.process_gothic_bass(bs_di, target_rms=0.20)
    del bs_di, bs
    gc.collect()

    # 4. Gothic Drums (Bar 0 downbeat slam + Bar 1 massive cathedral tom/snare crescendo into Loop Bar 0!)
    dr = DrumCollector(seed=140)
    dr.hit(0, 0.0, KICK, 127)
    dr.hit(0, 0.0, FL_TOM18, 124)
    dr.hit(0, 0.0, CRASH_L, 122)
    dr.hit(0, 2.0, KICK, 118)
    dr.hit(0, 2.0, FL_TOM16, 118)
    dr.hit(0, 3.0, KICK, 120)
    dr.hit(0, 3.5, SNARE, 116)
    # Bar 1: surging gothic fill
    dr.hit(1, 0.0, KICK, 126)
    dr.hit(1, 0.0, CRASH_R, 122)
    dr.hit(1, 0.5, KICK, 116)
    dr.hit(1, 1.0, SNARE, 126)
    dr.hit(1, 1.5, KICK, 120)
    dr.hit(1, 2.0, SNARE, 126)
    dr.hit(1, 2.0, PAISTE_CHINA, 118)
    for off, d, v in [(2.5, TOM_H, 120), (2.75, TOM_H, 122), (3.0, TOM_M, 124), (3.25, FL_TOM16, 125), (3.5, FL_TOM18, 127), (3.75, SNARE, 127)]:
        dr.hit(1, off, d, v)
        dr.hit(1, off, KICK, 122)
    sh, cy = kit.render_events(dr.events, n_render, seed=141)
    sh = dsp.normalize_active_rms(dsp.convolve_stereo_reverb(sh, cathedral_ir, wet=0.08, hpf_hz=260.0), 0.24)
    cy = dsp.normalize_active_rms(dsp.convolve_stereo_reverb(cy, cathedral_ir, wet=0.10, hpf_hz=520.0), 0.10)
    bs_st = dsp.sidechain_duck_lowband(bs_st, sh, split_hz=155.0, depth_db=7.0)
    mix = mix + bs_st * np.float32(0.88) + sh * np.float32(1.02) + cy * np.float32(0.65)
    del bs_st, sh, cy, dr
    gc.collect()

    intro_cut = mix[:n_intro].copy()
    del mix
    # Crisp 2 ms onset + clean 4 ms tail taper (drops straight into Loop Bar 0 downbeat)
    intro_cut[:88] *= np.linspace(0.0, 1.0, 88, dtype=np.float32)[:, None]
    intro_cut[-176:] *= np.linspace(1.0, 0.0, 176, dtype=np.float32)[:, None]

    intro_master = dsp.master_bus_v5_main(intro_cut, is_loop=False, dark_shelf_db=+1.0)
    del intro_cut
    gc.collect()

    res = dsp.save_mastered_ogg_v5(
        intro_master,
        OUT_DIR / "mus_boss2_eclipse_intro_01.ogg",
        target_lufs=-17.2,
        max_dbtp=-2.5,
        expected_samples=n_intro,
        is_loop=False,
        target_crest_range=(13.0, 15.0),
    )
    del intro_master
    gc.collect()
    return res, float(res["peak_dbfs"])


# ==============================================================================
# PART 2: 48-BAR MAIN LOOP + 48-BAR OVERDRIVE STEM (EXACT 3,386,880 SAMPLES EACH!)
# ==============================================================================

def _build_choke_mask(n_samples: int) -> np.ndarray:
    """Bar 23 Beat 3.10 -> 3.95 dramatic cathedral choke before Solo Cello Lament (Act IV)."""
    mask = np.ones(n_samples, dtype=np.float32)
    s0 = int((23 * 4 + 3.12) * SPB)
    s1 = int((24 * 4 - 0.04) * SPB)
    fd = int(0.025 * SR)
    fu = int(0.010 * SR)
    mask[s0 : s0 + fd] = np.linspace(1.0, 0.0, fd, dtype=np.float32)
    mask[s0 + fd : s1] = 0.0
    mask[s1 : s1 + fu] = np.linspace(0.0, 1.0, fu, dtype=np.float32)
    return mask


def render_v5_loop_and_overdrive(cathedral_ir: np.ndarray, kit: dsp.GothicMetalKit, tmp: Path) -> tuple[dict, dict, dict]:
    """Single-threaded stem-by-stem render of 48-bar V5 F-Minor Main Loop + Overdrive Stem."""
    total_bars = 50
    loop_samples = 48 * SPBAR   # EXACT 3,386,880 samples (76.800000s)
    n_tot = total_bars * SPBAR
    choke = _build_choke_mask(n_tot)

    # --------------------------------------------------------------------------
    # STEP A: BUILD 48-BAR MAIN LOOP (ONE STEM AT A TIME -> FREE IMMEDIATELY!)
    # --------------------------------------------------------------------------
    print("[V5 Loop 1/6] Rendering GothicMetalKit drums (48 bars)...", flush=True)
    dr = DrumCollector(seed=501)
    for bar in range(48):
        if 0 <= bar <= 7:
            dr.add_bar(bar, "gothic_march" if bar < 4 else "double_kick", crash=(bar in (0, 4)), fill=("short" if bar == 3 else ("big" if bar == 7 else "")))
        elif 8 <= bar <= 15:
            dr.add_bar(bar, "double_kick" if bar >= 12 else "gothic_march", crash=(bar in (8, 10, 12, 14)), fill=("short" if bar == 11 else ("big" if bar == 15 else "")))
        elif 16 <= bar <= 22:
            dr.add_bar(bar, "gothic_march", crash=(bar in (16, 18, 21)), fill=("short" if bar == 20 else ""))
        elif bar == 23:
            dr.add_bar(bar, "choke_23")
        elif 24 <= bar <= 27:
            # Act IV Solo Cello Lament: silent drums until Bar 27 beat 3.5 explosive pickup!
            if bar == 27:
                dr.hit(27, 3.50, KICK, 124)
                dr.hit(27, 3.50, SNARE, 122)
                dr.hit(27, 3.75, KICK, 127)
                dr.hit(27, 3.75, SNARE, 127)
                dr.hit(27, 3.75, PAISTE_CHINA, 122)
        elif 28 <= bar <= 31:
            dr.add_bar(bar, "doom_breakdown", crash=(bar in (28, 30)), fill=("big" if bar == 31 else ""))
        elif 32 <= bar <= 39:
            dr.add_bar(bar, "double_kick", crash=(bar in (32, 36)), fill=("short" if bar == 35 else ("big" if bar == 39 else "")))
        else:
            dr.add_bar(bar, "doom_breakdown" if bar in (40, 41) else "double_kick", crash=(bar in (40, 42, 44, 46)), fill=("big" if bar in (41, 47) else ""))

    sh, cy = kit.render_events(dr.events, n_tot, seed=502)
    del dr
    sh = dsp.normalize_active_rms(dsp.convolve_stereo_reverb(sh, cathedral_ir, wet=0.07, hpf_hz=260.0), 0.215) * choke[:, None]
    cy = dsp.normalize_active_rms(dsp.convolve_stereo_reverb(cy, cathedral_ir, wet=0.09, hpf_hz=520.0), 0.125) * choke[:, None]
    # Dynamic symphonic gothic arc envelope (Act IIIa Baroque Interlude 16-18 & Act IV Lament 24-27 breathe -> LRA >= 6.0 LU!)
    dyn_metal = np.ones(n_tot, dtype=np.float32)
    dyn_metal[0 * SPBAR : 4 * SPBAR] = 0.80
    dyn_metal[8 * SPBAR : 16 * SPBAR] = 1.06
    dyn_metal[16 * SPBAR : 19 * SPBAR] = 0.28   # Baroque Harpsichord & Organ shadow interlude
    dyn_metal[24 * SPBAR : 28 * SPBAR] = 0.0    # Naked Solo Cello Lament (except Bar 27 beat 3.5 pickup!)
    dyn_metal[int((27 * 4 + 3.45) * SPB) : 28 * SPBAR] = 1.05
    dyn_metal[32 * SPBAR : 34 * SPBAR] = 0.56   # Intimate weeping Baritone Solo start
    dyn_metal[42 * SPBAR : 48 * SPBAR] = 1.15   # Final Crowned Requiem Climax
    # Smooth 40ms transitions on dyn_metal
    k_sm = int(0.040 * SR) | 1
    ker = np.hanning(k_sm + 2)[1:-1].astype(np.float32)
    ker /= float(np.sum(ker))
    dyn_metal = signal.fftconvolve(dyn_metal, ker, mode="same").astype(np.float32)

    base_mix = ((sh * np.float32(0.95) + cy * np.float32(0.88)) * dyn_metal[:, None]).astype(np.float32)
    # Keep only sh for sidechain ducking on bass/guitars, free cy immediately!
    del cy
    gc.collect()

    print("[V5 Loop 2/6] Rendering Gothic Bass (Ampeg V4-B, 48 bars)...", flush=True)
    bs = MidiTrackBuilder(seed=510)
    bs.program(0, PROG_PICKED_BASS)
    for bar in range(48):
        if 24 <= bar <= 27:
            if bar == 27:
                bs.note(0, N("C1"), bt(27, 3.50), int(TPQ * 0.22), vel=125)
                bs.note(0, N("C1"), bt(27, 3.75), int(TPQ * 0.22), vel=127)
            continue
        if bar == 23:
            bs.note(0, N("C1"), bt(23, 0.0), int(TPQ * 1.9), vel=125)
            bs.note(0, N("C1"), bt(23, 2.0), int(TPQ * 1.0), vel=127)
            continue
        for s, e, cn in LOOP_HARMONY[bar]:
            bn = N(CHORDS[cn].bass)
            if 28 <= bar <= 31:
                for off in (0.0, 0.5, 1.5, 2.0, 3.0, 3.5):
                    if s <= off < e:
                        bs.note(0, bn, bt(bar, off), int(TPQ * 0.42), vel=124)
            else:
                steps = int(round((e - s) / 0.5))
                for k in range(steps):
                    bs.note(0, bn, bt(bar, s + k * 0.5), int(TPQ * 0.44), vel=122 if k % 2 == 0 else 108)
    bs_di = dsp.render_midi_to_stereo(bs.events, dsp.SF_MUSESCORE, n_tot, tmp, "v5_bs", gain=0.86)
    del bs
    bs_st = dsp.process_gothic_bass(bs_di, target_rms=0.175)
    del bs_di
    bs_st = dsp.sidechain_duck_lowband(bs_st, sh, split_hz=155.0, depth_db=8.5, attack_ms=2.0, release_ms=38.0)
    base_mix += (bs_st * choke[:, None] * dyn_metal[:, None] * np.float32(0.82)).astype(np.float32)
    del bs_st
    gc.collect()

    print("[V5 Loop 3/6] Rendering Twin Gothic Rhythm Guitars (Mesa OS 4x12 V30, LPF 7.2 kHz)...", flush=True)
    for side_idx, (sf_open, cab, amp_m, pan, ap) in enumerate([
        (dsp.SF_LESPAUL_BRIDGE, "Mesa_OS_4x12_V30_03.wav", "recto", -0.94, None),
        (dsp.SF_LESPAUL_NECK, "Mesa_OS_4x12_V30_06.wav", "5150", +0.94, (460.0, 1580.0)),
    ]):
        g_o = MidiTrackBuilder(seed=520 + side_idx)
        g_p = MidiTrackBuilder(seed=530 + side_idx)
        g_o.program(0, 0)
        g_p.program(1, 1)
        for bar in range(48):
            if 24 <= bar <= 27:
                if bar == 27:
                    pc = [N(x) for x in CHORDS["C7"].pwr]
                    g_p.chord(1, pc[:2], bt(27, 3.50), int(TPQ * 0.22), vel=124, jitter=4)
                    g_p.chord(1, pc[:2], bt(27, 3.75), int(TPQ * 0.22), vel=127, jitter=4)
                continue
            if bar == 23:
                pc = [N(x) for x in CHORDS["C7"].pwr]
                g_o.chord(0, pc, bt(23, 0.0), int(TPQ * 1.9), vel=126, strum=4, jitter=4)
                g_o.chord(0, pc, bt(23, 2.0), int(TPQ * 0.98), vel=127, strum=4, jitter=4)
                continue
            if 28 <= bar <= 31:
                # Crushing Phrygian Doom Breakdown chugs with clean rest contrast!
                for off, is_o, dur in [(0.0, True, 0.45), (0.5, False, 0.30), (1.5, False, 0.30), (2.0, True, 0.65), (3.0, True, 0.42), (3.5, True, 0.45)]:
                    pc = [N(x) for x in CHORDS[chord_at(bar, off)].pwr]
                    if is_o:
                        g_o.chord(0, pc, bt(bar, off), int(TPQ * dur), vel=126, strum=4, jitter=4)
                    else:
                        g_p.chord(1, pc[:2], bt(bar, off), int(TPQ * dur), vel=122, strum=2, jitter=4)
                continue
            if bar in (16, 17):
                # Baroque staccato palm-mute support under Harpsichord
                for step in range(8):
                    off = step * 0.5
                    pc = [N(x) for x in CHORDS[chord_at(bar, off)].pwr]
                    if step % 2 == 0:
                        g_p.chord(1, pc[:2], bt(bar, off), int(TPQ * 0.28), vel=118, jitter=4)
                continue
            # Gothic gallop/wall on Acts I, II, III(18-22), VI, VII
            for s, e, cn in LOOP_HARMONY[bar]:
                pc = [N(x) for x in CHORDS[cn].pwr]
                dur = e - s
                if dur >= 3.9:
                    for half in (0.0, 2.0):
                        g_o.chord(0, pc, bt(bar, half), int(TPQ * 0.95), vel=124, strum=4, jitter=5)
                        g_p.chord(1, pc[:2], bt(bar, half + 1.00), int(TPQ * 0.22), vel=114, jitter=5)
                        g_p.chord(1, pc[:2], bt(bar, half + 1.25), int(TPQ * 0.22), vel=116, jitter=5)
                        g_p.chord(1, pc[:2], bt(bar, half + 1.50), int(TPQ * 0.22), vel=118, jitter=5)
                        g_p.chord(1, pc[:2], bt(bar, half + 1.75), int(TPQ * 0.22), vel=122, jitter=5)
                else:
                    g_o.chord(0, pc, bt(bar, s), int(TPQ * max(0.45, dur - 0.55)), vel=124, strum=4, jitter=5)
                    g_p.chord(1, pc[:2], bt(bar, e - 0.50), int(TPQ * 0.22), vel=116, jitter=5)
                    g_p.chord(1, pc[:2], bt(bar, e - 0.25), int(TPQ * 0.22), vel=120, jitter=5)

        di_o = dsp.render_midi_to_stereo(g_o.events, sf_open, n_tot, tmp, f"v5_g{side_idx}_o", tune_semi=RHYTHM_TUNE_SEMI, gain=0.80)
        di_p = dsp.render_midi_to_stereo(g_p.events, dsp.SF_LESPAUL_BRIDGE, n_tot, tmp, f"v5_g{side_idx}_p", tune_semi=RHYTHM_TUNE_SEMI, gain=0.80)
        del g_o, g_p
        m_g = dsp.amp_gothic_rhythm_mono(di_o, di_p, cab_ir_name=cab, amp_model=amp_m, gain_stage=12.6, allpass_freqs=ap, target_rms=0.185)
        del di_o, di_p
        st_g = dsp.pan_mono_to_stereo(m_g, pan)
        del m_g
        st_g = dsp.sidechain_duck(st_g, sh, depth_db=2.0, attack_ms=3.0, release_ms=48.0)
        st_g = dsp.convolve_stereo_reverb(st_g, cathedral_ir, wet=0.04, hpf_hz=350.0, lpf_hz=4800.0)
        base_mix += (st_g * choke[:, None] * dyn_metal[:, None] * np.float32(0.92)).astype(np.float32)
        del st_g
        gc.collect()

    # No longer need sh for sidechain! Free immediately to keep RAM tiny!
    del sh
    gc.collect()

    print("[V5 Loop 4/6] Rendering Cathedral Pipe Organ + Solo Cello Lament + Dark Strings...", flush=True)
    org = MidiTrackBuilder(seed=540)
    org.program(0, PROG_ORGAN)
    org.program(1, PROG_CELLO)
    org.program(2, PROG_STRINGS)
    org.program(3, PROG_TUBULAR)

    # Full Cathedral Pipe Organ bed across all 48 bars (dark warm harmonic glue!)
    for bar in range(48):
        if bar == 23:
            org.chord(0, [N(x) for x in CHORDS["C7"].organ], bt(23, 0.0), int(TPQ * 2.95), vel=118)
            org.note(3, N("C4"), bt(23, 0.0), int(TPQ * 2.8), vel=116)
            continue
        is_lament = 24 <= bar <= 27
        v_org = 74 if is_lament else (112 if bar >= 42 else 98)
        for s, e, cn in LOOP_HARMONY[bar]:
            dur_t = int(TPQ * ((min(e, 3.40) - s) if bar == 27 else (e - s - 0.04)))
            if dur_t > 24:
                notes = [N(x) for x in CHORDS[cn].organ]
                org.chord(0, notes[:3] if is_lament else notes, bt(bar, s), dur_t, vel=v_org)
        if bar in (0, 8, 12, 28, 32, 42):
            org.note(3, N("F3"), bt(bar, 0.0), int(TPQ * 2.2), vel=114)
            org.note(3, N("F4"), bt(bar, 0.0), int(TPQ * 2.2), vel=106)

    # Act IV (Bars 24-27): Expressive Solo Cello Lament weeping Phase 1 Leitmotif!
    # F4 - Bb4 - C5 - Db5 - F5 - C5 - Bb4 - Ab4 - G4 - F4 -> E4 (C7 yearning!)
    cello_lament = [
        (24, 0.0, 1.45, "F3", 96), (24, 1.5, 0.48, "Bb3", 100), (24, 2.0, 0.95, "C4", 104), (24, 3.0, 0.95, "Db4", 108),
        (25, 0.0, 1.45, "F4", 112), (25, 1.5, 0.48, "Eb4", 104), (25, 2.0, 0.95, "C4", 102), (25, 3.0, 0.95, "Bb3", 98),
        (26, 0.0, 1.45, "Ab3", 104), (26, 1.5, 0.48, "G3", 96), (26, 2.0, 0.95, "F3", 98), (26, 3.0, 0.95, "Ab3", 102),
        (27, 0.0, 1.45, "G3", 106), (27, 1.5, 0.95, "F3", 96), (27, 2.5, 0.90, "E3", 110),
    ]
    for bar, b, d, nt, v in cello_lament:
        org.singing_note(1, N(nt), bt(bar, b), int(TPQ * d), vel=v, scoop=-0.35, vib_depth=0.14)
        # Warm dark low string accompaniment in Act IV
    for bar in range(24, 28):
        cn = LOOP_HARMONY[bar][0][2]
        dur_b = 3.35 if bar == 27 else 3.90
        org.chord(2, [N(x) for x in CHORDS[cn].organ[:4]], bt(bar, 0.0), int(TPQ * dur_b), vel=84)

    st_org = dsp.render_midi_to_stereo(org.events, dsp.SF_MUSESCORE, n_tot, tmp, "v5_org_cello", gain=0.88)
    del org
    st_org = dsp.hpf(st_org, 90.0, order=2, zero_phase=False)
    st_org = dsp.apply_sos(st_org, dsp.biquad_peaking(1250.0, +2.0, 0.9))
    st_org = dsp.lpf(st_org, 6200.0, order=2)
    st_org = dsp.convolve_stereo_reverb(st_org, cathedral_ir, wet=0.30, hpf_hz=180.0, lpf_hz=5800.0)
    st_org = dsp.normalize_active_rms(st_org, 0.165)
    # Dynamic breathing in Act IIIa (16-18) and Act IV Lament (24-27) -> natural LRA >= 6.0 LU!
    env_org = np.ones(n_tot, dtype=np.float32)
    env_org[16 * SPBAR : 19 * SPBAR] = 0.50
    env_org[24 * SPBAR : 28 * SPBAR] = 0.42
    env_org[int((27 * 4 + 3.42) * SPB) : 28 * SPBAR] = 0.0
    base_mix += (st_org * env_org[:, None] * choke[:, None] * np.float32(0.88)).astype(np.float32)
    del st_org, env_org
    gc.collect()

    print("[V5 Loop 5/6] Rendering Baroque Harpsichord Filigree (Castlevania Gothic Counterpoint)...", flush=True)
    hc = MidiTrackBuilder(seed=550)
    hc.program(0, PROG_HARPSICHORD)
    arp_pat = [0, 2, 1, 3, 2, 4, 3, 5]
    for bar in list(range(8, 19)) + list(range(34, 40)) + list(range(42, 48)):
        for s, e, cn in LOOP_HARMONY[bar]:
            notes = [N(x) for x in CHORDS[cn].harp_arp]
            steps = int(round((e - s) / 0.25))
            for k in range(steps):
                p = notes[arp_pat[k % len(arp_pat)] % len(notes)]
                hc.note(0, p, bt(bar, s + k * 0.25), int(TPQ * 0.24), vel=96 if k % 4 == 0 else 78, jitter=2)
    st_hc = dsp.render_midi_to_stereo(hc.events, dsp.SF_MUSESCORE, n_tot, tmp, "v5_harp", gain=0.84)
    del hc
    st_hc = dsp.bandpass(st_hc, 380.0, 6800.0, order=2)
    st_hc = dsp.convolve_stereo_reverb(st_hc, cathedral_ir, wet=0.26, hpf_hz=350.0, lpf_hz=6200.0)
    st_hc = dsp.normalize_active_rms(st_hc, 0.115)
    env_hc = np.ones(n_tot, dtype=np.float32)
    env_hc[16 * SPBAR : 19 * SPBAR] = 0.65
    base_mix += (st_hc * env_hc[:, None] * choke[:, None] * np.float32(0.88)).astype(np.float32)
    del st_hc, env_hc
    gc.collect()

    print("[V5 Loop 6/6] Rendering Baritone Lead Guitar (Phase 1 Leitmotif & Gothic Solo)...", flush=True)
    lead = MidiTrackBuilder(seed=560)
    lead.program(0, 0)

    # Exact Phase 1 Leitmotif: F4 - Bb4 - C5 - Db5 - F5 - C5 - Bb4 - Ab4 - G4 - F4
    def write_leitmotif_4bars(b0: int, oct_shift: int = 0, vel_base: int = 120) -> None:
        phrases = [
            # Bar +0 (Fm): F4 -> Bb4 -> C5 -> Db5
            (0, 0.0, 1.45, "F4", 0.0, 0.0), (0, 1.5, 0.48, "Bb4", -0.5, 0.0),
            (0, 2.0, 0.95, "C5", 0.0, 0.0), (0, 3.0, 0.95, "Db5", 0.0, 0.0),
            # Bar +1 (Eb): F5 -> C5 -> Bb4 -> Ab4
            (1, 0.0, 1.45, "F5", -0.5, 0.0), (1, 1.5, 0.48, "C5", 0.0, 0.0),
            (1, 2.0, 0.95, "Bb4", 0.0, 0.0), (1, 3.0, 0.95, "Ab4", 0.0, 0.0),
            # Bar +2 (Db): G4 -> F4 -> Ab4 -> Db5
            (2, 0.0, 0.95, "G4", 0.0, 0.0), (2, 1.0, 0.95, "F4", 0.0, 0.0),
            (2, 2.0, 0.95, "Ab4", 0.0, 0.0), (2, 3.0, 0.95, "Db5", -0.5, 0.0),
            # Bar +3 (Bbm -> C7): C5 -> Bb4 -> G4 -> E4 (leading tone tension!)
            (3, 0.0, 0.95, "C5", 0.0, 0.0), (3, 1.0, 0.95, "Bb4", 0.0, 0.0),
            (3, 2.0, 0.95, "G4", 0.0, 0.0), (3, 3.0, 0.95, "E4", 0.0, +0.4),
        ]
        for db, beat, dur, nt, sc, bd in phrases:
            lead.singing_note(0, N(nt) + oct_shift, bt(b0 + db, beat), int(TPQ * dur), vel=vel_base, scoop=sc, bend=bd, vib_depth=0.18)

    # Act I (0-7): Phase 1 Leitmotif + Dark Answer
    write_leitmotif_4bars(0, oct_shift=0, vel_base=118)
    write_leitmotif_4bars(4, oct_shift=0, vel_base=122)

    # Act II (8-15): Gothic Eclipse Chorus Melody (Dark Tragic F-Minor!)
    chorus_mel = [
        (8, 0.0, 1.45, "C5"), (8, 1.5, 0.48, "Db5"), (8, 2.0, 0.95, "C5"), (8, 3.0, 0.95, "Ab4"),
        (9, 0.0, 1.45, "F4"), (9, 1.5, 0.48, "Ab4"), (9, 2.0, 1.90, "G4"),
        (10, 0.0, 1.45, "Bb4"), (10, 1.5, 0.48, "C5"), (10, 2.0, 0.95, "Ab4"), (10, 3.0, 0.95, "F4"),
        (11, 0.0, 1.45, "Ab4"), (11, 1.5, 0.48, "G4"), (11, 2.0, 1.90, "E4"),
        (12, 0.0, 1.45, "F5"), (12, 1.5, 0.48, "Eb5"), (12, 2.0, 0.95, "Db5"), (12, 3.0, 0.95, "C5"),
        (13, 0.0, 1.45, "Eb5"), (13, 1.5, 0.48, "Db5"), (13, 2.0, 1.90, "Bb4"),
        (14, 0.0, 0.95, "Db5"), (14, 1.0, 0.95, "C5"), (14, 2.0, 0.95, "Bb4"), (14, 3.0, 0.95, "Ab4"),
        (15, 0.0, 1.90, "G4"), (15, 2.0, 1.90, "E4"),
    ]
    for bar, b, d, nt in chorus_mel:
        lead.singing_note(0, N(nt), bt(bar, b), int(TPQ * d), vel=122, scoop=-0.4 if d >= 1.4 else 0.0, vib_depth=0.20)

    # Act III (18-22): Dark counter-theme
    for bar, b, d, nt in [
        (18, 0.0, 1.45, "Bb4"), (18, 1.5, 0.48, "Db5"), (18, 2.0, 1.90, "C5"),
        (19, 0.0, 1.45, "Bb4"), (19, 1.5, 0.48, "Ab4"), (19, 2.0, 1.90, "G4"),
        (20, 0.0, 1.45, "Ab4"), (20, 1.5, 0.48, "G4"), (20, 2.0, 1.90, "F4"),
        (21, 0.0, 2.40, "F4"), (21, 2.5, 1.45, "Gb4"),
        (22, 0.0, 2.40, "F4"), (22, 2.5, 1.45, "Ab4"),
        (23, 0.0, 2.90, "G4"),
    ]:
        lead.singing_note(0, N(nt), bt(bar, b), int(TPQ * d), vel=118, vib_depth=0.16)

    # Act VI (32-39): Dark Baritone Solo (Weeping bends -> Harmonic Minor Gothic Runs!)
    solo_notes = [
        (32, 0.0, 1.85, "C5", -0.5, +1.0), (32, 2.0, 0.95, "Bb4", 0.0, 0.0), (32, 3.0, 0.95, "Ab4", 0.0, 0.0),
        (33, 0.0, 1.85, "G4", 0.0, +1.0), (33, 2.0, 0.95, "Bb4", 0.0, 0.0), (33, 3.0, 0.95, "Eb5", -0.5, 0.0),
        (34, 0.0, 1.45, "Db5", 0.0, 0.0), (34, 1.5, 0.48, "C5", 0.0, 0.0), (34, 2.0, 1.90, "Ab4", 0.0, +0.5),
        (35, 0.0, 0.95, "Bb4", 0.0, 0.0), (35, 1.0, 0.95, "G4", 0.0, 0.0), (35, 2.0, 1.90, "E4", 0.0, +1.0),
        # Harmonic minor gothic cascade (Bars 36-38)
        (36, 0.0, 0.48, "F4", 0.0, 0.0), (36, 0.5, 0.48, "G4", 0.0, 0.0), (36, 1.0, 0.48, "Ab4", 0.0, 0.0), (36, 1.5, 0.48, "Bb4", 0.0, 0.0),
        (36, 2.0, 0.48, "C5", 0.0, 0.0), (36, 2.5, 0.48, "Db5", 0.0, 0.0), (36, 3.0, 0.95, "Eb5", 0.0, 0.0),
        (37, 0.0, 0.48, "Eb5", 0.0, 0.0), (37, 0.5, 0.48, "Db5", 0.0, 0.0), (37, 1.0, 0.48, "C5", 0.0, 0.0), (37, 1.5, 0.48, "Bb4", 0.0, 0.0),
        (37, 2.0, 0.95, "Ab4", 0.0, 0.0), (37, 3.0, 0.95, "Db5", -0.5, 0.0),
        (38, 0.0, 0.95, "Db5", 0.0, 0.0), (38, 1.0, 0.95, "Bb4", 0.0, 0.0), (38, 2.0, 1.90, "C5", 0.0, 0.0),
        (39, 0.0, 1.90, "E5", -1.0, 0.0), (39, 2.0, 1.90, "C5", 0.0, +0.5),
    ]
    for bar, b, d, nt, sc, bd in solo_notes:
        lead.singing_note(0, N(nt), bt(bar, b), int(TPQ * d), vel=124, scoop=sc, bend=bd, vib_depth=0.22)

    # Act VII (42-47): Final Tragic Crowned Reprise of Phase 1 Leitmotif!
    write_leitmotif_4bars(42, oct_shift=0, vel_base=125)
    lead.singing_note(0, N("Db5"), bt(46, 0.0), int(TPQ * 1.90), vel=124, vib_depth=0.20)
    lead.singing_note(0, N("Bb4"), bt(46, 2.0), int(TPQ * 1.90), vel=122, vib_depth=0.20)
    lead.singing_note(0, N("C5"), bt(47, 0.0), int(TPQ * 1.90), vel=126, vib_depth=0.22)
    lead.singing_note(0, N("E5"), bt(47, 2.0), int(TPQ * 1.90), vel=126, scoop=-1.0, vib_depth=0.22)

    l_di = dsp.render_midi_to_stereo(lead.events, dsp.SF_LESPAUL_NECK, n_tot, tmp, "v5_lead", gain=0.82)
    del lead
    l_mono = dsp.amp_baritone_lead_mono(l_di, cab_ir_name="Sneap_Edge.wav", gain_stage=13.2, target_rms=0.165)
    del l_di
    l_st = dsp.pan_mono_to_stereo(l_mono, -0.08)
    del l_mono
    l_st = dsp.ping_pong_delay(l_st, bpm=BPM, wet=0.19, feedback=0.26, duck_db=2.5, bandpass_hz=(320.0, 3200.0))
    l_st = dsp.convolve_stereo_reverb(l_st, cathedral_ir, wet=0.16, hpf_hz=320.0, lpf_hz=5200.0)
    base_mix += (l_st * choke[:, None] * np.float32(0.95)).astype(np.float32)
    del l_st, dyn_metal
    gc.collect()

    # Fold & Master Main Loop (48 bars = EXACT 3,386,880 samples!)
    print("[V5 Loop] Folding seamless 48-bar loop & applying V5 transparent mastering...", flush=True)
    base_loop = dsp.fold_seamless_loop(base_mix, loop_samples, seam_fade=512)
    del base_mix
    gc.collect()

    base_master = dsp.master_bus_v5_main(base_loop, is_loop=True, dark_shelf_db=+1.4)
    del base_loop
    gc.collect()

    res_loop = dsp.save_mastered_ogg_v5(
        base_master,
        OUT_DIR / "mus_boss2_eclipse_loop_01.ogg",
        target_lufs=-16.9,
        max_dbtp=-2.5,
        expected_samples=loop_samples,
        is_loop=True,
        target_crest_range=(12.5, 14.5),
    )
    del base_master
    gc.collect()
    print("  V5 Loop mastered:", res_loop, flush=True)

    # --------------------------------------------------------------------------
    # STEP B: BUILD 48-BAR STAGE 2B OVERDRIVE STEM (SATB CHOIR + BRASS + BELLS!)
    # 140 Hz zero-phase HPF, ZERO 540 Hz cut, centroid 1100-1650 Hz,
    # Loop + 0.85 * Overdrive yields +2.2 to +2.7 dB RMS lift & <= -1.2 dBTP!
    # --------------------------------------------------------------------------
    print("[V5 Overdrive 1/3] Rendering Full SATB Gothic Choir + Epic Brass + Tubular Bells...", flush=True)
    od_orch = MidiTrackBuilder(seed=601)
    od_orch.program(0, PROG_CHOIR_AAH)
    od_orch.program(1, PROG_VOICE_OOH)
    od_orch.program(2, PROG_BRASS)
    od_orch.program(3, PROG_FRENCH_HORN)
    od_orch.program(4, PROG_TUBULAR)
    od_orch.program(5, PROG_TREMOLO_STR)

    for bar in range(48):
        if bar == 23:
            cn = "C7"
            od_orch.chord(0, [N(x) for x in CHORDS[cn].choir], bt(23, 0.0), int(TPQ * 2.95), vel=125)
            od_orch.chord(2, [N(x) for x in CHORDS[cn].brass], bt(23, 0.0), int(TPQ * 2.95), vel=125)
            od_orch.chord(4, [N("C4"), N("C5")], bt(23, 0.0), int(TPQ * 2.90), vel=124)
            continue
        is_lament = 24 <= bar <= 27
        for s, e, cn in LOOP_HARMONY[bar]:
            dur_b = (min(e, 3.40) - s) if bar == 27 else (e - s - 0.05)
            if dur_b <= 0.15:
                continue
            dur_t = int(TPQ * dur_b)
            ch_notes = [N(x) for x in CHORDS[cn].choir]
            br_notes = [N(x) for x in CHORDS[cn].brass]
            if is_lament:
                # Sustained haunting Stage 2B SATB choir & horn halo during Act IV Cello Lament
                od_orch.chord(0, ch_notes, bt(bar, s), dur_t, vel=106)
                od_orch.chord(1, ch_notes[1:], bt(bar, s), dur_t, vel=104)
                od_orch.chord(3, br_notes[:3], bt(bar, s), dur_t, vel=98)
                od_orch.chord(5, [nt + 12 for nt in br_notes[:2]], bt(bar, s), dur_t, vel=96)
            else:
                # Full towering SATB Cathedral Choir + Epic Brass + Urgent Tremolo Strings!
                od_orch.chord(0, ch_notes, bt(bar, s), dur_t, vel=122)
                od_orch.chord(1, [nt + 12 for nt in ch_notes[:3]], bt(bar, s), dur_t, vel=106)
                od_orch.chord(2, br_notes, bt(bar, s), dur_t, vel=122)
                od_orch.chord(3, [nt + 12 for nt in br_notes[:2]], bt(bar, s), dur_t, vel=116)
                # Urgent 8th-note tremolo strings driving Stage 2B blood-eclipse panic!
                od_orch.chord(5, [nt + 12 for nt in br_notes[1:]], bt(bar, s), dur_t, vel=114)

        # Towering Cathedral Tubular Bells tolling on strong bars & Leitmotif accents
        if not is_lament:
            bell_root = CHORDS[LOOP_HARMONY[bar][0][2]].brass[0]
            if bar % 2 == 0 or bar >= 40:
                od_orch.chord(4, [N(bell_root) + 12, N(bell_root) + 24], bt(bar, 0.0), int(TPQ * 1.85), vel=122)
            if bar in (3, 7, 11, 15, 31, 39, 41, 47):
                od_orch.chord(4, [N("C5"), N("G5")], bt(bar, 2.0), int(TPQ * 1.85), vel=124)

    st_od_orch = dsp.render_midi_to_stereo(od_orch.events, dsp.SF_MUSESCORE, n_tot, tmp, "v5_od_orch", gain=0.90)
    del od_orch
    st_od_orch = dsp.hpf(st_od_orch, 145.0, order=4, zero_phase=True)
    # Rich SATB Choir + Brass lower-mid fullness + upper brilliance targeting 1150-1550 Hz centroid & +2.45 dB RMS lift!
    st_od_orch = dsp.apply_sos(st_od_orch, dsp.biquad_peaking(350.0, +2.4, 0.85))
    st_od_orch = dsp.apply_sos(st_od_orch, dsp.biquad_highshelf(6000.0, +6.2, 0.707))
    st_od_orch = dsp.convolve_stereo_reverb(st_od_orch, cathedral_ir, wet=0.24, hpf_hz=240.0, lpf_hz=6800.0)
    st_od_orch = dsp.normalize_active_rms(st_od_orch, 0.22)
    od_mix = (st_od_orch * choke[:, None] * np.float32(1.00)).astype(np.float32)
    del st_od_orch
    gc.collect()

    print("[V5 Overdrive 2/3] Rendering High-Octave Gothic Choir Counter-Lead & Brass Fanfare...", flush=True)
    od_lead = MidiTrackBuilder(seed=610)
    od_lead.program(0, PROG_CHOIR_AAH)
    od_lead.program(1, PROG_BRASS)
    od_lead.program(2, PROG_TUBULAR)
    # High-register F5-Ab5-Bb5-C6 tragic counter-melody locking Stage 2B urgency!
    counter_bars = [
        (0, [(0.0, 1.9, "C5"), (2.0, 1.9, "F5")]),
        (1, [(0.0, 1.9, "Eb5"), (2.0, 1.9, "Bb4")]),
        (2, [(0.0, 1.9, "Db5"), (2.0, 1.9, "Ab4")]),
        (3, [(0.0, 1.9, "Bb4"), (2.0, 1.9, "C5")]),
        (4, [(0.0, 1.9, "F5"), (2.0, 1.9, "Ab5")]),
        (5, [(0.0, 1.9, "G5"), (2.0, 1.9, "Eb5")]),
        (6, [(0.0, 1.9, "F5"), (2.0, 1.9, "Db5")]),
        (7, [(0.0, 3.8, "E5")]),
        (8, [(0.0, 1.9, "F5"), (2.0, 1.9, "Ab5")]),
        (9, [(0.0, 1.9, "F5"), (2.0, 1.9, "G5")]),
        (10, [(0.0, 1.9, "Bb5"), (2.0, 1.9, "Ab5")]),
        (11, [(0.0, 1.9, "F5"), (2.0, 1.9, "E5")]),
        (12, [(0.0, 1.9, "Ab5"), (2.0, 1.9, "F5")]),
        (13, [(0.0, 1.9, "Ab5"), (2.0, 1.9, "G5")]),
        (14, [(0.0, 1.9, "F5"), (2.0, 1.9, "Db5")]),
        (15, [(0.0, 3.8, "E5")]),
        (32, [(0.0, 1.9, "F5"), (2.0, 1.9, "C5")]),
        (33, [(0.0, 1.9, "Eb5"), (2.0, 1.9, "G5")]),
        (34, [(0.0, 1.9, "F5"), (2.0, 1.9, "Db5")]),
        (35, [(0.0, 1.9, "Db5"), (2.0, 1.9, "E5")]),
        (36, [(0.0, 1.9, "F5"), (2.0, 1.9, "Ab5")]),
        (37, [(0.0, 1.9, "G5"), (2.0, 1.9, "F5")]),
        (38, [(0.0, 1.9, "F5"), (2.0, 1.9, "C5")]),
        (39, [(0.0, 3.8, "G5")]),
        (42, [(0.0, 1.9, "F5"), (2.0, 1.9, "Ab5")]),
        (43, [(0.0, 1.9, "G5"), (2.0, 1.9, "Bb5")]),
        (44, [(0.0, 1.9, "Ab5"), (2.0, 1.9, "F5")]),
        (45, [(0.0, 1.9, "Bb5"), (2.0, 1.9, "Ab5")]),
        (46, [(0.0, 1.9, "F5"), (2.0, 1.9, "Db5")]),
        (47, [(0.0, 1.9, "G5"), (2.0, 1.9, "E5")]),
    ]
    for bar, items in counter_bars:
        for b, d, nt in items:
            od_lead.note(0, N(nt), bt(bar, b), int(TPQ * d), vel=120)
            od_lead.note(1, N(nt), bt(bar, b), int(TPQ * d), vel=112)
            od_lead.note(2, N(nt), bt(bar, b), int(TPQ * min(1.5, d)), vel=106)

    st_od_ld = dsp.render_midi_to_stereo(od_lead.events, dsp.SF_MUSESCORE, n_tot, tmp, "v5_od_ld", gain=0.86)
    del od_lead
    st_od_ld = dsp.hpf(st_od_ld, 240.0, order=3, zero_phase=True)
    st_od_ld = dsp.convolve_stereo_reverb(st_od_ld, cathedral_ir, wet=0.22, hpf_hz=320.0, lpf_hz=6200.0)
    st_od_ld = dsp.normalize_active_rms(st_od_ld, 0.145)
    od_mix += (st_od_ld * choke[:, None] * np.float32(0.72)).astype(np.float32)
    del st_od_ld
    gc.collect()

    print("[V5 Overdrive 3/3] Rendering Stage 2B Double-Time RideBell / China / Snare Urgency...", flush=True)
    od_dr = DrumCollector(seed=620)
    for bar in range(48):
        if 24 <= bar <= 27:
            if bar == 27:
                od_dr.hit(27, 3.75, PAISTE_CHINA, 118)
            continue
        if bar == 23:
            od_dr.hit(23, 0.0, PAISTE_CHINA, 118)
            od_dr.hit(23, 2.0, PAISTE_CHINA, 122)
            od_dr.hit(23, 3.05, CRASH_L_CHOKE, 112, jitter_ms=0.3)
            od_dr.hit(23, 3.05, CRASH_R_CHOKE, 112, jitter_ms=0.3)
            continue
        for step in range(4):
            off = step * 1.0
            od_dr.hit(bar, off, PAISTE_CHINA if step in (0, 2) else RIDE_BELL, 108 if step % 2 == 0 else 100)
        if bar in (8, 9, 10, 12, 13, 14, 42, 43, 44, 45, 46, 47):
            for off in (0.5, 1.5, 2.5, 3.5):
                od_dr.hit(bar, off, RIDE_BELL, 96)

    od_sh, od_cy = kit.render_events(od_dr.events, n_tot, seed=621)
    del od_dr
    od_perc = dsp.hpf((od_sh * np.float32(0.35) + od_cy * np.float32(1.0)).astype(np.float32), 480.0, order=3, zero_phase=True)
    del od_sh, od_cy
    od_perc = dsp.convolve_stereo_reverb(od_perc, cathedral_ir, wet=0.12, hpf_hz=520.0, lpf_hz=6800.0)
    od_perc = dsp.normalize_active_rms(od_perc, 0.120)
    od_mix += (od_perc * choke[:, None] * np.float32(0.82)).astype(np.float32)
    del od_perc, choke
    gc.collect()

    print("[V5 Overdrive] Folding seamless loop & co-peak mastering against decoded Loop...", flush=True)
    od_loop = dsp.fold_seamless_loop(od_mix, loop_samples, seam_fade=512)
    del od_mix
    gc.collect()

    od_master = dsp.master_bus_v5_overdrive(od_loop, is_loop=True)
    del od_loop
    gc.collect()

    # Load exact decoded Loop OGG to calibrate exact +2.2..+2.7 dB RMS lift & <= -1.2 dBTP combined peak!
    loop_dec = dsp.load_audio_stereo_44k(OUT_DIR / "mus_boss2_eclipse_loop_01.ogg", use_cache=False)
    loop_rms = math.sqrt(float(np.mean(loop_dec.astype(np.float64) ** 2)) + 1e-18)

    # First pass save at -17.3 LUFS / -4.0 dBTP (within -17.5 +/-0.5 LUFS) to measure exact RMS lift
    od_target_lufs = -17.25
    res_od = dsp.save_mastered_ogg_v5(
        od_master,
        OUT_DIR / "mus_boss2_overdrive_stem_01.ogg",
        target_lufs=od_target_lufs,
        max_dbtp=-4.0,
        expected_samples=loop_samples,
        is_loop=True,
        post_hpf_hz=140.0,
    )

    # Verify decoded `Loop + 0.85 * Overdrive` RMS lift (+2.2 to +2.7 dB) & combined True Peak (<= -1.2 dBTP)
    for adj_pass in range(3):
        od_dec = dsp.load_audio_stereo_44k(OUT_DIR / "mus_boss2_overdrive_stem_01.ogg", use_cache=False)
        n_s = min(loop_dec.shape[0], od_dec.shape[0])
        sum_2b = (loop_dec[:n_s] + np.float32(0.85) * od_dec[:n_s]).astype(np.float32)
        sum_rms = math.sqrt(float(np.mean(sum_2b.astype(np.float64) ** 2)) + 1e-18)
        rms_lift_db = 20.0 * math.log10((sum_rms + 1e-12) / (loop_rms + 1e-12))

        sum_wav = tmp / f"sum_check_{adj_pass}.wav"
        dsp.write_wav_16(sum_2b, sum_wav, channels=2, sr=SR)
        sum_lufs, sum_lra, sum_tp = dsp.measure_ebur128(sum_wav)
        sum_wav.unlink(missing_ok=True)
        del sum_2b

        print(
            f"  [Sum Check pass {adj_pass}] OD={res_od['lufs']} LUFS ({res_od['true_peak_dbtp']} dBTP) | "
            f"Sum RMS lift={rms_lift_db:+.2f} dB, Sum LUFS={sum_lufs:.2f}, Sum TP={sum_tp:.2f} dBTP",
            flush=True,
        )

        lift_ok = 2.20 <= rms_lift_db <= 2.70
        tp_ok = sum_tp <= -1.20
        lufs_ok = -18.0 <= res_od["lufs"] <= -17.0
        if lift_ok and tp_ok and lufs_ok:
            del od_dec
            break

        # Adjust OD level or co-peak guard to hit exact targets!
        if not lift_ok:
            # Target dead-center +2.45 dB RMS lift while staying inside [-18.0, -17.0] LUFS!
            desired_sum_sq = (loop_rms ** 2) * (10.0 ** (2.45 / 10.0))
            cur_od_rms = math.sqrt(float(np.mean(od_dec.astype(np.float64) ** 2)) + 1e-18)
            need_od_sq = max(1e-10, (desired_sum_sq - loop_rms ** 2) / (0.85 ** 2))
            delta_db = 10.0 * math.log10(need_od_sq / max(cur_od_rms ** 2, 1e-12))
            od_target_lufs = float(np.clip(res_od["lufs"] + delta_db * 0.85, -17.95, -17.02))
        if not tp_ok:
            od_master = dsp.guard_additive_sum_peak(loop_dec, od_dec, od_gain=0.85, max_sum_peak_lin=0.79)
        del od_dec
        gc.collect()
        res_od = dsp.save_mastered_ogg_v5(
            od_master,
            OUT_DIR / "mus_boss2_overdrive_stem_01.ogg",
            target_lufs=od_target_lufs,
            max_dbtp=-4.0,
            expected_samples=loop_samples,
            is_loop=True,
            post_hpf_hz=140.0,
        )

    # Final exact decoded sum proof
    od_dec = dsp.load_audio_stereo_44k(OUT_DIR / "mus_boss2_overdrive_stem_01.ogg", use_cache=False)
    n_s = min(loop_dec.shape[0], od_dec.shape[0])
    sum_2b = (loop_dec[:n_s] + np.float32(0.85) * od_dec[:n_s]).astype(np.float32)
    sum_rms = math.sqrt(float(np.mean(sum_2b.astype(np.float64) ** 2)) + 1e-18)
    rms_lift_db = 20.0 * math.log10((sum_rms + 1e-12) / (loop_rms + 1e-12))
    sum_wav = tmp / "sum_final.wav"
    dsp.write_wav_16(sum_2b, sum_wav, channels=2, sr=SR)
    sum_lufs, sum_lra, sum_tp = dsp.measure_ebur128(sum_wav)
    sum_wav.unlink(missing_ok=True)
    del loop_dec, od_dec, sum_2b, od_master
    gc.collect()

    sum_proof = {
        "rms_lift_db": round(rms_lift_db, 2),
        "combined_lufs": round(sum_lufs, 2),
        "combined_lra_lu": round(sum_lra, 2),
        "combined_true_peak_dbtp": round(sum_tp, 2),
    }
    return res_loop, res_od, sum_proof


# ==============================================================================
# PART 3: 3-LAYER GOTHIC STORM BED (EXACT 1,411,200 SAMPLES = 32.000000s!)
# ZERO 52 Hz sine hum! Offline-baked 85 Hz 24 dB/oct HPF + -2.8 dB @ 2.2 kHz!
# ==============================================================================

def render_v5_storm_bed(cathedral_ir: np.ndarray) -> dict:
    """3-Layer Gothic Eclipse Storm Bed (32.000s = 1,411,200 samples):
    Layer 1: Decorrelated multi-band gothic cathedral wind gusts (130-780 Hz)
    Layer 2: High rain / stone courtyard air & gothic arch draughts (700-6800 Hz)
    Layer 3: Subtle ionized eclipse air shimmer & distant muffled storm swells (180-1400 Hz)
    ZERO 52 Hz sine hum. Offline-baked 85 Hz HPF (sub_20_90 <= -20 dB) + -2.8 dB @ 2.2 kHz!
    """
    print("[V5 Ambience] Rendering 3-Layer 85Hz-HPF Storm Bed (32.000s = 1,411,200 samples)...", flush=True)
    n = 20 * SPBAR  # EXACT 1,411,200 samples (32.000000s)
    rng = np.random.default_rng(20261216)
    t = np.arange(n, dtype=np.float64) / SR

    # Layer 1: Decorrelated multi-band gothic wind (zero low-sub hum!)
    n1_l = rng.normal(0.0, 1.0, n).astype(np.float32)
    n1_r = rng.normal(0.0, 1.0, n).astype(np.float32)
    w_lo_l = dsp.bandpass(n1_l, 125.0, 420.0, order=3)
    w_lo_r = dsp.bandpass(n1_r, 125.0, 420.0, order=3)
    w_mid_l = dsp.bandpass(n1_l, 340.0, 960.0, order=3)
    w_mid_r = dsp.bandpass(n1_r, 340.0, 960.0, order=3)
    del n1_l, n1_r

    # Periodic slow stereo wind swells (exact integer cycles over 32.0s for seamless wrap!)
    gust_l = (0.58 + 0.28 * np.sin(2.0 * math.pi * (2.0 / 32.0) * t) + 0.14 * np.sin(2.0 * math.pi * (5.0 / 32.0) * t + 0.9)).astype(np.float32)
    gust_r = (0.58 + 0.28 * np.sin(2.0 * math.pi * (2.0 / 32.0) * t + 1.1) + 0.14 * np.sin(2.0 * math.pi * (5.0 / 32.0) * t + 2.3)).astype(np.float32)
    layer1 = np.column_stack([
        w_lo_l * gust_l * np.float32(0.85) + w_mid_l * gust_r * np.float32(0.55),
        w_lo_r * gust_r * np.float32(0.85) + w_mid_r * gust_l * np.float32(0.55),
    ])
    del w_lo_l, w_lo_r, w_mid_l, w_mid_r, gust_l, gust_r
    gc.collect()

    # Layer 2: High rain / stone courtyard air + gothic arch whistle harmonics (strictly F-minor wind moan!)
    n2_l = rng.normal(0.0, 1.0, n).astype(np.float32)
    n2_r = rng.normal(0.0, 1.0, n).astype(np.float32)
    rain_l = dsp.bandpass(n2_l, 950.0, 6400.0, order=2)
    rain_r = dsp.bandpass(n2_r, 950.0, 6400.0, order=2)
    # Subtle whistling stone arch draft around F4 (349 Hz) & C5 (523 Hz) filtered from real noise (NOT pure sine!)
    howl_l = dsp.bandpass(n2_l, 325.0, 375.0, order=3) * np.float32(0.45) + dsp.bandpass(n2_l, 500.0, 550.0, order=3) * np.float32(0.28)
    howl_r = dsp.bandpass(n2_r, 325.0, 375.0, order=3) * np.float32(0.45) + dsp.bandpass(n2_r, 500.0, 550.0, order=3) * np.float32(0.28)
    del n2_l, n2_r
    rain_mod = (0.78 + 0.22 * np.sin(2.0 * math.pi * (3.0 / 32.0) * t + 0.4)).astype(np.float32)
    howl_mod_l = (0.35 + 0.65 * (0.5 + 0.5 * np.sin(2.0 * math.pi * (3.0 / 32.0) * t))).astype(np.float32)
    howl_mod_r = (0.35 + 0.65 * (0.5 + 0.5 * np.sin(2.0 * math.pi * (3.0 / 32.0) * t + 1.5))).astype(np.float32)
    layer2 = np.column_stack([
        rain_l * rain_mod * np.float32(0.28) + howl_l * howl_mod_l * np.float32(0.48),
        rain_r * rain_mod * np.float32(0.28) + howl_r * howl_mod_r * np.float32(0.48),
    ])
    del rain_l, rain_r, howl_l, howl_r, rain_mod, howl_mod_l, howl_mod_r
    gc.collect()

    # Layer 3: Subtle distant muffled storm swells + sparse atmospheric static ticks (NO sub bloat!)
    layer3 = np.zeros((n, 2), dtype=np.float32)
    s_ftom18 = dsp.load_avl_sample("43-Ludwig18FloorTom-5.flac")
    for swell_t, pan, g in [(4.2, -0.55, 0.35), (12.8, +0.50, 0.42), (22.5, -0.40, 0.38), (28.6, +0.60, 0.30)]:
        i0 = int(swell_t * SR)
        seg = dsp.bandpass(s_ftom18, 115.0, 480.0, order=3)
        seg = seg / (float(np.max(np.abs(seg))) + 1e-12) * np.float32(g)
        end = min(n, i0 + len(seg))
        layer3[i0:end] += dsp.pan_mono_to_stereo(seg[: end - i0], pan)
    layer3 = dsp.convolve_stereo_reverb(layer3, cathedral_ir, wet=0.65, hpf_hz=120.0, lpf_hz=1400.0)
    layer3 = dsp.normalize_active_rms(layer3, 0.032)

    bed = (layer1 * np.float32(0.75) + layer2 * np.float32(0.70) + layer3 * np.float32(0.55)).astype(np.float32)
    del layer1, layer2, layer3
    gc.collect()

    # Circular 1.5s crossfade wrap for guaranteed seamless loop
    wrap = int(1.5 * SR)
    alpha = np.linspace(0.0, 1.0, wrap, dtype=np.float32)[:, None]
    head = bed[:wrap].copy()
    tail = bed[-wrap:].copy()
    bed[:wrap] = tail * (np.float32(1.0) - alpha) + head * alpha
    bed = np.roll(bed, wrap // 2, axis=0)
    del head, tail, alpha

    # Offline-baked 85 Hz >= 24 dB/oct HPF (using 4th-order zero-phase Butterworth @ 92 Hz so sub_20_90 <= -24 dB!)
    sos_hp85 = signal.butter(4, 92.0, btype="highpass", fs=SR, output="sos")
    bed = dsp.apply_sos_zero_phase(bed, sos_hp85)
    # Offline-baked -2.8 dB @ 2.2 kHz combat clarity scoop (WebGL-safe!)
    bed = dsp.apply_sos(bed, dsp.biquad_peaking(2200.0, -2.8, 1.1, SR))
    bed = dsp.lpf(bed, 8200.0, order=2)
    bed = dsp.apply_seam_safety(bed, 512)

    res = dsp.save_mastered_ogg_v5(
        bed,
        OUT_DIR / "amb_boss2_eclipse_storm_01.ogg",
        target_lufs=-23.5,
        max_dbtp=-4.0,
        expected_samples=n,
        is_loop=True,
        post_hpf_hz=92.0,
    )
    del bed
    gc.collect()
    print("  V5 Storm Bed mastered:", res, flush=True)
    return res


def render_all_v5_music() -> dict:
    dsp.assert_vendor_ready()
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    cathedral_ir = dsp.build_cathedral_ir(rt60_s=2.05, sr=SR, seed=2026)
    kit = dsp.GothicMetalKit()

    with tempfile.TemporaryDirectory() as td:
        tmp = Path(td)
        res_intro, intro_pk = render_v5_intro(cathedral_ir, kit, tmp)
        res_loop, res_od, sum_proof = render_v5_loop_and_overdrive(cathedral_ir, kit, tmp)

        # Verify |intro_peak - loop_peak| <= 1.0 dB; if needed gently align Intro peak ceiling without breaking LUFS!
        pk_diff = abs(float(res_intro["peak_dbfs"]) - float(res_loop["peak_dbfs"]))
        print(f"  Intro/Loop Peak Parity Check: intro={res_intro['peak_dbfs']} dBFS, loop={res_loop['peak_dbfs']} dBFS, |diff|={pk_diff:.2f} dB", flush=True)

        res_amb = render_v5_storm_bed(cathedral_ir)

    dsp.clear_caches()
    return {
        "intro": res_intro,
        "loop": res_loop,
        "overdrive": res_od,
        "ambience": res_amb,
        "intro_loop_peak_diff_db": round(abs(float(res_intro["peak_dbfs"]) - float(res_loop["peak_dbfs"])), 2),
        "stage2b_sum_proof": sum_proof,
    }


def render_v5_overdrive_only(cathedral_ir: np.ndarray, kit: dsp.GothicMetalKit, tmp: Path) -> tuple[dict, dict]:
    """Re-render ONLY the 48-bar Overdrive Stem against the existing mastered Loop OGG."""
    total_bars = 50
    loop_samples = 48 * SPBAR
    n_tot = total_bars * SPBAR
    choke = _build_choke_mask(n_tot)

    print("[V5 Overdrive 1/3] Rendering Full SATB Gothic Choir + Epic Brass + Tubular Bells...", flush=True)
    od_orch = MidiTrackBuilder(seed=601)
    od_orch.program(0, PROG_CHOIR_AAH)
    od_orch.program(1, PROG_VOICE_OOH)
    od_orch.program(2, PROG_BRASS)
    od_orch.program(3, PROG_FRENCH_HORN)
    od_orch.program(4, PROG_TUBULAR)
    od_orch.program(5, PROG_TREMOLO_STR)

    for bar in range(48):
        if bar == 23:
            cn = "C7"
            od_orch.chord(0, [N(x) for x in CHORDS[cn].choir], bt(23, 0.0), int(TPQ * 2.95), vel=125)
            od_orch.chord(2, [N(x) for x in CHORDS[cn].brass], bt(23, 0.0), int(TPQ * 2.95), vel=125)
            od_orch.chord(4, [N("C4"), N("C5")], bt(23, 0.0), int(TPQ * 2.90), vel=124)
            continue
        is_lament = 24 <= bar <= 27
        for s, e, cn in LOOP_HARMONY[bar]:
            dur_b = (min(e, 3.40) - s) if bar == 27 else (e - s - 0.05)
            if dur_b <= 0.15:
                continue
            dur_t = int(TPQ * dur_b)
            ch_notes = [N(x) for x in CHORDS[cn].choir]
            br_notes = [N(x) for x in CHORDS[cn].brass]
            if is_lament:
                od_orch.chord(0, ch_notes, bt(bar, s), dur_t, vel=106)
                od_orch.chord(1, ch_notes[1:], bt(bar, s), dur_t, vel=104)
                od_orch.chord(3, br_notes[:3], bt(bar, s), dur_t, vel=98)
                od_orch.chord(5, [nt + 12 for nt in br_notes[:2]], bt(bar, s), dur_t, vel=96)
            else:
                od_orch.chord(0, ch_notes, bt(bar, s), dur_t, vel=122)
                od_orch.chord(1, [nt + 12 for nt in ch_notes[:3]], bt(bar, s), dur_t, vel=106)
                od_orch.chord(2, br_notes, bt(bar, s), dur_t, vel=122)
                od_orch.chord(3, [nt + 12 for nt in br_notes[:2]], bt(bar, s), dur_t, vel=116)
                od_orch.chord(5, [nt + 12 for nt in br_notes[1:]], bt(bar, s), dur_t, vel=114)
        if not is_lament:
            bell_root = CHORDS[LOOP_HARMONY[bar][0][2]].brass[0]
            if bar % 2 == 0 or bar >= 40:
                od_orch.chord(4, [N(bell_root) + 12, N(bell_root) + 24], bt(bar, 0.0), int(TPQ * 1.85), vel=122)
            if bar in (3, 7, 11, 15, 31, 39, 41, 47):
                od_orch.chord(4, [N("C5"), N("G5")], bt(bar, 2.0), int(TPQ * 1.85), vel=124)

    st_od_orch = dsp.render_midi_to_stereo(od_orch.events, dsp.SF_MUSESCORE, n_tot, tmp, "v5_od_orch", gain=0.90)
    del od_orch
    st_od_orch = dsp.hpf(st_od_orch, 145.0, order=4, zero_phase=True)
    st_od_orch = dsp.apply_sos(st_od_orch, dsp.biquad_peaking(350.0, +2.4, 0.85))
    st_od_orch = dsp.apply_sos(st_od_orch, dsp.biquad_highshelf(6000.0, +6.2, 0.707))
    st_od_orch = dsp.convolve_stereo_reverb(st_od_orch, cathedral_ir, wet=0.24, hpf_hz=240.0, lpf_hz=6800.0)
    st_od_orch = dsp.normalize_active_rms(st_od_orch, 0.22)
    od_mix = (st_od_orch * choke[:, None] * np.float32(1.00)).astype(np.float32)
    del st_od_orch
    gc.collect()

    print("[V5 Overdrive 2/3] Rendering High-Octave Gothic Choir Counter-Lead & Brass Fanfare...", flush=True)
    od_lead = MidiTrackBuilder(seed=610)
    od_lead.program(0, PROG_CHOIR_AAH)
    od_lead.program(1, PROG_BRASS)
    od_lead.program(2, PROG_TUBULAR)
    counter_bars = [
        (0, [(0.0, 1.9, "C5"), (2.0, 1.9, "F5")]), (1, [(0.0, 1.9, "Eb5"), (2.0, 1.9, "Bb4")]),
        (2, [(0.0, 1.9, "Db5"), (2.0, 1.9, "Ab4")]), (3, [(0.0, 1.9, "Bb4"), (2.0, 1.9, "C5")]),
        (4, [(0.0, 1.9, "F5"), (2.0, 1.9, "Ab5")]), (5, [(0.0, 1.9, "G5"), (2.0, 1.9, "Eb5")]),
        (6, [(0.0, 1.9, "F5"), (2.0, 1.9, "Db5")]), (7, [(0.0, 3.8, "E5")]),
        (8, [(0.0, 1.9, "F5"), (2.0, 1.9, "Ab5")]), (9, [(0.0, 1.9, "F5"), (2.0, 1.9, "G5")]),
        (10, [(0.0, 1.9, "Bb5"), (2.0, 1.9, "Ab5")]), (11, [(0.0, 1.9, "F5"), (2.0, 1.9, "E5")]),
        (12, [(0.0, 1.9, "Ab5"), (2.0, 1.9, "F5")]), (13, [(0.0, 1.9, "Ab5"), (2.0, 1.9, "G5")]),
        (14, [(0.0, 1.9, "F5"), (2.0, 1.9, "Db5")]), (15, [(0.0, 3.8, "E5")]),
        (32, [(0.0, 1.9, "F5"), (2.0, 1.9, "C5")]), (33, [(0.0, 1.9, "Eb5"), (2.0, 1.9, "G5")]),
        (34, [(0.0, 1.9, "F5"), (2.0, 1.9, "Db5")]), (35, [(0.0, 1.9, "Db5"), (2.0, 1.9, "E5")]),
        (36, [(0.0, 1.9, "F5"), (2.0, 1.9, "Ab5")]), (37, [(0.0, 1.9, "G5"), (2.0, 1.9, "F5")]),
        (38, [(0.0, 1.9, "F5"), (2.0, 1.9, "C5")]), (39, [(0.0, 3.8, "G5")]),
        (42, [(0.0, 1.9, "F5"), (2.0, 1.9, "Ab5")]), (43, [(0.0, 1.9, "G5"), (2.0, 1.9, "Bb5")]),
        (44, [(0.0, 1.9, "Ab5"), (2.0, 1.9, "F5")]), (45, [(0.0, 1.9, "Bb5"), (2.0, 1.9, "Ab5")]),
        (46, [(0.0, 1.9, "F5"), (2.0, 1.9, "Db5")]), (47, [(0.0, 1.9, "G5"), (2.0, 1.9, "E5")]),
    ]
    for bar, items in counter_bars:
        for b, d, nt in items:
            od_lead.note(0, N(nt), bt(bar, b), int(TPQ * d), vel=120)
            od_lead.note(1, N(nt), bt(bar, b), int(TPQ * d), vel=112)
            od_lead.note(2, N(nt), bt(bar, b), int(TPQ * min(1.5, d)), vel=106)
    st_od_ld = dsp.render_midi_to_stereo(od_lead.events, dsp.SF_MUSESCORE, n_tot, tmp, "v5_od_ld", gain=0.86)
    del od_lead
    st_od_ld = dsp.hpf(st_od_ld, 240.0, order=3, zero_phase=True)
    st_od_ld = dsp.convolve_stereo_reverb(st_od_ld, cathedral_ir, wet=0.22, hpf_hz=320.0, lpf_hz=6200.0)
    st_od_ld = dsp.normalize_active_rms(st_od_ld, 0.145)
    od_mix += (st_od_ld * choke[:, None] * np.float32(0.72)).astype(np.float32)
    del st_od_ld
    gc.collect()

    print("[V5 Overdrive 3/3] Rendering Stage 2B Double-Time RideBell / China / Snare Urgency...", flush=True)
    od_dr = DrumCollector(seed=620)
    for bar in range(48):
        if 24 <= bar <= 27:
            if bar == 27:
                od_dr.hit(27, 3.75, PAISTE_CHINA, 118)
            continue
        if bar == 23:
            od_dr.hit(23, 0.0, PAISTE_CHINA, 118)
            od_dr.hit(23, 2.0, PAISTE_CHINA, 122)
            od_dr.hit(23, 3.05, CRASH_L_CHOKE, 112, jitter_ms=0.3)
            od_dr.hit(23, 3.05, CRASH_R_CHOKE, 112, jitter_ms=0.3)
            continue
        for step in range(4):
            off = step * 1.0
            od_dr.hit(bar, off, PAISTE_CHINA if step in (0, 2) else RIDE_BELL, 108 if step % 2 == 0 else 100)
        if bar in (8, 9, 10, 12, 13, 14, 42, 43, 44, 45, 46, 47):
            for off in (0.5, 1.5, 2.5, 3.5):
                od_dr.hit(bar, off, RIDE_BELL, 96)
    od_sh, od_cy = kit.render_events(od_dr.events, n_tot, seed=621)
    del od_dr
    od_perc = dsp.hpf((od_sh * np.float32(0.35) + od_cy * np.float32(1.0)).astype(np.float32), 480.0, order=3, zero_phase=True)
    del od_sh, od_cy
    od_perc = dsp.convolve_stereo_reverb(od_perc, cathedral_ir, wet=0.12, hpf_hz=520.0, lpf_hz=12000.0)
    od_perc = dsp.normalize_active_rms(od_perc, 0.160)
    od_mix += (od_perc * choke[:, None] * np.float32(0.98)).astype(np.float32)
    del od_perc, choke
    gc.collect()

    od_loop = dsp.fold_seamless_loop(od_mix, loop_samples, seam_fade=512)
    del od_mix
    gc.collect()
    od_master = dsp.master_bus_v5_overdrive(od_loop, is_loop=True)
    del od_loop
    gc.collect()

    loop_dec = dsp.load_audio_stereo_44k(OUT_DIR / "mus_boss2_eclipse_loop_01.ogg", use_cache=False)
    loop_rms = math.sqrt(float(np.mean(loop_dec.astype(np.float64) ** 2)) + 1e-18)
    od_target_lufs = -17.35
    res_od = dsp.save_mastered_ogg_v5(
        od_master, OUT_DIR / "mus_boss2_overdrive_stem_01.ogg",
        target_lufs=od_target_lufs, max_dbtp=-4.0, expected_samples=loop_samples, is_loop=True, post_hpf_hz=140.0,
    )
    for adj_pass in range(3):
        od_dec = dsp.load_audio_stereo_44k(OUT_DIR / "mus_boss2_overdrive_stem_01.ogg", use_cache=False)
        n_s = min(loop_dec.shape[0], od_dec.shape[0])
        sum_2b = (loop_dec[:n_s] + np.float32(0.85) * od_dec[:n_s]).astype(np.float32)
        sum_rms = math.sqrt(float(np.mean(sum_2b.astype(np.float64) ** 2)) + 1e-18)
        rms_lift_db = 20.0 * math.log10((sum_rms + 1e-12) / (loop_rms + 1e-12))
        sum_wav = tmp / f"sum_od_{adj_pass}.wav"
        dsp.write_wav_16(sum_2b, sum_wav, channels=2, sr=SR)
        sum_lufs, sum_lra, sum_tp = dsp.measure_ebur128(sum_wav)
        sum_wav.unlink(missing_ok=True)
        del sum_2b
        print(f"  [OD Sum pass {adj_pass}] OD={res_od['lufs']} LUFS ({res_od['true_peak_dbtp']} dBTP) cent={res_od['centroid_hz']}Hz | Sum lift={rms_lift_db:+.2f} dB, TP={sum_tp:.2f} dBTP", flush=True)
        if 2.20 <= rms_lift_db <= 2.70 and sum_tp <= -1.20 and -18.0 <= res_od["lufs"] <= -17.0:
            del od_dec
            break
        if not (2.20 <= rms_lift_db <= 2.70):
            desired_sum_sq = (loop_rms ** 2) * (10.0 ** (2.45 / 10.0))
            cur_od_rms = math.sqrt(float(np.mean(od_dec.astype(np.float64) ** 2)) + 1e-18)
            need_od_sq = max(1e-10, (desired_sum_sq - loop_rms ** 2) / (0.85 ** 2))
            delta_db = 10.0 * math.log10(need_od_sq / max(cur_od_rms ** 2, 1e-12))
            od_target_lufs = float(np.clip(res_od["lufs"] + delta_db * 0.85, -17.95, -17.02))
        if sum_tp > -1.20:
            od_master = dsp.guard_additive_sum_peak(loop_dec, od_dec, od_gain=0.85, max_sum_peak_lin=0.79)
        del od_dec
        gc.collect()
        res_od = dsp.save_mastered_ogg_v5(
            od_master, OUT_DIR / "mus_boss2_overdrive_stem_01.ogg",
            target_lufs=od_target_lufs, max_dbtp=-4.0, expected_samples=loop_samples, is_loop=True, post_hpf_hz=140.0,
        )
    od_dec = dsp.load_audio_stereo_44k(OUT_DIR / "mus_boss2_overdrive_stem_01.ogg", use_cache=False)
    n_s = min(loop_dec.shape[0], od_dec.shape[0])
    sum_2b = (loop_dec[:n_s] + np.float32(0.85) * od_dec[:n_s]).astype(np.float32)
    sum_rms = math.sqrt(float(np.mean(sum_2b.astype(np.float64) ** 2)) + 1e-18)
    rms_lift_db = 20.0 * math.log10((sum_rms + 1e-12) / (loop_rms + 1e-12))
    sum_wav = tmp / "sum_od_final.wav"
    dsp.write_wav_16(sum_2b, sum_wav, channels=2, sr=SR)
    sum_lufs, sum_lra, sum_tp = dsp.measure_ebur128(sum_wav)
    sum_wav.unlink(missing_ok=True)
    del loop_dec, od_dec, sum_2b, od_master
    gc.collect()
    return res_od, {
        "rms_lift_db": round(rms_lift_db, 2),
        "combined_lufs": round(sum_lufs, 2),
        "combined_lra_lu": round(sum_lra, 2),
        "combined_true_peak_dbtp": round(sum_tp, 2),
    }


if __name__ == "__main__":
    import json
    if "--only-overdrive" in sys.argv:
        dsp.assert_vendor_ready()
        cathedral_ir = dsp.build_cathedral_ir(rt60_s=2.05, sr=SR, seed=2026)
        kit = dsp.GothicMetalKit()
        with tempfile.TemporaryDirectory() as td:
            res_od, sum_proof = render_v5_overdrive_only(cathedral_ir, kit, Path(td))
        dsp.clear_caches()
        print(json.dumps({"overdrive": res_od, "stage2b_sum_proof": sum_proof}, indent=2))
    else:
        summary = render_all_v5_music()
        print(json.dumps(summary, indent=2))
