using System.Collections.Generic;
using UnityEngine;

namespace DeadCells.VFX
{
    // Builds a blue version of a red effect at runtime so baked blood sprites match blue enemy blood without
    // redrawing the art. Readable procedural textures are remapped directly on the CPU; non-readable baked
    // sprites share their source frames and render through the GPU DeadCells/VfxBlueRamp2D shader material
    // with zero GPU readback and zero texture duplication.
    public static class VfxRecolor
    {
        private const string BlueRampShaderName = "DeadCells/VfxBlueRamp2D";

        private static readonly int BlueDarkId = Shader.PropertyToID("_BlueDark");
        private static readonly int BlueMidId = Shader.PropertyToID("_BlueMid");
        private static readonly int BlueLightId = Shader.PropertyToID("_BlueLight");
        private static readonly int HdrScaleId = Shader.PropertyToID("_HdrScale");

        // Saturated cobalt-cyan blood ramp calibrated for Linear HDR + ACES (deep navy backing, rich cobalt body, cyan highlight tips).
        private static readonly Color BlueDark = new Color(0.015f, 0.06f, 0.28f);
        private static readonly Color BlueMid = new Color(0.05f, 0.30f, 0.88f);
        private static readonly Color BlueLight = new Color(0.20f, 0.78f, 1.0f);

        private static readonly Dictionary<VfxDefinition, VfxDefinition> Cache = new Dictionary<VfxDefinition, VfxDefinition>();
        private static readonly List<Object> OwnedObjects = new List<Object>();

        private static Shader s_blueRampShader;
        private static bool s_blueRampShaderSearched;
        private static Material s_blueRampMaterial;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => ClearCacheAndDestroy();

        public static void ClearCacheAndDestroy()
        {
            for (int i = OwnedObjects.Count - 1; i >= 0; i--)
                DestroyObject(OwnedObjects[i]);
            OwnedObjects.Clear();

            DestroyObject(s_blueRampMaterial);
            s_blueRampMaterial = null;
            s_blueRampShader = null;
            s_blueRampShaderSearched = false;

            Cache.Clear();
        }

        private static void DestroyObject(Object obj)
        {
            if (obj == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(obj);
            else
                Object.DestroyImmediate(obj);
        }

        /// <summary>The blue version of a red definition. Returns the source itself if it has no frames.</summary>
        public static VfxDefinition Blue(VfxDefinition source)
        {
            if (source == null || source.Frames == null || source.Frames.Length == 0)
                return source;
            if (Cache.TryGetValue(source, out VfxDefinition cached) && cached != null)
                return cached;

            VfxDefinition blue = HasReadableCpuFrames(source.Frames)
                ? BuildCpuRecoloredDefinition(source)
                : BuildShaderRecoloredDefinition(source);

            OwnedObjects.Add(blue);
            Cache[source] = blue;
            return blue;
        }

        private static bool HasReadableCpuFrames(Sprite[] frames)
        {
            bool foundAny = false;
            for (int i = 0; i < frames.Length; i++)
            {
                Sprite frame = frames[i];
                if (frame == null)
                    continue;
                foundAny = true;
                if (!(frame.texture is Texture2D src2D) || !src2D.isReadable)
                    return false;
            }
            return foundAny;
        }

        private static VfxDefinition BuildCpuRecoloredDefinition(VfxDefinition source)
        {
            var frames = new Sprite[source.Frames.Length];
            for (int i = 0; i < frames.Length; i++)
                frames[i] = RecolorReadableFrame(source.Frames[i]);

            VfxDefinition blue = VfxDefinition.Create(
                source.name + "_Blue",
                frames,
                source.Fps,
                source.Scale,
                source.SortingOrder,
                source.PrewarmCount);
            blue.WithTint(source.Tint);
            if (source.Unlit)
                blue.AsUnlit();
            if (source.MaterialOverride != null)
                blue.WithMaterialOverride(source.MaterialOverride);
            return blue;
        }

        private static VfxDefinition BuildShaderRecoloredDefinition(VfxDefinition source)
        {
            VfxDefinition blue = VfxDefinition.Create(
                source.name + "_Blue",
                source.Frames,
                source.Fps,
                source.Scale,
                source.SortingOrder,
                source.PrewarmCount);

            Material blueRampMaterial = GetOrCreateBlueRampMaterial();
            if (blueRampMaterial != null)
            {
                blue.WithMaterialOverride(blueRampMaterial).WithTint(source.Tint);
                if (source.Unlit)
                    blue.AsUnlit();
            }
            else
            {
                blue.AsUnlit()
                    .WithMaterialOverride(RuntimeSprites.UnlitMaterial)
                    .WithTint(BlueMid * source.Tint);
            }

            return blue;
        }

        private static Material GetOrCreateBlueRampMaterial()
        {
            if (s_blueRampMaterial != null)
                return s_blueRampMaterial;

            if (!s_blueRampShaderSearched)
            {
                s_blueRampShaderSearched = true;
                s_blueRampShader = Shader.Find(BlueRampShaderName);
            }

            if (s_blueRampShader == null)
                return null;

            s_blueRampMaterial = new Material(s_blueRampShader)
            {
                name = "VfxBlueRamp2D_Runtime",
                hideFlags = HideFlags.HideAndDontSave,
            };
            s_blueRampMaterial.SetColor(BlueDarkId, BlueDark);
            s_blueRampMaterial.SetColor(BlueMidId, BlueMid);
            s_blueRampMaterial.SetColor(BlueLightId, BlueLight);
            s_blueRampMaterial.SetFloat(HdrScaleId, 1f);
            return s_blueRampMaterial;
        }

        private static Sprite RecolorReadableFrame(Sprite frame)
        {
            if (frame == null || !(frame.texture is Texture2D src2D) || !src2D.isReadable)
                return null;

            Rect rect = frame.rect;
            int srcWidth = src2D.width;
            int srcHeight = src2D.height;
            int startX = Mathf.Clamp(Mathf.RoundToInt(rect.x), 0, Mathf.Max(0, srcWidth - 1));
            int startY = Mathf.Clamp(Mathf.RoundToInt(rect.y), 0, Mathf.Max(0, srcHeight - 1));
            int width = Mathf.Clamp(Mathf.RoundToInt(rect.width), 1, Mathf.Max(1, srcWidth - startX));
            int height = Mathf.Clamp(Mathf.RoundToInt(rect.height), 1, Mathf.Max(1, srcHeight - startY));

            Color32[] srcPixels = src2D.GetPixels32();
            Color32[] data = new Color32[width * height];
            bool srcIsLinear = !src2D.isDataSRGB;

            for (int y = 0; y < height; y++)
            {
                int srcRowOffset = (startY + y) * srcWidth + startX;
                int dstRowOffset = y * width;
                for (int x = 0; x < width; x++)
                {
                    Color32 c = srcPixels[srcRowOffset + x];
                    float peak = Mathf.Max(c.r, Mathf.Max(c.g, c.b)) / 255f;
                    float linearPeak = srcIsLinear ? peak : Mathf.GammaToLinearSpace(peak);
                    float v = linearPeak > 1e-4f ? Mathf.Clamp01(Mathf.Pow(linearPeak, 0.72f)) : 0f;
                    Color ramp;
                    if (v < 0.76f)
                    {
                        ramp = Color.Lerp(BlueDark, BlueMid, v / 0.76f);
                    }
                    else
                    {
                        float highT = (v - 0.76f) / 0.24f;
                        ramp = Color.Lerp(BlueMid, BlueLight, highT * highT);
                    }
                    data[dstRowOffset + x] = new Color32(
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(ramp.r) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(ramp.g) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(ramp.b) * 255f),
                        c.a);
                }
            }

            var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            pixels.SetPixels32(data);
            pixels.Apply(false, true);

            float pivotX = rect.width > 0f ? frame.pivot.x / rect.width : 0.5f;
            float pivotY = rect.height > 0f ? frame.pivot.y / rect.height : 0.5f;
            Sprite recolored = Sprite.Create(
                pixels,
                new Rect(0f, 0f, width, height),
                new Vector2(pivotX, pivotY),
                frame.pixelsPerUnit);
            recolored.hideFlags = HideFlags.HideAndDontSave;

            OwnedObjects.Add(pixels);
            OwnedObjects.Add(recolored);
            return recolored;
        }
    }
}
