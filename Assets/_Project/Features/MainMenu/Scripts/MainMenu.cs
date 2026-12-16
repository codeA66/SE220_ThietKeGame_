using DeadCells.Core;
using DeadCells.HUD;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadCells.MainMenu
{
    // Title screen: a dark fantasy frame, the game's name and Play / Quit buttons, all built in code so the scene only
    // needs this component, a camera and an event system.
    [DisallowMultipleComponent]
    public sealed class MainMenu : MonoBehaviour
    {
        [SerializeField] private string _gameScene = "NhaGiamGiengChuong";
        [SerializeField] private string _title = "DEAD CELLS";

        private static readonly Color Gold = new Color32(236, 190, 86, 255);
        private static readonly Color Bone = new Color32(226, 212, 184, 255);
        private static readonly Color Obsidian = new Color32(13, 10, 14, 255);
        private static readonly Color DimGold = new Color32(120, 96, 52, 255);
        private static readonly Color Crimson = new Color32(150, 16, 26, 255);
        private static readonly Color Plate = new Color32(24, 18, 24, 255);

        private static readonly string[] AllowedSerifFonts = { "Georgia", "Palatino Linotype", "Cambria" };

        private bool _loading;
        private Font _font;
        private Texture2D _glow;

        private void Start()
        {
            Time.timeScale = 1f;
            _font = HudFontCatalog.LoadDisplayFont() ?? HudFontCatalog.LoadBodyFont();
#if !UNITY_WEBGL
            if (_font == null)
                _font = Font.CreateDynamicFontFromOSFont(AllowedSerifFonts, 16);
#endif
            BuildUi();
        }

        private void OnDestroy()
        {
            if (_glow != null)
                Destroy(_glow);
        }

        private void Play()
        {
            if (_loading)
                return;
            if (!Application.CanStreamedLevelBeLoaded(_gameScene))
            {
                GameDebug.LogError($"Add scene '{_gameScene}' to the build settings before pressing Play.", LogTopic.UI);
                return;
            }
            _loading = true;
            SceneManager.LoadSceneAsync(_gameScene, LoadSceneMode.Single);
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void BuildUi()
        {
            var canvasObject = new GameObject("MenuCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            Image backdrop = NewImage("Backdrop", canvasObject.transform, Obsidian);
            Stretch(backdrop.rectTransform);
            AddGlow(canvasObject.transform);

            AddFrame(canvasObject.transform, 36f, 4f, Gold);
            AddFrame(canvasObject.transform, 52f, 2f, DimGold);
            foreach (var corner in new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one })
                AddDiamond(canvasObject.transform, corner, new Vector2(corner.x == 0f ? 38f : -38f, corner.y == 0f ? 38f : -38f), 44f);

            Text title = NewText("Title", canvasObject.transform, _title, 130, Gold);
            Place(title.rectTransform, new Vector2(0f, 238f), new Vector2(1500f, 174f));
            var outline = title.gameObject.AddComponent<Outline>();
            outline.effectColor = Crimson;
            outline.effectDistance = new Vector2(3f, -3f);
            var titleShadow = title.gameObject.AddComponent<Shadow>();
            titleShadow.effectColor = new Color(0f, 0f, 0f, 0.9f);
            titleShadow.effectDistance = new Vector2(0f, -10f);

            Text subtitle = NewText("Subtitle", canvasObject.transform, "NGỤC GIẾNG CHUÔNG", 32, Bone);
            subtitle.fontStyle = FontStyle.Normal;
            Place(subtitle.rectTransform, new Vector2(0f, 128f), new Vector2(1200f, 42f));

            // Divider under the title.
            Image line = NewImage("Divider", canvasObject.transform, DimGold);
            Place(line.rectTransform, new Vector2(0f, 88f), new Vector2(760f, 3f));
            AddDiamond(line.transform, new Vector2(0.5f, 0.5f), Vector2.zero, 26f);
            AddDiamond(line.transform, new Vector2(0f, 0.5f), Vector2.zero, 12f);
            AddDiamond(line.transform, new Vector2(1f, 0.5f), Vector2.zero, 12f);

            GameObject play = NewButton("Play", canvasObject.transform, "BẮT ĐẦU", new Vector2(0f, -8f), Play);
            NewButton("Quit", canvasObject.transform, "THOÁT GAME", new Vector2(0f, -124f), Quit);
            // Keyboard and gamepad need something selected to start from.
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(play);
        }

        private GameObject NewButton(string name, Transform parent, string label, Vector2 position, UnityEngine.Events.UnityAction onClick)
        {
            // The button's own image is the border; its colour shows hover, selection and press.
            Image border = NewImage(name, parent, Color.white);
            Place(border.rectTransform, position, new Vector2(440f, 96f));
            var button = border.gameObject.AddComponent<Button>();
            button.targetGraphic = border;
            var colors = button.colors;
            colors.normalColor = DimGold;
            colors.highlightedColor = Gold;
            colors.selectedColor = Gold;
            colors.pressedColor = Crimson;
            colors.disabledColor = DimGold;
            colors.fadeDuration = 0.15f;
            button.colors = colors;
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            button.onClick.AddListener(onClick);

            Image plate = NewImage("Plate", border.transform, Plate);
            Stretch(plate.rectTransform);
            plate.rectTransform.offsetMin = new Vector2(4f, 4f);
            plate.rectTransform.offsetMax = new Vector2(-4f, -4f);
            plate.raycastTarget = false;

            Text text = NewText("Label", border.transform, label, 48, Bone);
            Stretch(text.rectTransform);
            AddDiamond(border.transform, new Vector2(0f, 0.5f), Vector2.zero, 24f);
            AddDiamond(border.transform, new Vector2(1f, 0.5f), Vector2.zero, 24f);
            return border.gameObject;
        }

        // A soft crimson light behind the middle of the screen, fading to black at the edges.
        private void AddGlow(Transform parent)
        {
            const int size = 64;
            _glow = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = new Vector2(x - size / 2f, y - size / 2f).magnitude / (size / 2f);
                    float strength = Mathf.Clamp01(1f - distance);
                    _glow.SetPixel(x, y, new Color(0.35f, 0.03f, 0.06f, strength * strength));
                }
            }
            _glow.Apply();

            var go = new GameObject("Glow", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<RawImage>();
            image.texture = _glow;
            image.raycastTarget = false;
            Stretch((RectTransform)go.transform);
        }

        // Four thin bars forming a rectangle the given distance in from the screen edges.
        private static void AddFrame(Transform parent, float inset, float thickness, Color color)
        {
            for (int side = 0; side < 4; side++)
            {
                RectTransform bar = NewImage("FrameBar", parent, color).rectTransform;
                bool horizontal = side < 2;
                float edge = side % 2;
                bar.anchorMin = horizontal ? new Vector2(0f, edge) : new Vector2(edge, 0f);
                bar.anchorMax = horizontal ? new Vector2(1f, edge) : new Vector2(edge, 1f);
                bar.pivot = new Vector2(0.5f, 0.5f);
                float offset = edge == 0f ? inset : -inset;
                bar.anchoredPosition = horizontal ? new Vector2(0f, offset) : new Vector2(offset, 0f);
                bar.sizeDelta = horizontal ? new Vector2(-2f * inset, thickness) : new Vector2(thickness, -2f * inset);
            }
        }

        // A gold diamond with a dark centre.
        private static void AddDiamond(Transform parent, Vector2 anchor, Vector2 offset, float size)
        {
            Image outer = NewImage("Ornament", parent, Gold);
            outer.raycastTarget = false;
            RectTransform rect = outer.rectTransform;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = offset;
            rect.sizeDelta = new Vector2(size, size);
            rect.localRotation = Quaternion.Euler(0f, 0f, 45f);

            Image core = NewImage("OrnamentCore", rect, Obsidian);
            core.raycastTarget = false;
            Place(core.rectTransform, Vector2.zero, new Vector2(size, size) * 0.45f);
        }

        private static Image NewImage(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color;
            return image;
        }

        private Text NewText(string name, Transform parent, string content, int size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.text = content;
            if (_font != null)
                text.font = _font;
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = Mathf.Max(18, size * 2 / 3);
            text.resizeTextMaxSize = size;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static void Place(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
