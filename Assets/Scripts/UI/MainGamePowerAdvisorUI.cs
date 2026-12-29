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
        float noteSetAt;
        readonly List<int> noteShedTiles = new();

        // HGW-180 / HGW-188 Best Power Routing view: one-click "Apply Best Power Route" + ranked fixes.
        Button applyBestBtn;
        TextMeshProUGUI applyBestLabel;
        Button routeBtn;
        TextMeshProUGUI routeBtnLabel, routeText;
        readonly List<Button> fixBtns = new();
        readonly List<TextMeshProUGUI> fixLabels = new();
        MainGameColony.PowerRoutingAdvice advice;
        bool routingOpen;
        int routingFocus = -1;
        float nextRouting;

        /// <summary>HGW-180: open the card on Best Power Routing (Power panel or a building's right-click menu).</summary>
        public static void OpenRouting(int focusTile)
        {
            // Best Power Routing now opens as a situation window, not the card off to the side.
            MainGameDecisionWindowUI.EnsureAttached();
            MainGameDecisionWindowUI.OpenBestPowerRouting(focusTile);
        }

        static void OpenRoutingSideCard_Unused(int focusTile)
        {
            EnsureExists();
            if (Instance == null) return;
            Instance.routingOpen = true;
            Instance.routingFocus = focusTile;
            Instance.minimized = false;
            Instance.advice = null;
            Instance.noteText = "";
            Instance.nextRefresh = 0f;
            Instance.nextRouting = 0f;
        }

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
            // Brian 2026-12-20: when power gets low (the same condition that shows this box), unlock the power cards.
            if (forecast.Show && col.UnlockPowerCardsWhenLow())
                MainGameController.Instance.RefreshHandUnlocks();
            if (!forecast.Show && !routingOpen)
            {
                minimized = false;
                noteText = "";
                noteShedTiles.Clear();
                if (cardRt != null && cardRt.gameObject.activeSelf) cardRt.gameObject.SetActive(false);
                return;
            }
            // HGW-197: clear stale "Applied: Switched off ..." / status notes once resolved or superseded.
            if (noteShedTiles.Count > 0)
            {
                bool anyStillOff = false;
                foreach (int st in noteShedTiles)
                    if (col.PowerSwitchedOff(st)) { anyStillOff = true; break; }
                if (!anyStillOff)
                {
                    noteText = "";
                    noteShedTiles.Clear();
                }
            }
            if (noteText.Length > 0 && Time.unscaledTime - noteSetAt > 15f && forecast.ShortKw <= 0 && !col.CableJobActive)
            {
                noteText = "";
                noteShedTiles.Clear();
            }
            // Brian 2026-12-24: the side power box no longer shows. When a power issue appears (the same forecast.Show
            // condition that used to open it), pop up the Best Power Routing situation window (FP2 style, with picture).
            MaybePopPowerSituation(col);
            if (cardRt != null && cardRt.gameObject.activeSelf) cardRt.gameObject.SetActive(false);
            return;
#pragma warning disable 162
            if (minimized && forecast.ShortKw > minimizedShort + 2) minimized = false;
            EnsureBuilt();
            if (!cardRt.gameObject.activeSelf) cardRt.gameObject.SetActive(true);
            bool routing = routingOpen && !minimized;
            // Brian 2026-12-20 (8:07): the forecast box itself lists the multiple-choice fixes.
            bool showFixes = !minimized && (routing || forecast.Show);
            if (showFixes && (advice == null || Time.unscaledTime >= nextRouting))
            {
                advice = col.BestPowerRouting(routingFocus);
                nextRouting = Time.unscaledTime + 2f; // cable routes are planned here, so not every half second
            }
            string head = routing ? advice.Headline : forecast.Show ? forecast.Headline : "POWER";
            title.text = minimized ? "POWER" : MainGameUiText.SanitizeForTmp(head);
            bool fc = !minimized && !routing && forecast.Show;
            detail.gameObject.SetActive(fc);
            detail.text = MainGameUiText.SanitizeForTmp(forecast.Detail);
            minLabel.text = minimized ? "+" : "_";
            // Brian 2026-12-20: no separate deploy buttons; power-card choices are listed with the fixes.
            SetBtn(kiloBtn, false);
            SetBtn(dropBtn, false);
            if (forecast.DropGenerator != MainGameBuildingId.None)
                dropLabel.text = forecast.DropGenerator == MainGameBuildingId.Solar ? "Drop Solar Array" : "Drop Windmill";
            SetBtn(cableBtn, fc && forecast.CableTarget >= 0);
            SetBtn(shedBtn, fc && forecast.ShedTiles.Count > 0);
            bool showApplyBest = !minimized && (routing ? (advice != null && advice.Fixes.Count > 0) : (forecast.Show || col.HasBestPowerRouteFix()));
            SetBtn(applyBestBtn, showApplyBest);
            if (showApplyBest && applyBestLabel != null)
                applyBestLabel.text = MainGameUiText.SanitizeForTmp(col.BestPowerRouteButtonLabel(routingOpen ? routingFocus : -1));
            SetBtn(panelBtn, !minimized);
            SetBtn(routeBtn, !minimized);
            routeBtnLabel.text = !routing ? "Best Power Routing" : forecast.Show ? "< Back to forecast" : "Close routing";
            routeText.gameObject.SetActive(showFixes);
            if (showFixes)
            {
                var sb = new System.Text.StringBuilder();
                int shown = 0;
                foreach (var w in advice.Why)
                {
                    if (shown++ >= 6) break;
                    if (sb.Length > 0) sb.Append('\n');
                    sb.Append("- ").Append(w);
                }
                if (advice.Fixes.Count > 0) sb.Append("\n<b><color=#FFD84A>Individual fixes (click any to apply):</color></b>");
                routeText.text = MainGameUiText.SanitizeForTmp(sb.ToString());
            }
            for (int i = 0; i < fixBtns.Count; i++)
            {
                bool on = showFixes && advice != null && i < advice.Fixes.Count;
                SetBtn(fixBtns[i], on);
                if (on) fixLabels[i].text = MainGameUiText.SanitizeForTmp($"<b><color=#7CFF9A>[Apply]</color></b> {i + 1}. {advice.Fixes[i].Label}");
            }
            note.gameObject.SetActive(!minimized && noteText.Length > 0);
            note.text = MainGameUiText.SanitizeForTmp(noteText);
            cardRt.sizeDelta = new Vector2(minimized ? 110f : showFixes ? 430f : 300f, cardRt.sizeDelta.y);
        }

        // Power situation popup: once per issue. After the player closes it, it comes back only if the issue clears and
        // returns, or the shortfall gets worse by more than 2 kW (the old box un-minimized at the same point).
        bool powerSituationShown;
        bool powerSituationDismissed;
        int powerSituationDismissedShort;

        void MaybePopPowerSituation(MainGameColony col)
        {
            bool batteryWarning = col.EarlyPowerWarningActive(out _);
            if (!forecast.Show && !batteryWarning)
            {
                powerSituationShown = false;
                powerSituationDismissed = false;
                return;
            }
            if (powerSituationDismissed && forecast.ShortKw > powerSituationDismissedShort + 2)
                powerSituationDismissed = false;
            if (powerSituationDismissed || powerSituationShown) return;
            if (MainGameDecisionWindowUI.IsOpen) return; // wait for the open situation window to close
            // HGW-407: wait while another full-screen panel is up; the Prologue Globe shows the card on top.
            if ((MainGamePlanetMapUI.IsShowing && !MainGamePrologueGlobe.GlobeOpen) || MainGameHUD.UpgradeScreenOpen
                || MainGameStarshipInteriorUI.IsOpen || MainGameShipView3D.IsOpen || MainGameResearchPickerUI.IsOpen
                || PauseMenuUI.IsOpen || MainMenuUI.IsOpen || MainGameWarmingPlanUI.IsOpen
                || (MainGameHUD.Instance != null && MainGameHUD.Instance.BriefingPanelBlocking)) return;
            // HGW-407: hold the popup while a generator being built or cabled will cover the shortfall.
            if (col.PowerFixAlreadyUnderway()) return;
            MainGameDecisionWindowUI.OpenBestPowerRouting(-1, autoPopup: true);
            powerSituationShown = MainGameDecisionWindowUI.IsOpen;
        }

        /// <summary>The queued battery-drain warning card is showing as the combined power situation window.</summary>
        public static void NotePowerSituationShown()
        {
            if (Instance != null) Instance.powerSituationShown = true;
        }

        /// <summary>Called by the situation window when the player closes an auto-popped power situation.</summary>
        public static void NotePowerSituationClosed()
        {
            if (Instance == null) return;
            Instance.powerSituationDismissed = true;
            Instance.powerSituationDismissedShort = Instance.forecast != null ? Instance.forecast.ShortKw : 0;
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

        void OnApplyBestRoute()
        {
            var ctrl = MainGameController.Instance;
            var col = ctrl?.Colony;
            if (col == null) return;
            bool applied = col.ApplyBestPowerRoute(routingOpen ? routingFocus : -1, out var buildToPlace, out string msg);
            MainGamePowerCableVisuals.Refresh(ctrl);
            MainGamePowerPanelUI.RefreshNow();
            if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
            noteShedTiles.Clear();
            if (!applied && buildToPlace != MainGameBuildingId.None)
            {
                string cardName = MainGameColony.GeneratorCardName(buildToPlace);
                bool placing = BottomBarActionsUI.AdvisorPlayBuildingCard(cardName);
                noteText = placing ? $"Placing {cardName} — click a clear tile to drop it." : msg;
            }
            else
            {
                noteText = msg;
                if (!string.IsNullOrEmpty(msg) && msg.Contains("Switched off"))
                {
                    foreach (var t in col.Board.Tiles)
                        if (col.PowerSwitchedOff(t.Index)) noteShedTiles.Add(t.Index);
                }
            }
            noteSetAt = Time.unscaledTime;
            advice = null;
            nextRouting = 0f;
            nextRefresh = 0f;
        }

        void OnFix(int i)
        {
            var ctrl = MainGameController.Instance;
            var col = ctrl?.Colony;
            if (col == null || advice == null || i < 0 || i >= advice.Fixes.Count) return;
            var f = advice.Fixes[i];
            bool applied = col.ApplyPowerFix(f, out var buildToPlace, out string msg);
            MainGamePowerCableVisuals.Refresh(ctrl);
            MainGamePowerPanelUI.RefreshNow();
            if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
            noteShedTiles.Clear();
            if (!applied && buildToPlace != MainGameBuildingId.None)
            {
                string cardName = MainGameColony.GeneratorCardName(buildToPlace);
                bool placing = BottomBarActionsUI.AdvisorPlayBuildingCard(cardName);
                noteText = placing ? $"Placing {cardName} — click a clear tile to drop it." : msg;
            }
            else
            {
                noteText = msg;
                if (!string.IsNullOrEmpty(msg) && msg.Contains("Switched off"))
                {
                    foreach (var t in col.Board.Tiles)
                        if (col.PowerSwitchedOff(t.Index)) noteShedTiles.Add(t.Index);
                }
            }
            noteSetAt = Time.unscaledTime;
            advice = null;
            nextRouting = 0f;
            nextRefresh = 0f;
        }

        void OnShed()
        {
            var col = MainGameController.Instance?.Colony;
            if (col == null || forecast == null) return;
            noteShedTiles.Clear();
            noteShedTiles.AddRange(forecast.ShedTiles);
            noteText = col.ShedForecastLoads(forecast);
            noteSetAt = Time.unscaledTime;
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
            var barHl = bar.GetComponent<HorizontalLayoutGroup>();
            barHl.childControlHeight = true;
            barHl.childControlWidth = true;
            barHl.childForceExpandHeight = false;
            barHl.childForceExpandWidth = false;
            barHl.spacing = 6f;
            bar.GetComponent<LayoutElement>().minHeight = 26f;
            title = MakeText(bar.transform, 15f, FontStyles.Bold, new Color(1f, 0.85f, 0.35f, 1f));
            title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            minBtn = MakeButton(bar.transform, "_", out minLabel, 26f);
            minBtn.GetComponent<LayoutElement>().preferredWidth = 26f;
            minBtn.onClick.AddListener(() =>
            {
                minimized = !minimized;
                minimizedShort = forecast != null ? forecast.ShortKw : -1;
                nextRefresh = 0f;
            });

            detail = MakeText(card.transform, 13f, FontStyles.Normal, new Color(0.85f, 0.9f, 1f, 1f));

            // HGW-188: Prominent one-click primary button to apply the best power route immediately.
            applyBestBtn = MakeButton(card.transform, "Apply Best Power Route", out applyBestLabel, 36f);
            applyBestBtn.GetComponent<Image>().color = new Color(0.11f, 0.50f, 0.24f, 1f);
            var applyOutline = applyBestBtn.gameObject.AddComponent<Outline>();
            applyOutline.effectColor = new Color(1f, 0.85f, 0.30f, 0.95f);
            applyOutline.effectDistance = new Vector2(1.5f, -1.5f);
            applyBestLabel.fontSize = 14f;
            applyBestLabel.fontStyle = FontStyles.Bold;
            applyBestLabel.color = Color.white;
            applyBestBtn.onClick.AddListener(OnApplyBestRoute);
            applyBestBtn.gameObject.SetActive(false);

            // HGW-180: Best Power Routing (why buildings have no power, and ranked one-click fixes).
            routeBtn = MakeButton(card.transform, "Best Power Routing", out routeBtnLabel, 30f);
            routeBtn.GetComponent<Image>().color = new Color(0.55f, 0.4f, 0.05f, 1f);
            routeBtnLabel.color = new Color(1f, 0.92f, 0.55f, 1f);
            routeBtn.onClick.AddListener(() =>
            {
                if (!routingOpen) { MainGameDecisionWindowUI.OpenBestPowerRouting(-1); return; }
                routingOpen = !routingOpen;
                routingFocus = -1;
                advice = null;
                noteText = "";
                nextRefresh = 0f;
            });
            routeText = MakeText(card.transform, 12f, FontStyles.Normal, new Color(0.88f, 0.92f, 1f, 1f));
            routeText.richText = true;
            routeText.gameObject.SetActive(false);
            for (int i = 0; i < 7; i++)
            {
                int idx = i;
                var fb = MakeButton(card.transform, "Fix " + i, out var fl, 52f);
                fb.GetComponent<Image>().color = new Color(0.14f, 0.30f, 0.54f, 1f);
                var fo = fb.gameObject.AddComponent<Outline>();
                fo.effectColor = new Color(0.45f, 0.72f, 1f, 0.65f);
                fo.effectDistance = new Vector2(1f, -1f);
                fl.fontSize = 12f;
                fl.fontStyle = FontStyles.Normal;
                fl.richText = true;
                fl.alignment = TextAlignmentOptions.MidlineLeft;
                fl.margin = new Vector4(8f, 2f, 8f, 2f);
                fb.onClick.AddListener(() => OnFix(idx));
                fb.gameObject.SetActive(false);
                fixBtns.Add(fb);
                fixLabels.Add(fl);
            }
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

