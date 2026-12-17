using System;
using DeadCells.Core.Audio;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DeadCells.HUD
{
    /// <summary>
    /// Live handle to the shared Gothic Audio &amp; Accessibility Settings pane built by
    /// <see cref="GothicUiChrome.BuildAudioSettingsPane"/>. Binds directly to <see cref="AudioSettingsService"/>
    /// with keyboard/gamepad vertical navigation and zero double-tint controls.
    /// </summary>
    public sealed class AudioSettingsPanelHandle
    {
        public RectTransform Root { get; }
        public Slider MasterSlider { get; }
        public Slider MusicSlider { get; }
        public Slider SfxSlider { get; }
        public Slider UiSlider { get; }
        public Slider AmbienceSlider { get; }
        public Toggle MuteToggle { get; }
        public Toggle MonoToggle { get; }
        public Toggle CaptionsToggle { get; }
        public Button ResetButton { get; }

        public Selectable FirstSelectable => MasterSlider;
        public Selectable LastSelectable => ResetButton;

        private readonly Text _masterValueText;
        private readonly Text _musicValueText;
        private readonly Text _sfxValueText;
        private readonly Text _uiValueText;
        private readonly Text _ambienceValueText;

        internal AudioSettingsPanelHandle(
            RectTransform root,
            Slider masterSlider, Text masterValueText,
            Slider musicSlider, Text musicValueText,
            Slider sfxSlider, Text sfxValueText,
            Slider uiSlider, Text uiValueText,
            Slider ambienceSlider, Text ambienceValueText,
            Toggle muteToggle,
            Toggle monoToggle,
            Toggle captionsToggle,
            Button resetButton)
        {
            Root = root;
            MasterSlider = masterSlider;
            _masterValueText = masterValueText;
            MusicSlider = musicSlider;
            _musicValueText = musicValueText;
            SfxSlider = sfxSlider;
            _sfxValueText = sfxValueText;
            UiSlider = uiSlider;
            _uiValueText = uiValueText;
            AmbienceSlider = ambienceSlider;
            _ambienceValueText = ambienceValueText;
            MuteToggle = muteToggle;
            MonoToggle = monoToggle;
            CaptionsToggle = captionsToggle;
            ResetButton = resetButton;
        }

        public void SyncFromService()
        {
            SyncSlider(MasterSlider, _masterValueText, AudioSettingsService.MasterVolume);
            SyncSlider(MusicSlider, _musicValueText, AudioSettingsService.MusicVolume);
            SyncSlider(SfxSlider, _sfxValueText, AudioSettingsService.SfxVolume);
            SyncSlider(UiSlider, _uiValueText, AudioSettingsService.UiVolume);
            SyncSlider(AmbienceSlider, _ambienceValueText, AudioSettingsService.AmbienceVolume);

            if (MuteToggle != null)
                MuteToggle.SetIsOnWithoutNotify(AudioSettingsService.IsMuted);
            if (MonoToggle != null)
                MonoToggle.SetIsOnWithoutNotify(AudioSettingsService.MonoDownmix);
            if (CaptionsToggle != null)
                CaptionsToggle.SetIsOnWithoutNotify(AudioSettingsService.CaptionsEnabled);
        }

        /// <summary>
        /// Optionally links an external footer button (such as Back/Close) below <see cref="ResetButton"/>
        /// for seamless vertical keyboard/gamepad cycling.
        /// </summary>
        public void LinkBottomSelectable(Selectable bottomSelectable)
        {
            if (ResetButton == null || bottomSelectable == null)
                return;

            Navigation resetNav = ResetButton.navigation;
            resetNav.mode = Navigation.Mode.Explicit;
            resetNav.selectOnDown = bottomSelectable;
            ResetButton.navigation = resetNav;

            Navigation bottomNav = bottomSelectable.navigation;
            bottomNav.mode = Navigation.Mode.Explicit;
            bottomNav.selectOnUp = ResetButton;
            bottomNav.selectOnDown = FirstSelectable;
            bottomSelectable.navigation = bottomNav;

            if (FirstSelectable != null)
            {
                Navigation firstNav = FirstSelectable.navigation;
                firstNav.mode = Navigation.Mode.Explicit;
                firstNav.selectOnUp = bottomSelectable;
                FirstSelectable.navigation = firstNav;
            }
        }

        internal static string FormatPercent(float normalized)
        {
            return $"{Mathf.RoundToInt(Mathf.Clamp01(normalized) * 100f)}%";
        }

        private static void SyncSlider(Slider slider, Text valueText, float value)
        {
            float clamped = Mathf.Clamp01(value);
            if (slider != null)
                slider.SetValueWithoutNotify(clamped);
            if (valueText != null)
                valueText.text = FormatPercent(clamped);
        }
    }

    /// <summary>
    /// Shared Bellwell Gothic UI chrome factory, color tokens, typography resolvers,
    /// zero-double-tint button styling, WCAG 2.1 contrast utilities, and reusable Audio Settings pane.
    /// </summary>
    public static class GothicUiChrome
    {
        // Canonical Bellwell Art Bible color tokens (design/art/art-bible.md Section 4 & 7)
        public static readonly Color Obsidian = new Color32(13, 10, 14, 255);
        public static readonly Color ObsidianPanel = new Color32(13, 10, 14, 244);
        public static readonly Color ObsidianInset = new Color32(9, 8, 12, 238);
        public static readonly Color Iron = new Color32(36, 30, 38, 255);
        public static readonly Color IronRim = new Color32(92, 82, 98, 255);
        public static readonly Color TarnishedGold = new Color32(176, 138, 64, 255);
        public static readonly Color BrightGold = new Color32(236, 190, 86, 255);
        public static readonly Color Bone = new Color32(226, 212, 184, 255);
        public static readonly Color BoneBright = new Color32(255, 244, 220, 255);
        public static readonly Color MutedAsh = new Color32(148, 156, 168, 255);
        public static readonly Color Crimson = new Color32(150, 16, 26, 255);
        public static readonly Color CrimsonHover = new Color32(110, 22, 30, 255);
        public static readonly Color CrimsonBright = new Color32(222, 40, 44, 255);
        public static readonly Color Ember = new Color32(224, 120, 40, 255);
        public static readonly Color ButtonNormalPlate = new Color32(27, 22, 30, 255);
        public static readonly Color ButtonHoverPlate = new Color32(56, 42, 26, 255);
        public static readonly Color ButtonPressedPlate = new Color32(96, 24, 30, 255);
        public static readonly Color Brutality = new Color32(242, 107, 108, 255);
        public static readonly Color Tactics = new Color32(184, 134, 247, 255);
        public static readonly Color Survival = new Color32(54, 240, 71, 255);

        // WCAG-calibrated button state colors:
        // Normal vs Highlighted/Selected >= 3.0:1 AND BoneBright label vs both states >= 4.5:1.
        private static readonly Color StandardHighlightPlate = new Color32(132, 98, 40, 255);
        private static readonly Color PrimaryNormalPlate = new Color32(34, 26, 20, 255);
        private static readonly Color PrimaryHighlightPlate = new Color32(142, 106, 44, 255);
        private static readonly Color DangerNormalPlate = new Color32(42, 16, 20, 255);
        private static readonly Color DangerHighlightPlate = new Color32(204, 34, 40, 255);
        private static readonly Color DisabledPlate = new Color32(34, 30, 36, 185);

        private static readonly Color StandardFrameTint = new Color32(224, 214, 198, 255);
        private static readonly Color DangerFrameTint = new Color32(255, 165, 165, 255);

        private static readonly string[] AllowedSerifFonts = { "Georgia", "Palatino Linotype", "Cambria" };
        private static readonly string[] AllowedMonoFonts = { "Consolas", "Courier New" };

        private static Font s_fallbackDisplayFont;
        private static Font s_fallbackBodyFont;
        private static Font s_fallbackMonoFont;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetStaticCache()
        {
            s_fallbackDisplayFont = null;
            s_fallbackBodyFont = null;
            s_fallbackMonoFont = null;
        }

        public static Font ResolveDisplayFont()
        {
            Font catalogFont = HudFontCatalog.LoadDisplayFont() ?? HudFontCatalog.LoadBodyFont();
            if (catalogFont != null)
                return catalogFont;

#if !UNITY_WEBGL
            if (s_fallbackDisplayFont == null)
                s_fallbackDisplayFont = Font.CreateDynamicFontFromOSFont(AllowedSerifFonts, 24);
#endif
            return s_fallbackDisplayFont;
        }

        public static Font ResolveBodyFont()
        {
            Font catalogFont = HudFontCatalog.LoadBodyFont() ?? HudFontCatalog.LoadDisplayFont();
            if (catalogFont != null)
                return catalogFont;

#if !UNITY_WEBGL
            if (s_fallbackBodyFont == null)
                s_fallbackBodyFont = Font.CreateDynamicFontFromOSFont(AllowedSerifFonts, 18);
#endif
            return s_fallbackBodyFont;
        }

        public static Font ResolveMonoFont()
        {
            Font catalogFont = HudFontCatalog.LoadMonoFont() ?? HudFontCatalog.LoadBodyFont();
            if (catalogFont != null)
                return catalogFont;

#if !UNITY_WEBGL
            if (s_fallbackMonoFont == null)
                s_fallbackMonoFont = Font.CreateDynamicFontFromOSFont(AllowedMonoFonts, 18);
#endif
            return s_fallbackMonoFont;
        }

        public static void ApplySafeButtonColors(
            Button button,
            Color normal,
            Color highlighted,
            Color pressed,
            Color disabled,
            float fadeDuration = 0.12f)
        {
            if (button == null)
                return;

            ApplySafeSelectableColors(button, normal, highlighted, pressed, disabled, fadeDuration);
        }

        public static void ApplyStandardGothicButton(Button button, bool isPrimary = false, bool isDanger = false)
        {
            if (button == null)
                return;

            Color normal;
            Color highlighted;
            Color pressed;

            if (isDanger)
            {
                normal = DangerNormalPlate;
                highlighted = DangerHighlightPlate;
                pressed = Crimson;
            }
            else if (isPrimary)
            {
                normal = PrimaryNormalPlate;
                highlighted = PrimaryHighlightPlate;
                pressed = ButtonPressedPlate;
            }
            else
            {
                normal = ButtonNormalPlate;
                highlighted = StandardHighlightPlate;
                pressed = ButtonPressedPlate;
            }

            ApplySafeButtonColors(button, normal, highlighted, pressed, DisabledPlate, 0.12f);

            Text label = button.GetComponentInChildren<Text>(true);
            if (label != null &&
                (ComputeContrastRatio(label.color, normal) < 4.5f ||
                 ComputeContrastRatio(label.color, highlighted) < 4.5f))
            {
                label.color = BoneBright;
            }
        }

        public static Button CreateGothicButton(
            Transform parent,
            string name,
            string label,
            Vector2 size,
            UnityAction onClick,
            bool isPrimary = false,
            bool isDanger = false,
            int fontSize = 24)
        {
            var buttonGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            buttonGo.transform.SetParent(parent, false);

            var rect = (RectTransform)buttonGo.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;

            var plateImage = buttonGo.GetComponent<Image>();
            plateImage.color = Color.white;
            plateImage.raycastTarget = true;

            var button = buttonGo.GetComponent<Button>();
            button.targetGraphic = plateImage;
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            ApplyStandardGothicButton(button, isPrimary, isDanger);

            var frameGo = new GameObject("Frame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(buttonGo.transform, false);
            Stretch((RectTransform)frameGo.transform);
            var frameImage = frameGo.GetComponent<Image>();
            Color frameTint = isDanger ? DangerFrameTint : (isPrimary ? Color.white : StandardFrameTint);
            ApplyNineSliceFrame(frameImage, frameTint, 7.2f, raycastTarget: false);
            frameImage.fillCenter = false;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(buttonGo.transform, false);
            var labelRect = (RectTransform)labelGo.transform;
            Stretch(labelRect);
            labelRect.offsetMin = new Vector2(18f, 4f);
            labelRect.offsetMax = new Vector2(-18f, -4f);

            var text = labelGo.GetComponent<Text>();
            text.font = ResolveDisplayFont();
            text.text = label ?? string.Empty;
            text.fontSize = Mathf.Max(16, fontSize);
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.lineSpacing = 1.2f;
            text.color = BoneBright;
            text.raycastTarget = false;
            AddDropShadow(labelGo, new Vector2(1.5f, -1.5f), 0.9f);

            button.onClick.AddListener(() =>
            {
                CombatAudioHub.Play(SfxId.UiConfirm);
                onClick?.Invoke();
            });

            return button;
        }

        public static void ApplyNineSliceFrame(
            Image image,
            Color tint,
            float pixelsPerUnitMultiplier = 2.0f,
            bool raycastTarget = false)
        {
            if (image == null)
                return;

            image.sprite = HudFontCatalog.LoadUiFrame9Slice();
            image.type = Image.Type.Sliced;
            image.fillCenter = true;
            image.pixelsPerUnitMultiplier = Mathf.Max(0.1f, pixelsPerUnitMultiplier);
            image.color = tint;
            image.raycastTarget = raycastTarget;
        }

        public static RectTransform CreateNineSliceCard(
            Transform parent,
            string name,
            Vector2 size,
            Color fillTint,
            Color frameTint,
            float ppuMultiplier = 2.0f,
            bool raycastTarget = false)
        {
            var cardGo = new GameObject(name, typeof(RectTransform), typeof(Image));
            cardGo.transform.SetParent(parent, false);

            var rect = (RectTransform)cardGo.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;

            var fillImage = cardGo.GetComponent<Image>();
            fillImage.color = fillTint;
            fillImage.raycastTarget = raycastTarget;

            var frameGo = new GameObject("Frame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(cardGo.transform, false);
            Stretch((RectTransform)frameGo.transform);

            var frameImage = frameGo.GetComponent<Image>();
            ApplyNineSliceFrame(frameImage, frameTint, ppuMultiplier, raycastTarget: false);
            frameImage.fillCenter = false;

            return rect;
        }

        public static RectTransform CreateHairlineDivider(
            Transform parent,
            string name,
            float width,
            Color color)
        {
            var ruleGo = new GameObject(name, typeof(RectTransform), typeof(Image));
            ruleGo.transform.SetParent(parent, false);

            var ruleRect = (RectTransform)ruleGo.transform;
            ruleRect.anchorMin = ruleRect.anchorMax = ruleRect.pivot = new Vector2(0.5f, 0.5f);
            ruleRect.sizeDelta = new Vector2(Mathf.Max(24f, width), 2f);

            var ruleImage = ruleGo.GetComponent<Image>();
            ruleImage.color = color;
            ruleImage.raycastTarget = false;

            // Crisp horizontal accent bar (zero 45-degree rotated squares).
            var tickGo = new GameObject("AccentTick", typeof(RectTransform), typeof(Image));
            tickGo.transform.SetParent(ruleGo.transform, false);

            var tickRect = (RectTransform)tickGo.transform;
            tickRect.anchorMin = tickRect.anchorMax = tickRect.pivot = new Vector2(0.5f, 0.5f);
            tickRect.sizeDelta = new Vector2(Mathf.Clamp(width * 0.22f, 20f, 64f), 4f);
            tickRect.localRotation = Quaternion.identity;

            var tickImage = tickGo.GetComponent<Image>();
            tickImage.color = Color.Lerp(color, BrightGold, 0.45f);
            tickImage.raycastTarget = false;

            return ruleRect;
        }

        public static RectTransform CreateKeycapBadge(
            Transform parent,
            string name,
            string keyText,
            float height = 28f,
            int fontSize = 18)
        {
            string safeText = string.IsNullOrEmpty(keyText) ? "?" : keyText;
            float clampedHeight = Mathf.Max(22f, height);
            float estimatedWidth = Mathf.Max(clampedHeight, safeText.Length * (fontSize * 0.62f) + 14f);

            var badgeGo = new GameObject(name, typeof(RectTransform), typeof(Image));
            badgeGo.transform.SetParent(parent, false);

            var badgeRect = (RectTransform)badgeGo.transform;
            badgeRect.anchorMin = badgeRect.anchorMax = badgeRect.pivot = new Vector2(0.5f, 0.5f);
            badgeRect.sizeDelta = new Vector2(Mathf.Ceil(estimatedWidth), clampedHeight);

            var rimImage = badgeGo.GetComponent<Image>();
            rimImage.color = TarnishedGold;
            rimImage.raycastTarget = false;

            var innerGo = new GameObject("InnerPlate", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(badgeGo.transform, false);
            var innerRect = (RectTransform)innerGo.transform;
            Stretch(innerRect);
            innerRect.offsetMin = new Vector2(2f, 2f);
            innerRect.offsetMax = new Vector2(-2f, -2f);

            var innerImage = innerGo.GetComponent<Image>();
            innerImage.color = Iron;
            innerImage.raycastTarget = false;

            var textGo = new GameObject("KeyText", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(innerGo.transform, false);
            Stretch((RectTransform)textGo.transform);

            var text = textGo.GetComponent<Text>();
            text.font = ResolveMonoFont();
            text.text = safeText;
            text.fontSize = Mathf.Max(14, fontSize);
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.color = BrightGold;
            text.raycastTarget = false;
            AddDropShadow(textGo, new Vector2(1f, -1f), 0.9f);

            return badgeRect;
        }

        public static float ComputeRelativeLuminance(Color c)
        {
            float r = LinearizeSrgbChannel(Mathf.Clamp01(c.r));
            float g = LinearizeSrgbChannel(Mathf.Clamp01(c.g));
            float b = LinearizeSrgbChannel(Mathf.Clamp01(c.b));
            return 0.2126f * r + 0.7152f * g + 0.0722f * b;
        }

        public static float ComputeContrastRatio(Color a, Color b)
        {
            float la = ComputeRelativeLuminance(a);
            float lb = ComputeRelativeLuminance(b);
            float lighter = la > lb ? la : lb;
            float darker = la > lb ? lb : la;
            return (lighter + 0.05f) / (darker + 0.05f);
        }

        public static AudioSettingsPanelHandle BuildAudioSettingsPane(
            Transform parent,
            string name = "AudioSettingsPane")
        {
            RectTransform card = CreateNineSliceCard(
                parent,
                name,
                new Vector2(640f, 556f),
                ObsidianPanel,
                Color.white,
                ppuMultiplier: 2.5f,
                raycastTarget: true);

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup));
            contentGo.transform.SetParent(card, false);
            var contentRect = (RectTransform)contentGo.transform;
            Stretch(contentRect);
            contentRect.offsetMin = new Vector2(28f, 24f);
            contentRect.offsetMax = new Vector2(-28f, -24f);

            var layout = contentGo.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(4, 4, 4, 4);
            layout.spacing = 10f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            CreatePaneHeader(contentRect, "CÀI ĐẶT ÂM THANH & TRỢ NĂNG");

            Slider masterSlider = CreateAudioSliderRow(
                contentRect,
                "MasterVolumeRow",
                "Âm lượng tổng",
                out Text masterValueText,
                v => AudioSettingsService.MasterVolume = v);

            Slider musicSlider = CreateAudioSliderRow(
                contentRect,
                "MusicVolumeRow",
                "Nhạc nền",
                out Text musicValueText,
                v => AudioSettingsService.MusicVolume = v);

            Slider sfxSlider = CreateAudioSliderRow(
                contentRect,
                "SfxVolumeRow",
                "Hiệu ứng chiến đấu",
                out Text sfxValueText,
                v => AudioSettingsService.SfxVolume = v);

            Slider uiSlider = CreateAudioSliderRow(
                contentRect,
                "UiVolumeRow",
                "Âm thanh giao diện",
                out Text uiValueText,
                v => AudioSettingsService.UiVolume = v);

            Slider ambienceSlider = CreateAudioSliderRow(
                contentRect,
                "AmbienceVolumeRow",
                "Không gian hầm ngục",
                out Text ambienceValueText,
                v => AudioSettingsService.AmbienceVolume = v);

            RectTransform divider = CreateHairlineDivider(contentRect, "SettingsDivider", 540f, TarnishedGold);
            var dividerLayout = divider.gameObject.AddComponent<LayoutElement>();
            dividerLayout.preferredHeight = 10f;

            Toggle muteToggle = CreateAudioToggleRow(
                contentRect,
                "MuteToggleRow",
                "Tắt tiếng",
                v => AudioSettingsService.IsMuted = v);

            Toggle monoToggle = CreateAudioToggleRow(
                contentRect,
                "MonoToggleRow",
                "Âm thanh Mono",
                v => AudioSettingsService.MonoDownmix = v);

            Toggle captionsToggle = CreateAudioToggleRow(
                contentRect,
                "CaptionsToggleRow",
                "Phụ đề âm thanh",
                v => AudioSettingsService.CaptionsEnabled = v);

            var resetHostGo = new GameObject("ResetButtonRow", typeof(RectTransform), typeof(LayoutElement));
            resetHostGo.transform.SetParent(contentRect, false);
            var resetHostRect = (RectTransform)resetHostGo.transform;
            resetHostRect.sizeDelta = new Vector2(0f, 56f);
            resetHostGo.GetComponent<LayoutElement>().preferredHeight = 56f;

            AudioSettingsPanelHandle handle = null;
            Button resetButton = CreateGothicButton(
                resetHostRect,
                "ResetDefaultsButton",
                "Khôi phục mặc định",
                new Vector2(300f, 48f),
                () =>
                {
                    bool wasPauseDucked = AudioSettingsService.IsPauseDucked;
                    AudioSettingsService.ResetDefaults(savePrefs: true);
                    if (wasPauseDucked)
                        AudioSettingsService.SetPauseDucked(true);
                    handle?.SyncFromService();
                },
                isPrimary: false,
                isDanger: false,
                fontSize: 20);

            handle = new AudioSettingsPanelHandle(
                card,
                masterSlider, masterValueText,
                musicSlider, musicValueText,
                sfxSlider, sfxValueText,
                uiSlider, uiValueText,
                ambienceSlider, ambienceValueText,
                muteToggle,
                monoToggle,
                captionsToggle,
                resetButton);

            WireVerticalNavigation(new Selectable[]
            {
                masterSlider,
                musicSlider,
                sfxSlider,
                uiSlider,
                ambienceSlider,
                muteToggle,
                monoToggle,
                captionsToggle,
                resetButton
            });

            handle.SyncFromService();

            var binder = card.gameObject.AddComponent<AudioSettingsPaneSync>();
            binder.Bind(handle);

            return handle;
        }

        private static void CreatePaneHeader(Transform parent, string title)
        {
            var headerGo = new GameObject("Header", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            headerGo.transform.SetParent(parent, false);
            var headerRect = (RectTransform)headerGo.transform;
            headerRect.sizeDelta = new Vector2(0f, 36f);
            headerGo.GetComponent<LayoutElement>().preferredHeight = 36f;

            var text = headerGo.GetComponent<Text>();
            text.font = ResolveDisplayFont();
            text.text = title;
            text.fontSize = 24;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = BrightGold;
            text.lineSpacing = 1.2f;
            text.raycastTarget = false;
            AddDropShadow(headerGo, new Vector2(1.5f, -1.5f), 0.9f);
        }

        private static Slider CreateAudioSliderRow(
            Transform parent,
            string rowName,
            string labelText,
            out Text valueText,
            Action<float> applyVolume)
        {
            var rowGo = new GameObject(rowName, typeof(RectTransform), typeof(LayoutElement));
            rowGo.transform.SetParent(parent, false);
            var rowRect = (RectTransform)rowGo.transform;
            rowRect.sizeDelta = new Vector2(0f, 38f);
            rowGo.GetComponent<LayoutElement>().preferredHeight = 38f;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(rowRect, false);
            var labelRect = (RectTransform)labelGo.transform;
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = new Vector2(0.42f, 1f);
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = new Vector2(-8f, 0f);

            var label = labelGo.GetComponent<Text>();
            label.font = ResolveBodyFont();
            label.text = labelText;
            label.fontSize = 19;
            label.fontStyle = FontStyle.Normal;
            label.alignment = TextAnchor.MiddleLeft;
            label.color = Bone;
            label.lineSpacing = 1.2f;
            label.raycastTarget = false;
            AddDropShadow(labelGo, new Vector2(1f, -1f), 0.85f);

            var sliderGo = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
            sliderGo.transform.SetParent(rowRect, false);
            var sliderRect = (RectTransform)sliderGo.transform;
            sliderRect.anchorMin = new Vector2(0.42f, 0.5f);
            sliderRect.anchorMax = new Vector2(0.84f, 0.5f);
            sliderRect.pivot = new Vector2(0.5f, 0.5f);
            sliderRect.sizeDelta = new Vector2(0f, 28f);

            // Track background (non-target static obsidian inset + iron rim)
            var trackGo = new GameObject("Background", typeof(RectTransform), typeof(Image));
            trackGo.transform.SetParent(sliderRect, false);
            var trackRect = (RectTransform)trackGo.transform;
            trackRect.anchorMin = new Vector2(0f, 0.5f);
            trackRect.anchorMax = new Vector2(1f, 0.5f);
            trackRect.sizeDelta = new Vector2(0f, 10f);
            var trackImg = trackGo.GetComponent<Image>();
            trackImg.color = Iron;
            trackImg.raycastTarget = true;

            var trackInsetGo = new GameObject("TrackInset", typeof(RectTransform), typeof(Image));
            trackInsetGo.transform.SetParent(trackRect, false);
            var trackInsetRect = (RectTransform)trackInsetGo.transform;
            Stretch(trackInsetRect);
            trackInsetRect.offsetMin = new Vector2(2f, 2f);
            trackInsetRect.offsetMax = new Vector2(-2f, -2f);
            var trackInsetImg = trackInsetGo.GetComponent<Image>();
            trackInsetImg.color = ObsidianInset;
            trackInsetImg.raycastTarget = false;

            var fillAreaGo = new GameObject("Fill Area", typeof(RectTransform));
            fillAreaGo.transform.SetParent(sliderRect, false);
            var fillAreaRect = (RectTransform)fillAreaGo.transform;
            fillAreaRect.anchorMin = new Vector2(0f, 0.5f);
            fillAreaRect.anchorMax = new Vector2(1f, 0.5f);
            fillAreaRect.sizeDelta = new Vector2(-12f, 6f);

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(fillAreaRect, false);
            var fillRect = (RectTransform)fillGo.transform;
            Stretch(fillRect);
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.color = TarnishedGold;
            fillImg.raycastTarget = false;

            var handleAreaGo = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleAreaGo.transform.SetParent(sliderRect, false);
            var handleAreaRect = (RectTransform)handleAreaGo.transform;
            Stretch(handleAreaRect);
            handleAreaRect.offsetMin = new Vector2(8f, 0f);
            handleAreaRect.offsetMax = new Vector2(-8f, 0f);

            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(handleAreaRect, false);
            var handleRect = (RectTransform)handleGo.transform;
            // Slider stretches handleRect vertically across handleAreaRect (28px); -4px yields a crisp 16x24px knob.
            handleRect.sizeDelta = new Vector2(16f, -4f);
            var handleImg = handleGo.GetComponent<Image>();
            handleImg.color = Color.white;
            handleImg.raycastTarget = true;

            var valueGo = new GameObject("ValueText", typeof(RectTransform), typeof(Text));
            valueGo.transform.SetParent(rowRect, false);
            var valueRect = (RectTransform)valueGo.transform;
            valueRect.anchorMin = new Vector2(0.86f, 0f);
            valueRect.anchorMax = new Vector2(1f, 1f);
            valueRect.offsetMin = Vector2.zero;
            valueRect.offsetMax = Vector2.zero;

            var readout = valueGo.GetComponent<Text>();
            readout.font = ResolveMonoFont();
            readout.text = "100%";
            readout.fontSize = 18;
            readout.fontStyle = FontStyle.Bold;
            readout.alignment = TextAnchor.MiddleRight;
            readout.color = BrightGold;
            readout.raycastTarget = false;
            AddDropShadow(valueGo, new Vector2(1f, -1f), 0.85f);
            valueText = readout;

            // Default UGUI Slider (0..1, wholeNumbers=false) steps by 0.1f (10%) on keyboard/gamepad Left/Right.
            var slider = sliderGo.GetComponent<Slider>();
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;
            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handleImg;
            ApplySafeSelectableColors(
                slider,
                TarnishedGold,
                BrightGold,
                BoneBright,
                MutedAsh,
                0.1f);

            slider.onValueChanged.AddListener(v =>
            {
                float clamped = Mathf.Clamp01(v);
                readout.text = AudioSettingsPanelHandle.FormatPercent(clamped);
                applyVolume?.Invoke(clamped);
                CombatAudioHub.Play(SfxId.UiHover);
            });

            return slider;
        }

        private static Toggle CreateAudioToggleRow(
            Transform parent,
            string rowName,
            string labelText,
            Action<bool> applyToggle)
        {
            var rowGo = new GameObject(rowName, typeof(RectTransform), typeof(LayoutElement));
            rowGo.transform.SetParent(parent, false);
            var rowRect = (RectTransform)rowGo.transform;
            rowRect.sizeDelta = new Vector2(0f, 36f);
            rowGo.GetComponent<LayoutElement>().preferredHeight = 36f;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(rowRect, false);
            var labelRect = (RectTransform)labelGo.transform;
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = new Vector2(0.75f, 1f);
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;

            var label = labelGo.GetComponent<Text>();
            label.font = ResolveBodyFont();
            label.text = labelText;
            label.fontSize = 19;
            label.fontStyle = FontStyle.Normal;
            label.alignment = TextAnchor.MiddleLeft;
            label.color = Bone;
            label.lineSpacing = 1.2f;
            label.raycastTarget = false;
            AddDropShadow(labelGo, new Vector2(1f, -1f), 0.85f);

            var toggleGo = new GameObject("Toggle", typeof(RectTransform), typeof(Toggle));
            toggleGo.transform.SetParent(rowRect, false);
            var toggleRect = (RectTransform)toggleGo.transform;
            toggleRect.anchorMin = new Vector2(1f, 0.5f);
            toggleRect.anchorMax = new Vector2(1f, 0.5f);
            toggleRect.pivot = new Vector2(1f, 0.5f);
            toggleRect.anchoredPosition = Vector2.zero;
            toggleRect.sizeDelta = new Vector2(32f, 32f);

            var bgGo = new GameObject("Background", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(toggleRect, false);
            Stretch((RectTransform)bgGo.transform);
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.color = Color.white;
            bgImg.raycastTarget = true;

            var borderGo = new GameObject("Border", typeof(RectTransform), typeof(Image));
            borderGo.transform.SetParent(bgGo.transform, false);
            Stretch((RectTransform)borderGo.transform);
            var borderImg = borderGo.GetComponent<Image>();
            ApplyNineSliceFrame(borderImg, TarnishedGold, 8.0f, raycastTarget: false);
            borderImg.fillCenter = false;

            var checkGo = new GameObject("Checkmark", typeof(RectTransform), typeof(Image));
            checkGo.transform.SetParent(bgGo.transform, false);
            var checkRect = (RectTransform)checkGo.transform;
            Stretch(checkRect);
            checkRect.offsetMin = new Vector2(7f, 7f);
            checkRect.offsetMax = new Vector2(-7f, -7f);
            var checkImg = checkGo.GetComponent<Image>();
            checkImg.color = BrightGold;
            checkImg.raycastTarget = false;

            var toggle = toggleGo.GetComponent<Toggle>();
            toggle.targetGraphic = bgImg;
            toggle.graphic = checkImg;
            ApplySafeSelectableColors(
                toggle,
                new Color32(46, 40, 52, 255),
                StandardHighlightPlate,
                ButtonPressedPlate,
                DisabledPlate,
                0.1f);

            toggle.onValueChanged.AddListener(isOn =>
            {
                applyToggle?.Invoke(isOn);
                CombatAudioHub.Play(SfxId.UiConfirm);
            });

            return toggle;
        }

        private static void WireVerticalNavigation(Selectable[] chain)
        {
            if (chain == null || chain.Length == 0)
                return;

            for (int i = 0; i < chain.Length; i++)
            {
                Selectable current = chain[i];
                if (current == null)
                    continue;

                var nav = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = i > 0 ? chain[i - 1] : chain[chain.Length - 1],
                    selectOnDown = i < chain.Length - 1 ? chain[i + 1] : chain[0]
                };
                current.navigation = nav;
            }
        }

        private static void ApplySafeSelectableColors(
            Selectable selectable,
            Color normal,
            Color highlighted,
            Color pressed,
            Color disabled,
            float fadeDuration)
        {
            if (selectable == null)
                return;

            if (selectable.targetGraphic != null)
                selectable.targetGraphic.color = Color.white;

            selectable.transition = Selectable.Transition.ColorTint;
            ColorBlock colors = selectable.colors;
            colors.normalColor = normal;
            colors.highlightedColor = highlighted;
            colors.selectedColor = highlighted;
            colors.pressedColor = pressed;
            colors.disabledColor = disabled;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = Mathf.Max(0f, fadeDuration);
            selectable.colors = colors;
        }

        private static float LinearizeSrgbChannel(float channel)
        {
            return channel <= 0.04045f
                ? channel / 12.92f
                : Mathf.Pow((channel + 0.055f) / 1.055f, 2.4f);
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void AddDropShadow(GameObject target, Vector2 distance, float alpha)
        {
            if (target == null)
                return;

            var shadow = target.GetComponent<Shadow>() ?? target.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, alpha);
            shadow.effectDistance = distance;
        }

        private sealed class AudioSettingsPaneSync : MonoBehaviour
        {
            private AudioSettingsPanelHandle _handle;
            private bool _subscribed;

            public void Bind(AudioSettingsPanelHandle handle)
            {
                _handle = handle;
                if (isActiveAndEnabled)
                    Subscribe();
            }

            private void OnEnable()
            {
                Subscribe();
                _handle?.SyncFromService();
            }

            private void OnDisable()
            {
                Unsubscribe();
            }

            private void OnDestroy()
            {
                Unsubscribe();
            }

            private void Subscribe()
            {
                if (_subscribed)
                    return;
                _subscribed = true;
                AudioSettingsService.OnSettingsChanged += HandleSettingsChanged;
            }

            private void Unsubscribe()
            {
                if (!_subscribed)
                    return;
                _subscribed = false;
                AudioSettingsService.OnSettingsChanged -= HandleSettingsChanged;
            }

            private void HandleSettingsChanged()
            {
                _handle?.SyncFromService();
            }
        }
    }
}
