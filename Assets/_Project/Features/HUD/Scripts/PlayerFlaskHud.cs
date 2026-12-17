using System;
using System.Collections.Generic;
using DeadCells.Player;
using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.HUD
{
    /// <summary>
    /// Displays the player's Health Flask charges (active/empty slots + count), [F] keycap badge,
    /// and transient drink/empty feedback using curated HudFontCatalog fonts (no builtin fallback font).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerFlaskHud : MonoBehaviour
    {
        public const string DefaultKeycapLabel = "[F]";
        private static readonly Color EmptyBacklitColor = new Color32(168, 196, 214, 245);
        private static readonly Color EmptyBacklitRimColor = new Color32(146, 194, 224, 86);
        private static readonly Color EmptyBacklitOutlineColor = new Color32(190, 224, 244, 150);
        private static readonly string[] AllowedMonoFallbacks = { "Consolas", "Courier New" };
        private static readonly string[] AllowedSerifFallbacks = { "Georgia", "Palatino Linotype", "Cambria" };

        [SerializeField] private PlayerController _player;
        [SerializeField] private Image[] _flaskSlotImages = Array.Empty<Image>();
        [SerializeField] private Image[] _flaskLiquidImages = Array.Empty<Image>();
        [SerializeField] private Text _countText;
        [SerializeField] private Text _keycapText;
        [SerializeField] private Text _feedbackText;
        [SerializeField] private Sprite _filledLiquidSprite;
        [SerializeField] private Sprite _emptyFlaskSprite;
        [SerializeField] private Color _filledColor = new Color32(118, 224, 152, 255);
        [SerializeField] private Color _emptyColor = new Color32(168, 196, 214, 245);
        [SerializeField] private Color _keycapColor = new Color32(236, 190, 86, 255);
        [SerializeField] private Color _feedbackColor = new Color32(238, 176, 98, 255);
        [SerializeField, Min(0.1f)] private float _feedbackDurationSeconds = 1.4f;

        private static Font s_fallbackMonoFont;
        private static Font s_fallbackDisplayFont;

        private PlayerFlaskInventory _inventory;
        private bool _isSubscribed;
        private bool _deviceSubscribed;
        private bool _chromeStyled;
        private float _feedbackRemaining;
        private Font _overrideDisplayFont;
        private Font _overrideMonoFont;
        private RectTransform _keycapPlateRect;

        public PlayerFlaskInventory BoundInventory => _inventory;
        public int DisplayedCurrent { get; private set; }
        public int DisplayedMax { get; private set; }
        public int ActiveSlotCount { get; private set; }
        public string CurrentCountText => _countText != null ? _countText.text : string.Empty;
        public string CurrentKeycapText => _keycapText != null ? _keycapText.text : string.Empty;
        public string CurrentFeedbackText => _feedbackText != null ? _feedbackText.text : string.Empty;
        public bool IsFeedbackVisible => _feedbackText != null && _feedbackText.enabled && _feedbackRemaining > 0f;
        public Text CountText => _countText;
        public Text KeycapText => _keycapText;
        public Text FeedbackText => _feedbackText;
        public IReadOnlyList<Image> FlaskSlotImages => _flaskSlotImages ?? Array.Empty<Image>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_fallbackMonoFont = null;
            s_fallbackDisplayFont = null;
        }

        public void Configure(
            PlayerController player,
            Image[] flaskSlotImages,
            Text countText = null,
            Text keycapText = null,
            Text feedbackText = null,
            Sprite filledLiquidSprite = null,
            Sprite emptyFlaskSprite = null)
        {
            _player = player;
            _flaskSlotImages = flaskSlotImages ?? Array.Empty<Image>();
            _countText = countText;
            _keycapText = keycapText;
            _feedbackText = feedbackText;
            _filledLiquidSprite = filledLiquidSprite;
            _emptyFlaskSprite = emptyFlaskSprite;

            ApplyTypography();
            if (_player != null && _player.Flasks != null)
            {
                Bind(_player.Flasks);
            }
            else if (_inventory != null)
            {
                Render(_inventory.CurrentFlasks, _inventory.MaxFlasks);
            }
        }

        public void Bind(PlayerController player)
        {
            _player = player;
            Bind(player != null ? player.Flasks : null);
        }

        public void Bind(PlayerFlaskInventory inventory)
        {
            Unsubscribe();
            _inventory = inventory;
            if (isActiveAndEnabled || !Application.isPlaying)
            {
                Subscribe();
            }

            ApplyTypography();
            if (_inventory != null)
            {
                Render(_inventory.CurrentFlasks, _inventory.MaxFlasks);
            }
            else
            {
                Render(0, 0);
            }
        }

        public void Unbind()
        {
            Unsubscribe();
            _inventory = null;
            _feedbackRemaining = 0f;
            if (_feedbackText != null)
            {
                _feedbackText.text = string.Empty;
                _feedbackText.enabled = false;
            }
        }

        public void ApplyStyle(Font displayFont, Font monoFont)
        {
            if (displayFont != null)
                _overrideDisplayFont = displayFont;
            if (monoFont != null)
                _overrideMonoFont = monoFont;
            ApplyTypography();
        }

        /// <summary>
        /// Skins the flask strip with shared 9-slice Gothic chrome, keycap plate, backlit empty glass,
        /// and compact horizontal sizing aligned to the 1920x1080 bottom-left HUD column.
        /// </summary>
        public void StyleChrome()
        {
            _chromeStyled = true;

            Transform backdrop = transform.Find("FlaskBackdrop");
            if (backdrop != null && backdrop.TryGetComponent(out Image backdropImage))
            {
                backdropImage.color = GothicUiChrome.ObsidianPanel;
                backdropImage.raycastTarget = false;

                Transform existingFrame = backdrop.Find("Frame");
                GameObject frameGo = existingFrame != null
                    ? existingFrame.gameObject
                    : new GameObject("Frame", typeof(RectTransform), typeof(Image));
                if (existingFrame == null)
                    frameGo.transform.SetParent(backdrop, false);

                var frameRect = (RectTransform)frameGo.transform;
                frameRect.anchorMin = Vector2.zero;
                frameRect.anchorMax = Vector2.one;
                frameRect.pivot = new Vector2(0.5f, 0.5f);
                frameRect.offsetMin = Vector2.zero;
                frameRect.offsetMax = Vector2.zero;

                var frameImg = frameGo.GetComponent<Image>();
                GothicUiChrome.ApplyNineSliceFrame(frameImg, GothicUiChrome.TarnishedGold, 3.2f, raycastTarget: false);
                frameImg.fillCenter = false;
            }

            if (_keycapText != null)
            {
                EnsureKeycapPlate();
                _keycapText.fontSize = 18;
                _keycapText.fontStyle = FontStyle.Bold;
                _keycapText.alignment = TextAnchor.MiddleCenter;
            }

            if (_countText != null)
            {
                _countText.fontSize = 20;
                _countText.fontStyle = FontStyle.Bold;
                _countText.alignment = TextAnchor.MiddleCenter;
            }

            if (_feedbackText != null)
            {
                _feedbackText.fontSize = 18;
                _feedbackText.fontStyle = FontStyle.Bold;
                _feedbackText.alignment = TextAnchor.MiddleLeft;
                if (_feedbackText.transform is RectTransform feedbackRect)
                {
                    feedbackRect.anchorMin = Vector2.zero;
                    feedbackRect.anchorMax = Vector2.zero;
                    feedbackRect.pivot = Vector2.zero;
                    feedbackRect.anchoredPosition = new Vector2(4f, 60f);
                    feedbackRect.sizeDelta = new Vector2(320f, 28f);
                }
            }

            ApplyTypography();
            UpdateCompactLayout(DisplayedMax > 0 ? DisplayedMax : 2);
        }

        public void TickFeedback(float unscaledDeltaTime)
        {
            if (_feedbackRemaining <= 0f)
                return;

            _feedbackRemaining = Mathf.Max(0f, _feedbackRemaining - Mathf.Max(0f, unscaledDeltaTime));
            if (_feedbackRemaining <= 0f && _feedbackText != null)
            {
                _feedbackText.text = string.Empty;
                _feedbackText.enabled = false;
            }
        }

        private void Awake()
        {
            ApplyTypography();
            if (_feedbackText != null)
            {
                _feedbackText.text = string.Empty;
                _feedbackText.enabled = false;
            }
        }

        private void OnEnable()
        {
            InputPromptGlyphProvider.EnsureListening();
            SubscribeDeviceChanges();
            if (_inventory == null && _player != null && _player.Flasks != null)
                _inventory = _player.Flasks;
            Subscribe();
            if (_inventory != null)
                Render(_inventory.CurrentFlasks, _inventory.MaxFlasks);
        }

        private void Start()
        {
            if (_inventory == null)
            {
                if (_player == null)
                    _player = FindFirstObjectByType<PlayerController>();
                if (_player != null && _player.Flasks != null)
                    Bind(_player.Flasks);
            }
            else
            {
                Render(_inventory.CurrentFlasks, _inventory.MaxFlasks);
            }

            ApplyTypography();
        }

        private void Update() => TickFeedback(Time.unscaledDeltaTime);

        private void OnDisable()
        {
            Unsubscribe();
            UnsubscribeDeviceChanges();
        }

        private void OnDestroy()
        {
            Unbind();
            UnsubscribeDeviceChanges();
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

        private void OnInputDeviceChanged(bool _)
        {
            UpdateKeycapLabel();
            if (_chromeStyled || transform.Find("FlaskBackdrop") != null)
                UpdateCompactLayout(DisplayedMax > 0 ? DisplayedMax : 2);
        }

        private void Subscribe()
        {
            if (_isSubscribed || _inventory == null)
                return;

            _inventory.Changed += OnFlasksChanged;
            _inventory.FeedbackShown += OnFeedbackShown;
            _isSubscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_isSubscribed || _inventory == null)
                return;

            _inventory.Changed -= OnFlasksChanged;
            _inventory.FeedbackShown -= OnFeedbackShown;
            _isSubscribed = false;
        }

        private void OnFlasksChanged(int current, int max) => Render(current, max);

        private void OnFeedbackShown(string message)
        {
            if (_feedbackText == null)
                return;

            if (string.IsNullOrEmpty(message))
            {
                _feedbackRemaining = 0f;
                _feedbackText.text = string.Empty;
                _feedbackText.enabled = false;
                return;
            }

            _feedbackText.text = message;
            _feedbackText.color = _feedbackColor;
            _feedbackText.enabled = true;
            _feedbackRemaining = _feedbackDurationSeconds;
        }

        public void Render(int current, int max)
        {
            int safeMax = Mathf.Max(0, max);
            int safeCurrent = Mathf.Clamp(current, 0, safeMax);
            DisplayedCurrent = safeCurrent;
            DisplayedMax = safeMax;

            Color emptyGlassTint = _emptyColor.a < 0.85f ? EmptyBacklitColor : _emptyColor;
            int activeCount = 0;
            if (_flaskSlotImages != null)
            {
                for (int i = 0; i < _flaskSlotImages.Length; i++)
                {
                    Image slot = _flaskSlotImages[i];
                    if (slot == null)
                        continue;

                    bool unlocked = i < safeMax;
                    Transform slotParent = slot.transform.parent;
                    bool hasSlotContainer = slotParent != null && slotParent.name.StartsWith("FlaskSlot_", StringComparison.Ordinal);
                    GameObject containerGo = hasSlotContainer ? slotParent.gameObject : slot.gameObject;
                    containerGo.SetActive(unlocked);
                    if (!unlocked)
                        continue;

                    bool filled = i < safeCurrent;
                    if (filled)
                        activeCount++;

                    if (hasSlotContainer)
                        UpdateEmptyBacklitRim(slotParent, !filled);

                    Image liquid = ResolveLiquidImage(i, slot);
                    if (liquid != null)
                    {
                        if (_emptyFlaskSprite != null)
                            slot.sprite = _emptyFlaskSprite;
                        slot.color = filled ? Color.white : emptyGlassTint;
                        if (_filledLiquidSprite != null)
                            liquid.sprite = _filledLiquidSprite;
                        liquid.color = _filledColor;
                        liquid.enabled = filled;
                    }
                    else
                    {
                        if (_filledLiquidSprite != null && _emptyFlaskSprite != null)
                            slot.sprite = filled ? _filledLiquidSprite : _emptyFlaskSprite;
                        slot.color = filled ? _filledColor : emptyGlassTint;
                    }
                }
            }

            ActiveSlotCount = activeCount;

            if (_countText != null)
                _countText.text = $"{safeCurrent}/{safeMax}";

            UpdateKeycapLabel();

            if (_chromeStyled || transform.Find("FlaskBackdrop") != null)
                UpdateCompactLayout(safeMax);
        }

        private void UpdateKeycapLabel()
        {
            if (_keycapText == null)
                return;

            string label = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Flask);
            _keycapText.text = string.IsNullOrEmpty(label) ? DefaultKeycapLabel : label;
            _keycapText.color = _keycapColor;
        }

        private void EnsureKeycapPlate()
        {
            if (_keycapText == null)
                return;

            Transform existing = transform.Find("KeycapPlate");
            if (existing != null)
            {
                _keycapPlateRect = (RectTransform)existing;
                return;
            }

            var plateGo = new GameObject("KeycapPlate", typeof(RectTransform), typeof(Image));
            plateGo.transform.SetParent(transform, false);
            _keycapPlateRect = (RectTransform)plateGo.transform;
            _keycapPlateRect.anchorMin = Vector2.zero;
            _keycapPlateRect.anchorMax = Vector2.zero;
            _keycapPlateRect.pivot = new Vector2(0f, 0.5f);

            var rimImg = plateGo.GetComponent<Image>();
            rimImg.color = GothicUiChrome.TarnishedGold;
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

            int keycapSibling = _keycapText.transform.GetSiblingIndex();
            _keycapPlateRect.SetSiblingIndex(Mathf.Max(0, keycapSibling));
        }

        private static void UpdateEmptyBacklitRim(Transform slotContainer, bool showBacklit)
        {
            Transform existing = slotContainer.Find("EmptyBacklitRim");
            if (!showBacklit)
            {
                if (existing != null)
                    existing.gameObject.SetActive(false);
                return;
            }

            GameObject rimGo;
            if (existing != null)
            {
                rimGo = existing.gameObject;
                rimGo.SetActive(true);
            }
            else
            {
                rimGo = new GameObject("EmptyBacklitRim", typeof(RectTransform), typeof(Image), typeof(Outline));
                rimGo.transform.SetParent(slotContainer, false);
                rimGo.transform.SetAsFirstSibling();

                var rect = (RectTransform)rimGo.transform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.offsetMin = new Vector2(5f, 4f);
                rect.offsetMax = new Vector2(-5f, -4f);

                var img = rimGo.GetComponent<Image>();
                img.color = EmptyBacklitRimColor;
                img.raycastTarget = false;

                var outline = rimGo.GetComponent<Outline>();
                outline.effectColor = EmptyBacklitOutlineColor;
                outline.effectDistance = new Vector2(1.5f, -1.5f);
            }
        }

        private void UpdateCompactLayout(int unlockedSlots)
        {
            if (!(transform is RectTransform rootRect))
                return;

            const float height = 56f;
            const float leftPad = 14f;
            const float slotSize = 42f;
            const float slotPitch = 44f;
            const float gapAfterSlots = 10f;
            const float gapAfterKeycap = 10f;
            const float countWidth = 48f;
            const float rightPad = 14f;

            int visibleSlots = Mathf.Clamp(unlockedSlots, 1, Mathf.Max(1, _flaskSlotImages != null ? _flaskSlotImages.Length : 1));
            if (_flaskSlotImages != null)
            {
                for (int i = 0; i < _flaskSlotImages.Length; i++)
                {
                    Image slot = _flaskSlotImages[i];
                    if (slot == null)
                        continue;

                    Transform slotParent = slot.transform.parent;
                    Transform target = (slotParent != null && slotParent.name.StartsWith("FlaskSlot_", StringComparison.Ordinal))
                        ? slotParent
                        : slot.transform;

                    if (target is RectTransform slotRect)
                    {
                        slotRect.anchorMin = Vector2.zero;
                        slotRect.anchorMax = Vector2.zero;
                        slotRect.pivot = new Vector2(0.5f, 0.5f);
                        slotRect.sizeDelta = new Vector2(slotSize, slotSize);
                        slotRect.anchoredPosition = new Vector2(leftPad + slotSize * 0.5f + i * slotPitch, height * 0.5f);
                    }
                }
            }

            float cursorX = leftPad + (visibleSlots - 1) * slotPitch + slotSize + gapAfterSlots;
            string keyLabel = _keycapText != null && !string.IsNullOrEmpty(_keycapText.text)
                ? _keycapText.text
                : DefaultKeycapLabel;
            float keycapWidth = Mathf.Max(42f, keyLabel.Length * 11f + 12f);

            if (_keycapPlateRect != null)
            {
                _keycapPlateRect.anchoredPosition = new Vector2(cursorX, height * 0.5f);
                _keycapPlateRect.sizeDelta = new Vector2(keycapWidth, 30f);
            }

            if (_keycapText != null && _keycapText.transform is RectTransform keycapRect)
            {
                keycapRect.anchorMin = Vector2.zero;
                keycapRect.anchorMax = Vector2.zero;
                keycapRect.pivot = new Vector2(0f, 0.5f);
                keycapRect.anchoredPosition = new Vector2(cursorX, height * 0.5f);
                keycapRect.sizeDelta = new Vector2(keycapWidth, 30f);
            }

            cursorX += keycapWidth + gapAfterKeycap;

            if (_countText != null && _countText.transform is RectTransform countRect)
            {
                countRect.anchorMin = Vector2.zero;
                countRect.anchorMax = Vector2.zero;
                countRect.pivot = new Vector2(0f, 0.5f);
                countRect.anchoredPosition = new Vector2(cursorX, height * 0.5f);
                countRect.sizeDelta = new Vector2(countWidth, 30f);
            }

            float totalWidth = Mathf.Min(360f, cursorX + countWidth + rightPad);
            rootRect.sizeDelta = new Vector2(totalWidth, height);
        }

        private Image ResolveLiquidImage(int index, Image slot)
        {
            if (_flaskLiquidImages != null && index < _flaskLiquidImages.Length && _flaskLiquidImages[index] != null)
                return _flaskLiquidImages[index];

            if (slot == null)
                return null;

            Transform child = slot.transform.Find("LiquidFill") ?? slot.transform.parent?.Find("LiquidFill");
            return child != null ? child.GetComponent<Image>() : null;
        }

        private void ApplyTypography()
        {
            Font monoFont = ResolveMonoFont();
            Font displayFont = ResolveDisplayFont();

            if (_keycapText != null)
            {
                if (monoFont != null)
                    _keycapText.font = monoFont;
                _keycapText.color = _keycapColor;
                _keycapText.horizontalOverflow = HorizontalWrapMode.Overflow;
                _keycapText.verticalOverflow = VerticalWrapMode.Overflow;
            }

            if (_countText != null)
            {
                if (monoFont != null)
                    _countText.font = monoFont;
                _countText.horizontalOverflow = HorizontalWrapMode.Overflow;
                _countText.verticalOverflow = VerticalWrapMode.Overflow;
            }

            if (_feedbackText != null)
            {
                if (displayFont != null)
                    _feedbackText.font = displayFont;
                _feedbackText.color = _feedbackColor;
                _feedbackText.horizontalOverflow = HorizontalWrapMode.Overflow;
                _feedbackText.verticalOverflow = VerticalWrapMode.Overflow;
            }
        }

        private Font ResolveMonoFont()
        {
            if (_overrideMonoFont != null)
                return _overrideMonoFont;

            Font catalogMono = HudFontCatalog.LoadMonoFont();
            if (catalogMono != null)
                return catalogMono;

            Font catalogDisplay = HudFontCatalog.LoadDisplayFont();
            if (catalogDisplay != null)
                return catalogDisplay;

            if (s_fallbackMonoFont == null)
            {
#if !UNITY_WEBGL
                s_fallbackMonoFont = Font.CreateDynamicFontFromOSFont(AllowedMonoFallbacks, 16);
#endif
                if (s_fallbackMonoFont == null)
                    s_fallbackMonoFont = new Font("Consolas");
            }

            return s_fallbackMonoFont;
        }

        private Font ResolveDisplayFont()
        {
            if (_overrideDisplayFont != null)
                return _overrideDisplayFont;

            Font catalogDisplay = HudFontCatalog.LoadDisplayFont();
            if (catalogDisplay != null)
                return catalogDisplay;

            if (s_fallbackDisplayFont == null)
            {
#if !UNITY_WEBGL
                s_fallbackDisplayFont = Font.CreateDynamicFontFromOSFont(AllowedSerifFallbacks, 16);
#endif
                if (s_fallbackDisplayFont == null)
                    s_fallbackDisplayFont = new Font("Georgia");
            }

            return s_fallbackDisplayFont;
        }
    }
}
