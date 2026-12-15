"""Generate the 4 DMCA-safe 150.000 BPM Stereo OGG music & ambience assets for Boss Death Phase 2.

Exact DSP sample counts at 44100 Hz, 150.000 BPM, 4/4:
- 1 beat = 17,640 samples (0.400000s)
- 1 bar  = 70,560 samples (1.600000s)
- mus_boss2_eclipse_intro_01.ogg   : 4 bars  = 282,240 samples (6.400s), -18.5 LUFS, <= -1.5 dBTP
- mus_boss2_eclipse_loop_01.ogg    : 48 bars = 3,386,880 samples (76.800s), -16.5 LUFS, <= -1.8 dBTP
- mus_boss2_overdrive_stem_01.ogg  : 48 bars = 3,386,880 samples (76.800s), HPF 120 Hz (24 dB/oct), -20.5 LUFS, <= -3.0 dBTP
- amb_boss2_eclipse_storm_01.ogg   : 20 bars = 1,411,200 samples (32.000s), -22.5 LUFS, <= -3.0 dBTP
"""

from __future__ import annotations

import re
import subprocess
import tempfile
import wave
from pathlib import Path
import numpy as np
from scipy import signal

SR = 44100
BPM = 150.0
SAMPLES_PER_BEAT = 17640
SAMPLES_PER_BAR = 70560
OUT_DIR = Path(__file__).resolve().parents[1] / "Assets/_Project/Features/BossDeath/Audio/Phase2"

# D Phrygian Dominant scale (D2 = 73.416 Hz): D, Eb, F#, G, A, Bb, C
D2 = 73.41619198
SEMI = {
    "D1": 36.7081, "D2": 73.4162, "Eb2": 77.7817, "F#2": 92.4986, "G2": 97.9989, "A2": 110.0000, "Bb2": 116.5409, "C3": 130.8128,
    "D3": 146.8324, "Eb3": 155.5635, "F#3": 184.9972, "G3": 195.9977, "A3": 220.0000, "Bb3": 233.0819, "C4": 261.6256,
    "D4": 293.6648, "Eb4": 311.1270, "F#4": 369.9944, "G4": 391.9954, "G#4": 415.3047, "A4": 440.0000, "Bb4": 466.1638, "C5": 523.2511,
    "D5": 587.3295, "Eb5": 622.2540, "F#5": 739.9888, "A5": 880.0000,
}


def _organ_voice(t: np.ndarray, freq: float) -> np.ndarray:
    w = 2.0 * np.pi * freq * t
    return (
        0.52 * np.sin(w)
        + 0.28 * np.sin(2.0 * w)
        + 0.14 * np.sin(3.0 * w)
        + 0.08 * np.sin(4.0 * w)
        + 0.04 * np.sin(6.0 * w)
    )


def _bowed_string(t: np.ndarray, freq: float) -> np.ndarray:
    phase = (freq * t) % 1.0
    saw = 2.0 * phase - 1.0
    return 0.65 * saw + 0.35 * np.sin(2.0 * np.pi * freq * t)


def _taiko_hit(length: int, rng: np.random.Generator, pitch: float = 92.0) -> np.ndarray:
    n = np.arange(length, dtype=np.float64) / SR
    freq_env = pitch * (1.0 + 1.35 * np.exp(-n * 38.0))
    phase = 2.0 * np.pi * np.cumsum(freq_env) / SR
    body = np.sin(phase) * np.exp(-n * 6.8)
    click = rng.normal(0.0, 1.0, length) * np.exp(-n * 75.0) * 0.35
    return body + click


def _anvil_hit(length: int, rng: np.random.Generator) -> np.ndarray:
    n = np.arange(length, dtype=np.float64) / SR
    ratios = (1.0, 1.47, 2.09, 2.86, 3.63)
    sig = np.zeros(length, dtype=np.float64)
    for idx, r in enumerate(ratios):
        sig += np.sin(2.0 * np.pi * 620.0 * r * n) * np.exp(-n * (10.0 + idx * 4.5)) / (idx + 1.0)
    transient = rng.normal(0.0, 0.25, length) * np.exp(-n * 110.0)
    return sig * 0.45 + transient


def _tail_wrap_reverb(stereo: np.ndarray, wet: float = 0.22, circular: bool = True) -> np.ndarray:
    # Circular multi-tap stereo cathedral reflections so loop_seam_delta stays near zero
    n = stereo.shape[0]
    out = stereo.copy()
    taps_l = [(1764, 0.36), (3821, 0.24), (7103, 0.16), (11807, 0.10)]
    taps_r = [(2113, 0.36), (4391, 0.24), (7919, 0.16), (12953, 0.10)]
    for d, g in taps_l:
        if d < n:
            if circular:
                out[:, 0] += np.roll(stereo[:, 0], d) * g * wet
            else:
                out[d:, 0] += stereo[: n - d, 0] * g * wet
    for d, g in taps_r:
        if d < n:
            if circular:
                out[:, 1] += np.roll(stereo[:, 1], d) * g * wet
            else:
                out[d:, 1] += stereo[: n - d, 1] * g * wet
    return out


def _apply_seam_safety(stereo: np.ndarray, fade_samples: int = 128) -> np.ndarray:
    if fade_samples > 0 and stereo.shape[0] > fade_samples * 4:
        # Blend exact wrap boundary smoothly
        alpha = np.linspace(0.0, 1.0, fade_samples, dtype=np.float64)[:, None]
        head = stereo[:fade_samples].copy()
        tail = stereo[-fade_samples:].copy()
        mid = 0.5 * (head + tail)
        stereo[:fade_samples] = mid * (1.0 - alpha) + head * alpha
        stereo[-fade_samples:] = tail * (1.0 - alpha) + mid * alpha
    return stereo


def _measure_ebur128(wav_path: Path) -> tuple[float, float]:
    proc = subprocess.run(
        ["ffmpeg", "-hide_banner", "-nostats", "-i", str(wav_path), "-af", "ebur128=peak=true", "-f", "null", "-"],
        capture_output=True,
        text=True,
        check=True,
    )
    txt = proc.stderr + "\n" + proc.stdout
    tail = txt[txt.rfind("Summary:"):] if "Summary:" in txt else txt
    m_i = re.search(r"I:\s*(-?[0-9]+(?:\.[0-9]+)?)\s*LUFS", tail)
    m_tp = re.search(r"True peak:[\s\S]*?Peak:\s*(-?[0-9]+(?:\.[0-9]+)?)\s*dBFS", tail)
    lufs = float(m_i.group(1)) if m_i else -18.0
    tp = float(m_tp.group(1)) if m_tp else -3.0
    return lufs, tp


def _save_mastered_ogg(stereo: np.ndarray, out_ogg: Path, target_lufs: float, max_dbtp: float) -> None:
    stereo = np.nan_to_num(stereo, nan=0.0, posinf=0.0, neginf=0.0)
    peak = float(np.max(np.abs(stereo)))
    if peak > 0.85:
        stereo = stereo * (0.85 / peak)

    with tempfile.TemporaryDirectory() as tmp:
        tmp_wav = Path(tmp) / "raw.wav"
        pcm = np.clip(stereo * 32767.0, -32767.0, 32767.0).astype("<i2")
        with wave.open(str(tmp_wav), "wb") as wf:
            wf.setnchannels(2)
            wf.setsampwidth(2)
            wf.setframerate(SR)
            wf.writeframes(pcm.tobytes())

        lufs, tp = _measure_ebur128(tmp_wav)
        gain_lufs = target_lufs - lufs
        gain_tp = (max_dbtp - 0.35) - tp
        gain_db = min(gain_lufs, gain_tp)
        out_ogg.parent.mkdir(parents=True, exist_ok=True)
        subprocess.run(
            [
                "ffmpeg", "-hide_banner", "-loglevel", "error", "-y",
                "-i", str(tmp_wav),
                "-af", f"volume={gain_db:.3f}dB",
                "-ar", str(SR), "-c:a", "libvorbis", "-q:a", "6",
                str(out_ogg),
            ],
            check=True,
        )


def build_intro(rng: np.random.Generator) -> np.ndarray:
    n = 4 * SAMPLES_PER_BAR  # 282,240 samples (6.400s)
    t = np.arange(n, dtype=np.float64) / SR
    out = np.zeros((n, 2), dtype=np.float64)

    # Sustained gothic organ chord D-A-F#-Eb crescendo
    chord = (
        0.55 * _organ_voice(t, SEMI["D2"])
        + 0.35 * _organ_voice(t, SEMI["A2"])
        + 0.26 * _organ_voice(t, SEMI["F#3"])
        + 0.22 * _organ_voice(t, SEMI["Eb3"])
    )
    swell = np.clip((t / 5.8) ** 0.7, 0.12, 1.0)
    out[:, 0] += chord * swell * 0.42
    out[:, 1] += chord * swell * 0.42

    # Taiko + anvil downbeat slams on every bar + fill on bar 4
    taiko = _taiko_hit(18000, rng, pitch=88.0)
    anvil = _anvil_hit(16000, rng)
    for bar in range(4):
        idx = bar * SAMPLES_PER_BAR
        out[idx:idx + len(taiko), 0] += taiko * 0.55
        out[idx:idx + len(taiko), 1] += taiko * 0.55
        if bar in (0, 2, 3):
            out[idx:idx + len(anvil), 0] += anvil * 0.35
            out[idx:idx + len(anvil), 1] += anvil * 0.42

    # Rapid riser hits on bar 4 leading into Loop Beat 1
    for sub in range(4, 8):
        idx = 3 * SAMPLES_PER_BAR + sub * (SAMPLES_PER_BEAT // 2)
        hit = _taiko_hit(8000, rng, pitch=95.0 + sub * 8.0)
        end = min(n, idx + len(hit))
        out[idx:end, 0] += hit[: end - idx] * 0.48
        out[idx:end, 1] += hit[: end - idx] * 0.48

    # Storm sub-pulse
    sub_pulse = np.sin(2.0 * np.pi * 65.0 * t) * (0.5 + 0.5 * np.sin(2.0 * np.pi * (BPM / 30.0) * t)) * 0.22
    out[:, 0] += sub_pulse
    out[:, 1] += sub_pulse

    out = _tail_wrap_reverb(out, wet=0.20, circular=False)
    # 5ms edge anti-click without exceeding 25ms leading silence
    out[:160] *= np.linspace(0.0, 1.0, 160)[:, None]
    out[-220:] *= np.linspace(1.0, 0.0, 220)[:, None]
    return out


def build_main_loop(rng: np.random.Generator) -> np.ndarray:
    n = 48 * SAMPLES_PER_BAR  # 3,386,880 samples (76.800s)
    t = np.arange(n, dtype=np.float64) / SR
    out = np.zeros((n, 2), dtype=np.float64)

    # Harmonic progression per 4-bar phrase across 48 bars (D Phrygian Dominant)
    roots = ["D2", "Eb2", "D2", "C3", "D2", "Bb2", "A2", "D2", "D2", "Eb2", "G2", "A2"]
    organ_mel = ["D4", "Eb4", "F#4", "G4", "A4", "Bb4", "A4", "F#4", "Eb4", "D4", "C4", "D4"]

    sixteenth = SAMPLES_PER_BEAT // 4
    cello_wave_cache = {}
    for note_name in set(roots + ["A2", "F#3"]):
        freq = SEMI[note_name]
        wlen = sixteenth * 2
        tt = np.arange(wlen, dtype=np.float64) / SR
        env = np.sin(np.pi * np.clip(tt / (0.14), 0.0, 1.0)) * np.exp(-tt * 8.5)
        cello_wave_cache[note_name] = _bowed_string(tt, freq) * env

    taiko_big = _taiko_hit(18000, rng, pitch=84.0)
    taiko_acc = _taiko_hit(10000, rng, pitch=108.0)
    anvil = _anvil_hit(14000, rng)

    for bar in range(48):
        phrase_idx = (bar // 4) % len(roots)
        root_name = roots[phrase_idx]
        root_freq = SEMI[root_name]
        bar_start = bar * SAMPLES_PER_BAR
        bar_t = np.arange(SAMPLES_PER_BAR, dtype=np.float64) / SR

        # Pipe organ pedaltone + gothic block chord
        fifth_freq = root_freq * 1.5
        third_freq = root_freq * 2.52
        bar_env = 0.85 + 0.15 * np.sin(np.pi * np.arange(SAMPLES_PER_BAR) / SAMPLES_PER_BAR)
        organ = (
            0.48 * _organ_voice(bar_t, root_freq)
            + 0.30 * _organ_voice(bar_t, fifth_freq)
            + 0.22 * _organ_voice(bar_t, third_freq)
        ) * bar_env
        out[bar_start:bar_start + SAMPLES_PER_BAR, 0] += organ * 0.34
        out[bar_start:bar_start + SAMPLES_PER_BAR, 1] += organ * 0.32

        # 16th-note cello ostinato
        ost = cello_wave_cache[root_name]
        for step in range(16):
            s_idx = bar_start + step * sixteenth
            accent = 0.42 if step % 4 == 0 else (0.28 if step % 2 == 0 else 0.18)
            end = min(n, s_idx + len(ost))
            seg = ost[: end - s_idx] * accent
            out[s_idx:end, 0] += seg * 0.92
            out[s_idx:end, 1] += seg * 1.08

        # Taiko & iron anvil rhythm
        for beat in range(4):
            b_idx = bar_start + beat * SAMPLES_PER_BEAT
            if beat in (0, 2):
                out[b_idx:b_idx + len(taiko_big), 0] += taiko_big * 0.52
                out[b_idx:b_idx + len(taiko_big), 1] += taiko_big * 0.52
            else:
                out[b_idx:b_idx + len(taiko_acc), 0] += taiko_acc * 0.36
                out[b_idx:b_idx + len(taiko_acc), 1] += taiko_acc * 0.36
            if beat == 2:
                out[b_idx:b_idx + len(anvil), 0] += anvil * 0.28
                out[b_idx:b_idx + len(anvil), 1] += anvil * 0.35

        # Gothic motif lead every 2 bars
        if bar % 2 == 0:
            mel_freq = SEMI[organ_mel[bar % len(organ_mel)]]
            mel = _organ_voice(bar_t, mel_freq) * np.exp(-bar_t * 1.6) * 0.24
            out[bar_start:bar_start + SAMPLES_PER_BAR, 0] += mel * 0.85
            out[bar_start:bar_start + SAMPLES_PER_BAR, 1] += mel * 1.10

    # Band-limited storm synth sub-pulse (55-180 Hz)
    sub = np.sin(2.0 * np.pi * 62.0 * t) * (0.55 + 0.45 * np.sin(2.0 * np.pi * (BPM / 60.0) * t))
    out[:, 0] += sub * 0.16
    out[:, 1] += sub * 0.16

    out = _tail_wrap_reverb(out, wet=0.22, circular=True)
    return _apply_seam_safety(out)


def build_overdrive_stem(rng: np.random.Generator) -> np.ndarray:
    n = 48 * SAMPLES_PER_BAR  # exact 3,386,880 samples
    out = np.zeros((n, 2), dtype=np.float64)

    eighth = SAMPLES_PER_BEAT // 2
    sixteenth = SAMPLES_PER_BEAT // 4
    snare = _taiko_hit(7000, rng, pitch=168.0) * 0.4 + _anvil_hit(7000, rng) * 0.65
    arp_notes = ["D4", "F#4", "A4", "Bb4", "A4", "G#4", "F#4", "Eb4"]

    for bar in range(48):
        bar_start = bar * SAMPLES_PER_BAR
        bar_t = np.arange(SAMPLES_PER_BAR, dtype=np.float64) / SR

        # Double-time snare/anvil battery
        for step in range(8):
            idx = bar_start + step * eighth
            gain = 0.42 if step % 2 == 1 else 0.24
            end = min(n, idx + len(snare))
            out[idx:end, 0] += snare[: end - idx] * gain * (1.05 if step % 2 == 1 else 0.85)
            out[idx:end, 1] += snare[: end - idx] * gain * (0.85 if step % 2 == 1 else 1.05)

        # High-voltage 16th-note eclipse arpeggio
        for step in range(16):
            idx = bar_start + step * sixteenth
            freq = SEMI[arp_notes[(step + bar) % len(arp_notes)]] * 1.0
            alen = sixteenth
            at = np.arange(alen, dtype=np.float64) / SR
            aenv = np.exp(-at * 18.0)
            sig = (0.65 * np.sin(2.0 * np.pi * freq * at) + 0.35 * np.sin(4.0 * np.pi * freq * at)) * aenv * 0.30
            out[idx:idx + alen, 0] += sig * (0.75 if step % 2 == 0 else 1.15)
            out[idx:idx + alen, 1] += sig * (1.15 if step % 2 == 0 else 0.75)

        # Ferocious solo violin + SATB gothic choir octave stabs on bar accents
        if bar % 2 == 0:
            vfreq = SEMI["A4" if (bar // 2) % 2 == 0 else "Bb4"]
            vib = 1.0 + 0.008 * np.sin(2.0 * np.pi * 5.8 * bar_t)
            violin = _bowed_string(bar_t, vfreq * vib) * np.sin(np.pi * np.arange(SAMPLES_PER_BAR) / SAMPLES_PER_BAR) * 0.25
            choir = (
                _organ_voice(bar_t, SEMI["D4"])
                + 0.7 * _organ_voice(bar_t, SEMI["D5"])
            ) * np.exp(-bar_t * 2.2) * 0.22
            out[bar_start:bar_start + SAMPLES_PER_BAR, 0] += violin + choir * 0.9
            out[bar_start:bar_start + SAMPLES_PER_BAR, 1] += violin + choir * 1.1

    out = _tail_wrap_reverb(out, wet=0.22, circular=True)

    # Mandatory 24 dB/oct 120 Hz Butterworth HPF so summing with base loop never cancels low-end
    sos = signal.butter(4, 120.0, btype="highpass", fs=SR, output="sos")
    out[:, 0] = signal.sosfiltfilt(sos, out[:, 0])
    out[:, 1] = signal.sosfiltfilt(sos, out[:, 1])
    return _apply_seam_safety(out)


def build_storm_ambience(rng: np.random.Generator) -> np.ndarray:
    n = 20 * SAMPLES_PER_BAR  # 1,411,200 samples (32.000s)
    t = np.arange(n, dtype=np.float64) / SR
    noise_l = rng.normal(0.0, 1.0, n)
    noise_r = rng.normal(0.0, 1.0, n)

    sos_wind = signal.butter(3, [90.0, 950.0], btype="bandpass", fs=SR, output="sos")
    wind_l = signal.sosfiltfilt(sos_wind, noise_l)
    wind_r = signal.sosfiltfilt(sos_wind, noise_r)

    gust = 0.65 + 0.35 * np.sin(2.0 * np.pi * (4.0 / 32.0) * t)
    rumble = np.sin(2.0 * np.pi * 52.0 * t + 0.4 * np.sin(2.0 * np.pi * 0.25 * t)) * 0.14
    out = np.column_stack([wind_l * gust + rumble, wind_r * gust + rumble])

    # Circular crossfade wrap over 1.0s
    wrap = SR
    alpha = np.linspace(0.0, 1.0, wrap)[:, None]
    head = out[:wrap].copy()
    tail = out[-wrap:].copy()
    out[:wrap] = tail * (1.0 - alpha) + head * alpha
    out = np.roll(out, wrap // 2, axis=0)
    return _apply_seam_safety(out)


def main() -> None:
    rng = np.random.default_rng(20261212)
    print("Synthesizing mus_boss2_eclipse_intro_01.ogg...")
    _save_mastered_ogg(build_intro(rng), OUT_DIR / "mus_boss2_eclipse_intro_01.ogg", target_lufs=-18.5, max_dbtp=-1.5)

    print("Synthesizing mus_boss2_eclipse_loop_01.ogg...")
    _save_mastered_ogg(build_main_loop(rng), OUT_DIR / "mus_boss2_eclipse_loop_01.ogg", target_lufs=-16.5, max_dbtp=-1.8)

    print("Synthesizing mus_boss2_overdrive_stem_01.ogg...")
    _save_mastered_ogg(build_overdrive_stem(rng), OUT_DIR / "mus_boss2_overdrive_stem_01.ogg", target_lufs=-20.5, max_dbtp=-3.0)

    print("Synthesizing amb_boss2_eclipse_storm_01.ogg...")
    _save_mastered_ogg(build_storm_ambience(rng), OUT_DIR / "amb_boss2_eclipse_storm_01.ogg", target_lufs=-22.5, max_dbtp=-3.0)

    print("Done generating 4 Phase 2 OGG assets.")


if __name__ == "__main__":
    main()
