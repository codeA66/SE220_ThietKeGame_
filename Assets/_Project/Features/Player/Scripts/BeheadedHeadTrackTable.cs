using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using System.IO;
#endif

namespace DeadCells.Player
{
    /// <summary>
    /// Per-frame Dead Cells Beheaded headBone sample in Unity local units relative to the
    /// active sprite renderer pivot (for a right-facing sprite; mirror X when flipped).
    /// </summary>
    public readonly struct HeadTrackSample
    {
        public readonly Vector2 LocalOffset;
        public readonly bool BehindBody;

        public HeadTrackSample(Vector2 localOffset, bool behindBody)
        {
            LocalOffset = localOffset;
            BehindBody = behindBody;
        }
    }

    /// <summary>
    /// Zero-allocation runtime lookup table for Dead Cells Beheaded per-frame headBone positions
    /// extracted from <c>atlas/beheaded_tracks.json</c> + <c>atlas/beheaded.atlas</c> + <c>data.cdb</c>.
    /// </summary>
    public static class BeheadedHeadTrackTable
    {
        private const string ResourcePath = "BeheadedHeadTracks";
        private const string EditorFallbackResourcePath = "Assets/_Project/Art/VFX/DeadCellsExtracted/Resources/BeheadedHeadTracks.json";
        private const string EditorFallbackDataPath = "Assets/_Project/Features/Player/Data/BeheadedHeadTracks.json";
        private const float DefaultPpu = 32f;
        private const float DefaultHeadCenterLiftPx = 3f;

#pragma warning disable 0649
        [Serializable]
        private sealed class TrackFileData
        {
            public int version;
            public float ppu;
            public float headCenterLiftPx;
            public TrackEntry[] frames;
            public TrackEntry[] prefixes;
        }

        [Serializable]
        private struct TrackEntry
        {
            public string k;
            public float x;
            public float y;
            public int b;
        }
#pragma warning restore 0649

        private static Dictionary<string, HeadTrackSample> s_frames;
        private static Dictionary<string, HeadTrackSample> s_prefixes;
        private static float s_headCenterLiftUnits = DefaultHeadCenterLiftPx / DefaultPpu;
        private static bool s_initialized;

        public static float HeadCenterLiftUnits
        {
            get
            {
                EnsureLoaded();
                return s_headCenterLiftUnits;
            }
        }

        public static int FrameCount
        {
            get
            {
                EnsureLoaded();
                return s_frames != null ? s_frames.Count : 0;
            }
        }

        public static int PrefixCount
        {
            get
            {
                EnsureLoaded();
                return s_prefixes != null ? s_prefixes.Count : 0;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_frames = null;
            s_prefixes = null;
            s_headCenterLiftUnits = DefaultHeadCenterLiftPx / DefaultPpu;
            s_initialized = false;
        }

        public static bool TryGetSample(Sprite sprite, out HeadTrackSample sample)
        {
            if (sprite == null)
            {
                sample = default;
                return false;
            }

            return TryGetSample(sprite.name, out sample);
        }

        public static bool TryGetSample(string spriteName, out HeadTrackSample sample)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(spriteName) || s_frames == null)
            {
                sample = default;
                return false;
            }

            if (s_frames.TryGetValue(spriteName, out sample))
                return true;

            if (s_prefixes == null || s_prefixes.Count == 0)
            {
                sample = default;
                return false;
            }

            int lastUnderscore = spriteName.LastIndexOf('_');
            if (lastUnderscore > 0)
            {
                string prefix = spriteName.Substring(0, lastUnderscore);
                if (s_prefixes.TryGetValue(prefix, out sample))
                    return true;
            }

            return s_prefixes.TryGetValue(spriteName, out sample);
        }

        private static void EnsureLoaded()
        {
            if (s_initialized)
                return;

            s_initialized = true;
            s_frames = new Dictionary<string, HeadTrackSample>(1280, StringComparer.Ordinal);
            s_prefixes = new Dictionary<string, HeadTrackSample>(96, StringComparer.Ordinal);
            s_headCenterLiftUnits = DefaultHeadCenterLiftPx / DefaultPpu;

            string json = LoadRawJson();
            if (string.IsNullOrEmpty(json))
                return;

            TrackFileData parsed = JsonUtility.FromJson<TrackFileData>(json);
            if (parsed == null)
                return;

            float ppu = parsed.ppu > 0f ? parsed.ppu : DefaultPpu;
            float liftPx = parsed.headCenterLiftPx > 0f ? parsed.headCenterLiftPx : DefaultHeadCenterLiftPx;
            s_headCenterLiftUnits = liftPx / ppu;

            if (parsed.frames != null)
            {
                for (int i = 0; i < parsed.frames.Length; i++)
                {
                    TrackEntry entry = parsed.frames[i];
                    if (string.IsNullOrEmpty(entry.k))
                        continue;

                    s_frames[entry.k] = new HeadTrackSample(new Vector2(entry.x, entry.y), entry.b != 0);
                }
            }

            if (parsed.prefixes != null)
            {
                for (int i = 0; i < parsed.prefixes.Length; i++)
                {
                    TrackEntry entry = parsed.prefixes[i];
                    if (string.IsNullOrEmpty(entry.k))
                        continue;

                    s_prefixes[entry.k] = new HeadTrackSample(new Vector2(entry.x, entry.y), entry.b != 0);
                }
            }
        }

        private static string LoadRawJson()
        {
            TextAsset asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset != null && !string.IsNullOrEmpty(asset.text))
                return asset.text;

#if UNITY_EDITOR
            if (File.Exists(EditorFallbackResourcePath))
                return File.ReadAllText(EditorFallbackResourcePath);
            if (File.Exists(EditorFallbackDataPath))
                return File.ReadAllText(EditorFallbackDataPath);
#endif
            return null;
        }
    }
}
