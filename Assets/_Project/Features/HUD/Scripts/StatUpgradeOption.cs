using DeadCells.Combat;
using DeadCells.Player;
using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.HUD
{
    public sealed class StatUpgradeOption : MonoBehaviour
    {
        private static readonly Color Bone = new Color32(226, 212, 184, 255);
        private static readonly string[] AllowedSerifFonts = { "Georgia", "Palatino Linotype", "Cambria" };
        private static Font s_serifFont;
        private static Font s_bodyFont;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_serifFont = null;
            s_bodyFont = null;
        }

        [SerializeField] private CombatStat _stat;
        [SerializeField] private Button _button;
        [SerializeField] private Text _preview;
        [SerializeField] private Text _hudLevel;

        private Text _currentStats;
        private bool _visualsBuilt;

        public CombatStat Stat => _stat;
        public Button Button => _button;

        public void RenderLevel(PlayerRunStats stats)
        {
            EnsureVisuals();
            if (_hudLevel != null && stats != null)
                _hudLevel.text = stats.Level(_stat).ToString();
        }

        public void RenderPreview(PlayerRunStats stats, int currentHealth, int currentMaxHealth)
        {
            if (stats == null)
                return;

            EnsureVisuals();
            int level = stats.Level(_stat);
            int nextMaxHealth = stats.PreviewMaxHealth(_stat);
            float maxHealthGain = (float)(nextMaxHealth - currentMaxHealth) / Mathf.Max(1, currentMaxHealth);
            float currentDamageGain = Mathf.Pow(1f + PlayerRunStats.DamageGainPerLevel, level - 1) - 1f;

            if (_preview != null)
            {
                _preview.text = $"<b>CẤP ĐỘ</b>     {level}  →  {level + 1}\n" +
                    $"<b>SÁT THƯƠNG HỆ</b>  +{PlayerRunStats.DamageGainPerLevel:P0}\n" +
                    $"<b>HP TỐI ĐA</b>     {currentMaxHealth}  →  {nextMaxHealth}  <color=#D8B66B>(+{maxHealthGain:P0})</color>";
            }

            if (_currentStats != null)
                _currentStats.text = $"<b>HIỆN TẠI</b>\nSát thương hệ  +{currentDamageGain:P0}\nMáu  {currentHealth} / {currentMaxHealth}";
        }

        private void EnsureVisuals()
        {
            if (_visualsBuilt || _button == null || _preview == null)
                return;
            _visualsBuilt = true;

            Color accent = AccentColor(_stat);
            if (transform is RectTransform cardRect)
                cardRect.anchoredPosition = new Vector2(cardRect.anchoredPosition.x, -31f);
            var background = _button.GetComponent<Image>();
            if (background != null)
                background.color = new Color32(18, 24, 34, 250);

            var outline = _button.GetComponent<Outline>() ?? _button.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(accent.r, accent.g, accent.b, 0.85f);
            outline.effectDistance = new Vector2(2f, -2f);

            var colors = _button.colors;
            colors.normalColor = new Color32(18, 24, 34, 255);
            colors.highlightedColor = new Color32(52, 46, 42, 255);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = new Color32(34, 28, 26, 255);
            colors.fadeDuration = 0.14f;
            _button.colors = colors;
            _button.navigation = new Navigation { mode = Navigation.Mode.Automatic };

            Transform titleTransform = transform.Find("Stat");
            if (titleTransform != null && titleTransform.TryGetComponent(out Text title))
            {
                Font displayFont = SerifFont();
                if (displayFont != null)
                    title.font = displayFont;
                title.fontSize = 28;
                title.fontStyle = FontStyle.Bold;
                title.color = accent;
                title.resizeTextForBestFit = true;
                title.resizeTextMinSize = 20;
                title.resizeTextMaxSize = 28;
                title.alignment = TextAnchor.MiddleCenter;
                Place(title.rectTransform, new Vector2(20f, 123f), new Vector2(216f, 42f));
            }

            Transform iconTransform = transform.Find("Category icon");
            if (iconTransform != null && iconTransform.TryGetComponent(out Image icon))
            {
                icon.color = accent;
                icon.preserveAspect = true;
                Place(icon.rectTransform, new Vector2(-118f, 123f), new Vector2(44f, 44f));
            }
            else
            {
                CreateFallbackIcon(accent);
            }

            if (_preview.transform is RectTransform previewRect)
            {
                previewRect.anchorMin = new Vector2(0f, 1f);
                previewRect.anchorMax = new Vector2(1f, 1f);
                previewRect.pivot = new Vector2(0.5f, 1f);
                previewRect.anchoredPosition = new Vector2(0f, -85f);
                previewRect.sizeDelta = new Vector2(-40f, 132f);
            }
            Font bodyFont = BodyFont();
            if (bodyFont != null)
                _preview.font = bodyFont;
            _preview.fontSize = 20;
            _preview.fontStyle = FontStyle.Normal;
            _preview.color = Bone;
            _preview.alignment = TextAnchor.UpperLeft;
            _preview.lineSpacing = 1.25f;
            _preview.resizeTextForBestFit = true;
            _preview.resizeTextMinSize = 15;
            _preview.resizeTextMaxSize = 20;
            _preview.horizontalOverflow = HorizontalWrapMode.Wrap;
            _preview.verticalOverflow = VerticalWrapMode.Overflow;

            CreateCurrentStatsPanel(accent);
            CreateAccentDivider(accent);
        }

        private void CreateCurrentStatsPanel(Color accent)
        {
            var panelGo = new GameObject("CurrentStatsPanel", typeof(RectTransform), typeof(Image), typeof(Outline));
            panelGo.transform.SetParent(transform, false);
            panelGo.transform.SetAsFirstSibling();
            var rect = (RectTransform)panelGo.transform;
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, 12f);
            rect.sizeDelta = new Vector2(-24f, 76f);

            var image = panelGo.GetComponent<Image>();
            image.color = new Color32(9, 13, 20, 235);
            image.raycastTarget = false;
            var outline = panelGo.GetComponent<Outline>();
            outline.effectColor = new Color(accent.r, accent.g, accent.b, 0.48f);
            outline.effectDistance = new Vector2(1f, -1f);

            var textGo = new GameObject("CurrentStatsText", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(panelGo.transform, false);
            var textRect = (RectTransform)textGo.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(12f, 8f);
            textRect.offsetMax = new Vector2(-12f, -8f);
            _currentStats = textGo.GetComponent<Text>();
            Font bodyFont = BodyFont();
            if (bodyFont != null)
                _currentStats.font = bodyFont;
            _currentStats.fontSize = 16;
            _currentStats.fontStyle = FontStyle.Normal;
            _currentStats.color = Bone;
            _currentStats.alignment = TextAnchor.MiddleLeft;
            _currentStats.resizeTextForBestFit = true;
            _currentStats.resizeTextMinSize = 13;
            _currentStats.resizeTextMaxSize = 16;
            _currentStats.horizontalOverflow = HorizontalWrapMode.Wrap;
            _currentStats.verticalOverflow = VerticalWrapMode.Overflow;
            _currentStats.raycastTarget = false;
        }

        private void CreateAccentDivider(Color accent)
        {
            var lineGo = new GameObject("AccentDivider", typeof(RectTransform), typeof(Image));
            lineGo.transform.SetParent(transform, false);
            lineGo.transform.SetAsFirstSibling();
            var rect = (RectTransform)lineGo.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(0f, 83f);
            rect.sizeDelta = new Vector2(270f, 2f);
            var image = lineGo.GetComponent<Image>();
            image.color = new Color(accent.r, accent.g, accent.b, 0.62f);
            image.raycastTarget = false;
        }

        private void CreateFallbackIcon(Color accent)
        {
            var iconGo = new GameObject("CategoryIconFallback", typeof(RectTransform), typeof(Text));
            iconGo.transform.SetParent(transform, false);
            var rect = (RectTransform)iconGo.transform;
            Place(rect, new Vector2(-118f, 123f), new Vector2(44f, 44f));
            var icon = iconGo.GetComponent<Text>();
            Font displayFont = SerifFont();
            if (displayFont != null)
                icon.font = displayFont;
            icon.fontSize = 34;
            icon.fontStyle = FontStyle.Bold;
            icon.alignment = TextAnchor.MiddleCenter;
            icon.color = accent;
            icon.text = _stat switch
            {
                CombatStat.Brutality => "⚔",
                CombatStat.Tactics => "◎",
                CombatStat.Survival => "♥",
                _ => "✦"
            };
            icon.raycastTarget = false;
        }

        private static Color AccentColor(CombatStat stat) => stat switch
        {
            CombatStat.Brutality => new Color32(222, 78, 86, 255),
            CombatStat.Tactics => new Color32(172, 128, 232, 255),
            CombatStat.Survival => new Color32(90, 190, 130, 255),
            _ => new Color32(236, 190, 86, 255)
        };

        private static Font SerifFont()
        {
            Font catalogFont = HudFontCatalog.LoadDisplayFont() ?? HudFontCatalog.LoadBodyFont();
            if (catalogFont != null)
                return catalogFont;

            if (s_serifFont == null)
            {
#if !UNITY_WEBGL
                s_serifFont = Font.CreateDynamicFontFromOSFont(AllowedSerifFonts, 16);
#endif
            }
            return s_serifFont;
        }

        private static Font BodyFont()
        {
            Font catalogFont = HudFontCatalog.LoadBodyFont() ?? HudFontCatalog.LoadDisplayFont();
            if (catalogFont != null)
                return catalogFont;

            if (s_bodyFont == null)
            {
#if !UNITY_WEBGL
                s_bodyFont = Font.CreateDynamicFontFromOSFont(AllowedSerifFonts, 16);
#endif
            }
            return s_bodyFont;
        }

        private static void Place(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
