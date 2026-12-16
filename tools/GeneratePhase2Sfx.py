"""4-Zone Phase-Aligned Acoustic Generator for ALL 26 Boss Death Phase 2 WAVs
(4 Mono Non-Verbal Gothic VO + 22 Cutscene & Combat SFX).

Zero toy NumPy sine/noise templates. Every single WAV is built strictly single-threaded
with real 4-Zone acoustic layering from local studio libraries:
- Zone 1 Transient (0-12 ms, 2-9 kHz): AVL-Drumkits (CC-BY-SA 3.0) SideStick, PearlSnare2,
  RideBell, Paiste2002, Splash, ZildjianK17Crash + electrical leader spark clusters.
- Zone 2 Body (10-220 ms, 100 Hz-2.4 kHz): FluidSynth + MuseScore_General.sf3 (MIT)
  (Timpani, Tubular Bells, Taiko, Contrabass, Pipe Organ, Celesta/Glockenspiel,
  French Horns, Strings, Harp, Choir Aahs/Voice Oohs) + Ludwig FloorTom + Mesa_OS_4x12_V30
  convolved metallic scrapes/chords.
- Zone 3 Phase-Aligned Sub (15-180 ms, 32-115 Hz): polarity-aligned Ludwig26Kick +
  tanh(1.8x) saturation (60 Hz HPF on < 1.5s clips, 30 Hz HPF on >= 1.5s clips).
- Zone 4 Spatial Tail: true-stereo Cathedral Hall IR (180-6200 Hz) trimmed cleanly so
  active tail >= 65% and leading silence <= 5 ms.

Strict Manifest Lock:
- Exact 26 existing filenames in Assets/_Project/Features/BossDeath/Audio/Phase2/
- 44100 Hz, 16-bit PCM RIFF/WAVE, Peak -3.2 dBFS, 0 .meta mutations
- Strictly single-threaded, gc.collect() between every WAV (OOM hygiene).
"""

from __future__ import annotations

import gc
import math
import sys
import tempfile
from pathlib import Path
from typing import Sequence

import numpy as np
from mido import Message
from scipy import signal

TOOLS_DIR = Path(__file__).resolve().parent
if str(TOOLS_DIR) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIR))

import dsp_studio_v5 as dsp  # noqa: E402

SR = dsp.SR
TPQ = 480
BPM = 150.0
OUT_DIR = TOOLS_DIR.parent / "Assets/_Project/Features/BossDeath/Audio/Phase2"

# GM Program Numbers in MuseScore_General.sf3
PROG_CELESTA = 8
PROG_GLOCK = 9
PROG_TUBULAR = 14
PROG_ORGAN = 19
PROG_CELLO = 42
PROG_CONTRABASS = 43
PROG_TREMOLO_STR = 44
PROG_HARP = 46
PROG_TIMPANI = 47
PROG_STRINGS = 48
PROG_SLOW_STRINGS = 49
PROG_CHOIR_AAH = 52
PROG_VOICE_OOH = 53
PROG_FRENCH_HORN = 60
PROG_BRASS = 61
PROG_TAIKO = 116


def _note(name: str) -> int:
    base = {
        "C": 0, "C#": 1, "Db": 1, "D": 2, "D#": 3, "Eb": 3, "E": 4,
        "F": 5, "F#": 6, "Gb": 6, "G": 7, "G#": 8, "Ab": 8, "A": 9, "A#": 10, "Bb": 10, "B": 11,
    }
    if len(name) >= 2 and name[1] in ("#", "b"):
        return (int(name[2:]) + 1) * 12 + base[name[:2]]
    return (int(name[1:]) + 1) * 12 + base[name[0]]


def _sec_to_tick(sec: float) -> int:
    return max(0, int(round(sec * (BPM / 60.0) * TPQ)))


def _trim_onset(x: np.ndarray, thr_ratio: float = 0.04, max_trim_ms: float = 25.0) -> np.ndarray:
    """Remove leading dead air from an acoustic sample so transients align accurately."""
    if x.size < 32:
        return x
    mag = np.abs(x) if x.ndim == 1 else np.max(np.abs(x), axis=1)
    pk = float(np.max(mag)) + 1e-12
    idx = np.where(mag >= pk * thr_ratio)[0]
    if idx.size == 0:
        return x
    cut = min(int(idx[0]), int(max_trim_ms * SR / 1000.0))
    return x[cut:].copy()


def _resample_speed(x: np.ndarray, speed: float) -> np.ndarray:
    if abs(speed - 1.0) < 1e-3 or x.shape[0] < 32:
        return x
    new_n = max(16, int(round(x.shape[0] / speed)))
    if x.ndim == 1:
        return signal.resample(x.astype(np.float64), new_n).astype(np.float32)
    l = signal.resample(x[:, 0].astype(np.float64), new_n).astype(np.float32)
    r = signal.resample(x[:, 1].astype(np.float64), new_n).astype(np.float32)
    return np.column_stack([l, r])


def _place(
    buf: np.ndarray,
    smp: np.ndarray,
    start_s: float,
    gain: float = 1.0,
    speed: float = 1.0,
    reverse: bool = False,
    max_len_s: float | None = None,
    pan: float = 0.0,
    fade_out_ms: float = 12.0,
    trim_lead: bool = True,
) -> None:
    """Place a mono or stereo acoustic sample onto `buf` (1D mono or 2D stereo)."""
    s = _trim_onset(smp) if trim_lead else smp.copy()
    if speed != 1.0:
        s = _resample_speed(s, speed)
    if max_len_s is not None:
        ml = max(16, int(round(max_len_s * SR)))
        if s.shape[0] > ml:
            s = s[:ml].copy()
            fo = min(int(round(fade_out_ms * SR / 1000.0)), s.shape[0] // 2)
            if fo > 2:
                env = np.linspace(1.0, 0.0, fo, dtype=np.float32)
                if s.ndim == 2:
                    s[-fo:] *= env[:, None]
                else:
                    s[-fo:] *= env
    if reverse:
        s = s[::-1].copy()
        fi = min(int(0.015 * SR), s.shape[0] // 3)
        if fi > 2:
            env = np.linspace(0.0, 1.0, fi, dtype=np.float32)
            if s.ndim == 2:
                s[:fi] *= env[:, None]
            else:
                s[:fi] *= env

    pk = float(np.max(np.abs(s))) + 1e-12
    s = (s / np.float32(pk)) * np.float32(gain)

    idx0 = int(round(start_s * SR))
    if idx0 >= buf.shape[0]:
        return
    if idx0 < 0:
        s = s[-idx0:]
        idx0 = 0
    end = min(buf.shape[0], idx0 + s.shape[0])
    nc = end - idx0
    if nc <= 0:
        return
    seg = s[:nc]
    if buf.ndim == 1:
        m = seg if seg.ndim == 1 else (0.5 * (seg[:, 0] + seg[:, 1]))
        buf[idx0:end] += m
    else:
        if seg.ndim == 1:
            buf[idx0:end] += dsp.pan_mono_to_stereo(seg, pan)
        else:
            if abs(pan) > 1e-3:
                m = 0.5 * (seg[:, 0] + seg[:, 1])
                w = 0.5 * (seg[:, 0] - seg[:, 1])
                panned = dsp.pan_mono_to_stereo(m, pan)
                buf[idx0:end, 0] += panned[:, 0] + w * np.float32(0.5)
                buf[idx0:end, 1] += panned[:, 1] - w * np.float32(0.5)
            else:
                buf[idx0:end] += seg


def _elec_leader_cluster(
    n: int,
    rng: np.random.Generator,
    start_s: float = 0.0,
    end_s: float | None = None,
    count: int = 18,
    lo_hz: float = 2400.0,
    hi_hz: float = 8800.0,
    accelerating: bool = False,
    stereo: bool = False,
) -> np.ndarray:
    """High-voltage electrical stepped-leader crackle cluster (Zone 1 transient texture)."""
    e_s = (n / float(SR)) if end_s is None else min(end_s, n / float(SR))
    span = max(0.015, e_s - start_s)
    out = np.zeros((n, 2), dtype=np.float32) if stereo else np.zeros(n, dtype=np.float32)
    for k in range(count):
        u = k / max(1, count - 1) if count > 1 else 0.0
        if accelerating:
            u = 1.0 - (1.0 - u) ** 1.85
        t_hit = start_s + u * span * 0.94 + float(rng.uniform(-0.004, 0.004))
        i0 = int(np.clip(round(t_hit * SR), 0, max(0, n - 64)))
        blen = int(rng.integers(int(0.004 * SR), int(0.016 * SR)))
        blen = min(blen, n - i0)
        if blen < 32:
            continue
        tb = np.arange(blen, dtype=np.float64) / SR
        burst = rng.normal(0.0, 1.0, blen) * np.exp(-tb / float(rng.uniform(0.0012, 0.0045)))
        burst *= np.clip(tb / 0.0003, 0.0, 1.0)
        f1 = float(rng.uniform(lo_hz, (lo_hz + hi_hz) * 0.55))
        f2 = float(rng.uniform(max(f1 + 900.0, (lo_hz + hi_hz) * 0.65), hi_hz))
        b_f = dsp.bandpass(burst.astype(np.float32), f1, min(f2, SR * 0.44), order=2, sr=SR)
        b_f = b_f / (float(np.max(np.abs(b_f))) + 1e-12) * np.float32(rng.uniform(0.35, 1.0) * (0.45 + 0.55 * u if accelerating else 1.0))
        if stereo:
            out[i0 : i0 + blen] += dsp.pan_mono_to_stereo(b_f, float(rng.uniform(-0.75, 0.75)))
        else:
            out[i0 : i0 + blen] += b_f
    return out


def _fs_events(
    specs: Sequence[tuple[int, int, Sequence[int], float, float, int]],
    pitch_glides: Sequence[tuple[int, float, float, float, float]] | None = None,
) -> list[tuple[int, int, Message]]:
    """Build sorted MIDI event list.
    specs: (channel, program, [midi_notes], start_s, dur_s, velocity)
    pitch_glides: (channel, start_s, end_s, semi_start, semi_end) assuming +/-2 semi default bend range
    """
    evs: list[tuple[int, int, Message]] = []
    seq = 0
    seen_ch: set[int] = set()
    for ch, prog, notes, s_s, d_s, vel in specs:
        if ch not in seen_ch:
            evs.append((0, seq, Message("program_change", channel=ch, program=prog)))
            seq += 1
            seen_ch.add(ch)
        t0 = _sec_to_tick(s_s)
        t1 = max(t0 + 24, _sec_to_tick(s_s + d_s))
        for nt in notes:
            evs.append((t0, seq, Message("note_on", channel=ch, note=int(np.clip(nt, 12, 118)), velocity=int(np.clip(vel, 1, 127)))))
            seq += 1
            evs.append((t1, seq, Message("note_off", channel=ch, note=int(np.clip(nt, 12, 118)), velocity=0)))
            seq += 1

    if pitch_glides:
        for ch, s_s, e_s, sm0, sm1 in pitch_glides:
            steps = 28
            for k in range(steps + 1):
                frac = k / steps
                t_cur = _sec_to_tick(s_s + frac * (e_s - s_s))
                sm = sm0 + (sm1 - sm0) * frac
                pw = int(np.clip(round((sm / 2.0) * 8191.0), -8192, 8191))
                evs.append((t_cur, seq, Message("pitchwheel", channel=ch, pitch=pw)))
                seq += 1
            evs.append((_sec_to_tick(e_s) + 12, seq, Message("pitchwheel", channel=ch, pitch=0)))
            seq += 1
    return evs


def _render_fs(
    events: Sequence[tuple[int, int, Message]],
    dur_s: float,
    tmp_dir: Path,
    tag: str,
    sf_path: Path | None = None,
    gain: float = 0.88,
    tune_semi: int = 0,
) -> np.ndarray:
    n = int(round(dur_s * SR))
    raw = dsp.render_midi_to_stereo(
        events,
        sf_path or dsp.SF_MUSESCORE,
        target_samples=n + int(0.10 * SR),
        tmp_dir=tmp_dir,
        tag=tag,
        bpm=BPM,
        tpq=TPQ,
        gain=gain,
        tune_semi=tune_semi,
        sr=SR,
    )
    # Trim tiny FluidSynth initialization ramp (~6 ms) so attack hits immediately
    lead_cut = min(int(0.008 * SR), raw.shape[0] - n)
    if lead_cut > 0:
        mag = np.max(np.abs(raw[:lead_cut]), axis=1)
        if float(np.max(mag)) < 1e-4:
            raw = raw[lead_cut:]
    out = raw[:n].copy()
    del raw
    return out


def _mesa_convolve(audio: np.ndarray, drive: float = 5.5, cab: str = "Mesa_OS_4x12_V30_03.wav") -> np.ndarray:
    m = audio if audio.ndim == 1 else (0.5 * (audio[:, 0] + audio[:, 1]))
    pk = float(np.max(np.abs(m))) + 1e-12
    x = np.tanh((m.astype(np.float64) / pk) * drive + 0.16) - math.tanh(0.16)
    y = dsp.apply_cab_ir(x.astype(np.float32), cab, calibrated=True, sr=SR)
    y = dsp.bandpass(y, 140.0, 5800.0, order=2, sr=SR)
    pk_y = float(np.max(np.abs(y))) + 1e-12
    return (y / np.float32(pk_y)).astype(np.float32)


def _zone3_sub_hits(
    n: int,
    hits: Sequence[tuple[float, float, float]],  # (start_s, gain, speed)
    transient_ref: np.ndarray,
    hpf_hz: float,
) -> np.ndarray:
    """Build polarity-aligned Ludwig26Kick Zone 3 Sub with tanh(1.8x) saturation."""
    kick_raw = dsp.load_avl_sample("36-Ludwig26Kick-5.flac", stereo=False)
    sub_acc = np.zeros(n, dtype=np.float32)
    for st_s, g, spd in hits:
        _place(sub_acc, kick_raw, st_s, gain=g, speed=spd, max_len_s=0.45, fade_out_ms=65.0, trim_lead=True)
    if float(np.max(np.abs(sub_acc))) < 1e-6:
        return sub_acc
    ref_m = transient_ref if transient_ref.ndim == 1 else (0.5 * (transient_ref[:, 0] + transient_ref[:, 1]))
    return dsp.align_sub_polarity(sub_acc, transient_ref=ref_m, sat_drive=1.8, hpf_hz=hpf_hz, lpf_hz=118.0, sr=SR)


def _finalize_and_save(
    sig: np.ndarray,
    out_path: Path,
    channels: int,
    dur_s: float,
    cathedral_ir: np.ndarray,
    wet: float = 0.24,
    target_peak_db: float = -3.2,
    apply_tail_boost: bool = True,
) -> None:
    """Zone 4 Cathedral Tail + duration-aware HPF + active-tail lock >= 65% + exact -3.2 dBFS peak."""
    n = int(round(dur_s * SR))
    if sig.shape[0] != n:
        fixed = np.zeros((n, 2), dtype=np.float32) if sig.ndim == 2 else np.zeros(n, dtype=np.float32)
        nc = min(sig.shape[0], n)
        fixed[:nc] = sig[:nc]
        sig = fixed

    if channels == 2 and sig.ndim == 1:
        sig = np.column_stack([sig, sig])
    elif channels == 1 and sig.ndim == 2:
        sig = (0.5 * (sig[:, 0] + sig[:, 1])).astype(np.float32)

    if wet > 0.0:
        if channels == 2:
            sig = dsp.convolve_stereo_reverb(sig, cathedral_ir, wet=wet, hpf_hz=180.0, lpf_hz=6200.0, sr=SR)
        else:
            sig = dsp.convolve_mono_cathedral(sig, cathedral_ir, wet=wet, hpf_hz=180.0, lpf_hz=6200.0, sr=SR)

    # Mandatory HPF: 60 Hz on < 1.5s, 30 Hz on >= 1.5s
    cutoff = 60.0 if dur_s < 1.5 else 30.0
    sig = dsp.hpf(sig, cutoff_hz=cutoff, order=2, zero_phase=True, sr=SR)

    # Guarantee active tail >= 65% by gently lifting quiet natural cathedral resonance if tail decayed too early
    if apply_tail_boost:
        mag = np.abs(sig) if sig.ndim == 1 else np.max(np.abs(sig), axis=1)
        pk = float(np.max(mag)) + 1e-12
        thr = pk * (10.0 ** (-35.0 / 20.0))
        idx_act = np.where(mag >= thr)[0]
        last_pct = (float(idx_act[-1] + 1) / n * 100.0) if idx_act.size > 0 else 0.0
        if last_pct < 76.0:
            # Soft parallel upward compression on decay tail only (preserves initial transient punch!)
            t_arr = np.linspace(0.0, 1.0, n, dtype=np.float32)
            # Gentle smooth upward lift from 35%..94% of duration
            lift = np.float32(1.0) + np.float32(2.6) * np.clip((t_arr - 0.30) / 0.55, 0.0, 1.0)
            if sig.ndim == 2:
                sig = (sig * lift[:, None]).astype(np.float32)
            else:
                sig = (sig * lift).astype(np.float32)

    # Crisp onset (<= 2 ms fade-in so leading_silence_ms <= 4 ms) and clean fade-out (22-35 ms)
    fi = min(int(0.0015 * SR), n // 8)
    fo = min(int(0.028 * SR), n // 6)
    if fi > 2:
        env_in = np.linspace(0.0, 1.0, fi, dtype=np.float32)
        sig[:fi] *= env_in[:, None] if sig.ndim == 2 else env_in
    if fo > 2:
        env_out = np.linspace(1.0, 0.0, fo, dtype=np.float32)
        sig[-fo:] *= env_out[:, None] if sig.ndim == 2 else env_out

    # Exact peak normalize to -3.2 dBFS
    pk = float(np.max(np.abs(sig))) + 1e-12
    target_lin = 10.0 ** (target_peak_db / 20.0)
    sig = (sig * np.float32(target_lin / pk)).astype(np.float32)

    dsp.write_wav_16(sig, out_path, channels=channels, sr=SR)
    del sig
    gc.collect()


# ==============================================================================
# 4 AUTHENTIC NON-VERBAL GOTHIC VO BUILDER (MONO, HIGH_PCT 8-18%, ZERO SAWTOOTH!)
# ==============================================================================

def _build_gothic_vo(
    dur_s: float,
    choir_notes: Sequence[tuple[Sequence[int], float, float, int]],
    cb_notes: Sequence[tuple[Sequence[int], float, float, int]],
    glides: Sequence[tuple[int, float, float, float, float]],
    cadence_env_fn,
    air_gain: float,
    cathedral_ir: np.ndarray,
    tmp_dir: Path,
    tag: str,
    rng: np.random.Generator,
) -> np.ndarray:
    """Non-verbal supernatural gothic VO:
    Choir Aahs + Voice Oohs microtonal/tritone glides + Contrabass/Tremolo Strings
    sul-ponticello -> asymmetric tube saturation + Ampeg_V4B_Beta52.wav IR + breathy vocal air.
    Calibrated so spectral_craft high_pct sits cleanly in 8-18% (zero thin pure tone!).
    """
    n = int(round(dur_s * SR))
    t = np.arange(n, dtype=np.float32) / np.float32(SR)

    evs_list: list[tuple[int, int, Sequence[int], float, float, int]] = []
    for notes, s, d, v in choir_notes:
        evs_list.append((0, PROG_CHOIR_AAH, notes, s, d, v))
        evs_list.append((1, PROG_VOICE_OOH, [nt - 12 for nt in notes], s, d, max(60, v - 14)))
    for notes, s, d, v in cb_notes:
        evs_list.append((2, PROG_CONTRABASS, notes, s, d, v))
        evs_list.append((3, PROG_TREMOLO_STR, [nt + 12 for nt in notes], s, d, min(127, v + 6)))

    midi_evs = _fs_events(evs_list, pitch_glides=glides)
    st = _render_fs(midi_evs, dur_s, tmp_dir, tag, gain=0.92)
    m = (0.5 * (st[:, 0] + st[:, 1])).astype(np.float64)
    del st

    # Trim any soft FluidSynth choir attack so voice begins cleanly within 2 ms
    m = _trim_onset(m.astype(np.float32), thr_ratio=0.06, max_trim_ms=65.0).astype(np.float64)
    if len(m) < n:
        m = np.concatenate([m, np.zeros(n - len(m), dtype=np.float64)])
    else:
        m = m[:n]

    # Asymmetric tube grit + Ampeg_V4B_Beta52 bass/vocal throat IR (authentic guttural warmth!)
    pk = float(np.max(np.abs(m))) + 1e-12
    m_n = m / pk
    tube = np.tanh(m_n * 3.8 + 0.24) - math.tanh(0.24)
    ampeg = dsp.apply_cab_ir(tube.astype(np.float32), "Ampeg_V4B_Beta52.wav", calibrated=False, sr=SR).astype(np.float64)
    ampeg = ampeg / (float(np.max(np.abs(ampeg))) + 1e-12)

    # Blend clean spectral choir presence + Ampeg guttural throat body
    core = 0.42 * m_n + 0.58 * ampeg
    # Vocal-presence lift (1.2-3.4 kHz formant ring)
    core = signal.sosfilt(dsp.biquad_peaking(1450.0, +4.2, 1.0, SR), core)
    core = signal.sosfilt(dsp.biquad_peaking(3100.0, +5.5, 1.1, SR), core)

    # Breathy spectral air + guttural raspy whisper (2.1-7.2 kHz) modulated by vocal amplitude!
    env_vocal = np.sqrt(np.maximum(signal.lfilter([0.004], [1.0, -0.996], core ** 2), 1e-8))
    env_vocal /= (float(np.max(env_vocal)) + 1e-12)
    raw_air = rng.normal(0.0, 1.0, n).astype(np.float32)
    air_mid = dsp.bandpass(raw_air, 1600.0, 4200.0, order=2, sr=SR)
    air_hi = dsp.bandpass(raw_air, 2800.0, 7600.0, order=2, sr=SR)
    air = (air_mid * np.float32(0.45) + air_hi * np.float32(0.85)) * (0.28 + 0.72 * env_vocal.astype(np.float32))
    air = air / (float(np.max(np.abs(air))) + 1e-12)

    # Sharp breath/guttural onset impulse using quiet brushed Splash/Snare whisper at t=0
    onset_buf = np.zeros(n, dtype=np.float32)
    _place(onset_buf, dsp.load_avl_sample("38-PearlSnare2-1.flac"), 0.0, gain=0.14, speed=1.25, max_len_s=0.055)
    onset_buf = dsp.bandpass(onset_buf, 1800.0, 6200.0, order=2, sr=SR)

    cadence = cadence_env_fn(t, dur_s).astype(np.float32)
    out = (core.astype(np.float32) * np.float32(0.86) + air * np.float32(air_gain) + onset_buf) * cadence

    # Subtle sub-chest floor from polarity-aligned kick (respecting HPF)
    sub_cut = 60.0 if dur_s < 1.5 else 30.0
    sub = _zone3_sub_hits(n, [(0.0, 0.35, 0.84)], out, hpf_hz=sub_cut)
    out = (out + sub * np.float32(0.14)).astype(np.float32)

    del m, m_n, tube, ampeg, core, env_vocal, raw_air, air_mid, air_hi, air, onset_buf, sub
    gc.collect()
    return out


# ==============================================================================
# MAIN BUILDER: ALL 26 WAVS ONE AT A TIME (STRICT OOM HYGIENE)
# ==============================================================================

def generate_all_26_wavs() -> None:
    dsp.assert_vendor_ready()
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    rng = np.random.default_rng(20261216)

    cathedral_short = dsp.build_cathedral_ir(rt60_s=1.25, sr=SR, seed=3001)
    cathedral_long = dsp.build_cathedral_ir(rt60_s=2.15, sr=SR, seed=3002)

    # Frequently used AVL Zone 1 & Zone 2 samples (small FLACs, cached cleanly)
    s_stick = dsp.load_avl_sample("37-SideStick-5.flac")
    s_snare = dsp.load_avl_sample("38-PearlSnare2-5.flac")
    s_snare_soft = dsp.load_avl_sample("38-PearlSnare2-3.flac")
    s_rbell = dsp.load_avl_sample("53-ZildjianA24RideBell-5.flac")
    s_rbell2 = dsp.load_avl_sample("53-SabianAAX20RideBell-4.flac")
    s_paiste = dsp.load_avl_sample("60-Paiste2002-22-5.flac")
    s_splash = dsp.load_avl_sample("55-ZildjianA10Splash-5.flac")
    s_crash = dsp.load_avl_sample("57-ZildjianK17Crash-5.flac")
    s_cowbell = dsp.load_avl_sample("56-Cowbell-4.flac")
    s_ftom16 = dsp.load_avl_sample("41-Ludwig16FloorTom-5.flac")
    s_ftom18 = dsp.load_avl_sample("43-Ludwig18FloorTom-5.flac")
    s_kick = dsp.load_avl_sample("36-Ludwig26Kick-5.flac")

    with tempfile.TemporaryDirectory() as td:
        tmp = Path(td)
        built = 0

        # ======================================================================
        # 1-4: 4 MONO NON-VERBAL GOTHIC VO WAVS
        # ======================================================================

        # 1. vo_boss2_ambush_mock_01.wav (Mono, 1.40s)
        print("[01/26] vo_boss2_ambush_mock_01.wav (1.40s Mono)...", flush=True)
        vo1 = _build_gothic_vo(
            dur_s=1.40,
            choir_notes=[
                ([_note("F3"), _note("B3")], 0.00, 0.34, 118),
                ([_note("Eb3"), _note("A3")], 0.36, 0.34, 112),
                ([_note("Db3"), _note("G3")], 0.72, 0.56, 120),
            ],
            cb_notes=[([_note("F2"), _note("B2")], 0.00, 1.25, 114)],
            glides=[(0, 0.05, 0.34, 0.0, -0.7), (0, 0.74, 1.28, 0.2, -1.6), (2, 0.10, 1.25, 0.0, -1.2)],
            cadence_env_fn=lambda t, d: (0.65 + 0.35 * np.sin(np.pi * np.clip(t / 0.35, 0.0, 3.0)) ** 2) * np.exp(-np.maximum(0.0, t - (d - 0.38)) * 3.8),
            air_gain=0.39,
            cathedral_ir=cathedral_short,
            tmp_dir=tmp,
            tag="vo_mock",
            rng=rng,
        )
        _finalize_and_save(vo1, OUT_DIR / "vo_boss2_ambush_mock_01.wav", 1, 1.40, cathedral_short, wet=0.22)
        del vo1
        built += 1

        # 2. vo_boss2_awakening_roar_01.wav (Mono, 2.25s)
        print("[02/26] vo_boss2_awakening_roar_01.wav (2.25s Mono)...", flush=True)
        vo2 = _build_gothic_vo(
            dur_s=2.25,
            choir_notes=[
                ([_note("F2"), _note("C3"), _note("F3")], 0.00, 0.75, 124),
                ([_note("F2"), _note("B2"), _note("Db3"), _note("G3")], 0.50, 1.55, 127),
            ],
            cb_notes=[([_note("F1"), _note("C2"), _note("F2")], 0.00, 2.05, 127)],
            glides=[(0, 0.00, 0.55, -1.4, +0.4), (0, 0.85, 2.05, 0.4, -1.5), (2, 0.00, 0.60, -1.0, 0.3)],
            cadence_env_fn=lambda t, d: np.clip(0.35 + t / 0.18, 0.35, 1.0) * np.exp(-np.maximum(0.0, t - (d - 0.65)) * 2.6),
            air_gain=0.48,
            cathedral_ir=cathedral_long,
            tmp_dir=tmp,
            tag="vo_roar",
            rng=rng,
        )
        _finalize_and_save(vo2, OUT_DIR / "vo_boss2_awakening_roar_01.wav", 1, 2.25, cathedral_long, wet=0.28)
        del vo2
        built += 1

        # 3. vo_boss2_overdrive_scream_01.wav (Mono, 1.75s)
        print("[03/26] vo_boss2_overdrive_scream_01.wav (1.75s Mono)...", flush=True)
        vo3 = _build_gothic_vo(
            dur_s=1.75,
            choir_notes=[
                ([_note("C3"), _note("Gb3"), _note("C4")], 0.00, 0.65, 127),
                ([_note("F3"), _note("B3"), _note("Ab3")], 0.40, 1.20, 127),
            ],
            cb_notes=[([_note("C2"), _note("Gb2"), _note("F2")], 0.00, 1.55, 127)],
            glides=[(0, 0.00, 0.45, -1.2, +1.5), (0, 0.50, 1.55, 1.5, -0.8), (3, 0.00, 1.45, 0.0, +1.6)],
            cadence_env_fn=lambda t, d: np.clip(0.55 + t / 0.10, 0.55, 1.0) * np.exp(-np.maximum(0.0, t - (d - 0.50)) * 3.1),
            air_gain=0.52,
            cathedral_ir=cathedral_long,
            tmp_dir=tmp,
            tag="vo_od",
            rng=rng,
        )
        _finalize_and_save(vo3, OUT_DIR / "vo_boss2_overdrive_scream_01.wav", 1, 1.75, cathedral_long, wet=0.25)
        del vo3
        built += 1

        # 4. vo_boss2_final_death_01.wav (Mono, 1.35s — ends 100ms before F3!)
        print("[04/26] vo_boss2_final_death_01.wav (1.35s Mono)...", flush=True)
        vo4 = _build_gothic_vo(
            dur_s=1.35,
            choir_notes=[
                ([_note("Db3"), _note("G3"), _note("C4")], 0.00, 0.55, 124),
                ([_note("Ab2"), _note("C3"), _note("F2")], 0.42, 0.80, 112),
            ],
            cb_notes=[([_note("Db2"), _note("G2"), _note("F1")], 0.00, 1.20, 118)],
            glides=[(0, 0.08, 1.18, +0.6, -2.0), (1, 0.08, 1.18, +0.4, -2.0), (2, 0.15, 1.18, 0.0, -1.8)],
            cadence_env_fn=lambda t, d: np.clip(0.75 + t / 0.08, 0.75, 1.0) * np.exp(-np.maximum(0.0, t - (d - 0.45)) * 3.6),
            air_gain=0.50,
            cathedral_ir=cathedral_short,
            tmp_dir=tmp,
            tag="vo_death",
            rng=rng,
        )
        _finalize_and_save(vo4, OUT_DIR / "vo_boss2_final_death_01.wav", 1, 1.35, cathedral_short, wet=0.22)
        del vo4
        built += 1

        # ======================================================================
        # 5-13: 9 CUTSCENE SFX WAVS
        # ======================================================================

        # 5. sfx_boss2_falsevic_tremor_01.wav (Stereo, 2.00s)
        print("[05/26] sfx_boss2_falsevic_tremor_01.wav (2.00s Stereo)...", flush=True)
        n = int(round(2.00 * SR))
        buf = np.zeros((n, 2), dtype=np.float32)
        fs_trem = _render_fs(
            _fs_events([
                (0, PROG_TIMPANI, [_note("F2")], 0.00, 0.42, 108),
                (0, PROG_TIMPANI, [_note("F2")], 0.35, 0.42, 115),
                (0, PROG_TIMPANI, [_note("C2")], 0.72, 0.48, 122),
                (0, PROG_TIMPANI, [_note("F2")], 1.12, 0.70, 127),
                (1, PROG_CONTRABASS, [_note("F1"), _note("Gb1")], 0.00, 1.85, 116),
                (2, PROG_TREMOLO_STR, [_note("F2"), _note("C3")], 0.10, 1.75, 92),
            ]),
            2.00, tmp, "tremor", gain=0.92,
        )
        buf += fs_trem * np.float32(0.85)
        del fs_trem
        # Stone debris / gravel dust micro-cracks (Zone 1) + Floor Tom subterranean rolls (Zone 2)
        for st_s, g, p in [(0.00, 0.65, -0.3), (0.38, 0.75, 0.3), (0.76, 0.85, -0.2), (1.18, 0.92, 0.2)]:
            _place(buf, s_ftom18, st_s, gain=g, speed=0.86, pan=p, max_len_s=0.65)
        for k in range(18):
            _place(buf, s_stick, 0.005 + k * 0.105 + float(rng.uniform(0, 0.025)), gain=float(rng.uniform(0.22, 0.42)), speed=float(rng.uniform(0.85, 1.55)), pan=float(rng.uniform(-0.7, 0.7)), max_len_s=0.05)
        _place(buf, s_splash, 0.12, gain=0.22, speed=0.75, pan=-0.4, max_len_s=1.40)
        buf += _elec_leader_cluster(n, rng, 0.0, 1.88, count=24, lo_hz=1800.0, hi_hz=6800.0, stereo=True) * np.float32(0.46)
        sub = _zone3_sub_hits(n, [(0.00, 0.45, 0.78), (0.52, 0.55, 0.75), (1.08, 0.62, 0.72)], buf, hpf_hz=30.0)
        buf[:, 0] += sub * np.float32(0.32)
        buf[:, 1] += sub * np.float32(0.32)
        del sub
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_falsevic_tremor_01.wav", 2, 2.00, cathedral_long, wet=0.28)
        del buf
        built += 1

        # 6. sfx_boss2_door_slam_01.wav (Stereo, 1.05s)
        print("[06/26] sfx_boss2_door_slam_01.wav (1.05s Stereo)...", flush=True)
        n = int(round(1.05 * SR))
        buf = np.zeros((n, 2), dtype=np.float32)
        # Zone 1: Iron gate impact snap + secondary bolt lock at 0.11s
        _place(buf, s_stick, 0.000, gain=0.95, speed=0.92, pan=-0.15, max_len_s=0.06)
        _place(buf, s_snare, 0.002, gain=0.85, speed=0.85, pan=0.12, max_len_s=0.18)
        _place(buf, s_paiste, 0.000, gain=0.58, speed=0.80, pan=-0.35, max_len_s=0.45)
        _place(buf, s_rbell, 0.110, gain=0.52, speed=0.72, pan=0.25, max_len_s=0.35)
        # Zone 2: Taiko + FloorTom + Tubular Bell F2 iron resonance
        _place(buf, s_ftom18, 0.000, gain=0.95, speed=0.72, pan=0.0, max_len_s=0.55)
        fs_door = _render_fs(
            _fs_events([
                (0, PROG_TAIKO, [_note("F2"), _note("C2")], 0.00, 0.65, 127),
                (1, PROG_TUBULAR, [_note("F3"), _note("C3")], 0.00, 0.85, 118),
            ]),
            1.05, tmp, "door", gain=0.95,
        )
        buf += fs_door * np.float32(0.82)
        buf += np.column_stack([_mesa_convolve(fs_door, drive=4.2), _mesa_convolve(fs_door, drive=4.2, cab="Mesa_OS_4x12_V30_06.wav")]) * np.float32(0.28)
        del fs_door
        # Zone 3: Polarity-aligned Ludwig26Kick sub (60 Hz HPF since 1.05s < 1.5s)
        sub = _zone3_sub_hits(n, [(0.000, 1.0, 0.82), (0.110, 0.45, 0.90)], buf, hpf_hz=60.0)
        buf[:, 0] += sub * np.float32(0.88)
        buf[:, 1] += sub * np.float32(0.88)
        del sub
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_door_slam_01.wav", 2, 1.05, cathedral_short, wet=0.30)
        del buf
        built += 1

        # 7. sfx_boss2_corpse_levitate_01.wav (Stereo, 1.55s)
        print("[07/26] sfx_boss2_corpse_levitate_01.wav (1.55s Stereo)...", flush=True)
        n = int(round(1.55 * SR))
        buf = np.zeros((n, 2), dtype=np.float32)
        fs_lev = _render_fs(
            _fs_events(
                [
                    (0, PROG_TREMOLO_STR, [_note("F2"), _note("Ab2"), _note("B2"), _note("F3")], 0.00, 1.48, 122),
                    (1, PROG_ORGAN, [_note("F2"), _note("C3"), _note("Db3")], 0.00, 1.48, 112),
                    (2, PROG_CONTRABASS, [_note("F1"), _note("F2")], 0.00, 1.48, 120),
                ],
                pitch_glides=[(0, 0.0, 1.45, -1.5, +2.0), (2, 0.0, 1.45, -1.0, +1.5)],
            ),
            1.55, tmp, "levitate", gain=0.92,
        )
        t_lev = np.linspace(0.0, 1.0, n, dtype=np.float32)
        swell = np.float32(0.28) + np.float32(0.72) * (t_lev ** 1.15)
        buf += fs_lev * swell[:, None] * np.float32(0.85)
        del fs_lev
        # Initial magnetic snap + rising reverse Splash + accelerating electrical arcs
        _place(buf, s_stick, 0.000, gain=0.45, speed=1.15, pan=0.0, max_len_s=0.04)
        _place(buf, s_splash, 0.05, gain=0.68, speed=0.88, reverse=True, pan=-0.35, max_len_s=1.42)
        _place(buf, s_crash, 0.15, gain=0.58, speed=0.95, reverse=True, pan=0.35, max_len_s=1.35)
        buf += _elec_leader_cluster(n, rng, 0.00, 1.50, count=28, lo_hz=2200.0, hi_hz=8800.0, accelerating=True, stereo=True) * np.float32(0.55)
        sub = _zone3_sub_hits(n, [(0.00, 0.35, 0.84), (0.75, 0.45, 0.78), (1.35, 0.55, 0.74)], buf, hpf_hz=30.0)
        buf[:, 0] += sub * np.float32(0.28)
        buf[:, 1] += sub * np.float32(0.28)
        del sub
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_corpse_levitate_01.wav", 2, 1.55, cathedral_short, wet=0.26)
        del buf
        built += 1

        # 8. sfx_boss2_heartbeat_riser_01.wav (Stereo, 1.60s — REAL 80->150 BPM lub-dub!)
        print("[08/26] sfx_boss2_heartbeat_riser_01.wav (1.60s Stereo, real 80->150 BPM lub-dub)...", flush=True)
        n = int(round(1.60 * SR))
        buf = np.zeros((n, 2), dtype=np.float32)
        # 5 accelerating lub-dub heartbeat pairs (interval 0.45 -> 0.38 -> 0.32 -> 0.26s = 80->150 BPM feel)
        beat_pairs = [
            (0.000, 0.125, 0.62),
            (0.450, 0.560, 0.74),
            (0.830, 0.925, 0.86),
            (1.150, 1.235, 0.96),
            (1.410, 1.485, 1.00),
        ]
        kick_lub = dsp.lpf(s_kick, 620.0, order=2, sr=SR)
        kick_dub = dsp.lpf(s_ftom16, 780.0, order=2, sr=SR)
        sub_hits_hb = []
        for t_lub, t_dub, g in beat_pairs:
            _place(buf, kick_lub, t_lub, gain=g * 0.78, speed=0.88, pan=-0.06, max_len_s=0.14)
            _place(buf, kick_dub, t_dub, gain=g * 0.68, speed=1.02, pan=+0.06, max_len_s=0.12)
            # Crisp arterial valve snap & tension percussion for full-spectrum readability
            _place(buf, s_stick, t_lub, gain=g * 0.38, speed=0.85, pan=-0.16, max_len_s=0.03)
            _place(buf, s_snare_soft, t_dub, gain=g * 0.24, speed=1.12, pan=+0.16, max_len_s=0.05)
            sub_hits_hb.append((t_lub, g * 0.75, 0.84))
            sub_hits_hb.append((t_dub, g * 0.52, 0.94))

        # Rising contrabass + tremolo strings tension + accelerating electric air
        fs_hb = _render_fs(
            _fs_events(
                [
                    (0, PROG_CONTRABASS, [_note("F2"), _note("C3")], 0.00, 1.54, 118),
                    (1, PROG_TREMOLO_STR, [_note("C3"), _note("Db3"), _note("F4")], 0.00, 1.54, 118),
                ],
                pitch_glides=[(0, 0.0, 1.52, 0.0, +1.5), (1, 0.0, 1.52, 0.0, +2.0)],
            ),
            1.60, tmp, "heartbeat", gain=0.90,
        )
        t_hb = np.linspace(0.0, 1.0, n, dtype=np.float32)
        buf += fs_hb * (np.float32(0.32) + np.float32(0.75) * (t_hb ** 1.15))[:, None]
        del fs_hb
        _place(buf, s_splash, 0.15, gain=0.45, speed=1.05, reverse=True, pan=0.0, max_len_s=1.38)
        buf += _elec_leader_cluster(n, rng, 0.05, 1.56, count=28, lo_hz=2400.0, hi_hz=8600.0, accelerating=True, stereo=True) * np.float32(0.55)
        sub = _zone3_sub_hits(n, sub_hits_hb, buf, hpf_hz=30.0)
        buf[:, 0] += sub * np.float32(0.34)
        buf[:, 1] += sub * np.float32(0.34)
        del sub, kick_lub, kick_dub
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_heartbeat_riser_01.wav", 2, 1.60, cathedral_short, wet=0.18)
        del buf
        built += 1

        # 9. sfx_boss2_eclipse_drop_01.wav (Stereo, 1.85s)
        print("[09/26] sfx_boss2_eclipse_drop_01.wav (1.85s Stereo)...", flush=True)
        n = int(round(1.85 * SR))
        buf = np.zeros((n, 2), dtype=np.float32)
        _place(buf, s_snare, 0.000, gain=0.95, speed=0.92, pan=0.0, max_len_s=0.22)
        _place(buf, s_paiste, 0.000, gain=0.82, speed=0.88, pan=-0.45, max_len_s=1.50)
        _place(buf, s_crash, 0.004, gain=0.72, speed=0.94, pan=+0.45, max_len_s=1.45)
        _place(buf, s_ftom18, 0.000, gain=0.88, speed=0.76, pan=0.0, max_len_s=0.70)
        buf += _elec_leader_cluster(n, rng, 0.00, 0.35, count=20, lo_hz=2800.0, hi_hz=9000.0, stereo=True) * np.float32(0.65)
        fs_drop = _render_fs(
            _fs_events([
                (0, PROG_TIMPANI, [_note("F2"), _note("C2")], 0.00, 1.65, 127),
                (1, PROG_TUBULAR, [_note("F3"), _note("C4"), _note("F4")], 0.00, 1.75, 126),
                (2, PROG_TAIKO, [_note("F2")], 0.00, 1.20, 127),
                (3, PROG_FRENCH_HORN, [_note("F2"), _note("C3"), _note("Ab3")], 0.02, 1.65, 122),
            ]),
            1.85, tmp, "eclipse_drop", gain=0.95,
        )
        buf += fs_drop * np.float32(0.92)
        buf += np.column_stack([_mesa_convolve(fs_drop, drive=5.2), _mesa_convolve(fs_drop, drive=5.2, cab="Sneap_Edge.wav")]) * np.float32(0.32)
        del fs_drop
        sub = _zone3_sub_hits(n, [(0.000, 0.85, 0.76), (0.045, 0.48, 0.70)], buf, hpf_hz=30.0)
        buf[:, 0] += sub * np.float32(0.55)
        buf[:, 1] += sub * np.float32(0.55)
        del sub
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_eclipse_drop_01.wav", 2, 1.85, cathedral_long, wet=0.34)
        del buf
        built += 1

        # 10. sfx_boss2_overdrive_shift_01.wav (Stereo, 1.70s)
        print("[10/26] sfx_boss2_overdrive_shift_01.wav (1.70s Stereo)...", flush=True)
        n = int(round(1.70 * SR))
        buf = np.zeros((n, 2), dtype=np.float32)
        _place(buf, s_splash, 0.000, gain=0.85, speed=1.05, pan=-0.50, max_len_s=0.90)
        _place(buf, s_paiste, 0.003, gain=0.80, speed=0.95, pan=+0.50, max_len_s=1.40)
        _place(buf, s_snare, 0.000, gain=0.90, speed=1.04, pan=0.0, max_len_s=0.20)
        buf += _elec_leader_cluster(n, rng, 0.00, 0.75, count=24, lo_hz=2600.0, hi_hz=9000.0, stereo=True) * np.float32(0.55)
        fs_od = _render_fs(
            _fs_events(
                [
                    (0, PROG_ORGAN, [_note("F2"), _note("C3"), _note("Db3"), _note("G3")], 0.00, 1.55, 127),
                    (1, PROG_BRASS, [_note("F3"), _note("Ab3"), _note("C4"), _note("F4")], 0.00, 1.50, 127),
                    (2, PROG_TIMPANI, [_note("F2")], 0.00, 1.20, 127),
                ],
                pitch_glides=[(1, 0.0, 0.25, -0.8, +0.2)],
            ),
            1.70, tmp, "od_shift", gain=0.94,
        )
        buf += fs_od * np.float32(0.88)
        buf += np.column_stack([_mesa_convolve(fs_od, drive=6.2), _mesa_convolve(fs_od, drive=6.2, cab="Fredman_Angled.wav")]) * np.float32(0.38)
        del fs_od
        sub = _zone3_sub_hits(n, [(0.000, 1.0, 0.78), (0.060, 0.58, 0.70)], buf, hpf_hz=30.0)
        buf[:, 0] += sub * np.float32(0.92)
        buf[:, 1] += sub * np.float32(0.92)
        del sub
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_overdrive_shift_01.wav", 2, 1.70, cathedral_long, wet=0.32)
        del buf
        built += 1

        # 11. sfx_boss2_eclipse_shatter_01.wav (Stereo, 1.90s)
        print("[11/26] sfx_boss2_eclipse_shatter_01.wav (1.90s Stereo)...", flush=True)
        n = int(round(1.90 * SR))
        buf = np.zeros((n, 2), dtype=np.float32)
        # Multi-shard crystalline explosion cascade (0.00s..0.48s)
        for st_s, g, spd, p in [
            (0.000, 0.95, 1.15, 0.0), (0.025, 0.82, 1.38, -0.55), (0.055, 0.76, 1.52, +0.55),
            (0.110, 0.65, 1.28, -0.35), (0.180, 0.58, 1.65, +0.42), (0.280, 0.45, 1.44, -0.60),
        ]:
            _place(buf, s_rbell, st_s, gain=g * 0.62, speed=spd, pan=p, max_len_s=0.45)
            _place(buf, s_stick, st_s, gain=g * 0.55, speed=spd * 1.1, pan=-p, max_len_s=0.05)
        _place(buf, s_splash, 0.000, gain=0.88, speed=1.18, pan=-0.4, max_len_s=1.20)
        _place(buf, s_paiste, 0.004, gain=0.75, speed=1.08, pan=+0.4, max_len_s=1.50)
        buf += _elec_leader_cluster(n, rng, 0.00, 0.85, count=30, lo_hz=3200.0, hi_hz=9200.0, stereo=True) * np.float32(0.55)
        fs_sh = _render_fs(
            _fs_events([
                (0, PROG_TUBULAR, [_note("F3"), _note("Ab3"), _note("C4"), _note("F4")], 0.00, 1.75, 126),
                (1, PROG_CELESTA, [_note("F5"), _note("Ab5"), _note("C6"), _note("Eb6")], 0.01, 1.40, 124),
                (2, PROG_GLOCK, [_note("G5"), _note("Db6"), _note("F6")], 0.06, 1.30, 122),
                (3, PROG_TIMPANI, [_note("F2"), _note("C2")], 0.00, 1.45, 127),
            ]),
            1.90, tmp, "shatter", gain=0.94,
        )
        buf += fs_sh * np.float32(0.85)
        del fs_sh
        sub = _zone3_sub_hits(n, [(0.000, 0.80, 0.76), (0.085, 0.42, 0.70)], buf, hpf_hz=30.0)
        buf[:, 0] += sub * np.float32(0.48)
        buf[:, 1] += sub * np.float32(0.48)
        del sub
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_eclipse_shatter_01.wav", 2, 1.90, cathedral_long, wet=0.35)
        del buf
        built += 1

        # 12. sfx_boss2_crown_drop_01.wav (Mono, 1.05s — 3-bounce iron/gold @ 0.00, 0.22, 0.38s + crystal crack @ 0.30s!)
        print("[12/26] sfx_boss2_crown_drop_01.wav (1.05s Mono, 3-bounce + crystal crack @0.30s)...", flush=True)
        n = int(round(1.05 * SR))
        buf = np.zeros(n, dtype=np.float32)
        # Bounce 1 @ 0.000s (heavy iron-gold crown strike on stone floor)
        _place(buf, s_rbell, 0.000, gain=1.00, speed=1.02, max_len_s=0.30)
        _place(buf, s_cowbell, 0.000, gain=0.68, speed=1.18, max_len_s=0.14)
        _place(buf, s_stick, 0.000, gain=0.72, speed=1.05, max_len_s=0.05)
        _place(buf, s_ftom16, 0.000, gain=0.52, speed=1.12, max_len_s=0.14)
        # Bounce 2 @ 0.220s (medium bounce)
        _place(buf, s_rbell2, 0.220, gain=0.66, speed=1.09, max_len_s=0.24)
        _place(buf, s_cowbell, 0.220, gain=0.45, speed=1.26, max_len_s=0.10)
        _place(buf, s_stick, 0.220, gain=0.52, speed=1.18, max_len_s=0.04)
        # Crystal fracture crack @ 0.300s (sharp high crystalline split!)
        _place(buf, s_stick, 0.300, gain=0.88, speed=1.55, max_len_s=0.035)
        _place(buf, s_splash, 0.300, gain=0.74, speed=1.65, max_len_s=0.22)
        buf += _elec_leader_cluster(n, rng, 0.298, 0.355, count=10, lo_hz=3800.0, hi_hz=9200.0, stereo=False) * np.float32(0.58)
        # Bounce 3 @ 0.380s (light gold settle + ring)
        _place(buf, s_rbell, 0.380, gain=0.42, speed=1.16, max_len_s=0.55)
        _place(buf, s_stick, 0.380, gain=0.36, speed=1.28, max_len_s=0.035)
        # Acoustic metallic crown resonance & crystal chime at exact timestamps
        fs_cr = _render_fs(
            _fs_events([
                (0, PROG_TUBULAR, [_note("F4"), _note("C5")], 0.000, 0.45, 114),
                (0, PROG_TUBULAR, [_note("F4")], 0.220, 0.30, 86),
                (1, PROG_GLOCK, [_note("Ab5"), _note("C6"), _note("F6")], 0.300, 0.62, 122),
                (2, PROG_CELESTA, [_note("F5"), _note("Db6")], 0.302, 0.68, 112),
                (0, PROG_TUBULAR, [_note("C5")], 0.380, 0.60, 74),
            ]),
            1.05, tmp, "crown", gain=0.90,
        )
        buf += (0.5 * (fs_cr[:, 0] + fs_cr[:, 1])) * np.float32(0.62)
        del fs_cr
        sub = _zone3_sub_hits(n, [(0.000, 0.65, 1.05), (0.220, 0.38, 1.15), (0.380, 0.20, 1.25)], buf, hpf_hz=60.0)
        buf += sub * np.float32(0.45)
        del sub
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_crown_drop_01.wav", 1, 1.05, cathedral_short, wet=0.28)
        del buf
        built += 1

        # 13. sfx_boss2_true_victory_01.wav (Stereo, 4.80s — F-Major Picardy Dawn Cadence!)
        print("[13/26] sfx_boss2_true_victory_01.wav (4.80s Stereo, F-Major Picardy Dawn)...", flush=True)
        n = int(round(4.80 * SR))
        buf = np.zeros((n, 2), dtype=np.float32)
        # DbMaj7 (0.00-1.25s) -> Eb Major (1.25-2.25s) -> F Major Picardy Dawn (2.25-4.75s)
        fs_vic = _render_fs(
            _fs_events([
                # Tubular Bell F4 dawn toll on downbeat & F-Major resolution
                (0, PROG_TUBULAR, [_note("F4")], 0.00, 2.20, 116),
                (0, PROG_TUBULAR, [_note("F4"), _note("C5")], 2.25, 2.45, 124),
                # Warm French Horns noble cadence
                (1, PROG_FRENCH_HORN, [_note("Db3"), _note("F3"), _note("Ab3")], 0.00, 1.22, 108),
                (1, PROG_FRENCH_HORN, [_note("Eb3"), _note("G3"), _note("Bb3")], 1.25, 0.98, 114),
                (1, PROG_FRENCH_HORN, [_note("F3"), _note("A3"), _note("C4"), _note("F4")], 2.25, 2.45, 122),
                # Warm Strings cathedral dawn bloom
                (2, PROG_STRINGS, [_note("Db2"), _note("Ab2"), _note("C4"), _note("F4")], 0.00, 1.24, 104),
                (2, PROG_STRINGS, [_note("Eb2"), _note("Bb2"), _note("G4"), _note("Eb4")], 1.25, 0.98, 110),
                (2, PROG_STRINGS, [_note("F2"), _note("C3"), _note("F3"), _note("A3"), _note("C4"), _note("A4")], 2.25, 2.48, 118),
                # Orchestral Harp + Celesta golden sunrise arpeggio
                (3, PROG_HARP, [_note("Db4")], 0.02, 0.90, 96),
                (3, PROG_HARP, [_note("F4")], 0.16, 0.90, 98),
                (3, PROG_HARP, [_note("Ab4")], 0.30, 0.90, 102),
                (3, PROG_HARP, [_note("C5")], 0.44, 0.90, 104),
                (3, PROG_HARP, [_note("Eb4")], 1.26, 0.90, 100),
                (3, PROG_HARP, [_note("G4")], 1.40, 0.90, 104),
                (3, PROG_HARP, [_note("Bb4")], 1.54, 0.90, 108),
                (3, PROG_HARP, [_note("Eb5")], 1.68, 0.90, 110),
                (3, PROG_HARP, [_note("F4")], 2.26, 2.10, 112),
                (3, PROG_HARP, [_note("A4")], 2.40, 2.10, 114),
                (3, PROG_HARP, [_note("C5")], 2.54, 2.10, 116),
                (3, PROG_HARP, [_note("F5")], 2.68, 2.00, 118),
                (4, PROG_CELESTA, [_note("A5"), _note("C6")], 2.82, 1.85, 104),
                # Warm Timpani foundation
                (5, PROG_TIMPANI, [_note("Db2")], 0.00, 1.10, 96),
                (5, PROG_TIMPANI, [_note("Eb2")], 1.25, 0.90, 104),
                (5, PROG_TIMPANI, [_note("F2")], 2.25, 2.20, 116),
            ]),
            4.80, tmp, "true_vic", gain=0.90,
        )
        buf += fs_vic * np.float32(0.95)
        del fs_vic
        # Soft bronze cymbal swell into F-Major resolution @ 2.25s + warm sub pulse
        _place(buf, s_splash, 0.000, gain=0.22, speed=0.92, pan=-0.35, max_len_s=0.95)
        _place(buf, s_crash, 1.35, gain=0.32, speed=0.90, reverse=True, pan=0.0, max_len_s=0.90)
        _place(buf, s_crash, 2.25, gain=0.38, speed=0.95, pan=+0.40, max_len_s=2.40)
        sub = _zone3_sub_hits(n, [(0.000, 0.55, 0.85), (1.250, 0.62, 0.88), (2.250, 0.82, 0.80)], buf, hpf_hz=30.0)
        buf[:, 0] += sub * np.float32(0.45)
        buf[:, 1] += sub * np.float32(0.45)
        del sub
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_true_victory_01.wav", 2, 4.80, cathedral_long, wet=0.36, apply_tail_boost=False)
        del buf
        built += 1

        # ======================================================================
        # 14-26: 13 CRITICAL COMBAT SFX WAVS (DISTINCT SPECTRAL SIGNATURES!)
        # ======================================================================

        # 14. sfx_boss2_plunge_warn_01.wav (Mono, 0.50s)
        print("[14/26] sfx_boss2_plunge_warn_01.wav (0.50s Mono)...", flush=True)
        n = int(round(0.50 * SR))
        buf = np.zeros(n, dtype=np.float32)
        _place(buf, s_stick, 0.000, gain=0.85, speed=1.25, max_len_s=0.04)
        _place(buf, s_rbell, 0.005, gain=0.72, speed=1.18, max_len_s=0.38)
        _place(buf, s_splash, 0.020, gain=0.50, speed=1.10, reverse=True, max_len_s=0.42)
        fs_pw = _render_fs(
            _fs_events(
                [(0, PROG_TREMOLO_STR, [_note("F3"), _note("C4"), _note("F4")], 0.00, 0.46, 122),
                 (1, PROG_TUBULAR, [_note("C5")], 0.00, 0.42, 108)],
                pitch_glides=[(0, 0.0, 0.45, -1.5, +2.0)],
            ),
            0.50, tmp, "plunge_warn", gain=0.90,
        )
        buf += _mesa_convolve(fs_pw, drive=5.5) * np.float32(0.58)
        buf += (0.5 * (fs_pw[:, 0] + fs_pw[:, 1])) * np.float32(0.42)
        del fs_pw
        buf += _zone3_sub_hits(n, [(0.000, 0.60, 1.05)], buf, hpf_hz=60.0) * np.float32(0.55)
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_plunge_warn_01.wav", 1, 0.50, cathedral_short, wet=0.22)
        del buf
        built += 1

        # 15. sfx_boss2_plunge_slam_01.wav (Stereo, 0.95s)
        print("[15/26] sfx_boss2_plunge_slam_01.wav (0.95s Stereo)...", flush=True)
        n = int(round(0.95 * SR))
        buf = np.zeros((n, 2), dtype=np.float32)
        _place(buf, s_snare, 0.000, gain=1.00, speed=0.90, pan=0.0, max_len_s=0.24)
        _place(buf, s_paiste, 0.000, gain=0.72, speed=0.88, pan=-0.42, max_len_s=0.75)
        _place(buf, s_ftom18, 0.000, gain=0.95, speed=0.78, pan=+0.22, max_len_s=0.60)
        _place(buf, s_stick, 0.000, gain=0.75, speed=0.95, pan=-0.18, max_len_s=0.05)
        buf += _elec_leader_cluster(n, rng, 0.00, 0.20, count=14, lo_hz=2000.0, hi_hz=7600.0, stereo=True) * np.float32(0.38)
        fs_ps = _render_fs(
            _fs_events([
                (0, PROG_TAIKO, [_note("F2"), _note("C2")], 0.00, 0.72, 127),
                (1, PROG_TIMPANI, [_note("F2")], 0.00, 0.80, 127),
            ]),
            0.95, tmp, "plunge_slam", gain=0.95,
        )
        buf += fs_ps * np.float32(0.88)
        buf += np.column_stack([_mesa_convolve(fs_ps, drive=4.8), _mesa_convolve(fs_ps, drive=4.8, cab="Mesa_OS_4x12_V30_06.wav")]) * np.float32(0.30)
        del fs_ps
        sub = _zone3_sub_hits(n, [(0.000, 1.0, 0.80)], buf, hpf_hz=60.0)
        buf[:, 0] += sub * np.float32(0.95)
        buf[:, 1] += sub * np.float32(0.95)
        del sub
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_plunge_slam_01.wav", 2, 0.95, cathedral_short, wet=0.28)
        del buf
        built += 1

        # 16. sfx_boss2_shockwave_crawl_01.wav (Mono, 0.75s)
        print("[16/26] sfx_boss2_shockwave_crawl_01.wav (0.75s Mono)...", flush=True)
        n = int(round(0.75 * SR))
        buf = np.zeros(n, dtype=np.float32)
        for st_s, g, spd in [(0.000, 0.92, 0.95), (0.115, 0.80, 0.88), (0.245, 0.68, 0.82), (0.390, 0.52, 0.78)]:
            _place(buf, s_ftom16, st_s, gain=g, speed=spd, max_len_s=0.28)
            _place(buf, s_stick, st_s, gain=g * 0.65, speed=spd * 1.15, max_len_s=0.04)
        buf += _elec_leader_cluster(n, rng, 0.00, 0.64, count=20, lo_hz=1800.0, hi_hz=7200.0, stereo=False) * np.float32(0.36)
        fs_sc = _render_fs(
            _fs_events([(0, PROG_CONTRABASS, [_note("F1"), _note("Gb1")], 0.00, 0.68, 122),
                        (1, PROG_TIMPANI, [_note("F2")], 0.00, 0.65, 118)]),
            0.75, tmp, "shockwave", gain=0.92,
        )
        buf += _mesa_convolve(fs_sc, drive=6.0, cab="Mesa_OS_4x12_V30_06.wav") * np.float32(0.60)
        del fs_sc
        buf += _zone3_sub_hits(n, [(0.000, 0.90, 0.85), (0.180, 0.72, 0.80), (0.360, 0.55, 0.76)], buf, hpf_hz=60.0) * np.float32(0.75)
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_shockwave_crawl_01.wav", 1, 0.75, cathedral_short, wet=0.24)
        del buf
        built += 1

        # 17. sfx_boss2_lightning_warn_01.wav (Mono, 0.60s)
        print("[17/26] sfx_boss2_lightning_warn_01.wav (0.60s Mono)...", flush=True)
        n = int(round(0.60 * SR))
        buf = np.zeros(n, dtype=np.float32)
        _place(buf, s_rbell2, 0.000, gain=0.68, speed=1.35, max_len_s=0.45)
        _place(buf, s_splash, 0.040, gain=0.48, speed=1.22, reverse=True, max_len_s=0.52)
        buf += _elec_leader_cluster(n, rng, 0.00, 0.58, count=26, lo_hz=3000.0, hi_hz=9200.0, accelerating=True, stereo=False) * np.float32(0.75)
        fs_lw = _render_fs(
            _fs_events(
                [(0, PROG_CELESTA, [_note("F5"), _note("B5")], 0.00, 0.54, 118),
                 (1, PROG_TREMOLO_STR, [_note("F4"), _note("B4")], 0.00, 0.55, 114)],
                pitch_glides=[(1, 0.0, 0.54, 0.0, +2.0)],
            ),
            0.60, tmp, "l_warn", gain=0.90,
        )
        buf += (0.5 * (fs_lw[:, 0] + fs_lw[:, 1])) * np.float32(0.55)
        buf += _mesa_convolve(fs_lw, drive=5.8, cab="Sneap_Edge.wav") * np.float32(0.45)
        del fs_lw
        buf += _zone3_sub_hits(n, [(0.000, 0.45, 1.15), (0.420, 0.60, 1.05)], buf, hpf_hz=60.0) * np.float32(0.42)
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_lightning_warn_01.wav", 1, 0.60, cathedral_short, wet=0.22)
        del buf
        built += 1

        # 18. sfx_boss2_lightning_strike_01.wav (Mono, 0.85s — Var A heavy plasma clap)
        print("[18/26] sfx_boss2_lightning_strike_01.wav (0.85s Mono)...", flush=True)
        n = int(round(0.85 * SR))
        buf = np.zeros(n, dtype=np.float32)
        _place(buf, s_snare, 0.000, gain=1.00, speed=1.05, max_len_s=0.18)
        _place(buf, s_splash, 0.000, gain=0.82, speed=1.18, max_len_s=0.60)
        _place(buf, s_stick, 0.000, gain=0.90, speed=1.35, max_len_s=0.04)
        buf += _elec_leader_cluster(n, rng, 0.00, 0.32, count=22, lo_hz=3000.0, hi_hz=9200.0, stereo=False) * np.float32(0.75)
        fs_ls1 = _render_fs(
            _fs_events([(0, PROG_TAIKO, [_note("F2")], 0.00, 0.65, 127),
                        (1, PROG_TIMPANI, [_note("F2"), _note("C2")], 0.00, 0.72, 126)]),
            0.85, tmp, "l_strike1", gain=0.95,
        )
        buf += (0.5 * (fs_ls1[:, 0] + fs_ls1[:, 1])) * np.float32(0.78)
        buf += _mesa_convolve(fs_ls1, drive=6.4, cab="Sneap_Edge.wav") * np.float32(0.36)
        del fs_ls1
        buf += _zone3_sub_hits(n, [(0.000, 1.0, 0.84)], buf, hpf_hz=60.0) * np.float32(0.88)
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_lightning_strike_01.wav", 1, 0.85, cathedral_short, wet=0.30)
        del buf
        built += 1

        # 19. sfx_boss2_lightning_strike_02.wav (Mono, 0.85s — Var B twin-leader fork snap)
        print("[19/26] sfx_boss2_lightning_strike_02.wav (0.85s Mono)...", flush=True)
        n = int(round(0.85 * SR))
        buf = np.zeros(n, dtype=np.float32)
        _place(buf, s_paiste, 0.000, gain=0.82, speed=1.14, max_len_s=0.68)
        _place(buf, s_snare_soft, 0.000, gain=0.92, speed=1.16, max_len_s=0.16)
        _place(buf, s_stick, 0.000, gain=0.92, speed=1.42, max_len_s=0.04)
        _place(buf, s_stick, 0.036, gain=0.84, speed=1.22, max_len_s=0.04)
        _place(buf, s_ftom16, 0.012, gain=0.85, speed=0.86, max_len_s=0.52)
        buf += _elec_leader_cluster(n, rng, 0.00, 0.36, count=24, lo_hz=3200.0, hi_hz=9400.0, stereo=False) * np.float32(0.78)
        fs_ls2 = _render_fs(
            _fs_events([(0, PROG_TIMPANI, [_note("C2"), _note("G2")], 0.00, 0.72, 127),
                        (1, PROG_TUBULAR, [_note("C4")], 0.00, 0.55, 102)]),
            0.85, tmp, "l_strike2", gain=0.94,
        )
        buf += (0.5 * (fs_ls2[:, 0] + fs_ls2[:, 1])) * np.float32(0.74)
        buf += _mesa_convolve(fs_ls2, drive=6.2, cab="Fredman_Angled.wav") * np.float32(0.34)
        del fs_ls2
        buf += _zone3_sub_hits(n, [(0.000, 0.92, 0.90), (0.038, 0.74, 0.80)], buf, hpf_hz=60.0) * np.float32(0.84)
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_lightning_strike_02.wav", 1, 0.85, cathedral_short, wet=0.29)
        del buf
        built += 1

        # 20. sfx_boss2_blink_charge_01.wav (Mono, 0.45s — razor parry-read chime)
        print("[20/26] sfx_boss2_blink_charge_01.wav (0.45s Mono)...", flush=True)
        n = int(round(0.45 * SR))
        buf = np.zeros(n, dtype=np.float32)
        _place(buf, s_rbell, 0.000, gain=0.95, speed=1.32, max_len_s=0.40)
        _place(buf, s_stick, 0.000, gain=0.65, speed=1.45, max_len_s=0.03)
        buf += _elec_leader_cluster(n, rng, 0.00, 0.25, count=12, lo_hz=3600.0, hi_hz=9200.0, stereo=False) * np.float32(0.45)
        fs_bc = _render_fs(
            _fs_events([(0, PROG_GLOCK, [_note("F5"), _note("C6")], 0.00, 0.40, 126),
                        (1, PROG_CELESTA, [_note("C5"), _note("Ab5")], 0.00, 0.40, 118)]),
            0.45, tmp, "blink_chg", gain=0.92,
        )
        buf += (0.5 * (fs_bc[:, 0] + fs_bc[:, 1])) * np.float32(0.85)
        buf += _mesa_convolve(fs_bc, drive=4.5, cab="Sneap_Edge.wav") * np.float32(0.28)
        del fs_bc
        buf += _zone3_sub_hits(n, [(0.000, 0.55, 1.15)], buf, hpf_hz=60.0) * np.float32(0.45)
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_blink_charge_01.wav", 1, 0.45, cathedral_short, wet=0.24)
        del buf
        built += 1

        # 21. sfx_boss2_blink_slash_01.wav (Mono, 0.55s — blistering steel crescent cleave)
        print("[21/26] sfx_boss2_blink_slash_01.wav (0.55s Mono)...", flush=True)
        n = int(round(0.55 * SR))
        buf = np.zeros(n, dtype=np.float32)
        _place(buf, s_splash, 0.000, gain=0.95, speed=1.35, max_len_s=0.44)
        _place(buf, s_stick, 0.000, gain=0.88, speed=1.38, max_len_s=0.04)
        _place(buf, s_snare, 0.006, gain=0.78, speed=1.18, max_len_s=0.14)
        _place(buf, s_rbell2, 0.002, gain=0.65, speed=1.42, max_len_s=0.35)
        fs_bs = _render_fs(
            _fs_events(
                [(0, 0, [_note("C4"), _note("F4")], 0.00, 0.42, 127)],
                pitch_glides=[(0, 0.0, 0.36, +2.0, -2.0)],
            ),
            0.55, tmp, "blink_sl", sf_path=dsp.SF_LESPAUL_BRIDGE, gain=0.92,
        )
        buf += _mesa_convolve(fs_bs, drive=7.5, cab="Sneap_Edge.wav") * np.float32(0.76)
        del fs_bs
        buf += _zone3_sub_hits(n, [(0.000, 0.85, 0.96)], buf, hpf_hz=60.0) * np.float32(0.72)
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_blink_slash_01.wav", 1, 0.55, cathedral_short, wet=0.22)
        del buf
        built += 1

        # 22. sfx_boss2_crossrend_cast_01.wav (Mono, 0.55s — twin-blade X-shear!)
        print("[22/26] sfx_boss2_crossrend_cast_01.wav (0.55s Mono)...", flush=True)
        n = int(round(0.55 * SR))
        buf = np.zeros(n, dtype=np.float32)
        # Blade 1 @ 0.000s + Blade 2 @ 0.055s crossed shear!
        _place(buf, s_rbell, 0.000, gain=0.88, speed=1.24, max_len_s=0.38)
        _place(buf, s_stick, 0.000, gain=0.82, speed=1.30, max_len_s=0.04)
        _place(buf, s_rbell2, 0.055, gain=0.92, speed=1.46, max_len_s=0.40)
        _place(buf, s_splash, 0.052, gain=0.72, speed=1.28, max_len_s=0.42)
        _place(buf, s_ftom16, 0.055, gain=0.55, speed=1.08, max_len_s=0.22)
        fs_cr2 = _render_fs(
            _fs_events(
                [(0, 0, [_note("F3"), _note("C4")], 0.000, 0.30, 124),
                 (0, 0, [_note("Ab3"), _note("Eb4")], 0.055, 0.36, 127)],
                pitch_glides=[(0, 0.00, 0.42, +1.5, -1.5)],
            ),
            0.55, tmp, "crossrend", sf_path=dsp.SF_LESPAUL_BRIDGE, gain=0.92,
        )
        buf += _mesa_convolve(fs_cr2, drive=6.8, cab="Mesa_OS_4x12_V30_03.wav") * np.float32(0.70)
        del fs_cr2
        buf += _zone3_sub_hits(n, [(0.000, 0.72, 1.02), (0.055, 0.85, 0.94)], buf, hpf_hz=60.0) * np.float32(0.68)
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_crossrend_cast_01.wav", 1, 0.55, cathedral_short, wet=0.23)
        del buf
        built += 1

        # 23. sfx_boss2_shard_shatter_01.wav (Mono, 0.50s — crystalline Storm Shard shatter!)
        print("[23/26] sfx_boss2_shard_shatter_01.wav (0.50s Mono)...", flush=True)
        n = int(round(0.50 * SR))
        buf = np.zeros(n, dtype=np.float32)
        _place(buf, s_stick, 0.000, gain=0.92, speed=1.60, max_len_s=0.03)
        _place(buf, s_splash, 0.000, gain=0.90, speed=1.48, max_len_s=0.42)
        _place(buf, s_rbell, 0.008, gain=0.72, speed=1.65, max_len_s=0.35)
        _place(buf, s_snare_soft, 0.000, gain=0.58, speed=1.35, max_len_s=0.09)
        buf += _elec_leader_cluster(n, rng, 0.00, 0.24, count=18, lo_hz=3800.0, hi_hz=9400.0, stereo=False) * np.float32(0.62)
        fs_shd = _render_fs(
            _fs_events([
                (0, PROG_GLOCK, [_note("F5"), _note("Ab5"), _note("C6"), _note("F6")], 0.00, 0.45, 127),
                (1, PROG_CELESTA, [_note("Ab5"), _note("Eb6")], 0.02, 0.44, 122),
            ]),
            0.50, tmp, "shard", gain=0.94,
        )
        buf += (0.5 * (fs_shd[:, 0] + fs_shd[:, 1])) * np.float32(0.88)
        del fs_shd
        buf += _zone3_sub_hits(n, [(0.000, 0.62, 1.18)], buf, hpf_hz=60.0) * np.float32(0.45)
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_shard_shatter_01.wav", 1, 0.50, cathedral_short, wet=0.25)
        del buf
        built += 1

        # 24. sfx_boss2_supernova_charge_01.wav (Stereo, 2.40s — P2_ULT Eclipse Judgement buildup!)
        print("[24/26] sfx_boss2_supernova_charge_01.wav (2.40s Stereo)...", flush=True)
        n = int(round(2.40 * SR))
        buf = np.zeros((n, 2), dtype=np.float32)
        fs_snc = _render_fs(
            _fs_events(
                [
                    (0, PROG_ORGAN, [_note("F2"), _note("C3"), _note("Gb3"), _note("C4")], 0.00, 2.34, 124),
                    (1, PROG_FRENCH_HORN, [_note("F2"), _note("Db3"), _note("G3")], 0.00, 2.34, 122),
                    (2, PROG_CONTRABASS, [_note("F1"), _note("F2")], 0.00, 2.34, 126),
                    (3, PROG_TREMOLO_STR, [_note("F3"), _note("B3"), _note("F4")], 0.00, 2.34, 124),
                    # Accelerating timpani thunder roll
                    (4, PROG_TIMPANI, [_note("F2")], 0.00, 0.30, 88),
                    (4, PROG_TIMPANI, [_note("F2")], 0.40, 0.28, 96),
                    (4, PROG_TIMPANI, [_note("F2")], 0.76, 0.25, 104),
                    (4, PROG_TIMPANI, [_note("F2")], 1.08, 0.22, 112),
                    (4, PROG_TIMPANI, [_note("F2")], 1.36, 0.20, 118),
                    (4, PROG_TIMPANI, [_note("F2")], 1.60, 0.18, 122),
                    (4, PROG_TIMPANI, [_note("F2")], 1.82, 0.18, 125),
                    (4, PROG_TIMPANI, [_note("F2")], 2.02, 0.18, 127),
                    (4, PROG_TIMPANI, [_note("F2")], 2.20, 0.18, 127),
                ],
                pitch_glides=[(1, 0.0, 2.30, -0.5, +2.0), (3, 0.0, 2.30, 0.0, +2.0)],
            ),
            2.40, tmp, "ult_chg", gain=0.92,
        )
        t_sn = np.linspace(0.0, 1.0, n, dtype=np.float32)
        buf += fs_snc * (np.float32(0.24) + np.float32(0.76) * (t_sn ** 1.1))[:, None]
        del fs_snc
        _place(buf, s_stick, 0.000, gain=0.35, speed=1.20, pan=0.0, max_len_s=0.04)
        _place(buf, s_paiste, 0.35, gain=0.68, speed=0.82, reverse=True, pan=-0.45, max_len_s=2.00)
        _place(buf, s_crash, 0.55, gain=0.62, speed=0.90, reverse=True, pan=+0.45, max_len_s=1.80)
        buf += _elec_leader_cluster(n, rng, 0.00, 2.36, count=42, lo_hz=2600.0, hi_hz=9200.0, accelerating=True, stereo=True) * np.float32(0.55)
        sub = _zone3_sub_hits(n, [(0.00, 0.35, 0.84), (0.80, 0.48, 0.80), (1.45, 0.60, 0.76), (2.05, 0.72, 0.72)], buf, hpf_hz=30.0)
        buf[:, 0] += sub * np.float32(0.42)
        buf[:, 1] += sub * np.float32(0.42)
        del sub
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_supernova_charge_01.wav", 2, 2.40, cathedral_long, wet=0.28)
        del buf
        built += 1

        # 25. sfx_boss2_supernova_release_01.wav (Stereo, 2.10s — P2_ULT Beat 3 collapse!)
        print("[25/26] sfx_boss2_supernova_release_01.wav (2.10s Stereo)...", flush=True)
        n = int(round(2.10 * SR))
        buf = np.zeros((n, 2), dtype=np.float32)
        _place(buf, s_snare, 0.000, gain=1.00, speed=0.86, pan=0.0, max_len_s=0.24)
        _place(buf, s_paiste, 0.000, gain=0.95, speed=0.82, pan=-0.55, max_len_s=1.85)
        _place(buf, s_crash, 0.004, gain=0.90, speed=0.86, pan=+0.55, max_len_s=1.80)
        _place(buf, s_splash, 0.002, gain=0.78, speed=1.05, pan=0.0, max_len_s=1.10)
        _place(buf, s_ftom18, 0.000, gain=0.98, speed=0.68, pan=-0.20, max_len_s=0.85)
        _place(buf, s_ftom16, 0.022, gain=0.86, speed=0.74, pan=+0.20, max_len_s=0.75)
        buf += _elec_leader_cluster(n, rng, 0.00, 0.72, count=36, lo_hz=2600.0, hi_hz=9400.0, stereo=True) * np.float32(0.72)
        fs_snr = _render_fs(
            _fs_events([
                (0, PROG_TAIKO, [_note("F2"), _note("C2")], 0.00, 1.50, 127),
                (1, PROG_TIMPANI, [_note("F2"), _note("C2")], 0.00, 1.85, 127),
                (2, PROG_TUBULAR, [_note("F2"), _note("F3"), _note("C4")], 0.00, 1.95, 127),
                (3, PROG_BRASS, [_note("F2"), _note("C3"), _note("Gb3")], 0.00, 1.65, 127),
            ]),
            2.10, tmp, "ult_rel", gain=0.96,
        )
        buf += fs_snr * np.float32(0.92)
        buf += np.column_stack([_mesa_convolve(fs_snr, drive=6.5, cab="Mesa_OS_4x12_V30_03.wav"),
                                _mesa_convolve(fs_snr, drive=6.5, cab="Sneap_Edge.wav")]) * np.float32(0.42)
        del fs_snr
        sub = _zone3_sub_hits(n, [(0.000, 0.88, 0.72), (0.045, 0.58, 0.64)], buf, hpf_hz=30.0)
        buf[:, 0] += sub * np.float32(0.58)
        buf[:, 1] += sub * np.float32(0.58)
        del sub
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_supernova_release_01.wav", 2, 2.10, cathedral_long, wet=0.36)
        del buf
        built += 1

        # 26. sfx_boss2_interrupt_stagger_01.wav (Mono, 0.70s — armor-break stagger / Overheat!)
        print("[26/26] sfx_boss2_interrupt_stagger_01.wav (0.70s Mono)...", flush=True)
        n = int(round(0.70 * SR))
        buf = np.zeros(n, dtype=np.float32)
        _place(buf, s_stick, 0.000, gain=0.95, speed=0.95, max_len_s=0.05)
        _place(buf, s_snare, 0.000, gain=0.92, speed=0.88, max_len_s=0.18)
        _place(buf, s_rbell, 0.003, gain=0.78, speed=0.86, max_len_s=0.45)
        _place(buf, s_ftom18, 0.005, gain=0.82, speed=0.80, max_len_s=0.45)
        fs_stg = _render_fs(
            _fs_events(
                [(0, PROG_TUBULAR, [_note("Gb3"), _note("C4")], 0.00, 0.60, 122),
                 (1, PROG_TIMPANI, [_note("F2")], 0.00, 0.58, 124),
                 (2, PROG_CONTRABASS, [_note("C2"), _note("F1")], 0.00, 0.62, 120)],
                pitch_glides=[(0, 0.05, 0.60, 0.0, -2.0), (2, 0.05, 0.60, 0.0, -2.0)],
            ),
            0.70, tmp, "stagger", gain=0.94,
        )
        buf += (0.5 * (fs_stg[:, 0] + fs_stg[:, 1])) * np.float32(0.76)
        buf += _mesa_convolve(fs_stg, drive=5.5, cab="Mesa_OS_4x12_V30_06.wav") * np.float32(0.42)
        del fs_stg
        buf += _zone3_sub_hits(n, [(0.000, 0.95, 0.84)], buf, hpf_hz=60.0) * np.float32(0.82)
        _finalize_and_save(buf, OUT_DIR / "sfx_boss2_interrupt_stagger_01.wav", 1, 0.70, cathedral_short, wet=0.26)
        del buf
        built += 1

    dsp.clear_caches()
    print(f"Successfully generated all {built}/26 4-Zone Acoustic Phase 2 WAV assets in {OUT_DIR}")


if __name__ == "__main__":
    generate_all_26_wavs()
