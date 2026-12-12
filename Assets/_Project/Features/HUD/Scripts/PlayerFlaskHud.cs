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
        [SerializeField] private Color _emptyColor = new Color32(182, 198, 212, 225);
        [SerializeField] private Color _keycapColor = new Color32(236, 190, 86, 255);
        [SerializeField] private Color _feedbackColor = new Color32(238, 176, 98, 255);
        [SerializeField, Min(0.1f)] private float _feedbackDurationSeconds = 1.4f;

        private static Font s_fallbackMonoFont;
        private static Font s_fallbackDisplayFont;

        private PlayerFlaskInventory _inventory;
        private bool _isSubscribed;
        private float _feedbackRemaining;
        private Font _overrideDisplayFont;
        private Font _overrideMonoFont;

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

        private void OnDisable() => Unsubscribe();

        private void OnDestroy() => Unbind();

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
                    GameObject containerGo = (slotParent != null && slotParent.name.StartsWith("FlaskSlot_", StringComparison.Ordinal))
                        ? slotParent.gameObject
                        : slot.gameObject;
                    containerGo.SetActive(unlocked);
                    if (!unlocked)
                        continue;

                    bool filled = i < safeCurrent;
                    if (filled)
                        activeCount++;

                    Image liquid = ResolveLiquidImage(i, slot);
                    if (liquid != null)
                    {
                        if (_emptyFlaskSprite != null)
                            slot.sprite = _emptyFlaskSprite;
                        slot.color = filled ? Color.white : _emptyColor;
                        if (_filledLiquidSprite != null)
                            liquid.sprite = _filledLiquidSprite;
                        liquid.color = _filledColor;
                        liquid.enabled = filled;
                    }
                    else
                    {
                        if (_filledLiquidSprite != null && _emptyFlaskSprite != null)
                            slot.sprite = filled ? _filledLiquidSprite : _emptyFlaskSprite;
                        slot.color = filled ? _filledColor : _emptyColor;
                    }
                }
            }

            ActiveSlotCount = activeCount;

            if (_countText != null)
                _countText.text = $"{safeCurrent}/{safeMax}";

            if (_keycapText != null)
            {
                _keycapText.text = DefaultKeycapLabel;
                _keycapText.color = _keycapColor;
            }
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
