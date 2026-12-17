#!/usr/bin/env python3
"""Deterministic Studio Audio Synthesizer & Mastering Pipeline for Bellwell Wave 3.

Pure Python stdlib (math, struct, wave, random, array, subprocess, tempfile, pathlib, re, json)
plus ffmpeg (on PATH). Zero third-party Python dependencies.

Generates 100% original, DMCA-safe dark gothic baroque-industrial assets:
- 10 Short Combat SFX (44100 Hz, mono 16-bit PCM WAV, 60 Hz HPF via ffmpeg,
  peak strictly in [-8.0, -3.2] dBFS, leading silence <= 15 ms, 4-zone layering):
    Assets/_Project/Audio/Resources/Enemies/*.wav
- 4 Seamless Gothic Music & Ambience Loops (44100 Hz, stereo OGG Vorbis -q:a 6,
  exact integer cycle periods + circular reverb/tail wrap so loop_seam_delta < 0.015,
  true peak <= -1.2 dBTP, EBU R128 loudness calibrated via ffmpeg ebur128=peak=true):
    Assets/_Project/Audio/Resources/Music/*.ogg
"""

from __future__ import annotations

import array
import json
import math
import random
import re
import shutil
import struct
import subprocess
import sys
import tempfile
import wave
from pathlib import Path

SR = 44100
TWO_PI = 2.0 * math.pi
SEED = 42
TABLE_SIZE = 4096
TABLE_MASK = TABLE_SIZE - 1

REPO_ROOT = Path(__file__).resolve().parent.parent
ENEMIES_DIR = REPO_ROOT / "Assets" / "_Project" / "Audio" / "Resources" / "Enemies"
MUSIC_DIR = REPO_ROOT / "Assets" / "_Project" / "Audio" / "Resources" / "Music"


# ---------------------------------------------------------------------------
# Precomputed Band-Limited Wavetables (Fast Pure-Stdlib DSP)
# ---------------------------------------------------------------------------

def _make_harmonic_table(harmonics: list[tuple[int, float, float]]) -> tuple[float, ...]:
    """Build normalized periodic wavetable from (harmonic_number, amp, phase_rad)."""
    raw = [0.0] * TABLE_SIZE
    for i in range(TABLE_SIZE):
        th = TWO_PI * i / TABLE_SIZE
        s = 0.0
        for h, amp, ph in harmonics:
            s += amp * math.sin(h * th + ph)
        raw[i] = s
    pk = max((abs(v) for v in raw), default=1.0) or 1.0
    return tuple(v / pk for v in raw)


SIN_TBL = _make_harmonic_table([(1, 1.0, 0.0)])
CELLO_TBL = _make_harmonic_table([
    (1, 1.00, 0.0), (2, 0.62, 0.2), (3, 0.44, 0.5), (4, 0.28, 0.1),
    (5, 0.22, 0.9), (6, 0.15, 0.3), (7, 0.11, 1.2), (8, 0.08, 0.4),
    (9, 0.05, 0.7), (10, 0.035, 1.5),
])
ORGAN_TBL = _make_harmonic_table([
    (1, 1.00, 0.0), (2, 0.78, 0.0), (3, 0.32, 0.1), (4, 0.46, 0.0),
    (6, 0.18, 0.2), (8, 0.22, 0.0), (12, 0.07, 0.3),
])
BRASS_TBL = _make_harmonic_table([
    (1, 0.95, 0.0), (2, 0.85, 0.15), (3, 0.72, 0.3), (4, 0.50, 0.45),
    (5, 0.36, 0.6), (6, 0.24, 0.8), (7, 0.14, 1.0), (8, 0.08, 1.1),
])
PLUCK_TBL = _make_harmonic_table([
    (1, 0.85, 0.0), (2, 0.75, 0.3), (3, 0.68, 0.8), (4, 0.52, 1.4),
    (5, 0.40, 2.0), (6, 0.30, 0.5), (7, 0.22, 1.7), (8, 0.16, 2.5),
    (9, 0.11, 0.9), (10, 0.08, 1.9), (11, 0.05, 2.8),
])
WARM_PAD_TBL = _make_harmonic_table([
    (1, 1.00, 0.0), (2, 0.36, 0.3), (3, 0.18, 0.9), (4, 0.10, 1.5),
    (5, 0.05, 2.1),
])


def midi_to_hz(note: float) -> float:
    return 440.0 * (2.0 ** ((note - 69.0) / 12.0))


def note_midi(name: str) -> int:
    table = {
        "C": 0, "C#": 1, "Db": 1, "D": 2, "D#": 3, "Eb": 3, "E": 4,
        "F": 5, "F#": 6, "Gb": 6, "G": 7, "G#": 8, "Ab": 8, "A": 9,
        "A#": 10, "Bb": 10, "B": 11,
    }
    if len(name) >= 2 and name[1] in ("#", "b"):
        return (int(name[2:]) + 1) * 12 + table[name[:2]]
    return (int(name[1:]) + 1) * 12 + table[name[0]]


# ---------------------------------------------------------------------------
# Fast Pure-Stdlib Filters, Envelopes & Spatializers
# ---------------------------------------------------------------------------

def biquad_coeffs(kind: str, fc: float, q: float, gain_db: float = 0.0, sr: int = SR) -> tuple[float, float, float, float, float]:
    """Return normalized (b0, b1, b2, a1, a2) RBJ biquad coefficients."""
    fc = max(12.0, min(fc, sr * 0.46))
    q = max(0.15, q)
    w0 = TWO_PI * fc / sr
    cw = math.cos(w0)
    sw = math.sin(w0)
    alpha = sw / (2.0 * q)
    if kind == "lp":
        b0 = (1.0 - cw) * 0.5
        b1 = 1.0 - cw
        b2 = (1.0 - cw) * 0.5
        a0 = 1.0 + alpha
        a1 = -2.0 * cw
        a2 = 1.0 - alpha
    elif kind == "hp":
        b0 = (1.0 + cw) * 0.5
        b1 = -(1.0 + cw)
        b2 = (1.0 + cw) * 0.5
        a0 = 1.0 + alpha
        a1 = -2.0 * cw
        a2 = 1.0 - alpha
    elif kind == "bp":
        b0 = alpha
        b1 = 0.0
        b2 = -alpha
        a0 = 1.0 + alpha
        a1 = -2.0 * cw
        a2 = 1.0 - alpha
    elif kind == "peak":
        a_lin = 10.0 ** (gain_db / 40.0)
        b0 = 1.0 + alpha * a_lin
        b1 = -2.0 * cw
        b2 = 1.0 - alpha * a_lin
        a0 = 1.0 + alpha / a_lin
        a1 = -2.0 * cw
        a2 = 1.0 - alpha / a_lin
    else:
        raise ValueError(f"Unknown biquad kind: {kind}")
    inv_a0 = 1.0 / a0
    return b0 * inv_a0, b1 * inv_a0, b2 * inv_a0, a1 * inv_a0, a2 * inv_a0


def apply_biquad(buf: array.array, kind: str, fc: float, q: float, gain_db: float = 0.0) -> array.array:
    b0, b1, b2, a1, a2 = biquad_coeffs(kind, fc, q, gain_db)
    out = array.array("d", [0.0]) * len(buf)
    x1 = x2 = y1 = y2 = 0.0
    for i, x0 in enumerate(buf):
        y0 = b0 * x0 + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        out[i] = y0
        x2, x1 = x1, x0
        y2, y1 = y1, y0
    return out


def apply_biquad_circular(buf: array.array, kind: str, fc: float, q: float, gain_db: float = 0.0) -> array.array:
    """Apply RBJ biquad with 0.5s pre-roll from end of loop so circular loops stay seamless."""
    n = len(buf)
    b0, b1, b2, a1, a2 = biquad_coeffs(kind, fc, q, gain_db)
    warmup = min(n, int(0.5 * SR))
    x1 = x2 = y1 = y2 = 0.0
    start = n - warmup
    for i in range(start, n):
        x0 = buf[i]
        y0 = b0 * x0 + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        x2, x1 = x1, x0
        y2, y1 = y1, y0
    out = array.array("d", [0.0]) * n
    for i in range(n):
        x0 = buf[i]
        y0 = b0 * x0 + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        out[i] = y0
        x2, x1 = x1, x0
        y2, y1 = y1, y0
    return out


def add_mono_taps(buf: array.array, taps: list[tuple[float, float]]) -> None:
    """Zone-4 dark cathedral early reflections (delay_ms, gain)."""
    src = array.array("d", buf)
    n = len(buf)
    for delay_ms, gain in taps:
        d = int(round(delay_ms * SR / 1000.0))
        if d <= 0 or d >= n:
            continue
        for i in range(d, n):
            buf[i] += src[i - d] * gain


def add_circular_reverb_stereo(
    left: array.array,
    right: array.array,
    wet: float = 0.26,
    taps_l: list[tuple[float, float]] | None = None,
    taps_r: list[tuple[float, float]] | None = None,
) -> None:
    """Zero-seam circular multi-tap gothic cathedral reverb wrapped strictly modulo N."""
    n = len(left)
    src_l = array.array("d", left)
    src_r = array.array("d", right)
    # Apply gentle damping low-pass (~3.2 kHz) to wet send for realistic stone hall decay.
    wet_l = apply_biquad_circular(src_l, "lp", 3100.0, 0.707)
    wet_r = apply_biquad_circular(src_r, "lp", 3100.0, 0.707)
    wet_l = apply_biquad_circular(wet_l, "hp", 180.0, 0.707)
    wet_r = apply_biquad_circular(wet_r, "hp", 180.0, 0.707)

    if taps_l is None:
        taps_l = [
            (0.037, 0.42), (0.089, 0.34), (0.163, 0.27), (0.271, 0.21),
            (0.419, 0.16), (0.613, 0.12), (0.887, 0.085), (1.237, 0.055),
            (1.693, 0.035), (2.213, 0.020),
        ]
    if taps_r is None:
        taps_r = [
            (0.043, 0.42), (0.101, 0.34), (0.181, 0.27), (0.293, 0.21),
            (0.449, 0.16), (0.659, 0.12), (0.941, 0.085), (1.301, 0.055),
            (1.777, 0.035), (2.311, 0.020),
        ]

    # Cross-coupled cathedral reflections wrapped modulo N -> mathematically zero loop seam.
    for idx_t, (dt_s, g) in enumerate(taps_l):
        d = int(round(dt_s * SR)) % n
        src = wet_l if (idx_t % 2 == 0) else wet_r
        gain = g * wet
        split = n - d
        for i in range(split):
            left[i + d] += src[i] * gain
        for i in range(split, n):
            left[i - split] += src[i] * gain

    for idx_t, (dt_s, g) in enumerate(taps_r):
        d = int(round(dt_s * SR)) % n
        src = wet_r if (idx_t % 2 == 0) else wet_l
        gain = g * wet
        split = n - d
        for i in range(split):
            right[i + d] += src[i] * gain
        for i in range(split, n):
            right[i - split] += src[i] * gain


def pan_gains(pan: float) -> tuple[float, float]:
    pan = max(-1.0, min(1.0, pan))
    ang = (pan + 1.0) * 0.25 * math.pi
    return math.cos(ang), math.sin(ang)


# ---------------------------------------------------------------------------
# WAV/OGG IO & ffmpeg Mastering / EBU R128 Measurement Helpers
# ---------------------------------------------------------------------------

def write_mono_wav16(path: Path, samples: array.array) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    pcm = array.array("h")
    for s in samples:
        v = max(-1.0, min(1.0, s))
        pcm.append(int(round(v * 32767.0)))
    if sys.byteorder != "little":
        pcm.byteswap()
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())


def write_stereo_wav16(path: Path, left: array.array, right: array.array) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    n = min(len(left), len(right))
    pcm = array.array("h")
    for i in range(n):
        vl = max(-1.0, min(1.0, left[i]))
        vr = max(-1.0, min(1.0, right[i]))
        pcm.append(int(round(vl * 32767.0)))
        pcm.append(int(round(vr * 32767.0)))
    if sys.byteorder != "little":
        pcm.byteswap()
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())


def read_mono_wav16(path: Path) -> array.array:
    with wave.open(str(path), "rb") as wf:
        raw = wf.readframes(wf.getnframes())
    pcm = array.array("h")
    pcm.frombytes(raw)
    if sys.byteorder != "little":
        pcm.byteswap()
    return array.array("d", (v / 32768.0 for v in pcm))


def run_ffmpeg(args: list[str]) -> subprocess.CompletedProcess[str]:
    ffmpeg_bin = shutil.which("ffmpeg")
    if not ffmpeg_bin:
        raise RuntimeError("ffmpeg not found on PATH")
    proc = subprocess.run(
        [ffmpeg_bin, "-y", "-hide_banner", *args],
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        check=False,
    )
    if proc.returncode != 0:
        raise RuntimeError(f"ffmpeg failed ({proc.returncode}): {' '.join(args)}\n{proc.stderr}")
    return proc


def measure_ebur128(audio_path: Path) -> tuple[float, float]:
    """Return (integrated_lufs, true_peak_dbtp) using ffmpeg ebur128=peak=true."""
    proc = run_ffmpeg([
        "-nostdin", "-i", str(audio_path),
        "-filter_complex", "ebur128=peak=true",
        "-f", "null", "-",
    ])
    text = proc.stderr
    # Parse Summary section at the bottom of ebur128 stderr output.
    summary_idx = text.rfind("Summary:")
    summary = text[summary_idx:] if summary_idx >= 0 else text
    m_i = re.search(r"I:\s*(-?\d+(?:\.\d+)?)\s*LUFS", summary)
    m_tp = re.search(r"Peak:\s*(-?\d+(?:\.\d+)?)\s*dBFS", summary)
    if not m_i or not m_tp:
        raise RuntimeError(f"Failed to parse ebur128 metrics for {audio_path}:\n{summary}")
    return float(m_i.group(1)), float(m_tp.group(1))


def measure_decoded_ogg_loop_seam(ogg_path: Path) -> tuple[float, float, int]:
    """Decode OGG via ffmpeg to 16-bit PCM and compute (loop_seam_delta, peak_dbfs, frames)."""
    with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as tf:
        tmp_wav = Path(tf.name)
    try:
        run_ffmpeg(["-nostdin", "-i", str(ogg_path), "-c:a", "pcm_s16le", str(tmp_wav)])
        with wave.open(str(tmp_wav), "rb") as wf:
            ch = wf.getnchannels()
            n_frames = wf.getnframes()
            raw = wf.readframes(n_frames)
        pcm = array.array("h")
        pcm.frombytes(raw)
        if sys.byteorder != "little":
            pcm.byteswap()
        seam = 0.0
        for c in range(ch):
            a = pcm[c] / 32768.0
            b = pcm[(n_frames - 1) * ch + c] / 32768.0
            seam = max(seam, abs(a - b))
        pk = max(abs(max(pcm)), abs(min(pcm))) / 32768.0
        pk_db = 20.0 * math.log10(pk) if pk > 1e-9 else -120.0
        return seam, pk_db, n_frames
    finally:
        tmp_wav.unlink(missing_ok=True)


def master_short_sfx(raw_mono: array.array, out_path: Path, target_peak_dbfs: float = -3.8) -> dict[str, float]:
    """Apply ffmpeg 60 Hz HPF, DC removal, tight onset trim (<= 5 ms), exact peak norm & tail fade."""
    # Pre-scale raw buffer safely so intermediate WAV never clips before HPF.
    raw_pk = max((abs(v) for v in raw_mono), default=1.0) or 1.0
    pre = array.array("d", (v * (0.80 / raw_pk) for v in raw_mono))

    with tempfile.TemporaryDirectory() as td:
        tdir = Path(td)
        in_wav = tdir / "raw.wav"
        hpf_wav = tdir / "hpf.wav"
        write_mono_wav16(in_wav, pre)
        run_ffmpeg([
            "-nostdin", "-i", str(in_wav),
            "-af", "highpass=f=60:poles=2",
            "-ar", str(SR), "-ac", "1", "-c:a", "pcm_s16le",
            str(hpf_wav),
        ])
        filt = read_mono_wav16(hpf_wav)

    # Remove DC offset cleanly.
    mean_v = sum(filt) / max(1, len(filt))
    for i in range(len(filt)):
        filt[i] -= mean_v

    # Measure peak and trim any leading silence beyond 2.0 ms so onset is instant.
    pk = max((abs(v) for v in filt), default=1.0) or 1.0
    target_lin = 10.0 ** (target_peak_dbfs / 20.0)
    scale = target_lin / pk
    for i in range(len(filt)):
        filt[i] *= scale

    # Ensure first sample crossing >= 0.015 occurs within first 2 ms.
    first_hot = next((i for i, v in enumerate(filt) if abs(v) >= 0.015), 0)
    max_lead_samples = int(0.002 * SR)
    if first_hot > max_lead_samples:
        cut = first_hot - max_lead_samples
        filt = array.array("d", filt[cut:])

    # Anti-click 1 ms onset ramp (keeps leading silence <= 2.5 ms) + 8 ms cosine tail fade.
    fade_in = min(int(0.001 * SR), len(filt) // 8)
    for i in range(fade_in):
        filt[i] *= 0.5 * (1.0 - math.cos(math.pi * i / fade_in))
    fade_out = min(int(0.008 * SR), len(filt) // 4)
    n = len(filt)
    for i in range(fade_out):
        w = 0.5 * (1.0 + math.cos(math.pi * (i + 1) / fade_out))
        filt[n - fade_out + i] *= w
    if n > 0:
        filt[-1] = 0.0

    # Re-normalize strictly to target_peak_dbfs after fades/trim.
    pk2 = max((abs(v) for v in filt), default=1.0) or 1.0
    scale2 = target_lin / pk2
    for i in range(n):
        filt[i] = max(-0.99, min(0.99, filt[i] * scale2))

    write_mono_wav16(out_path, filt)

    # Compute exact metrics for summary.
    final_pk = max((abs(v) for v in filt), default=1e-9)
    rms = math.sqrt(sum(v * v for v in filt) / max(1, n))
    lead_idx = next((i for i, v in enumerate(filt) if abs(v) >= 0.005), n)
    return {
        "duration_ms": round(n * 1000.0 / SR, 2),
        "peak_dbfs": round(20.0 * math.log10(max(final_pk, 1e-9)), 2),
        "rms_dbfs": round(20.0 * math.log10(max(rms, 1e-9)), 2),
        "leading_silence_ms": round(lead_idx * 1000.0 / SR, 2),
    }


def soft_limit_stereo(left: array.array, right: array.array, ceiling_lin: float) -> None:
    """Smooth cubic/tanh knee limiter preserving stereo balance & true-peak headroom."""
    knee = ceiling_lin * 0.80
    span = ceiling_lin - knee
    n = len(left)
    for i in range(n):
        lv = left[i]
        rv = right[i]
        mag = max(abs(lv), abs(rv))
        if mag > knee:
            over = (mag - knee) / max(span, 1e-6)
            limited = knee + span * math.tanh(over)
            g = limited / mag
            left[i] = lv * g
            right[i] = rv * g


def master_loop_ogg(
    left: array.array,
    right: array.array,
    out_path: Path,
    target_lufs: float,
    max_true_peak_dbtp: float = -1.6,
    hpf_hz: float = 32.0,
) -> dict[str, float]:
    """Circular-safe mastering + iterative EBU R128 calibration to stereo OGG Vorbis -q:a 6."""
    n = len(left)
    # Remove DC offset + gentle circular HPF so sub-rumble never wastes true-peak headroom.
    ml = sum(left) / n
    mr = sum(right) / n
    for i in range(n):
        left[i] -= ml
        right[i] -= mr
    left = apply_biquad_circular(left, "hp", hpf_hz, 0.707)
    right = apply_biquad_circular(right, "hp", hpf_hz, 0.707)

    # Gentle boundary smoothing across the 64-sample wrap neighborhood to guarantee ultra-low seam delta
    # even after Vorbis MDCT frame windowing.
    edge = 32
    end_l = 0.5 * (left[0] + left[-1])
    end_r = 0.5 * (right[0] + right[-1])
    for i in range(edge):
        u = i / float(edge)
        blend = 0.5 * (1.0 + math.cos(math.pi * u))
        left[i] = left[i] * (1.0 - blend) + end_l * blend
        right[i] = right[i] * (1.0 - blend) + end_r * blend
        left[n - 1 - i] = left[n - 1 - i] * (1.0 - blend) + end_l * blend
        right[n - 1 - i] = right[n - 1 - i] * (1.0 - blend) + end_r * blend

    # Initial rough normalization so peak starts around -3 dBFS.
    pk0 = max(max(abs(v) for v in left), max(abs(v) for v in right), 1e-9)
    init_g = (10.0 ** (-3.0 / 20.0)) / pk0
    base_l = array.array("d", (v * init_g for v in left))
    base_r = array.array("d", (v * init_g for v in right))

    out_path.parent.mkdir(parents=True, exist_ok=True)
    gain_db = 0.0
    ceiling_lin = 10.0 ** ((max_true_peak_dbtp - 0.35) / 20.0)
    lufs = -24.0
    tp = -3.0

    with tempfile.TemporaryDirectory() as td:
        tmp_wav = Path(td) / "master.wav"
        for _pass in range(4):
            g_lin = 10.0 ** (gain_db / 20.0)
            cur_l = array.array("d", (v * g_lin for v in base_l))
            cur_r = array.array("d", (v * g_lin for v in base_r))
            soft_limit_stereo(cur_l, cur_r, ceiling_lin)
            write_stereo_wav16(tmp_wav, cur_l, cur_r)
            run_ffmpeg([
                "-nostdin", "-i", str(tmp_wav),
                "-ar", str(SR), "-ac", "2",
                "-c:a", "libvorbis", "-q:a", "6",
                str(out_path),
            ])
            lufs, tp = measure_ebur128(out_path)
            err = target_lufs - lufs
            if abs(err) <= 0.20 and tp <= max_true_peak_dbtp + 0.35:
                break
            if tp > max_true_peak_dbtp + 0.35:
                ceiling_lin *= 10.0 ** ((max_true_peak_dbtp - tp - 0.3) / 20.0)
            gain_db += max(-12.0, min(12.0, err))

    seam_delta, dec_peak_db, dec_frames = measure_decoded_ogg_loop_seam(out_path)
    return {
        "duration_s": round(dec_frames / SR, 3),
        "integrated_lufs": round(lufs, 2),
        "true_peak_dbtp": round(tp, 2),
        "decoded_peak_dbfs": round(dec_peak_db, 2),
        "loop_seam_delta": round(seam_delta, 5),
    }


# ---------------------------------------------------------------------------
# 4-Zone Short Combat SFX Generators (10 Files)
# ---------------------------------------------------------------------------

def _noise_buf(n: int, rng: random.Random) -> array.array:
    return array.array("d", (rng.uniform(-1.0, 1.0) for _ in range(n)))


def _add_zone1_transient(buf: array.array, rng: random.Random, start_s: float, dur_ms: float, fc_hz: float, q: float, gain: float) -> None:
    """Zone 1 (0-10ms, 2-8kHz) crisp snap/crack transient locked to frame 1."""
    i0 = max(0, int(round(start_s * SR)))
    ln = max(32, int(round(dur_ms * SR / 1000.0)))
    raw = _noise_buf(ln, rng)
    for k in range(ln):
        t = k / SR
        env = math.exp(-t / (dur_ms * 0.00028))
        raw[k] *= env
    filt = apply_biquad(raw, "bp", fc_hz, q)
    pk = max((abs(v) for v in filt), default=1.0) or 1.0
    end = min(len(buf), i0 + ln)
    for k in range(end - i0):
        buf[i0 + k] += (filt[k] / pk) * gain


def _add_zone3_sub_drop(
    buf: array.array,
    start_s: float,
    dur_s: float,
    f_start: float,
    f_end: float,
    gain: float,
    drive: float = 1.9,
) -> None:
    """Zone 3 phase-aligned chest-weight pitch-drop with tanh soft-saturation harmonics."""
    i0 = max(0, int(round(start_s * SR)))
    ln = max(32, int(round(dur_s * SR)))
    end = min(len(buf), i0 + ln)
    phase = 0.0
    inv_sr = 1.0 / SR
    inv_dur = 1.0 / max(dur_s, 1e-4)
    for k in range(end - i0):
        t = k * inv_sr
        u = t * inv_dur
        freq = f_end + (f_start - f_end) * math.exp(-u * 5.2)
        phase += TWO_PI * freq * inv_sr
        atk = min(1.0, t / 0.0025)
        env = atk * math.exp(-u * 4.2) * (1.0 - u)
        val = math.tanh(drive * math.sin(phase)) / math.tanh(drive)
        buf[i0 + k] += val * env * gain


def _add_modal_partials(
    buf: array.array,
    start_s: float,
    dur_s: float,
    partials: list[tuple[float, float, float, float]],
    gain: float,
) -> None:
    """Sum decaying metallic/bell/wood partials: (f0_hz, f1_hz, amp, decay_s)."""
    i0 = max(0, int(round(start_s * SR)))
    ln = max(32, int(round(dur_s * SR)))
    end = min(len(buf), i0 + ln)
    inv_sr = 1.0 / SR
    inv_dur = 1.0 / max(dur_s, 1e-4)
    phases = [0.0] * len(partials)
    for k in range(end - i0):
        t = k * inv_sr
        u = t * inv_dur
        atk = min(1.0, t / 0.002)
        s = 0.0
        for p_idx, (f0, f1, amp, dec) in enumerate(partials):
            f = f0 + (f1 - f0) * (u ** 0.75)
            phases[p_idx] += TWO_PI * f * inv_sr
            s += amp * math.sin(phases[p_idx]) * math.exp(-t / max(dec, 0.005))
        buf[i0 + k] += s * atk * (1.0 - u * u * 0.25) * gain


def _add_swept_noise_whoosh(
    buf: array.array,
    rng: random.Random,
    start_s: float,
    dur_s: float,
    f_start: float,
    f_end: float,
    q: float,
    gain: float,
    peak_pos: float = 0.35,
) -> None:
    """Zone 2 weight-matched bandpass noise sweep (SVF resonator)."""
    i0 = max(0, int(round(start_s * SR)))
    ln = max(32, int(round(dur_s * SR)))
    end = min(len(buf), i0 + ln)
    lp = bp = 0.0
    inv_q = 1.0 / max(0.5, q)
    inv_n = 1.0 / max(1, ln - 1)
    tmp = array.array("d", [0.0]) * (end - i0)
    for k in range(end - i0):
        u = k * inv_n
        fc = f_start * ((f_end / max(f_start, 20.0)) ** u)
        f_coeff = min(0.85, 2.0 * math.sin(math.pi * min(fc, SR * 0.42) / SR))
        x = rng.uniform(-1.0, 1.0)
        hp = x - lp - inv_q * bp
        bp += f_coeff * hp
        lp += f_coeff * bp
        if u < peak_pos:
            env = math.sin(0.5 * math.pi * (u / max(peak_pos, 1e-4)))
        else:
            env = math.cos(0.5 * math.pi * ((u - peak_pos) / max(1.0 - peak_pos, 1e-4)))
        tmp[k] = bp * (env ** 1.35)
    pk = max((abs(v) for v in tmp), default=1.0) or 1.0
    for k in range(len(tmp)):
        buf[i0 + k] += (tmp[k] / pk) * gain


def _add_karplus_pluck(buf: array.array, rng: random.Random, start_s: float, dur_s: float, f0: float, f1: float, damping: float, gain: float) -> None:
    """Physical plucked bowstring / metallic wire with pitch drop."""
    i0 = max(0, int(round(start_s * SR)))
    ln = max(64, int(round(dur_s * SR)))
    end = min(len(buf), i0 + ln)
    period0 = max(16, int(round(SR / max(f0, 40.0))))
    ring = [rng.uniform(-1.0, 1.0) for _ in range(period0)]
    # Smooth initial pluck burst slightly.
    for j in range(1, period0):
        ring[j] = 0.65 * ring[j] + 0.35 * ring[j - 1]
    idx = 0
    tmp = array.array("d", [0.0]) * (end - i0)
    for k in range(end - i0):
        nxt = (idx + 1) % period0
        avg = damping * 0.5 * (ring[idx] + ring[nxt])
        ring[idx] = avg
        u = k / max(1, ln - 1)
        # Mild pitch sag simulated by subtle FM harmonic overlay.
        sag_f = f0 + (f1 - f0) * u
        tmp[k] = avg + 0.22 * math.sin(TWO_PI * sag_f * k / SR) * math.exp(-u * 4.5)
        idx = nxt
    pk = max((abs(v) for v in tmp), default=1.0) or 1.0
    for k in range(len(tmp)):
        buf[i0 + k] += (tmp[k] / pk) * gain


def build_enemy_telegraph(rng: random.Random) -> array.array:
    buf = array.array("d", [0.0]) * int(0.32 * SR)
    _add_zone1_transient(buf, rng, 0.0, 8.0, 5200.0, 2.2, 0.85)
    _add_zone1_transient(buf, rng, 0.008, 12.0, 3400.0, 2.5, 0.55)
    # Sharp steel-bell warning glide (bright, penetrating 1.2-4.8 kHz combat read band).
    _add_modal_partials(buf, 0.002, 0.28, [
        (784.0, 1174.7, 0.60, 0.16),
        (1174.7, 1760.0, 0.50, 0.14),
        (1865.0, 2637.0, 0.42, 0.11),
        (3136.0, 4186.0, 0.28, 0.08),
    ], gain=0.65)
    _add_swept_noise_whoosh(buf, rng, 0.004, 0.22, 1600.0, 4800.0, 3.2, 0.35, peak_pos=0.35)
    _add_zone3_sub_drop(buf, 0.0, 0.11, 130.0, 82.0, 0.50, drive=1.6)
    add_mono_taps(buf, [(19.0, 0.26), (41.0, 0.15), (71.0, 0.08)])
    return buf


def build_zombie_claw(rng: random.Random) -> array.array:
    buf = array.array("d", [0.0]) * int(0.28 * SR)
    # 3 rapid claw-rake transients.
    _add_zone1_transient(buf, rng, 0.0, 7.0, 4600.0, 1.8, 0.85)
    _add_zone1_transient(buf, rng, 0.006, 8.0, 3600.0, 2.0, 0.65)
    _add_zone1_transient(buf, rng, 0.013, 9.0, 5800.0, 2.1, 0.55)
    # Viscous downward swipe + gritty bone rasp.
    _add_swept_noise_whoosh(buf, rng, 0.002, 0.19, 2600.0, 420.0, 2.4, 0.80, peak_pos=0.22)
    _add_modal_partials(buf, 0.004, 0.18, [
        (210.0, 108.0, 0.55, 0.09),
        (385.0, 192.0, 0.40, 0.07),
        (740.0, 340.0, 0.28, 0.05),
    ], gain=0.45)
    _add_zone3_sub_drop(buf, 0.002, 0.13, 145.0, 68.0, 0.72, drive=2.0)
    add_mono_taps(buf, [(22.0, 0.22), (49.0, 0.11)])
    return buf


def build_zombie_lunge(rng: random.Random) -> array.array:
    buf = array.array("d", [0.0]) * int(0.38 * SR)
    _add_zone1_transient(buf, rng, 0.0, 9.0, 3800.0, 1.7, 0.80)
    _add_swept_noise_whoosh(buf, rng, 0.003, 0.28, 320.0, 1650.0, 2.1, 0.68, peak_pos=0.32)
    _add_swept_noise_whoosh(buf, rng, 0.09, 0.22, 1800.0, 340.0, 2.4, 0.58, peak_pos=0.28)
    _add_modal_partials(buf, 0.006, 0.28, [
        (185.0, 290.0, 0.55, 0.14),
        (315.0, 175.0, 0.42, 0.12),
        (610.0, 260.0, 0.26, 0.09),
    ], gain=0.48)
    _add_zone3_sub_drop(buf, 0.0, 0.17, 150.0, 64.0, 0.82, drive=2.1)
    add_mono_taps(buf, [(27.0, 0.24), (58.0, 0.13), (96.0, 0.07)])
    return buf


def build_rat_pounce(rng: random.Random) -> array.array:
    buf = array.array("d", [0.0]) * int(0.24 * SR)
    _add_zone1_transient(buf, rng, 0.0, 6.0, 5900.0, 2.0, 0.85)
    _add_zone1_transient(buf, rng, 0.009, 6.0, 4400.0, 2.2, 0.60)
    # Agile chittering hiss + dual-formant rat pounce.
    _add_swept_noise_whoosh(buf, rng, 0.002, 0.16, 4200.0, 1450.0, 2.8, 0.72, peak_pos=0.24)
    _add_modal_partials(buf, 0.003, 0.16, [
        (1450.0, 2450.0, 0.48, 0.06),
        (2380.0, 1280.0, 0.36, 0.07),
        (3620.0, 1950.0, 0.24, 0.05),
    ], gain=0.45)
    _add_zone3_sub_drop(buf, 0.0, 0.09, 195.0, 92.0, 0.52, drive=1.6)
    add_mono_taps(buf, [(15.0, 0.20), (33.0, 0.10)])
    return buf


def build_shield_dash(rng: random.Random) -> array.array:
    buf = array.array("d", [0.0]) * int(0.42 * SR)
    # Iron plate slam + rushing armored wall + chain clatter.
    _add_zone1_transient(buf, rng, 0.0, 9.0, 4100.0, 1.9, 0.92)
    _add_zone1_transient(buf, rng, 0.045, 8.0, 5400.0, 2.6, 0.45)
    _add_zone1_transient(buf, rng, 0.105, 8.0, 4800.0, 2.6, 0.38)
    _add_modal_partials(buf, 0.001, 0.34, [
        (248.0, 232.0, 0.62, 0.18),
        (391.0, 376.0, 0.50, 0.15),
        (619.0, 602.0, 0.42, 0.12),
        (955.0, 938.0, 0.30, 0.09),
        (1510.0, 1480.0, 0.22, 0.07),
    ], gain=0.62)
    _add_swept_noise_whoosh(buf, rng, 0.005, 0.32, 920.0, 210.0, 1.8, 0.65, peak_pos=0.25)
    _add_zone3_sub_drop(buf, 0.0, 0.19, 130.0, 64.0, 0.90, drive=2.3)
    add_mono_taps(buf, [(29.0, 0.26), (65.0, 0.15), (109.0, 0.08)])
    return buf


def build_archer_shoot(rng: random.Random) -> array.array:
    buf = array.array("d", [0.0]) * int(0.28 * SR)
    _add_zone1_transient(buf, rng, 0.0, 6.5, 5200.0, 2.0, 0.88)
    # Taut Karplus-Strong bowstring twang + high-speed fletched arrow air-zip.
    _add_karplus_pluck(buf, rng, 0.001, 0.21, 178.0, 134.0, 0.992, 0.78)
    _add_swept_noise_whoosh(buf, rng, 0.004, 0.17, 3600.0, 1250.0, 3.2, 0.62, peak_pos=0.20)
    _add_zone3_sub_drop(buf, 0.0, 0.095, 148.0, 78.0, 0.55, drive=1.7)
    add_mono_taps(buf, [(18.0, 0.20), (41.0, 0.10)])
    return buf


def build_grenadier_throw(rng: random.Random) -> array.array:
    buf = array.array("d", [0.0]) * int(0.34 * SR)
    _add_zone1_transient(buf, rng, 0.0, 8.0, 4900.0, 2.2, 0.80)
    # Heavy arm heave + iron canister ring + powder-fuse crackle sputter.
    _add_swept_noise_whoosh(buf, rng, 0.002, 0.22, 680.0, 195.0, 1.9, 0.78, peak_pos=0.28)
    _add_modal_partials(buf, 0.003, 0.18, [
        (880.0, 860.0, 0.34, 0.08),
        (1415.0, 1390.0, 0.24, 0.06),
    ], gain=0.40)
    for k in range(6):
        _add_zone1_transient(buf, rng, 0.03 + k * 0.042, 7.0, 4500.0 + k * 350.0, 2.8, 0.34 - k * 0.035)
    _add_zone3_sub_drop(buf, 0.0, 0.13, 138.0, 72.0, 0.64, drive=1.8)
    add_mono_taps(buf, [(24.0, 0.21), (56.0, 0.11)])
    return buf


def build_enemy_death(rng: random.Random) -> array.array:
    buf = array.array("d", [0.0]) * int(0.46 * SR)
    # Visceral bone/armor crunch + dark soul collapse + heavy fatal thud.
    _add_zone1_transient(buf, rng, 0.0, 8.0, 4300.0, 1.8, 0.90)
    _add_zone1_transient(buf, rng, 0.022, 9.0, 2900.0, 2.1, 0.62)
    _add_zone1_transient(buf, rng, 0.055, 10.0, 5200.0, 2.3, 0.42)
    _add_swept_noise_whoosh(buf, rng, 0.003, 0.32, 1650.0, 240.0, 2.0, 0.68, peak_pos=0.18)
    _add_modal_partials(buf, 0.005, 0.38, [
        (466.2, 164.8, 0.56, 0.20),
        (554.4, 196.0, 0.40, 0.17),
        (880.0, 311.1, 0.28, 0.13),
        (1318.5, 440.0, 0.18, 0.09),
    ], gain=0.58)
    _add_zone3_sub_drop(buf, 0.0, 0.21, 142.0, 62.0, 0.88, drive=2.2)
    add_mono_taps(buf, [(31.0, 0.25), (71.0, 0.15), (124.0, 0.09)])
    return buf


def build_combat_crit_chime(rng: random.Random) -> array.array:
    buf = array.array("d", [0.0]) * int(0.42 * SR)
    # Razor crystal-steel crit crack + radiant D-major/fifth gothic chime + chest punch.
    _add_zone1_transient(buf, rng, 0.0, 7.0, 6200.0, 1.9, 0.92)
    _add_zone1_transient(buf, rng, 0.005, 9.0, 3800.0, 2.2, 0.65)
    _add_modal_partials(buf, 0.001, 0.38, [
        (587.33, 587.33, 0.58, 0.24),   # D5
        (880.00, 880.00, 0.52, 0.22),   # A5
        (1174.66, 1174.66, 0.48, 0.19), # D6
        (1479.98, 1479.98, 0.36, 0.16), # F#6
        (1760.00, 1760.00, 0.28, 0.13), # A6
        (2637.02, 2637.02, 0.22, 0.09), # Shimmer
    ], gain=0.68)
    _add_swept_noise_whoosh(buf, rng, 0.002, 0.16, 4800.0, 2200.0, 2.5, 0.40, peak_pos=0.18)
    _add_zone3_sub_drop(buf, 0.0, 0.16, 145.0, 65.0, 0.84, drive=2.1)
    add_mono_taps(buf, [(23.0, 0.28), (53.0, 0.18), (97.0, 0.11), (149.0, 0.06)])
    return buf


def build_combat_rally_heal(rng: random.Random) -> array.array:
    buf = array.array("d", [0.0]) * int(0.36 * SR)
    # Soft crisp vial/spark onset + warm rising liturgical fifth recovery shimmer.
    _add_zone1_transient(buf, rng, 0.0, 7.0, 4200.0, 2.5, 0.55)
    _add_modal_partials(buf, 0.002, 0.28, [
        (293.66, 293.66, 0.52, 0.20),   # D4
        (440.00, 440.00, 0.44, 0.18),   # A4
        (587.33, 587.33, 0.34, 0.16),   # D5
    ], gain=0.52)
    _add_modal_partials(buf, 0.065, 0.26, [
        (440.00, 440.00, 0.48, 0.18),   # A4
        (659.25, 659.25, 0.42, 0.17),   # E5
        (880.00, 880.00, 0.36, 0.15),   # A5
        (1174.66, 1174.66, 0.24, 0.12), # D6
    ], gain=0.52)
    _add_swept_noise_whoosh(buf, rng, 0.005, 0.26, 650.0, 2200.0, 2.6, 0.36, peak_pos=0.45)
    _add_zone3_sub_drop(buf, 0.004, 0.14, 115.0, 82.0, 0.48, drive=1.5)
    add_mono_taps(buf, [(25.0, 0.25), (61.0, 0.15), (105.0, 0.08)])
    return buf


# ---------------------------------------------------------------------------
# Circular Multi-Layer Gothic Music & Ambience Engine (4 Loops)
# ---------------------------------------------------------------------------

def render_wavetable_note_circular(
    left: array.array,
    right: array.array,
    table: tuple[float, ...],
    start_s: float,
    dur_s: float,
    freq_hz: float,
    gain: float,
    pan: float = 0.0,
    atk_s: float = 0.04,
    rel_s: float = 0.22,
    vib_hz: float = 0.0,
    vib_cents: float = 0.0,
    detune_cents: float = 0.0,
) -> None:
    """Render a musical wavetable note with optional stereo detune/vibrato, wrapped mod N."""
    n = len(left)
    i0 = int(round(start_s * SR))
    total_s = dur_s + rel_s
    ln = max(16, int(round(total_s * SR)))
    atk_n = max(1, int(round(atk_s * SR)))
    rel_n = max(1, int(round(rel_s * SR)))
    hold_end = max(atk_n, ln - rel_n)

    gl, gr = pan_gains(pan)
    gl *= gain
    gr *= gain

    tbl = table
    mask = TABLE_MASK
    base_step = freq_hz * TABLE_SIZE / SR
    step_r = base_step * (2.0 ** (detune_cents / 1200.0)) if detune_cents != 0.0 else base_step
    vib_w = TWO_PI * vib_hz / SR
    vib_depth = (2.0 ** (vib_cents / 1200.0)) - 1.0 if vib_cents > 0.0 else 0.0

    ph_l = 0.0
    ph_r = 0.0
    for k in range(ln):
        if k < atk_n:
            u = k / atk_n
            env = u * u * (3.0 - 2.0 * u)
        elif k < hold_end:
            env = 1.0
        else:
            u = (k - hold_end) / rel_n
            env = 0.5 * (1.0 + math.cos(math.pi * min(1.0, u)))

        if vib_depth > 0.0:
            v_onset = min(1.0, k / (0.28 * SR))
            vm = 1.0 + vib_depth * v_onset * math.sin(vib_w * k)
            ph_l += base_step * vm
            ph_r += step_r * vm
        else:
            ph_l += base_step
            ph_r += step_r

        idx = (i0 + k) % n
        sl = tbl[int(ph_l) & mask]
        sr_v = tbl[int(ph_r) & mask] if detune_cents != 0.0 else sl
        left[idx] += sl * env * gl
        right[idx] += sr_v * env * gr


def render_bronze_bell_circular(
    left: array.array,
    right: array.array,
    start_s: float,
    freq_hz: float,
    gain: float,
    pan: float = 0.0,
    decay_s: float = 2.6,
) -> None:
    """Cast-bronze Bellwell cathedral bell (true minor-third bell partial ratios) wrapped mod N."""
    n = len(left)
    i0 = int(round(start_s * SR))
    ln = int(round((decay_s * 2.2) * SR))
    gl, gr = pan_gains(pan)
    gl *= gain
    gr *= gain

    # Historic bronze bell modal series: Hum (0.5), Prime (1.0), Minor-3rd Tierce (1.189),
    # Fifth (1.498), Nominal (2.0), Superquint (2.996).
    partials = (
        (0.500, 0.34, decay_s * 1.15),
        (1.000, 0.62, decay_s * 0.85),
        (1.189, 0.40, decay_s * 0.68),
        (1.498, 0.26, decay_s * 0.52),
        (2.000, 0.44, decay_s * 0.44),
        (2.996, 0.18, decay_s * 0.24),
    )
    steps = [freq_hz * r * TABLE_SIZE / SR for r, _, _ in partials]
    amps = [a for _, a, _ in partials]
    dec_rates = [math.exp(-1.0 / max(1.0, d * SR)) for _, _, d in partials]
    envs = list(amps)
    phases = [0.0] * len(partials)
    tbl = SIN_TBL
    mask = TABLE_MASK
    atk_n = max(1, int(0.006 * SR))

    for k in range(ln):
        atk = k / atk_n if k < atk_n else 1.0
        # Smooth tail fade over last 15% so zero truncation click.
        tail = 1.0 if k < int(ln * 0.85) else max(0.0, (ln - k) / (ln * 0.15))
        s = 0.0
        for p in range(6):
            phases[p] += steps[p]
            e = envs[p]
            s += tbl[int(phases[p]) & mask] * e
            envs[p] = e * dec_rates[p]
        val = s * atk * tail
        idx = (i0 + k) % n
        left[idx] += val * gl
        right[idx] += val * gr


def render_pluck_note_circular(
    left: array.array,
    right: array.array,
    start_s: float,
    dur_s: float,
    freq_hz: float,
    gain: float,
    pan: float = 0.0,
) -> None:
    """Dark gothic harpsichord / steel-lute lead note wrapped circularly mod N."""
    n = len(left)
    i0 = int(round(start_s * SR))
    ln = max(64, int(round(dur_s * SR)))
    gl, gr = pan_gains(pan)
    gl *= gain
    gr *= gain

    tbl_bright = PLUCK_TBL
    tbl_body = CELLO_TBL
    mask = TABLE_MASK
    step = freq_hz * TABLE_SIZE / SR
    ph = 0.0
    atk_n = max(1, int(0.004 * SR))
    dec_bright = math.exp(-1.0 / (0.14 * SR))
    dec_body = math.exp(-1.0 / (max(0.22, dur_s * 0.55) * SR))
    eb = 1.0
    em = 1.0
    rel_start = int(ln * 0.80)
    rel_len = max(1, ln - rel_start)

    for k in range(ln):
        ph += step
        pi = int(ph) & mask
        atk = k / atk_n if k < atk_n else 1.0
        rel = 1.0 if k < rel_start else (ln - k) / rel_len
        s = (tbl_bright[pi] * eb * 0.58 + tbl_body[pi] * em * 0.42) * atk * rel
        eb *= dec_bright
        em *= dec_body
        idx = (i0 + k) % n
        left[idx] += s * gl
        right[idx] += s * gr


def render_perc_hit_circular(
    left: array.array,
    right: array.array,
    rng: random.Random,
    start_s: float,
    kind: str,
    gain: float,
    pan: float = 0.0,
    pitch_hz: float = 68.0,
) -> None:
    """Muted industrial chain clink, damp frame drum, or cathedral timpani wrapped mod N."""
    n = len(left)
    i0 = int(round(start_s * SR))
    gl, gr = pan_gains(pan)
    gl *= gain
    gr *= gain

    if kind == "frame_drum":
        ln = int(0.26 * SR)
        tmp = array.array("d", [0.0]) * ln
        _add_zone3_sub_drop(tmp, 0.0, 0.22, pitch_hz * 1.65, pitch_hz, 0.90, drive=1.5)
        _add_zone1_transient(tmp, rng, 0.0, 9.0, 820.0, 1.5, 0.25)
    elif kind == "timpani":
        ln = int(0.65 * SR)
        tmp = array.array("d", [0.0]) * ln
        _add_zone3_sub_drop(tmp, 0.0, 0.55, pitch_hz * 1.18, pitch_hz, 0.95, drive=1.4)
        _add_modal_partials(tmp, 0.0, 0.55, [
            (pitch_hz * 1.50, pitch_hz * 1.50, 0.30, 0.24),
            (pitch_hz * 1.98, pitch_hz * 1.98, 0.16, 0.15),
        ], gain=0.45)
        _add_zone1_transient(tmp, rng, 0.0, 12.0, 480.0, 1.3, 0.24)
    elif kind == "chain":
        ln = int(0.14 * SR)
        tmp = array.array("d", [0.0]) * ln
        _add_zone1_transient(tmp, rng, 0.0, 14.0, 3900.0, 2.8, 0.65)
        _add_zone1_transient(tmp, rng, 0.018, 16.0, 5600.0, 3.2, 0.45)
        _add_modal_partials(tmp, 0.002, 0.11, [
            (2380.0, 2360.0, 0.28, 0.045),
            (3790.0, 3760.0, 0.20, 0.035),
        ], gain=0.35)
    else:  # anvil tick
        ln = int(0.28 * SR)
        tmp = array.array("d", [0.0]) * ln
        _add_zone1_transient(tmp, rng, 0.0, 8.0, 4600.0, 2.2, 0.75)
        _add_modal_partials(tmp, 0.0, 0.24, [
            (1174.7, 1170.0, 0.45, 0.14),
            (1890.0, 1882.0, 0.34, 0.10),
            (2960.0, 2948.0, 0.22, 0.07),
        ], gain=0.50)

    for k in range(ln):
        idx = (i0 + k) % n
        v = tmp[k]
        left[idx] += v * gl
        right[idx] += v * gr


def build_music_mainmenu_bellwell(rng: random.Random) -> tuple[array.array, array.array]:
    """8 bars 4/4 @ 72 BPM (26.6667s = 1,176,000 samples exact), D Minor Bellwell Motif."""
    bpm = 72.0
    beat = 60.0 / bpm
    bar = 4.0 * beat
    n = int(round(8.0 * bar * SR))  # 1,176,000 exact
    left = array.array("d", [0.0]) * n
    right = array.array("d", [0.0]) * n

    # 8-bar Gothic D minor progression: Dm9 | Bbmaj7 | Gm7 | A7sus4-A7 | Dm9 | Fmaj7 | Gm9 | A7
    chords = [
        ("D2",  ["D3", "A3", "E4", "F4"]),
        ("Bb1", ["Bb2", "F3", "A3", "D4"]),
        ("G1",  ["G2", "D3", "F3", "Bb3"]),
        ("A1",  ["A2", "E3", "G3", "C#4"]),
        ("D2",  ["D3", "A3", "E4", "F4"]),
        ("F2",  ["F3", "C4", "E4", "A4"]),
        ("G1",  ["G2", "D3", "A3", "Bb3"]),
        ("A1",  ["A2", "E3", "G3", "C#4"]),
    ]

    # Layer 3 (Cathedral Organ Pad) + Layer 4 (Contrabass Pedal)
    for b_idx, (bass, voices) in enumerate(chords):
        t0 = b_idx * bar + 0.025  # Keep sample 0 smooth for minimal OGG MDCT seam.
        render_wavetable_note_circular(
            left, right, CELLO_TBL, t0, bar * 0.96, midi_to_hz(note_midi(bass)),
            gain=0.34, pan=-0.06, atk_s=0.18, rel_s=0.35, detune_cents=3.5,
        )
        for v_idx, vn in enumerate(voices):
            pan = -0.35 + 0.70 * (v_idx / max(1, len(voices) - 1))
            render_wavetable_note_circular(
                left, right, ORGAN_TBL, t0, bar * 0.95, midi_to_hz(note_midi(vn)),
                gain=0.115, pan=pan, atk_s=0.28, rel_s=0.45, detune_cents=4.0,
            )

    # Layer 1 (Signature Bronze Bellwell Motif — sparse tolling bells with Ma breathing room)
    bell_events = [
        (0.0, "D5", 0.34, 0.12), (2.5, "F5", 0.26, -0.18),
        (4.0, "E5", 0.30, 0.16), (7.0, "A4", 0.28, -0.10),
        (8.0, "Bb4", 0.28, 0.15), (11.0, "A4", 0.24, -0.15),
        (12.0, "C#5", 0.30, 0.12),
        (16.0, "D5", 0.36, 0.08), (18.5, "A5", 0.28, -0.22),
        (20.0, "G5", 0.28, 0.20), (22.5, "F5", 0.26, -0.14),
        (24.0, "E5", 0.30, 0.18), (26.5, "D5", 0.28, -0.12),
        (28.0, "C#5", 0.30, 0.10), (30.5, "A4", 0.24, -0.08),
    ]
    for b_pos, nt, g, pan in bell_events:
        render_bronze_bell_circular(
            left, right, b_pos * beat + 0.03, midi_to_hz(note_midi(nt)),
            gain=g, pan=pan, decay_s=2.7,
        )

    # Layer 2 (Expressive Low Dark Cello Counter-Melody)
    cello_phrase = [
        (1.0, 2.5, "A3"), (3.5, 0.5, "Bb3"), (4.0, 3.0, "F3"), (7.0, 1.0, "G3"),
        (8.0, 2.5, "Bb3"), (10.5, 1.5, "A3"), (12.0, 3.5, "E3"),
        (17.0, 2.0, "F3"), (19.0, 1.0, "G3"), (20.0, 2.5, "A3"), (22.5, 1.5, "C4"),
        (24.0, 2.5, "Bb3"), (26.5, 1.5, "G3"), (28.0, 2.0, "A3"), (30.0, 1.8, "E3"),
    ]
    for b_pos, dur_b, nt in cello_phrase:
        render_wavetable_note_circular(
            left, right, CELLO_TBL, b_pos * beat + 0.02, dur_b * beat * 0.92,
            midi_to_hz(note_midi(nt)), gain=0.22, pan=-0.26, atk_s=0.14, rel_s=0.26,
            vib_hz=5.1, vib_cents=11.0,
        )

    # Layer 5 (Distant Heartbeat Drum & Chain Sway)
    for bar_i in range(8):
        render_perc_hit_circular(left, right, rng, bar_i * bar + 0.03, "frame_drum", 0.16, pan=0.0, pitch_hz=62.0)
        if bar_i in (3, 7):
            render_perc_hit_circular(left, right, rng, (bar_i * 4 + 3.0) * beat, "chain", 0.08, pan=0.35)

    # Carve 260 Hz low-mid mud cleanly & add circular gothic cathedral hall reverb.
    left = apply_biquad_circular(left, "peak", 260.0, 1.2, -2.5)
    right = apply_biquad_circular(right, "peak", 260.0, 1.2, -2.5)
    add_circular_reverb_stereo(left, right, wet=0.30)
    return left, right


def build_music_prison_explore(rng: random.Random) -> tuple[array.array, array.array]:
    """12 bars 4/4 @ 90 BPM (32.000s = 1,411,200 samples exact), D Minor Baroque-Industrial."""
    bpm = 90.0
    beat = 60.0 / bpm
    bar = 4.0 * beat
    n = int(round(12.0 * bar * SR))  # 1,411,200 exact
    left = array.array("d", [0.0]) * n
    right = array.array("d", [0.0]) * n

    # 12 bars: A (1-4) -> A' (5-8) -> B Tension/Cadence (9-12)
    progression = [
        ("D2", ["D3", "A3", "F3", "A3"], ["D3", "A3", "F4"]),
        ("C2", ["C3", "A3", "F3", "A3"], ["C3", "A3", "F4"]),
        ("Bb1", ["Bb2", "F3", "D3", "F3"], ["Bb2", "F3", "D4"]),
        ("A1", ["A2", "E3", "C#3", "E3"], ["A2", "E3", "C#4"]),
        ("D2", ["D3", "A3", "F3", "E3"], ["D3", "A3", "F4"]),
        ("C2", ["C3", "G3", "E3", "G3"], ["C3", "G3", "E4"]),
        ("G1", ["G2", "D3", "Bb2", "D3"], ["G2", "D3", "Bb3"]),
        ("A1", ["A2", "E3", "G3", "C#3"], ["A2", "E3", "C#4"]),
        ("Bb1", ["Bb2", "F3", "D3", "A3"], ["Bb2", "F3", "D4"]),
        ("G1", ["G2", "D3", "Bb2", "F3"], ["G2", "D3", "Bb3"]),
        ("E2", ["E3", "Bb3", "G3", "D3"], ["E3", "Bb3", "G4"]),
        ("A1", ["A2", "E3", "C#3", "G3"], ["A2", "E3", "C#4"]),
    ]

    # Layer 1 (Baroque Cello 8th-Note Ostinato) + Layer 4 (Bass + Open Harmonic Pad)
    for b_idx, (bass, ost, pad) in enumerate(progression):
        t_bar = b_idx * bar + 0.02
        # Bass Foundation
        render_wavetable_note_circular(
            left, right, CELLO_TBL, t_bar, bar * 0.94, midi_to_hz(note_midi(bass)),
            gain=0.31, pan=-0.04, atk_s=0.06, rel_s=0.22, detune_cents=2.5,
        )
        # Open Dark Pad
        for p_idx, pn in enumerate(pad):
            pan = -0.32 + 0.32 * p_idx
            render_wavetable_note_circular(
                left, right, WARM_PAD_TBL, t_bar, bar * 0.95, midi_to_hz(note_midi(pn)),
                gain=0.095, pan=pan, atk_s=0.24, rel_s=0.36, detune_cents=4.5,
            )
        # Driving Baroque 8th-Note Cello Ostinato (8 eighth-notes per bar)
        for step_i in range(8):
            nt = ost[step_i % len(ost)]
            accent = 0.24 if (step_i % 4 == 0) else (0.18 if (step_i % 2 == 0) else 0.145)
            render_wavetable_note_circular(
                left, right, CELLO_TBL, t_bar + step_i * (beat * 0.5), beat * 0.36,
                midi_to_hz(note_midi(nt)), gain=accent, pan=-0.24, atk_s=0.014, rel_s=0.08,
            )

    # Layer 2 (Baroque Harpsichord/Pluck Lead Melody — enters bars 5-12 for Ma contrast!)
    lead_notes = [
        # Bars 1-4: sparse haunting motif hints
        (2.0, 1.5, "A4"), (6.0, 1.5, "F4"), (10.0, 1.5, "G4"), (14.0, 1.8, "E4"),
        # Bars 5-8: full D minor baroque statement
        (16.0, 1.0, "D5"), (17.0, 0.5, "E5"), (17.5, 0.5, "F5"), (18.0, 1.5, "A5"), (19.5, 0.5, "G5"),
        (20.0, 1.5, "F5"), (21.5, 0.5, "E5"), (22.0, 1.5, "C5"),
        (24.0, 1.0, "Bb4"), (25.0, 1.0, "D5"), (26.0, 1.5, "G5"), (27.5, 0.5, "F5"),
        (28.0, 2.0, "E5"), (30.0, 1.5, "C#5"),
        # Bars 9-12: dark climbing tension & harmonic-minor cadence
        (32.0, 1.0, "F5"), (33.0, 0.5, "E5"), (33.5, 0.5, "D5"), (34.0, 1.5, "Bb4"), (35.5, 0.5, "C5"),
        (36.0, 1.0, "D5"), (37.0, 1.0, "G5"), (38.0, 1.5, "F5"), (39.5, 0.5, "E5"),
        (40.0, 1.0, "G5"), (41.0, 0.5, "F5"), (41.5, 0.5, "E5"), (42.0, 1.5, "D5"), (43.5, 0.5, "Bb4"),
        (44.0, 1.5, "C#5"), (45.5, 0.5, "E5"), (46.0, 1.8, "A4"),
    ]
    for b_pos, dur_b, nt in lead_notes:
        render_pluck_note_circular(
            left, right, b_pos * beat + 0.02, dur_b * beat * 0.95,
            midi_to_hz(note_midi(nt)), gain=0.24, pan=0.28,
        )

    # Layer 3 (Bowed Viola Counter-Melody — weaving opposite the lead)
    counter_notes = [
        (8.0, 3.0, "D4"), (12.0, 3.2, "C#4"),
        (18.0, 2.0, "F4"), (22.0, 2.0, "E4"), (26.0, 2.0, "D4"), (30.0, 2.0, "A3"),
        (34.0, 2.0, "F4"), (38.0, 2.0, "Bb4"), (42.0, 2.0, "G4"), (45.0, 2.8, "E4"),
    ]
    for b_pos, dur_b, nt in counter_notes:
        render_wavetable_note_circular(
            left, right, CELLO_TBL, b_pos * beat + 0.02, dur_b * beat * 0.90,
            midi_to_hz(note_midi(nt)), gain=0.175, pan=-0.34, atk_s=0.11, rel_s=0.22,
            vib_hz=5.4, vib_cents=10.0,
        )

    # Layer 5 (Muted Prison Chain Percussion + Frame Drum + Anvil Ticks)
    for bar_i in range(12):
        tb = bar_i * bar + 0.02
        render_perc_hit_circular(left, right, rng, tb, "frame_drum", 0.22, pan=0.0, pitch_hz=66.0)
        render_perc_hit_circular(left, right, rng, tb + 2.5 * beat, "frame_drum", 0.16, pan=0.05, pitch_hz=64.0)
        render_perc_hit_circular(left, right, rng, tb + 1.0 * beat, "chain", 0.105, pan=-0.40)
        render_perc_hit_circular(left, right, rng, tb + 3.0 * beat, "chain", 0.12, pan=0.42)
        if bar_i in (3, 7, 11):
            render_perc_hit_circular(left, right, rng, tb + 3.5 * beat, "anvil", 0.11, pan=0.25)

    left = apply_biquad_circular(left, "peak", 290.0, 1.2, -2.8)
    right = apply_biquad_circular(right, "peak", 290.0, 1.2, -2.8)
    add_circular_reverb_stereo(left, right, wet=0.24)
    return left, right


def build_music_gothic_cathedral(rng: random.Random) -> tuple[array.array, array.array]:
    """12 bars 4/4 @ 96 BPM (30.000s = 1,323,000 samples exact), C# Minor Gothic Cathedral."""
    bpm = 96.0
    beat = 60.0 / bpm
    bar = 4.0 * beat
    n = int(round(12.0 * bar * SR))  # 1,323,000 exact
    left = array.array("d", [0.0]) * n
    right = array.array("d", [0.0]) * n

    # 12 bars C# minor: C#m | A | F#m | G#7 | C#m | E/B | A | G#7 | F#m | D#dim7 | C#m/G# | G#7
    progression = [
        ("C#2", ["C#2", "G#2", "E2", "G#2"], ["C#3", "G#3", "E4", "C#5"], "G#3"),
        ("A1",  ["A1", "E2", "C#2", "E2"],   ["A2", "E3", "C#4", "A4"],  "E3"),
        ("F#1", ["F#1", "C#2", "A1", "C#2"], ["F#2", "C#3", "A3", "F#4"], "F#3"),
        ("G#1", ["G#1", "D#2", "C2", "D#2"], ["G#2", "D#3", "C4", "G#4"], "G#3"),
        ("C#2", ["C#2", "G#2", "E2", "B2"],  ["C#3", "G#3", "E4", "B4"], "G#3"),
        ("B1",  ["B1", "G#2", "E2", "G#2"],  ["B2", "G#3", "E4", "B4"],  "B3"),
        ("A1",  ["A1", "E2", "C#2", "G#2"],  ["A2", "E3", "C#4", "G#4"], "A3"),
        ("G#1", ["G#1", "D#2", "F#2", "C2"], ["G#2", "D#3", "C4", "F#4"], "G#3"),
        ("F#1", ["F#1", "C#2", "A1", "E2"],  ["F#2", "C#3", "A3", "E4"], "A3"),
        ("D#2", ["D#2", "A2", "F#2", "C2"],  ["D#3", "A3", "F#4", "C5"], "A3"),
        ("G#1", ["G#1", "E2", "C#2", "G#2"], ["G#2", "C#3", "E4", "G#4"], "G#3"),
        ("G#1", ["G#1", "D#2", "C2", "F#2"], ["G#2", "D#3", "C4", "G#4"], "G#3"),
    ]

    # Layer 1 (Gothic Pipe Organ) + Layer 2 (Bowed Contrabass Ostinato) + Layer 3 (Solemn Brass Swell)
    for b_idx, (bass, ost, org, brass_nt) in enumerate(progression):
        t_bar = b_idx * bar + 0.02
        # Cathedral Pipe Organ Chords
        for o_idx, on in enumerate(org):
            pan = -0.38 + 0.76 * (o_idx / max(1, len(org) - 1))
            render_wavetable_note_circular(
                left, right, ORGAN_TBL, t_bar, bar * 0.96, midi_to_hz(note_midi(on)),
                gain=0.115, pan=pan, atk_s=0.16, rel_s=0.34, detune_cents=4.0,
            )
        # Bowed Contrabass 8th-Note Ostinato
        for step_i in range(8):
            nt = ost[step_i % len(ost)]
            accent = 0.28 if (step_i % 4 == 0) else (0.21 if (step_i % 2 == 0) else 0.165)
            render_wavetable_note_circular(
                left, right, CELLO_TBL, t_bar + step_i * (beat * 0.5), beat * 0.38,
                midi_to_hz(note_midi(nt)), gain=accent, pan=-0.16, atk_s=0.015, rel_s=0.09,
            )
        # Solemn Brass Swells on phrase-leading & tension bars
        if b_idx in (0, 2, 4, 6, 8, 10, 11):
            dur_swell = bar * (1.85 if b_idx in (0, 4, 8) else 0.95)
            render_wavetable_note_circular(
                left, right, BRASS_TBL, t_bar + 0.08, dur_swell,
                midi_to_hz(note_midi(brass_nt)), gain=0.165, pan=0.26,
                atk_s=0.45, rel_s=0.42, vib_hz=4.6, vib_cents=8.0, detune_cents=3.0,
            )

    # Layer 4 (High Liturgical Organ Melody + Cathedral Bronze Chimes)
    melody = [
        (0.0, 2.0, "G#5"), (2.0, 1.0, "F#5"), (3.0, 1.0, "E5"),
        (4.0, 2.0, "E5"),  (6.0, 1.5, "C#5"),
        (8.0, 1.5, "A4"),  (9.5, 0.5, "B4"), (10.0, 2.0, "C#5"),
        (12.0, 2.5, "D#5"), (14.5, 1.5, "C5"),
        (16.0, 1.5, "C#5"), (17.5, 0.5, "D#5"), (18.0, 2.0, "E5"),
        (20.0, 1.5, "G#5"), (21.5, 0.5, "F#5"), (22.0, 2.0, "E5"),
        (24.0, 2.0, "A5"),  (26.0, 1.0, "G#5"), (27.0, 1.0, "F#5"),
        (28.0, 3.5, "G#5"),
        (32.0, 1.5, "F#5"), (33.5, 0.5, "G#5"), (34.0, 2.0, "A5"),
        (36.0, 2.0, "F#5"), (38.0, 1.5, "D#5"),
        (40.0, 2.0, "E5"),  (42.0, 1.5, "C#5"),
        (44.0, 2.0, "D#5"), (46.0, 1.8, "C5"),
    ]
    for b_pos, dur_b, nt in melody:
        render_wavetable_note_circular(
            left, right, ORGAN_TBL, b_pos * beat + 0.02, dur_b * beat * 0.90,
            midi_to_hz(note_midi(nt)), gain=0.145, pan=-0.22, atk_s=0.05, rel_s=0.20,
            detune_cents=2.5,
        )

    for b_bar, b_nt in ((0, "C#5"), (4, "G#5"), (8, "F#5"), (11, "G#4")):
        render_bronze_bell_circular(
            left, right, b_bar * bar + 0.03, midi_to_hz(note_midi(b_nt)),
            gain=0.22, pan=0.18, decay_s=2.4,
        )

    # Layer 5 (Deep Cathedral Timpani & Solemn Stone Accents)
    for bar_i in range(12):
        tb = bar_i * bar + 0.02
        pitch = 69.3 if (bar_i % 4 == 0) else (55.0 if (bar_i % 4 == 1) else 51.9)
        render_perc_hit_circular(left, right, rng, tb, "timpani", 0.24, pan=-0.10, pitch_hz=pitch)
        if bar_i in (3, 7, 11):
            render_perc_hit_circular(left, right, rng, tb + 2.0 * beat, "timpani", 0.18, pan=0.12, pitch_hz=51.9)
            render_perc_hit_circular(left, right, rng, tb + 3.0 * beat, "timpani", 0.22, pan=0.0, pitch_hz=51.9)

    left = apply_biquad_circular(left, "peak", 280.0, 1.1, -3.0)
    right = apply_biquad_circular(right, "peak", 280.0, 1.1, -3.0)
    add_circular_reverb_stereo(left, right, wet=0.30)
    return left, right


def build_ambience_gothic_cathedral(rng: random.Random) -> tuple[array.array, array.array]:
    """18.000s EXACT (793,800 samples) 3-Layer Living Gothic Cathedral Soundscape."""
    dur_s = 18.0
    n = int(round(dur_s * SR))  # 793,800 exact
    left = array.array("d", [0.0]) * n
    right = array.array("d", [0.0]) * n

    # Layer 1: Cold cathedral stone air (decorrelated filtered pink-ish noise, wrapped via circular biquads).
    raw_l = _noise_buf(n, rng)
    raw_r = _noise_buf(n, rng)
    air_l = apply_biquad_circular(apply_biquad_circular(raw_l, "lp", 720.0, 0.707), "hp", 80.0, 0.707)
    air_r = apply_biquad_circular(apply_biquad_circular(raw_r, "lp", 720.0, 0.707), "hp", 80.0, 0.707)
    # Stone-vault modal resonance around 155 Hz & 310 Hz.
    vault_l = apply_biquad_circular(raw_l, "bp", 155.0, 3.5)
    vault_r = apply_biquad_circular(raw_r, "bp", 162.0, 3.5)

    # Layer 2: Slow breathing resonant gothic arch wind (exact integer cycles per 18s -> zero seam!).
    wind_src_l = apply_biquad_circular(raw_l, "bp", 540.0, 2.8)
    wind_src_r = apply_biquad_circular(raw_r, "bp", 585.0, 2.8)
    high_draft_l = apply_biquad_circular(raw_l, "bp", 1180.0, 4.2)
    high_draft_r = apply_biquad_circular(raw_r, "bp", 1240.0, 4.2)

    inv_n = 1.0 / n
    for i in range(n):
        u = i * inv_n
        # Exact periodic modulation cycles (1x, 2x, 3x over 18s) -> seamless wrap.
        breath_l = 0.72 + 0.28 * math.sin(TWO_PI * (1.0 * u) + 0.4)
        breath_r = 0.72 + 0.28 * math.sin(TWO_PI * (1.0 * u) + 1.9)
        gust_l = 0.50 + 0.50 * math.sin(TWO_PI * (2.0 * u) + 0.2) * (0.65 + 0.35 * math.cos(TWO_PI * u))
        gust_r = 0.50 + 0.50 * math.sin(TWO_PI * (2.0 * u) + 1.5) * (0.65 + 0.35 * math.cos(TWO_PI * u + 0.9))
        draft = 0.35 + 0.65 * (0.5 + 0.5 * math.sin(TWO_PI * (3.0 * u) + 0.7))

        left[i] = air_l[i] * 0.65 * breath_l + vault_l[i] * 0.42 + wind_src_l[i] * 0.52 * gust_l + high_draft_l[i] * 0.14 * draft
        right[i] = air_r[i] * 0.65 * breath_r + vault_r[i] * 0.42 + wind_src_r[i] * 0.52 * gust_r + high_draft_r[i] * 0.14 * draft

    # Layer 3A: Muted gothic brazier ember crackles (sparse deterministic micro-snaps panned across nave).
    t_cur = 0.45
    while t_cur < dur_s - 0.35:
        pan = rng.uniform(-0.55, 0.55)
        gl, gr = pan_gains(pan)
        ln = rng.randint(int(0.005 * SR), int(0.015 * SR))
        crk = _noise_buf(ln, rng)
        for k in range(ln):
            crk[k] *= math.exp(-k / max(1.0, ln * 0.22))
        fc = rng.uniform(2800.0, 6800.0)
        crk_f = apply_biquad(crk, "bp", fc, 2.4)
        pk = max((abs(v) for v in crk_f), default=1.0) or 1.0
        amp = rng.uniform(0.025, 0.075)
        i0 = int(round(t_cur * SR))
        for k in range(ln):
            idx = (i0 + k) % n
            v = (crk_f[k] / pk) * amp
            left[idx] += v * gl
            right[idx] += v * gr
        t_cur += rng.uniform(0.32, 1.35)

    # Layer 3B: Distant stone-vault water droplets (3 subtle pitched pings wrapped in reverb).
    for drop_t, drop_f, drop_pan in ((3.2, 1380.0, -0.45), (9.7, 1620.0, 0.38), (14.8, 1260.0, -0.22)):
        i0 = int(round(drop_t * SR))
        ln = int(0.065 * SR)
        gl, gr = pan_gains(drop_pan)
        phase = 0.0
        for k in range(ln):
            t = k / SR
            f = drop_f * (1.0 + 0.48 * (t / 0.065))
            phase += TWO_PI * f / SR
            env = min(1.0, t / 0.002) * math.exp(-t / 0.014)
            v = math.sin(phase) * env * 0.042
            idx = (i0 + k) % n
            left[idx] += v * gl
            right[idx] += v * gr

    # Subtle circular cathedral stone tail.
    add_circular_reverb_stereo(left, right, wet=0.22)
    return left, right


# ---------------------------------------------------------------------------
# Entrypoint
# ---------------------------------------------------------------------------

def generate_all() -> dict[str, dict[str, float]]:
    rng = random.Random(SEED)
    ENEMIES_DIR.mkdir(parents=True, exist_ok=True)
    MUSIC_DIR.mkdir(parents=True, exist_ok=True)

    sfx_specs = [
        ("sfx_enemy_telegraph_01.wav", build_enemy_telegraph, -3.5),
        ("sfx_enemy_zombie_claw_01.wav", build_zombie_claw, -3.8),
        ("sfx_enemy_zombie_lunge_01.wav", build_zombie_lunge, -3.8),
        ("sfx_enemy_rat_pounce_01.wav", build_rat_pounce, -4.2),
        ("sfx_enemy_shield_dash_01.wav", build_shield_dash, -3.6),
        ("sfx_enemy_archer_shoot_01.wav", build_archer_shoot, -4.0),
        ("sfx_enemy_grenadier_throw_01.wav", build_grenadier_throw, -4.0),
        ("sfx_enemy_death_01.wav", build_enemy_death, -3.6),
        ("sfx_combat_crit_chime_01.wav", build_combat_crit_chime, -3.4),
        ("sfx_combat_rally_heal_01.wav", build_combat_rally_heal, -4.4),
    ]

    loop_specs = [
        ("mus_mainmenu_bellwell_loop.ogg", build_music_mainmenu_bellwell, -16.5, -1.6, 32.0),
        ("mus_prison_explore_loop.ogg", build_music_prison_explore, -16.0, -1.6, 32.0),
        ("mus_gothic_cathedral_loop.ogg", build_music_gothic_cathedral, -16.0, -1.6, 32.0),
        ("amb_gothic_cathedral_loop.ogg", build_ambience_gothic_cathedral, -22.5, -2.5, 70.0),
    ]

    report: dict[str, dict[str, float]] = {}

    for filename, builder, target_peak in sfx_specs:
        out_path = ENEMIES_DIR / filename
        raw = builder(rng)
        metrics = master_short_sfx(raw, out_path, target_peak_dbfs=target_peak)
        rel = out_path.relative_to(REPO_ROOT).as_posix()
        report[rel] = metrics
        print(f"[SFX]  {rel} -> {metrics}", flush=True)

    for filename, builder, target_lufs, max_tp, hpf_hz in loop_specs:
        out_path = MUSIC_DIR / filename
        left, right = builder(rng)
        metrics = master_loop_ogg(
            left, right, out_path,
            target_lufs=target_lufs,
            max_true_peak_dbtp=max_tp,
            hpf_hz=hpf_hz,
        )
        rel = out_path.relative_to(REPO_ROOT).as_posix()
        report[rel] = metrics
        print(f"[LOOP] {rel} -> {metrics}", flush=True)

    return report


def main() -> int:
    summary = generate_all()
    print("\n=== WAVE 3 AUDIO TELEMETRY JSON ===")
    print(json.dumps(summary, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
