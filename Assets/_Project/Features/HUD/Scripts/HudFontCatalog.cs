using UnityEngine;

namespace DeadCells.HUD
{
    /// <summary>
    /// Curated Vietnamese-capable OFL HUD font and shared Gothic 9-slice UI frame catalog loaded from Resources.
    /// Populated by the asset importer from Assets/_Project/Art/Fonts/ and VaultA_UiFrame9Slice.png
    /// matching design/art/style-bible.yaml.
    /// </summary>
    [CreateAssetMenu(fileName = "HudFontCatalog", menuName = "DeadCells/HUD/Font Catalog")]
    public sealed class HudFontCatalog : ScriptableObject
    {
        public const string ResourcePath = "HudFontCatalog";

        private const int FallbackFrameSize = 48;
        private const float FallbackFramePpu = 24f;
        private static readonly Vector4 FallbackFrameBorder = new Vector4(14f, 14f, 14f, 14f);

        private static Sprite s_proceduralUiFrame9Slice;
        private static Texture2D s_proceduralUiFrameTexture;

        [SerializeField] private Font _displayFont;
        [SerializeField] private Font _bodyFont;
        [SerializeField] private Font _monoFont;
        [SerializeField] private Sprite _uiFrame9Slice;

        public Font DisplayFont => _displayFont;
        public Font BodyFont => _bodyFont;
        public Font MonoFont => _monoFont;
        public Sprite UiFrame9Slice => _uiFrame9Slice;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetStaticCache()
        {
            if (s_proceduralUiFrame9Slice != null)
            {
                if (Application.isPlaying)
                    Destroy(s_proceduralUiFrame9Slice);
                else
                    DestroyImmediate(s_proceduralUiFrame9Slice);
                s_proceduralUiFrame9Slice = null;
            }

            if (s_proceduralUiFrameTexture != null)
            {
                if (Application.isPlaying)
                    Destroy(s_proceduralUiFrameTexture);
                else
                    DestroyImmediate(s_proceduralUiFrameTexture);
                s_proceduralUiFrameTexture = null;
            }
        }

        public static Font LoadDisplayFont()
        {
            HudFontCatalog catalog = Resources.Load<HudFontCatalog>(ResourcePath);
            return catalog != null ? catalog._displayFont : null;
        }

        public static Font LoadBodyFont()
        {
            HudFontCatalog catalog = Resources.Load<HudFontCatalog>(ResourcePath);
            return catalog != null ? catalog._bodyFont : null;
        }

        public static Font LoadMonoFont()
        {
            HudFontCatalog catalog = Resources.Load<HudFontCatalog>(ResourcePath);
            return catalog != null ? catalog._monoFont : null;
        }

        public static Sprite LoadUiFrame9Slice()
        {
            HudFontCatalog catalog = Resources.Load<HudFontCatalog>(ResourcePath);
            if (catalog != null && catalog._uiFrame9Slice != null)
                return catalog._uiFrame9Slice;

            return GetOrCreateProceduralUiFrame9Slice();
        }

        private static Sprite GetOrCreateProceduralUiFrame9Slice()
        {
            if (s_proceduralUiFrame9Slice != null && s_proceduralUiFrameTexture != null)
                return s_proceduralUiFrame9Slice;

            var texture = new Texture2D(FallbackFrameSize, FallbackFrameSize, TextureFormat.RGBA32, false)
            {
                name = "Procedural_VaultA_UiFrame9Slice_Tex",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            Color32 transparent = new Color32(0, 0, 0, 0);
            Color32 outerOutline = new Color32(8, 6, 10, 255);
            Color32 obsidianCore = new Color32(13, 10, 14, 248);
            Color32 obsidianGrain = new Color32(18, 14, 21, 248);
            Color32 ironChannel = new Color32(36, 30, 38, 255);
            Color32 ironBevel = new Color32(62, 54, 68, 255);
            Color32 goldLight = new Color32(236, 190, 86, 255);
            Color32 goldMid = new Color32(176, 138, 64, 255);
            Color32 goldShadow = new Color32(118, 88, 38, 255);
            Color32 rubyCore = new Color32(150, 16, 26, 255);
            Color32 rubyGlint = new Color32(222, 40, 44, 255);

            var pixels = new Color32[FallbackFrameSize * FallbackFrameSize];
            int maxIndex = FallbackFrameSize - 1;

            for (int y = 0; y < FallbackFrameSize; y++)
            {
                for (int x = 0; x < FallbackFrameSize; x++)
                {
                    int dx = x < FallbackFrameSize - 1 - x ? x : FallbackFrameSize - 1 - x;
                    int dy = y < FallbackFrameSize - 1 - y ? y : FallbackFrameSize - 1 - y;
                    int edgeDist = dx < dy ? dx : dy;
                    bool isTopOrLeft = y >= maxIndex - 2 || x <= 2;

                    Color32 color;
                    if (dx == 0 && dy == 0)
                    {
                        color = transparent;
                    }
                    else if (edgeDist == 0)
                    {
                        color = outerOutline;
                    }
                    else if (edgeDist == 1)
                    {
                        color = isTopOrLeft ? goldLight : goldShadow;
                    }
                    else if (edgeDist == 2)
                    {
                        color = goldMid;
                    }
                    else if (edgeDist == 3)
                    {
                        color = outerOutline;
                    }
                    else if (edgeDist == 4)
                    {
                        color = isTopOrLeft ? ironBevel : ironChannel;
                    }
                    else if (edgeDist == 5)
                    {
                        color = ironChannel;
                    }
                    else if (edgeDist == 6)
                    {
                        bool bead = ((x + y) & 1) == 0;
                        color = bead ? goldMid : goldShadow;
                    }
                    else if (edgeDist == 7)
                    {
                        color = outerOutline;
                    }
                    else
                    {
                        bool subtleDot = (x % 4 == 0) && (y % 4 == 0);
                        color = subtleDot ? obsidianGrain : obsidianCore;
                    }

                    // Corner diamond ornaments with tarnished gold border and ruby core inside the 14px 9-slice corners.
                    int cornerDist = Mathf.Abs(dx - 6) + Mathf.Abs(dy - 6);
                    if (cornerDist == 3)
                        color = outerOutline;
                    else if (cornerDist == 2)
                        color = (dx + dy <= 12) ? goldLight : goldMid;
                    else if (cornerDist == 1)
                        color = rubyCore;
                    else if (cornerDist == 0)
                        color = rubyGlint;

                    pixels[y * FallbackFrameSize + x] = color;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            Sprite sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, FallbackFrameSize, FallbackFrameSize),
                new Vector2(0.5f, 0.5f),
                FallbackFramePpu,
                0u,
                SpriteMeshType.FullRect,
                FallbackFrameBorder);
            sprite.name = "Procedural_VaultA_UiFrame9Slice";
            sprite.hideFlags = HideFlags.HideAndDontSave;

            s_proceduralUiFrameTexture = texture;
            s_proceduralUiFrame9Slice = sprite;
            return s_proceduralUiFrame9Slice;
        }

#if UNITY_EDITOR
        public void ConfigureFonts(Font displayFont, Font bodyFont, Font monoFont)
        {
            _displayFont = displayFont;
            _bodyFont = bodyFont;
            _monoFont = monoFont;
        }

        public void ConfigureUiFrame9Slice(Sprite frameSprite) => _uiFrame9Slice = frameSprite;
#endif
    }
}
