using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.UI.Containers;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// "Stay Ahead" Power Forecast card (Brian t736u, approved 2026-12-16). A compact navy card at the right edge, clear of
    /// the bottom timeline and the hand cards. Shows the shortfall and run-out time early, with one-click buttons for only
    /// the fixes available now. Minimizable; comes back when the situation gets worse.
    /// </summary>
    public class MainGamePowerAdvisorUI : MonoBehaviour
    {
        public static MainGamePowerAdvisorUI Instance { get; private set; }

        RectTransform cardRt;
        TextMeshProUGUI title, detail, note;
        Button kiloBtn, dropBtn, cableBtn, shedBtn, panelBtn, minBtn;
        TextMeshProUGUI minLabel, dropLabel;
        MainGameColony.PowerForecast forecast;
        bool minimized;
        int minimizedShort = -1;
        float nextRefresh;
        string noteText = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureExists()
        {
            if (GameDevTV.RTS.Utilities.TTFastBoot.InBootScene) return;
            if (Instance != null) return;
            var go = new GameObject(nameof(MainGamePowerAdvisorUI));
            go.AddComponent<MainGamePowerAdvisorUI>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        void Update()
        {
            if (!MainGameController.IsActive || MainGameController.Instance?.Colony == null)
            {
                if (cardRt != null && cardRt.gameObject.activeSelf) cardRt.gameObject.SetActive(false);
                return;
            }
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.5f;
            Refresh();
        }

        void Refresh()
        {
            var col = MainGameController.Instance.Colony;
            forecast = col.BuildPowerForecast();
            if (!forecast.Show)
            {
                minimized = false;
                if (cardRt != null && cardRt.gameObject.activeSelf) cardRt.gameObject.SetActive(false);
                return;
            }
            if (minimized && forecast.ShortKw > minimizedShort + 2) minimized = false;
            EnsureBuilt();
            if (!cardRt.gameObject.activeSelf) cardRt.gameObject.SetActive(true);
            title.text = minimized ? "POWER" : MainGameUiText.SanitizeForTmp(forecast.Headline);
            detail.gameObject.SetActive(!minimized);
            detail.text = MainGameUiText.SanitizeForTmp(forecast.Detail);
            minLabel.text = minimized ? "+" : "_";
            SetBtn(kiloBtn, !minimized && forecast.CanDeployKilopower);
            SetBtn(dropBtn, !minimized && forecast.DropGenerator != MainGameBuildingId.None);
            if (forecast.DropGenerator != MainGameBuildingId.None)
                dropLabel.text = forecast.DropGenerator == MainGameBuildingId.Solar ? "Drop Solar Array" : "Drop Windmill";
            SetBtn(cableBtn, !minimized && forecast.CableTarget >= 0);
            SetBtn(shedBtn, !minimized && forecast.ShedTiles.Count > 0);
            SetBtn(panelBtn, !minimized);
            note.gameObject.SetActive(!minimized && noteText.Length > 0);
            note.text = MainGameUiText.SanitizeForTmp(noteText);
            cardRt.sizeDelta = new Vector2(minimized ? 110f : 300f, cardRt.sizeDelta.y);
        }

        static void SetBtn(Button b, bool on)
        {
            if (b != null && b.gameObject.activeSelf != on) b.gameObject.SetActive(on);
        }

        // ── Actions ──────────────────────────────────────────────────────

        void StartPlacing(string cardName)
        {
            bool ok = BottomBarActionsUI.AdvisorPlayBuildingCard(cardName);
            noteText = ok ? "" : $"The {cardName} card is not in your hand right now.";
            nextRefresh = 0f;
        }

        void OnCable()
        {
            if (forecast == null || forecast.CableTarget < 0) return;
            if (BuildingContextMenuUI.Instance == null || !BuildingContextMenuUI.Instance.ShowPowerPreviewForTile(forecast.CableTarget, forecast.CableLink))
                noteText = "Right-click the building and choose Connect Power.";
            nextRefresh = 0f;
        }

        void OnShed()
        {
            var col = MainGameController.Instance?.Colony;
            if (col == null || forecast == null) return;
            noteText = col.ShedForecastLoads(forecast);
            nextRefresh = 0f;
        }

        // ── Build ────────────────────────────────────────────────────────

        void EnsureBuilt()
        {
            if (cardRt != null) return;
            var canvasGo = new GameObject("Power Advisor Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1140;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            DontDestroyOnLoad(canvasGo);

            var card = new GameObject("Power Forecast", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            card.transform.SetParent(canvasGo.transform, false);
            cardRt = card.GetComponent<RectTransform>();
            cardRt.anchorMin = cardRt.anchorMax = new Vector2(1f, 0.5f);
            cardRt.pivot = new Vector2(1f, 0.5f);
            cardRt.anchoredPosition = new Vector2(-16f, 60f);
            cardRt.sizeDelta = new Vector2(300f, 200f);
            card.GetComponent<Image>().color = new Color(0.035f, 0.065f, 0.14f, 0.96f);
            var outline = card.AddComponent<Outline>();
            outline.effectColor = new Color(0.95f, 0.75f, 0.25f, 0.8f);
            outline.effectDistance = new Vector2(2f, -2f);
            var v = card.GetComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(10, 10, 6, 10);
            v.spacing = 4f;
            v.childControlHeight = true;
            v.childControlWidth = true;
            v.childForceExpandHeight = false;
            v.childForceExpandWidth = true;
            card.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var bar = new GameObject("Title", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            bar.transform.SetParent(card.transform, false);
            bar.GetComponent<LayoutElement>().preferredHeight = 24f;
            title = MakeText(bar.transform, 15f, FontStyles.Bold, new Color(1f, 0.85f, 0.35f, 1f));
            minBtn = MakeButton(bar.transform, "_", out minLabel, 26f);
            minBtn.onClick.AddListener(() =>
            {
                minimized = !minimized;
                minimizedShort = forecast != null ? forecast.ShortKw : -1;
                nextRefresh = 0f;
            });

            detail = MakeText(card.transform, 13f, FontStyles.Normal, new Color(0.85f, 0.9f, 1f, 1f));
            kiloBtn = MakeButton(card.transform, "Deploy Kilopower", out _, 28f);
            kiloBtn.onClick.AddListener(() => StartPlacing("Kilopower"));
            dropBtn = MakeButton(card.transform, "Drop Solar Array", out dropLabel, 28f);
            dropBtn.onClick.AddListener(() => StartPlacing(forecast != null && forecast.DropGenerator == MainGameBuildingId.WindTurbine ? "Windmill" : "Solar"));
            cableBtn = MakeButton(card.transform, "Cable to spare power", out _, 28f);
            cableBtn.onClick.AddListener(OnCable);
            shedBtn = MakeButton(card.transform, "Shed non-essential load", out _, 28f);
            shedBtn.onClick.AddListener(OnShed);
            panelBtn = MakeButton(card.transform, "Open Power Panel (P)", out _, 28f);
            panelBtn.onClick.AddListener(() => { if (!MainGamePowerPanelUI.IsOpen) MainGamePowerPanelUI.Toggle(); });
            note = MakeText(card.transform, 12f, FontStyles.Italic, new Color(0.7f, 1f, 0.75f, 1f));
            note.gameObject.SetActive(false);
        }

        static TextMeshProUGUI MakeText(Transform parent, float size, FontStyles style, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.Normal;
            return t;
        }

        static Button MakeButton(Transform parent, string label, out TextMeshProUGUI text, float h)
        {
            var go = new GameObject("Button " + label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = new Color(0.12f, 0.24f, 0.45f, 1f);
            go.GetComponent<LayoutElement>().preferredHeight = h;
            go.GetComponent<LayoutElement>().minWidth = 26f;
            text = MakeText(go.transform, 13f, FontStyles.Bold, Color.white);
            text.alignment = TextAlignmentOptions.Center;
            var rt = text.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            text.text = label;
            return go.GetComponent<Button>();
        }
    }
}

