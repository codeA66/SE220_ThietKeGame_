using System;
using System.Reflection;
using DeadCells.Core;
using UnityEngine;

namespace DeadCells.Player
{
    [DisallowMultipleComponent]
    public sealed class PowerScrollPickup : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float _range = 1.35f;
        [SerializeField] private GameObject _prompt;
        [SerializeField] private Transform _icon;
        [SerializeField] private SpriteRenderer _vessel;
        [SerializeField] private Sprite _emptyVessel;
        [SerializeField] private GameObject _glow;
        [Tooltip("Gold paid on confirmation. Zero makes the scroll free.")]
        [SerializeField, Min(0)] private int _goldCost;

        private Vector3 _iconOrigin;
        private Sprite _sealedVessel;
        private TextMesh _promptMesh;
        private string _promptTemplate;
        private bool _deviceSubscribed;
        private bool _focused;
        private bool _consumed;

        public bool IsAvailable => isActiveAndEnabled && !_consumed;
        public int GoldCost => Mathf.Max(0, _goldCost);
        public Vector3 IconPosition => _icon != null ? _icon.position : transform.position;

        private void Awake()
        {
            if (_icon != null)
                _iconOrigin = _icon.localPosition;
            if (_vessel != null)
                _sealedVessel = _vessel.sprite;
            InitializePromptVisuals();
        }

        private void OnEnable()
        {
            InitializePromptVisuals();
            SubscribeDeviceChanges();
            RefreshPromptText();
        }

        private void OnDisable()
        {
            UnsubscribeDeviceChanges();
        }

        private void OnDestroy()
        {
            UnsubscribeDeviceChanges();
        }

        private void Update()
        {
            if (_icon != null)
                _icon.localPosition = _iconOrigin + Vector3.up * (0.10f * Mathf.Sin(3f * Time.time));

            if (_focused && _prompt != null)
            {
                bool shouldShow = !MenuPauseState.IsPaused && !_consumed;
                if (_prompt.activeSelf != shouldShow)
                {
                    if (shouldShow)
                        RefreshPromptText();
                    _prompt.SetActive(shouldShow);
                }
            }
        }

        public bool TryGetDistance(Vector2 position, out float distanceSquared)
        {
            distanceSquared = ((Vector2)transform.position - position).sqrMagnitude;
            return IsAvailable && distanceSquared <= _range * _range;
        }

        public void SetFocused(bool focused)
        {
            _focused = focused && !_consumed;
            bool show = _focused && !MenuPauseState.IsPaused;
            if (show)
                RefreshPromptText();
            if (_prompt != null && _prompt.activeSelf != show)
                _prompt.SetActive(show);
        }

        public void Reveal(bool revealed)
        {
            SetFocused(false);
            if (_icon != null)
                _icon.gameObject.SetActive(!revealed);
            if (_glow != null)
                _glow.SetActive(!revealed);
            if (_vessel != null)
                _vessel.sprite = revealed ? _emptyVessel : _sealedVessel;
        }

        internal void Consume()
        {
            _consumed = true;
            Reveal(true);
            enabled = false;
        }

        private void InitializePromptVisuals()
        {
            if (_prompt == null)
                return;

            if (_promptMesh == null)
                _promptMesh = _prompt.GetComponentInChildren<TextMesh>(true);

            if (_promptMesh == null)
                return;

            if (string.IsNullOrEmpty(_promptTemplate))
                _promptTemplate = PlayerWorldPromptUtility.BuildPromptTemplate(_promptMesh.text, prependBadgeIfMissing: true);

            RefreshPromptText();
            PlayerWorldPromptUtility.EnsureTextMeshDarkBacking(_promptMesh);
        }

        private void RefreshPromptText()
        {
            if (_promptMesh == null)
                return;

            if (string.IsNullOrEmpty(_promptTemplate))
                _promptTemplate = PlayerWorldPromptUtility.BuildPromptTemplate(_promptMesh.text, prependBadgeIfMissing: true);

            string formatted = PlayerWorldPromptUtility.FormatPromptFromTemplate(_promptTemplate);
            if (!string.Equals(_promptMesh.text, formatted, StringComparison.Ordinal))
            {
                _promptMesh.text = formatted;
                PlayerWorldPromptUtility.EnsureTextMeshDarkBacking(_promptMesh);
            }
        }

        private void HandleDeviceChanged(bool _)
        {
            RefreshPromptText();
        }

        private void SubscribeDeviceChanges()
        {
            if (_deviceSubscribed)
                return;

            PlayerWorldPromptUtility.SubscribeDeviceChanged(HandleDeviceChanged);
            _deviceSubscribed = true;
        }

        private void UnsubscribeDeviceChanges()
        {
            if (!_deviceSubscribed)
                return;

            PlayerWorldPromptUtility.UnsubscribeDeviceChanged(HandleDeviceChanged);
            _deviceSubscribed = false;
        }
    }

    /// <summary>
    /// Reflection bridge to DeadCells.HUD.InputPromptGlyphProvider (avoiding a circular Player -> HUD asmdef edge)
    /// plus crisp dark obsidian + gold hairline world-space backing panels for legacy TextMesh prompts.
    /// </summary>
    internal static class PlayerWorldPromptUtility
    {
        public const string BackingObjectName = "PromptBacking";
        public const string BorderObjectName = "PromptGoldBorder";
        private const string BadgeToken = "{KEY}";

        private static readonly Color32 ObsidianFill = new Color32(13, 15, 22, 234);
        private static readonly Color32 GoldBorder = new Color32(204, 170, 92, 232);

        private static bool s_resolved;
        private static MethodInfo s_ensureListeningMethod;
        private static MethodInfo s_formatKeyBadgeMethod;
        private static EventInfo s_deviceChangedEvent;
        private static object s_interactActionEnumValue;
        private static Sprite s_solidUnitSprite;
        private static Material s_unlitSpriteMat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            s_resolved = false;
            s_ensureListeningMethod = null;
            s_formatKeyBadgeMethod = null;
            s_deviceChangedEvent = null;
            s_interactActionEnumValue = null;
        }

        public static string FormatInteractBadge()
        {
            EnsureResolved();
            if (s_formatKeyBadgeMethod != null && s_interactActionEnumValue != null)
            {
                try
                {
                    if (s_formatKeyBadgeMethod.Invoke(null, new[] { s_interactActionEnumValue }) is string badge &&
                        !string.IsNullOrEmpty(badge))
                    {
                        return badge;
                    }
                }
                catch
                {
                    // Fall back to default KBM badge if HUD provider is unavailable in isolated EditMode tests.
                }
            }

            return "[E]";
        }

        public static void SubscribeDeviceChanged(Action<bool> handler)
        {
            if (handler == null)
                return;

            EnsureResolved();
            try
            {
                s_ensureListeningMethod?.Invoke(null, null);
                s_deviceChangedEvent?.AddEventHandler(null, handler);
            }
            catch
            {
                // Safe no-op in isolated EditMode environments without HUD assembly.
            }
        }

        public static void UnsubscribeDeviceChanged(Action<bool> handler)
        {
            if (handler == null)
                return;

            EnsureResolved();
            try
            {
                s_deviceChangedEvent?.RemoveEventHandler(null, handler);
            }
            catch
            {
                // Safe no-op during domain reload teardown.
            }
        }

        public static string BuildPromptTemplate(string rawText, bool prependBadgeIfMissing)
        {
            if (string.IsNullOrEmpty(rawText))
                return prependBadgeIfMissing ? BadgeToken : string.Empty;

            string normalized = rawText
                .Replace("[E / △ / Y]", BadgeToken)
                .Replace("[E/△/Y]", BadgeToken)
                .Replace("[E / Y]", BadgeToken)
                .Replace("[E/Y]", BadgeToken)
                .Replace("[E]", BadgeToken)
                .Replace("[Y]", BadgeToken);

            if (normalized.IndexOf(BadgeToken, StringComparison.Ordinal) >= 0)
                return normalized;

            return prependBadgeIfMissing ? $"{BadgeToken} {normalized.TrimStart()}" : normalized;
        }

        public static string FormatPromptFromTemplate(string template)
        {
            if (string.IsNullOrEmpty(template))
                return string.Empty;

            return template.Replace(BadgeToken, FormatInteractBadge());
        }

        public static void EnsureTextMeshDarkBacking(TextMesh textMesh)
        {
            if (textMesh == null)
                return;

            // Keep TextMesh crisp and legible above dark obsidian backing.
            if (textMesh.color.a > 0f && textMesh.color.r < 0.7f && textMesh.color.g < 0.7f && textMesh.color.b < 0.7f)
                textMesh.color = new Color(0.97f, 0.94f, 0.86f, 1f);

            Transform host = textMesh.transform;
            var meshRenderer = textMesh.GetComponent<MeshRenderer>();
            int vfxLayerId = SortingLayer.NameToID("VFX");
            int sortingLayerId = meshRenderer != null && meshRenderer.sortingLayerID != 0
                ? meshRenderer.sortingLayerID
                : (vfxLayerId != 0 ? vfxLayerId : 0);
            int textOrder = meshRenderer != null ? Mathf.Max(meshRenderer.sortingOrder, 15) : 15;
            if (meshRenderer != null)
            {
                if (sortingLayerId != 0)
                    meshRenderer.sortingLayerID = sortingLayerId;
                meshRenderer.sortingOrder = textOrder;
            }

            MeasureTextMeshLocalExtents(textMesh, out Vector2 centerLocal, out Vector2 sizeLocal);
            float padX = 0.34f;
            float padY = 0.22f;
            float borderThickness = 0.055f;

            Vector2 fillSize = new Vector2(Mathf.Max(1.45f, sizeLocal.x + padX), Mathf.Max(0.46f, sizeLocal.y + padY));
            Vector2 borderSize = new Vector2(fillSize.x + borderThickness * 2f, fillSize.y + borderThickness * 2f);

            // Preserve an editor-baked 9-slice VaultA_UiFrame9Slice PromptBacking when already present.
            Transform existingBacking = host.Find(BackingObjectName);
            if (existingBacking != null &&
                existingBacking.TryGetComponent<SpriteRenderer>(out var existingSr) &&
                existingSr.sprite != null &&
                existingSr.drawMode == SpriteDrawMode.Sliced)
            {
                existingSr.transform.localPosition = new Vector3(centerLocal.x, centerLocal.y, 0.01f);
                existingSr.transform.localRotation = Quaternion.identity;
                existingSr.transform.localScale = Vector3.one;
                existingSr.size = fillSize;
                if (sortingLayerId != 0)
                    existingSr.sortingLayerID = sortingLayerId;
                existingSr.sortingOrder = textOrder - 1;
                return;
            }

            SpriteRenderer borderSr = EnsureBackingChild(host, BorderObjectName);
            SpriteRenderer fillSr = EnsureBackingChild(host, BackingObjectName);

            ConfigurePanelSprite(borderSr, centerLocal, borderSize, GoldBorder, sortingLayerId, textOrder - 2, zOffset: 0.02f);
            ConfigurePanelSprite(fillSr, centerLocal, fillSize, ObsidianFill, sortingLayerId, textOrder - 1, zOffset: 0.01f);
        }

        private static SpriteRenderer EnsureBackingChild(Transform parent, string childName)
        {
            Transform existing = parent.Find(childName);
            GameObject go;
            if (existing != null)
            {
                go = existing.gameObject;
            }
            else
            {
                go = new GameObject(childName);
                go.transform.SetParent(parent, false);
            }

            return go.TryGetComponent<SpriteRenderer>(out var sr) ? sr : go.AddComponent<SpriteRenderer>();
        }

        private static void ConfigurePanelSprite(
            SpriteRenderer sr,
            Vector2 centerLocal,
            Vector2 sizeLocal,
            Color32 color,
            int sortingLayerId,
            int sortingOrder,
            float zOffset)
        {
            if (sr == null)
                return;

            sr.transform.localPosition = new Vector3(centerLocal.x, centerLocal.y, zOffset);
            sr.transform.localRotation = Quaternion.identity;
            sr.transform.localScale = new Vector3(sizeLocal.x, sizeLocal.y, 1f);
            if (sr.sprite == null)
                sr.sprite = GetSolidUnitSprite();
            sr.color = color;
            if (sortingLayerId != 0)
                sr.sortingLayerID = sortingLayerId;
            sr.sortingOrder = sortingOrder;

            Material mat = GetUnlitSpriteMaterial();
            if (mat != null && (sr.sharedMaterial == null || sr.sharedMaterial.shader == null ||
                sr.sharedMaterial.shader.name.IndexOf("Lit", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                sr.sharedMaterial = mat;
            }
        }

        private static void MeasureTextMeshLocalExtents(TextMesh textMesh, out Vector2 centerLocal, out Vector2 sizeLocal)
        {
            string text = textMesh.text ?? string.Empty;
            string[] lines = text.Split('\n');
            int lineCount = Mathf.Max(1, lines.Length);
            int maxChars = 1;
            for (int i = 0; i < lines.Length; i++)
            {
                int len = lines[i] != null ? lines[i].TrimEnd('\r').Length : 0;
                if (len > maxChars)
                    maxChars = len;
            }

            float fontSize = textMesh.fontSize > 0 ? textMesh.fontSize : 48f;
            float charSize = textMesh.characterSize > 0.0001f ? textMesh.characterSize : 0.045f;
            float unitScale = charSize * (fontSize / 10f);
            float lineSpacing = Mathf.Max(0.85f, textMesh.lineSpacing);

            float estWidth = maxChars * unitScale * 0.56f;
            float estHeight = lineCount * unitScale * 1.18f * (lineCount > 1 ? lineSpacing : 1f);

            if (textMesh.TryGetComponent<MeshRenderer>(out var mr))
            {
                Bounds wb = mr.bounds;
                if (wb.size.x > 0.05f && wb.size.y > 0.05f)
                {
                    Vector3 lossy = textMesh.transform.lossyScale;
                    float sx = Mathf.Abs(lossy.x) > 1e-4f ? Mathf.Abs(lossy.x) : 1f;
                    float sy = Mathf.Abs(lossy.y) > 1e-4f ? Mathf.Abs(lossy.y) : 1f;
                    estWidth = Mathf.Max(estWidth, wb.size.x / sx);
                    estHeight = Mathf.Max(estHeight, wb.size.y / sy);
                }
            }

            float offsetY = 0f;
            switch (textMesh.anchor)
            {
                case TextAnchor.LowerLeft:
                case TextAnchor.LowerCenter:
                case TextAnchor.LowerRight:
                    offsetY = estHeight * 0.5f;
                    break;
                case TextAnchor.UpperLeft:
                case TextAnchor.UpperCenter:
                case TextAnchor.UpperRight:
                    offsetY = -estHeight * 0.5f;
                    break;
            }

            float offsetX = 0f;
            switch (textMesh.anchor)
            {
                case TextAnchor.UpperLeft:
                case TextAnchor.MiddleLeft:
                case TextAnchor.LowerLeft:
                    offsetX = estWidth * 0.5f;
                    break;
                case TextAnchor.UpperRight:
                case TextAnchor.MiddleRight:
                case TextAnchor.LowerRight:
                    offsetX = -estWidth * 0.5f;
                    break;
            }

            centerLocal = new Vector2(offsetX, offsetY);
            sizeLocal = new Vector2(estWidth, estHeight);
        }

        private static Sprite GetSolidUnitSprite()
        {
            if (s_solidUnitSprite != null)
                return s_solidUnitSprite;

            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, mipChain: false)
            {
                name = "PlayerWorldPrompt_1x1",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            tex.SetPixel(0, 0, Color.white);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);

            s_solidUnitSprite = Sprite.Create(tex, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
            s_solidUnitSprite.name = "PlayerWorldPrompt_UnitSprite";
            s_solidUnitSprite.hideFlags = HideFlags.HideAndDontSave;
            return s_solidUnitSprite;
        }

        private static Material GetUnlitSpriteMaterial()
        {
            if (s_unlitSpriteMat != null)
                return s_unlitSpriteMat;

            Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default");
            if (shader == null)
                return null;

            s_unlitSpriteMat = new Material(shader)
            {
                name = "Mat_PlayerWorldPrompt_Unlit",
                hideFlags = HideFlags.HideAndDontSave
            };
            return s_unlitSpriteMat;
        }

        private static void EnsureResolved()
        {
            if (s_resolved)
                return;
            s_resolved = true;

            Type providerType = Type.GetType("DeadCells.HUD.InputPromptGlyphProvider, HUD", throwOnError: false);
            Type actionType = Type.GetType("DeadCells.HUD.PromptAction, HUD", throwOnError: false);

            if (providerType == null || actionType == null)
            {
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length && (providerType == null || actionType == null); i++)
                {
                    if (providerType == null)
                        providerType = assemblies[i].GetType("DeadCells.HUD.InputPromptGlyphProvider", throwOnError: false);
                    if (actionType == null)
                        actionType = assemblies[i].GetType("DeadCells.HUD.PromptAction", throwOnError: false);
                }
            }

            if (providerType == null || actionType == null)
                return;

            s_ensureListeningMethod = providerType.GetMethod("EnsureListening", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
            s_formatKeyBadgeMethod = providerType.GetMethod("FormatKeyBadge", BindingFlags.Public | BindingFlags.Static, null, new[] { actionType }, null);
            s_deviceChangedEvent = providerType.GetEvent("DeviceChanged", BindingFlags.Public | BindingFlags.Static);
            try
            {
                s_interactActionEnumValue = Enum.Parse(actionType, "Interact");
            }
            catch
            {
                s_interactActionEnumValue = null;
            }
        }
    }
}
