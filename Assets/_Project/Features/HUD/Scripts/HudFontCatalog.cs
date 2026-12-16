using UnityEngine;

namespace DeadCells.HUD
{
    /// <summary>
    /// Curated Vietnamese-capable OFL HUD font catalog loaded from Resources across all stages and WebGL builds.
    /// Populated by the asset importer from Assets/_Project/Art/Fonts/ matching design/art/style-bible.yaml.
    /// </summary>
    [CreateAssetMenu(fileName = "HudFontCatalog", menuName = "DeadCells/HUD/Font Catalog")]
    public sealed class HudFontCatalog : ScriptableObject
    {
        public const string ResourcePath = "HudFontCatalog";

        [SerializeField] private Font _displayFont;
        [SerializeField] private Font _bodyFont;
        [SerializeField] private Font _monoFont;

        public Font DisplayFont => _displayFont;
        public Font BodyFont => _bodyFont;
        public Font MonoFont => _monoFont;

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

#if UNITY_EDITOR
        public void ConfigureFonts(Font displayFont, Font bodyFont, Font monoFont)
        {
            _displayFont = displayFont;
            _bodyFont = bodyFont;
            _monoFont = monoFont;
        }
#endif
    }
}
