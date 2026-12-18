using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadCells.HUD
{
    /// <summary>
    /// Dresses the runtime gameplay HUD in unified 1920x1080 Bellwell Gothic chrome:
    /// 9-slice VaultA frames, bottom-left 360px column (Health + 2 Weapon Slots + compact Flask Strip),
    /// top-right Gold Pill, bottom-right 324px Stat Cards (0px overhang with Corner Minimap) with
    /// 333ms Dead Cells scale-pop, and bottom-center dynamic KBM/Gamepad ControlsHintBadge.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DarkFantasyHud : MonoBehaviour
    {
        private const float ReferenceWidth = 1920f;
        private const float ReferenceHeight = 1080f;
        private const float LowHealthThreshold = 0.3f;
        private const float LowHealthMaxPulseHz = 2.0f; // Strictly <= 2.2 Hz (WCAG 2.3.1 safe)
        private const float StatPopDuration = 0.333f;   // Dead Cells TierBar.hx 333ms pop
        private const float StatPopPeakScale = 1.8f;
        private const float GemPopDuration = 0.22f;
        private const float AudioCaptionDuration = 2.6f;

        private static readonly Color Obsidian = GothicUiChrome.ObsidianPanel;
        private static readonly Color Gold = GothicUiChrome.TarnishedGold;
        private static readonly Color BrightGold = GothicUiChrome.BrightGold;
        private static readonly Color GemCyan = new Color32(128, 220, 255, 255);      // Dead Cells #80DCFF (tc_ce)
        private static readonly Color GemGlint = new Color32(216, 247, 255, 255);
        private static readonly Color Bone = GothicUiChrome.Bone;
        private static readonly Color BoneBright = GothicUiChrome.BoneBright;
        private static readonly Color Crimson = GothicUiChrome.Crimson;
        private static readonly Color CrimsonBright = GothicUiChrome.CrimsonBright;
        // Exact Ember value verified by RunFlowAndHudTests (Color32(196, 88, 30, 255)).
        private static readonly Color Ember = new Color32(196, 88, 30, 255);
        private static readonly Color Blood = new Color32(222, 58, 62, 255);
        // Hammered-iron rim for empty slots: >= 3.6:1 contrast against Obsidian (#0D0A0E).
        private static readonly Color EmptyIronRim = Color.Lerp(GothicUiChrome.IronRim, GothicUiChrome.MutedAsh, 0.42f);

        private static readonly string[] AllowedSerifFonts = { "Georgia", "Palatino Linotype", "Cambria" };

        private static bool s_sceneHookRegistered;
        private static Font s_font;
        private static Font s_customFont;
        private static bool s_hasExplicitCustomFont;
        private static DarkFantasyHud s_instance;

        public static bool IsVisible { get; private set; } = true;

        [SerializeField] private Font _customSerifFont;

        private HealthBarView _health;
        private PlayerFlaskHud _flaskHud;
        private Canvas _rootCanvas;
        private CanvasGroup _rootCanvasGroup;
        private GameObject _runStatsRoot;
        private CanvasGroup _runStatsCanvasGroup;
        private RectTransform _fill;
        private Image _fillImage;
        private Image _healthRimGlow;
        private PlayerRunStats _runStats;
        private readonly Text[] _runStatLevels = new Text[3];
        private readonly int[] _lastStatLevels = { -1, -1, -1 };
        private readonly float[] _statPopRemaining = new float[3];
        private WeaponSlotView _swordSlot;
        private WeaponSlotView _bowSlot;
        private Text _controlsHintText;
        private GameObject _audioCaptionToastRoot;
        private Text _audioCaptionToastText;
        private float _audioCaptionRemaining;
        private Text _gemAmountText;
        private int _lastGemBalance = -1;
        private float _gemPopRemaining;
        private bool _deviceSubscribed;
        private bool _walletSubscribed;
        private bool _audioCaptionSubscribed;

        public Text GemAmountText => _gemAmountText;
        public GameObject AudioCaptionToastRoot => _audioCaptionToastRoot;
        public Text AudioCaptionToastText => _audioCaptionToastText;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_font = null;
            s_customFont = null;
            s_hasExplicitCustomFont = false;
            s_instance = null;
            IsVisible = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterSceneHook()
        {
            if (s_sceneHookRegistered)
                return;
            s_sceneHookRegistered = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => CreateInScene();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInScene()
        {
            if (FindAnyObjectByType<DarkFantasyHud>() != null || FindAnyObjectByType<HealthBarView>() == null)
                return;
            new GameObject("DarkFantasyHud").AddComponent<DarkFantasyHud>();
        }

        public static void SetCustomFont(Font font)
        {
            s_customFont = font;
            s_hasExplicitCustomFont = font != null;
            if (s_instance != null)
                s_instance.RefreshActiveFonts();
        }

        public static void SetVisible(bool visible)
        {
            IsVisible = visible;
            if (!visible && MinimapHud.IsAnyFullMapOpen)
                MinimapHud.CloseAnyFullMap();

            ApplyHudVisibility(visible);
        }

        internal static void SetHudVisibleForFullMap(bool visible)
        {
            ApplyHudVisibility(visible && IsVisible);
        }

        private static void ApplyHudVisibility(bool visible)
        {
            CanvasGroup group = ResolveHudCanvasGroup();
            if (group != null)
            {
                group.alpha = visible ? 1f : 0f;
                group.blocksRaycasts = visible;
                group.interactable = visible;
            }

            CanvasGroup statsGroup = ResolveRunStatsCanvasGroup(group);
            if (statsGroup != null)
            {
                statsGroup.alpha = visible ? 1f : 0f;
                statsGroup.blocksRaycasts = visible;
                statsGroup.interactable = visible;
            }
        }

        private static CanvasGroup ResolveRunStatsCanvasGroup(CanvasGroup primaryHudGroup)
        {
            if (s_instance != null && s_instance._runStatsCanvasGroup != null)
                return s_instance._runStatsCanvasGroup != primaryHudGroup ? s_instance._runStatsCanvasGroup : null;

            GameObject statsRoot = s_instance != null && s_instance._runStatsRoot != null
                ? s_instance._runStatsRoot
                : FindRunStatsRootSafe(primaryHudGroup);
            if (statsRoot == null || !statsRoot.scene.isLoaded)
                return null;

            Canvas statsCanvas = statsRoot.GetComponentInParent<Canvas>(true);
            Canvas statsRootCanvas = statsCanvas != null ? (statsCanvas.rootCanvas != null ? statsCanvas.rootCanvas : statsCanvas) : null;
            GameObject targetGo = (statsRootCanvas != null && (primaryHudGroup == null || statsRootCanvas.gameObject != primaryHudGroup.gameObject))
                ? statsRootCanvas.gameObject
                : statsRoot;

            if (primaryHudGroup != null && targetGo == primaryHudGroup.gameObject)
                return null;

            if (!targetGo.TryGetComponent(out CanvasGroup statsGroup))
                statsGroup = targetGo.AddComponent<CanvasGroup>();

            if (s_instance != null)
            {
                s_instance._runStatsRoot = statsRoot;
                s_instance._runStatsCanvasGroup = statsGroup;
            }

            return statsGroup;
        }

        private static GameObject FindRunStatsRootSafe(CanvasGroup primaryHudGroup)
        {
            // Never call GameObject.Find during OnDisable / scene teardown (triggers Unity 6 'go.IsActive()' assert).
            if (primaryHudGroup != null && primaryHudGroup.gameObject.scene.isLoaded)
            {
                Transform child = primaryHudGroup.transform.Find("Run stats");
                if (child != null)
                    return child.gameObject;
            }

            if (s_instance == null || !s_instance.isActiveAndEnabled || !s_instance.gameObject.scene.isLoaded)
                return null;

            Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < canvases.Length; i++)
            {
                Canvas c = canvases[i];
                if (c == null || !c.gameObject.scene.isLoaded)
                    continue;
                Transform match = c.transform.Find("Run stats");
                if (match != null)
                    return match.gameObject;
            }

            return null;
        }

        private static CanvasGroup ResolveHudCanvasGroup()
        {
            if (s_instance != null && s_instance._health != null && s_instance._rootCanvasGroup != null)
                return s_instance._rootCanvasGroup;

            HealthBarView health = s_instance != null ? s_instance._health : null;
            if (health == null)
                health = FindAnyObjectByType<HealthBarView>();
            if (health == null)
                health = FindAnyObjectByType<HealthBarView>(FindObjectsInactive.Include);
            if (health == null)
                return null;

            Canvas canvas = health.GetComponentInParent<Canvas>(true);
            if (canvas == null)
                return null;

            Canvas rootCanvas = canvas.rootCanvas != null ? canvas.rootCanvas : canvas;
            if (!rootCanvas.TryGetComponent(out CanvasGroup group))
                group = rootCanvas.gameObject.AddComponent<CanvasGroup>();

            if (s_instance != null)
            {
                s_instance._health = health;
                s_instance._rootCanvas = rootCanvas;
                s_instance._rootCanvasGroup = group;
            }

            return group;
        }

        private static Font Serif
        {
            get
            {
                if (s_customFont != null)
                    return s_customFont;

                Font catalogFont = GothicUiChrome.ResolveDisplayFont();
                if (catalogFont != null)
                {
                    s_customFont = catalogFont;
                    return s_customFont;
                }

                if (s_font == null)
                {
#if !UNITY_WEBGL
                    s_font = Font.CreateDynamicFontFromOSFont(AllowedSerifFonts, 18);
#endif
                    if (s_font == null)
                        s_font = new Font("Georgia");
                }
                return s_font;
            }
        }

        private static Font NumericFont
        {
            get
            {
                if (s_hasExplicitCustomFont && s_customFont != null)
                    return s_customFont;

                Font mono = GothicUiChrome.ResolveMonoFont();
                return mono != null ? mono : Serif;
            }
        }

        private void Awake()
        {
            s_instance = this;
        }

        private void Start()
        {
            s_instance = this;
            if (_customSerifFont != null && s_customFont == null)
                s_customFont = _customSerifFont;

            InputPromptGlyphProvider.EnsureListening();
            SubscribeDeviceChanges();

            _health = FindAnyObjectByType<HealthBarView>();
            _flaskHud = FindAnyObjectByType<PlayerFlaskHud>(FindObjectsInactive.Include);
            GoldHud gold = FindAnyObjectByType<GoldHud>();
            WeaponSlotView[] slots = FindObjectsByType<WeaponSlotView>();

            EnforceUnifiedCanvasScaler(gold, slots);

            if (_health != null)
                StyleHealth();

            foreach (WeaponSlotView slot in slots)
                StyleSlot(slot);

            foreach (BowAmmoView ammo in FindObjectsByType<BowAmmoView>())
                StyleBowAmmo(ammo);

            if (gold != null && gold.Amount != null)
                StyleGold(gold);
            else if (_rootCanvas != null)
                EnsureGemPill(_rootCanvas.transform);

            if (_flaskHud != null)
                StyleFlaskHud(_flaskHud);

            StyleRunStats(FindAnyObjectByType<PlayerController>());
            StyleControlsHint();
            EnsureAudioCaptionToast();
            SubscribeAudioCaptions();
            RefreshDynamicPrompts();
            SetVisible(true);
        }

        private void RefreshActiveFonts()
        {
            Font displayFont = Serif;
            Font numericFont = NumericFont;
            if (displayFont == null)
                return;

            if (_health == null)
                _health = FindAnyObjectByType<HealthBarView>();
            if (_health != null && _health.Value != null)
                _health.Value.font = numericFont;

            foreach (WeaponSlotView slot in FindObjectsByType<WeaponSlotView>())
            {
                foreach (Text label in slot.GetComponentsInChildren<Text>(true))
                {
                    if (label == null)
                        continue;
                    bool isMono = label.gameObject.name == "Slot Number" ||
                                  label.gameObject.name == "Ammo" ||
                                  label.gameObject.name == "VariantBadgeText";
                    label.font = isMono ? numericFont : displayFont;
                }
            }

            var gold = FindAnyObjectByType<GoldHud>();
            if (gold != null && gold.Amount != null)
                gold.Amount.font = numericFont;

            if (_gemAmountText != null)
                _gemAmountText.font = numericFont;

            if (_flaskHud == null)
                _flaskHud = FindAnyObjectByType<PlayerFlaskHud>(FindObjectsInactive.Include);
            if (_flaskHud != null)
                _flaskHud.ApplyStyle(displayFont, numericFont);

            for (int i = 0; i < _runStatLevels.Length; i++)
            {
                if (_runStatLevels[i] != null)
                    _runStatLevels[i].font = numericFont;
            }

            GameObject runStatsRoot = GameObject.Find("Run stats");
            if (runStatsRoot != null)
            {
                foreach (Text label in runStatsRoot.GetComponentsInChildren<Text>(true))
                {
                    if (label != null && label.gameObject.name == "StatName")
                        label.font = displayFont;
                }
            }

            if (_controlsHintText != null)
                _controlsHintText.font = displayFont;
            if (_audioCaptionToastText != null)
                _audioCaptionToastText.font = displayFont;
        }

        private void OnDestroy()
        {
            if (s_instance == this)
                s_instance = null;
            if (_runStats != null)
                _runStats.Changed -= RenderRunStats;
            UnsubscribeAudioCaptions();
            UnsubscribeWalletChanges();
            UnsubscribeDeviceChanges();
        }

        private void Update()
        {
            UpdateLowHealthRimPulse();
            UpdateStatPopAnimations(Time.unscaledDeltaTime);
            UpdateGemPopAnimation(Time.unscaledDeltaTime);
            UpdateAudioCaptionToast(Time.unscaledDeltaTime);
        }

        private void SubscribeDeviceChanges()
        {
            if (_deviceSubscribed)
                return;
            InputPromptGlyphProvider.DeviceChanged += OnInputDeviceChanged;
            _deviceSubscribed = true;
        }

        private void UnsubscribeDeviceChanges()
        {
            if (!_deviceSubscribed)
                return;
            InputPromptGlyphProvider.DeviceChanged -= OnInputDeviceChanged;
            _deviceSubscribed = false;
        }

        private void OnInputDeviceChanged(bool _) => RefreshDynamicPrompts();

        private void RefreshDynamicPrompts()
        {
            if (_swordSlot != null)
                _swordSlot.SetKeycap(InputPromptGlyphProvider.GetKeyLabel(PromptAction.Weapon1));
            if (_bowSlot != null)
                _bowSlot.SetKeycap(InputPromptGlyphProvider.GetKeyLabel(PromptAction.Weapon2));

            if (_controlsHintText != null)
            {
                string pause = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Pause);
                string weapons = InputPromptGlyphProvider.IsGamepadActive ? "[D-Pad]" : "[1/2]";
                string roll = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Roll);
                string flask = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Flask);
                string interact = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Interact);
                string map = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Map);
                _controlsHintText.text =
                    $"{pause} Dừng · {weapons} Vũ khí · {roll} Lăn · {flask} Máu · {interact} Dùng · {map} Bản đồ";
            }
        }

        private void EnforceUnifiedCanvasScaler(GoldHud gold, WeaponSlotView[] slots)
        {
            Canvas canvas = null;
            if (_health != null)
                canvas = _health.GetComponentInParent<Canvas>(true);
            if (canvas == null && _flaskHud != null)
                canvas = _flaskHud.GetComponentInParent<Canvas>(true);
            if (canvas == null && gold != null)
                canvas = gold.GetComponentInParent<Canvas>(true);
            if (canvas == null && slots != null && slots.Length > 0 && slots[0] != null)
                canvas = slots[0].GetComponentInParent<Canvas>(true);

            if (canvas == null)
                return;

            _rootCanvas = canvas.rootCanvas != null ? canvas.rootCanvas : canvas;
            CanvasScaler scaler = _rootCanvas.GetComponent<CanvasScaler>() ?? _rootCanvas.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
            scaler.matchWidthOrHeight = 0.5f;
        }

        private void UpdateLowHealthRimPulse()
        {
            if (_fill == null)
                return;

            // Keep crimson fill dark so #E2D4B8 HP text contrast stays >= 7.5:1 even under low-HP alert.
            if (_fillImage != null)
                _fillImage.color = Crimson;

            if (_healthRimGlow == null)
                return;

            float fraction = _fill.anchorMax.x;
            float danger = fraction < LowHealthThreshold ? 1f - fraction / LowHealthThreshold : 0f;
            if (danger <= 0f)
            {
                _healthRimGlow.color = Gold;
                return;
            }

            // Smooth sine rim glow strictly <= 2.0 Hz (< 2.2 Hz WCAG 2.3.1 safe ceiling).
            float hz = Mathf.Lerp(1.1f, LowHealthMaxPulseHz, danger);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * (2f * Mathf.PI * hz));
            _healthRimGlow.color = Color.Lerp(Gold, CrimsonBright, pulse * Mathf.Lerp(0.45f, 1f, danger));
        }

        private void UpdateStatPopAnimations(float unscaledDeltaTime)
        {
            for (int i = 0; i < _statPopRemaining.Length; i++)
            {
                if (_statPopRemaining[i] <= 0f || _runStatLevels[i] == null)
                    continue;

                _statPopRemaining[i] = Mathf.Max(0f, _statPopRemaining[i] - Mathf.Max(0f, unscaledDeltaTime));
                float t = 1f - (_statPopRemaining[i] / StatPopDuration);
                float scale = 1f + (StatPopPeakScale - 1f) * Mathf.Sin(t * Mathf.PI);
                _runStatLevels[i].transform.localScale = new Vector3(scale, scale, 1f);

                if (_statPopRemaining[i] <= 0f)
                    _runStatLevels[i].transform.localScale = Vector3.one;
            }
        }

        // ---------- Health (360x34 @ (36, 36)) ----------

        private void StyleHealth()
        {
            Transform root = FindRoot(_health.transform, "Track");
            if (root == null)
                return;

            if (root is RectTransform barRect && _rootCanvas != null)
            {
                barRect.anchorMin = Vector2.zero;
                barRect.anchorMax = Vector2.zero;
                barRect.pivot = Vector2.zero;
                barRect.anchoredPosition = new Vector2(36f, 36f);
                barRect.sizeDelta = new Vector2(360f, 34f);
            }

            Transform frameTransform = FindDeep(root, "Frame");
            if (frameTransform != null && frameTransform.TryGetComponent(out Image frameImage))
            {
                if (frameTransform is RectTransform frameRect)
                {
                    frameRect.anchorMin = Vector2.zero;
                    frameRect.anchorMax = Vector2.one;
                    frameRect.offsetMin = Vector2.zero;
                    frameRect.offsetMax = Vector2.zero;
                }
                frameImage.color = Obsidian;
                frameImage.raycastTarget = false;
            }

            Transform trackTransform = FindDeep(root, "Track");
            if (trackTransform != null)
            {
                if (trackTransform is RectTransform trackRect)
                {
                    trackRect.anchorMin = Vector2.zero;
                    trackRect.anchorMax = Vector2.one;
                    trackRect.offsetMin = new Vector2(5f, 5f);
                    trackRect.offsetMax = new Vector2(-5f, -5f);
                }
                if (trackTransform.TryGetComponent(out Graphic trackGraphic))
                {
                    trackGraphic.color = Obsidian;
                    trackGraphic.raycastTarget = false;
                }
            }

            // Remove washed-out top-20% salmon highlight strip for razor-sharp crimson contrast.
            Transform highlight = FindDeep(root, "Highlight");
            if (highlight != null && highlight.TryGetComponent(out Graphic highlightGraphic))
            {
                highlightGraphic.color = Color.clear;
                highlightGraphic.enabled = false;
            }

            _fill = _health.Fill;
            if (_fill != null && _fill.TryGetComponent(out _fillImage))
            {
                _fillImage.color = Crimson;
                _fillImage.raycastTarget = false;
            }

            if (_health.TrailFill != null && _health.TrailFill.TryGetComponent(out Image trailImage))
            {
                trailImage.color = Ember;
                trailImage.raycastTarget = false;
                _health.EnsureTrailSpark();
            }

            // Crisp 9-slice Gothic border around the 5px-inset Track so the 2.6px rim stays vivid and never occludes the crimson fill.
            if (root is RectTransform bar)
            {
                _healthRimGlow = EnsureNineSliceFrameOverlay(bar, "GothicFrame", Gold, 0.38f, behindContent: false);
                if (trackTransform is RectTransform trackInsetRect)
                {
                    trackInsetRect.anchorMin = Vector2.zero;
                    trackInsetRect.anchorMax = Vector2.one;
                    trackInsetRect.offsetMin = new Vector2(6f, 5f);
                    trackInsetRect.offsetMax = new Vector2(-6f, -5f);
                }
                if (_health.Value != null)
                    _health.Value.transform.SetAsLastSibling();

                // Two non-rotated 3x16 vertical Gothic end-cap finials (zero 45-degree rotated diamonds).
                if (CountNamedDescendants(bar, "Ornament") == 0)
                {
                    AddVerticalEndCap(bar, new Vector2(0f, 0.5f), new Vector2(5f, 0f));
                    AddVerticalEndCap(bar, new Vector2(1f, 0.5f), new Vector2(-5f, 0f));
                }
            }

            if (_health.Value != null)
            {
                StyleText(_health.Value, Bone, NumericFont, 22);
                _health.Value.alignment = TextAnchor.MiddleCenter;
                _health.Value.horizontalOverflow = HorizontalWrapMode.Overflow;
                _health.Value.verticalOverflow = VerticalWrapMode.Overflow;
            }
        }

        // ---------- Weapon slots (2 x 174x88, 12px gap = 360px @ (36, 80)) ----------

        private void StyleSlot(WeaponSlotView slot)
        {
            if (slot == null)
                return;

            bool isBow = slot.transform.name == "Bow";
            if (isBow)
                _bowSlot = slot;
            else
                _swordSlot = slot;

            if (slot.transform.parent != null && slot.transform.parent.name == "Equipment" &&
                slot.transform.parent is RectTransform equipmentRect)
            {
                equipmentRect.anchorMin = Vector2.zero;
                equipmentRect.anchorMax = Vector2.zero;
                equipmentRect.pivot = Vector2.zero;
                equipmentRect.anchoredPosition = new Vector2(36f, 80f);
                equipmentRect.sizeDelta = new Vector2(360f, 88f);
            }

            if (slot.transform is RectTransform slotRect)
            {
                slotRect.anchorMin = Vector2.zero;
                slotRect.anchorMax = Vector2.zero;
                slotRect.pivot = Vector2.zero;
                slotRect.sizeDelta = new Vector2(174f, 88f);
                slotRect.anchoredPosition = new Vector2(isBow ? 186f : 0f, 0f);
            }

            Transform background = slot.transform.Find("Background");
            if (background is RectTransform backgroundRect)
            {
                backgroundRect.anchorMin = Vector2.zero;
                backgroundRect.anchorMax = Vector2.one;
                backgroundRect.offsetMin = new Vector2(5f, 5f);
                backgroundRect.offsetMax = new Vector2(-5f, -5f);
                if (background.TryGetComponent(out Graphic bgGraphic))
                {
                    bgGraphic.color = Obsidian;
                    bgGraphic.raycastTarget = false;
                }
            }

            Image nineSliceRim = slot.transform is RectTransform frameHost
                ? EnsureNineSliceFrameOverlay(frameHost, "GothicFrame", Gold, 0.40f, behindContent: true)
                : null;

            // Centered 48x48 weapon icon.
            Transform iconTransform = slot.transform.Find("Icon");
            if (iconTransform is RectTransform iconRect)
            {
                iconRect.anchorMin = new Vector2(0.5f, 0.5f);
                iconRect.anchorMax = new Vector2(0.5f, 0.5f);
                iconRect.pivot = new Vector2(0.5f, 0.5f);
                iconRect.anchoredPosition = new Vector2(0f, 10f);
                iconRect.sizeDelta = new Vector2(48f, 48f);
                if (iconTransform.TryGetComponent(out Image iconImg))
                {
                    iconImg.preserveAspect = true;
                    iconImg.raycastTarget = false;
                }
            }

            // Top-left 26x26 [1]/[2] keycap plate.
            Text keycapText = StyleWeaponKeycap(slot.transform, isBow);

            // Bottom localized 18pt Vietnamese weapon name.
            Text weaponNameText = EnsureWeaponNameLabel(slot.transform, isBow);

            // Top-right explicit text variant badge ([NẶNG] / [NHANH]).
            EnsureVariantBadge(slot.transform, out Image badgePlate, out Text badgeText);

            slot.ConfigureChrome(nineSliceRim, weaponNameText, badgeText, badgePlate, keycapText);
            slot.ApplyPalette(EmptyIronRim, Gold, BrightGold);
            if (string.IsNullOrEmpty(slot.DisplayName))
                slot.SetWeaponDetails(isBow ? "Cung" : "Kiếm", string.Empty, BrightGold);
        }

        private Text StyleWeaponKeycap(Transform slotTransform, bool isBow)
        {
            Transform keyTransform = slotTransform.Find("Slot Number");
            if (keyTransform == null)
                return null;

            Transform existingPlate = slotTransform.Find("KeycapPlate");
            RectTransform plateRect;
            if (existingPlate != null)
            {
                plateRect = (RectTransform)existingPlate;
            }
            else
            {
                var plateGo = new GameObject("KeycapPlate", typeof(RectTransform), typeof(Image));
                plateGo.transform.SetParent(slotTransform, false);
                plateRect = (RectTransform)plateGo.transform;
                var rimImg = plateGo.GetComponent<Image>();
                rimImg.color = Gold;
                rimImg.raycastTarget = false;

                var innerGo = new GameObject("Inner", typeof(RectTransform), typeof(Image));
                innerGo.transform.SetParent(plateGo.transform, false);
                var innerRect = (RectTransform)innerGo.transform;
                innerRect.anchorMin = Vector2.zero;
                innerRect.anchorMax = Vector2.one;
                innerRect.offsetMin = new Vector2(2f, 2f);
                innerRect.offsetMax = new Vector2(-2f, -2f);
                var innerImg = innerGo.GetComponent<Image>();
                innerImg.color = GothicUiChrome.Iron;
                innerImg.raycastTarget = false;
            }

            plateRect.anchorMin = new Vector2(0f, 1f);
            plateRect.anchorMax = new Vector2(0f, 1f);
            plateRect.pivot = new Vector2(0f, 1f);
            plateRect.anchoredPosition = new Vector2(8f, -8f);
            plateRect.sizeDelta = new Vector2(26f, 26f);

            if (keyTransform is RectTransform keyRect)
            {
                keyRect.anchorMin = new Vector2(0f, 1f);
                keyRect.anchorMax = new Vector2(0f, 1f);
                keyRect.pivot = new Vector2(0f, 1f);
                keyRect.anchoredPosition = new Vector2(8f, -8f);
                keyRect.sizeDelta = new Vector2(26f, 26f);
            }

            Text keyText = keyTransform.GetComponent<Text>();
            if (keyText != null)
            {
                StyleText(keyText, BrightGold, NumericFont, 16);
                keyText.alignment = TextAnchor.MiddleCenter;
                keyText.resizeTextForBestFit = true;
                keyText.resizeTextMinSize = 11;
                keyText.resizeTextMaxSize = 16;
                keyText.text = InputPromptGlyphProvider.GetKeyLabel(isBow ? PromptAction.Weapon2 : PromptAction.Weapon1);
                keyText.transform.SetSiblingIndex(plateRect.GetSiblingIndex() + 1);
            }

            return keyText;
        }

        private Text EnsureWeaponNameLabel(Transform slotTransform, bool isBow)
        {
            Transform existing = slotTransform.Find("WeaponName");
            GameObject labelGo = existing != null
                ? existing.gameObject
                : new GameObject("WeaponName", typeof(RectTransform), typeof(Text));
            if (existing == null)
                labelGo.transform.SetParent(slotTransform, false);

            var labelRect = (RectTransform)labelGo.transform;
            if (isBow)
            {
                labelRect.anchorMin = Vector2.zero;
                labelRect.anchorMax = Vector2.zero;
                labelRect.pivot = Vector2.zero;
                labelRect.anchoredPosition = new Vector2(10f, 6f);
                labelRect.sizeDelta = new Vector2(98f, 24f);
            }
            else
            {
                labelRect.anchorMin = new Vector2(0f, 0f);
                labelRect.anchorMax = new Vector2(1f, 0f);
                labelRect.pivot = new Vector2(0.5f, 0f);
                labelRect.anchoredPosition = new Vector2(0f, 6f);
                labelRect.sizeDelta = new Vector2(-16f, 24f);
            }

            var label = labelGo.GetComponent<Text>();
            StyleText(label, Bone, Serif, 18);
            label.alignment = isBow ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 15;
            label.resizeTextMaxSize = 18;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            if (string.IsNullOrEmpty(label.text))
                label.text = isBow ? "Cung" : "Kiếm";
            return label;
        }

        private void EnsureVariantBadge(Transform slotTransform, out Image badgePlate, out Text badgeText)
        {
            Transform existing = slotTransform.Find("VariantBadge");
            GameObject plateGo;
            if (existing != null)
            {
                plateGo = existing.gameObject;
                badgePlate = plateGo.GetComponent<Image>() ?? plateGo.AddComponent<Image>();
            }
            else
            {
                plateGo = new GameObject("VariantBadge", typeof(RectTransform), typeof(Image), typeof(Outline));
                plateGo.transform.SetParent(slotTransform, false);
                badgePlate = plateGo.GetComponent<Image>();
                var outline = plateGo.GetComponent<Outline>();
                outline.effectColor = new Color(Gold.r, Gold.g, Gold.b, 0.72f);
                outline.effectDistance = new Vector2(1f, -1f);
            }

            var plateRect = (RectTransform)plateGo.transform;
            plateRect.anchorMin = new Vector2(1f, 1f);
            plateRect.anchorMax = new Vector2(1f, 1f);
            plateRect.pivot = new Vector2(1f, 1f);
            plateRect.anchoredPosition = new Vector2(-8f, -8f);
            plateRect.sizeDelta = new Vector2(58f, 20f);
            badgePlate.color = new Color32(18, 14, 24, 235);
            badgePlate.raycastTarget = false;

            Transform textTransform = plateGo.transform.Find("VariantBadgeText");
            GameObject textGo = textTransform != null
                ? textTransform.gameObject
                : new GameObject("VariantBadgeText", typeof(RectTransform), typeof(Text));
            if (textTransform == null)
                textGo.transform.SetParent(plateGo.transform, false);

            var textRect = (RectTransform)textGo.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(2f, 0f);
            textRect.offsetMax = new Vector2(-2f, 0f);

            badgeText = textGo.GetComponent<Text>();
            StyleText(badgeText, BrightGold, NumericFont, 13);
            badgeText.alignment = TextAnchor.MiddleCenter;
            badgeText.resizeTextForBestFit = true;
            badgeText.resizeTextMinSize = 11;
            badgeText.resizeTextMaxSize = 13;
            plateGo.SetActive(false);
        }

        private void StyleBowAmmo(BowAmmoView ammo)
        {
            if (ammo == null)
                return;

            ammo.ApplyPalette(Blood, BoneBright);
            if (ammo.Label == null)
                return;

            Transform ammoParent = ammo.Label.transform.parent;
            if (ammo.Label.transform is RectTransform ammoRect)
            {
                ammoRect.anchorMin = new Vector2(1f, 0f);
                ammoRect.anchorMax = new Vector2(1f, 0f);
                ammoRect.pivot = new Vector2(1f, 0f);
                ammoRect.anchoredPosition = new Vector2(-8f, 6f);
                ammoRect.sizeDelta = new Vector2(58f, 26f);
            }

            Image pillBg = null;
            if (ammoParent != null)
            {
                Transform existingPill = ammoParent.Find("AmmoPill");
                GameObject pillGo = existingPill != null
                    ? existingPill.gameObject
                    : new GameObject("AmmoPill", typeof(RectTransform), typeof(Image), typeof(Outline));
                if (existingPill == null)
                    pillGo.transform.SetParent(ammoParent, false);

                var pillRect = (RectTransform)pillGo.transform;
                pillRect.anchorMin = new Vector2(1f, 0f);
                pillRect.anchorMax = new Vector2(1f, 0f);
                pillRect.pivot = new Vector2(1f, 0f);
                pillRect.anchoredPosition = new Vector2(-8f, 6f);
                pillRect.sizeDelta = new Vector2(58f, 26f);

                pillBg = pillGo.GetComponent<Image>();
                pillBg.color = new Color32(16, 13, 20, 232);
                pillBg.raycastTarget = false;
                var outline = pillGo.GetComponent<Outline>();
                outline.effectColor = new Color(Gold.r, Gold.g, Gold.b, 0.7f);
                outline.effectDistance = new Vector2(1f, -1f);

                pillGo.transform.SetSiblingIndex(ammo.Label.transform.GetSiblingIndex());
            }

            StyleText(ammo.Label, BoneBright, NumericFont, 20);
            ammo.Label.alignment = TextAnchor.MiddleCenter;
            ammo.Label.horizontalOverflow = HorizontalWrapMode.Overflow;
            ammo.Label.verticalOverflow = VerticalWrapMode.Overflow;
            ammo.ConfigureChrome(pillBg);
        }

        // ---------- Gold Pill (176x48 @ (-36, -36)) ----------

        private void StyleGold(GoldHud gold)
        {
            Text amount = gold.Amount;
            StyleText(amount, BrightGold, NumericFont, 24);
            amount.alignment = TextAnchor.MiddleRight;
            amount.horizontalOverflow = HorizontalWrapMode.Overflow;
            amount.verticalOverflow = VerticalWrapMode.Overflow;

            Transform pillTransform = gold.transform;
            if (pillTransform != null && pillTransform.GetComponent<Canvas>() == null &&
                pillTransform is RectTransform pillRect && pillTransform != amount.transform)
            {
                pillRect.anchorMin = Vector2.one;
                pillRect.anchorMax = Vector2.one;
                pillRect.pivot = Vector2.one;
                pillRect.anchoredPosition = new Vector2(-36f, -36f);
                pillRect.sizeDelta = new Vector2(176f, 48f);

                Image pillBg = pillTransform.GetComponent<Image>() ?? pillTransform.gameObject.AddComponent<Image>();
                pillBg.color = Obsidian;
                pillBg.raycastTarget = false;

                EnsureNineSliceFrameOverlay(pillRect, "GothicFrame", Gold, 0.40f, behindContent: true);

                Transform iconTransform = pillTransform.Find("Gold icon");
                if (iconTransform is RectTransform iconRect)
                {
                    iconRect.anchorMin = new Vector2(0f, 0.5f);
                    iconRect.anchorMax = new Vector2(0f, 0.5f);
                    iconRect.pivot = new Vector2(0f, 0.5f);
                    iconRect.anchoredPosition = new Vector2(14f, 0f);
                    iconRect.sizeDelta = new Vector2(28f, 28f);
                    if (iconTransform.TryGetComponent(out Image iconImg))
                    {
                        iconImg.preserveAspect = true;
                        iconImg.raycastTarget = false;
                    }
                }

                if (amount.transform is RectTransform amountRect)
                {
                    amountRect.anchorMin = Vector2.zero;
                    amountRect.anchorMax = Vector2.one;
                    amountRect.pivot = new Vector2(0.5f, 0.5f);
                    amountRect.offsetMin = new Vector2(48f, 0f);
                    amountRect.offsetMax = new Vector2(-14f, 0f);
                }
            }

            Transform gemParent = gold.transform.parent != null ? gold.transform.parent : (_rootCanvas != null ? _rootCanvas.transform : null);
            if (gemParent != null)
                EnsureGemPill(gemParent);
        }

        // ---------- Gem Pill (136x40 @ (-36, -92), docked 8px below Gold Pill) ----------

        private void EnsureGemPill(Transform parent)
        {
            if (parent == null)
                return;

            Transform existing = parent.Find("GemPill");
            GameObject pillGo = existing != null
                ? existing.gameObject
                : new GameObject("GemPill", typeof(RectTransform), typeof(Image));
            if (existing == null)
                pillGo.transform.SetParent(parent, false);

            var pillRect = (RectTransform)pillGo.transform;
            pillRect.anchorMin = Vector2.one;
            pillRect.anchorMax = Vector2.one;
            pillRect.pivot = Vector2.one;
            pillRect.anchoredPosition = new Vector2(-36f, -92f);
            pillRect.sizeDelta = new Vector2(152f, 42f);

            Image pillBg = pillGo.GetComponent<Image>() ?? pillGo.AddComponent<Image>();
            pillBg.color = Obsidian;
            pillBg.raycastTarget = false;

            EnsureNineSliceFrameOverlay(pillRect, "GothicFrame", Gold, 0.40f, behindContent: true);

            EnsureGemIcon(pillRect);

            Transform amountTransform = pillRect.Find("GemAmount");
            GameObject amountGo = amountTransform != null
                ? amountTransform.gameObject
                : new GameObject("GemAmount", typeof(RectTransform), typeof(Text));
            if (amountTransform == null)
                amountGo.transform.SetParent(pillRect, false);

            var amountRect = (RectTransform)amountGo.transform;
            amountRect.anchorMin = Vector2.zero;
            amountRect.anchorMax = Vector2.one;
            amountRect.pivot = new Vector2(0.5f, 0.5f);
            amountRect.offsetMin = new Vector2(42f, 0f);
            amountRect.offsetMax = new Vector2(-14f, 0f);

            Text amountText = amountGo.GetComponent<Text>();
            StyleText(amountText, GemCyan, NumericFont, 22);
            amountText.alignment = TextAnchor.MiddleRight;
            amountText.horizontalOverflow = HorizontalWrapMode.Overflow;
            amountText.verticalOverflow = VerticalWrapMode.Overflow;

            _gemAmountText = amountText;
            _lastGemBalance = Wallet.Gems;
            _gemPopRemaining = 0f;
            _gemAmountText.text = Wallet.Gems.ToString();
            SubscribeWalletChanges();
        }

        private static void EnsureGemIcon(RectTransform pillRect)
        {
            Transform existingIcon = pillRect.Find("GemIcon");
            GameObject iconGo = existingIcon != null
                ? existingIcon.gameObject
                : new GameObject("GemIcon", typeof(RectTransform));
            if (existingIcon == null)
                iconGo.transform.SetParent(pillRect, false);

            var iconRect = (RectTransform)iconGo.transform;
            iconRect.anchorMin = new Vector2(0f, 0.5f);
            iconRect.anchorMax = new Vector2(0f, 0.5f);
            iconRect.pivot = new Vector2(0f, 0.5f);
            iconRect.anchoredPosition = new Vector2(12f, 0f);
            iconRect.sizeDelta = new Vector2(20f, 20f);
            iconRect.localRotation = Quaternion.identity;

            EnsureGemFacet(iconRect, "GemBodyV", new Vector2(10f, 18f), GemCyan);
            EnsureGemFacet(iconRect, "GemBodyH", new Vector2(16f, 10f), GemCyan);
            EnsureGemFacet(iconRect, "GemGlint", new Vector2(6f, 10f), GemGlint);
        }

        private static void EnsureGemFacet(RectTransform parent, string name, Vector2 size, Color color)
        {
            Transform existing = parent.Find(name);
            GameObject go = existing != null
                ? existing.gameObject
                : new GameObject(name, typeof(RectTransform), typeof(Image));
            if (existing == null)
                go.transform.SetParent(parent, false);

            var rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
            rect.localRotation = Quaternion.identity;

            Image img = go.GetComponent<Image>() ?? go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }

        private void SubscribeWalletChanges()
        {
            if (_walletSubscribed)
                return;
            Wallet.Changed += OnWalletChanged;
            _walletSubscribed = true;
        }

        private void UnsubscribeWalletChanges()
        {
            if (!_walletSubscribed)
                return;
            Wallet.Changed -= OnWalletChanged;
            _walletSubscribed = false;
        }

        private void OnWalletChanged(int _, int gems)
        {
            if (_gemAmountText != null)
                _gemAmountText.text = gems.ToString();

            if (_lastGemBalance >= 0 && gems > _lastGemBalance)
                _gemPopRemaining = GemPopDuration;
            _lastGemBalance = gems;
        }

        private void UpdateGemPopAnimation(float unscaledDeltaTime)
        {
            if (_gemPopRemaining <= 0f || _gemAmountText == null)
                return;

            _gemPopRemaining = Mathf.Max(0f, _gemPopRemaining - Mathf.Max(0f, unscaledDeltaTime));
            float t = 1f - (_gemPopRemaining / GemPopDuration);
            float scale = 1f + 0.22f * Mathf.Sin(t * Mathf.PI);
            _gemAmountText.transform.localScale = new Vector3(scale, scale, 1f);

            if (_gemPopRemaining <= 0f)
                _gemAmountText.transform.localScale = Vector3.one;
        }

        // ---------- Flask Strip (@ (36, 178)) ----------

        private void StyleFlaskHud(PlayerFlaskHud flaskHud)
        {
            if (flaskHud.BoundInventory == null)
            {
                var player = FindAnyObjectByType<PlayerController>();
                if (player != null && player.Flasks != null)
                    flaskHud.Bind(player.Flasks);
            }

            if (flaskHud.transform is RectTransform flaskRect && _rootCanvas != null)
            {
                flaskRect.anchorMin = Vector2.zero;
                flaskRect.anchorMax = Vector2.zero;
                flaskRect.pivot = Vector2.zero;
                flaskRect.anchoredPosition = new Vector2(36f, 178f);
            }

            Font monoFont = NumericFont;
            flaskHud.ApplyStyle(Serif, monoFont);
            if (flaskHud.transform.Find("FlaskBackdrop") != null)
                flaskHud.StyleChrome();

            if (flaskHud.CountText != null)
            {
                StyleText(flaskHud.CountText, Bone, monoFont, 20);
                flaskHud.CountText.font = monoFont;
            }
            if (flaskHud.KeycapText != null)
            {
                StyleText(flaskHud.KeycapText, BrightGold, monoFont, 18);
                flaskHud.KeycapText.font = monoFont;
            }
            if (flaskHud.FeedbackText != null)
                StyleText(flaskHud.FeedbackText, GothicUiChrome.Ember, Serif, 18);
        }

        // ---------- Stat Cards (324x66 @ (-36, 36) — 3 x 102x66, 9px gap, 0px overhang with Minimap) ----------

        private void StyleRunStats(PlayerController player)
        {
            if (_runStats != null)
                _runStats.Changed -= RenderRunStats;

            GameObject root = GameObject.Find("Run stats");
            if (root == null || !root.TryGetComponent(out RectTransform rootRect))
                return;

            _runStatsRoot = root;
            ResolveRunStatsCanvasGroup(_rootCanvasGroup);

            rootRect.anchorMin = new Vector2(1f, 0f);
            rootRect.anchorMax = new Vector2(1f, 0f);
            rootRect.pivot = new Vector2(1f, 0f);
            rootRect.anchoredPosition = new Vector2(-36f, 36f);
            rootRect.sizeDelta = new Vector2(324f, 66f);

            var entries = new[]
            {
                ("Brutality counter", "SỨC", GothicUiChrome.DeadCellsBrutality, CombatStat.Brutality),
                ("Tactics counter", "MƯU", GothicUiChrome.DeadCellsTactics, CombatStat.Tactics),
                ("Survival counter", "BỀN", GothicUiChrome.DeadCellsSurvival, CombatStat.Survival),
            };

            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                Transform counter = root.transform.Find(entry.Item1);
                if (counter == null || !counter.TryGetComponent(out RectTransform counterRect))
                    continue;

                counterRect.anchorMin = new Vector2(0.5f, 0.5f);
                counterRect.anchorMax = new Vector2(0.5f, 0.5f);
                counterRect.pivot = new Vector2(0.5f, 0.5f);
                counterRect.sizeDelta = new Vector2(102f, 66f);
                counterRect.anchoredPosition = new Vector2((i - 1) * 111f, 0f);

                if (counter.TryGetComponent(out Outline legacyOutline))
                    legacyOutline.enabled = false;

                Image cardBg = counter.GetComponent<Image>();
                if (cardBg != null)
                {
                    cardBg.color = GothicUiChrome.DeadCellsSlatePanel;
                    cardBg.raycastTarget = false;
                }

                Transform oldInner = counter.Find("StatInner");
                if (oldInner != null)
                    oldInner.gameObject.SetActive(false);

                EnsureNineSliceFrameOverlay(counterRect, "GothicFrame", Gold, 0.40f, behindContent: true);

                // 3px inner top accent bar inset 6px inside gold rim so it NEVER clips the border.
                Transform existingAccent = counter.Find("StatAccent");
                GameObject accentGo = existingAccent != null
                    ? existingAccent.gameObject
                    : new GameObject("StatAccent", typeof(RectTransform), typeof(Image));
                if (existingAccent == null)
                    accentGo.transform.SetParent(counter, false);
                var accentRect = (RectTransform)accentGo.transform;
                accentRect.anchorMin = new Vector2(0f, 1f);
                accentRect.anchorMax = new Vector2(1f, 1f);
                accentRect.pivot = new Vector2(0.5f, 1f);
                accentRect.anchoredPosition = new Vector2(0f, -6f);
                accentRect.sizeDelta = new Vector2(-12f, 3f);
                var accentImg = accentGo.GetComponent<Image>();
                if (accentImg != null)
                {
                    accentImg.color = entry.Item3;
                    accentImg.raycastTarget = false;
                }

                // Crisp extracted Dead Cells micro stat icon flanking the top-left of the stat badge when imported.
                Sprite statIconSprite = GothicUiChrome.LoadDeadCellsStatIcon(entry.Item4, big: false);
                if (statIconSprite != null)
                {
                    Transform existingIcon = counter.Find("StatMiniIcon");
                    GameObject miniIconGo = existingIcon != null
                        ? existingIcon.gameObject
                        : new GameObject("StatMiniIcon", typeof(RectTransform), typeof(Image));
                    if (existingIcon == null)
                        miniIconGo.transform.SetParent(counter, false);
                    var miniRect = (RectTransform)miniIconGo.transform;
                    miniRect.anchorMin = new Vector2(0f, 1f);
                    miniRect.anchorMax = new Vector2(0f, 1f);
                    miniRect.pivot = new Vector2(0f, 1f);
                    miniRect.anchoredPosition = new Vector2(9f, -13f);
                    miniRect.sizeDelta = new Vector2(15f, 15f);
                    var miniImg = miniIconGo.GetComponent<Image>();
                    miniImg.sprite = statIconSprite;
                    miniImg.preserveAspect = true;
                    miniImg.color = entry.Item3;
                    miniImg.raycastTarget = false;
                }

                // 18pt Vietnamese label ("SỨC", "MƯU", "BỀN") — ZERO 8-10pt English micro-text.
                Transform existingLabel = counter.Find("StatName");
                GameObject labelGo = existingLabel != null
                    ? existingLabel.gameObject
                    : new GameObject("StatName", typeof(RectTransform), typeof(Text));
                if (existingLabel == null)
                    labelGo.transform.SetParent(counter, false);
                var labelRect = (RectTransform)labelGo.transform;
                labelRect.anchorMin = new Vector2(0f, 1f);
                labelRect.anchorMax = new Vector2(1f, 1f);
                labelRect.pivot = new Vector2(0.5f, 1f);
                labelRect.anchoredPosition = new Vector2(statIconSprite != null ? 8f : 0f, -11f);
                labelRect.sizeDelta = new Vector2(statIconSprite != null ? -24f : -12f, 22f);
                var label = labelGo.GetComponent<Text>();
                if (label != null)
                {
                    StyleText(label, entry.Item3, Serif, 18);
                    label.resizeTextForBestFit = false;
                    label.alignment = TextAnchor.MiddleCenter;
                    label.horizontalOverflow = HorizontalWrapMode.Overflow;
                    label.verticalOverflow = VerticalWrapMode.Overflow;
                    label.text = entry.Item2;
                }

                // 26pt JetBrains Mono numeral with 333ms scale-pop on increment.
                Text level = null;
                foreach (Text candidate in counter.GetComponentsInChildren<Text>(true))
                {
                    if (candidate != null && candidate.gameObject.name != "StatName")
                    {
                        level = candidate;
                        break;
                    }
                }
                if (level != null)
                {
                    _runStatLevels[i] = level;
                    StyleText(level, BoneBright, NumericFont, 26);
                    level.resizeTextForBestFit = false;
                    level.alignment = TextAnchor.MiddleCenter;
                    level.horizontalOverflow = HorizontalWrapMode.Overflow;
                    level.verticalOverflow = VerticalWrapMode.Overflow;
                    if (level.transform is RectTransform levelRect)
                    {
                        levelRect.anchorMin = new Vector2(0.5f, 0f);
                        levelRect.anchorMax = new Vector2(0.5f, 0f);
                        levelRect.pivot = new Vector2(0.5f, 0.5f);
                        levelRect.anchoredPosition = new Vector2(0f, 20f);
                        levelRect.sizeDelta = new Vector2(88f, 30f);
                    }
                }
            }

            _runStats = player != null ? player.RunStats : null;
            if (_runStats != null)
            {
                _runStats.Changed += RenderRunStats;
                _lastStatLevels[0] = _runStats.Level(CombatStat.Brutality);
                _lastStatLevels[1] = _runStats.Level(CombatStat.Tactics);
                _lastStatLevels[2] = _runStats.Level(CombatStat.Survival);
                RenderRunStats();
            }
        }

        private void RenderRunStats()
        {
            if (_runStats == null)
                return;

            int[] current =
            {
                _runStats.Level(CombatStat.Brutality),
                _runStats.Level(CombatStat.Tactics),
                _runStats.Level(CombatStat.Survival),
            };

            for (int i = 0; i < current.Length; i++)
            {
                if (_runStatLevels[i] != null)
                    _runStatLevels[i].text = current[i].ToString();

                if (_lastStatLevels[i] >= 0 && current[i] > _lastStatLevels[i])
                    _statPopRemaining[i] = StatPopDuration;

                _lastStatLevels[i] = current[i];
            }
        }

        // ---------- Bottom-Center ControlsHintBadge (Stage 1 AND Stage 2) ----------

        private void StyleControlsHint()
        {
            GameObject badge = _rootCanvas != null
                ? _rootCanvas.transform.Find("ControlsHintBadge")?.gameObject
                : null;
            if (badge == null)
                badge = GameObject.Find("ControlsHintBadge");

            if (badge == null && _rootCanvas != null)
            {
                badge = new GameObject("ControlsHintBadge", typeof(RectTransform), typeof(Image));
                badge.transform.SetParent(_rootCanvas.transform, false);

                var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
                labelGo.transform.SetParent(badge.transform, false);
                var labelRect = (RectTransform)labelGo.transform;
                labelRect.anchorMin = Vector2.zero;
                labelRect.anchorMax = Vector2.one;
                labelRect.offsetMin = new Vector2(14f, 0f);
                labelRect.offsetMax = new Vector2(-14f, 0f);
            }

            if (badge == null)
                return;

            // Anchor true bottom-center (0.5, 0) at y = +24, width 640x42 for readable 15-16pt prompts.
            if (badge.transform is RectTransform badgeRect)
            {
                badgeRect.anchorMin = new Vector2(0.5f, 0f);
                badgeRect.anchorMax = new Vector2(0.5f, 0f);
                badgeRect.pivot = new Vector2(0.5f, 0f);
                badgeRect.anchoredPosition = new Vector2(0f, 24f);
                badgeRect.sizeDelta = new Vector2(640f, 42f);
            }

            if (badge.TryGetComponent(out Outline legacyOutline))
                legacyOutline.enabled = false;

            Image background = badge.GetComponent<Image>() ?? badge.AddComponent<Image>();
            background.color = new Color(Obsidian.r, Obsidian.g, Obsidian.b, 0.90f);
            background.raycastTarget = false;

            if (badge.transform is RectTransform frameHost)
                EnsureNineSliceFrameOverlay(frameHost, "GothicFrame", Gold, 0.40f, behindContent: true);

            Text text = badge.GetComponentInChildren<Text>(true);
            if (text != null)
            {
                _controlsHintText = text;
                if (text.transform is RectTransform textRect)
                {
                    textRect.anchorMin = Vector2.zero;
                    textRect.anchorMax = Vector2.one;
                    textRect.offsetMin = new Vector2(16f, 2f);
                    textRect.offsetMax = new Vector2(-16f, -2f);
                }

                Font hintFont = s_hasExplicitCustomFont ? Serif : (GothicUiChrome.ResolveBodyFont() ?? Serif);
                StyleText(text, BoneBright, hintFont, 16);
                text.alignment = TextAnchor.MiddleCenter;
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 15;
                text.resizeTextMaxSize = 16;
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.verticalOverflow = VerticalWrapMode.Overflow;
            }
        }

        // ---------- Closed-Caption Accessibility Toast (Opt-In via AudioSettingsService.CaptionsEnabled) ----------

        private void SubscribeAudioCaptions()
        {
            if (_audioCaptionSubscribed)
                return;
            _audioCaptionSubscribed = true;
            AudioSettingsService.OnAudioCaptionEvent += HandleAudioCaptionEvent;
            AudioSettingsService.OnSettingsChanged += HandleAudioSettingsChanged;
        }

        private void UnsubscribeAudioCaptions()
        {
            if (!_audioCaptionSubscribed)
                return;
            _audioCaptionSubscribed = false;
            AudioSettingsService.OnAudioCaptionEvent -= HandleAudioCaptionEvent;
            AudioSettingsService.OnSettingsChanged -= HandleAudioSettingsChanged;
        }

        private void EnsureAudioCaptionToast()
        {
            if (_audioCaptionToastRoot != null || _rootCanvas == null)
                return;

            Transform existing = _rootCanvas.transform.Find("AudioCaptionToast");
            GameObject toastGo = existing != null
                ? existing.gameObject
                : new GameObject("AudioCaptionToast", typeof(RectTransform), typeof(Image));
            if (existing == null)
                toastGo.transform.SetParent(_rootCanvas.transform, false);

            // Lift AudioCaptionToast strictly >= 48px above ControlsHintBadge top edge (y=24+42=66 -> y=120 => 54px clear gap).
            var rect = (RectTransform)toastGo.transform;
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, 120f);
            rect.sizeDelta = new Vector2(460f, 36f);

            Image bg = toastGo.GetComponent<Image>() ?? toastGo.AddComponent<Image>();
            bg.color = new Color(
                GothicUiChrome.DeadCellsSlatePanel.r,
                GothicUiChrome.DeadCellsSlatePanel.g,
                GothicUiChrome.DeadCellsSlatePanel.b,
                0.92f);
            bg.raycastTarget = false;

            EnsureNineSliceFrameOverlay(rect, "GothicFrame", Gold, 0.40f, behindContent: true);

            Transform labelTransform = toastGo.transform.Find("Label");
            GameObject labelGo = labelTransform != null
                ? labelTransform.gameObject
                : new GameObject("Label", typeof(RectTransform), typeof(Text));
            if (labelTransform == null)
                labelGo.transform.SetParent(toastGo.transform, false);

            var labelRect = (RectTransform)labelGo.transform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(14f, 2f);
            labelRect.offsetMax = new Vector2(-14f, -2f);

            Text label = labelGo.GetComponent<Text>() ?? labelGo.AddComponent<Text>();
            StyleText(label, BoneBright, Serif, 16);
            label.alignment = TextAnchor.MiddleCenter;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 13;
            label.resizeTextMaxSize = 16;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;

            _audioCaptionToastRoot = toastGo;
            _audioCaptionToastText = label;
            _audioCaptionToastRoot.SetActive(false);
        }

        private void HandleAudioCaptionEvent(AudioCaptionEvent evt)
        {
            if (!AudioSettingsService.CaptionsEnabled ||
                AudioSettingsService.ShouldSuppressCaption(evt.EventKey, evt.DisplayText, evt.Bus))
            {
                return;
            }

            EnsureAudioCaptionToast();
            if (_audioCaptionToastRoot == null || _audioCaptionToastText == null)
                return;

            string text = evt.DisplayText;
            if (evt.PanStereo <= -0.25f)
                text = $"← {text}";
            else if (evt.PanStereo >= 0.25f)
                text = $"{text} →";

            _audioCaptionToastText.text = text;
            _audioCaptionRemaining = AudioCaptionDuration;
            _audioCaptionToastRoot.SetActive(true);
        }

        private void HandleAudioSettingsChanged()
        {
            if (!AudioSettingsService.CaptionsEnabled && _audioCaptionToastRoot != null)
            {
                _audioCaptionRemaining = 0f;
                _audioCaptionToastRoot.SetActive(false);
            }
        }

        private void UpdateAudioCaptionToast(float unscaledDeltaTime)
        {
            if (_audioCaptionToastRoot == null || !_audioCaptionToastRoot.activeSelf)
                return;

            if (!AudioSettingsService.CaptionsEnabled)
            {
                _audioCaptionRemaining = 0f;
                _audioCaptionToastRoot.SetActive(false);
                return;
            }

            _audioCaptionRemaining -= Mathf.Max(0f, unscaledDeltaTime);
            if (_audioCaptionRemaining <= 0f)
            {
                _audioCaptionRemaining = 0f;
                _audioCaptionToastRoot.SetActive(false);
            }
        }

        // ---------- Helpers ----------

        private static Image EnsureNineSliceFrameOverlay(
            RectTransform parent,
            string name,
            Color tint,
            float ppuMultiplier,
            bool behindContent = false)
        {
            Transform existing = parent.Find(name);
            GameObject frameGo = existing != null
                ? existing.gameObject
                : new GameObject(name, typeof(RectTransform), typeof(Image));
            if (existing == null)
                frameGo.transform.SetParent(parent, false);

            if (behindContent)
                frameGo.transform.SetAsFirstSibling();

            var rect = (RectTransform)frameGo.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localRotation = Quaternion.identity;

            var image = frameGo.GetComponent<Image>();
            GothicUiChrome.ApplyCrispBorderFrame(image, tint, ppuMultiplier, fillCenter: false, raycastTarget: false);
            return image;
        }

        // Crisp vertical Gothic end-cap finial (zero 45-degree rotation).
        private static void AddVerticalEndCap(RectTransform parent, Vector2 anchor, Vector2 offset)
        {
            var go = new GameObject("Ornament", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = offset;
            rect.sizeDelta = new Vector2(3f, 16f);
            rect.localRotation = Quaternion.identity;
            var image = go.GetComponent<Image>();
            image.color = BrightGold;
            image.raycastTarget = false;
        }

        private static int CountNamedDescendants(Transform root, string exactName)
        {
            int count = 0;
            foreach (Transform child in root)
            {
                if (child.name == exactName)
                    count++;
                count += CountNamedDescendants(child, exactName);
            }
            return count;
        }

        private static Transform FindRoot(Transform start, string childName)
        {
            for (Transform current = start; current != null; current = current.parent)
            {
                if (FindDeep(current, childName) != null)
                    return current;
            }
            return null;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (Transform child in root)
            {
                if (child.name == name)
                    return child;
                Transform deeper = FindDeep(child, name);
                if (deeper != null)
                    return deeper;
            }
            return null;
        }

        private static void StyleText(Text text, Color color, Font font, int fontSize)
        {
            if (text == null)
                return;

            text.font = font != null ? font : Serif;
            text.fontSize = fontSize;
            text.fontStyle = FontStyle.Bold;
            text.color = color;
            text.raycastTarget = false;

            if (!text.TryGetComponent(out Shadow _))
            {
                var shadow = text.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.95f);
                shadow.effectDistance = new Vector2(1.5f, -1.5f);
            }
        }
    }
}
