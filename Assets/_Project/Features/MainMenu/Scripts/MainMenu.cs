using DeadCells.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadCells.MainMenu
{
    // Title screen: a dark backdrop, the game's name and Play / Quit buttons, all built in code so the scene only
    // needs this component, a camera and an event system.
    [DisallowMultipleComponent]
    public sealed class MainMenu : MonoBehaviour
    {
        [SerializeField] private string _gameScene = "NhaGiamGiengChuong";
        [SerializeField] private string _title = "DEAD CELLS";

        private static readonly Color Gold = new Color32(236, 190, 86, 255);
        private static readonly Color Bone = new Color32(226, 212, 184, 255);
        private static readonly Color Obsidian = new Color32(13, 10, 14, 255);
        private static readonly Color Iron = new Color32(46, 40, 48, 255);

        private bool _loading;

        private void Start()
        {
            Time.timeScale = 1f;
            BuildUi();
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

            Text title = NewText("Title", canvasObject.transform, _title, 120, Gold);
            Place(title.rectTransform, new Vector2(0f, 220f), new Vector2(1400f, 180f));

            NewButton("Play", canvasObject.transform, "PLAY", new Vector2(0f, 20f), Play);
            NewButton("Quit", canvasObject.transform, "QUIT", new Vector2(0f, -120f), Quit);
        }

        private static void NewButton(string name, Transform parent, string label, Vector2 position, UnityEngine.Events.UnityAction onClick)
        {
            Image image = NewImage(name, parent, Iron);
            Place(image.rectTransform, position, new Vector2(420f, 100f));
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = new Color(1.6f, 1.4f, 1.1f, 1f);
            colors.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
            button.colors = colors;
            button.onClick.AddListener(onClick);

            Text text = NewText("Label", image.transform, label, 52, Bone);
            Stretch(text.rectTransform);
        }

        private static Image NewImage(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color;
            return image;
        }

        private static Text NewText(string name, Transform parent, string content, int size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.text = content;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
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
