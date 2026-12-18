using System;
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
        private static readonly Color CardNormalOuter = new Color32(18, 22, 32, 255);
        private static readonly Color CardPressedOuter = new Color32(96, 24, 30, 255);
        private static readonly Color CardDisabledOuter = new Color32(30, 32, 40, 185);
        private static readonly Color InnerSurfaceIdle = new Color32(13, 17, 25, 248);    // #0D1119
        private static readonly Color InnerSurfaceFocused = new Color32(28, 34, 48, 252);
        private static readonly Color RecessedStatsFill = new Color32(8, 11, 17, 248);
        private static readonly Color UnfocusedCardBorder = new Color32(76, 84, 104, 185);
        private static readonly Color FocusedOuterPlate = new Color32(182, 144, 66, 255);

        [SerializeField] private CombatStat _stat;
        [SerializeField] private Button _button;
        [SerializeField] private Text _preview;
        [SerializeField] private Text _hudLevel;

        private ScrollUpgradeMenu _ownerMenu;
        private Text _currentStats;
        private Image _innerSurface;
        private Image _focusFrame;
        private Image _outerBackground;
        private Image _dcSelectGlowFrame;
        private Outline _focusInnerOutline;
        private Image _focusTopBar;
        private GameObject _focusBadge;
        private bool _visualsBuilt;
        private bool _isSelected;

        public CombatStat Stat => _stat;
        public Button Button => _button;
        public bool IsSelected => _isSelected;
        public bool IsFocusBadgeVisible => _focusBadge != null && _focusBadge.activeSelf;

        public void BindMenu(ScrollUpgradeMenu ownerMenu)
        {
            _ownerMenu = ownerMenu;
        }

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

            // Dead Cells exact cumulative exponential damage multiplier: 1.15^(L-1) -> 1.15^L.
            float currentDamageGain = Mathf.Pow(1f + PlayerRunStats.DamageGainPerLevel, level - 1) - 1f;
            float nextDamageGain = Mathf.Pow(1f + PlayerRunStats.DamageGainPerLevel, level) - 1f;
            int currentDamagePct = Mathf.RoundToInt(currentDamageGain * 100f);
            int nextDamagePct = Mathf.RoundToInt(nextDamageGain * 100f);

            if (_preview != null)
            {
                string levelLine = $"<color=#F0C65A>CẤP ĐỘ:</color> {level} → <color=#FFF4DC>{level + 1}</color>\n";
                switch (_stat)
                {
                    case CombatStat.Brutality:
                        _preview.text =
                            levelLine +
                            $"<color=#F0C65A>SÁT THƯƠNG KIẾM</color>\n  +{currentDamagePct}% → <color=#FFF4DC>+{nextDamagePct}%</color>\n" +
                            $"<color=#F0C65A>HP TỐI ĐA</color>\n  {currentMaxHealth} → {nextMaxHealth} <color=#FFF4DC>(+{hpDelta} · +{hpGainPercent}%)</color>";
                        break;

                    case CombatStat.Tactics:
                    {
                        int curTempoPct = Mathf.RoundToInt(stats.TacticsTempoBonus * 100f);
                        int nextTempoPct = Mathf.RoundToInt(stats.PreviewTacticsTempoBonus(CombatStat.Tactics) * 100f);
                        string curTempoLabel = curTempoPct == 0 ? "0%" : $"-{curTempoPct}%";
                        string nextTempoLabel = nextTempoPct == 0 ? "0%" : $"-{nextTempoPct}%";
                        _preview.text =
                            levelLine +
                            $"<color=#F0C65A>SÁT THƯƠNG CUNG</color>\n  +{currentDamagePct}% → <color=#FFF4DC>+{nextDamagePct}%</color>\n" +
                            $"<color=#F0C65A>HP TỐI ĐA</color>\n  {currentMaxHealth} → {nextMaxHealth} <color=#FFF4DC>(+{hpDelta} · +{hpGainPercent}%)</color>\n" +
                            $"<color=#F0C65A>NHỊP BẮN CUNG</color>  {curTempoLabel} → <color=#FFF4DC>{nextTempoLabel}</color>";
                        break;
                    }

                    case CombatStat.Survival:
                    {
                        int curDrPct = Mathf.RoundToInt(stats.SurvivalDamageReduction * 100f);
                        int nextDrPct = Mathf.RoundToInt(stats.PreviewSurvivalDamageReduction(CombatStat.Survival) * 100f);
                        int curRecPct = Mathf.RoundToInt(stats.SurvivalRecoveryBonus * 100f);
                        int nextRecPct = Mathf.RoundToInt(stats.PreviewSurvivalRecoveryBonus(CombatStat.Survival) * 100f);
                        _preview.text =
                            levelLine +
                            $"<color=#F0C65A>HP TỐI ĐA</color>\n  {currentMaxHealth} → {nextMaxHealth} <color=#FFF4DC>(+{hpDelta} · +{hpGainPercent}%)</color>\n" +
                            $"<color=#F0C65A>GIẢM SÁT THƯƠNG</color>  {curDrPct}% → <color=#FFF4DC>{nextDrPct}%</color>\n" +
                            $"<color=#F0C65A>HỒI MÁU & RALLY</color>  +{curRecPct}% → <color=#FFF4DC>+{nextRecPct}%</color>";
                        break;
                    }

                    default:
                        _preview.text =
                            levelLine +
                            $"<color=#F0C65A>HP TỐI ĐA</color>\n  {currentMaxHealth} → {nextMaxHealth} <color=#FFF4DC>(+{hpDelta} · +{hpGainPercent}%)</color>";
                        break;
                }
            }

            if (_currentStats != null)
            {
                _currentStats.text =
                    $"<color=#F0C65A>LỐI CHƠI</color>\n" +
                    $"{TacticalSummary(_stat)}";
            }
        }

        public void ResetFocusVisual()
        {
            _isSelected = false;
            transform.localScale = Vector3.one;
            ApplyFocusChrome(false);
        }

        internal void SetSelectedVisual(bool selected)
        {
            EnsureVisuals();
            _isSelected = selected;
            ApplyFocusChrome(selected);
        }

        public void OnSelect(BaseEventData eventData)
        {
            SetSelectedVisual(true);
            _ownerMenu?.NotifyOptionSelected(this);
        }

        public void OnDeselect(BaseEventData eventData)
        {
            SetSelectedVisual(false);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_button == null || !_button.interactable || !gameObject.activeInHierarchy)
                return;

            // Synchronize EventSystem selection with pointer hover so only ONE card is ever active
            // and pressing Enter/Space always confirms the card visually marked "ĐANG CHỌN".
            if (EventSystem.current != null)
            {
                if (EventSystem.current.currentSelectedGameObject != _button.gameObject)
                    EventSystem.current.SetSelectedGameObject(_button.gameObject);
                else
                    SetSelectedVisual(true);
            }
            else
            {
                SetSelectedVisual(true);
            }

            _ownerMenu?.NotifyOptionSelected(this);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            // Keep visual highlight strictly tied to the single active EventSystem selection.
            if (EventSystem.current != null && _button != null)
            {
                bool stillSelected = EventSystem.current.currentSelectedGameObject == _button.gameObject;
                if (_isSelected != stillSelected)
                    SetSelectedVisual(stillSelected);
            }
        }

        private void OnDisable()
        {
            ResetFocusVisual();
        }

        private void Update()
        {
            if (!_visualsBuilt)
                return;

            float targetScale = _isSelected ? FocusedScale : 1f;
            float current = transform.localScale.x;
            if (!Mathf.Approximately(current, targetScale))
            {
                float next = Mathf.MoveTowards(current, targetScale, Time.unscaledDeltaTime * ScaleLerpSpeed * 0.1f);
                transform.localScale = new Vector3(next, next, 1f);
            }

            if (_isSelected && _dcSelectGlowFrame != null && _dcSelectGlowFrame.enabled)
            {
                float pulse = 0.80f + 0.20f * Mathf.Cos(Time.unscaledTime * 5.0f);
                Color c = GothicUiChrome.DeadCellsGold;
                c.a = pulse;
                _dcSelectGlowFrame.color = c;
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
            _outerBackground = outerBackground;
            _button.targetGraphic = outerBackground;

            if (_button.TryGetComponent(out Outline legacyOutline))
                legacyOutline.enabled = false;

            GothicUiChrome.ApplySafeButtonColors(
                _button,
                CardNormalOuter,
                FocusedOuterPlate,
                CardPressedOuter,
                CardDisabledOuter,
                fadeDuration: 0f);
            _button.transition = Selectable.Transition.None;
            _outerBackground.color = CardNormalOuter;

            // Crisp continuous 9-slice card frame placed BEHIND InnerCardSurface so the highlight rim shines cleanly.
            var frameGo = new GameObject("GothicCardFrame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(transform, false);
            frameGo.transform.SetAsFirstSibling();
            var frameRect = (RectTransform)frameGo.transform;
            frameRect.anchorMin = Vector2.zero;
            frameRect.anchorMax = Vector2.one;
            frameRect.offsetMin = Vector2.zero;
            frameRect.offsetMax = Vector2.zero;
            _focusFrame = frameGo.GetComponent<Image>();
            GothicUiChrome.ApplyCrispBorderFrame(_focusFrame, UnfocusedCardBorder, 0.36f, fillCenter: false, raycastTarget: false);

            // Inner obsidian-slate surface plate keeps all typography >= 11:1 contrast with zero overlapping watermark pixels.
            var innerGo = new GameObject("InnerCardSurface", typeof(RectTransform), typeof(Image), typeof(Outline));
            innerGo.transform.SetParent(transform, false);
            innerGo.transform.SetSiblingIndex(1);
            var innerRect = (RectTransform)innerGo.transform;
            innerRect.anchorMin = Vector2.zero;
            innerRect.anchorMax = Vector2.one;
            innerRect.offsetMin = new Vector2(10f, 10f);
            innerRect.offsetMax = new Vector2(-10f, -10f);
            _innerSurface = innerGo.GetComponent<Image>();
            _innerSurface.color = InnerSurfaceIdle;
            _innerSurface.raycastTarget = false;
            _focusInnerOutline = innerGo.GetComponent<Outline>();
            _focusInnerOutline.effectColor = GothicUiChrome.DeadCellsGold;
            _focusInnerOutline.effectDistance = new Vector2(3f, -3f);
            _focusInnerOutline.enabled = false;

            // Dead Cells TierSelect.hx authentic boxSelect outer glow rim shown ONLY on the active selected card.
            Sprite dcSelectSprite = GothicUiChrome.LoadDeadCellsSprite("dc_box_select_tint");
            if (dcSelectSprite != null)
            {
                var glowGo = new GameObject("DcSelectGlowFrame", typeof(RectTransform), typeof(Image));
                glowGo.transform.SetParent(transform, false);
                var glowRect = (RectTransform)glowGo.transform;
                glowRect.anchorMin = Vector2.zero;
                glowRect.anchorMax = Vector2.one;
                glowRect.offsetMin = new Vector2(-5f, -5f);
                glowRect.offsetMax = new Vector2(5f, 5f);
                _dcSelectGlowFrame = glowGo.GetComponent<Image>();
                _dcSelectGlowFrame.sprite = dcSelectSprite;
                _dcSelectGlowFrame.type = dcSelectSprite.border.sqrMagnitude > 0.01f ? Image.Type.Sliced : Image.Type.Simple;
                _dcSelectGlowFrame.fillCenter = false;
                _dcSelectGlowFrame.pixelsPerUnitMultiplier = 0.80f;
                _dcSelectGlowFrame.color = GothicUiChrome.DeadCellsGold;
                _dcSelectGlowFrame.raycastTarget = false;
                _dcSelectGlowFrame.enabled = false;
            }

            // Unmistakable top gold accent bar shown exclusively on the active card.
            var topBarGo = new GameObject("FocusTopBar", typeof(RectTransform), typeof(Image));
            topBarGo.transform.SetParent(innerRect, false);
            var topBarRect = (RectTransform)topBarGo.transform;
            topBarRect.anchorMin = new Vector2(0f, 1f);
            topBarRect.anchorMax = new Vector2(1f, 1f);
            topBarRect.pivot = new Vector2(0.5f, 1f);
            topBarRect.anchoredPosition = Vector2.zero;
            topBarRect.sizeDelta = new Vector2(0f, 6f);
            _focusTopBar = topBarGo.GetComponent<Image>();
            _focusTopBar.color = GothicUiChrome.DeadCellsGold;
            _focusTopBar.raycastTarget = false;
            _focusTopBar.enabled = false;

            BuildCrestAndHeader(accent);
            BuildPreviewTypography();
            CreateCurrentStatsPanel(accent);
            CreateFocusBadge(innerRect);

            RectTransform divider = GothicUiChrome.CreateHairlineDivider(transform, "AccentDivider", 336f, accent);
            divider.anchoredPosition = new Vector2(0f, 128f);

            ApplyFocusChrome(false);
        }

        private void BuildCrestAndHeader(Color accent)
        {
            // Framed 56x56 Dead Cells stat emblem medallion at top-left (-136, +180).
            var crestGo = new GameObject("StatCrest", typeof(RectTransform), typeof(Image), typeof(Outline));
            crestGo.transform.SetParent(transform, false);
            var crestRect = (RectTransform)crestGo.transform;
            Place(crestRect, new Vector2(-136f, 180f), new Vector2(56f, 56f));
            var crestBg = crestGo.GetComponent<Image>();
            Sprite medallionBg = GothicUiChrome.LoadDeadCellsSprite("dc_scroll_up_bg");
            if (medallionBg != null)
            {
                crestBg.sprite = medallionBg;
                crestBg.color = Color.Lerp(new Color32(48, 44, 58, 255), accent, 0.25f);
            }
            else
            {
                crestBg.color = RecessedStatsFill;
            }
            crestBg.raycastTarget = false;
            var crestOutline = crestGo.GetComponent<Outline>();
            crestOutline.effectColor = accent;
            crestOutline.effectDistance = new Vector2(2f, -2f);

            // Hide legacy empty scene icon if present; prefer authentic Dead Cells stat emblem sprite.
            Transform iconTransform = transform.Find("Category icon");
            Sprite dcIcon = GothicUiChrome.LoadDeadCellsStatIcon(_stat, big: false);
            bool hasCrestGraphic = false;

            if (dcIcon != null)
            {
                if (iconTransform != null && iconTransform.TryGetComponent(out Image legacyIcon))
                    legacyIcon.enabled = false;

                var emblemGo = new GameObject("DeadCellsStatIcon", typeof(RectTransform), typeof(Image));
                emblemGo.transform.SetParent(crestGo.transform, false);
                var emblemRect = (RectTransform)emblemGo.transform;
                emblemRect.anchorMin = Vector2.zero;
                emblemRect.anchorMax = Vector2.one;
                emblemRect.offsetMin = new Vector2(8f, 8f);
                emblemRect.offsetMax = new Vector2(-8f, -8f);
                var emblemImg = emblemGo.GetComponent<Image>();
                emblemImg.sprite = dcIcon;
                emblemImg.preserveAspect = true;
                emblemImg.color = accent;
                emblemImg.raycastTarget = false;
                hasCrestGraphic = true;
            }
            else if (iconTransform != null && iconTransform.TryGetComponent(out Image icon))
            {
                if (icon.sprite != null)
                {
                    hasCrestGraphic = true;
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

            if (!hasCrestGraphic)
            {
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
            Place(title.rectTransform, new Vector2(31f, 198f), new Vector2(258f, 34f));

            // Tactical Role Badge Pill ("CẬN CHIẾN · KIẾM" / "TẦM XA · CUNG" / "PHÒNG THỦ · SINH LỰC")
            var roleGo = new GameObject("StatRoleBadge", typeof(RectTransform), typeof(Image));
            roleGo.transform.SetParent(transform, false);
            var roleRect = (RectTransform)roleGo.transform;
            Place(roleRect, new Vector2(31f, 159f), new Vector2(258f, 30f));
            var roleBg = roleGo.GetComponent<Image>();
            roleBg.color = new Color(accent.r * 0.22f, accent.g * 0.22f, accent.b * 0.22f, 0.92f);
            roleBg.raycastTarget = false;

            var roleTextGo = new GameObject("StatRoleText", typeof(RectTransform), typeof(Text));
            roleTextGo.transform.SetParent(roleGo.transform, false);
            var roleTextRect = (RectTransform)roleTextGo.transform;
            roleTextRect.anchorMin = Vector2.zero;
            roleTextRect.anchorMax = Vector2.one;
            roleTextRect.offsetMin = new Vector2(10f, 0f);
            roleTextRect.offsetMax = new Vector2(-10f, 0f);
            var roleText = roleTextGo.GetComponent<Text>();
            roleText.font = GothicUiChrome.ResolveBodyFont();
            roleText.fontSize = 16;
            roleText.fontStyle = FontStyle.Normal;
            roleText.color = Color.Lerp(accent, BoneBright, 0.58f);
            roleText.text = RoleBadgeText(_stat);
            roleText.alignment = TextAnchor.MiddleLeft;
            roleText.resizeTextForBestFit = true;
            roleText.resizeTextMinSize = 15;
            roleText.resizeTextMaxSize = 16;
            roleText.raycastTarget = false;
        }

        private void BuildPreviewTypography()
        {
            if (_preview.transform is RectTransform previewRect)
            {
                previewRect.anchorMin = new Vector2(0f, 1f);
                previewRect.anchorMax = new Vector2(1f, 1f);
                previewRect.pivot = new Vector2(0.5f, 1f);
                previewRect.anchoredPosition = new Vector2(0f, -118f);
                previewRect.sizeDelta = new Vector2(-46f, 190f);
            }

            // JetBrains Mono carries arrow U+2192 (→) cleanly and aligns tabular numerals.
            _preview.font = GothicUiChrome.ResolveMonoFont();
            _preview.fontSize = 17;
            _preview.fontStyle = FontStyle.Normal;
            _preview.color = BoneBright;
            _preview.alignment = TextAnchor.UpperLeft;
            _preview.lineSpacing = 1.16f;
            _preview.resizeTextForBestFit = true;
            _preview.resizeTextMinSize = 14;
            _preview.resizeTextMaxSize = 18;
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
            rect.anchoredPosition = new Vector2(0f, 18f);
            rect.sizeDelta = new Vector2(-40f, 92f);

            var image = panelGo.GetComponent<Image>();
            image.color = RecessedStatsFill;
            image.raycastTarget = false;

            var outline = panelGo.GetComponent<Outline>();
            outline.effectColor = new Color(accent.r, accent.g, accent.b, 0.34f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            // Ultra-subtle (4% linear-safe) emblem tucked cleanly in bottom-right of LỐI CHƠI box — strictly clear of _preview text.
            Sprite bigEmblem = GothicUiChrome.LoadDeadCellsStatIcon(_stat, big: true);
            if (bigEmblem != null)
            {
                var wmGo = new GameObject("StatWatermark", typeof(RectTransform), typeof(Image));
                wmGo.transform.SetParent(panelGo.transform, false);
                var wmRect = (RectTransform)wmGo.transform;
                wmRect.anchorMin = new Vector2(1f, 0f);
                wmRect.anchorMax = new Vector2(1f, 0f);
                wmRect.pivot = new Vector2(1f, 0f);
                wmRect.anchoredPosition = new Vector2(-8f, 6f);
                wmRect.sizeDelta = new Vector2(64f, 64f);
                var wmImg = wmGo.GetComponent<Image>();
                wmImg.sprite = bigEmblem;
                wmImg.preserveAspect = true;
                wmImg.color = new Color(1f, 1f, 1f, 0.04f);
                wmImg.raycastTarget = false;
            }

            var textGo = new GameObject("CurrentStatsText", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(panelGo.transform, false);
            var textRect = (RectTransform)textGo.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(14f, 8f);
            textRect.offsetMax = new Vector2(-14f, -8f);

            _currentStats = textGo.GetComponent<Text>();
            _currentStats.font = GothicUiChrome.ResolveBodyFont();
            _currentStats.fontSize = 17;
            _currentStats.fontStyle = FontStyle.Normal;
            _currentStats.color = Bone;
            _currentStats.alignment = TextAnchor.MiddleLeft;
            _currentStats.lineSpacing = 1.18f;
            _currentStats.resizeTextForBestFit = true;
            _currentStats.resizeTextMinSize = 14;
            _currentStats.resizeTextMaxSize = 17;
            _currentStats.horizontalOverflow = HorizontalWrapMode.Wrap;
            _currentStats.verticalOverflow = VerticalWrapMode.Overflow;
            _currentStats.raycastTarget = false;
        }

        private void CreateFocusBadge(RectTransform innerParent)
        {
            var badgeGo = new GameObject("FocusBadge", typeof(RectTransform), typeof(Image));
            badgeGo.transform.SetParent(innerParent, false);
            var rect = (RectTransform)badgeGo.transform;
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = new Vector2(-14f, 108f);
            rect.sizeDelta = new Vector2(138f, 26f);

            var bg = badgeGo.GetComponent<Image>();
            bg.color = GothicUiChrome.DeadCellsGold;
            bg.raycastTarget = false;

            var labelGo = new GameObject("FocusBadgeLabel", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(badgeGo.transform, false);
            var labelRect = (RectTransform)labelGo.transform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;

            var text = labelGo.GetComponent<Text>();
            text.font = GothicUiChrome.ResolveMonoFont();
            text.text = "ĐANG CHỌN";
            text.fontSize = 15;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = GothicUiChrome.Obsidian;
            text.raycastTarget = false;

            _focusBadge = badgeGo;
            _focusBadge.SetActive(false);
        }

        private void ApplyFocusChrome(bool focused)
        {
            if (_outerBackground != null)
            {
                _outerBackground.color = focused ? FocusedOuterPlate : CardNormalOuter;
                _outerBackground.CrossFadeColor(Color.white, 0f, true, true);
            }

            if (_innerSurface != null)
                _innerSurface.color = focused ? InnerSurfaceFocused : InnerSurfaceIdle;

            if (_focusFrame != null)
            {
                _focusFrame.color = focused
                    ? GothicUiChrome.DeadCellsGold
                    : UnfocusedCardBorder;
            }

            if (_dcSelectGlowFrame != null)
                _dcSelectGlowFrame.enabled = focused;

            if (_focusInnerOutline != null)
                _focusInnerOutline.enabled = focused;

            if (_focusTopBar != null)
                _focusTopBar.enabled = focused;

            if (_focusBadge != null)
                _focusBadge.SetActive(focused);
        }

        private static string LocalizedTitle(CombatStat stat) => stat switch
        {
            CombatStat.Brutality => "TÀN BẠO",
            CombatStat.Tactics => "CHIẾN THUẬT",
            CombatStat.Survival => "SINH TỒN",
            _ => "NÂNG CẤP"
        };

        private static string RoleBadgeText(CombatStat stat) => stat switch
        {
            CombatStat.Brutality => "CẬN CHIẾN · KIẾM",
            CombatStat.Tactics => "TẦM XA · CUNG",
            CombatStat.Survival => "PHÒNG THỦ · SINH LỰC",
            _ => "NÂNG CẤP"
        };

        private static string TacticalSummary(CombatStat stat) => stat switch
        {
            CombatStat.Brutality => "Tăng sát thương Kiếm & đòn cận chiến",
            CombatStat.Tactics => "Tăng sát thương Cung · Bắn tầm xa cơ động",
            CombatStat.Survival => "Trụ giao tranh · Tăng giáp, bình máu & hồi Rally",
            _ => "Cường hóa chỉ số chiến đấu"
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
            CombatStat.Brutality => GothicUiChrome.DeadCellsBrutality,
            CombatStat.Tactics => GothicUiChrome.DeadCellsTactics,
            CombatStat.Survival => GothicUiChrome.DeadCellsSurvival,
            _ => GothicUiChrome.DeadCellsGold
        };

        private static void Place(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
