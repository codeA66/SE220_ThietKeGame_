using DeadCells.Combat;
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

        private static bool s_sceneHookRegistered;
        private static Font s_font;

        private HealthBarView _health;
        private RectTransform _fill;
        private Image _fillImage;
        private PlayerRunStats _runStats;
        private readonly Text[] _runStatLevels = new Text[3];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_font = null;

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

        // Georgia or a similar serif if the machine has one, otherwise the built-in font.
        private static Font Serif
        {
            get
            {
                if (s_font == null)
                {
#if !UNITY_WEBGL
                    s_font = Font.CreateDynamicFontFromOSFont(new[] { "Georgia", "Palatino Linotype", "Cambria", "Times New Roman" }, 16);
#endif
                    if (s_font == null)
                        s_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                }
                return s_font;
            }
        }

        private void Start()
        {
            _health = FindAnyObjectByType<HealthBarView>();
            if (_health != null)
                StyleHealth();
            foreach (WeaponSlotView slot in FindObjectsByType<WeaponSlotView>())
                StyleSlot(slot);
            foreach (BowAmmoView ammo in FindObjectsByType<BowAmmoView>())
                ammo.ApplyPalette(Blood, Bone);
            var gold = FindAnyObjectByType<GoldHud>();
            if (gold != null && gold.Amount != null)
                StyleGold(gold.Amount);
            StyleRunStats(FindAnyObjectByType<PlayerController>());
            StyleControlsHint();
        }

        private void OnDestroy()
        {
            if (_runStats != null)
                _runStats.Changed -= RenderRunStats;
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
            AlignEquipmentSlot(slot);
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

        private static void AlignEquipmentSlot(WeaponSlotView slot)
        {
            if (slot == null || slot.transform.parent == null || slot.transform.parent.name != "Equipment")
                return;

            var equipment = slot.transform.parent as RectTransform;
            if (equipment != null)
                equipment.sizeDelta = new Vector2(250f, equipment.sizeDelta.y);

            var slotRect = slot.transform as RectTransform;
            if (slotRect == null)
                return;

            bool isBow = slot.transform.name == "Bow";
            slotRect.sizeDelta = new Vector2(122f, slotRect.sizeDelta.y);
            slotRect.anchoredPosition = new Vector2(isBow ? 128f : 0f, slotRect.anchoredPosition.y);

            Transform background = slot.transform.Find("Background");
            if (background is RectTransform backgroundRect)
            {
                backgroundRect.anchorMin = Vector2.zero;
                backgroundRect.anchorMax = Vector2.one;
                backgroundRect.offsetMin = new Vector2(3f, 3f);
                backgroundRect.offsetMax = new Vector2(-3f, -3f);
            }

            Transform icon = slot.transform.Find("Icon");
            if (icon is RectTransform iconRect)
                iconRect.anchoredPosition = new Vector2(44f, iconRect.anchoredPosition.y);
            Transform ammo = slot.transform.Find("Ammo");
            if (isBow && ammo is RectTransform ammoRect)
                ammoRect.anchoredPosition = new Vector2(82f, ammoRect.anchoredPosition.y);

            if (slot.transform.Find("WeaponName") != null)
                return;

            var labelGo = new GameObject("WeaponName", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(slot.transform, false);
            var labelRect = (RectTransform)labelGo.transform;
            labelRect.anchorMin = new Vector2(1f, 1f);
            labelRect.anchorMax = new Vector2(1f, 1f);
            labelRect.pivot = new Vector2(1f, 1f);
            labelRect.anchoredPosition = new Vector2(-2f, -5f);
            labelRect.sizeDelta = new Vector2(42f, 14f);
            var label = labelGo.GetComponent<Text>();
            label.font = Serif;
            label.fontSize = 10;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleRight;
            label.color = Bone;
            label.text = isBow ? "CUNG" : "KIẾM";
            label.raycastTarget = false;
        }

        // ---------- Gold ----------

        private static void StyleGold(Text amount)
        {
            StyleText(amount, BrightGold);
            if (amount.transform is RectTransform rect)
                AddDiamond(rect, new Vector2(0f, 0.5f), 14f, new Vector2(-12f, 0f));
        }

        // Makes the three run bonuses legible as stat levels and aligns their shared edge with the minimap.
        private void StyleRunStats(PlayerController player)
        {
            GameObject root = GameObject.Find("Run stats");
            if (root == null || !root.TryGetComponent(out RectTransform rootRect))
                return;

            rootRect.sizeDelta = new Vector2(228f, 48f);
            rootRect.anchoredPosition = new Vector2(-28f, 20f);

            var entries = new[]
            {
                ("Brutality counter", "BRUTALITY", new Color32(210, 70, 76, 255)),
                ("Tactics counter", "TACTICS", new Color32(164, 112, 218, 255)),
                ("Survival counter", "SURVIVAL", new Color32(76, 164, 112, 255)),
            };

            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                Transform counter = root.transform.Find(entry.Item1);
                if (counter == null || !counter.TryGetComponent(out RectTransform counterRect))
                    continue;

                counterRect.sizeDelta = new Vector2(72f, 42f);
                counterRect.anchoredPosition = new Vector2((i - 1) * 78f, 0f);

                var card = counter.GetComponent<Image>();
                if (card != null)
                {
                    card.color = Gold;
                    card.raycastTarget = false;
                }

                var outline = counter.GetComponent<Outline>() ?? counter.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(Gold.r, Gold.g, Gold.b, 0.72f);
                outline.effectDistance = new Vector2(1f, -1f);

                if (counter.Find("StatInner") == null)
                {
                    var innerGo = new GameObject("StatInner", typeof(RectTransform), typeof(Image));
                    innerGo.transform.SetParent(counter, false);
                    innerGo.transform.SetAsFirstSibling();
                    var innerRect = (RectTransform)innerGo.transform;
                    innerRect.anchorMin = Vector2.zero;
                    innerRect.anchorMax = Vector2.one;
                    innerRect.offsetMin = new Vector2(3f, 3f);
                    innerRect.offsetMax = new Vector2(-3f, -3f);
                    var innerImage = innerGo.GetComponent<Image>();
                    innerImage.color = Obsidian;
                    innerImage.raycastTarget = false;
                }

                if (counterRect.Find("StatInner") != null)
                {
                    AddDiamond(counterRect, new Vector2(0f, 1f), 7f);
                    AddDiamond(counterRect, new Vector2(1f, 0f), 7f);
                }

                Text level = counter.GetComponentInChildren<Text>(true);
                if (level != null)
                {
                    _runStatLevels[i] = level;
                    StyleText(level, Bone);
                    level.fontSize = 16;
                    level.alignment = TextAnchor.MiddleCenter;
                    if (level.transform is RectTransform levelRect)
                    {
                        levelRect.anchorMin = levelRect.anchorMax = levelRect.pivot = new Vector2(0.5f, 0.5f);
                        levelRect.anchoredPosition = new Vector2(0f, -8f);
                        levelRect.sizeDelta = new Vector2(68f, 22f);
                    }
                }

                var labelGo = new GameObject("StatName", typeof(RectTransform), typeof(Text));
                labelGo.transform.SetParent(counter, false);
                var labelRect = (RectTransform)labelGo.transform;
                labelRect.anchorMin = new Vector2(0f, 1f);
                labelRect.anchorMax = new Vector2(1f, 1f);
                labelRect.pivot = new Vector2(0.5f, 1f);
                labelRect.anchoredPosition = new Vector2(0f, -3f);
                labelRect.sizeDelta = new Vector2(-8f, 13f);
                var label = labelGo.GetComponent<Text>();
                label.font = Serif;
                label.fontSize = 10;
                label.fontStyle = FontStyle.Bold;
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 8;
                label.resizeTextMaxSize = 10;
                label.alignment = TextAnchor.MiddleCenter;
                label.color = entry.Item3;
                label.text = entry.Item2;
                label.raycastTarget = false;

                var accentGo = new GameObject("StatAccent", typeof(RectTransform), typeof(Image));
                accentGo.transform.SetParent(counter, false);
                var accentRect = (RectTransform)accentGo.transform;
                accentRect.anchorMin = new Vector2(0f, 1f);
                accentRect.anchorMax = new Vector2(1f, 1f);
                accentRect.pivot = new Vector2(0.5f, 1f);
                accentRect.anchoredPosition = Vector2.zero;
                accentRect.sizeDelta = new Vector2(0f, 2f);
                var accent = accentGo.GetComponent<Image>();
                accent.color = entry.Item3;
                accent.raycastTarget = false;
            }

            _runStats = player != null ? player.RunStats : null;
            if (_runStats != null)
            {
                _runStats.Changed += RenderRunStats;
                RenderRunStats();
            }
        }

        private void RenderRunStats()
        {
            if (_runStats == null)
                return;

            if (_runStatLevels[0] != null) _runStatLevels[0].text = _runStats.Level(CombatStat.Brutality).ToString();
            if (_runStatLevels[1] != null) _runStatLevels[1].text = _runStats.Level(CombatStat.Tactics).ToString();
            if (_runStatLevels[2] != null) _runStatLevels[2].text = _runStats.Level(CombatStat.Survival).ToString();
        }

        private static void StyleControlsHint()
        {
            GameObject badge = GameObject.Find("ControlsHintBadge");
            if (badge == null)
                return;

            var background = badge.GetComponent<Image>();
            if (background != null)
                background.color = new Color(Obsidian.r, Obsidian.g, Obsidian.b, 0.88f);

            var outline = badge.GetComponent<Outline>() ?? badge.AddComponent<Outline>();
            outline.effectColor = new Color(Gold.r, Gold.g, Gold.b, 0.8f);
            outline.effectDistance = new Vector2(1f, -1f);

            var text = badge.GetComponentInChildren<Text>(true);
            if (text != null)
                StyleText(text, Bone);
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
