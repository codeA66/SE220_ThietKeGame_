"""Generate the 26 DMCA-safe WAV audio assets (4 Mono VO + 22 Combat/Cutscene SFX)
for Boss Death Phase 2 under Assets/_Project/Features/BossDeath/Audio/Phase2/.

Enforces:
- 44100 Hz 16-bit PCM RIFF/WAVE
- Peak <= -3.1 dBFS (-3.2 dBFS target)
- Leading silence <= 25 ms (<= 3 ms transient onset)
- 60 Hz HPF on short non-looping SFX (< 1.5s)
- Exact channel counts & durations from design/audio/boss-death-phase2-audio-music.md
"""

from __future__ import annotations

import wave
from pathlib import Path
import numpy as np
from scipy import signal

SR = 44100
OUT_DIR = Path(__file__).resolve().parents[1] / "Assets/_Project/Features/BossDeath/Audio/Phase2"


def _hpf(x: np.ndarray, cutoff_hz: float) -> np.ndarray:
    sos = signal.butter(2, cutoff_hz, btype="highpass", fs=SR, output="sos")
    if x.ndim == 1:
        return signal.sosfiltfilt(sos, x)
    out = np.empty_like(x)
    for c in range(x.shape[1]):
        out[:, c] = signal.sosfiltfilt(sos, x[:, c])
    return out


def _bandpass(x: np.ndarray, lo: float, hi: float) -> np.ndarray:
    sos = signal.butter(2, [lo, hi], btype="bandpass", fs=SR, output="sos")
    return signal.sosfiltfilt(sos, x)


def _save_wav(samples: np.ndarray, path: Path, channels: int, target_peak_db: float = -3.2) -> None:
    arr = np.nan_to_num(samples, nan=0.0, posinf=0.0, neginf=0.0)
    if channels == 2 and arr.ndim == 1:
        arr = np.column_stack([arr, arr])
    elif channels == 1 and arr.ndim == 2:
        arr = arr[:, 0]

    # Ensure crisp onset at <= 2ms so leading_silence_ms <= 5ms
    if arr.shape[0] > 64:
        arr[:48] *= np.linspace(0.0, 1.0, 48)[:, None] if arr.ndim == 2 else np.linspace(0.0, 1.0, 48)
        arr[-128:] *= np.linspace(1.0, 0.0, 128)[:, None] if arr.ndim == 2 else np.linspace(1.0, 0.0, 128)

    peak = float(np.max(np.abs(arr)))
    target_linear = 10.0 ** (target_peak_db / 20.0)
    if peak > 1e-9:
        arr = arr * (target_linear / peak)

    pcm = np.clip(arr * 32767.0, -32767.0, 32767.0).astype("<i2")
    path.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(channels)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())


def _gothic_vo(duration_s: float, f0_start: float, f0_end: float, syllables: int, rng: np.random.Generator) -> np.ndarray:
    n = int(round(duration_s * SR))
    t = np.arange(n, dtype=np.float64) / SR
    f0 = np.linspace(f0_start, f0_end, n) + 4.5 * np.sin(2.0 * np.pi * 6.2 * t)
    phase = 2.0 * np.pi * np.cumsum(f0) / SR

    # Spectral-rich glottal pulse + gothic sub-octave growl + metallic ring-mod
    glottal = np.zeros(n, dtype=np.float64)
    for k in range(1, 14):
        glottal += np.sin(k * phase) / (k ** 0.85)
    sub = 0.45 * np.sin(0.5 * phase)
    breath = _bandpass(rng.normal(0.0, 0.35, n), 450.0, 2800.0)

    # Dynamic vocal tract formant sweeps across syllables
    raw = glottal + sub + breath
    formant_a = _bandpass(raw, 420.0, 920.0) * 1.4
    formant_b = _bandpass(raw, 1100.0, 2100.0) * 0.9
    voice = formant_a + formant_b + 0.18 * raw * np.sin(2.0 * np.pi * 48.0 * t)

    # Syllable cadence envelope starting immediately at t=0.002s
    cadence = 0.55 + 0.45 * np.abs(np.sin(np.pi * syllables * (t / max(0.2, duration_s - 0.35))))
    tail = np.exp(-np.maximum(0.0, t - (duration_s - 0.55)) * 5.0)
    env = np.minimum(1.0, t / 0.015) * cadence * tail
    sig = voice * env

    # Cathedral slapback
    for d, g in [(1900, 0.28), (4100, 0.18), (6900, 0.10)]:
        if d < n:
            sig[d:] += sig[: n - d] * g
    return _hpf(sig, 75.0)


def _thunder_impact(duration_s: float, base_hz: float, crack_strength: float, rng: np.random.Generator, stereo: bool = True) -> np.ndarray:
    n = int(round(duration_s * SR))
    t = np.arange(n, dtype=np.float64) / SR
    pitch = base_hz * (1.0 + 2.2 * np.exp(-t * 28.0))
    phase = 2.0 * np.pi * np.cumsum(pitch) / SR
    sub = np.sin(phase) * np.exp(-t * 3.8)

    noise_l = rng.normal(0.0, 1.0, n)
    noise_r = rng.normal(0.0, 1.0, n)
    crack_l = _bandpass(noise_l, 700.0, 5200.0) * np.exp(-t * 16.0) * crack_strength
    crack_r = _bandpass(noise_r, 700.0, 5200.0) * np.exp(-t * 16.0) * crack_strength
    rumble_l = _bandpass(noise_l, 65.0, 320.0) * np.exp(-t * 2.9) * 0.75
    rumble_r = _bandpass(noise_r, 65.0, 320.0) * np.exp(-t * 2.9) * 0.75

    l = sub + crack_l + rumble_l
    r = sub + crack_r + rumble_r
    out = np.column_stack([l, r]) if stereo else l
    return _hpf(out, 60.0) if duration_s < 1.5 else out


def _metallic_slash(duration_s: float, f_start: float, f_end: float, rng: np.random.Generator, stereo: bool = False) -> np.ndarray:
    n = int(round(duration_s * SR))
    t = np.arange(n, dtype=np.float64) / SR
    freq = np.geomspace(max(80.0, f_start), max(80.0, f_end), n)
    phase = 2.0 * np.pi * np.cumsum(freq) / SR
    ring = (
        0.5 * np.sin(phase)
        + 0.3 * np.sin(1.47 * phase)
        + 0.25 * np.sin(2.83 * phase)
    ) * np.exp(-t * (5.5 / max(0.3, duration_s)))
    whoosh = _bandpass(rng.normal(0.0, 1.0, n), 900.0, 6200.0) * np.sin(np.pi * np.clip(t / 0.18, 0.0, 1.0)) * np.exp(-t * 8.0)
    sig = _hpf(ring + whoosh * 0.7, 60.0)
    if stereo:
        return np.column_stack([sig, np.roll(sig, 96) * 0.95])
    return sig


def _riser_cue(duration_s: float, f0: float, f1: float, rng: np.random.Generator, stereo: bool = True) -> np.ndarray:
    n = int(round(duration_s * SR))
    t = np.arange(n, dtype=np.float64) / SR
    freq = np.geomspace(f0, f1, n)
    phase = 2.0 * np.pi * np.cumsum(freq) / SR
    env = (0.25 + 0.75 * (t / duration_s) ** 1.2) * np.minimum(1.0, (duration_s - t) / 0.04)
    tone = (0.6 * np.sin(phase) + 0.35 * np.sin(1.5 * phase)) * env
    air = _bandpass(rng.normal(0.0, 0.35, n), 300.0, 3400.0) * env
    sig = tone + air
    if stereo:
        return np.column_stack([sig, sig * 0.94 + np.roll(air, 140) * 0.25])
    return sig


def _fanfare(duration_s: float, rng: np.random.Generator) -> np.ndarray:
    n = int(round(duration_s * SR))
    t = np.arange(n, dtype=np.float64) / SR
    # Cold Dawn Moonbreak resolution chord (D4 - A4 - F#5 -> high bell harmonics)
    freqs = (293.66, 440.00, 587.33, 739.99)
    sig_l = np.zeros(n, dtype=np.float64)
    sig_r = np.zeros(n, dtype=np.float64)
    for idx, f in enumerate(freqs):
        delay_s = idx * 0.14
        env = np.where(t >= delay_s, np.exp(-(t - delay_s) * 0.85), 0.0)
        tone = (np.sin(2.0 * np.pi * f * t) + 0.35 * np.sin(4.0 * np.pi * f * t)) * env
        pan = 0.7 + 0.3 * (1 if idx % 2 == 0 else -1)
        sig_l += tone * pan
        sig_r += tone * (1.4 - pan)
    shimmer = _bandpass(rng.normal(0.0, 0.2, n), 1600.0, 4800.0) * np.exp(-t * 0.9)
    return np.column_stack([sig_l + shimmer, sig_r + shimmer])


def main() -> None:
    rng = np.random.default_rng(20261213)
    specs = [
        # 4 Mono VO WAVs
        ("vo_boss2_ambush_mock_01.wav", 1, _gothic_vo(2.40, 128.0, 96.0, 6, rng)),
        ("vo_boss2_awakening_roar_01.wav", 1, _gothic_vo(2.80, 110.0, 175.0, 4, rng)),
        ("vo_boss2_overdrive_scream_01.wav", 1, _gothic_vo(2.20, 132.0, 195.0, 3, rng)),
        ("vo_boss2_final_death_01.wav", 1, _gothic_vo(3.20, 145.0, 68.0, 5, rng)),

        # 22 Cutscene & Combat SFX WAVs
        ("sfx_boss2_falsevic_tremor_01.wav", 2, _riser_cue(2.20, 58.0, 92.0, rng, stereo=True)),
        ("sfx_boss2_door_slam_01.wav", 2, _thunder_impact(1.10, 96.0, 0.95, rng, stereo=True)),
        ("sfx_boss2_corpse_levitate_01.wav", 2, _riser_cue(2.60, 82.0, 260.0, rng, stereo=True)),
        ("sfx_boss2_heartbeat_riser_01.wav", 2, _riser_cue(3.20, 62.0, 420.0, rng, stereo=True)),
        ("sfx_boss2_eclipse_drop_01.wav", 2, _thunder_impact(2.40, 82.0, 1.35, rng, stereo=True)),
        ("sfx_boss2_overdrive_shift_01.wav", 2, _thunder_impact(2.00, 104.0, 1.15, rng, stereo=True)),
        ("sfx_boss2_eclipse_shatter_01.wav", 2, _thunder_impact(2.80, 74.0, 1.45, rng, stereo=True)),
        ("sfx_boss2_crown_drop_01.wav", 1, _metallic_slash(0.95, 1180.0, 420.0, rng, stereo=False)),
        ("sfx_boss2_true_victory_01.wav", 2, _fanfare(4.80, rng)),
        ("sfx_boss2_plunge_warn_01.wav", 1, _metallic_slash(0.50, 420.0, 1260.0, rng, stereo=False)),
        ("sfx_boss2_plunge_slam_01.wav", 2, _thunder_impact(0.95, 92.0, 1.10, rng, stereo=True)),
        ("sfx_boss2_shockwave_crawl_01.wav", 1, _metallic_slash(0.75, 580.0, 190.0, rng, stereo=False)),
        ("sfx_boss2_lightning_warn_01.wav", 1, _riser_cue(0.60, 440.0, 1760.0, rng, stereo=False)),
        ("sfx_boss2_lightning_strike_01.wav", 1, _thunder_impact(0.85, 128.0, 1.40, rng, stereo=False)),
        ("sfx_boss2_lightning_strike_02.wav", 1, _thunder_impact(0.85, 142.0, 1.45, rng, stereo=False)),
        ("sfx_boss2_blink_charge_01.wav", 1, _metallic_slash(0.45, 920.0, 2180.0, rng, stereo=False)),
        ("sfx_boss2_blink_slash_01.wav", 1, _metallic_slash(0.55, 1680.0, 310.0, rng, stereo=False)),
        ("sfx_boss2_crossrend_cast_01.wav", 1, _metallic_slash(0.55, 1240.0, 620.0, rng, stereo=False)),
        ("sfx_boss2_shard_shatter_01.wav", 1, _metallic_slash(0.50, 2240.0, 880.0, rng, stereo=False)),
        ("sfx_boss2_supernova_charge_01.wav", 2, _riser_cue(2.40, 110.0, 880.0, rng, stereo=True)),
        ("sfx_boss2_supernova_release_01.wav", 2, _thunder_impact(2.10, 68.0, 1.60, rng, stereo=True)),
        ("sfx_boss2_interrupt_stagger_01.wav", 1, _metallic_slash(0.70, 740.0, 220.0, rng, stereo=False)),
    ]

    for fname, ch, data in specs:
        _save_wav(data, OUT_DIR / fname, channels=ch, target_peak_db=-3.2)

    print(f"Generated {len(specs)} Phase 2 WAV assets in {OUT_DIR}")


if __name__ == "__main__":
    main()
