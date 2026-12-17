using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadCells.HUD
{
    /// <summary>
    /// Builds and manages the Bellwell Gothic uGUI minimap hierarchy:
    /// a translucent 324x236 bottom-right corner frame (0px overhang above Run stats)
    /// and a toggleable 86%x84% fullscreen map overlay with zoom, pan, localized biome header,
    /// dynamic KBM/Gamepad controls, and a 2-row 8-item Vietnamese legend.
    /// Every Graphic under MinimapCanvas keeps raycastTarget = false.
    /// </summary>
    public sealed class MinimapOverlayView
    {
        private const float ReferenceWidth = 1920f;
        private const float ReferenceHeight = 1080f;
        private const float MinZoom = 1.0f;
        private const float MaxZoom = 5.0f;
        private const float CornerTotalWidth = 324f;
        private const float CornerTotalHeight = 236f;

        private static readonly Color CornerBackdrop = new Color32(13, 10, 14, 122); // ~0.48 alpha (Dead Cells floor)
        private static readonly Color FullBackdrop = new Color32(13, 10, 14, 236);
        private static readonly Color OverlayScrim = new Color32(6, 5, 10, 224);
        private static readonly Color HeaderBarFill = new Color32(18, 15, 22, 242);
        private static readonly Color LegendBarFill = new Color32(15, 12, 19, 242);
        private static readonly Color ViewportFill = new Color32(8, 10, 16, 224);
        private static readonly Color AccentGold = GothicUiChrome.BrightGold;
        private static readonly Color TarnishedGold = GothicUiChrome.TarnishedGold;
        private static readonly Color TextPrimary = GothicUiChrome.BoneBright;
        private static readonly Color TextMuted = GothicUiChrome.MutedAsh;

        private readonly Canvas _canvas;
        private readonly GameObject _cornerRoot;
        private readonly RawImage _cornerImage;
        private readonly Text _cornerHintText;
        private readonly Text _cornerStatusText;
        private readonly GameObject _fullRoot;
        private readonly RectTransform _fullViewport;
        private readonly RectTransform _fullMapRect;
        private readonly RawImage _fullImage;
        private readonly Text _fullHeaderMeta;
        private readonly Text _fullControlsText;

        private float _zoom = 2.5f;
        private Vector2 _panOffset;
        private Vector2Int _fullTextureSize;
        private int _lastPercent = -1;
        private float _lastHeaderZoom = -1f;
        private string _cachedSceneName;
        private string _cachedBiomeTitle;

        public bool IsFullMapOpen => _fullRoot != null && _fullRoot.activeSelf;
        public float Zoom => _zoom;

        public MinimapOverlayView(Transform owner, Texture2D cornerTexture, Vector2 cornerMapSize)
        {
            var canvasGo = new GameObject("MinimapCanvas");
            canvasGo.transform.SetParent(owner, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 15;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
            scaler.matchWidthOrHeight = 0.5f;

            BuildCornerPanel(canvasGo.transform, cornerTexture, cornerMapSize,
                out _cornerRoot, out _cornerImage, out _cornerHintText, out _cornerStatusText);
            BuildFullOverlay(canvasGo.transform,
                out _fullRoot, out _fullViewport, out _fullMapRect, out _fullImage, out _fullHeaderMeta, out _fullControlsText);

            RefreshInputPrompts();
            _fullRoot.SetActive(false);
        }

        public void SetCornerVisible(bool visible)
        {
            if (_cornerRoot != null && _cornerRoot.activeSelf != visible)
                _cornerRoot.SetActive(visible);
        }

        public void SetFullMapOpen(bool open)
        {
            if (_fullRoot == null)
                return;
            _fullRoot.SetActive(open);
            _canvas.sortingOrder = open ? 80 : 15;
            if (open)
            {
                RefreshInputPrompts();
                ResetCameraToCenter();
            }
        }

        public void UpdateCornerTexture(Texture2D texture)
        {
            if (_cornerImage != null && _cornerImage.texture != texture)
                _cornerImage.texture = texture;
        }

        public void UpdateFullTexture(Texture2D texture, int cellsWide, int cellsHigh)
        {
            if (_fullImage == null || _fullMapRect == null)
                return;

            _fullImage.texture = texture;
            _fullTextureSize = new Vector2Int(Mathf.Max(1, cellsWide), Mathf.Max(1, cellsHigh));
            // 4 reference pixels per cell at 1x zoom keeps silhouettes crisp at every zoom stop.
            _fullMapRect.sizeDelta = new Vector2(_fullTextureSize.x * 4f, _fullTextureSize.y * 4f);
            ApplyPanAndZoom();
        }

        public void UpdateStatusText(int exploredCells)
        {
            int fallbackPercent = exploredCells <= 0
                ? 0
                : Mathf.Clamp(Mathf.RoundToInt(exploredCells * 100f / 1200f), 1, 100);
            UpdateStatusText(exploredCells, fallbackPercent);
        }

        public void UpdateStatusText(int exploredCells, int explorationPercent)
        {
            int clampedPercent = Mathf.Clamp(explorationPercent, 0, 100);
            string activeScene = SceneManager.GetActiveScene().name ?? string.Empty;
            bool sceneChanged = !string.Equals(_cachedSceneName, activeScene, System.StringComparison.Ordinal);
            if (sceneChanged)
            {
                _cachedSceneName = activeScene;
                _cachedBiomeTitle = FormatBiomeTitle(activeScene);
            }

            bool percentChanged = clampedPercent != _lastPercent;
            bool zoomChanged = !Mathf.Approximately(_zoom, _lastHeaderZoom);
            if (!percentChanged && !zoomChanged && !sceneChanged)
                return;

            _lastPercent = clampedPercent;
            _lastHeaderZoom = _zoom;

            if (percentChanged && _cornerStatusText != null)
                _cornerStatusText.text = $"{_lastPercent}%";
            if (_fullHeaderMeta != null)
                _fullHeaderMeta.text = $"{_cachedBiomeTitle}  ·  {_lastPercent}% KHÁM PHÁ  ·  {_zoom:0.0}x";
        }

        public void RefreshInputPrompts()
        {
            if (_cornerHintText != null)
            {
                string mapKey = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Map);
                _cornerHintText.text = $"{mapKey} BẢN ĐỒ";
            }

            if (_fullControlsText != null)
            {
                if (InputPromptGlyphProvider.IsGamepadActive)
                {
                    _fullControlsText.text = "[View/B] Đóng  ·  [LT/RT] Phóng  ·  [L-Stick] Di chuyển  ·  [A] Về giữa";
                }
                else
                {
                    _fullControlsText.text = "[Tab/Esc] Đóng  ·  [Cuộn/+-] Phóng  ·  [Kéo/WASD] Di chuyển  ·  [R] Về giữa";
                }
            }
        }

        public void AdjustZoom(float delta)
        {
            float next = Mathf.Clamp(_zoom + delta, MinZoom, MaxZoom);
            if (Mathf.Approximately(next, _zoom))
                return;
            _zoom = next;
            ApplyPanAndZoom();
            UpdateStatusText(0, _lastPercent);
        }

        public void Pan(Vector2 deltaReferencePixels)
        {
            _panOffset += deltaReferencePixels;
            ApplyPanAndZoom();
        }

        public void CenterOnNormalized(Vector2 normalizedInFullMap)
        {
            Vector2 scaledSize = _fullMapRect.sizeDelta * _zoom;
            Vector2 localFromCenter = new Vector2(
                (normalizedInFullMap.x - 0.5f) * scaledSize.x,
                (normalizedInFullMap.y - 0.5f) * scaledSize.y);
            _panOffset = -localFromCenter;
            ApplyPanAndZoom();
        }

        public void ResetCameraToCenter()
        {
            _panOffset = Vector2.zero;
            ApplyPanAndZoom();
        }

        private void ApplyPanAndZoom()
        {
            if (_fullMapRect == null || _fullViewport == null)
                return;

            _fullMapRect.localScale = new Vector3(_zoom, _zoom, 1f);
            Vector2 scaledHalf = _fullMapRect.sizeDelta * (_zoom * 0.5f);
            Vector2 viewHalf = _fullViewport.rect.size * 0.5f;
            float maxX = Mathf.Max(0f, scaledHalf.x - viewHalf.x + 80f);
            float maxY = Mathf.Max(0f, scaledHalf.y - viewHalf.y + 80f);
            _panOffset.x = Mathf.Clamp(_panOffset.x, -maxX, maxX);
            _panOffset.y = Mathf.Clamp(_panOffset.y, -maxY, maxY);
            _fullMapRect.anchoredPosition = _panOffset;
        }

        private static void BuildCornerPanel(
            Transform parent,
            Texture2D cornerTexture,
            Vector2 cornerMapSize,
            out GameObject cornerRoot,
            out RawImage mapImage,
            out Text hintText,
            out Text statusText)
        {
            const float footerHeight = 32f;
            float totalWidth = Mathf.Max(CornerTotalWidth, cornerMapSize.x + 16f);
            float totalHeight = Mathf.Max(CornerTotalHeight, cornerMapSize.y + footerHeight + 16f);
            // Exact 0px horizontal overhang over 324x66 Stat Cards @ (-36, 36): corner sits at (-36, 114).
            float bottomOffset = HasBottomRightStatsStrip() ? 114f : 36f;

            RectTransform outer = CreateRect("CornerMinimap", parent);
            outer.anchorMin = new Vector2(1f, 0f);
            outer.anchorMax = new Vector2(1f, 0f);
            outer.pivot = new Vector2(1f, 0f);
            outer.anchoredPosition = new Vector2(-36f, bottomOffset);
            outer.sizeDelta = new Vector2(totalWidth, totalHeight);
            AddImage(outer.gameObject, CornerBackdrop);
            cornerRoot = outer.gameObject;

            // 9-slice Gothic frame placed BEHIND MapTexture and Footer labels so zero text is clipped.
            AddNineSliceFrame(outer, TarnishedGold, 6.0f, behindContent: true);

            RectTransform mapRect = CreateRect("MapTexture", outer);
            Stretch(mapRect, 10f, footerHeight + 8f, 10f, 10f);
            mapImage = mapRect.gameObject.AddComponent<RawImage>();
            mapImage.texture = cornerTexture;
            mapImage.raycastTarget = false;

            // Hairline footer separator inside the 9-slice frame.
            RectTransform divider = CreateRect("FooterDivider", outer);
            divider.anchorMin = new Vector2(0f, 0f);
            divider.anchorMax = new Vector2(1f, 0f);
            divider.pivot = new Vector2(0.5f, 0f);
            divider.anchoredPosition = new Vector2(0f, footerHeight + 5f);
            divider.sizeDelta = new Vector2(-18f, 1f);
            AddImage(divider.gameObject, new Color(TarnishedGold.r, TarnishedGold.g, TarnishedGold.b, 0.58f));

            RectTransform hintRect = CreateRect("HintLabel", outer);
            hintRect.anchorMin = new Vector2(0f, 0f);
            hintRect.anchorMax = new Vector2(0.68f, 0f);
            hintRect.pivot = new Vector2(0f, 0f);
            hintRect.anchoredPosition = new Vector2(12f, 6f);
            hintRect.sizeDelta = new Vector2(0f, footerHeight - 4f);
            hintText = AddText(hintRect.gameObject, "[Tab] BẢN ĐỒ", 17, TextMuted, TextAnchor.MiddleLeft, GothicUiChrome.ResolveMonoFont());

            RectTransform statusRect = CreateRect("StatusLabel", outer);
            statusRect.anchorMin = new Vector2(0.68f, 0f);
            statusRect.anchorMax = new Vector2(1f, 0f);
            statusRect.pivot = new Vector2(1f, 0f);
            statusRect.anchoredPosition = new Vector2(-12f, 6f);
            statusRect.sizeDelta = new Vector2(0f, footerHeight - 4f);
            statusText = AddText(statusRect.gameObject, "0%", 18, AccentGold, TextAnchor.MiddleRight, GothicUiChrome.ResolveMonoFont());
        }

        private static void BuildFullOverlay(
            Transform parent,
            out GameObject fullRoot,
            out RectTransform viewportRect,
            out RectTransform mapRect,
            out RawImage mapImage,
            out Text headerMeta,
            out Text controlsText)
        {
            RectTransform scrim = CreateRect("FullMapOverlay", parent);
            Stretch(scrim, 0f, 0f, 0f, 0f);
            AddImage(scrim.gameObject, OverlayScrim);
            fullRoot = scrim.gameObject;

            // Centered 86% x 84% gothic map window.
            RectTransform window = CreateRect("Window", scrim);
            window.anchorMin = new Vector2(0.07f, 0.08f);
            window.anchorMax = new Vector2(0.93f, 0.92f);
            window.offsetMin = Vector2.zero;
            window.offsetMax = Vector2.zero;
            AddImage(window.gameObject, FullBackdrop);

            // 9-slice Gothic frame BEHIND Header, Viewport, and 2-row Legend so all 8 legend items stay 100% unclipped.
            AddNineSliceFrame(window, Color.white, 4.8f, behindContent: true);

            // Header bar (Title 0.00..0.52, Controls 0.54..1.00 — strictly non-overlapping).
            RectTransform header = CreateRect("Header", window);
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = new Vector2(1f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.anchoredPosition = new Vector2(0f, -12f);
            header.sizeDelta = new Vector2(-24f, 60f);
            AddImage(header.gameObject, HeaderBarFill);

            RectTransform titleRect = CreateRect("Title", header);
            titleRect.anchorMin = new Vector2(0f, 0f);
            titleRect.anchorMax = new Vector2(0.52f, 1f);
            titleRect.offsetMin = new Vector2(20f, 0f);
            titleRect.offsetMax = new Vector2(-8f, 0f);
            headerMeta = AddText(titleRect.gameObject, FormatBiomeTitle(), 24, TextPrimary, TextAnchor.MiddleLeft, GothicUiChrome.ResolveDisplayFont());
            headerMeta.resizeTextForBestFit = true;
            headerMeta.resizeTextMinSize = 18;
            headerMeta.resizeTextMaxSize = 24;
            headerMeta.horizontalOverflow = HorizontalWrapMode.Wrap;

            RectTransform controlsRect = CreateRect("Controls", header);
            controlsRect.anchorMin = new Vector2(0.54f, 0f);
            controlsRect.anchorMax = new Vector2(1f, 1f);
            controlsRect.offsetMin = new Vector2(8f, 0f);
            controlsRect.offsetMax = new Vector2(-20f, 0f);
            controlsText = AddText(controlsRect.gameObject, string.Empty, 18, TextMuted, TextAnchor.MiddleRight, GothicUiChrome.ResolveBodyFont());
            controlsText.resizeTextForBestFit = true;
            controlsText.resizeTextMinSize = 14;
            controlsText.resizeTextMaxSize = 18;
            controlsText.horizontalOverflow = HorizontalWrapMode.Wrap;

            // Clipped map viewport between header (76px top) and 2-row legend footer (102px bottom).
            viewportRect = CreateRect("Viewport", window);
            Stretch(viewportRect, 14f, 102f, 14f, 78f);
            viewportRect.gameObject.AddComponent<RectMask2D>();
            AddImage(viewportRect.gameObject, ViewportFill);

            mapRect = CreateRect("ExploredMap", viewportRect);
            mapRect.anchorMin = new Vector2(0.5f, 0.5f);
            mapRect.anchorMax = new Vector2(0.5f, 0.5f);
            mapRect.pivot = new Vector2(0.5f, 0.5f);
            mapRect.anchoredPosition = Vector2.zero;
            mapRect.sizeDelta = new Vector2(256f, 160f);
            mapImage = mapRect.gameObject.AddComponent<RawImage>();
            mapImage.raycastTarget = false;

            // Clean 2-row 8-item wrapped Vietnamese legend (zero overflow at 16:9, 16:10, and 4:3).
            RectTransform legend = CreateRect("Legend", window);
            legend.anchorMin = new Vector2(0f, 0f);
            legend.anchorMax = new Vector2(1f, 0f);
            legend.pivot = new Vector2(0.5f, 0f);
            legend.anchoredPosition = new Vector2(0f, 14f);
            legend.sizeDelta = new Vector2(-24f, 82f);
            AddImage(legend.gameObject, LegendBarFill);

            var vlg = legend.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(24, 24, 6, 6);
            vlg.spacing = 4f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = true;

            RectTransform row1 = CreateLegendRow(legend, "LegendRow1");
            AddLegendItem(row1, "Bạn", LegendGlyphKind.Player);
            AddLegendItem(row1, "Kẻ địch", LegendGlyphKind.Enemy);
            AddLegendItem(row1, "Cuộn sức mạnh", LegendGlyphKind.Scroll);
            AddLegendItem(row1, "Vũ khí / Rương", LegendGlyphKind.WeaponOrChest);

            RectTransform row2 = CreateLegendRow(legend, "LegendRow2");
            AddLegendItem(row2, "Dây / Sàn", LegendGlyphKind.ChainOrPlatform);
            AddLegendItem(row2, "Lối ra", LegendGlyphKind.Exit);
            AddLegendItem(row2, "Cổng dịch chuyển", LegendGlyphKind.Portal);
            AddLegendItem(row2, "Cổng khóa", LegendGlyphKind.LockedGate);
        }

        private enum LegendGlyphKind
        {
            Player,
            Enemy,
            Scroll,
            WeaponOrChest,
            ChainOrPlatform,
            Exit,
            Portal,
            LockedGate
        }

        private static RectTransform CreateLegendRow(Transform parent, string name)
        {
            RectTransform row = CreateRect(name, parent);
            var hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 16f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            return row;
        }

        private static void AddLegendItem(Transform parent, string label, LegendGlyphKind glyphKind)
        {
            RectTransform item = CreateRect($"Legend_{label}", parent);
            var hlg = item.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            BuildDistinctGlyphSwatch(item, glyphKind);

            RectTransform textRect = CreateRect("Label", item);
            textRect.sizeDelta = new Vector2(220f, 28f);
            Text text = AddText(textRect.gameObject, label, 18, TextPrimary, TextAnchor.MiddleLeft, GothicUiChrome.ResolveBodyFont());
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 14;
            text.resizeTextMaxSize = 18;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        // Color + distinct shape swatch primitives (100% raycastTarget = false, zero missing Unicode glyphs).
        private static void BuildDistinctGlyphSwatch(Transform parent, LegendGlyphKind kind)
        {
            RectTransform box = CreateRect("Glyph", parent);
            box.sizeDelta = new Vector2(18f, 18f);

            switch (kind)
            {
                case LegendGlyphKind.Player:
                    AddImage(box.gameObject, MinimapMapData.ColorPlayerPulse);
                    AddInsetPart(box, "Core", 4f, 4f, 4f, 4f, MinimapMapData.ColorPlayerCore);
                    break;

                case LegendGlyphKind.Enemy:
                    AddImage(box.gameObject, MinimapMapData.ColorEnemyRim);
                    AddInsetPart(box, "Core", 3f, 3f, 3f, 3f, MinimapMapData.ColorEnemy);
                    break;

                case LegendGlyphKind.Scroll:
                    AddInsetPart(box, "Body", 3f, 1f, 3f, 1f, MinimapMapData.ColorScroll);
                    AddInsetPart(box, "Seal", 6f, 6f, 6f, 6f, MinimapMapData.ColorScrollCore);
                    break;

                case LegendGlyphKind.WeaponOrChest:
                    AddInsetPart(box, "WeaponHalf", 1f, 2f, 10f, 2f, MinimapMapData.ColorWeapon);
                    AddInsetPart(box, "ChestHalf", 10f, 2f, 1f, 2f, MinimapMapData.ColorChest);
                    break;

                case LegendGlyphKind.ChainOrPlatform:
                    AddInsetPart(box, "ChainBar", 3f, 1f, 11f, 1f, MinimapMapData.ColorClimbable);
                    AddInsetPart(box, "PlatformBar", 8f, 7f, 1f, 7f, MinimapMapData.ColorOneWay);
                    break;

                case LegendGlyphKind.Exit:
                    AddImage(box.gameObject, MinimapMapData.ColorExit);
                    AddInsetPart(box, "Doorway", 4f, 2f, 4f, 5f, MinimapMapData.ColorExitCore);
                    break;

                case LegendGlyphKind.Portal:
                    AddImage(box.gameObject, MinimapMapData.ColorTeleport);
                    AddInsetPart(box, "VoidRing", 3f, 3f, 3f, 3f, ViewportFill);
                    AddInsetPart(box, "CenterStar", 6f, 6f, 6f, 6f, MinimapMapData.ColorPlayerCore);
                    break;

                case LegendGlyphKind.LockedGate:
                    AddImage(box.gameObject, MinimapMapData.ColorExitLocked);
                    AddInsetPart(box, "InnerDark", 3f, 3f, 3f, 3f, ViewportFill);
                    AddInsetPart(box, "CrossBar", 2f, 7f, 2f, 7f, MinimapMapData.ColorExitLocked);
                    break;
            }
        }

        private static void AddInsetPart(RectTransform parent, string name, float left, float bottom, float right, float top, Color color)
        {
            RectTransform part = CreateRect(name, parent);
            Stretch(part, left, bottom, right, top);
            AddImage(part.gameObject, color);
        }

        private static void AddNineSliceFrame(RectTransform parent, Color tint, float ppuMultiplier, bool behindContent = false)
        {
            RectTransform frame = CreateRect("GothicFrame", parent);
            if (behindContent)
                frame.SetAsFirstSibling();
            Stretch(frame, 0f, 0f, 0f, 0f);
            Image frameImg = frame.gameObject.AddComponent<Image>();
            GothicUiChrome.ApplyNineSliceFrame(frameImg, tint, ppuMultiplier, raycastTarget: false);
            frameImg.fillCenter = behindContent;
        }

        private static bool HasBottomRightStatsStrip()
        {
            GameObject stats = GameObject.Find("Run stats");
            return stats != null && stats.activeInHierarchy;
        }

        private static string FormatBiomeTitle()
        {
            return FormatBiomeTitle(SceneManager.GetActiveScene().name);
        }

        private static string FormatBiomeTitle(string sceneName)
        {
            return sceneName switch
            {
                "NhaGiamGiengChuong" => "NGỤC GIẾNG CHUÔNG",
                "Main_Level" => "HẦM NGỤC TẦNG HAI",
                "Sandbox_Player" => "SÂN TẬP",
                _ => "HẦM NGỤC BELLWELL"
            };
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        private static Image AddImage(GameObject go, Color color)
        {
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static Text AddText(
            GameObject go,
            string content,
            int size,
            Color color,
            TextAnchor alignment,
            Font font = null)
        {
            var text = go.AddComponent<Text>();
            text.font = font != null ? font : GothicUiChrome.ResolveBodyFont();
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.color = color;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.text = content;

            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.9f);
            shadow.effectDistance = new Vector2(1.2f, -1.2f);
            return text;
        }
    }
}
