using GameDevTV.RTS.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// <c>MainGame.unity</c> ships without a pause menu (no <see cref="PauseMenuUI"/>, no Menu Button), so Esc and the
    /// Menu button did nothing. Build the same menu at runtime: a Menu button (top right), and a panel with the
    /// volume sliders, the research ladder, Resume and Quit. <see cref="PauseMenuUI"/> does the rest.
    /// </summary>
    public static class MainGamePauseMenuBootstrap
    {
        public static void EnsureExists()
        {
            if (!Application.isPlaying || !MainGameController.IsMainGamePlayScene()) return;
            if (Object.FindAnyObjectByType<PauseMenuUI>(FindObjectsInactive.Include) != null) return;

            EnsureEventSystem();

            var canvasGo = new GameObject("MainGamePause_Canvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1400;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            // Menu Button first: PauseMenuUI.Awake finds it by name and wires TogglePause.
            var menuButton = MakeButton(canvas.transform, "Menu Button", "Menu (Esc)",
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-16f, -16f), new Vector2(190f, 44f), null, 22f);

            // Full-screen dim host ("Content"). PauseMenuUI hangs the research ladder off it.
            var content = new GameObject("Content", typeof(RectTransform), typeof(Image));
            content.transform.SetParent(canvas.transform, false);
            var contentRt = content.GetComponent<RectTransform>();
            contentRt.anchorMin = Vector2.zero;
            contentRt.anchorMax = Vector2.one;
            contentRt.offsetMin = contentRt.offsetMax = Vector2.zero;
            var dim = content.GetComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.55f);
            dim.raycastTarget = true;

            var box = new GameObject("Menu Panel", typeof(RectTransform), typeof(Image));
            box.transform.SetParent(content.transform, false);
            var boxRt = box.GetComponent<RectTransform>();
            boxRt.anchorMin = boxRt.anchorMax = boxRt.pivot = new Vector2(0.5f, 0.5f);
            boxRt.sizeDelta = new Vector2(300f, 400f);
            boxRt.anchoredPosition = Vector2.zero;
            box.GetComponent<Image>().color = new Color(0.05f, 0.07f, 0.1f, 0.96f);

            var title = MakeLabel(box.transform, "Title", "PAUSED", 30f);
            var resume = MakeButton(box.transform, "Resume Button", "Resume",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(200f, 34f), null, 20f);
            var quit = MakeButton(box.transform, "Quit Button", "Quit",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(200f, 34f), null, 20f);

            // Save and Main Menu (PK item 16). Own names so PauseMenuUI's old Acts save wiring leaves them alone;
            // Resume sits at y 28 and Quit at y -140 once the volume block lays the panel out.
            Button save = null;
            save = MakeButton(box.transform, "Save Slot Button", "Save",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -20f), new Vector2(200f, 34f), () => OnSaveClicked(save), 20f);
            MakeButton(box.transform, "Main Menu Button", "Main Menu",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -68f), new Vector2(200f, 34f), MainMenuUI.ReloadToMenu, 20f);

            var host = new GameObject("MainGamePauseMenu");
            host.transform.SetParent(canvas.transform, false);
            var pause = host.AddComponent<PauseMenuUI>();
            pause.menuPanel = content;
            pause.resumeButton = resume;
            pause.quitButton = quit;
            content.SetActive(false);
        }

        static void OnSaveClicked(Button save)
        {
            bool ok = MainGameSaveSlots.SaveNow("Save button");
            string text = ok ? $"Saved to slot {MainGameSaveSlots.ActiveSlot + 1}"
                : MainGameSaveSlots.IsValidSlot(MainGameSaveSlots.ActiveSlot) ? "Can't save yet"
                : "No save slot";
            var label = save != null ? save.GetComponentInChildren<TextMeshProUGUI>() : null;
            if (label != null) label.text = text;
        }

        static void EnsureEventSystem()
        {
            if (Object.FindAnyObjectByType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<StandaloneInputModule>();
        }

        static TextMeshProUGUI MakeLabel(Transform parent, string name, string text, float size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            return tmp;
        }

        static Button MakeButton(
            Transform parent, string name, string label, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 anchoredPos, Vector2 size, UnityAction onClick, float fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = new Color(0.12f, 0.42f, 0.62f, 0.98f);
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            if (onClick != null) btn.onClick.AddListener(onClick);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            var text = MakeLabel(go.transform, "Label", label, fontSize);
            var trt = text.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = trt.offsetMax = Vector2.zero;
            return btn;
        }
    }
}
