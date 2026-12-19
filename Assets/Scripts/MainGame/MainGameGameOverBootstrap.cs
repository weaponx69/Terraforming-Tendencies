using GameDevTV.RTS.Player;
using GameDevTV.RTS.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// MainGame scenes ship without a Game Over canvas; create one at runtime so contract cancel / victory can finish.
    /// </summary>
    public static class MainGameGameOverBootstrap
    {
        public static void EnsurePresent()
        {
            if (!MainGameController.IsActive && !MainGameController.IsMainGamePlayScene())
                return;

            if (GameOverManager.Instance == null)
            {
                var root = new GameObject("MainGameGameOverManager");
                Object.DontDestroyOnLoad(root);
                root.AddComponent<GameOverManager>();
            }

            if (Object.FindAnyObjectByType<GameOverUI>(FindObjectsInactive.Include) == null)
                BuildOverlay();

            GameOverUI.EnsureAllSubscribed();
        }

        static void BuildOverlay()
        {
            var canvasGo = new GameObject("Game Over Canvas");
            Object.DontDestroyOnLoad(canvasGo);

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 600;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            canvasGo.AddComponent<GraphicRaycaster>();

            var panelGo = new GameObject("Game Over Panel");
            panelGo.transform.SetParent(canvasGo.transform, false);
            var panelRt = panelGo.AddComponent<RectTransform>();
            panelRt.anchorMin = Vector2.zero;
            panelRt.anchorMax = Vector2.one;
            panelRt.offsetMin = Vector2.zero;
            panelRt.offsetMax = Vector2.zero;
            var panelImg = panelGo.AddComponent<Image>();
            panelImg.color = new Color(0.04f, 0.05f, 0.08f, 0.92f);
            panelGo.AddComponent<CanvasGroup>();

            var stack = new GameObject("Stack");
            stack.transform.SetParent(panelGo.transform, false);
            var stackRt = stack.AddComponent<RectTransform>();
            stackRt.anchorMin = new Vector2(0.5f, 0.5f);
            stackRt.anchorMax = new Vector2(0.5f, 0.5f);
            stackRt.pivot = new Vector2(0.5f, 0.5f);
            stackRt.sizeDelta = new Vector2(720, 420);

            var layout = stack.AddComponent<VerticalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.spacing = 18;
            layout.padding = new RectOffset(24, 24, 24, 24);

            MakeTmp(stack.transform, "Headline", 52, FontStyles.Bold);
            MakeTmp(stack.transform, "Reason", 26, FontStyles.Normal);
            MakeButton(stack.transform, "Restart Button", "Restart");
            MakeButton(stack.transform, "Quit Button", "Quit");

            canvasGo.AddComponent<GameOverUI>();
        }

        static void MakeTmp(Transform parent, string name, float size, FontStyles style)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.text = name == "Headline" ? "GAME OVER" : string.Empty;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = size + 12;
        }

        static void MakeButton(Transform parent, string name, string label)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = new Color(0.2f, 0.45f, 0.75f, 1f);
            var btn = go.AddComponent<Button>();
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = 48;
            le.preferredWidth = 240;

            var textGo = new GameObject("Label", typeof(RectTransform));
            textGo.transform.SetParent(go.transform, false);
            var rt = textGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var tmp = textGo.AddComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = 24;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
        }
    }
}