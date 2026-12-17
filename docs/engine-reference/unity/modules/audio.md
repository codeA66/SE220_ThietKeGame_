# Unity 6.3 LTS — Audio Module Reference

**Last verified:** 2026-12-05 | **Engine:** Unity 6.3 LTS (`6000.3`)

## Bus Hierarchy, AudioRandomContainer & Middleware
- **Typed `AudioMixerGroup` Routing**: Route every `AudioSource` (or FMOD/Wwise bank event) through `Master <- Music | SFX_Gameplay | SFX_UI | VO | Ambience`. Expose `Volume` parameters and convert linear UI sliders (`0..1`) logarithmically (`Mathf.Log10(Mathf.Clamp(v, 0.0001f, 1f)) * 20f`) so `0.5` feels half-loud rather than silent.
- **`AudioRandomContainer` (Unity 6 Built-In)**: Author clip variations, pitch/volume jitter, automatic repeat-avoidance (`Shuffle`), and trigger intervals directly as `AudioResource` assets — assignable straight to `AudioSource.resource` without bespoke random-picker scripts.
- **Voice Pooling & Stealing**: Maintain a fixed pool of `AudioSource` components (`16–32` voices); enforce per-event polyphony caps (`<= 4` simultaneous instances) and `>= 40ms` cooldowns so multi-hit AoEs never blow out the `Master` bus or starve VO/telegraphs.

## Current API Patterns

### Sample-Accurate Scheduling & Logarithmic Mixer Control
```csharp
public sealed class AudioBusController : MonoBehaviour
{
    [SerializeField] private AudioMixer masterMixer;
    [SerializeField] private AudioSource beatSourceA;
    [SerializeField] private AudioSource beatSourceB;

    public void SetBusLinearVolume(string exposedParam, float linear01)
    {
        float db = Mathf.Log10(Mathf.Clamp(linear01, 0.0001f, 1f)) * 20f;
        masterMixer.SetFloat(exposedParam, db);
    }

    // Rhythm / seamless loop stitching strictly on DSP hardware clock
    public double ScheduleLoopPair(AudioClip clip, double leadSeconds = 0.1)
    {
        double startDsp = AudioSettings.dspTime + leadSeconds;
        double clipLen = (double)clip.samples / clip.frequency;
        beatSourceA.clip = clip;
        beatSourceB.clip = clip;
        beatSourceA.PlayScheduled(startDsp);
        beatSourceB.PlayScheduled(startDsp + clipLen);
        return startDsp;
    }
}
```
- **Rhythm & Beat-Sync**: Drive beat checks from `AudioSettings.dspTime - songStartDsp` — NEVER accumulate `Time.deltaTime` (audio hardware clock drifts from frame clock within seconds).

## Import Load Types & Budgets
| Asset Class | Load Type | Compression Format | Target Spec |
|---|---|---|---|
| Combat / UI SFX (`< 2s`, high frequency) | `Decompress On Load` (short `< 0.5s`) or `Compressed In Memory` | `PCM` (tiny transients) / `ADPCM` (fast decode, zero seek lag) | Mono (spatialized) or Stereo (UI), `48 kHz`, `-1.0 dBTP` |
| Medium SFX / VO (`2–10s`) | `Compressed In Memory` | `Vorbis` (`Quality 70%`) | Mono VO, `48 kHz`, `-16 LUFS` |
| Music / Long Ambience (`> 10s`) | `Streaming` (`Preload Audio Data = false` if loaded via Addressables) | `Vorbis` (`Quality 70–85%`) | Stereo, `-14` to `-16 LUFS`, seamless loop points |
| Real Voices (`ProjectSettings/AudioManager`) | `32` (`64` desktop max), Virtual `128–256` | Set `AudioSource.priority` (`0` = VO/boss telegraph, `200` = ambient clutter) | Prevents ambient wind from stealing parry SFX |

## Common Mistakes & Gotchas
- Calling `AudioSource.PlayClipAtPoint()` in combat loops (allocates a new `GameObject` + `AudioSource` per hit, bypasses `AudioMixerGroup`, ignores spatial blend & pooling).
- Setting `Load In Background = false` on large `Decompress On Load` clips — stalls main thread during scene transitions.
- Calling `AudioMixer.SetFloat()` inside `Awake()` (Unity ignores mixer parameter mutations before `Start()` completes!).
- Leaving `Spatial Blend = 0` (2D) on world enemy sounds or forgetting Doppler Level `= 0` on non-vehicle SFX (causes eerie pitch warble on fast camera pans).

**Sources:** https://docs.unity3d.com/6000.0/Documentation/Manual/Audio.html
