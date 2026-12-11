using DeadCells.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadCells.HUD
{
    // Dresses the existing HUD in a dark fantasy look without touching the scene: a blood-red health bar with a
    // dark ember trail that lags behind damage and a pulse when health is low, blackened slots trimmed in tarnished
    // gold, bone-coloured serif text with a hard shadow, and gold diamond ornaments. It finds the views at start and
    // restyles them, so the scene and prefab stay as they are.
    [DisallowMultipleComponent]
    public sealed class DarkFantasyHud : MonoBehaviour
    {
        private static readonly Color Obsidian = new Color32(13, 10, 14, 247);
        private static readonly Color Iron = new Color32(46, 40, 48, 255);
        private static readonly Color Gold = new Color32(176, 138, 64, 255);
        private static readonly Color BrightGold = new Color32(236, 190, 86, 255);
        private static readonly Color Bone = new Color32(226, 212, 184, 255);
        private static readonly Color Crimson = new Color32(150, 16, 26, 255);
        private static readonly Color CrimsonBright = new Color32(222, 40, 44, 255);
        private static readonly Color Ember = new Color32(196, 88, 30, 255);
        private static readonly Color Blood = new Color32(200, 70, 64, 255);

        private const float LowHealth = 0.3f;
        private static readonly string[] AllowedSerifFonts = { "Georgia", "Palatino Linotype", "Cambria" };

        private static bool s_sceneHookRegistered;
        private static Font s_font;
        private static Font s_customFont;
        private static DarkFantasyHud s_instance;

        public static bool IsVisible { get; private set; } = true;

        [SerializeField] private Font _customSerifFont;

        private HealthBarView _health;
        private PlayerFlaskHud _flaskHud;
        private CanvasGroup _rootCanvasGroup;
        private RectTransform _fill;
        private Image _fillImage;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_font = null;
            s_customFont = null;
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
            if (FindFirstObjectByType<DarkFantasyHud>() != null || FindFirstObjectByType<HealthBarView>() == null)
                return;
            new GameObject("DarkFantasyHud").AddComponent<DarkFantasyHud>();
        }

        public static void SetCustomFont(Font font)
        {
            s_customFont = font;
            if (s_instance != null)
                s_instance.RefreshActiveFonts();
        }

        public static void SetVisible(bool visible)
        {
            IsVisible = visible;
            if (!visible && MinimapHud.IsAnyFullMapOpen)
                MinimapHud.CloseAnyFullMap();

            CanvasGroup group = ResolveHudCanvasGroup();
            if (group == null)
                return;

            group.alpha = visible ? 1f : 0f;
            group.blocksRaycasts = visible;
            group.interactable = visible;
        }

        private static CanvasGroup ResolveHudCanvasGroup()
        {
            if (s_instance != null && s_instance._health != null && s_instance._rootCanvasGroup != null)
                return s_instance._rootCanvasGroup;

            HealthBarView health = s_instance != null ? s_instance._health : null;
            if (health == null)
                health = FindFirstObjectByType<HealthBarView>();
            if (health == null)
                health = FindFirstObjectByType<HealthBarView>(FindObjectsInactive.Include);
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
                s_instance._rootCanvasGroup = group;
            }

            return group;
        }

        // Curated custom font if supplied or bootstrapped via Resources, otherwise an allowed serif from style-bible.yaml.
        private static Font Serif
        {
            get
            {
                if (s_customFont != null)
                    return s_customFont;

                Font catalogFont = HudFontCatalog.LoadDisplayFont();
                if (catalogFont != null)
                {
                    s_customFont = catalogFont;
                    return s_customFont;
                }

                if (s_font == null)
                {
#if !UNITY_WEBGL
                    s_font = Font.CreateDynamicFontFromOSFont(AllowedSerifFonts, 16);
#endif
                    if (s_font == null)
                        s_font = new Font("Georgia");
                }
                return s_font;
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

            _health = FindFirstObjectByType<HealthBarView>();
            if (_health != null)
                StyleHealth();
            foreach (WeaponSlotView slot in FindObjectsByType<WeaponSlotView>(FindObjectsSortMode.None))
                StyleSlot(slot);
            foreach (BowAmmoView ammo in FindObjectsByType<BowAmmoView>(FindObjectsSortMode.None))
                ammo.ApplyPalette(Blood, Bone);
            var gold = FindFirstObjectByType<GoldHud>();
            if (gold != null && gold.Amount != null)
                StyleGold(gold.Amount);
            _flaskHud = FindFirstObjectByType<PlayerFlaskHud>(FindObjectsInactive.Include);
            if (_flaskHud != null)
                StyleFlaskHud(_flaskHud);

            SetVisible(true);
        }

        private void RefreshActiveFonts()
        {
            Font activeFont = Serif;
            if (activeFont == null)
                return;

            if (_health == null)
                _health = FindFirstObjectByType<HealthBarView>();
            if (_health != null && _health.Value != null)
                _health.Value.font = activeFont;

            foreach (WeaponSlotView slot in FindObjectsByType<WeaponSlotView>(FindObjectsSortMode.None))
            {
                foreach (Text label in slot.GetComponentsInChildren<Text>(true))
                    label.font = activeFont;
            }

            var gold = FindFirstObjectByType<GoldHud>();
            if (gold != null && gold.Amount != null)
                gold.Amount.font = activeFont;

            if (_flaskHud == null)
                _flaskHud = FindFirstObjectByType<PlayerFlaskHud>(FindObjectsInactive.Include);
            if (_flaskHud != null)
                _flaskHud.ApplyStyle(activeFont, ResolveMonoFont(activeFont));
        }

        private void OnDestroy()
        {
            if (s_instance == this)
                s_instance = null;
        }

        private void Update()
        {
            if (_fill == null || _fillImage == null)
                return;

            // Under a third of health the bar pulses, slowly at first and quicker the lower it gets.
            float fraction = _fill.anchorMax.x;
            float danger = fraction < LowHealth ? 1f - fraction / LowHealth : 0f;
            float pulse = danger > 0f ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * (4f + danger * 6f)) : 0f;
            _fillImage.color = Color.Lerp(Crimson, CrimsonBright, pulse * danger);
        }

        // ---------- Health ----------

        private void StyleHealth()
        {
            Transform root = FindRoot(_health.transform, "Track");
            if (root == null)
                return;

            Tint(root, "Frame", Gold);
            Tint(root, "Track", Obsidian);
            Tint(root, "Highlight", new Color(1f, 0.45f, 0.4f, 0.28f));
            _fill = _health.Fill;
            if (_fill != null && _fill.TryGetComponent(out _fillImage))
                _fillImage.color = Crimson;

            if (_health.TrailFill != null && _health.TrailFill.TryGetComponent(out Image trailImage))
                trailImage.color = Ember;

            StyleText(_health.Value, Bone);
            RectTransform bar = (RectTransform)root;
            AddDiamond(bar, new Vector2(0f, 0.5f), 14f);
            AddDiamond(bar, new Vector2(1f, 0.5f), 14f);
        }

        // ---------- Weapon slots ----------

        private static void StyleSlot(WeaponSlotView slot)
        {
            slot.ApplyPalette(new Color32(40, 34, 40, 255), new Color32(120, 100, 62, 255), BrightGold);
            Transform root = FindRoot(slot.transform, "Background");
            if (root != null)
                Tint(root, "Background", Obsidian);
            foreach (Text label in slot.GetComponentsInChildren<Text>(true))
                StyleText(label, BrightGold);
            if (slot.transform is RectTransform rect)
            {
                AddDiamond(rect, new Vector2(0f, 1f), 11f);
                AddDiamond(rect, new Vector2(1f, 0f), 11f);
            }
        }

        // ---------- Gold ----------

        private static void StyleGold(Text amount)
        {
            StyleText(amount, BrightGold);
            if (amount.transform is RectTransform rect)
                AddDiamond(rect, new Vector2(0f, 0.5f), 14f, new Vector2(-12f, 0f));
        }

        private static void StyleFlaskHud(PlayerFlaskHud flaskHud)
        {
            if (flaskHud.BoundInventory == null)
            {
                var player = FindFirstObjectByType<PlayerController>();
                if (player != null && player.Flasks != null)
                    flaskHud.Bind(player.Flasks);
            }

            Font monoFont = ResolveMonoFont(Serif);
            flaskHud.ApplyStyle(Serif, monoFont);
            if (flaskHud.CountText != null)
            {
                StyleText(flaskHud.CountText, Bone);
                flaskHud.CountText.font = monoFont;
            }
            if (flaskHud.KeycapText != null)
            {
                StyleText(flaskHud.KeycapText, BrightGold);
                flaskHud.KeycapText.font = monoFont;
            }
            if (flaskHud.FeedbackText != null)
                StyleText(flaskHud.FeedbackText, Ember);
        }

        private static Font ResolveMonoFont(Font fallback)
        {
            Font catalogMono = HudFontCatalog.LoadMonoFont();
            return catalogMono != null ? catalogMono : fallback;
        }

        // ---------- Helpers ----------

        // The nearest ancestor (starting at start) that contains a descendant with the given name.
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

        private static void Tint(Transform root, string childName, Color color)
        {
            Transform target = FindDeep(root, childName);
            if (target != null && target.TryGetComponent(out Graphic graphic))
                graphic.color = color;
        }

        private static void StyleText(Text text, Color color)
        {
            if (text == null)
                return;
            text.font = Serif;
            text.fontStyle = FontStyle.Bold;
            text.color = color;
            if (!text.TryGetComponent(out Shadow _))
            {
                var shadow = text.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.95f);
                shadow.effectDistance = new Vector2(1.5f, -1.5f);
            }
        }

        // A small gold diamond with a black centre, a corner ornament for plates and frames.
        private static void AddDiamond(RectTransform parent, Vector2 anchor, float size, Vector2 offset = default)
        {
            RectTransform outer = NewImage("Ornament", parent, Gold, size);
            outer.anchorMin = outer.anchorMax = anchor;
            outer.anchoredPosition = offset;
            outer.localRotation = Quaternion.Euler(0f, 0f, 45f);
            RectTransform inner = NewImage("OrnamentCore", outer, Obsidian, size * 0.45f);
            inner.anchorMin = inner.anchorMax = new Vector2(0.5f, 0.5f);
            inner.anchoredPosition = Vector2.zero;
        }

        private static RectTransform NewImage(string name, Transform parent, Color color, float size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(size, size);
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return rect;
        }
    }
}
