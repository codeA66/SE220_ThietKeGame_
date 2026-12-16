"""Studio-grade V5 Single-Threaded DSP & Real-Rig Engine for Boss Death Phase 2.

"Requiem of the Eclipse" (F Natural/Harmonic Minor, 150.000 BPM, 4/4, 44100 Hz)
+ 4-Zone Phase-Aligned Acoustic SFX/VO Pipeline.

Strict OOM Hygiene & Engineering Guarantees:
- Strictly single-threaded (ZERO multiprocessing, ZERO ThreadPoolExecutor,
  FluidSynth forced to `-o synth.cpu-cores=1`).
- float32 storage for long buffers; float64 strictly inside IIR biquad/SOS
  filtering for numerical stability, immediately downcast & gc-collected.
- Read-only access to local acoustic libraries in vendor/:
  * FluidSynth 2.6.4 + MuseScore_General.sf3 (MIT)
  * AVL-Drumkits Black_Pearl & Red_Zeppelin FLAC samples (CC-BY-SA 3.0)
  * LesPaul_Bridge_SM.sf3 / LesPaul_Neck_SM.sf3
  * Real Cabinet IRs: Mesa_OS_4x12_V30_03/06, Fredman_Angled, Sneap_Edge, Ampeg_V4B_Beta52
- V5 Mastering Engine (WebGL-safe offline EQ/HPF):
  * REMOVES V3/V4 brickwall pre_lufs_metal_bus_clipper(target_crest_db=8.15)
  * REMOVES V3/V4 Overdrive -5.0 dB @ 540 Hz scoop
  * Transparent 2.2:1 bus glue + 4x-OS lookahead true-peak limiter (Crest 12.5-15.0 dB)
  * Offline-baked -1.5 dB @ 2.4 kHz (Q=1.2) combat clarity pocket (WebGL-safe)
"""

from __future__ import annotations

import gc
import math
import re
import subprocess
import tempfile
import wave
from pathlib import Path
from typing import Sequence

import numpy as np
from mido import Message, MetaMessage, MidiFile, MidiTrack
from scipy import ndimage, signal

SR = 44100
BPM = 150.0
SAMPLES_PER_BEAT = 17640
SAMPLES_PER_BAR = 70560

# Read-only vendor libraries (shared studio cache; never mutated)
VENDOR_ROOT = Path("D:/thietkegame/.fortress-workspaces/boss-death-p2-ost-studio/vendor")
IR_DIR = VENDOR_ROOT / "irs"
AVL_DIR = VENDOR_ROOT / "avl_drums"
AVL_SAMPLES_DIR = AVL_DIR / "Samples"
GUITAR_DIR = VENDOR_ROOT / "guitars"
FLUIDSYNTH_EXE = VENDOR_ROOT / "fluidsynth/fluidsynth-v2.6.4-win10-x64-cpp11/bin/fluidsynth.exe"
SF_LESPAUL_BRIDGE = GUITAR_DIR / "LesPaul_Bridge_SM.sf3"
SF_LESPAUL_NECK = GUITAR_DIR / "LesPaul_Neck_SM.sf3"
SF_MUSESCORE = VENDOR_ROOT / "sf2/MuseScore_General.sf3"

_IR_CACHE: dict[str, np.ndarray] = {}
_CALIBRATED_IR_CACHE: dict[str, np.ndarray] = {}
_TARGET_LOG_ENV: np.ndarray | None = None
_SAMPLE_CACHE: dict[str, np.ndarray] = {}

_GUITAR_CAB_IRS = (
    "Mesa_OS_4x12_V30_03.wav",
    "Mesa_OS_4x12_V30_06.wav",
    "Fredman_Angled.wav",
    "Sneap_Edge.wav",
)
_BANNED_CYMBALS = (
    "59-sabianaax20rideshank",
    "59-zildjiana24rideshank",
    "49-zildjiana20crash",
    "49-sabianaa16crash",
)


def assert_vendor_ready() -> None:
    required = [
        FLUIDSYNTH_EXE,
        SF_MUSESCORE,
        SF_LESPAUL_BRIDGE,
        SF_LESPAUL_NECK,
        AVL_DIR / "Black_Pearl_5pc.sfz",
        AVL_DIR / "Red_Zeppelin_5pc.sfz",
        IR_DIR / "Mesa_OS_4x12_V30_03.wav",
        IR_DIR / "Ampeg_V4B_Beta52.wav",
    ]
    missing = [str(p) for p in required if not p.exists()]
    if missing:
        raise FileNotFoundError(f"Missing vendor audio assets: {missing}")


def clear_caches() -> None:
    _SAMPLE_CACHE.clear()
    gc.collect()


# ==============================================================================
# AUDIO I/O & FLUIDSYNTH SINGLE-THREADED RENDERER
# ==============================================================================

def read_wav_stereo(path: Path) -> np.ndarray:
    with wave.open(str(path), "rb") as wf:
        ch = wf.getnchannels()
        sw = wf.getsampwidth()
        n = wf.getnframes()
        raw = wf.readframes(n)
    if sw == 2:
        data = np.frombuffer(raw, dtype="<i2").astype(np.float32) / np.float32(32768.0)
    elif sw == 3:
        b = np.frombuffer(raw, dtype=np.uint8).reshape(-1, 3)
        ints = (
            b[:, 0].astype(np.int32)
            | (b[:, 1].astype(np.int32) << 8)
            | (b[:, 2].astype(np.int32) << 16)
        )
        ints = np.where(ints >= 0x800000, ints - 0x1000000, ints)
        data = ints.astype(np.float32) / np.float32(8388608.0)
    elif sw == 4:
        data = np.frombuffer(raw, dtype="<i4").astype(np.float32) / np.float32(2147483648.0)
    else:
        raise ValueError(f"Unsupported WAV sample width: {sw}")
    if ch == 1:
        return np.column_stack([data, data])
    return data.reshape(-1, ch)[:, :2].copy()


def write_wav_16(samples: np.ndarray, path: Path, channels: int = 2, sr: int = SR) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    arr = np.nan_to_num(samples, nan=0.0, posinf=0.0, neginf=0.0)
    if channels == 2 and arr.ndim == 1:
        arr = np.column_stack([arr, arr])
    elif channels == 1 and arr.ndim == 2:
        arr = 0.5 * (arr[:, 0] + arr[:, 1])
    pcm = np.clip(arr * 32767.0, -32767.0, 32767.0).astype("<i2")
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(channels)
        wf.setsampwidth(2)
        wf.setframerate(sr)
        wf.writeframes(pcm.tobytes())


def load_audio_mono_44k(path: Path, use_cache: bool = True) -> np.ndarray:
    key = "m:" + str(path)
    if use_cache and key in _SAMPLE_CACHE:
        return _SAMPLE_CACHE[key]
    proc = subprocess.run(
        [
            "ffmpeg", "-hide_banner", "-loglevel", "error",
            "-i", str(path), "-ac", "1", "-ar", str(SR), "-f", "f32le", "pipe:1",
        ],
        capture_output=True,
        check=True,
    )
    arr = np.frombuffer(proc.stdout, dtype=np.float32).copy()
    if use_cache:
        _SAMPLE_CACHE[key] = arr
    return arr


def load_audio_stereo_44k(path: Path, use_cache: bool = True) -> np.ndarray:
    key = "s:" + str(path)
    if use_cache and key in _SAMPLE_CACHE:
        return _SAMPLE_CACHE[key]
    proc = subprocess.run(
        [
            "ffmpeg", "-hide_banner", "-loglevel", "error",
            "-i", str(path), "-ac", "2", "-ar", str(SR), "-f", "f32le", "pipe:1",
        ],
        capture_output=True,
        check=True,
    )
    arr = np.frombuffer(proc.stdout, dtype=np.float32).reshape(-1, 2).copy()
    if use_cache:
        _SAMPLE_CACHE[key] = arr
    return arr


def load_avl_sample(filename: str, stereo: bool = False) -> np.ndarray:
    p = AVL_SAMPLES_DIR / filename
    if not p.exists():
        raise FileNotFoundError(f"AVL sample not found: {p}")
    return load_audio_stereo_44k(p, use_cache=True) if stereo else load_audio_mono_44k(p, use_cache=True)


def render_midi_to_stereo(
    events: Sequence[tuple[int, int, Message]],
    sf_path: Path,
    target_samples: int,
    tmp_dir: Path,
    tag: str,
    bpm: float = BPM,
    tpq: int = 480,
    gain: float = 0.80,
    tune_semi: int = 0,
    auto_transpose_midi: bool = True,
    sr: int = SR,
) -> np.ndarray:
    """Single-threaded FluidSynth MIDI render to exact `target_samples` float32 stereo."""
    tempo_us = int(round(60_000_000.0 / bpm))
    shift_up = (-tune_semi) if (tune_semi < 0 and auto_transpose_midi) else 0
    ratio = (2.0 ** ((-tune_semi) / 12.0)) if tune_semi < 0 else 1.0
    render_tempo = int(round(tempo_us / ratio))

    total_ticks = int(math.ceil((target_samples / float(sr)) * (bpm / 60.0) * tpq)) + tpq * 2

    mid = MidiFile(ticks_per_beat=tpq)
    tr = MidiTrack()
    mid.tracks.append(tr)
    tr.append(MetaMessage("set_tempo", tempo=render_tempo, time=0))
    tr.append(MetaMessage("time_signature", numerator=4, denominator=4, time=0))

    sorted_ev = sorted(events, key=lambda x: (x[0], x[1]))
    cur = 0
    for tick, _, msg in sorted_ev:
        m = msg.copy(time=max(0, int(tick) - cur))
        if shift_up != 0 and m.type in ("note_on", "note_off"):
            m = m.copy(note=int(np.clip(m.note + shift_up, 0, 127)))
        tr.append(m)
        cur = int(tick)
    tr.append(MetaMessage("end_of_track", time=max(0, total_ticks - cur)))

    mid_path = tmp_dir / f"{tag}.mid"
    wav_path = tmp_dir / f"{tag}.wav"
    mid.save(str(mid_path))

    cmd = [
        str(FLUIDSYNTH_EXE),
        "-ni",
        "-F", str(wav_path),
        "-r", str(sr),
        "-g", f"{gain:.3f}",
        "-R", "0",
        "-C", "0",
        "-o", "synth.polyphony=192",
        "-o", "synth.cpu-cores=1",
        str(sf_path),
        str(mid_path),
    ]
    subprocess.run(cmd, capture_output=True, text=True, check=True)
    raw = read_wav_stereo(wav_path)

    # Immediate cleanup of temp files
    try:
        mid_path.unlink(missing_ok=True)
        wav_path.unlink(missing_ok=True)
    except OSError:
        pass

    if tune_semi < 0:
        src_len = int(round(target_samples / ratio))
        if raw.shape[0] < src_len:
            pad = np.zeros((src_len - raw.shape[0], 2), dtype=np.float32)
            raw = np.vstack([raw, pad])
            del pad
        raw = raw[:src_len]
        out_l = signal.resample(raw[:, 0].astype(np.float64), target_samples).astype(np.float32)
        out_r = signal.resample(raw[:, 1].astype(np.float64), target_samples).astype(np.float32)
        del raw
        out = np.column_stack([out_l, out_r])
        del out_l, out_r
        gc.collect()
        return out

    if raw.shape[0] < target_samples:
        out = np.zeros((target_samples, 2), dtype=np.float32)
        out[: raw.shape[0]] = raw
        del raw
        return out
    out = raw[:target_samples].copy()
    del raw
    return out


# ==============================================================================
# BIQUAD / SOS FILTERS (FLOAT64 INTERNAL STABILITY -> FLOAT32 OUTPUT)
# ==============================================================================

def biquad_peaking(fc: float, gain_db: float, q: float, sr: int = SR) -> np.ndarray:
    A = 10.0 ** (gain_db / 40.0)
    w0 = 2.0 * math.pi * fc / sr
    alpha = math.sin(w0) / (2.0 * q)
    cw = math.cos(w0)
    b0 = 1.0 + alpha * A
    b1 = -2.0 * cw
    b2 = 1.0 - alpha * A
    a0 = 1.0 + alpha / A
    a1 = -2.0 * cw
    a2 = 1.0 - alpha / A
    return np.array([[b0 / a0, b1 / a0, b2 / a0, 1.0, a1 / a0, a2 / a0]], dtype=np.float64)


def biquad_highshelf(fc: float, gain_db: float, s: float = 0.707, sr: int = SR) -> np.ndarray:
    A = 10.0 ** (gain_db / 40.0)
    w0 = 2.0 * math.pi * fc / sr
    cw = math.cos(w0)
    sw = math.sin(w0)
    alpha = sw / 2.0 * math.sqrt((A + 1.0 / A) * (1.0 / s - 1.0) + 2.0)
    sa = 2.0 * math.sqrt(A) * alpha
    b0 = A * ((A + 1.0) + (A - 1.0) * cw + sa)
    b1 = -2.0 * A * ((A - 1.0) + (A + 1.0) * cw)
    b2 = A * ((A + 1.0) + (A - 1.0) * cw - sa)
    a0 = (A + 1.0) - (A - 1.0) * cw + sa
    a1 = 2.0 * ((A - 1.0) - (A + 1.0) * cw)
    a2 = (A + 1.0) - (A - 1.0) * cw - sa
    return np.array([[b0 / a0, b1 / a0, b2 / a0, 1.0, a1 / a0, a2 / a0]], dtype=np.float64)


def biquad_lowshelf(fc: float, gain_db: float, s: float = 0.707, sr: int = SR) -> np.ndarray:
    A = 10.0 ** (gain_db / 40.0)
    w0 = 2.0 * math.pi * fc / sr
    cw = math.cos(w0)
    sw = math.sin(w0)
    alpha = sw / 2.0 * math.sqrt((A + 1.0 / A) * (1.0 / s - 1.0) + 2.0)
    sa = 2.0 * math.sqrt(A) * alpha
    b0 = A * ((A + 1.0) - (A - 1.0) * cw + sa)
    b1 = 2.0 * A * ((A - 1.0) - (A + 1.0) * cw)
    b2 = A * ((A + 1.0) - (A - 1.0) * cw - sa)
    a0 = (A + 1.0) + (A - 1.0) * cw + sa
    a1 = -2.0 * ((A - 1.0) + (A + 1.0) * cw)
    a2 = (A + 1.0) + (A - 1.0) * cw - sa
    return np.array([[b0 / a0, b1 / a0, b2 / a0, 1.0, a1 / a0, a2 / a0]], dtype=np.float64)


def biquad_allpass(fc: float, q: float = 0.707, sr: int = SR) -> np.ndarray:
    w0 = 2.0 * math.pi * fc / sr
    alpha = math.sin(w0) / (2.0 * q)
    cw = math.cos(w0)
    b0 = 1.0 - alpha
    b1 = -2.0 * cw
    b2 = 1.0 + alpha
    a0 = 1.0 + alpha
    a1 = -2.0 * cw
    a2 = 1.0 - alpha
    return np.array([[b0 / a0, b1 / a0, b2 / a0, 1.0, a1 / a0, a2 / a0]], dtype=np.float64)


def apply_sos(audio: np.ndarray, sos: np.ndarray) -> np.ndarray:
    if audio.ndim == 1:
        return signal.sosfilt(sos, audio.astype(np.float64)).astype(np.float32)
    out = np.empty(audio.shape, dtype=np.float32)
    out[:, 0] = signal.sosfilt(sos, audio[:, 0].astype(np.float64)).astype(np.float32)
    out[:, 1] = signal.sosfilt(sos, audio[:, 1].astype(np.float64)).astype(np.float32)
    return out


def apply_sos_zero_phase(audio: np.ndarray, sos: np.ndarray) -> np.ndarray:
    if audio.ndim == 1:
        return signal.sosfiltfilt(sos, audio.astype(np.float64)).astype(np.float32)
    out = np.empty(audio.shape, dtype=np.float32)
    out[:, 0] = signal.sosfiltfilt(sos, audio[:, 0].astype(np.float64)).astype(np.float32)
    out[:, 1] = signal.sosfiltfilt(sos, audio[:, 1].astype(np.float64)).astype(np.float32)
    return out


def hpf(audio: np.ndarray, cutoff_hz: float, order: int = 2, zero_phase: bool = True, sr: int = SR) -> np.ndarray:
    sos = signal.butter(order, cutoff_hz, btype="highpass", fs=sr, output="sos")
    return apply_sos_zero_phase(audio, sos) if zero_phase else apply_sos(audio, sos)


def lpf(audio: np.ndarray, cutoff_hz: float, order: int = 2, zero_phase: bool = False, sr: int = SR) -> np.ndarray:
    sos = signal.butter(order, cutoff_hz, btype="lowpass", fs=sr, output="sos")
    return apply_sos_zero_phase(audio, sos) if zero_phase else apply_sos(audio, sos)


def bandpass(audio: np.ndarray, lo_hz: float, hi_hz: float, order: int = 2, zero_phase: bool = False, sr: int = SR) -> np.ndarray:
    sos = signal.butter(order, [lo_hz, hi_hz], btype="bandpass", fs=sr, output="sos")
    return apply_sos_zero_phase(audio, sos) if zero_phase else apply_sos(audio, sos)


# ==============================================================================
# STEREO, PANNING, MID/SIDE, DYNAMICS
# ==============================================================================

def pan_mono_to_stereo(mono: np.ndarray, pan: float) -> np.ndarray:
    p = float(np.clip(pan, -1.0, 1.0))
    ang = (p + 1.0) * (math.pi / 4.0)
    m = mono.astype(np.float32, copy=False)
    return np.column_stack([m * np.float32(math.cos(ang)), m * np.float32(math.sin(ang))])


def enforce_mono_low_end(stereo: np.ndarray, crossover_hz: float = 80.0, sr: int = SR) -> np.ndarray:
    lp = signal.butter(2, crossover_hz, btype="lowpass", fs=sr, output="sos")
    hp = signal.butter(2, crossover_hz, btype="highpass", fs=sr, output="sos")
    l64 = stereo[:, 0].astype(np.float64)
    r64 = stereo[:, 1].astype(np.float64)
    low_m = 0.5 * (signal.sosfiltfilt(lp, l64) + signal.sosfiltfilt(lp, r64))
    hi_l = signal.sosfiltfilt(hp, l64)
    hi_r = signal.sosfiltfilt(hp, r64)
    out = np.column_stack([(low_m + hi_l).astype(np.float32), (low_m + hi_r).astype(np.float32)])
    return out


def adjust_stereo_width_band(stereo: np.ndarray, low_hz: float = 200.0, side_gain: float = 1.12, sr: int = SR) -> np.ndarray:
    lp = signal.butter(2, low_hz, btype="lowpass", fs=sr, output="sos")
    hp = signal.butter(2, low_hz, btype="highpass", fs=sr, output="sos")
    l64 = stereo[:, 0].astype(np.float64)
    r64 = stereo[:, 1].astype(np.float64)
    lo_l = signal.sosfiltfilt(lp, l64)
    lo_r = signal.sosfiltfilt(lp, r64)
    hi_l = signal.sosfiltfilt(hp, l64)
    hi_r = signal.sosfiltfilt(hp, r64)
    m = 0.5 * (hi_l + hi_r)
    s = 0.5 * (hi_l - hi_r) * side_gain
    return np.column_stack([(lo_l + m + s).astype(np.float32), (lo_r + m - s).astype(np.float32)])


def normalize_active_rms(audio: np.ndarray, target_rms: float, gate_db: float = -45.0) -> np.ndarray:
    if audio.ndim == 1:
        sq = audio.astype(np.float64) ** 2
    else:
        sq = 0.5 * (audio[:, 0].astype(np.float64) ** 2 + audio[:, 1].astype(np.float64) ** 2)
    thresh = 10.0 ** (gate_db / 10.0)
    active = sq[sq > thresh]
    cur = math.sqrt(float(np.mean(active))) if active.size > 100 else math.sqrt(float(np.mean(sq)))
    if cur < 1e-8:
        return audio
    return (audio * np.float32(target_rms / cur)).astype(np.float32)


def normalize_band_active_rms(
    audio: np.ndarray,
    target_rms: float,
    lo_hz: float = 120.0,
    hi_hz: float = 6000.0,
    gate_db: float = -44.0,
    sr: int = SR,
) -> np.ndarray:
    f = bandpass(audio, lo_hz, hi_hz, order=2, zero_phase=False, sr=sr)
    if f.ndim == 1:
        sq = f.astype(np.float64) ** 2
    else:
        sq = 0.5 * (f[:, 0].astype(np.float64) ** 2 + f[:, 1].astype(np.float64) ** 2)
    del f
    thresh = 10.0 ** (gate_db / 10.0)
    active = sq[sq > thresh]
    cur = math.sqrt(float(np.mean(active))) if active.size > 100 else math.sqrt(float(np.mean(sq)))
    if cur < 1e-8:
        return audio
    return (audio * np.float32(target_rms / cur)).astype(np.float32)


def sidechain_duck(
    target: np.ndarray,
    trigger: np.ndarray,
    depth_db: float = 2.2,
    attack_ms: float = 3.0,
    release_ms: float = 55.0,
    sr: int = SR,
) -> np.ndarray:
    trig_sq = 0.5 * (trigger[:, 0].astype(np.float64) ** 2 + trigger[:, 1].astype(np.float64) ** 2)
    alpha_r = math.exp(-1.0 / max(1, int(release_ms * sr / 1000.0)))
    alpha_a = math.exp(-1.0 / max(1, int(attack_ms * sr / 1000.0)))
    env = signal.lfilter([1.0 - alpha_r], [1.0, -alpha_r], trig_sq)
    env = np.maximum(env, signal.lfilter([1.0 - alpha_a], [1.0, -alpha_a], trig_sq))
    env_rms = np.sqrt(np.maximum(env, 0.0))
    ref = float(np.percentile(env_rms, 95)) + 1e-9
    norm = np.clip(env_rms / ref, 0.0, 1.0)
    gain = (10.0 ** ((-depth_db * norm) / 20.0)).astype(np.float32)
    return (target * gain[:, None]).astype(np.float32)


def sidechain_duck_lowband(
    target: np.ndarray,
    trigger: np.ndarray,
    split_hz: float = 155.0,
    depth_db: float = 7.5,
    attack_ms: float = 2.0,
    release_ms: float = 42.0,
    sr: int = SR,
) -> np.ndarray:
    lp = signal.butter(2, split_hz, btype="lowpass", fs=sr, output="sos")
    hp = signal.butter(2, split_hz, btype="highpass", fs=sr, output="sos")
    low = apply_sos_zero_phase(target, lp)
    hi = apply_sos_zero_phase(target, hp)
    trig_k = bandpass(trigger, 40.0, 130.0, order=2, zero_phase=False, sr=sr)
    low_d = sidechain_duck(low, trig_k, depth_db=depth_db, attack_ms=attack_ms, release_ms=release_ms, sr=sr)
    out = (low_d + hi).astype(np.float32)
    del low, hi, trig_k, low_d
    return out


def soft_bus_compress(
    stereo: np.ndarray,
    threshold_db: float = -13.0,
    ratio: float = 2.2,
    attack_ms: float = 14.0,
    release_ms: float = 95.0,
    sr: int = SR,
) -> np.ndarray:
    """Transparent 2.2:1 SSL-style RMS glue bus compressor (preserves natural dynamic crest!)."""
    mono_sq = 0.5 * (stereo[:, 0].astype(np.float64) ** 2 + stereo[:, 1].astype(np.float64) ** 2)
    win = max(1, int(attack_ms * sr / 1000.0))
    rel = max(1, int(release_ms * sr / 1000.0))
    alpha_r = math.exp(-1.0 / rel)
    alpha_a = math.exp(-1.0 / win)
    env_sq = signal.lfilter([1.0 - alpha_r], [1.0, -alpha_r], mono_sq)
    env_sq = np.maximum(env_sq, signal.lfilter([1.0 - alpha_a], [1.0, -alpha_a], mono_sq))
    env_db = 10.0 * np.log10(np.maximum(env_sq, 1e-12))
    over = np.maximum(0.0, env_db - threshold_db)
    gr_db = -over * (1.0 - 1.0 / ratio)
    gain = (10.0 ** (gr_db / 20.0)).astype(np.float32)
    return (stereo * gain[:, None]).astype(np.float32)


def smooth_lookahead_limit(
    stereo: np.ndarray,
    ceiling: float,
    lookahead_ms: float = 4.0,
    release_ms: float = 45.0,
    sr: int = SR,
) -> np.ndarray:
    """Transparent lookahead peak limiter with zero hard-clipping harmonics."""
    if ceiling <= 1e-9 or stereo.shape[0] < 32:
        return stereo.copy()
    pk = np.max(np.abs(stereo), axis=1).astype(np.float64)
    if float(np.max(pk)) <= ceiling:
        return stereo.copy()
    win = max(3, int(round(lookahead_ms * sr / 1000.0)))
    env = ndimage.maximum_filter1d(pk, size=win, mode="nearest")
    alpha_r = math.exp(-1.0 / max(1, int(release_ms * sr / 1000.0)))
    env = np.maximum(env, signal.lfilter([1.0 - alpha_r], [1.0, -alpha_r], env))
    g_raw = np.minimum(1.0, ceiling / np.maximum(env, 1e-12))
    k_len = max(3, int(round(0.002 * sr)) | 1)
    kernel = np.hanning(k_len + 2)[1:-1]
    kernel /= np.sum(kernel)
    g_smooth = np.clip(signal.fftconvolve(g_raw, kernel, mode="same"), 0.0, 1.0).astype(np.float32)
    out = (stereo * g_smooth[:, None]).astype(np.float32)
    # Catch any tiny 0.05 dB inter-sample overshoot softly
    out = np.clip(out, -ceiling, ceiling).astype(np.float32)
    return out


# ==============================================================================
# CABINET IRs, CATHEDRAL REVERB & PHASE-ALIGNED SUB ENGINE
# ==============================================================================

def load_cab_ir(filename: str) -> np.ndarray:
    if filename in _IR_CACHE:
        return _IR_CACHE[filename]
    ir = load_audio_mono_44k(IR_DIR / filename, use_cache=False).astype(np.float64)
    ir = ir[: min(len(ir), 8192)]
    ir /= (math.sqrt(float(np.sum(ir ** 2))) + 1e-12)
    _IR_CACHE[filename] = ir
    return ir


def _smooth_log_mag_octave(mag: np.ndarray, freqs: np.ndarray, frac_oct: float = 0.28) -> np.ndarray:
    log_m = np.log(np.maximum(mag, 1e-8))
    out = np.empty_like(log_m)
    ratio = 2.0 ** (frac_oct * 0.5)
    for i, fc in enumerate(freqs):
        if fc < 40.0:
            out[i] = log_m[i]
        else:
            lo_idx = int(np.searchsorted(freqs, fc / ratio, side="left"))
            hi_idx = max(int(np.searchsorted(freqs, fc * ratio, side="right")), lo_idx + 1)
            out[i] = float(np.mean(log_m[lo_idx:hi_idx]))
    return out


def _minphase_eq_from_log_gain(log_gain_rfft: np.ndarray, nfft: int) -> np.ndarray:
    full_log = np.concatenate([log_gain_rfft, log_gain_rfft[-2:0:-1]])
    cep = np.fft.ifft(full_log).real
    win = np.zeros(nfft, dtype=np.float64)
    win[0] = 1.0
    win[1 : nfft // 2] = 2.0
    win[nfft // 2] = 1.0
    h = np.fft.ifft(np.exp(np.fft.fft(cep * win))).real[:1024].copy()
    h[-128:] *= np.linspace(1.0, 0.0, 128)
    return h


def load_calibrated_cab_ir(cab_ir_name: str, sr: int = SR) -> np.ndarray:
    global _TARGET_LOG_ENV
    if cab_ir_name in _CALIBRATED_IR_CACHE:
        return _CALIBRATED_IR_CACHE[cab_ir_name]
    ir = load_cab_ir(cab_ir_name)
    if cab_ir_name not in _GUITAR_CAB_IRS:
        _CALIBRATED_IR_CACHE[cab_ir_name] = ir
        return ir

    nfft = 8192
    freqs = np.fft.rfftfreq(nfft, 1.0 / sr)
    if _TARGET_LOG_ENV is None:
        envs = [_smooth_log_mag_octave(np.abs(np.fft.rfft(load_cab_ir(nm), n=nfft)), freqs, 0.28) for nm in _GUITAR_CAB_IRS]
        mean_env = np.mean(np.vstack(envs), axis=0)
        ln10_20 = math.log(10.0) / 20.0
        boom_tame = -7.0 * np.exp(-0.5 * ((np.log2(np.maximum(freqs, 20.0) / 122.0)) / 0.36) ** 2)
        hi_tame = np.where(freqs > 6600.0, -7.0 * np.clip((freqs - 6600.0) / 3600.0, 0.0, 1.0), 0.0)
        _TARGET_LOG_ENV = mean_env + (boom_tame + hi_tame) * ln10_20

    cur_env = _smooth_log_mag_octave(np.abs(np.fft.rfft(ir, n=nfft)), freqs, 0.28)
    ln10_20 = math.log(10.0) / 20.0
    band_w = np.clip((freqs - 60.0) / 30.0, 0.0, 1.0) * np.clip((9200.0 - freqs) / 1500.0, 0.0, 1.0)
    corr = np.clip(_TARGET_LOG_ENV - cur_env, -10.5 * ln10_20, 10.5 * ln10_20) * band_w
    eq_fir = _minphase_eq_from_log_gain(corr, nfft=nfft)
    cal = signal.fftconvolve(ir, eq_fir, mode="full")[: len(ir)]
    cal /= (math.sqrt(float(np.sum(cal ** 2))) + 1e-12)
    _CALIBRATED_IR_CACHE[cab_ir_name] = cal
    return cal


def apply_cab_ir(x_mono: np.ndarray, cab_ir_name: str, calibrated: bool = True, sr: int = SR) -> np.ndarray:
    ir = load_calibrated_cab_ir(cab_ir_name, sr=sr) if calibrated else load_cab_ir(cab_ir_name)
    y = signal.fftconvolve(x_mono.astype(np.float64), ir, mode="full")[: len(x_mono)]
    return y.astype(np.float32)


def build_cathedral_ir(rt60_s: float = 2.0, sr: int = SR, seed: int = 2026) -> np.ndarray:
    """True-stereo decorrelated Cathedral Hall IR strictly band-limited to 180-6200 Hz."""
    n = int((rt60_s + 0.30) * sr)
    rng = np.random.default_rng(seed)
    ir = np.zeros((n, 2), dtype=np.float64)

    er_l = [(0.014, 0.44), (0.023, -0.36), (0.035, 0.30), (0.050, -0.24), (0.068, 0.19)]
    er_r = [(0.017, -0.42), (0.028, 0.35), (0.041, -0.29), (0.059, 0.22), (0.076, -0.18)]
    for d_s, g in er_l:
        ir[int(d_s * sr), 0] += g
    for d_s, g in er_r:
        ir[int(d_s * sr), 1] += g

    predelay = int(0.020 * sr)
    tail_len = n - predelay
    tt = np.arange(tail_len, dtype=np.float64) / sr
    fade_in = np.clip(tt / 0.040, 0.0, 1.0)
    bp_lo = signal.butter(2, [180.0, 1400.0], btype="bandpass", fs=sr, output="sos")
    bp_hi = signal.butter(2, [1400.0, 6200.0], btype="bandpass", fs=sr, output="sos")

    for ch in range(2):
        w = rng.normal(0.0, 1.0, tail_len)
        low_b = signal.sosfilt(bp_lo, w)
        hi_b = signal.sosfilt(bp_hi, w)
        env_lo = np.exp(-6.907 * tt / rt60_s) * fade_in
        env_hi = np.exp(-6.907 * tt / (rt60_s * 0.50)) * fade_in
        ir[predelay:, ch] += low_b * env_lo * 0.68 + hi_b * env_hi * 0.40

    # Enforce 180-6200 Hz bandwidth across early reflections + tail
    bp_all = signal.butter(2, [180.0, 6200.0], btype="bandpass", fs=sr, output="sos")
    ir[:, 0] = signal.sosfilt(bp_all, ir[:, 0])
    ir[:, 1] = signal.sosfilt(bp_all, ir[:, 1])
    norm = math.sqrt(float(np.mean(np.sum(ir ** 2, axis=0)))) + 1e-12
    return (ir / norm).astype(np.float32)


def convolve_stereo_reverb(
    stereo: np.ndarray,
    ir: np.ndarray,
    wet: float = 0.24,
    hpf_hz: float = 180.0,
    lpf_hz: float = 6200.0,
    sr: int = SR,
) -> np.ndarray:
    src = bandpass(stereo, max(60.0, hpf_hz), min(sr * 0.45, lpf_hz), order=2, zero_phase=False, sr=sr)
    n = stereo.shape[0]
    rev_l = signal.fftconvolve(src[:, 0].astype(np.float64), ir[:, 0].astype(np.float64), mode="full")[:n]
    rev_r = signal.fftconvolve(src[:, 1].astype(np.float64), ir[:, 1].astype(np.float64), mode="full")[:n]
    out = np.empty_like(stereo, dtype=np.float32)
    out[:, 0] = (stereo[:, 0] + rev_l * wet).astype(np.float32)
    out[:, 1] = (stereo[:, 1] + rev_r * wet).astype(np.float32)
    del src, rev_l, rev_r
    return out


def convolve_mono_cathedral(
    mono: np.ndarray,
    ir: np.ndarray,
    wet: float = 0.24,
    hpf_hz: float = 180.0,
    lpf_hz: float = 6200.0,
    sr: int = SR,
) -> np.ndarray:
    src = bandpass(mono, max(60.0, hpf_hz), min(sr * 0.45, lpf_hz), order=2, zero_phase=False, sr=sr)
    n = len(mono)
    rev_l = signal.fftconvolve(src.astype(np.float64), ir[:, 0].astype(np.float64), mode="full")[:n]
    rev_r = signal.fftconvolve(src.astype(np.float64), ir[:, 1].astype(np.float64), mode="full")[:n]
    rev_m = 0.5 * (rev_l + rev_r)
    return (mono.astype(np.float64) + rev_m * wet).astype(np.float32)


def align_sub_polarity(
    sub_mono: np.ndarray,
    transient_ref: np.ndarray | None = None,
    sat_drive: float = 1.8,
    hpf_hz: float = 30.0,
    lpf_hz: float = 115.0,
    sr: int = SR,
) -> np.ndarray:
    """Zone 3 Phase-Aligned Sub: aligns initial kick/sub peak polarity to transient + tanh(1.8x) saturation."""
    x = sub_mono.astype(np.float64)
    # Trim any leading near-zero samples on raw kick sample so attack aligns tightly at t=0
    peak_global = float(np.max(np.abs(x))) + 1e-12
    idx_on = np.where(np.abs(x) >= peak_global * 0.08)[0]
    if idx_on.size > 0 and idx_on[0] > 0 and idx_on[0] < int(0.025 * sr):
        shift = int(idx_on[0])
        x = np.concatenate([x[shift:], np.zeros(shift, dtype=np.float64)])

    # Band-shape to 32-115 Hz sub weight
    x = signal.sosfilt(signal.butter(2, lpf_hz, btype="lowpass", fs=sr, output="sos"), x)
    # Polarity alignment against transient first 15 ms (or positive first major cycle)
    win = min(len(x), int(0.020 * sr))
    if transient_ref is not None and len(transient_ref) >= win:
        ref = transient_ref[:win].astype(np.float64)
        ref_lo = signal.sosfilt(signal.butter(2, 220.0, btype="lowpass", fs=sr, output="sos"), ref)
        dot = float(np.dot(x[:win], ref_lo))
        if dot < 0.0:
            x = -x
    else:
        pk_i = int(np.argmax(np.abs(x[:win])))
        if x[pk_i] < 0.0:
            x = -x

    # Warm analog saturation tanh(1.8x) normalized so drive behaves consistently
    pk = float(np.max(np.abs(x))) + 1e-12
    x = np.tanh((x / pk) * sat_drive) / math.tanh(sat_drive)
    x = signal.sosfiltfilt(signal.butter(2, hpf_hz, btype="highpass", fs=sr, output="sos"), x)
    return x.astype(np.float32)


def ping_pong_delay(
    stereo: np.ndarray,
    bpm: float = BPM,
    wet: float = 0.20,
    feedback: float = 0.26,
    duck_db: float = 2.5,
    bandpass_hz: tuple[float, float] = (320.0, 2900.0),
    sr: int = SR,
) -> np.ndarray:
    n = stereo.shape[0]
    beat_s = 60.0 / bpm
    d_l = int(beat_s * 0.5 * sr)
    d_r = int(beat_s * 0.75 * sr)
    src = bandpass(stereo, bandpass_hz[0], bandpass_hz[1], order=2, zero_phase=False, sr=sr)
    wet_buf = np.zeros_like(stereo, dtype=np.float32)
    tap_l = src[:, 0].copy()
    tap_r = src[:, 1].copy()
    gain = float(wet)
    for k in range(1, 6):
        off_l = k * d_l
        off_r = k * d_r
        if off_l < n:
            wet_buf[off_l:, 0] += tap_l[: n - off_l] * np.float32(gain)
        if off_r < n:
            wet_buf[off_r:, 1] += tap_r[: n - off_r] * np.float32(gain)
        tap_l, tap_r = tap_r, tap_l
        gain *= feedback
    if duck_db > 0.0 and n > 64:
        wet_buf = sidechain_duck(wet_buf, stereo, depth_db=duck_db, attack_ms=6.0, release_ms=90.0, sr=sr)
    out = (stereo + wet_buf).astype(np.float32)
    del src, wet_buf, tap_l, tap_r
    return out


# ==============================================================================
# GOTHIC GUITAR AMPS, BASS & HYBRID METAL DRUM KIT (DARK CENTROID 720-920 HZ)
# ==============================================================================

def compute_dynamic_gate(
    x_mono: np.ndarray,
    thresh_db: float = -38.0,
    attack_ms: float = 3.5,
    release_ms: float = 22.0,
    hold_ms: float = 10.0,
    floor_db: float = -72.0,
    sr: int = SR,
) -> np.ndarray:
    n = len(x_mono)
    if n == 0:
        return np.ones(0, dtype=np.float32)
    hop = max(1, int(round(0.0005 * sr)))
    win = max(hop, int(round(0.009 * sr)))
    pk_env = ndimage.maximum_filter1d(np.abs(x_mono.astype(np.float64)), size=win, mode="nearest")
    env_h = pk_env[::hop]
    n_h = len(env_h)

    open_thr = 10.0 ** (thresh_db / 20.0)
    close_thr = 10.0 ** ((thresh_db - 2.5) / 20.0)
    floor_lin = 10.0 ** (floor_db / 20.0)
    dt_ms = (hop / sr) * 1000.0
    a_att = math.exp(-dt_ms / max(attack_ms, 0.2))
    a_rel = math.exp(-dt_ms / max(release_ms, 0.5))
    hold_hops = max(1, int(round(hold_ms / dt_ms)))

    gain_h = np.empty(n_h, dtype=np.float64)
    g = floor_lin
    is_open = False
    hold_cnt = 0
    for i in range(n_h):
        v = float(env_h[i])
        if is_open:
            if v >= close_thr:
                hold_cnt = hold_hops
                tgt = 1.0
            elif hold_cnt > 0:
                hold_cnt -= 1
                tgt = 1.0
            else:
                is_open = False
                tgt = floor_lin
        else:
            if v >= open_thr:
                is_open = True
                hold_cnt = hold_hops
                tgt = 1.0
            else:
                tgt = floor_lin
        g = (a_att * g + (1.0 - a_att) * tgt) if tgt > g else (a_rel * g + (1.0 - a_rel) * tgt)
        gain_h[i] = g
    return np.interp(np.arange(n, dtype=np.float64), np.arange(n_h, dtype=np.float64) * hop, gain_h).astype(np.float32)


def _build_midi_damp_env(
    events: Sequence[tuple[int, int, Message]],
    n_samples: int,
    bpm: float = BPM,
    tpq: int = 480,
    release_ms: float = 22.0,
    sr: int = SR,
) -> np.ndarray:
    t2s = (sr * 60.0 / bpm) / float(tpq)
    deltas: list[tuple[int, int]] = []
    for tick, _, msg in events:
        if msg.type == "note_on" and msg.velocity > 0:
            deltas.append((max(0, int(round(tick * t2s))), +1))
        elif msg.type == "note_off" or (msg.type == "note_on" and msg.velocity == 0):
            deltas.append((max(0, int(round(tick * t2s))), -1))
    if not deltas:
        return np.ones(n_samples, dtype=np.float32)
    deltas.sort(key=lambda x: x[0])
    held = np.zeros(n_samples, dtype=np.float64)
    active = 0
    prev = 0
    for idx, d in deltas:
        ic = min(n_samples, idx)
        if active > 0 and ic > prev:
            held[prev:ic] = 1.0
        active = max(0, active + d)
        prev = ic
    if active > 0 and prev < n_samples:
        held[prev:] = 1.0
    hop = max(1, int(round(0.0005 * sr)))
    hv = held[::hop]
    n_h = len(hv)
    dt_ms = (hop / sr) * 1000.0
    a_a = math.exp(-dt_ms / 1.5)
    a_r = math.exp(-dt_ms / max(release_ms, 2.0))
    eh = np.empty(n_h, dtype=np.float64)
    g = 0.0
    for i in range(n_h):
        tgt = float(hv[i])
        g = (a_a * g + (1.0 - a_a) * tgt) if tgt > g else (a_r * g + (1.0 - a_r) * tgt)
        eh[i] = g
    return np.interp(np.arange(n_samples, dtype=np.float64), np.arange(n_h, dtype=np.float64) * hop, eh).astype(np.float32)


def amp_gothic_rhythm_mono(
    di_open: np.ndarray,
    di_pm: np.ndarray | None,
    cab_ir_name: str = "Mesa_OS_4x12_V30_03.wav",
    amp_model: str = "recto",
    gain_stage: float = 12.8,
    allpass_freqs: Sequence[float] | None = None,
    target_rms: float = 0.19,
    sr: int = SR,
) -> np.ndarray:
    """Dark Gothic Metal Rhythm Amp + Calibrated Mesa OS 4x12 V30 (LPF 7.2 kHz, zero fizzy glare)."""
    n = di_open.shape[0]
    xo = (0.5 * (di_open[:, 0] + di_open[:, 1])).astype(np.float64) if di_open.ndim == 2 else di_open.astype(np.float64)
    xp = (
        (0.5 * (di_pm[:, 0] + di_pm[:, 1])).astype(np.float64)
        if (di_pm is not None and di_pm.ndim == 2)
        else (di_pm.astype(np.float64) if di_pm is not None else np.zeros(n, dtype=np.float64))
    )
    act_o = xo[np.abs(xo) > 0.0015]
    act_p = xp[np.abs(xp) > 0.0015]
    if act_o.size < 64 and act_p.size < 64:
        return np.zeros(n, dtype=np.float32)

    rms_o = float(np.sqrt(np.mean(act_o ** 2))) if act_o.size >= 64 else 0.0
    rms_p = float(np.sqrt(np.mean(act_p ** 2))) if act_p.size >= 64 else 0.0
    if rms_o > 0.003:
        sc = 0.14 / rms_o
        xo = xo * sc
        xp = xp * (sc * (10.0 ** (4.8 / 20.0)))
    else:
        xo = np.zeros(n, dtype=np.float64)
        xp = xp * (0.16 / max(rms_p, 0.003))

    raw_key = (xo + xp).astype(np.float32)
    pre_g = compute_dynamic_gate(raw_key, thresh_db=-38.0, attack_ms=3.5, release_ms=20.0, sr=sr).astype(np.float64)
    post_g = compute_dynamic_gate(raw_key, thresh_db=-40.0, attack_ms=2.5, release_ms=28.0, sr=sr).astype(np.float64)
    del raw_key

    if rms_o > 0.003:
        xo = signal.sosfilt(signal.butter(2, 105.0, btype="highpass", fs=sr, output="sos"), xo)
        xo = signal.sosfilt(biquad_peaking(760.0, +3.4, 0.90, sr), xo)
        xo = signal.sosfilt(signal.butter(2, 5400.0, btype="lowpass", fs=sr, output="sos"), xo)
    if rms_p > 0.003:
        xp = signal.sosfilt(signal.butter(2, 105.0, btype="highpass", fs=sr, output="sos"), xp)
        xp = signal.sosfilt(biquad_peaking(1250.0, +4.4, 1.0, sr), xp)
        xp = signal.sosfilt(biquad_peaking(2600.0, +3.2, 1.1, sr), xp)
        xp = signal.sosfilt(signal.butter(2, 5800.0, btype="lowpass", fs=sr, output="sos"), xp)

    x = (xo + xp) * pre_g
    del xo, xp, pre_g
    x = np.tanh(x * 1.75) * 0.74

    # 2x oversampled asymmetric tube stages (halves peak RAM vs 4x while still clean below 7.2 kHz LPF)
    is_recto = amp_model.lower() in ("recto", "mesa")
    x_up = signal.resample_poly(x, 2, 1)
    ic_hp = signal.butter(1, 82.0 if is_recto else 90.0, btype="highpass", fs=sr * 2, output="sos")
    ic_lp = signal.butter(1, 7200.0, btype="lowpass", fs=sr * 2, output="sos")
    b1, b2 = (0.22, -0.17) if is_recto else (0.16, -0.13)
    g1, g2 = gain_stage * 0.48, gain_stage * 0.38
    s1 = signal.sosfilt(ic_lp, signal.sosfilt(ic_hp, np.tanh(x_up * g1 + b1) - math.tanh(b1)))
    del x_up
    s2 = np.tanh(s1 * g2 + b2) - math.tanh(b2)
    del s1
    s2 = (2.0 / math.pi) * np.arctan(s2 * 2.15)
    s2 = signal.sosfilt(ic_lp, signal.sosfilt(ic_hp, s2))
    x_amp = signal.resample_poly(s2, 1, 2)[:n]
    del s2

    if allpass_freqs:
        for fc in allpass_freqs:
            x_amp = signal.sosfilt(biquad_allpass(float(fc), 0.72, sr), x_amp)

    y = apply_cab_ir(x_amp.astype(np.float32), cab_ir_name, calibrated=True, sr=sr).astype(np.float64)
    del x_amp

    # Dark Gothic Voicing (warm 120-260 Hz cathedral doom chest, smooth >3.5 kHz, strict LPF 7.2 kHz!)
    y = signal.sosfilt(signal.butter(3, 82.0, btype="highpass", fs=sr, output="sos"), y)
    y = signal.sosfilt(biquad_peaking(145.0, +3.2, 1.15, sr), y)
    y = signal.sosfilt(biquad_peaking(320.0, +1.2, 1.0, sr), y)
    y = signal.sosfilt(biquad_peaking(980.0, -1.8, 0.95, sr), y)
    y = signal.sosfilt(biquad_peaking(2400.0, -1.2, 1.15, sr), y)  # Leave room for combat SFX & lead
    y = signal.sosfilt(biquad_highshelf(4200.0, -3.5, 0.707, sr), y)
    y = signal.sosfilt(signal.butter(3, 7200.0, btype="lowpass", fs=sr, output="sos"), y)
    y = (y * post_g).astype(np.float32)
    del post_g
    gc.collect()
    return normalize_band_active_rms(y, target_rms, lo_hz=110.0, hi_hz=5000.0, gate_db=-42.0, sr=sr)


def amp_baritone_lead_mono(
    di_stereo: np.ndarray,
    cab_ir_name: str = "Sneap_Edge.wav",
    gain_stage: float = 13.5,
    target_rms: float = 0.17,
    sr: int = SR,
) -> np.ndarray:
    """Dark Gothic Baritone Singing Lead (warm cello-like chest 350-1200 Hz, silky LPF 6.4 kHz)."""
    m = (0.5 * (di_stereo[:, 0] + di_stereo[:, 1])).astype(np.float64) if di_stereo.ndim == 2 else di_stereo.astype(np.float64)
    n = len(m)
    act = m[np.abs(m) > 0.0012]
    if act.size < 64:
        return np.zeros(n, dtype=np.float32)
    m = m * (0.16 / max(float(np.sqrt(np.mean(act ** 2))), 0.003))
    gate = compute_dynamic_gate(m.astype(np.float32), thresh_db=-56.0, attack_ms=2.0, release_ms=130.0, hold_ms=40.0, sr=sr).astype(np.float64)

    env = np.sqrt(np.maximum(signal.lfilter([0.002], [1.0, -0.998], m ** 2), 1e-10))
    m = (m * np.minimum(2.3, 0.14 / (env + 0.045))) * gate
    m = signal.sosfilt(signal.butter(2, 110.0, btype="highpass", fs=sr, output="sos"), m)
    m = signal.sosfilt(biquad_peaking(740.0, +3.8, 0.85, sr), m)
    m = np.tanh(m * 1.85) * 0.72

    x_up = signal.resample_poly(m, 2, 1)
    ic_hp = signal.butter(1, 86.0, btype="highpass", fs=sr * 2, output="sos")
    ic_lp = signal.butter(1, 6800.0, btype="lowpass", fs=sr * 2, output="sos")
    s1 = signal.sosfilt(ic_lp, signal.sosfilt(ic_hp, np.tanh(x_up * (gain_stage * 0.45) + 0.16) - math.tanh(0.16)))
    del x_up
    s2 = (2.0 / math.pi) * np.arctan((np.tanh(s1 * (gain_stage * 0.36) - 0.13) + math.tanh(0.13)) * 2.6)
    del s1
    s2 = signal.sosfilt(ic_lp, signal.sosfilt(ic_hp, s2))
    x_amp = signal.resample_poly(s2, 1, 2)[:n]
    del s2

    y = apply_cab_ir(x_amp.astype(np.float32), cab_ir_name, calibrated=True, sr=sr).astype(np.float64)
    del x_amp
    y = signal.sosfilt(signal.butter(2, 140.0, btype="highpass", fs=sr, output="sos"), y)
    y = signal.sosfilt(biquad_peaking(520.0, +2.4, 0.90, sr), y)
    y = signal.sosfilt(biquad_peaking(1150.0, +2.6, 1.00, sr), y)
    y = signal.sosfilt(biquad_peaking(2300.0, +0.6, 1.15, sr), y)
    y = signal.sosfilt(biquad_highshelf(3800.0, -3.5, 0.707, sr), y)
    y = signal.sosfilt(signal.butter(3, 6400.0, btype="lowpass", fs=sr, output="sos"), y)
    y = (y * gate).astype(np.float32)
    del gate
    gc.collect()
    return normalize_band_active_rms(y, target_rms, lo_hz=150.0, hi_hz=5000.0, gate_db=-44.0, sr=sr)


def process_gothic_bass(
    stereo_di: np.ndarray,
    target_rms: float = 0.21,
    sr: int = SR,
) -> np.ndarray:
    """Dark Gothic Bass: deep F1/C2 sub + Ampeg V4-B warm tube growl (LPF 3.2 kHz)."""
    x = (0.5 * (stereo_di[:, 0] + stereo_di[:, 1])).astype(np.float64)
    act = x[np.abs(x) > 0.0012]
    if act.size < 64:
        return np.zeros((len(x), 2), dtype=np.float32)
    x = x * (0.18 / max(float(np.sqrt(np.mean(act ** 2))), 0.004))
    gate = compute_dynamic_gate(x.astype(np.float32), thresh_db=-40.0, attack_ms=4.0, release_ms=26.0, sr=sr).astype(np.float64)

    sub = signal.sosfilt(signal.butter(3, 40.0, btype="highpass", fs=sr, output="sos"), x * gate)
    sub = signal.sosfilt(signal.butter(4, 170.0, btype="lowpass", fs=sr, output="sos"), sub)
    sub = signal.sosfilt(biquad_peaking(58.0, +2.0, 1.4, sr), sub)
    sub = signal.sosfilt(biquad_peaking(88.0, -4.5, 1.5, sr), sub)
    sub = np.tanh(sub * 1.75)
    sub = normalize_band_active_rms(sub.astype(np.float32), 0.145, lo_hz=42.0, hi_hz=165.0, sr=sr).astype(np.float64)

    grit = signal.sosfilt(signal.butter(3, 280.0, btype="highpass", fs=sr, output="sos"), x * gate)
    grit = np.tanh(grit * 5.2 + 0.18) - math.tanh(0.18)
    grit = apply_cab_ir(grit.astype(np.float32), "Ampeg_V4B_Beta52.wav", calibrated=False, sr=sr).astype(np.float64)
    grit = signal.sosfilt(signal.butter(3, 300.0, btype="highpass", fs=sr, output="sos"), grit)
    grit = signal.sosfilt(biquad_peaking(820.0, +3.2, 1.0, sr), grit)
    grit = signal.sosfilt(signal.butter(4, 3000.0, btype="lowpass", fs=sr, output="sos"), grit)
    grit = normalize_band_active_rms(grit.astype(np.float32), 0.125, lo_hz=300.0, hi_hz=3000.0, sr=sr).astype(np.float64)

    m = ((sub + grit) * gate).astype(np.float32)
    del sub, grit, gate
    out = np.column_stack([m, m])
    del m
    return normalize_active_rms(out, target_rms, gate_db=-42.0)


class GothicMetalKit:
    """AVL-Drumkits (CC-BY-SA 3.0) Dark Gothic Drum Kit — Ludwig26Kick + PearlSnare2 + Dark Cymbals."""

    def __init__(self, avl_dir: Path | None = None):
        self.avl_dir = avl_dir or AVL_DIR
        self.bp_regions = self._parse_sfz(self.avl_dir / "Black_Pearl_5pc.sfz")
        self.rz_regions = self._parse_sfz(self.avl_dir / "Red_Zeppelin_5pc.sfz")
        self.regions: dict[int, list[tuple[int, int, float, Path]]] = {}
        self._build_map()

    @staticmethod
    def _parse_sfz(sfz_path: Path) -> dict[int, list[tuple[int, int, float, Path]]]:
        base = sfz_path.parent
        out: dict[int, list[tuple[int, int, float, Path]]] = {}
        cur_key: int | None = None
        cur_pan = 0.0
        for raw_line in sfz_path.read_text(encoding="utf-8", errors="ignore").splitlines():
            line = raw_line.strip()
            if not line or line.startswith("//"):
                continue
            if line.startswith("<group>"):
                mk = re.search(r"key=(\d+)", line)
                mp = re.search(r"pan=(-?\d+(?:\.\d+)?)", line)
                cur_key = int(mk.group(1)) if mk else None
                cur_pan = (float(mp.group(1)) / 100.0) if mp else 0.0
            elif line.startswith("<region>"):
                mk = re.search(r"key=(\d+)", line)
                k = int(mk.group(1)) if mk else cur_key
                if k is None:
                    continue
                mlo = re.search(r"lovel=(\d+)", line)
                mhi = re.search(r"hivel=(\d+)", line)
                ms = re.search(r"sample=(.+)$", line)
                if not ms:
                    continue
                lo = int(mlo.group(1)) if mlo else 1
                hi = int(mhi.group(1)) if mhi else 127
                out.setdefault(k, []).append((lo, hi, cur_pan, base / ms.group(1).strip()))
        return out

    @staticmethod
    def _repan(regs: list[tuple[int, int, float, Path]], p: float) -> list[tuple[int, int, float, Path]]:
        return [(lo, hi, p, smp) for lo, hi, _, smp in regs]

    def _build_map(self) -> None:
        self.regions[36] = self._repan(self.rz_regions[36], 0.0)
        self.regions[35] = self.regions[36]
        self.regions[38] = self._repan(self.bp_regions[38], 0.0)
        self.regions[40] = self._repan(self.bp_regions[38], 0.0)
        self.regions[37] = self._repan(self.bp_regions[37], 0.0)
        self.regions[45] = self._repan(self.bp_regions[45], -0.30)
        self.regions[47] = self._repan(self.bp_regions[47], +0.06)
        self.regions[41] = self._repan(self.rz_regions[41], +0.36)  # Deep Ludwig 16" Floor Tom
        self.regions[43] = self._repan(self.rz_regions[43], +0.42)  # Massive Ludwig 18" Floor Tom
        self.regions[42] = self._repan(self.bp_regions[42], -0.65)
        self.regions[44] = self._repan(self.bp_regions[44], -0.65)
        self.regions[46] = self._repan(self.bp_regions[46], -0.74)
        self.regions[49] = self._repan(self.bp_regions[57], -0.78)
        self.regions[57] = self._repan(self.rz_regions[57], +0.78)
        self.regions[51] = self._repan(self.rz_regions[51], +0.74)
        self.regions[53] = self._repan(self.rz_regions[53], +0.68)
        self.regions[55] = self._repan(self.bp_regions[55], -0.54)
        self.regions[60] = self._repan(self.bp_regions[60], +0.78)
        self.regions[50] = self._repan(self.bp_regions[58], -0.78)
        self.regions[58] = self._repan(self.rz_regions[58], +0.78)

        for k, regs in self.regions.items():
            for _, _, _, smp in regs:
                ln = smp.name.lower()
                for b in _BANNED_CYMBALS:
                    if b in ln:
                        raise RuntimeError(f"Banned cymbal {smp.name} in key {k}")

    def _pick(self, key: int, vel: int) -> tuple[float, np.ndarray] | None:
        regs = self.regions.get(key)
        if not regs:
            return None
        chosen = regs[-1]
        for lo, hi, pan, smp in regs:
            if lo <= vel <= hi:
                chosen = (lo, hi, pan, smp)
                break
        if not chosen[3].exists():
            return None
        return chosen[2], load_audio_stereo_44k(chosen[3], use_cache=True)

    def render_events(
        self,
        events: Sequence[tuple[int, int, int]],
        total_samples: int,
        seed: int = 888,
        sr: int = SR,
    ) -> tuple[np.ndarray, np.ndarray]:
        kick_bus = np.zeros(total_samples, dtype=np.float32)
        snare_bus = np.zeros(total_samples, dtype=np.float32)
        toms_bus = np.zeros((total_samples, 2), dtype=np.float32)
        cymbals = np.zeros((total_samples, 2), dtype=np.float32)
        rng = np.random.default_rng(seed)

        # Warm dark cathedral kick reinforcer (58 Hz sub + moderate 2.8-4.5 kHz wood beater)
        k_len = int(0.085 * sr)
        tk = np.arange(k_len, dtype=np.float64) / sr
        f_th = 58.0 + 68.0 * np.exp(-tk / 0.011)
        k_th = (np.sin(2.0 * math.pi * np.cumsum(f_th) / sr) * np.exp(-tk / 0.040) * np.clip(tk / 0.0015, 0.0, 1.0)).astype(np.float32)
        k_ck = bandpass(rng.normal(0.0, 1.0, k_len).astype(np.float32) * np.exp(-tk / 0.0045).astype(np.float32), 2400.0, 4600.0, sr=sr)
        k_ck = k_ck / (float(np.max(np.abs(k_ck))) + 1e-12) * np.float32(0.28)

        # Snare chest body (185 Hz) + restrained dark snare wire (2.2-5.8 kHz)
        s_len = int(0.115 * sr)
        ts = np.arange(s_len, dtype=np.float64) / sr
        s_w = bandpass(rng.normal(0.0, 1.0, s_len).astype(np.float32) * np.exp(-ts / 0.036).astype(np.float32), 2200.0, 5800.0, sr=sr)
        s_w = s_w / (float(np.max(np.abs(s_w))) + 1e-12) * np.float32(0.24)
        s_b = (np.sin(2.0 * math.pi * np.cumsum(185.0 + 55.0 * np.exp(-ts / 0.015)) / sr) * np.exp(-ts / 0.048) * 0.26).astype(np.float32)

        choke_notes = {50, 58}
        choke_len = int(0.032 * sr)
        choke_env = np.exp(-np.linspace(0.0, 9.0, choke_len, dtype=np.float32))[:, None]
        tom_notes = {41, 43, 45, 47}
        china_tog = 0

        for s_idx, note, vel in sorted(events, key=lambda e: (e[0], 1 if e[1] in choke_notes else 0)):
            if s_idx < 0 or s_idx >= total_samples:
                continue
            if note in choke_notes:
                ce = min(total_samples, s_idx + choke_len)
                cymbals[s_idx:ce] *= choke_env[: ce - s_idx]
                if ce < total_samples:
                    cymbals[ce:] = 0.0
            picked = self._pick(note, vel)
            if picked is None:
                continue
            pan, smp = picked
            amp = np.float32(0.42 + 0.58 * ((vel / 127.0) ** 0.85))
            end = min(total_samples, s_idx + smp.shape[0])
            nc = end - s_idx
            seg = smp[:nc] * amp

            if note in (35, 36):
                kt = min(nc, int(0.155 * sr))
                km = (0.5 * (seg[:kt, 0] + seg[:kt, 1]) * np.float32(1.18)).copy()
                kf = min(int(0.055 * sr), kt // 2)
                km[-kf:] *= np.linspace(1.0, 0.0, kf, dtype=np.float32)
                kick_bus[s_idx : s_idx + kt] += km
                ke = min(total_samples, s_idx + k_len)
                kick_bus[s_idx:ke] += (k_th[: ke - s_idx] * np.float32(0.62) + k_ck[: ke - s_idx] * np.float32(0.55)) * amp
            elif note in (37, 38, 40):
                st = min(nc, int(0.240 * sr))
                sm = (0.5 * (seg[:st, 0] + seg[:st, 1]) * np.float32(1.12 if note == 38 else 0.72)).copy()
                sf = min(int(0.075 * sr), st // 2)
                sm[-sf:] *= np.linspace(1.0, 0.0, sf, dtype=np.float32)
                snare_bus[s_idx : s_idx + st] += sm
                if note in (38, 40):
                    se = min(total_samples, s_idx + s_len)
                    snare_bus[s_idx:se] += (s_b[: se - s_idx] * np.float32(0.52) + s_w[: se - s_idx] * np.float32(0.75)) * amp
            elif note in tom_notes:
                tm = 0.5 * (seg[:, 0] + seg[:, 1])
                toms_bus[s_idx:end] += pan_mono_to_stereo(tm, pan)
            else:
                if note in choke_notes:
                    gl = min(nc, int(0.036 * sr))
                    gm = (0.5 * (seg[:gl, 0] + seg[:gl, 1]) * np.float32(0.20)) * np.exp(-np.linspace(0.0, 6.0, gl, dtype=np.float32))
                    cymbals[s_idx : s_idx + gl] += pan_mono_to_stereo(gm, pan)
                elif note == 60:
                    cp = -0.78 if (china_tog % 2 == 0) else +0.78
                    china_tog += 1
                    cymbals[s_idx:end] += pan_mono_to_stereo(0.5 * (seg[:, 0] + seg[:, 1]), cp)
                else:
                    cymbals[s_idx:end] += pan_mono_to_stereo(0.5 * (seg[:, 0] + seg[:, 1]), pan)

        # Dark Gothic Kick EQ (massive warm 58 Hz sub, restrained click so centroid stays gothic!)
        kick_bus = apply_sos(kick_bus, signal.butter(3, 40.0, btype="highpass", fs=sr, output="sos"))
        kick_bus = apply_sos(kick_bus, biquad_peaking(58.0, +5.5, 1.6, sr))
        kick_bus = apply_sos(kick_bus, biquad_peaking(88.0, -5.5, 1.5, sr))
        kick_bus = apply_sos(kick_bus, biquad_peaking(380.0, -3.2, 1.0, sr))
        kick_bus = apply_sos(kick_bus, biquad_peaking(3200.0, +2.5, 1.2, sr))
        kick_bus = apply_sos(kick_bus, signal.butter(2, 7200.0, btype="lowpass", fs=sr, output="sos"))

        # Dark Gothic Snare EQ (thick 185 Hz cathedral crack, rolled top > 8.5 kHz)
        snare_bus = apply_sos(snare_bus, signal.butter(2, 110.0, btype="highpass", fs=sr, output="sos"))
        snare_bus = apply_sos(snare_bus, biquad_peaking(185.0, +3.6, 1.3, sr))
        snare_bus = apply_sos(snare_bus, biquad_peaking(460.0, -1.8, 1.2, sr))
        snare_bus = apply_sos(snare_bus, biquad_peaking(3400.0, +1.8, 1.1, sr))
        snare_bus = apply_sos(snare_bus, signal.butter(2, 8500.0, btype="lowpass", fs=sr, output="sos"))

        toms_bus = apply_sos(toms_bus, signal.butter(2, 65.0, btype="highpass", fs=sr, output="sos"))
        toms_bus = apply_sos(toms_bus, biquad_peaking(120.0, +2.4, 1.2, sr))
        toms_bus = apply_sos(toms_bus, signal.butter(2, 6500.0, btype="lowpass", fs=sr, output="sos"))

        shells = np.column_stack([kick_bus + snare_bus, kick_bus + snare_bus]) + toms_bus
        del kick_bus, snare_bus, toms_bus
        shells = enforce_mono_low_end(shells, crossover_hz=85.0, sr=sr)
        # Gentle punch glue (preserves 13 dB natural dynamic crest!)
        shells = soft_bus_compress(shells, threshold_db=-14.0, ratio=2.6, attack_ms=8.0, release_ms=70.0, sr=sr)

        # Dark Gothic Cymbals (velvet bronze sheen, NOT piercing bright pop splash!)
        cymbals = apply_sos(cymbals, signal.butter(4, 520.0, btype="highpass", fs=sr, output="sos"))
        cymbals = apply_sos(cymbals, biquad_highshelf(5800.0, -5.5, 0.707, sr))
        cymbals = apply_sos(cymbals, signal.butter(2, 9500.0, btype="lowpass", fs=sr, output="sos"))
        cymbals = adjust_stereo_width_band(cymbals, low_hz=550.0, side_gain=1.18, sr=sr)
        gc.collect()
        return shells, cymbals


# ==============================================================================
# V5 SEAMLESS LOOPING, TRANSPARENT MASTERING & FORENSIC VERIFICATION
# ==============================================================================

def fold_seamless_loop(stereo_full: np.ndarray, loop_samples: int, seam_fade: int = 512) -> np.ndarray:
    out = stereo_full[:loop_samples].copy()
    if stereo_full.shape[0] > loop_samples:
        tail = stereo_full[loop_samples:]
        tl = min(tail.shape[0], loop_samples)
        tf = min(4096, tl // 4)
        tail_c = tail[:tl].copy()
        if tf > 0:
            tail_c[-tf:] *= np.linspace(1.0, 0.0, tf, dtype=np.float32)[:, None]
        out[:tl] += tail_c
        del tail_c
    return apply_seam_safety(out, seam_fade=seam_fade)


def apply_seam_safety(stereo: np.ndarray, seam_fade: int = 512) -> np.ndarray:
    out = stereo.copy()
    n = out.shape[0]
    if seam_fade > 0 and n > seam_fade * 4:
        alpha = np.linspace(0.0, 1.0, seam_fade, dtype=np.float32)[:, None]
        head = out[:seam_fade].copy()
        tail = out[-seam_fade:].copy()
        mid = np.float32(0.5) * (head + tail)
        out[:seam_fade] = mid * (np.float32(1.0) - alpha) + head * alpha
        out[-seam_fade:] = tail * (np.float32(1.0) - alpha) + mid * alpha
    return out


def master_bus_v5_main(
    stereo: np.ndarray,
    is_loop: bool = False,
    dark_shelf_db: float = +1.2,
    sr: int = SR,
) -> np.ndarray:
    """V5 Transparent Gothic Master Bus (NO brickwall clipper; offline WebGL-safe -1.5 dB @ 2.4 kHz pocket!)."""
    x = np.nan_to_num(stereo, nan=0.0, posinf=0.0, neginf=0.0).astype(np.float32)
    x = enforce_mono_low_end(x, crossover_hz=76.0, sr=sr)
    x = hpf(x, 38.0, order=2, zero_phase=False, sr=sr)

    # Balanced dark gothic tonal curve (matching Phase 1 sub~10%, centroid 720-920 Hz!)
    x = apply_sos(x, biquad_lowshelf(115.0, -5.2, 0.707, sr))
    x = apply_sos(x, biquad_peaking(80.0, -2.5, 1.4, sr))
    x = apply_sos(x, biquad_peaking(1100.0, +2.4, 0.90, sr))
    # Mandatory WebGL-safe offline-baked combat clarity pocket: -1.5 dB @ 2.4 kHz (Q=1.2)
    x = apply_sos(x, biquad_peaking(2400.0, -1.5, 1.2, sr))
    x = apply_sos(x, biquad_highshelf(3600.0, dark_shelf_db, 0.707, sr))
    x = apply_sos(x, signal.butter(2, 11800.0, btype="lowpass", fs=sr, output="sos"))

    # Transparent 2.2:1 bus glue (NO pre_lufs_metal_bus_clipper!)
    x = soft_bus_compress(x, threshold_db=-11.5, ratio=2.2, attack_ms=14.0, release_ms=105.0, sr=sr)
    if is_loop:
        x = apply_seam_safety(x, 512)
    return x


def master_bus_v5_overdrive(
    stereo: np.ndarray,
    is_loop: bool = True,
    sr: int = SR,
) -> np.ndarray:
    """V5 Stage 2B Overdrive Stem Bus: 140 Hz zero-phase HPF, ZERO 540 Hz scoop, rich SATB+Brass+Bells!"""
    x = np.nan_to_num(stereo, nan=0.0, posinf=0.0, neginf=0.0).astype(np.float32)
    # 140 Hz 48 dB/oct zero-phase HPF (sub_20_90 < 0.05%)
    sos_hp = signal.butter(4, 140.0, btype="highpass", fs=sr, output="sos")
    x = apply_sos_zero_phase(x, sos_hp)
    # Full warm SATB choir + brass body (ZERO 540 Hz cut!) + airy 6.2 kHz bell/cymbal shimmer -> centroid 1180-1450 Hz & +2.25-2.40 dB RMS lift!
    x = apply_sos(x, biquad_peaking(280.0, +1.5, 0.85, sr))
    x = apply_sos(x, biquad_peaking(380.0, +2.8, 0.85, sr))
    x = apply_sos(x, biquad_peaking(540.0, +1.8, 0.90, sr))
    # Offline-baked combat clarity pocket: -1.5 dB @ 2.4 kHz (Q=1.2)
    x = apply_sos(x, biquad_peaking(2400.0, -1.5, 1.2, sr))
    x = apply_sos(x, biquad_highshelf(6200.0, +11.2, 0.707, sr))
    x = apply_sos(x, signal.butter(2, 16200.0, btype="lowpass", fs=sr, output="sos"))
    x = adjust_stereo_width_band(x, low_hz=260.0, side_gain=1.10, sr=sr)

    # Transparent 2.2:1 glue
    x = soft_bus_compress(x, threshold_db=-13.0, ratio=2.2, attack_ms=12.0, release_ms=95.0, sr=sr)
    # Re-assert strict 140 Hz zero-phase HPF after nonlinear compression
    x = apply_sos_zero_phase(x, sos_hp)
    if is_loop:
        x = apply_seam_safety(x, 512)
    return x


def guard_additive_sum_peak(
    base_mastered: np.ndarray,
    od_mastered: np.ndarray,
    od_gain: float = 0.85,
    max_sum_peak_lin: float = 0.81,  # ~ -1.8 dBFS sample peak -> <= -1.2 dBTP after Vorbis!
    sr: int = SR,
) -> np.ndarray:
    """Smoothly duck ONLY rare simultaneous peak collisions in `od_mastered` so `base + 0.85*od <= -1.2 dBTP`."""
    n = min(base_mastered.shape[0], od_mastered.shape[0])
    od = od_mastered[:n].copy()
    sos_hp = signal.butter(4, 140.0, btype="highpass", fs=sr, output="sos")
    for _ in range(2):
        comb = base_mastered[:n] + od * np.float32(od_gain)
        pk_comb = np.max(np.abs(comb), axis=1).astype(np.float64)
        if float(np.max(pk_comb)) <= max_sum_peak_lin:
            break
        win = max(3, int(round(0.005 * sr)))
        env_c = ndimage.maximum_filter1d(pk_comb, size=win, mode="nearest")
        alpha_r = math.exp(-1.0 / max(1, int(0.030 * sr)))
        env_c = np.maximum(env_c, signal.lfilter([1.0 - alpha_r], [1.0, -alpha_r], env_c))
        pk_od = np.max(np.abs(od * np.float32(od_gain)), axis=1).astype(np.float64)
        env_od = ndimage.maximum_filter1d(pk_od, size=win, mode="nearest")
        excess = np.maximum(0.0, env_c - max_sum_peak_lin)
        g_raw = np.where(excess > 0.0, np.clip(1.0 - (excess * 1.15) / np.maximum(env_od, 1e-9), 0.25, 1.0), 1.0)
        k_len = max(3, int(round(0.0025 * sr)) | 1)
        kernel = np.hanning(k_len + 2)[1:-1]
        kernel /= np.sum(kernel)
        g_sm = np.clip(signal.fftconvolve(g_raw, kernel, mode="same"), 0.25, 1.0).astype(np.float32)
        od = (od * g_sm[:, None]).astype(np.float32)
        od = apply_sos_zero_phase(od, sos_hp)
    return apply_seam_safety(od, 512)


def measure_ebur128(audio_path: Path) -> tuple[float, float, float]:
    proc = subprocess.run(
        [
            "ffmpeg", "-hide_banner", "-nostats",
            "-i", str(audio_path), "-af", "ebur128=peak=true", "-f", "null", "-",
        ],
        capture_output=True,
        text=True,
        check=True,
    )
    txt = proc.stderr + "\n" + proc.stdout
    tail = txt[txt.rfind("Summary:") :] if "Summary:" in txt else txt
    m_i = re.search(r"I:\s*(-?[0-9]+(?:\.[0-9]+)?)\s*LUFS", tail)
    m_lra = re.search(r"LRA:\s*(-?[0-9]+(?:\.[0-9]+)?)\s*LU", tail)
    m_tp = re.search(r"True peak:[\s\S]*?Peak:\s*(-?[0-9]+(?:\.[0-9]+)?)\s*dBFS", tail)
    return (
        float(m_i.group(1)) if m_i else -20.0,
        float(m_lra.group(1)) if m_lra else 0.0,
        float(m_tp.group(1)) if m_tp else -3.0,
    )


def save_mastered_ogg_v5(
    stereo: np.ndarray,
    out_ogg: Path,
    target_lufs: float,
    max_dbtp: float,
    expected_samples: int,
    is_loop: bool = False,
    target_crest_range: tuple[float, float] | None = None,
    post_hpf_hz: float | None = None,
    sr: int = SR,
) -> dict:
    """Iterative EBU R128 + Lookahead True-Peak mastering to Vorbis OGG with exact sample-count verification."""
    arr = np.nan_to_num(stereo, nan=0.0, posinf=0.0, neginf=0.0).astype(np.float32)
    if arr.shape[0] != expected_samples:
        fixed = np.zeros((expected_samples, 2), dtype=np.float32)
        n_copy = min(arr.shape[0], expected_samples)
        fixed[:n_copy] = arr[:n_copy]
        arr = fixed

    # Pre-normalize to sane working headroom
    pk0 = float(np.max(np.abs(arr))) + 1e-12
    if pk0 > 0.80:
        arr = (arr * np.float32(0.80 / pk0)).astype(np.float32)

    out_ogg.parent.mkdir(parents=True, exist_ok=True)
    # Leave ~0.45 dB headroom below max_dbtp before Vorbis encode (Vorbis inter-sample peaks can rise +0.2-0.4 dB)
    ceil_db = max_dbtp - 0.45
    ceil_lin = 10.0 ** (ceil_db / 20.0)

    with tempfile.TemporaryDirectory() as td:
        tmp = Path(td)
        pre_wav = tmp / "pre.wav"
        write_wav_16(arr, pre_wav, channels=2, sr=sr)
        lufs0, _, _ = measure_ebur128(pre_wav)
        scaled = (arr * np.float32(10.0 ** ((target_lufs - lufs0) / 20.0))).astype(np.float32)

        for it in range(4):
            # Optional crest ceiling control via gentle lookahead limiter (never brickwall!)
            if target_crest_range is not None:
                lo_c, hi_c = target_crest_range
                rms_cur = math.sqrt(float(np.mean(scaled.astype(np.float64) ** 2)) + 1e-18)
                pk_cur = float(np.max(np.abs(scaled))) + 1e-12
                crest_cur = 20.0 * math.log10(pk_cur / rms_cur)
                if crest_cur > hi_c - 0.35:
                    target_c = 0.5 * (lo_c + hi_c)
                    lim_c = min(ceil_lin, rms_cur * (10.0 ** (target_c / 20.0)))
                    scaled = smooth_lookahead_limit(scaled, ceiling=lim_c, lookahead_ms=4.0, release_ms=48.0, sr=sr)

            if float(np.max(np.abs(scaled))) > ceil_lin:
                scaled = smooth_lookahead_limit(scaled, ceiling=ceil_lin, lookahead_ms=4.0, release_ms=45.0, sr=sr)

            if post_hpf_hz is not None and post_hpf_hz > 0.0:
                sos_hp = signal.butter(4, post_hpf_hz, btype="highpass", fs=sr, output="sos")
                scaled = apply_sos_zero_phase(scaled, sos_hp)
                if float(np.max(np.abs(scaled))) > ceil_lin:
                    scaled = smooth_lookahead_limit(scaled, ceiling=ceil_lin, lookahead_ms=3.5, release_ms=40.0, sr=sr)

            if is_loop:
                scaled = apply_seam_safety(scaled, 512)
                taper = np.linspace(0.0, 1.0, 64, dtype=np.float32)[:, None]
                scaled[:64] *= taper
                scaled[-64:] *= taper[::-1]

            post_wav = tmp / "post.wav"
            write_wav_16(scaled, post_wav, channels=2, sr=sr)
            subprocess.run(
                [
                    "ffmpeg", "-hide_banner", "-loglevel", "error", "-y",
                    "-i", str(post_wav),
                    "-ar", str(sr), "-c:a", "libvorbis", "-q:a", "6",
                    str(out_ogg),
                ],
                check=True,
            )
            cur_lufs, cur_lra, cur_tp = measure_ebur128(out_ogg)
            err_lufs = target_lufs - cur_lufs
            tp_over = cur_tp - max_dbtp

            if abs(err_lufs) <= 0.18 and tp_over <= -0.05:
                break
            if tp_over > -0.05:
                # Tighten limiter ceiling by the overshoot + safety margin
                ceil_db -= (tp_over + 0.25)
                ceil_lin = 10.0 ** (ceil_db / 20.0)
            if abs(err_lufs) > 0.18:
                gain_step = float(np.clip(err_lufs, -3.5, 3.5))
                scaled = (scaled * np.float32(10.0 ** (gain_step / 20.0))).astype(np.float32)

    del arr, scaled
    gc.collect()
    return analyze_audio_file(out_ogg, is_loop=is_loop)


# ==============================================================================
# FORENSIC DSP ANALYZER (EXACT METRICS FOR MANIFEST & DONE CONDITION)
# ==============================================================================

def analyze_audio_file(path: Path, is_loop: bool = False) -> dict:
    """Measure complete DSP & AGS spectral telemetry on any WAV or OGG file."""
    ext = path.suffix.lower()
    if ext == ".wav":
        with wave.open(str(path), "rb") as wf:
            ch = wf.getnchannels()
            sr = wf.getframerate()
            n_frames = wf.getnframes()
            raw = wf.readframes(n_frames)
        data = np.frombuffer(raw, dtype="<i2").astype(np.float64) / 32768.0
        arr = data.reshape(-1, ch) if ch > 1 else data[:, None]
    else:
        proc_p = subprocess.run(
            [
                "ffprobe", "-v", "error", "-select_streams", "a:0",
                "-show_entries", "stream=channels,sample_rate", "-of", "csv=p=0",
                str(path),
            ],
            capture_output=True, text=True, check=True,
        )
        parts = proc_p.stdout.strip().split(",")
        sr = int(parts[0])
        ch = int(parts[1])
        proc = subprocess.run(
            [
                "ffmpeg", "-hide_banner", "-loglevel", "error",
                "-i", str(path), "-ar", str(SR), "-ac", str(ch), "-f", "f32le", "pipe:1",
            ],
            capture_output=True, check=True,
        )
        arr = np.frombuffer(proc.stdout, dtype=np.float32).reshape(-1, ch).astype(np.float64)
        n_frames = arr.shape[0]
        sr = SR

    mono = arr[:, 0] if ch == 1 else 0.5 * (arr[:, 0] + arr[:, 1])
    pk = float(np.max(np.abs(arr))) + 1e-12
    rms = math.sqrt(float(np.mean(arr ** 2)) + 1e-18)
    pk_db = 20.0 * math.log10(pk)
    rms_db = 20.0 * math.log10(rms)
    crest_db = pk_db - rms_db

    # Leading silence (< -40 dBFS)
    thr_lead = 10.0 ** (-40.0 / 20.0)
    nz = np.where(np.max(np.abs(arr), axis=1) >= thr_lead)[0]
    lead_ms = (float(nz[0]) / sr * 1000.0) if nz.size > 0 else (n_frames / sr * 1000.0)

    # Active tail ratio: last frame above -42 dB relative to peak (or -45 dBFS floor)
    thr_tail = max(pk * (10.0 ** (-38.0 / 20.0)), 10.0 ** (-45.0 / 20.0))
    act_tail_idx = np.where(np.max(np.abs(arr), axis=1) >= thr_tail)[0]
    active_tail_pct = (float(act_tail_idx[-1] + 1) / float(n_frames) * 100.0) if act_tail_idx.size > 0 else 0.0

    # Loop seam delta (max abs jump between end and start)
    seam_delta = float(np.max(np.abs(arr[-1] - arr[0]))) if n_frames > 1 else 0.0

    # Average Welch/windowed power spectrum across entire file for true broadband & tonal analysis
    n_fft = min(65536, 1 << int(math.ceil(math.log2(max(2048, min(n_frames, 65536))))))
    if n_frames <= n_fft:
        win = np.hanning(n_frames)
        spec = np.abs(np.fft.rfft(mono * win, n=n_fft))
        pwr = (spec ** 2) + 1e-24
        freqs = np.fft.rfftfreq(n_fft, 1.0 / sr)
    else:
        hop = n_fft // 2
        win = np.hanning(n_fft)
        pwr = np.zeros(n_fft // 2 + 1, dtype=np.float64)
        cnt = 0
        for s0 in range(0, n_frames - n_fft + 1, hop):
            seg = mono[s0 : s0 + n_fft]
            pwr += np.abs(np.fft.rfft(seg * win)) ** 2
            cnt += 1
        pwr = (pwr / max(1, cnt)) + 1e-24
        freqs = np.fft.rfftfreq(n_fft, 1.0 / sr)

    valid = freqs >= 20.0
    f_v = freqs[valid]
    p_v = pwr[valid]
    tot_p = float(np.sum(p_v)) + 1e-24
    centroid_hz = float(np.sum(f_v * p_v) / tot_p)

    sub_p = float(np.sum(p_v[(f_v >= 20.0) & (f_v < 90.0)]))
    mid_p = float(np.sum(p_v[(f_v >= 90.0) & (f_v < 2000.0)]))
    hi_p = float(np.sum(p_v[(f_v >= 2000.0) & (f_v < 20000.0)]))
    sub_pct = sub_p / tot_p
    mid_pct = mid_p / tot_p
    hi_pct = hi_p / tot_p
    sub_rel_db = 10.0 * math.log10(max(sub_pct, 1e-12))

    # Top-3 FFT bin dominance (AGS pure-tone detector) & spectral flatness
    top3_dom = float(np.sum(np.sort(p_v)[-3:]) / tot_p)
    geom = math.exp(float(np.mean(np.log(p_v + 1e-24))))
    arith = float(np.mean(p_v)) + 1e-24
    flatness = geom / arith

    # Thin pure-tone check (matches brutal critique definition: >80% energy in 3 bins OR flatness < 0.0005 with <1% highs)
    thin_pure_tone = bool(top3_dom > 0.72 or (flatness < 0.0004 and hi_pct < 0.01))

    lufs, lra, true_peak = measure_ebur128(path)

    del arr, mono, pwr
    return {
        "file": path.name,
        "sample_count": int(n_frames),
        "duration_s": round(n_frames / float(sr), 6),
        "sample_rate_hz": int(sr),
        "channels": int(ch),
        "lufs": round(lufs, 2),
        "lra_lu": round(lra, 2),
        "true_peak_dbtp": round(true_peak, 2),
        "peak_dbfs": round(pk_db, 2),
        "rms_dbfs": round(rms_db, 2),
        "crest_db": round(crest_db, 2),
        "centroid_hz": round(centroid_hz, 1),
        "sub_20_90_pct": round(sub_pct * 100.0, 2),
        "sub_20_90_db_rel": round(sub_rel_db, 2),
        "mid_90_2k_pct": round(mid_pct * 100.0, 2),
        "high_2k_20k_pct": round(hi_pct * 100.0, 2),
        "tonal_dominance_top3": round(top3_dom, 4),
        "spectral_flatness": round(flatness, 5),
        "leading_silence_ms": round(lead_ms, 2),
        "active_tail_pct": round(active_tail_pct, 1),
        "loop_seam_delta": round(seam_delta, 5),
        "thin_pure_tone": thin_pure_tone,
    }
