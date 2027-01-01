using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI.Containers
{
    /// <summary>M83: "Processing" row on the Command Post / Outpost Command Center right-click menu.</summary>
    public partial class BuildingContextMenuUI
    {
        Button processingButton;
        TextMeshProUGUI processingLabel;

        void BuildProcessingRow(Transform parent, TMP_FontAsset font)
        {
            processingButton = CreateMenuButton(parent, "Processing Selector Button", out processingLabel, font);
            processingButton.onClick.AddListener(OnProcessingClicked);
            processingLabel.fontStyle = FontStyles.Bold;
            processingLabel.fontSize = 13.5f;
            processingLabel.textWrappingMode = TextWrappingModes.Normal;
            processingLabel.color = new Color(1f, 0.78f, 0.45f, 1f);
            processingButton.gameObject.SetActive(false);
        }

        void RefreshProcessingRow()
        {
            if (processingButton == null) return;
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            bool isFoundry = col != null && target != null && MainGameController.Instance != null
                && MainGameController.Instance.TryResolveBuildingTile(target, out int fTile)
                && fTile >= 0 && fTile < col.Board.Tiles.Count && col.Board.At(fTile).Building == MainGameBuildingId.Foundry;
            bool show = col != null && (IsMainGameCommandPost() || isFoundry) && col.ProcessingSelectorAvailable && !pickingCrew && !previewingConnect;
            processingButton.gameObject.SetActive(show);
            if (!show) return;
            processingLabel.text = col.ProcessingRetargeting
                ? "Processing: " + MainGameExploitSlice.ModeName(col.ProcessingMode) + " (retargeting " + Mathf.RoundToInt(col.ProcessingRetargetProgress * 100f) + "%)"
                : "Processing: " + MainGameExploitSlice.ModeName(col.ProcessingMode);
        }

        void OnProcessingClicked()
        {
            Hide();
            MainGameProcessingSelectorUI.Open();
        }
    }
}

namespace GameDevTV.RTS.MainGame
{
    /// <summary>M83 Processing Selector panel: three modes, retarget progress, colonist tradeoff line.</summary>
    public sealed class MainGameProcessingSelectorUI : MonoBehaviour
    {
        static MainGameProcessingSelectorUI instance;
        GameObject panel;
        TextMeshProUGUI status;
        TextMeshProUGUI tradeoff;
        Image progressFill;
        readonly Button[] modeButtons = new Button[3];
        readonly TextMeshProUGUI[] modeLabels = new TextMeshProUGUI[3];
        readonly Image[] modeImages = new Image[3];

        static readonly Color Navy = new Color(0.05f, 0.09f, 0.18f, 0.97f);
        static readonly Color NavyButton = new Color(0.10f, 0.17f, 0.32f, 1f);
        static readonly Color Active = new Color(0.16f, 0.42f, 0.30f, 1f);
        static readonly Color Pending = new Color(0.55f, 0.36f, 0.10f, 1f);

        public static bool IsOpen => instance != null && instance.panel != null && instance.panel.activeSelf;

        public static void Open()
        {
            if (instance == null)
            {
                var go = new GameObject("MainGameProcessingSelectorUI");
                instance = go.AddComponent<MainGameProcessingSelectorUI>();
                instance.Build();
            }
            instance.panel.SetActive(true);
            instance.Refresh();
        }

        public static void Close()
        {
            if (instance != null && instance.panel != null) instance.panel.SetActive(false);
        }

        void Update()
        {
            if (panel != null && panel.activeSelf) Refresh();
        }

        static TextMeshProUGUI Label(Transform parent, string name, string text, float size, Color color, FontStyles style = FontStyles.Normal)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            return tmp;
        }

        static void Stretch(RectTransform rt, Vector2 min, Vector2 max, Vector2 offMin, Vector2 offMax)
        {
            rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = offMin; rt.offsetMax = offMax;
        }

        void Build()
        {
            var canvasGo = new GameObject("ProcessingSelectorCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 450;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            panel = new GameObject("Processing Selector Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(canvasGo.transform, false);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(700f, 560f);
            prt.anchoredPosition = new Vector2(150f, 100f);
            panel.GetComponent<Image>().color = Navy;
            var outline = panel.AddComponent<Outline>();
            outline.effectColor = new Color(0.95f, 0.55f, 0.20f, 1f);
            outline.effectDistance = new Vector2(3f, -3f);

            var title = Label(panel.transform, "Title", "PROCESSING SELECTOR", 30f, new Color(1f, 0.72f, 0.30f), FontStyles.Bold);
            Stretch(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -64f), new Vector2(-20f, -14f));

            status = Label(panel.transform, "Status", "", 19f, Color.white);
            Stretch(status.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -118f), new Vector2(-20f, -64f));

            string[] names = { "Materials (Balanced)", "Iron Focus (Hematite)", "Water from Sulfate" };
            string[] descs =
            {
                "Standard regolith and ore to Materials. Sulfate stock refines into Materials.",
                "Boosts Iron from hematite and regolith. Materials output dips.",
                "Bakes hydrated sulfates into drinking Water. Materials output dips."
            };
            for (int i = 0; i < 3; i++)
            {
                var mode = (MainGameProcessingMode)i;
                var b = new GameObject("Mode " + names[i], typeof(RectTransform), typeof(Image), typeof(Button));
                b.transform.SetParent(panel.transform, false);
                var rt = b.GetComponent<RectTransform>();
                float top = -116f - i * 78f;
                Stretch(rt, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(28f, top - 70f), new Vector2(-28f, top));
                var img = b.GetComponent<Image>();
                img.color = NavyButton;
                modeImages[i] = img;
                var btn = b.GetComponent<Button>();
                btn.onClick.AddListener(() => OnMode(mode));
                modeButtons[i] = btn;
                var lab = Label(b.transform, "Label", "<b>" + names[i] + "</b>\n<size=80%>" + descs[i] + "</size>", 21f, Color.white);
                Stretch(lab.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-10f, -4f));
                modeLabels[i] = lab;
            }

            var barBg = new GameObject("Retarget Bar", typeof(RectTransform), typeof(Image));
            barBg.transform.SetParent(panel.transform, false);
            Stretch(barBg.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(28f, -382f), new Vector2(-28f, -360f));
            barBg.GetComponent<Image>().color = new Color(0.02f, 0.04f, 0.09f, 1f);
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(barBg.transform, false);
            progressFill = fill.GetComponent<Image>();
            progressFill.color = new Color(0.95f, 0.55f, 0.20f, 1f);
            var frt = fill.GetComponent<RectTransform>();
            Stretch(frt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            tradeoff = Label(panel.transform, "Tradeoff", "", 18f, new Color(0.85f, 0.92f, 1f), FontStyles.Italic);
            tradeoff.textWrappingMode = TextWrappingModes.Normal;
            Stretch(tradeoff.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(28f, 84f), new Vector2(-28f, 176f));

            var close = new GameObject("Close", typeof(RectTransform), typeof(Image), typeof(Button));
            close.transform.SetParent(panel.transform, false);
            var crt = close.GetComponent<RectTransform>();
            crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0f);
            crt.sizeDelta = new Vector2(180f, 42f);
            crt.anchoredPosition = new Vector2(0f, 32f);
            close.GetComponent<Image>().color = NavyButton;
            close.GetComponent<Button>().onClick.AddListener(Close);
            var cl = Label(close.transform, "Label", "CLOSE", 20f, Color.white, FontStyles.Bold);
            Stretch(cl.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            panel.SetActive(false);
        }

        void OnMode(MainGameProcessingMode mode)
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null) return;
            col.TryRetargetProcessing(mode, out string msg);
            if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
            Refresh();
        }

        void Refresh()
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null) return;
            string camp = MainGamePlanetData.Sectors[Mathf.Clamp(col.ActiveCampIndex, 0, MainGamePlanetData.Sectors.Length - 1)].Name;
            if (col.ProcessingRetargeting)
                status.text = camp + "  ·  Active: " + MainGameExploitSlice.ModeName(col.ProcessingMode)
                    + "\nRetargeting to " + MainGameExploitSlice.ModeName(col.ProcessingPendingMode)
                    + "  ·  " + Mathf.CeilToInt(col.ProcessingRetargetHoursLeft) + " h left of 1 day  ·  " + Mathf.RoundToInt(col.ProcessingRetargetProgress * 100f) + "%";
            else
                status.text = camp + "  ·  Active: " + MainGameExploitSlice.ModeName(col.ProcessingMode);
            for (int i = 0; i < 3; i++)
            {
                var m = (MainGameProcessingMode)i;
                if (col.ProcessingRetargeting && m == col.ProcessingPendingMode) modeImages[i].color = Pending;
                else if (m == col.ProcessingMode) modeImages[i].color = Active;
                else modeImages[i].color = NavyButton;
            }
            float p = col.ProcessingRetargeting ? col.ProcessingRetargetProgress : 0f;
            var frt = progressFill.rectTransform;
            frt.anchorMax = new Vector2(p, 1f);
            string line = col.ProcessingTradeoffLine;
            tradeoff.text = string.IsNullOrEmpty(line)
                ? "Pick a focus for this camp. Switching takes 1 day of continuous time to re-pipe the kilns."
                : "Colonist: \"" + line + "\"";
        }
    }
}
