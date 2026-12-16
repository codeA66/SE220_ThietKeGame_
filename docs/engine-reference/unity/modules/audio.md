# Unity 6.3 LTS — Audio Module Reference

**Last verified:** 2026-12-05

## AudioMixer, Pooling & DSP Time
- Route every `AudioSource` (or FMOD/Wwise event) through typed `AudioMixerGroup`s (`Master <- Music | SFX_Gameplay | SFX_UI | VO | Ambience`) using logarithmic `Mathf.Log10(Mathf.Clamp(linear, 0.0001f, 1f)) * 20f` dB sliders.
- Load settings: **Compressed in Memory** (`Vorbis`/`ADPCM`) for frequent `< 2s` combat SFX; **Streaming** from disk for music and long ambience (`> 10s`).
- For rhythm/beat-synced mechanics, schedule clips via `AudioSource.PlayScheduled(AudioSettings.dspTime + leadTime)` and track master beat position strictly from `AudioSettings.dspTime`.

**Sources:** https://docs.unity3d.com/6000.0/Documentation/Manual/Audio.html
