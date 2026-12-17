using DeadCells.Combat;
using DeadCells.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeadCells.HUD
{
    public sealed class StatUpgradeOption : MonoBehaviour,
        ISelectHandler,
        IDeselectHandler,
        IPointerEnterHandler,
        IPointerExitHandler
    {
        private const float FocusedScale = 1.04f;
        private const float ScaleLerpSpeed = 14f;

        private static readonly Color Bone = GothicUiChrome.Bone;
        private static readonly Color BoneBright = GothicUiChrome.BoneBright;
        private static readonly Color MutedAsh = GothicUiChrome.MutedAsh;
        private static readonly Color CardNormalOuter = new Color32(22, 18, 28, 255);
        private static readonly Color CardPressedOuter = new Color32(96, 24, 30, 255);
        private static readonly Color CardDisabledOuter = new Color32(34, 30, 36, 185);
        private static readonly Color InnerSurfaceIdle = new Color32(15, 12, 20, 246);
        private static readonly Color InnerSurfaceFocused = new Color32(28, 22, 34, 248);
        private static readonly Color RecessedStatsFill = new Color32(10, 8, 12, 248); // #0A080C

        [SerializeField] private CombatStat _stat;
        [SerializeField] private Button _button;
        [SerializeField] private Text _preview;
        [SerializeField] private Text _hudLevel;

        private Text _currentStats;
        private Image _innerSurface;
        private Image _focusFrame;
        private bool _visualsBuilt;
        private bool _isSelected;
        private bool _isHovered;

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
            int hpDelta = nextMaxHealth - currentMaxHealth;
            int hpGainPercent = Mathf.RoundToInt(((float)hpDelta / Mathf.Max(1, currentMaxHealth)) * 100f);

            // Dead Cells TierInfo.hx:2568 exact cumulative exponential damage multiplier: 1.15^(L-1) -> 1.15^L.
            float currentDamageGain = Mathf.Pow(1f + PlayerRunStats.DamageGainPerLevel, level - 1) - 1f;
            float nextDamageGain = Mathf.Pow(1f + PlayerRunStats.DamageGainPerLevel, level) - 1f;
            int currentDamagePct = Mathf.RoundToInt(currentDamageGain * 100f);
            int nextDamagePct = Mathf.RoundToInt(nextDamageGain * 100f);

            if (_preview != null)
            {
                _preview.text =
                    $"<b>CẤP ĐỘ</b>\n  {level} → {level + 1}\n" +
                    $"<b>SÁT THƯƠNG</b>\n  +{currentDamagePct}% → <color=#ECBE56>+{nextDamagePct}%</color>\n" +
                    $"<b>HP TỐI ĐA</b>\n  {currentMaxHealth} → {nextMaxHealth} <color=#ECBE56>(+{hpDelta} · +{hpGainPercent}%)</color>";
            }

            if (_currentStats != null)
            {
                _currentStats.text =
                    $"<b>HIỆN TẠI</b>\n" +
                    $"Sát thương: +{currentDamagePct}%\n" +
                    $"Máu: {currentHealth} / {currentMaxHealth}";
            }
        }

        public void ResetFocusVisual()
        {
            _isSelected = false;
            _isHovered = false;
            transform.localScale = Vector3.one;
            ApplyFocusChrome(false);
        }

        public void OnSelect(BaseEventData eventData)
        {
            _isSelected = true;
            ApplyFocusChrome(true);
        }

        public void OnDeselect(BaseEventData eventData)
        {
            _isSelected = false;
            ApplyFocusChrome(_isHovered);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _isHovered = true;
            ApplyFocusChrome(true);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
            ApplyFocusChrome(_isSelected);
        }

        private void OnDisable()
        {
            ResetFocusVisual();
        }

        private void Update()
        {
            if (!_visualsBuilt)
                return;

            float targetScale = (_isSelected || _isHovered) ? FocusedScale : 1f;
            float current = transform.localScale.x;
            if (!Mathf.Approximately(current, targetScale))
            {
                float next = Mathf.MoveTowards(current, targetScale, Time.unscaledDeltaTime * ScaleLerpSpeed * 0.1f);
                transform.localScale = new Vector3(next, next, 1f);
            }
        }

        private void EnsureVisuals()
        {
            if (_visualsBuilt || _button == null || _preview == null)
                return;
            _visualsBuilt = true;

            Color accent = AccentColor(_stat);
            // Kill Unity double-tint: targetGraphic stays Color.white and ColorBlock drives >= 5.4:1 focus highlight.
            Image outerBackground = _button.GetComponent<Image>() ?? _button.gameObject.AddComponent<Image>();
            outerBackground.raycastTarget = true;
            _button.targetGraphic = outerBackground;

            if (_button.TryGetComponent(out Outline legacyOutline))
                legacyOutline.enabled = false;

            Color highlightOuter = Color.Lerp(new Color32(176, 138, 66, 255), accent, 0.25f);
            GothicUiChrome.ApplySafeButtonColors(
                _button,
                CardNormalOuter,
                highlightOuter,
                CardPressedOuter,
                CardDisabledOuter,
                fadeDuration: 0.12f);

            // Inner obsidian surface plate keeps all typography >= 11:1 contrast while outer highlight rim glows >= 5:1.
            var innerGo = new GameObject("InnerCardSurface", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(transform, false);
            innerGo.transform.SetAsFirstSibling();
            var innerRect = (RectTransform)innerGo.transform;
            innerRect.anchorMin = Vector2.zero;
            innerRect.anchorMax = Vector2.one;
            innerRect.offsetMin = new Vector2(8f, 8f);
            innerRect.offsetMax = new Vector2(-8f, -8f);
            _innerSurface = innerGo.GetComponent<Image>();
            _innerSurface.color = InnerSurfaceIdle;
            _innerSurface.raycastTarget = false;

            // 9-slice Gothic card border overlay (illuminates with stat accent on hover/select).
            var frameGo = new GameObject("GothicCardFrame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(transform, false);
            var frameRect = (RectTransform)frameGo.transform;
            frameRect.anchorMin = Vector2.zero;
            frameRect.anchorMax = Vector2.one;
            frameRect.offsetMin = Vector2.zero;
            frameRect.offsetMax = Vector2.zero;
            _focusFrame = frameGo.GetComponent<Image>();
            GothicUiChrome.ApplyNineSliceFrame(_focusFrame, new Color(accent.r, accent.g, accent.b, 0.72f), 2.5f, raycastTarget: false);
            _focusFrame.fillCenter = false;

            BuildCrestAndHeader(accent);
            BuildPreviewTypography();
            CreateCurrentStatsPanel(accent);

            RectTransform divider = GothicUiChrome.CreateHairlineDivider(transform, "AccentDivider", 336f, accent);
            divider.anchoredPosition = new Vector2(0f, 138f);

            ApplyFocusChrome(false);
        }

        private void BuildCrestAndHeader(Color accent)
        {
            // Framed 52x52 Gothic crest badge at top-left (-138, +182).
            var crestGo = new GameObject("StatCrest", typeof(RectTransform), typeof(Image), typeof(Outline));
            crestGo.transform.SetParent(transform, false);
            var crestRect = (RectTransform)crestGo.transform;
            Place(crestRect, new Vector2(-138f, 182f), new Vector2(52f, 52f));
            var crestBg = crestGo.GetComponent<Image>();
            crestBg.color = RecessedStatsFill;
            crestBg.raycastTarget = false;
            var crestOutline = crestGo.GetComponent<Outline>();
            crestOutline.effectColor = accent;
            crestOutline.effectDistance = new Vector2(2f, -2f);

            bool hasSceneSprite = false;
            Transform iconTransform = transform.Find("Category icon");
            if (iconTransform != null && iconTransform.TryGetComponent(out Image icon))
            {
                if (icon.sprite != null)
                {
                    hasSceneSprite = true;
                    icon.color = accent;
                    icon.preserveAspect = true;
                    icon.raycastTarget = false;
                    icon.transform.SetParent(crestGo.transform, false);
                    var iconRect = icon.rectTransform;
                    iconRect.anchorMin = Vector2.zero;
                    iconRect.anchorMax = Vector2.one;
                    iconRect.offsetMin = new Vector2(6f, 6f);
                    iconRect.offsetMax = new Vector2(-6f, -6f);
                }
                else
                {
                    icon.enabled = false;
                }
            }

            if (!hasSceneSprite)
            {
                // Crisp lettered JetBrains Mono crest ("B" / "T" / "S") — zero missing Unicode glyph boxes.
                var letterGo = new GameObject("CrestMonogram", typeof(RectTransform), typeof(Text));
                letterGo.transform.SetParent(crestGo.transform, false);
                var letterRect = (RectTransform)letterGo.transform;
                letterRect.anchorMin = Vector2.zero;
                letterRect.anchorMax = Vector2.one;
                letterRect.offsetMin = Vector2.zero;
                letterRect.offsetMax = Vector2.zero;
                var letterText = letterGo.GetComponent<Text>();
                letterText.font = GothicUiChrome.ResolveMonoFont();
                letterText.fontSize = 28;
                letterText.fontStyle = FontStyle.Bold;
                letterText.alignment = TextAnchor.MiddleCenter;
                letterText.color = accent;
                letterText.text = CrestMonogram(_stat);
                letterText.raycastTarget = false;
            }

            // Localized Vietnamese Title ("TÀN BẠO" / "CHIẾN THUẬT" / "SINH TỒN").
            Transform titleTransform = transform.Find("Stat");
            Text title = titleTransform != null ? titleTransform.GetComponent<Text>() : null;
            if (title == null)
            {
                var titleGo = new GameObject("Stat", typeof(RectTransform), typeof(Text));
                titleGo.transform.SetParent(transform, false);
                title = titleGo.GetComponent<Text>();
            }
            title.font = GothicUiChrome.ResolveDisplayFont();
            title.fontSize = 28;
            title.fontStyle = FontStyle.Bold;
            title.color = accent;
            title.text = LocalizedTitle(_stat);
            title.alignment = TextAnchor.MiddleLeft;
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 22;
            title.resizeTextMaxSize = 28;
            title.raycastTarget = false;
            Place(title.rectTransform, new Vector2(28f, 196f), new Vector2(256f, 36f));

            // English Subtitle ("Brutality" / "Tactics" / "Survival").
            var subGo = new GameObject("StatSubtitle", typeof(RectTransform), typeof(Text));
            subGo.transform.SetParent(transform, false);
            var subText = subGo.GetComponent<Text>();
            subText.font = GothicUiChrome.ResolveBodyFont();
            subText.fontSize = 18;
            subText.fontStyle = FontStyle.Normal;
            subText.color = MutedAsh;
            subText.text = EnglishSubtitle(_stat);
            subText.alignment = TextAnchor.MiddleLeft;
            subText.raycastTarget = false;
            Place((RectTransform)subGo.transform, new Vector2(28f, 166f), new Vector2(256f, 24f));
        }

        private void BuildPreviewTypography()
        {
            if (_preview.transform is RectTransform previewRect)
            {
                previewRect.anchorMin = new Vector2(0f, 1f);
                previewRect.anchorMax = new Vector2(1f, 1f);
                previewRect.pivot = new Vector2(0.5f, 1f);
                previewRect.anchoredPosition = new Vector2(0f, -112f);
                previewRect.sizeDelta = new Vector2(-48f, 210f);
            }

            // JetBrains Mono carries arrow U+2192 (→) cleanly and aligns tabular numerals.
            _preview.font = GothicUiChrome.ResolveMonoFont();
            _preview.fontSize = 19;
            _preview.fontStyle = FontStyle.Normal;
            _preview.color = BoneBright;
            _preview.alignment = TextAnchor.UpperLeft;
            _preview.lineSpacing = 1.28f;
            _preview.resizeTextForBestFit = true;
            _preview.resizeTextMinSize = 18;
            _preview.resizeTextMaxSize = 20;
            _preview.horizontalOverflow = HorizontalWrapMode.Wrap;
            _preview.verticalOverflow = VerticalWrapMode.Overflow;
            _preview.raycastTarget = false;
            _preview.transform.SetAsLastSibling();
        }

        private void CreateCurrentStatsPanel(Color accent)
        {
            var panelGo = new GameObject("CurrentStatsPanel", typeof(RectTransform), typeof(Image), typeof(Outline));
            panelGo.transform.SetParent(transform, false);
            var rect = (RectTransform)panelGo.transform;
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, 20f);
            rect.sizeDelta = new Vector2(-40f, 118f);

            var image = panelGo.GetComponent<Image>();
            image.color = RecessedStatsFill;
            image.raycastTarget = false;

            var outline = panelGo.GetComponent<Outline>();
            outline.effectColor = new Color(accent.r, accent.g, accent.b, 0.45f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            var textGo = new GameObject("CurrentStatsText", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(panelGo.transform, false);
            var textRect = (RectTransform)textGo.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(14f, 10f);
            textRect.offsetMax = new Vector2(-14f, -10f);

            _currentStats = textGo.GetComponent<Text>();
            _currentStats.font = GothicUiChrome.ResolveMonoFont();
            _currentStats.fontSize = 18;
            _currentStats.fontStyle = FontStyle.Normal;
            _currentStats.color = Bone;
            _currentStats.alignment = TextAnchor.MiddleLeft;
            _currentStats.lineSpacing = 1.24f;
            _currentStats.resizeTextForBestFit = false;
            _currentStats.horizontalOverflow = HorizontalWrapMode.Wrap;
            _currentStats.verticalOverflow = VerticalWrapMode.Overflow;
            _currentStats.raycastTarget = false;
        }

        private void ApplyFocusChrome(bool focused)
        {
            Color accent = AccentColor(_stat);
            if (_innerSurface != null)
                _innerSurface.color = focused ? InnerSurfaceFocused : InnerSurfaceIdle;

            if (_focusFrame != null)
            {
                _focusFrame.color = focused
                    ? Color.Lerp(accent, BoneBright, 0.35f)
                    : new Color(accent.r, accent.g, accent.b, 0.65f);
            }
        }

        private static string LocalizedTitle(CombatStat stat) => stat switch
        {
            CombatStat.Brutality => "TÀN BẠO",
            CombatStat.Tactics => "CHIẾN THUẬT",
            CombatStat.Survival => "SINH TỒN",
            _ => "NÂNG CẤP"
        };

        private static string EnglishSubtitle(CombatStat stat) => stat switch
        {
            CombatStat.Brutality => "Brutality",
            CombatStat.Tactics => "Tactics",
            CombatStat.Survival => "Survival",
            _ => "Upgrade"
        };

        private static string CrestMonogram(CombatStat stat) => stat switch
        {
            CombatStat.Brutality => "B",
            CombatStat.Tactics => "T",
            CombatStat.Survival => "S",
            _ => "+"
        };

        private static Color AccentColor(CombatStat stat) => stat switch
        {
            CombatStat.Brutality => GothicUiChrome.Brutality,
            CombatStat.Tactics => GothicUiChrome.Tactics,
            CombatStat.Survival => GothicUiChrome.Survival,
            _ => GothicUiChrome.BrightGold
        };

        private static void Place(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
