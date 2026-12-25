using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI.Containers
{
    /// <summary>M87: "Corporate Catalog" row on the Command Post / Outpost Command Center right-click menu (after Keep Playing only).</summary>
    public partial class BuildingContextMenuUI
    {
        Button corporateCatalogButton;
        TextMeshProUGUI corporateCatalogLabel;

        void BuildCorporateCatalogRow(Transform parent, TMP_FontAsset font)
        {
            corporateCatalogButton = CreateMenuButton(parent, "Corporate Catalog Button", out corporateCatalogLabel, font);
            corporateCatalogButton.onClick.AddListener(OnCorporateCatalogClicked);
            corporateCatalogLabel.fontStyle = FontStyles.Bold;
            corporateCatalogLabel.fontSize = 13.5f;
            corporateCatalogLabel.textWrappingMode = TextWrappingModes.Normal;
            corporateCatalogLabel.color = new Color(1f, 0.56f, 0.42f, 1f);
            corporateCatalogButton.gameObject.SetActive(false);
        }

        void RefreshCorporateCatalogRow()
        {
            if (corporateCatalogButton == null) return;
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            bool show = col != null && IsMainGameCommandPost() && col.CorporateCatalogAvailable && !pickingCrew && !previewingConnect;
            corporateCatalogButton.gameObject.SetActive(show);
            if (!show) return;
            corporateCatalogLabel.text = col.CorporateOrdersLogged > 0
                ? $"Corporate Catalog ({col.CorporateOrdersLogged} logged)"
                : "Corporate Catalog (Materials + Faith)";
        }

        void OnCorporateCatalogClicked()
        {
            Hide();
            MainGameCorporateCatalogUI.Open();
        }
    }
}

namespace GameDevTV.RTS.MainGame
{
    /// <summary>M87 Corporate Catalog panel: buy strategic 4X assets for Materials + Faith with clear "company watching" warnings.</summary>
    public sealed class MainGameCorporateCatalogUI : MonoBehaviour
    {
        static MainGameCorporateCatalogUI instance;
        GameObject panel;
        TextMeshProUGUI statusText;
        TextMeshProUGUI feedbackText;
        readonly Button[] buyButtons = new Button[3];
        readonly TextMeshProUGUI[] buyButtonLabels = new TextMeshProUGUI[3];
        readonly Image[] buyButtonImages = new Image[3];
        readonly TextMeshProUGUI[] itemDescs = new TextMeshProUGUI[3];

        static readonly Color Navy = new Color(0.05f, 0.09f, 0.18f, 0.98f);
        static readonly Color CardBg = new Color(0.09f, 0.14f, 0.26f, 1f);
        static readonly Color WarnBg = new Color(0.32f, 0.10f, 0.09f, 0.96f);
        static readonly Color BuyEnabled = new Color(0.74f, 0.34f, 0.12f, 1f);
        static readonly Color BuyDisabled = new Color(0.20f, 0.24f, 0.33f, 1f);

        public static bool IsOpen => instance != null && instance.panel != null && instance.panel.activeSelf;

        public static void Open()
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null || !col.CorporateCatalogAvailable) return;
            if (instance == null)
            {
                var go = new GameObject("MainGameCorporateCatalogUI");
                instance = go.AddComponent<MainGameCorporateCatalogUI>();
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

        static TextMeshProUGUI Label(Transform parent, string name, string text, float size, Color color,
            FontStyles style = FontStyles.Normal, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.raycastTarget = false;
            return tmp;
        }

        static void Stretch(RectTransform rt, Vector2 min, Vector2 max, Vector2 offMin, Vector2 offMax)
        {
            rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = offMin; rt.offsetMax = offMax;
        }

        void Build()
        {
            var canvasGo = new GameObject("CorporateCatalogCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 600;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            panel = new GameObject("Corporate Catalog Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(canvasGo.transform, false);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(840f, 550f);
            prt.anchoredPosition = new Vector2(180f, 92f);
            panel.GetComponent<Image>().color = Navy;
            var outline = panel.AddComponent<Outline>();
            outline.effectColor = new Color(0.95f, 0.42f, 0.22f, 1f);
            outline.effectDistance = new Vector2(3f, -3f);

            var title = Label(panel.transform, "Title", "CORPORATE SUPPLY CATALOG", 30f, new Color(1f, 0.72f, 0.34f), FontStyles.Bold);
            Stretch(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -48f), new Vector2(-24f, -10f));

            // Prominent "the company is watching" warning banner.
            var warnGo = new GameObject("Watch Banner", typeof(RectTransform), typeof(Image));
            warnGo.transform.SetParent(panel.transform, false);
            Stretch(warnGo.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -98f), new Vector2(-24f, -52f));
            warnGo.GetComponent<Image>().color = WarnBg;
            var warnLabel = Label(warnGo.transform, "Warn Text",
                "<b>THE COMPANY IS WATCHING.</b>  Earth HQ logs every off-books drop. Requisitions cost Materials and erode Corporate Faith.",
                17f, new Color(1f, 0.84f, 0.74f));
            Stretch(warnLabel.rectTransform, Vector2.zero, Vector2.one, new Vector2(14f, 4f), new Vector2(-14f, -4f));

            statusText = Label(panel.transform, "Status", "", 18f, new Color(0.84f, 0.92f, 1f), FontStyles.Bold);
            Stretch(statusText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -132f), new Vector2(-24f, -102f));

            for (int i = 0; i < MainGameExploitBuildings.Catalog.Length; i++)
            {
                var def = MainGameExploitBuildings.Catalog[i];
                var row = new GameObject("Item " + def.Title, typeof(RectTransform), typeof(Image));
                row.transform.SetParent(panel.transform, false);
                float top = -138f - i * 102f;
                Stretch(row.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, top - 94f), new Vector2(-24f, top));
                row.GetComponent<Image>().color = CardBg;

                var desc = Label(row.transform, "Desc", "", 17f, Color.white, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
                Stretch(desc.rectTransform, new Vector2(0f, 0f), new Vector2(0.73f, 1f), new Vector2(16f, 8f), new Vector2(-10f, -8f));
                itemDescs[i] = desc;

                var btnGo = new GameObject("Order Button", typeof(RectTransform), typeof(Image), typeof(Button));
                btnGo.transform.SetParent(row.transform, false);
                Stretch(btnGo.GetComponent<RectTransform>(), new Vector2(0.74f, 0.16f), new Vector2(0.98f, 0.84f), Vector2.zero, Vector2.zero);
                var img = btnGo.GetComponent<Image>();
                img.color = BuyEnabled;
                buyButtonImages[i] = img;
                var btn = btnGo.GetComponent<Button>();
                var item = def.Item;
                btn.onClick.AddListener(() => OnOrder(item));
                buyButtons[i] = btn;

                var blab = Label(btnGo.transform, "Label", "", 16f, Color.white, FontStyles.Bold);
                Stretch(blab.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 4f), new Vector2(-8f, -4f));
                buyButtonLabels[i] = blab;
            }

            feedbackText = Label(panel.transform, "Feedback",
                "Select a corporate drop above. Headquarters records every requisition against your mission Faith.",
                16.5f, new Color(0.98f, 0.86f, 0.62f));
            Stretch(feedbackText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(24f, 58f), new Vector2(-24f, 102f));

            var closeGo = new GameObject("Close", typeof(RectTransform), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(panel.transform, false);
            Stretch(closeGo.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-90f, 12f), new Vector2(90f, 50f));
            closeGo.GetComponent<Image>().color = new Color(0.18f, 0.25f, 0.40f, 1f);
            closeGo.GetComponent<Button>().onClick.AddListener(Close);
            var closeLab = Label(closeGo.transform, "Label", "CLOSE", 20f, Color.white, FontStyles.Bold);
            Stretch(closeLab.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        }

        void OnOrder(CorporateCatalogItem item)
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null) return;
            col.TryBuyCorporateItem(item, out string msg);
            if (feedbackText != null && !string.IsNullOrEmpty(msg))
                feedbackText.text = msg;
            Refresh();
        }

        void Refresh()
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null || !col.CorporateCatalogAvailable)
            {
                Close();
                return;
            }

            int mats = col.GetStock(MainGameResourceId.Minerals);
            statusText.text = $"Materials: {mats}   ·   Corporate Faith: {col.Faith}   ·   HQ Oversight: {col.CorporateOrdersLogged} order{(col.CorporateOrdersLogged == 1 ? "" : "s")} logged";

            for (int i = 0; i < MainGameExploitBuildings.Catalog.Length; i++)
            {
                var def = MainGameExploitBuildings.Catalog[i];
                string why = col.WhyCannotBuyCorporateItem(def.Item);
                bool canBuy = string.IsNullOrEmpty(why);
                itemDescs[i].text =
                    $"<b>{def.Title}</b>  <color=#ffb86c>({def.MaterialsCost} Materials + {def.FaithCost} Faith)</color>\n"
                    + $"<size=86%>{def.Effect}</size>\n"
                    + $"<size=80%><color=#ff9e8a>WARNING: {def.WatchWarning}</color></size>";
                buyButtons[i].interactable = canBuy;
                buyButtonImages[i].color = canBuy ? BuyEnabled : BuyDisabled;
                buyButtonLabels[i].text = canBuy
                    ? $"ORDER\n-{def.MaterialsCost} Mat / -{def.FaithCost} Faith"
                    : "UNAVAILABLE";
            }

            if (!string.IsNullOrEmpty(col.LastCorporateNotice) && feedbackText != null)
                feedbackText.text = col.LastCorporateNotice;
        }
    }
}
