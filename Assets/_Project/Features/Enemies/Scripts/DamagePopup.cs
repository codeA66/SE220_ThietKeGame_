using System.Collections.Generic;
using System.Reflection;
using DeadCells.Core;
using UnityEngine;

namespace DeadCells.Enemies
{
    /// <summary>
    /// Floating damage number: pops up with Dead Cells Y-squash/stretch punch, anti-overlap vertical
    /// stack slots, crisp #0D0A0E drop-shadow child TextMesh, gold crit (#FFBE00), and red player-damage
    /// variant (#FF3030, 1.5x lifetime). Pooled with hard cap 64; runs on unscaled time.
    /// </summary>
    [RequireComponent(typeof(TextMesh))]
    public class DamagePopup : MonoBehaviour
    {
        private const float BaseLifetime = 0.75f;
        private const float PlayerDamageLifetimeMultiplier = 1.5f;
        private const float Gravity = 9f;
        private const float StretchTime = 0.05f;
        private const float SettleTime = 0.10f;
        private const float StackResetWindow = 0.22f;
        private const int FontSize = 48;
        private const int SortingOrder = 200;
        private const int PrewarmCount = 8;
        private const int MaxPoolSize = 64;
        private const string Glyphs = "0123456789!+-";

        private static readonly Vector3 ShadowOffset = new Vector3(0.03f, -0.03f, 0f);
        private static readonly float[] VerticalStackSlots = { 0f, 0.28f, -0.28f, 0.56f, -0.56f };

        private static readonly Stack<DamagePopup> s_pool = new Stack<DamagePopup>(MaxPoolSize);
        private static readonly List<DamagePopup> s_active = new List<DamagePopup>(MaxPoolSize);
        private static readonly List<DamagePopup> s_liveScratch = new List<DamagePopup>(MaxPoolSize);
        private static readonly int s_colorId = Shader.PropertyToID("_Color");

        private static readonly Color NormalColor = new Color(0.95f, 0.96f, 0.92f, 1f);
        private static readonly Color CriticalColor = new Color(1f, 0.745f, 0f, 1f);      // #FFBE00 Dead Cells crit gold
        private static readonly Color PlayerDamageColor = new Color(1f, 0.188f, 0.188f, 1f); // #FF3030
        private static readonly Color ShadowColor = new Color32(13, 10, 14, 255);         // #0D0A0E

        private static Font s_font;
        private static MaterialPropertyBlock s_block;
        private static float s_lastSpawnUnscaledTime = -10f;
        private static int s_stackSlotIndex;
        private static bool s_bridgeRegistered;

        private TextMesh _text;
        private MeshRenderer _renderer;
        private TextMesh _shadowText;
        private MeshRenderer _shadowRenderer;
        private Transform _cachedTransform;
        private Vector2 _velocity;
        private float _age;
        private float _lifetime = BaseLifetime;
        private float _baseScale = 1f;
        private bool _isActiveInList;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            if (s_bridgeRegistered)
            {
                CombatFeedbackBus.PlayerDamagePopupRequested -= OnPlayerDamagePopupRequested;
                s_bridgeRegistered = false;
            }
            s_pool.Clear();
            s_active.Clear();
            s_liveScratch.Clear();
            s_font = null;
            s_block = null;
            s_lastSpawnUnscaledTime = -10f;
            s_stackSlotIndex = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void EnsureBridgeRegistered()
        {
            CombatFeedbackBus.PlayerDamagePopupRequested -= OnPlayerDamagePopupRequested;
            CombatFeedbackBus.PlayerDamagePopupRequested += OnPlayerDamagePopupRequested;
            s_bridgeRegistered = true;
        }

        private static void OnPlayerDamagePopupRequested(Vector3 position, int amount, int direction)
        {
            if (amount <= 0)
                return;
            SpawnPlayerDamage(position, amount, direction);
        }

        public static void Spawn(Vector3 position, int amount, int direction, bool critical)
        {
            DamagePopup popup = AcquirePopup();
            if (popup == null)
                return;

            Vector3 stackedPos = ApplyAntiOverlapSlot(position);
            string label = critical ? amount + "!" : amount.ToString();
            Color color = critical ? CriticalColor : NormalColor;
            float baseScale = critical ? 1.22f : 1.0f;
            popup.Play(stackedPos, label, color, direction, baseScale, BaseLifetime);
        }

        /// <summary>
        /// Spawns a high-visibility red (#FF3030) player-taken damage popup with 1.5x lifetime.
        /// </summary>
        public static void SpawnPlayerDamage(Vector3 position, int amount, int direction)
        {
            DamagePopup popup = AcquirePopup();
            if (popup == null)
                return;

            Vector3 stackedPos = ApplyAntiOverlapSlot(position);
            string label = "-" + Mathf.Abs(amount);
            popup.Play(
                stackedPos,
                label,
                PlayerDamageColor,
                direction,
                1.12f,
                BaseLifetime * PlayerDamageLifetimeMultiplier);
        }

        /// <summary>Pays the font load and glyph rasterisation up front instead of on the first hit.</summary>
        public static void Prewarm()
        {
            EnsureBridgeRegistered();

            if (s_font == null)
            {
                s_font = LoadPopupFont();
                if (s_font != null)
                    s_font.RequestCharactersInTexture(Glyphs, FontSize, FontStyle.Bold);
                s_block = new MaterialPropertyBlock();
            }

            CompactDeadEntries();

            int total = s_pool.Count + s_active.Count;
            for (int i = s_pool.Count; i < PrewarmCount && total < MaxPoolSize; i++, total++)
            {
                DamagePopup popup = Create();
                popup.gameObject.SetActive(false);
                s_pool.Push(popup);
            }
        }

        /// <summary>Destroys every pooled and active damage popup and clears the pool for test teardown isolation.</summary>
        public static void ClearPoolForTests()
        {
            DestroyPopupCollection(s_pool);
            for (int i = 0; i < s_active.Count; i++)
            {
                DamagePopup popup = s_active[i];
                if (popup == null)
                    continue;
                popup._isActiveInList = false;
                DestroyPopupObject(popup.gameObject);
            }
            s_active.Clear();
            s_pool.Clear();
            s_lastSpawnUnscaledTime = -10f;
            s_stackSlotIndex = 0;
        }

        private static DamagePopup AcquirePopup()
        {
            Prewarm();

            DamagePopup popup = null;
            while (popup == null && s_pool.Count > 0)
                popup = s_pool.Pop();

            if (popup == null)
            {
                if (s_active.Count >= MaxPoolSize)
                {
                    // Recycle oldest live popup to enforce hard cap of 64 instances.
                    for (int i = 0; i < s_active.Count; i++)
                    {
                        if (s_active[i] != null)
                        {
                            popup = s_active[i];
                            s_active.RemoveAt(i);
                            popup._isActiveInList = false;
                            break;
                        }
                    }
                }

                if (popup == null)
                    popup = Create();
            }

            return popup;
        }

        private static Vector3 ApplyAntiOverlapSlot(Vector3 basePosition)
        {
            float now = Time.unscaledTime;
            if (now - s_lastSpawnUnscaledTime > StackResetWindow)
                s_stackSlotIndex = 0;
            else
                s_stackSlotIndex = (s_stackSlotIndex + 1) % VerticalStackSlots.Length;

            s_lastSpawnUnscaledTime = now;
            return new Vector3(basePosition.x, basePosition.y + VerticalStackSlots[s_stackSlotIndex], basePosition.z);
        }

        private static void CompactDeadEntries()
        {
            s_liveScratch.Clear();
            while (s_pool.Count > 0)
            {
                DamagePopup entry = s_pool.Pop();
                if (entry != null)
                    s_liveScratch.Add(entry);
            }
            for (int i = s_liveScratch.Count - 1; i >= 0; i--)
                s_pool.Push(s_liveScratch[i]);
            s_liveScratch.Clear();

            for (int i = s_active.Count - 1; i >= 0; i--)
            {
                if (s_active[i] == null)
                    s_active.RemoveAt(i);
            }
        }

        private static DamagePopup Create()
        {
            int vfxLayer = SortingLayer.NameToID("VFX");

            var go = new GameObject("DamagePopup");
            var text = go.AddComponent<TextMesh>();
            ConfigureTextMesh(text);

            var renderer = go.GetComponent<MeshRenderer>();
            if (s_font != null)
                renderer.sharedMaterial = s_font.material;
            if (vfxLayer != 0)
                renderer.sortingLayerID = vfxLayer;
            renderer.sortingOrder = SortingOrder;

            // Crisp dark drop-shadow child TextMesh (#0D0A0E, SortingOrder - 1, offset (0.03, -0.03, 0)).
            var shadowGo = new GameObject("Shadow");
            shadowGo.transform.SetParent(go.transform, false);
            shadowGo.transform.localPosition = ShadowOffset;
            var shadowText = shadowGo.AddComponent<TextMesh>();
            ConfigureTextMesh(shadowText);
            shadowText.color = ShadowColor;

            var shadowRenderer = shadowGo.GetComponent<MeshRenderer>();
            if (s_font != null)
                shadowRenderer.sharedMaterial = s_font.material;
            if (vfxLayer != 0)
                shadowRenderer.sortingLayerID = vfxLayer;
            shadowRenderer.sortingOrder = SortingOrder - 1;

            DamagePopup popup = go.AddComponent<DamagePopup>();
            popup._text = text;
            popup._renderer = renderer;
            popup._shadowText = shadowText;
            popup._shadowRenderer = shadowRenderer;
            popup._cachedTransform = go.transform;
            return popup;
        }

        private static void ConfigureTextMesh(TextMesh mesh)
        {
            mesh.font = s_font;
            mesh.fontSize = FontSize;
            mesh.characterSize = 0.08f;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.fontStyle = FontStyle.Bold;
        }

        private static Font LoadPopupFont()
        {
            // Load curated OFL display font from Resources HudFontCatalog without coupling Enemies.asmdef to HUD.asmdef.
            ScriptableObject catalog = Resources.Load<ScriptableObject>("HudFontCatalog");
            if (catalog != null)
            {
                PropertyInfo prop = catalog.GetType().GetProperty("DisplayFont", BindingFlags.Instance | BindingFlags.Public);
                if (prop != null && prop.GetValue(catalog) is Font displayFont && displayFont != null)
                    return displayFont;
            }

#if UNITY_EDITOR
            Font editorFont = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/Art/Fonts/crimson_pro_bold.ttf");
            if (editorFont != null)
                return editorFont;
#endif
            try
            {
                return Font.CreateDynamicFontFromOSFont(new[] { "Georgia", "Palatino Linotype", "Cambria" }, FontSize);
            }
            catch
            {
                return null;
            }
        }

        private void Play(Vector3 position, string label, Color color, int direction, float baseScale, float lifetime)
        {
            _cachedTransform.position = position;
            _text.text = label;
            _text.color = color;
            if (_shadowText != null)
            {
                _shadowText.text = label;
                _shadowText.color = ShadowColor;
            }

            _baseScale = baseScale;
            _lifetime = lifetime;
            int dir = direction == 0 ? (Random.value < 0.5f ? -1 : 1) : (direction > 0 ? 1 : -1);
            _velocity = new Vector2(dir * Random.Range(0.85f, 1.75f), Random.Range(3.4f, 4.3f));
            _age = 0f;
            _cachedTransform.localScale = new Vector3(_baseScale, _baseScale, 1f);
            SetAlpha(1f);

            if (!_isActiveInList)
            {
                s_active.Add(this);
                _isActiveInList = true;
            }

            gameObject.SetActive(true);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _age += dt;
            if (_age >= _lifetime)
            {
                ReturnToPool();
                return;
            }

            _velocity.y -= Gravity * dt;
            _cachedTransform.position += (Vector3)(_velocity * dt);

            // Dead Cells PopDamage.hx scaleY squash/stretch punch: 1.0 -> 1.45 (50ms) -> 1.0 (100ms).
            float scaleX;
            float scaleY;
            if (_age < StretchTime)
            {
                float t = _age / StretchTime;
                scaleY = Mathf.Lerp(1.0f, 1.45f, t);
                scaleX = Mathf.Lerp(1.0f, 0.88f, t);
            }
            else if (_age < StretchTime + SettleTime)
            {
                float t = (_age - StretchTime) / SettleTime;
                scaleY = Mathf.Lerp(1.45f, 1.0f, t);
                scaleX = Mathf.Lerp(0.88f, 1.0f, t);
            }
            else
            {
                scaleX = 1.0f;
                scaleY = 1.0f;
            }

            _cachedTransform.localScale = new Vector3(_baseScale * scaleX, _baseScale * scaleY, 1f);

            float fadeStart = _lifetime * 0.5f;
            if (_age > fadeStart)
                SetAlpha(Mathf.Clamp01((_lifetime - _age) / (_lifetime - fadeStart)));
        }

        private void OnDestroy()
        {
            if (_isActiveInList)
            {
                s_active.Remove(this);
                _isActiveInList = false;
            }
        }

        private void ReturnToPool()
        {
            if (_isActiveInList)
            {
                s_active.Remove(this);
                _isActiveInList = false;
            }

            gameObject.SetActive(false);
            if (s_pool.Count < MaxPoolSize)
                s_pool.Push(this);
            else
                DestroyPopupObject(gameObject);
        }

        private void SetAlpha(float alpha)
        {
            if (s_block == null)
                s_block = new MaterialPropertyBlock();

            s_block.SetColor(s_colorId, new Color(1f, 1f, 1f, alpha));
            if (_renderer != null)
                _renderer.SetPropertyBlock(s_block);
            if (_shadowRenderer != null)
                _shadowRenderer.SetPropertyBlock(s_block);
        }

        private static void DestroyPopupCollection(Stack<DamagePopup> stack)
        {
            while (stack.Count > 0)
            {
                DamagePopup popup = stack.Pop();
                if (popup != null)
                    DestroyPopupObject(popup.gameObject);
            }
        }

        private static void DestroyPopupObject(GameObject go)
        {
            if (go == null)
                return;

            if (Application.isPlaying)
                Destroy(go);
            else
                DestroyImmediate(go);
        }
    }
}
