using System;
using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.UI.Containers;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// Frostpunk 2-style interactive decision windows (Hunger, Sickness, The Dust Storm Draws Near,
    /// Colonists on the Way, Scientific Discovery) plus the Cross-Site Crisis Alert Banner.
    /// Choices start normal game actions (playing a card from hand, opening Starship interior,
    /// approving repair sign-offs, opening Research Picker) and NEVER bypass research locks.
    /// </summary>
    public sealed partial class MainGameDecisionWindowUI : MonoBehaviour
    {
        public static MainGameDecisionWindowUI Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance.modalRoot != null && Instance.modalRoot.activeSelf;

        // Palette: Bold navy aesthetic (no rainbow strip), dark urgent vs light corporate dispatch vs celebratory discovery
        static readonly Color BackdropColor = new(0.02f, 0.04f, 0.08f, 0.74f);

        static readonly Color DarkCardBg = new(0.059f, 0.102f, 0.180f, 0.98f);       // #0F1A2E
        static readonly Color DarkCardBorder = new(0.141f, 0.227f, 0.369f, 1f);      // #243A5E
        static readonly Color DarkDivider = new(0.133f, 0.212f, 0.329f, 0.9f);       // #223654
        static readonly Color DarkStatusBg = new(0.102f, 0.153f, 0.251f, 0.95f);     // #1A2740
        static readonly Color DarkBodyText = new(0.84f, 0.89f, 0.95f, 1f);
        static readonly Color DarkSiteText = new(0.49f, 0.60f, 0.75f, 1f);
        static readonly Color DarkBtnPrimary = new(0.114f, 0.267f, 0.463f, 1f);      // #1D4476
        static readonly Color DarkBtnSecondary = new(0.082f, 0.157f, 0.271f, 1f);    // #152845
        static readonly Color DarkBtnDefer = new(0.071f, 0.125f, 0.220f, 1f);        // #122038
        static readonly Color DarkBtnBorder = new(0.22f, 0.36f, 0.55f, 0.95f);

        static readonly Color LightCardBg = new(0.863f, 0.898f, 0.949f, 0.99f);      // #DCE5F2
        static readonly Color LightCardBorder = new(0.58f, 0.68f, 0.80f, 1f);        // #94ADC9
        static readonly Color LightDivider = new(0.71f, 0.78f, 0.86f, 1f);
        static readonly Color LightStatusBg = new(0.784f, 0.839f, 0.910f, 1f);       // #C8D6E8
        static readonly Color LightTitleText = new(0.055f, 0.106f, 0.188f, 1f);      // #0E1B30
        static readonly Color LightBodyText = new(0.12f, 0.19f, 0.30f, 1f);
        static readonly Color LightSiteText = new(0.28f, 0.39f, 0.53f, 1f);
        static readonly Color LightBtnPrimary = new(0.102f, 0.239f, 0.431f, 1f);     // #1A3D6E
        static readonly Color LightBtnSecondary = new(0.941f, 0.961f, 0.988f, 1f);   // #F0F5FC
        static readonly Color LightBtnBorder = new(0.56f, 0.66f, 0.78f, 1f);

        static readonly Color DiscCardBg = new(0.063f, 0.137f, 0.251f, 0.98f);       // #102340
        static readonly Color DiscCardBorder = new(0.220f, 0.620f, 0.890f, 0.95f);   // #389EE3
        static readonly Color DiscStatusBg = new(0.086f, 0.200f, 0.361f, 0.95f);

        static readonly Color AccentHunger = new(0.910f, 0.608f, 0.235f, 1f);        // #E89B3C
        static readonly Color AccentSickness = new(0.259f, 0.647f, 0.961f, 1f);      // #42A5F5
        static readonly Color AccentDustStorm = new(0.902f, 0.408f, 0.188f, 1f);     // #E66830
        static readonly Color AccentDispatch = new(0.173f, 0.322f, 0.510f, 1f);      // #2C5282
        static readonly Color AccentDiscovery = new(0.220f, 0.741f, 0.973f, 1f);     // #38BDF8
        static readonly Color DiscoveryKickerGold = new(0.965f, 0.784f, 0.373f, 1f); // #F6C85F

        static readonly Color CaptionPrimaryDark = new(0.45f, 0.73f, 0.92f, 1f);
        static readonly Color CaptionSecondaryDark = new(0.55f, 0.65f, 0.78f, 1f);
        static readonly Color CaptionWarnDark = new(0.89f, 0.46f, 0.40f, 1f);
        static readonly Color CaptionPrimaryLight = new(0.17f, 0.34f, 0.54f, 1f);
        static readonly Color CaptionSecondaryLight = new(0.32f, 0.42f, 0.55f, 1f);
        static readonly Color CaptionWarnLight = new(0.76f, 0.26f, 0.22f, 1f);

        struct ChoiceSpec
        {
            public string Label;
            public string Caption;
            public bool Interactable;
            public bool IsPrimary;
            public bool IsDeferWarning;
            public Action OnClick;
            public bool IsDismiss;
            public bool QuietHide;
            public bool KeepDisabledVisible;
            public MainGameBuildingId BuildId;
            public string BuildName;
            public int MaterialsNeeded;
        }

        Canvas canvas;
        GameObject modalRoot;
        Image cardBorderImg;
        Image cardBgImg;
        Image topAccentImg;
        RawImage artImage;
        TextMeshProUGUI kickerText;
        TextMeshProUGUI titleText;
        TextMeshProUGUI siteText;
        Image dividerImg;
        TextMeshProUGUI bodyText;
        Image statusBgImg;
        Image statusAccentImg;
        TextMeshProUGUI statusText;

        readonly Button[] choiceButtons = new Button[5];
        readonly Image[] choiceBgImgs = new Image[5];
        readonly Image[] choiceBorderImgs = new Image[5];
        readonly TextMeshProUGUI[] choiceLabels = new TextMeshProUGUI[5];
        readonly TextMeshProUGUI[] choiceCaptions = new TextMeshProUGUI[5];
        readonly GameObject[] choiceBlocks = new GameObject[5];
        readonly Action[] choiceActions = new Action[5];

        // "Go to site" button on a window that belongs to a camp other than the one in view.
        GameObject goSiteRoot;
        TextMeshProUGUI goSiteLabel;

        // A choice that needs the event camp's own board / build menu switches there first; the follow-up runs after the load.
        static int pendingSite = -1;
        static string pendingCardSearch;
        static string pendingCardDisplay;
        static bool pendingStarship;
        static float pendingSince;
        static float pendingSiteArrived = -1f;

        // Cross-site alert banner
        GameObject remoteBannerRoot;
        Image remoteAccentImg;
        TextMeshProUGUI remoteTitleText;
        TextMeshProUGUI remoteSubText;
        Button remoteGoBtn;
        TextMeshProUGUI remoteGoLabel;
        Button remoteDismissBtn;
        MainGameDecisionWindowEntry shownRemoteCrisis;

        MainGameDecisionWindowEntry currentEntry;
        bool isPreviewMode;
        // Best Power Routing shown as a situation window (Brian 2026-12-24: "its supposed to be in a situation window
        // instead of a window off to the side"). Player-opened, not queued, never saved.
        bool routingWindowOpen;
        int routingWindowFocus = -1;
        string routingWindowNote = "";

        /// <summary>Open Best Power Routing in the situation window (Power panel, building right-click, forecast card).</summary>
        bool routingWindowAuto;
        bool routingWindowQueued;
        public static bool IsRoutingWindowOpen => Instance != null && Instance.routingWindowOpen && IsOpen;

        public static void OpenBestPowerRouting(int focusTile, bool autoPopup = false)
        {
            EnsureAttached();
            if (Instance == null) return;
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null || !MainGameController.IsActive) return;
            Instance.routingWindowOpen = true;
            Instance.routingWindowAuto = autoPopup;
            Instance.routingWindowFocus = focusTile;
            Instance.routingWindowNote = "";
            Instance.isPreviewMode = false;
            // A real situation card that is open stays queued-open in the colony and comes back after this closes.
            Instance.PresentWindow(col, new MainGameDecisionWindowEntry
            {
                kind = (int)MainGameEventCardKind.PowerWarning,
                siteIndex = col.ActiveCampIndex
            });
        }

        void CloseRoutingWindow()
        {
            if (routingWindowQueued) col_CompleteQueued();
            if (routingWindowAuto) MainGamePowerAdvisorUI.NotePowerSituationClosed();
            routingWindowAuto = false;
            routingWindowOpen = false;
            routingWindowNote = "";
            CloseModal(releaseClock: true);
        }

        /// <summary>Closes a queued battery-drain warning that was shown as the combined power situation window.</summary>
        void col_CompleteQueued()
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            routingWindowQueued = false;
            col?.CompleteOpenDecisionWindow(deferred: true);
        }

        void BuildBestPowerRoutingContent(MainGameColony col, List<ChoiceSpec> choices)
        {
            artImage.texture = LoadArt("event_art_dust_storm");
            kickerText.text = "POWER SITUATION";
            string batteryWhy = "";
            bool batteryWarning = col != null && col.EarlyPowerWarningActive(out batteryWhy);
            bool labDark = col != null && col.UnpoweredScienceLabTile() >= 0;
            titleText.text = batteryWarning ? (labDark ? "POWER IS RUNNING SHORT" : "SHIP BATTERY IS DRAINING") : "BEST POWER ROUTING";
            siteText.text = MainGameUiText.SanitizeForTmp((col != null ? col.SiteDisplayName(col.ActiveCampIndex) : "Landing Basin").ToUpperInvariant());
            var advice = col != null ? col.BestPowerRouting(routingWindowFocus) : null;
            var sb = new System.Text.StringBuilder();
            if (col != null)
            {
                int pct = col.ShipBatteryPercent;
                double bh = col.ShipBatteryHoursLeft();
                sb.Append($"Ship battery {pct}%");
                if (bh >= 0) sb.Append($", about {MainGameColony.FormatEventCountdown((float)bh)} left at the current draw");
                sb.Append('.');
                if (batteryWarning && !string.IsNullOrEmpty(batteryWhy) && !batteryWhy.StartsWith("Ship battery")) sb.Append(' ').Append(batteryWhy);
                if (col.SolarDarkened) sb.Append(" Dust storm: Solar Arrays make 0 kW until it passes.");
                var fc = col.BuildPowerForecast();
                if (fc.Show && !string.IsNullOrEmpty(fc.Detail) && !fc.Detail.Contains("runs out in about")) sb.Append(' ').Append(fc.Detail);
                int coming = col.GeneratorKwUnderConstruction();
                if (coming > 0) sb.Append($" +{coming} kW of generation is being built.");
                sb.Append("\n\n");
            }
            if (advice != null)
            {
                if (!string.IsNullOrEmpty(advice.Headline)) sb.Append(advice.Headline.Replace("BEST POWER ROUTING: ", "")).Append("\n");
                int shown = 0;
                foreach (var w in advice.Why)
                {
                    if (shown++ >= 2) break;
                    sb.Append("- ").Append(w).Append('\n');
                }
            }
            if (col != null && col.BestRouteQueueCount > 0)
                sb.Append($"\n{col.BestRouteQueueCount} cable run(s) queued for the cord crew.");
            bodyText.overflowMode = TextOverflowModes.Truncate;
            bodyText.enableAutoSizing = true;
            bodyText.fontSizeMin = 12f;
            bodyText.fontSizeMax = 16f;
            bodyText.text = MainGameUiText.SanitizeForTmp(sb.ToString().TrimEnd());
            statusText.text = MainGameUiText.SanitizeForTmp(routingWindowNote.Length > 0 ? routingWindowNote
                : "The cord crew walks out and lays every new cable in continuous real time.");

            int scrams = col != null ? col.ScramsAwaitingRestartCount() : 0;
            if (scrams > 0)
            {
                titleText.text = "REACTOR SCRAMMED";
                choices.Add(new ChoiceSpec
                {
                    Label = scrams > 1 ? $"RESTART {scrams} REACTORS" : "RESTART REACTOR",
                    Caption = "Approves the restart. An Engineer or Generalist brings the power back.",
                    Interactable = true,
                    IsPrimary = true,
                    OnClick = () =>
                    {
                        string done = col.RestartWaitingReactors();
                        if (!string.IsNullOrEmpty(done)) MainGameHUD.Instance?.PrependNote(done);
                        MainGamePowerPanelUI.RefreshNow();
                        CloseRoutingWindow();
                    }
                });
            }
            bool has = col != null && col.HasBestPowerRouteFix(routingWindowFocus);
            var routeGen = MainGameBuildingId.None;
            string routeWhy = "";
            if (has && !RouteChoiceUsable(col, routingWindowFocus, out routeGen, out routeWhy))
            {
                has = false;
                if (!string.IsNullOrEmpty(routeWhy) && routingWindowNote.Length == 0)
                    statusText.text = MainGameUiText.SanitizeForTmp(routeWhy);
            }
            if (has)
            {
                string label = col.BestPowerRouteButtonLabel(routingWindowFocus);
                bool addsGen = !string.IsNullOrEmpty(label) && label.StartsWith("Apply Best Route: Add ");
                choices.Add(new ChoiceSpec
                {
                    Label = (string.IsNullOrEmpty(label) ? "Apply Best Power Route" : label).ToUpperInvariant(),
                    Caption = addsGen
                        ? "Picks up a generator card so you can place it near the grid that is short."
                        : "Sends the cord crew to cable idle generators, unpowered buildings and split grids to the grid that needs them.",
                    Interactable = true,
                    IsPrimary = scrams == 0,
                    OnClick = () => RoutingApply(-1)
                });
            }
            // Power generation choices from the old battery-drain card (card placement only; research locks unchanged).
            // HGW-407 pass 6: with spare power and a cable route ready, cabling is the fix.
            bool cableOnly = has && routeGen == MainGameBuildingId.None && col.GetPowerSummary().ColonyShortKw <= 0
                && !(col.BestPowerRouteButtonLabel(routingWindowFocus) ?? "").StartsWith("Apply Best Route: Add ");
            if (col != null && !cableOnly)
            {
                int room = choiceButtons.Length - 1; // leave CLOSE
                void Gen(MainGameBuildingId id, string search, string display, string label, string caption)
                {
                    if (choices.Count >= room) return;
                    if (has && routeGen == id) return; // the route choice already places this generator
                    var ch = EarlyBuildChoice(col, id, search, display, label, caption, false);
                    if (!ch.Interactable) return; // locked by research, not in hand, or not in cargo: don't offer it
                    choices.Add(ch);
                }
                Gen(MainGameBuildingId.WindTurbine, "Windmill", "Windmill", "BUILD WINDMILL GENERATOR",
                    "Selects the Windmill card from hand (storm-proof power). Place it near the grid that needs it.");
                Gen(MainGameBuildingId.Kilopower, "Kilopower", "Kilopower Unit", "DEPLOY KILOPOWER UNIT",
                    "Selects your Kilopower Unit card from ship cargo (storm-proof power).");
                if (!col.SolarDarkened)
                    Gen(MainGameBuildingId.Solar, "Solar Array", "Solar Array", "BUILD SOLAR ARRAY",
                        "Selects the Solar Array card from hand (no power during dust storms).");
                if (choices.Count == 0 && routeGen != MainGameBuildingId.None)
                {
                    var step = BuildUnblockStep(col, new ChoiceSpec { BuildId = routeGen, BuildName = MainGameColony.GeneratorName(routeGen) });
                    if (step.HasValue) choices.Add(step.Value);
                }
            }
            bool anyFix = choices.Count > 0;
            choices.Add(new ChoiceSpec
            {
                Label = anyFix ? "CLOSE" : "GOT IT",
                Caption = anyFix ? "Leave the power grid as it is for now." : "Closes this card.",
                IsDismiss = true,
                Interactable = true,
                OnClick = CloseRoutingWindow
            });
        }

        void RoutingApply(int fixIndex)
        {
            var ctrl = MainGameController.Instance;
            var col = ctrl != null ? ctrl.Colony : null;
            if (col == null) { CloseRoutingWindow(); return; }
            bool applied;
            MainGameBuildingId buildToPlace;
            string msg;
            if (fixIndex < 0)
                applied = col.ApplyBestPowerRoute(routingWindowFocus, out buildToPlace, out msg);
            else
            {
                var advice = col.BestPowerRouting(routingWindowFocus);
                if (fixIndex >= advice.Fixes.Count) { CloseRoutingWindow(); return; }
                applied = col.ApplyPowerFix(advice.Fixes[fixIndex], out buildToPlace, out msg);
            }
            MainGamePowerCableVisuals.Refresh(ctrl);
            MainGamePowerPanelUI.RefreshNow();
            if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
            if (!applied && buildToPlace != MainGameBuildingId.None)
            {
                CloseRoutingWindow();
                PlaceRoutedGenerator(col, buildToPlace);
                return;
            }
            if (!applied) NoteNoOp("Apply Best Power Route", msg);
            routeCheckAt = -10f;
            // Stay open only while a different fix is left, so a queued cable never leaves a button that repeats itself.
            if (!applied || string.IsNullOrEmpty(msg) || msg == routingWindowNote || currentEntry == null
                || !RouteChoiceUsable(col, routingWindowFocus, out var nextGen, out _) || nextGen != MainGameBuildingId.None)
            {
                CloseRoutingWindow();
                return;
            }
            routingWindowNote = msg;
            RefreshOpenWindow(col, currentEntry);
        }
        bool heldClock;
        float nextPollTime;

        static readonly Dictionary<string, Texture2D> ArtCache = new();

        public static void EnsureAttached()
        {
            if (Instance != null) return;
            var go = new GameObject("MainGameDecisionWindow_Canvas");
            if (Application.isPlaying) DontDestroyOnLoad(go);
            Instance = go.AddComponent<MainGameDecisionWindowUI>();
            Instance.BuildUI();
        }

        void OnDestroy()
        {
            ReleaseClockHold();
            if (Instance == this) Instance = null;
        }

        public bool PointerBlocksWorldClicks() => IsOpen;

        static Texture2D LoadArt(string resourceName)
        {
            if (ArtCache.TryGetValue(resourceName, out var cached) && cached != null) return cached;
            var tex = Resources.Load<Texture2D>("UI/DecisionWindows/" + resourceName);
            if (tex != null) ArtCache[resourceName] = tex;
            return tex;
        }

        void BuildUI()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1370; // over the HUD (500), card hand (480), camp switcher (1340), site alerts (1360) and Plan (1365); under the pause menu (1400)
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            BuildModalWindow();
            BuildRemoteCrisisBanner();
        }

        void BuildModalWindow()
        {
            modalRoot = new GameObject("DecisionModalBackdrop", typeof(RectTransform), typeof(Image));
            modalRoot.transform.SetParent(transform, false);
            var backdropRt = modalRoot.GetComponent<RectTransform>();
            backdropRt.anchorMin = Vector2.zero;
            backdropRt.anchorMax = Vector2.one;
            backdropRt.offsetMin = Vector2.zero;
            backdropRt.offsetMax = Vector2.zero;
            modalRoot.GetComponent<Image>().color = BackdropColor;

            // Outer 1px border frame
            var borderGo = new GameObject("CardBorder", typeof(RectTransform), typeof(Image));
            borderGo.transform.SetParent(modalRoot.transform, false);
            var borderRt = borderGo.GetComponent<RectTransform>();
            borderRt.anchorMin = new Vector2(0.5f, 0.5f);
            borderRt.anchorMax = new Vector2(0.5f, 0.5f);
            borderRt.pivot = new Vector2(0.5f, 0.5f);
            // Declutter/polish pass (Brian 2026-12-21): slightly shorter card (688 -> 664) so it sits inside the
            // viewport with a clean margin above the bottom card bar.
            borderRt.sizeDelta = new Vector2(476f, 664f);
            borderRt.anchoredPosition = Vector2.zero;
            cardBorderImg = borderGo.GetComponent<Image>();
            cardBorderImg.color = DarkCardBorder;

            // Inner card background
            var cardGo = new GameObject("CardBg", typeof(RectTransform), typeof(Image));
            cardGo.transform.SetParent(borderGo.transform, false);
            var cardRt = cardGo.GetComponent<RectTransform>();
            cardRt.anchorMin = Vector2.zero;
            cardRt.anchorMax = Vector2.one;
            cardRt.offsetMin = new Vector2(1f, 1f);
            cardRt.offsetMax = new Vector2(-1f, -1f);
            cardBgImg = cardGo.GetComponent<Image>();
            cardBgImg.color = DarkCardBg;

            // Top 2px accent strip (navy-matched theme accent, no rainbow)
            var topAccentGo = new GameObject("TopAccent", typeof(RectTransform), typeof(Image));
            topAccentGo.transform.SetParent(cardGo.transform, false);
            var topRt = topAccentGo.GetComponent<RectTransform>();
            topRt.anchorMin = new Vector2(0f, 1f);
            topRt.anchorMax = new Vector2(1f, 1f);
            topRt.pivot = new Vector2(0.5f, 1f);
            topRt.sizeDelta = new Vector2(0f, 2.5f);
            topRt.anchoredPosition = Vector2.zero;
            topAccentImg = topAccentGo.GetComponent<Image>();
            topAccentImg.color = AccentHunger;
            topAccentImg.raycastTarget = false;

            // Top full-bleed artwork banner
            var artGo = new GameObject("BannerArt", typeof(RectTransform), typeof(RawImage));
            artGo.transform.SetParent(cardGo.transform, false);
            var artRt = artGo.GetComponent<RectTransform>();
            artRt.anchorMin = new Vector2(0f, 1f);
            artRt.anchorMax = new Vector2(1f, 1f);
            artRt.pivot = new Vector2(0.5f, 1f);
            artRt.sizeDelta = new Vector2(0f, 206f);
            artRt.anchoredPosition = new Vector2(0f, -2.5f);
            artImage = artGo.GetComponent<RawImage>();
            artImage.raycastTarget = false;

            // Content container below artwork
            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup));
            contentGo.transform.SetParent(cardGo.transform, false);
            var contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 0f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.offsetMin = new Vector2(28f, 10f);
            contentRt.offsetMax = new Vector2(-28f, -210f);
            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 5f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Kicker
            kickerText = MakeTmp(contentGo.transform, "Kicker", "", 11f, FontStyles.Bold, TextAlignmentOptions.Center, 16f);
            kickerText.characterSpacing = 3.5f;

            // Title
            titleText = MakeTmp(contentGo.transform, "Title", "", 22f, FontStyles.Bold, TextAlignmentOptions.Center, 28f);
            titleText.characterSpacing = 1.6f;

            // Site subtitle
            siteText = MakeTmp(contentGo.transform, "Site", "", 11f, FontStyles.Bold, TextAlignmentOptions.Center, 16f);
            siteText.characterSpacing = 3.0f;

            // Divider
            var divGo = new GameObject("Divider", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            divGo.transform.SetParent(contentGo.transform, false);
            dividerImg = divGo.GetComponent<Image>();
            dividerImg.color = DarkDivider;
            dividerImg.raycastTarget = false;
            divGo.GetComponent<LayoutElement>().preferredHeight = 1f;

            // Body text (colonist voice)
            bodyText = MakeTmp(contentGo.transform, "Body", "", 12.8f, FontStyles.Normal, TextAlignmentOptions.TopLeft, 92f);
            bodyText.overflowMode = TextOverflowModes.Overflow;
            bodyText.textWrappingMode = TextWrappingModes.Normal;
            bodyText.lineSpacing = 4f;

            // Status / countdown inset bar
            var statusGo = new GameObject("StatusBar", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            statusGo.transform.SetParent(contentGo.transform, false);
            statusBgImg = statusGo.GetComponent<Image>();
            statusBgImg.color = DarkStatusBg;
            statusBgImg.raycastTarget = false;
            statusGo.GetComponent<LayoutElement>().preferredHeight = 32f;

            var statusAccentGo = new GameObject("StatusAccent", typeof(RectTransform), typeof(Image));
            statusAccentGo.transform.SetParent(statusGo.transform, false);
            var saRt = statusAccentGo.GetComponent<RectTransform>();
            saRt.anchorMin = new Vector2(0f, 0f);
            saRt.anchorMax = new Vector2(0f, 1f);
            saRt.pivot = new Vector2(0f, 0.5f);
            saRt.sizeDelta = new Vector2(3.5f, 0f);
            saRt.anchoredPosition = Vector2.zero;
            statusAccentImg = statusAccentGo.GetComponent<Image>();
            statusAccentImg.raycastTarget = false;

            statusText = MakeTmp(statusGo.transform, "StatusText", "", 12f, FontStyles.Bold, TextAlignmentOptions.Center, 32f);
            var stRt = statusText.rectTransform;
            stRt.anchorMin = Vector2.zero;
            stRt.anchorMax = Vector2.one;
            stRt.offsetMin = new Vector2(10f, 0f);
            stRt.offsetMax = new Vector2(-8f, 0f);

            // Small spacer before choices
            var spacer = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
            spacer.transform.SetParent(contentGo.transform, false);
            spacer.GetComponent<LayoutElement>().preferredHeight = 6f;

            // 3 Choice button blocks (button + helper caption directly below)
            for (int i = 0; i < choiceBlocks.Length; i++)
            {
                int idx = i;
                var block = new GameObject($"ChoiceBlock_{i}", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
                block.transform.SetParent(contentGo.transform, false);
                var bVlg = block.GetComponent<VerticalLayoutGroup>();
                bVlg.spacing = 3f;
                bVlg.childControlWidth = true;
                bVlg.childControlHeight = true;
                bVlg.childForceExpandWidth = true;
                bVlg.childForceExpandHeight = false;
                block.GetComponent<LayoutElement>().preferredHeight = 54f;
                choiceBlocks[i] = block;

                var btnBorder = new GameObject("BtnBorder", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                btnBorder.transform.SetParent(block.transform, false);
                btnBorder.GetComponent<LayoutElement>().preferredHeight = 36f;
                choiceBorderImgs[i] = btnBorder.GetComponent<Image>();
                choiceBorderImgs[i].color = DarkBtnBorder;

                var btnGo = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button));
                btnGo.transform.SetParent(btnBorder.transform, false);
                var btnRt = btnGo.GetComponent<RectTransform>();
                btnRt.anchorMin = Vector2.zero;
                btnRt.anchorMax = Vector2.one;
                btnRt.offsetMin = new Vector2(1f, 1f);
                btnRt.offsetMax = new Vector2(-1f, -1f);
                choiceBgImgs[i] = btnGo.GetComponent<Image>();
                var btn = btnGo.GetComponent<Button>();
                btn.targetGraphic = choiceBgImgs[i];
                btn.onClick.AddListener(() => OnChoiceClicked(idx));
                choiceButtons[i] = btn;

                var lbl = MakeTmp(btnGo.transform, "Label", "", 12.5f, FontStyles.Bold, TextAlignmentOptions.Center, 34f);
                lbl.characterSpacing = 1.4f;
                var lrt = lbl.rectTransform;
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.offsetMin = new Vector2(8f, 0f);
                lrt.offsetMax = new Vector2(-8f, 0f);
                choiceLabels[i] = lbl;

                var cap = MakeTmp(block.transform, "Caption", "", 10.2f, FontStyles.Normal, TextAlignmentOptions.Center, 15f);
                cap.overflowMode = TextOverflowModes.Overflow;
                cap.textWrappingMode = TextWrappingModes.Normal;
                choiceCaptions[i] = cap;
            }

            // Go-to-site button (top-right of the artwork), shown only for another camp's event.
            goSiteRoot = new GameObject("GoToSiteBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            goSiteRoot.transform.SetParent(cardGo.transform, false);
            var gRt = goSiteRoot.GetComponent<RectTransform>();
            // Polish pass: top-LEFT corner of the artwork (open sky in the event art), so the button no longer covers
            // the ship / structure on the right side of the header art.
            gRt.anchorMin = new Vector2(0f, 1f);
            gRt.anchorMax = new Vector2(0f, 1f);
            gRt.pivot = new Vector2(0f, 1f);
            gRt.sizeDelta = new Vector2(190f, 28f);
            gRt.anchoredPosition = new Vector2(10f, -10f);
            goSiteRoot.GetComponent<Image>().color = new Color(0.114f, 0.267f, 0.463f, 0.96f);
            goSiteRoot.GetComponent<Button>().onClick.AddListener(OnGoToEventSiteClicked);
            goSiteLabel = MakeTmp(goSiteRoot.transform, "Label", "", 10.8f, FontStyles.Bold, TextAlignmentOptions.Center, 26f);
            var glRt = goSiteLabel.rectTransform;
            glRt.anchorMin = Vector2.zero;
            glRt.anchorMax = Vector2.one;
            glRt.offsetMin = Vector2.zero;
            glRt.offsetMax = Vector2.zero;
            goSiteRoot.SetActive(false);

            modalRoot.SetActive(false);
        }

        void OnGoToEventSiteClicked()
        {
            if (isPreviewMode || currentEntry == null) return;
            var ctrl = MainGameController.Instance;
            int target = currentEntry.siteIndex;
            string why = "";
            CloseModal(releaseClock: true);
            // The open window is saved back to its camp's queue by the switch and pops again after the load.
            if (ctrl != null && !ctrl.SwitchToCamp(target, out why))
                ReportFailure("Jump to camp", string.IsNullOrEmpty(why) ? "Can't switch to that camp right now." : why);
        }

        /// <summary>Runs a choice that needs the event camp's board: at that camp now, or after switching to it.</summary>
        bool EnsureEventSiteInView(MainGameColony col, out bool switching)
        {
            switching = false;
            if (col == null || pendingSite < 0 || pendingSite == col.ActiveCampIndex) return true;
            var ctrl = MainGameController.Instance;
            int target = pendingSite;
            string why = "";
            if (ctrl != null && ctrl.SwitchToCamp(target, out why))
            {
                switching = true;
                return true;
            }
            if (ctrl != null && !string.IsNullOrEmpty(why)) MainGameHUD.Instance?.PrependNote(why);
            pendingSite = -1;
            pendingCardSearch = null;
            pendingStarship = false;
            return false;
        }

        void RunPendingSiteAction(MainGameColony col)
        {
            if (pendingSite < 0) return;
            if (col.ActiveCampIndex != pendingSite)
            {
                pendingSiteArrived = -1f;
                if (Time.unscaledTime - pendingSince > 30f) { pendingSite = -1; pendingCardSearch = null; pendingStarship = false; }
                return;
            }
            if (pendingSiteArrived < 0f) pendingSiteArrived = Time.unscaledTime;
            string card = pendingCardSearch, display = pendingCardDisplay;
            bool ship = pendingStarship;
            pendingSite = -1;
            pendingCardSearch = null;
            pendingStarship = false;
            ReturnToCampView();
            if (ship) MainGameStarshipInteriorUI.Open();
            else if (!string.IsNullOrEmpty(card) && !BottomBarActionsUI.AdvisorPlayBuildingCard(card))
            {
                // The camp just loaded: give the hand a few seconds to be ready before giving up.
                if (Time.unscaledTime - pendingSiteArrived < 8f)
                {
                    pendingSite = col.ActiveCampIndex;
                    pendingCardSearch = card;
                    pendingCardDisplay = display;
                    return;
                }
                MainGameHUD.Instance?.PrependNote($"{display} card is not in your hand right now.");
            }
        }

        void BuildRemoteCrisisBanner()
        {
            remoteBannerRoot = new GameObject("RemoteCrisisAlertBanner", typeof(RectTransform), typeof(Image));
            remoteBannerRoot.transform.SetParent(transform, false);
            var rt = remoteBannerRoot.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(740f, 54f);
            rt.anchoredPosition = new Vector2(0f, -66f);
            remoteBannerRoot.GetComponent<Image>().color = new Color(0.059f, 0.106f, 0.188f, 0.96f);

            var borderOutline = remoteBannerRoot.AddComponent<Outline>();
            borderOutline.effectColor = new Color(0.910f, 0.608f, 0.235f, 0.85f);
            borderOutline.effectDistance = new Vector2(1.5f, -1.5f);

            var accentGo = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            accentGo.transform.SetParent(remoteBannerRoot.transform, false);
            var aRt = accentGo.GetComponent<RectTransform>();
            aRt.anchorMin = new Vector2(0f, 0f);
            aRt.anchorMax = new Vector2(0f, 1f);
            aRt.pivot = new Vector2(0f, 0.5f);
            aRt.sizeDelta = new Vector2(5f, 0f);
            aRt.anchoredPosition = Vector2.zero;
            remoteAccentImg = accentGo.GetComponent<Image>();
            remoteAccentImg.color = AccentHunger;
            remoteAccentImg.raycastTarget = false;

            remoteTitleText = MakeTmp(remoteBannerRoot.transform, "Title", "", 12.5f, FontStyles.Bold, TextAlignmentOptions.Left, 20f);
            var tRt = remoteTitleText.rectTransform;
            tRt.anchorMin = new Vector2(0f, 0.5f);
            tRt.anchorMax = new Vector2(1f, 1f);
            tRt.offsetMin = new Vector2(16f, 0f);
            tRt.offsetMax = new Vector2(-286f, -4f);

            remoteSubText = MakeTmp(remoteBannerRoot.transform, "Sub", "", 11f, FontStyles.Normal, TextAlignmentOptions.Left, 18f);
            var sRt = remoteSubText.rectTransform;
            sRt.anchorMin = new Vector2(0f, 0f);
            sRt.anchorMax = new Vector2(1f, 0.5f);
            sRt.offsetMin = new Vector2(16f, 5f);
            sRt.offsetMax = new Vector2(-286f, 0f);
            remoteSubText.color = DarkBodyText;

            // [Go to Site] button
            var goBtnGo = new GameObject("GoBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            goBtnGo.transform.SetParent(remoteBannerRoot.transform, false);
            var gRt = goBtnGo.GetComponent<RectTransform>();
            gRt.anchorMin = new Vector2(1f, 0.5f);
            gRt.anchorMax = new Vector2(1f, 0.5f);
            gRt.pivot = new Vector2(1f, 0.5f);
            gRt.sizeDelta = new Vector2(194f, 34f);
            gRt.anchoredPosition = new Vector2(-82f, 0f);
            goBtnGo.GetComponent<Image>().color = DarkBtnPrimary;
            remoteGoBtn = goBtnGo.GetComponent<Button>();
            remoteGoBtn.onClick.AddListener(OnRemoteGoClicked);
            remoteGoLabel = MakeTmp(goBtnGo.transform, "Label", "GO TO SITE", 10.8f, FontStyles.Bold, TextAlignmentOptions.Center, 34f);
            remoteGoLabel.rectTransform.anchorMin = Vector2.zero;
            remoteGoLabel.rectTransform.anchorMax = Vector2.one;
            remoteGoLabel.rectTransform.offsetMin = Vector2.zero;
            remoteGoLabel.rectTransform.offsetMax = Vector2.zero;

            // [Dismiss] button
            var disBtnGo = new GameObject("DismissBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            disBtnGo.transform.SetParent(remoteBannerRoot.transform, false);
            var dRt = disBtnGo.GetComponent<RectTransform>();
            dRt.anchorMin = new Vector2(1f, 0.5f);
            dRt.anchorMax = new Vector2(1f, 0.5f);
            dRt.pivot = new Vector2(1f, 0.5f);
            dRt.sizeDelta = new Vector2(68f, 34f);
            dRt.anchoredPosition = new Vector2(-8f, 0f);
            disBtnGo.GetComponent<Image>().color = DarkBtnDefer;
            remoteDismissBtn = disBtnGo.GetComponent<Button>();
            remoteDismissBtn.onClick.AddListener(OnRemoteDismissClicked);
            var disLbl = MakeTmp(disBtnGo.transform, "Label", "LATER", 11f, FontStyles.Bold, TextAlignmentOptions.Center, 34f);
            disLbl.color = DarkSiteText;
            disLbl.rectTransform.anchorMin = Vector2.zero;
            disLbl.rectTransform.anchorMax = Vector2.one;
            disLbl.rectTransform.offsetMin = Vector2.zero;
            disLbl.rectTransform.offsetMax = Vector2.zero;

            remoteBannerRoot.SetActive(false);
        }

        static TextMeshProUGUI MakeTmp(Transform parent, string name, string text, float size, FontStyles style, TextAlignmentOptions align, float prefHeight)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<TextMeshProUGUI>();
            t.text = text;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = Color.white;
            t.alignment = align;
            t.raycastTarget = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            go.GetComponent<LayoutElement>().preferredHeight = prefHeight;
            return t;
        }

        void Update()
        {
            if (isPreviewMode) return;
            if (Time.unscaledTime < nextPollTime) return;
            nextPollTime = Time.unscaledTime + 0.35f;

            var ctrl = MainGameController.Instance;
            var col = ctrl != null ? ctrl.Colony : null;
            bool inGame = MainGameController.IsActive && col != null && !col.ContractCancelled && !MainMenuUI.IsOpen && !GameOverUI.AnyVisible;

            if (inGame) RunPendingSiteAction(col);

            if (!inGame)
            {
                if (IsOpen) CloseModal(releaseClock: true);
                if (remoteBannerRoot != null && remoteBannerRoot.activeSelf) remoteBannerRoot.SetActive(false);
                return;
            }

            // Refresh cross-site crisis alert banner (visible wherever the player is, never auto-switches)
            RefreshRemoteCrisisBanner(col);

            // Wait politely for higher-priority full-screen modals (Upgrade screen, Planet Map, Starship Interior, Research Picker, Pause, Briefing)
            // HGW-408: Prologue decision cards open over the Globe.
            bool overGlobe = MainGamePrologueGlobe.GlobeOpen;
            bool blockedByOtherModal =
                MainGameHUD.UpgradeScreenOpen
                || (MainGamePlanetMapUI.IsShowing && !overGlobe)
                || MainGameStarshipInteriorUI.IsOpen
                || MainGameShipView3D.IsOpen
                || MainGameResearchPickerUI.IsOpen
                || PauseMenuUI.IsOpen
                || (!IsOpen && GameDevTV.RTS.Player.PlayerInput.PlacementGhostActive)
                || (MainGameHUD.Instance != null && (overGlobe ? MainGameHUD.Instance.BriefingPanelBlocking : MainGameHUD.Instance.BriefingBlocksClicks && !IsOpen));

            // Camp trouble cards also appear over the 3D Mars Globe, including during fast-forward.
            bool campTroubleGlobe = MainGamePlanetMapUI.IsShowing && col.TerraformChapterActive
                && !MainGameHUD.UpgradeScreenOpen
                && !MainGameStarshipInteriorUI.IsOpen
                && !MainGameShipView3D.IsOpen
                && !MainGameResearchPickerUI.IsOpen
                && !PauseMenuUI.IsOpen
                && !(MainGameHUD.Instance != null && MainGameHUD.Instance.BriefingPanelBlocking);
            if (campTroubleGlobe)
            {
                UpdateCampTroubleCardOnGlobe(col);
                return;
            }

            // HGW-407 pass 2: Colonists on the Way steps aside while the player is inside the Starship.
            if (IsOpen && !routingWindowOpen && currentEntry != null && currentEntry.Kind == MainGameEventCardKind.ColonistsOnTheWay
                && (MainGameStarshipInteriorUI.IsOpen || MainGameShipView3D.IsOpen))
                CloseModal(releaseClock: true);
            if (blockedByOtherModal) return;

            if (IsOpen && currentEntry == null) CloseModal(releaseClock: true);
            if (!IsOpen && currentEntry != null) currentEntry = null;

            // Combined power situation: an older queued "SHIP BATTERY IS DRAINING" card shows as the same window.

            if (IsOpen && routingWindowOpen && currentEntry != null)
            {
                // Player-opened Best Power Routing situation window: stays until the player closes it.
                return;
            }
            if (!IsOpen && routingWindowOpen)
            {
                if (routingWindowAuto) MainGamePowerAdvisorUI.NotePowerSituationClosed();
                if (routingWindowQueued) col_CompleteQueued();
                routingWindowQueued = false;
                routingWindowAuto = false;
                routingWindowOpen = false;
            }

            if (IsOpen && currentEntry != null)
            {
                // Keep live status bar fresh if open. A window whose problem got fixed closes on its own.
                var still = col.TryPopNextActiveDecisionWindow();
                if (still == null)
                {
                    CloseModal(releaseClock: true);
                    return;
                }
                if (still != currentEntry)
                {
                    PresentWindow(col, still);
                    return;
                }
                RefreshOpenWindow(col, currentEntry);
                return;
            }

            var next = col.TryPopNextActiveDecisionWindow();
            if (next != null)
                PresentWindow(col, next);
        }

        bool campTroubleLayout;
        float campTroublePrevBodyHeight;
        bool campTroublePrevTitleAutoSize;
        float campTroublePrevTitleMin, campTroublePrevTitleMax, campTroublePrevTitleSize;

        public static bool CampTroubleCardOpen =>
            IsOpen && !Instance.routingWindowOpen && Instance.currentEntry != null
            && Instance.currentEntry.Kind == MainGameEventCardKind.CampTrouble;

        void RestoreCampTroubleLayout()
        {
            if (!campTroubleLayout) return;
            campTroubleLayout = false;
            var bodyLayout = bodyText.GetComponent<LayoutElement>();
            if (bodyLayout != null) bodyLayout.preferredHeight = campTroublePrevBodyHeight;
            titleText.enableAutoSizing = campTroublePrevTitleAutoSize;
            titleText.fontSizeMin = campTroublePrevTitleMin;
            titleText.fontSizeMax = campTroublePrevTitleMax;
            titleText.fontSize = campTroublePrevTitleSize;
        }

        void UpdateCampTroubleCardOnGlobe(MainGameColony col)
        {
            if (!IsOpen && currentEntry != null) currentEntry = null;
            bool showingTrouble = IsOpen && currentEntry != null && currentEntry.Kind == MainGameEventCardKind.CampTrouble;

            if (!col.HasDueCampTroubleCard)
            {
                if (showingTrouble)
                {
                    if (col.OpenDecisionWindow == currentEntry) col.PrepareCampTroubleCard(preemptOther: false);
                    CloseModal(releaseClock: true);
                }
                return;
            }

            // Let a player-opened power situation window finish first; trouble time is held meanwhile.
            if (IsOpen && routingWindowOpen) return;

            MainGamePlanetMapUI.Instance?.PauseGeoscapeForCampTroubleCard();
            var card = col.PrepareCampTroubleCard(preemptOther: true);
            if (card == null) return;
            if (!IsOpen || currentEntry != card) PresentWindow(col, card);
            else RefreshOpenWindow(col, card);
        }

        void BuildCampTroubleContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            var p = col != null ? col.CampTroubleForCard(entry) : null;
            string camp = col != null ? col.SiteDisplayName(entry.siteIndex) : entry.siteName;
            string title = p != null ? MainGameColony.SiteAgeProblemTitle(p.problemId) : "Camp Trouble";
            bool dust = title.IndexOf("Dust", StringComparison.OrdinalIgnoreCase) >= 0;
            artImage.texture = LoadArt(dust ? "event_art_dust_storm" : "event_art_colonists");
            kickerText.text = p != null && (MainGameRealisticPlanetData.Enabled ? col != null && col.SiteTroubleIsCritical(p) : p.remainingDays <= MainGameColony.SiteTroubleCriticalDays)
                ? "CAMP TROUBLE  ·  DEADLINE NEAR"
                : "CAMP TROUBLE  ·  SIDE MISSION";
            titleText.text = MainGameUiText.SanitizeForTmp(title.ToUpperInvariant());
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);

            int days = col != null && p != null ? col.SiteTroubleDaysLeft(p) : 0;
            string left = MainGameAgeEventData.Span(days);
            bodyText.text = MainGameUiText.SanitizeForTmp(p != null
                ? $"Commander, {camp} has trouble: {title}. {col.SiteAgeProblemDetail(p)}\n"
                  + $"Fix: {col.SiteAgeProblemFix(p)}\n"
                  + $"<b>{left} left.</b> If it is not fixed by then, {MainGameColony.SiteTroubleMissCostText(p.age)}."
                : "This camp trouble is no longer active.");
            string blocker = col != null ? col.CampTroubleResolveBlocker(entry) : "No active colony.";
            statusText.text = MainGameUiText.SanitizeForTmp(blocker != null
                ? $"Cannot resolve: {blocker}"
                : (col != null && col.SideMissionHelpsLine("camp_trouble").Length > 0
                    ? $"Helps {col.SideMissionHelps("camp_trouble")}  ·  {left} left  ·  Cost: none"
                    : $"{left} left  ·  Cost: none"));

            choices.Add(new ChoiceSpec
            {
                Label = "RESOLVE CAMP TROUBLE",
                Caption = blocker ?? (col != null && entry.siteIndex != col.ActiveCampIndex
                    ? $"Order the crew at {camp} to carry out the same fix as Resolve On Site. No cost."
                    : $"Carry out the same fix as Resolve On Site at {camp}. No cost."),
                Interactable = blocker == null,
                IsPrimary = true,
                OnClick = () =>
                {
                    if (col == null) return;
                    if (!col.ResolveCampTroubleCard(entry, out string msg))
                    {
                        RefreshOpenWindow(col, entry);
                        MainGameHUD.Instance?.PrependNote(msg);
                        return;
                    }
                    MainGameHUD.Instance?.PrependNote(msg);
                    CloseModal(releaseClock: true);
                    MainGameHUD.Instance?.Refresh(col);
                    MainGameSiteAgeProblemUI.Instance?.Refresh();
                }
            });

            float remind = MainGameColony.NextCampTroubleReminderDays(p);
            choices.Add(new ChoiceSpec
            {
                Label = "NOT NOW",
                Caption = remind > 0f
                    ? $"The deadline keeps counting. This card returns with {Mathf.CeilToInt(remind)} days left."
                    : $"The deadline keeps counting. Fix it on site at {camp}, or {MainGameColony.SiteTroubleMissCostText(p != null ? p.age : 0)}.",
                Interactable = true,
                IsDeferWarning = true,
                OnClick = () =>
                {
                    if (col != null) col.DeferCampTroubleCard(entry);
                    CloseModal(releaseClock: true);
                }
            });
        }

        void RefreshRemoteCrisisBanner(MainGameColony col)
        {
            if (remoteBannerRoot == null) return;
            bool hide = IsOpen || MainGamePlanetMapUI.IsShowing || PauseMenuUI.IsOpen || MainGameHUD.UpgradeScreenOpen;
            if (hide || !col.TryGetMostUrgentRemoteCrisis(out var crisis))
            {
                if (remoteBannerRoot.activeSelf) remoteBannerRoot.SetActive(false);
                shownRemoteCrisis = null;
                return;
            }
            shownRemoteCrisis = crisis;
            string site = string.IsNullOrEmpty(crisis.siteName) ? col.SiteDisplayName(crisis.siteIndex) : crisis.siteName;
            string title = crisis.Kind switch
            {
                MainGameEventCardKind.Hunger => $"CRISIS AT {site.ToUpperInvariant()} — {HungerHeadline(col, crisis)}",
                MainGameEventCardKind.Sickness => $"MEDICAL ALERT AT {site.ToUpperInvariant()} — SICKNESS SPREADING",
                MainGameEventCardKind.DustStorm => $"STORM ALERT AT {site.ToUpperInvariant()} — DUST STORM APPROACHING",
                MainGameEventCardKind.Breakdown => $"BREAKDOWN AT {site.ToUpperInvariant()} — {col.BreakdownBuildingName(crisis).ToUpperInvariant()} OFFLINE",
                MainGameEventCardKind.OutpostRaid => $"[{site.ToUpperInvariant()}] RIVAL SABOTAGE ATTEMPT",
                MainGameEventCardKind.OutpostUnrest => $"[{site.ToUpperInvariant()}] LABOR UNREST",
                MainGameEventCardKind.OutpostHazard => $"[{site.ToUpperInvariant()}] LIFE-SUPPORT EQUIPMENT EMERGENCY",
                MainGameEventCardKind.MartianRebellion => $"[{site.ToUpperInvariant()}] MARTIAN AUTONOMY REBELLION",
                MainGameEventCardKind.StoryTurningPoint => "MARTIAN CHRONICLE",
                MainGameEventCardKind.NarrativeMission => "COLONY MISSION",
                _ => $"ALERT AT {site.ToUpperInvariant()}"
            };
            string timeTxt = crisis.hasDeadline
                ? $"Deadline running in real time: {MainGameColony.FormatEventCountdown(crisis.deadlineHoursLeft)} remaining"
                : "Requires your decision at that site";
            remoteAccentImg.color = AccentForKind(crisis.Kind);
            remoteTitleText.color = AccentForKind(crisis.Kind);
            remoteTitleText.text = MainGameUiText.SanitizeForTmp(title);
            remoteSubText.text = MainGameUiText.SanitizeForTmp(timeTxt);
            remoteGoLabel.text = MainGameUiText.SanitizeForTmp("JUMP TO " + site.ToUpperInvariant());
            if (!remoteBannerRoot.activeSelf) remoteBannerRoot.SetActive(true);
        }

        void OnRemoteGoClicked()
        {
            if (shownRemoteCrisis == null) return;
            int target = shownRemoteCrisis.siteIndex;
            if (isPreviewMode)
            {
                remoteBannerRoot.SetActive(false);
                return;
            }
            var ctrl = MainGameController.Instance;
            string why = "";
            if (ctrl != null && ctrl.SwitchToCamp(target, out why))
            {
                remoteBannerRoot.SetActive(false);
                shownRemoteCrisis = null;
            }
            else ReportFailure("Jump to camp", string.IsNullOrEmpty(why) ? "Can't switch to that camp right now." : why);
        }

        void OnRemoteDismissClicked()
        {
            var col = MainGameController.Instance?.Colony;
            if (col != null && shownRemoteCrisis != null && !isPreviewMode)
                col.DismissRemoteCrisisAlert(shownRemoteCrisis);
            shownRemoteCrisis = null;
            if (remoteBannerRoot != null) remoteBannerRoot.SetActive(false);
        }

        void PresentWindow(MainGameColony col, MainGameDecisionWindowEntry entry)
        {
            currentEntry = entry;
            if (!routingWindowOpen && !isPreviewMode && entry.Kind == MainGameEventCardKind.PowerWarning)
            {
                routingWindowOpen = true;
                routingWindowAuto = true;
                routingWindowQueued = true;
                routingWindowFocus = -1;
                routingWindowNote = "";
                MainGamePowerAdvisorUI.NotePowerSituationShown();
            }
            modalRoot.SetActive(true);
            RefreshOpenWindow(col, entry);
            if (holdThisCard && !routingWindowOpen && col != null && col.OpenDecisionWindow == entry)
            {
                holdThisCard = false;
                HeldCardCount++;
                col.HoldOpenDecisionWindow(10f);
                CloseModal(releaseClock: true);
                return;
            }
            if (MainGamePrologueGlobe.GlobeOpen) MainGamePlanetMapUI.Instance.PauseGeoscapeScan();
            if (entry.Kind == MainGameEventCardKind.CampTrouble)
                MainGamePlanetMapUI.Instance?.PauseGeoscapeForCampTroubleCard();
            HoldClock();
        }

        void CloseModal(bool releaseClock)
        {
            RestoreCampTroubleLayout();
            if (modalRoot != null) modalRoot.SetActive(false);
            currentEntry = null;
            if (routingWindowOpen && routingWindowAuto) MainGamePowerAdvisorUI.NotePowerSituationClosed();
            if (routingWindowOpen && routingWindowQueued) col_CompleteQueued();
            routingWindowQueued = false;
            routingWindowAuto = false;
            routingWindowOpen = false;
            if (releaseClock) ReleaseClockHold();
        }

        void HoldClock()
        {
            if (heldClock || isPreviewMode) return;
            var clock = MainGameTimeLapse.Instance;
            if (clock != null)
            {
                clock.HoldForBriefing(true);
                heldClock = true;
            }
        }

        void ReleaseClockHold()
        {
            if (!heldClock) return;
            heldClock = false;
            MainGameTimeLapse.Instance?.HoldForBriefing(false);
            if (MainGamePrologueGlobe.GlobeOpen) MainGameTimeLapse.Instance?.StopGlobeRun();
        }

        void OnChoiceClicked(int idx)
        {
            if (idx < 0 || idx >= choiceActions.Length) return;
            var act = choiceActions[idx];
            if (isPreviewMode)
            {
                CloseModal(releaseClock: false);
                isPreviewMode = false;
                return;
            }
            if (act == null) { NoteNoOp("choice " + idx, "no action"); return; }
            act.Invoke();
        }

        static Color AccentForKind(MainGameEventCardKind kind) => kind switch
        {
            MainGameEventCardKind.Hunger => AccentHunger,
            MainGameEventCardKind.Sickness => AccentSickness,
            MainGameEventCardKind.DustStorm => AccentDustStorm,
            MainGameEventCardKind.ColonistsOnTheWay => AccentDispatch,
            MainGameEventCardKind.ImmigrationShuttle => AccentDispatch,
            MainGameEventCardKind.ScientificDiscovery => AccentDiscovery,
            MainGameEventCardKind.RoundEvent => AccentDustStorm,
            MainGameEventCardKind.RivalContest => AccentHunger,
            MainGameEventCardKind.ColonistPetition => AccentDiscovery,
            MainGameEventCardKind.OutpostRaid => AccentHunger,
            MainGameEventCardKind.OutpostUnrest => AccentSickness,
            MainGameEventCardKind.OutpostHazard => AccentDustStorm,
            MainGameEventCardKind.RivalIntroduction => AccentHunger,
            MainGameEventCardKind.MartianRebellion => AccentSickness,
            MainGameEventCardKind.StoryTurningPoint => AccentDiscovery,
            MainGameEventCardKind.NarrativeMission => AccentDiscovery,
            _ => AccentHunger
        };

        void RefreshOpenWindow(MainGameColony col, MainGameDecisionWindowEntry entry)
        {
            var style = entry.Style;
            Color accent = AccentForKind(entry.Kind);
            string siteName = (string.IsNullOrEmpty(entry.siteName) ? (col != null ? col.SiteDisplayName(entry.siteIndex) : "Landing Basin") : entry.siteName).ToUpperInvariant();
            bool remoteSite = col != null && entry.siteIndex != col.ActiveCampIndex;
            if (goSiteRoot != null)
            {
                goSiteRoot.SetActive(remoteSite);
                if (remoteSite && goSiteLabel != null) goSiteLabel.text = MainGameUiText.SanitizeForTmp("JUMP TO CAMP: " + siteName);
            }
            if (remoteSite) siteName += "  ·  ANOTHER CAMP";

            ApplyTheme(style, accent);

            var choices = new List<ChoiceSpec>(3);
            remoteCard = remoteSite;
            holdThisCard = false;

            if (routingWindowOpen && !isPreviewMode)
            {
                RestoreCampTroubleLayout();
                BuildBestPowerRoutingContent(col, choices);
                HiddenChoices = "";
                EnsurePrimary(choices);
                ApplyChoices(style, accent, choices);
                return;
            }

            bool troubleLayout = entry.Kind == MainGameEventCardKind.CampTrouble;
            var bodyLayout = bodyText.GetComponent<LayoutElement>();
            if (troubleLayout && !campTroubleLayout)
            {
                if (bodyLayout != null) campTroublePrevBodyHeight = bodyLayout.preferredHeight;
                campTroublePrevTitleAutoSize = titleText.enableAutoSizing;
                campTroublePrevTitleMin = titleText.fontSizeMin;
                campTroublePrevTitleMax = titleText.fontSizeMax;
                campTroublePrevTitleSize = titleText.fontSize;
                if (bodyLayout != null) bodyLayout.preferredHeight = 132f;
                titleText.enableAutoSizing = true;
                titleText.fontSizeMin = 15f;
                titleText.fontSizeMax = campTroublePrevTitleAutoSize ? campTroublePrevTitleMax : campTroublePrevTitleSize;
                campTroubleLayout = true;
            }
            else if (!troubleLayout) RestoreCampTroubleLayout();

            switch (entry.Kind)
            {
                case MainGameEventCardKind.Hunger:
                    BuildHungerContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.Sickness:
                    BuildSicknessContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.DustStorm:
                    BuildDustStormContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.ColonistsOnTheWay:
                    BuildColonistsContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.ScientificDiscovery:
                    BuildDiscoveryContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.Breakdown:
                    BuildBreakdownContent(col, entry, siteName, choices);
                    break;
                // HGW-313 early-warning situation cards
                case MainGameEventCardKind.PowerWarning:
                    BuildPowerWarningContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.OxygenWarning:
                    BuildOxygenWarningContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.WaterWarning:
                    BuildWaterWarningContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.HydroponicsWarning:
                    BuildHydroponicsWarningContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.WaterReserveSurvey:
                    BuildWaterReserveSurveyContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.ImmigrationShuttle:
                    BuildImmigrationShuttleContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.RoundEvent:
                    BuildRoundEventContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.RivalContest:
                    BuildRivalContestContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.ColonistPetition:
                    BuildColonistPetitionContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.OutpostRaid:
                case MainGameEventCardKind.OutpostUnrest:
                case MainGameEventCardKind.OutpostHazard:
                    BuildOutpostCrisisContent(col, entry, siteName, choices);
                    break;
                // HGW-337
                case MainGameEventCardKind.RivalIntroduction:
                    BuildRivalIntroductionContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.MartianRebellion:
                    BuildMartianRebellionContent(col, entry, siteName, choices);
                    break;
                // HGW-344: branching multi-era storyline turning points & follow-ups
                case MainGameEventCardKind.StoryTurningPoint:
                    BuildStoryTurningPointContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.NarrativeMission:
                    BuildNarrativeMissionContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.CampTrouble:
                    BuildCampTroubleContent(col, entry, siteName, choices);
                    break;
                // HGW-357: radiation burial complaint
                case MainGameEventCardKind.CosmicRadiationExposure:
                    BuildCosmicRadiationExposureContent(col, entry, siteName, choices);
                    break;
                case MainGameEventCardKind.RegolithBurialComplaint:
                    BuildRegolithBurialComplaintContent(col, entry, siteName, choices);
                    break;
            }

            SanitizeChoices(col, entry, choices);
            if (holdThisCard)
            {
                if (col != null && col.OpenDecisionWindow == entry && heldClock)
                {
                    holdThisCard = false;
                    HeldCardCount++;
                    col.HoldOpenDecisionWindow(10f);
                    CloseModal(releaseClock: true);
                }
                return;
            }
            ApplyChoices(style, accent, choices);
        }

        void ApplyTheme(MainGameEventWindowStyle style, Color accent)
        {
            bool light = style == MainGameEventWindowStyle.LightDispatch;
            bool disc = style == MainGameEventWindowStyle.CelebratoryDiscovery;

            cardBorderImg.color = light ? LightCardBorder : (disc ? DiscCardBorder : DarkCardBorder);
            cardBgImg.color = light ? LightCardBg : (disc ? DiscCardBg : DarkCardBg);
            topAccentImg.color = accent;
            dividerImg.color = light ? LightDivider : DarkDivider;
            statusBgImg.color = light ? LightStatusBg : (disc ? DiscStatusBg : DarkStatusBg);
            statusAccentImg.color = accent;

            kickerText.color = disc ? DiscoveryKickerGold : accent;
            titleText.color = light ? LightTitleText : Color.white;
            siteText.color = light ? LightSiteText : (disc ? new Color(0.58f, 0.78f, 0.94f, 1f) : DarkSiteText);
            bodyText.color = light ? LightBodyText : DarkBodyText;
            statusText.color = light ? LightTitleText : Color.white;
        }

        static string HungerHeadline(MainGameColony col, MainGameDecisionWindowEntry e)
        {
            if (!col.TerraformChapterActive) return "PEOPLE ARE HUNGRY";
            col.DecisionSiteHunger(e, out float days, out int hungry);
            if (hungry > 0) return "PEOPLE ARE HUNGRY";
            return days >= 0f && days < 1f ? "FOOD IS ALMOST GONE" : "FOOD IS RUNNING OUT";
        }

        void BuildHungerContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            artImage.texture = LoadArt("event_art_hunger");
            kickerText.text = "FOOD SHORTAGE";
            titleText.text = "PEOPLE ARE HUNGRY";
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);
            bodyText.text = MainGameUiText.SanitizeForTmp(
                "Commander, the mess hall trays are running thin. Colonists have been working full shifts on half rations, and word is spreading that we won't make it to the next harvest.\n\n"
                + "The crew is asking what you plan to do before hunger hits morale.");

            string countdown = MainGameColony.FormatEventCountdown(entry.deadlineHoursLeft);
            int rations = 14, target = 48;
            if (col != null) col.DecisionSiteFood(entry, out rations, out target);
            statusText.text = MainGameUiText.SanitizeForTmp($"Food runs dry in {countdown}  ·  Current stock: {rations} / {target} Meals");
            if (!isPreviewMode && col != null && col.TerraformChapterActive)
            {
                col.DecisionSiteHunger(entry, out float net, out int hungry);
                titleText.text = HungerHeadline(col, entry);
                string left = net < 0f ? "Growing now covers what the crew eats"
                    : net < 1f ? "Less than a day of food left" : $"Food runs out in about {net:0.#} days";
                bodyText.text = MainGameUiText.SanitizeForTmp(hungry > 0
                    ? $"Commander, {hungry} colonist{(hungry == 1 ? " has" : "s have")} gone without a meal. What we grow is not keeping up with what the crew eats.\n\nAdd food production now, before hunger breaks the crew's morale."
                    : $"Commander, {left.ToLowerInvariant()}, even counting what we grow. Nobody has gone hungry yet.\n\nAdd food production now, before the crew starts missing meals.");
                statusText.text = MainGameUiText.SanitizeForTmp($"{left}  ·  Current stock: {rations} / {target} Meals");
            }

            bool canGreenhouse = isPreviewMode || (col != null && col.CanStartBuildingCardFromEvent(MainGameBuildingId.Greenhouse, "Greenhouse", out _));
            string ghReason = "";
            if (!isPreviewMode && col != null && !canGreenhouse)
                col.CanStartBuildingCardFromEvent(MainGameBuildingId.Greenhouse, "Greenhouse", out ghReason);

            choices.Add(new ChoiceSpec
            {
                Label = "BUILD SOLAR GREENHOUSE",
                Caption = canGreenhouse ? "Selects the Solar Greenhouse card from your hand (requires Materials & power)." : ghReason,
                Interactable = canGreenhouse,
                IsPrimary = true,
                OnClick = () => ExecuteCardChoice(col, "Greenhouse", "Solar Greenhouse"), BuildId = MainGameBuildingId.Greenhouse, BuildName = "Solar Greenhouse"
            });

            bool hasStarship = isPreviewMode || entry.siteIndex == 0;
            if (hasStarship)
            {
                var rack = ShipFitChoice(col, "FIT HYDROPONICS RACK IN SHIP", "Opens Starship interior to install a Hydroponics Rack for steady meals.", false, false);
                if (!isPreviewMode && col != null && !remoteCard && !col.ShipJobActive
                    && col.HydroRackStateOf(0) != MainGameHydroRackState.ReadyToFit && col.HydroRackStateOf(1) != MainGameHydroRackState.ReadyToFit
                    && (col.CanUpgradeHydroRack(0) || col.CanUpgradeHydroRack(1)))
                    rack = new ChoiceSpec { Label = "UPGRADE HYDROPONICS RACK IN SHIP", Caption = "Opens the Starship interior to upgrade a fitted Hydroponics Rack for more meals.", Interactable = true, OnClick = () => OpenStarshipForEvent(col) };
                choices.Add(rack);
            }
            else if (col != null && col.TerraformChapterActive)
                choices.Add(new ChoiceSpec
                {
                    Label = "SEND SUPPLIES FROM THE GLOBE",
                    Caption = "Opens the Globe so you can send supplies to this outpost.",
                    Interactable = true,
                    OnClick = () => { int site = entry.siteIndex; CloseForStep(col); MainGamePlanetMapUI.OpenAt(site); }
                });

            choices.Add(new ChoiceSpec
            {
                Label = "I WON'T ADDRESS THIS RIGHT NOW",
                Caption = "Rations stay low. Colony morale will drop and starvation risk rises.",
                Interactable = true,
                IsDeferWarning = true,
                OnClick = () =>
                {
                    col?.CompleteOpenDecisionWindow(deferred: true);
                    CloseModal(releaseClock: true);
                }
            });
        }

        void BuildSicknessContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            artImage.texture = LoadArt("event_art_sickness");
            bool radiationDriven = !isPreviewMode && col != null && entry != null && entry.siteIndex == col.ActiveCampIndex && col.IsRadiationDrivenSickness();
            kickerText.text = "MEDICAL ALERT";
            titleText.text = radiationDriven ? "RADIATION SICKNESS — BURY SHELTERS UNDER REGOLITH" : "SICKNESS SPREADING";
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);

            int sick = 0, total = 12;
            if (col != null) col.DecisionSiteCrew(entry, out sick, out total);
            if (isPreviewMode) { sick = 3; total = 18; }
            string sickPhrase = sick == 1 ? "one colonist reported" : sick > 1 ? $"{sick} colonists reported" : "colonists are reporting";
            bodyText.text = MainGameUiText.SanitizeForTmp(radiationDriven
                ? $"Commander, {sickPhrase} to the medbay with cosmic-ray radiation sickness. Your Waste Recyclers are keeping up — this is coming from unburied shelters.\n\n"
                  + "Select your Starship and Habitat Domes to order Regolith Burial so cosmic rays stop making crew sick."
                : $"Commander, {sickPhrase} to the medbay with dust-lung and waste contamination symptoms. Our scrubbers are falling behind.\n\n"
                  + "If we don't clear the waste backlog and repair offline facilities, more shifts will go down.");

            string countdown = MainGameColony.FormatEventCountdown(entry.deadlineHoursLeft);
            statusText.text = MainGameUiText.SanitizeForTmp($"Illness spreads in {countdown}  ·  Sick crew: {sick} of {total}");

            bool canRecycler = isPreviewMode || (col != null && col.CanStartBuildingCardFromEvent(MainGameBuildingId.WasteRecycler, "Waste Recycler", out _));
            string recReason = "";
            if (!isPreviewMode && col != null && !canRecycler)
                col.CanStartBuildingCardFromEvent(MainGameBuildingId.WasteRecycler, "Waste Recycler", out recReason);

            // Outbreak Protocol (Brian 2026-12-20, approved): actively treat this camp's sick crew.
            int outbreakSite = entry != null ? entry.siteIndex : -1;
            string outbreakWhy = isPreviewMode || col == null ? "" : col.WhyCannotStartOutbreakProtocol(outbreakSite);
            bool canOutbreak = isPreviewMode || (col != null && outbreakWhy.Length == 0);
            choices.Add(new ChoiceSpec
            {
                Label = "OUTBREAK PROTOCOL",
                Caption = canOutbreak
                    ? "Treats the sick crew now: they recover over 24 colony hours of continuous real time instead of a week."
                    : outbreakWhy,
                Interactable = canOutbreak,
                QuietHide = outbreakWhy.StartsWith("No sick"),
                IsPrimary = true,
                OnClick = () =>
                {
                    if (col != null && currentEntry != null)
                    {
                        if (!col.TryStartOutbreakProtocol(currentEntry.siteIndex, out string msg))
                        {
                            ReportFailure("Outbreak Protocol", msg);
                            RefreshOpenWindow(col, currentEntry);
                            return;
                        }
                        if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
                    }
                    CloseModal(releaseClock: true);
                }
            });

            // HGW-407 pass 5: only offer a recycler when this camp needs one.
            bool recyclerWanted = isPreviewMode || col == null || entry == null || entry.siteIndex != col.ActiveCampIndex || col.NeedsAnotherWasteRecycler();
            if (recyclerWanted) choices.Add(new ChoiceSpec
            {
                Label = !isPreviewMode && col != null && entry != null && entry.siteIndex == col.ActiveCampIndex && col.IsBuiltOrBuilding(MainGameBuildingId.WasteRecycler)
                    ? "BUILD ANOTHER WASTE RECYCLER" : "BUILD WASTE RECYCLER",
                Caption = canRecycler ? "Selects the Waste Recycler card from your hand to clear waste buildup." : recReason,
                Interactable = canRecycler,
                IsPrimary = false,
                OnClick = () => ExecuteCardChoice(col, "Waste Recycler", "Waste Recycler"), BuildId = MainGameBuildingId.WasteRecycler, BuildName = "Waste Recycler"
            });

            int repairCount = 0;
            bool hasRepairs = isPreviewMode || (col != null && col.DecisionSitePendingRepairs(entry, out repairCount));
            choices.Add(new ChoiceSpec
            {
                Label = "APPROVE FACILITY REPAIRS",
                Caption = hasRepairs
                    ? (isPreviewMode ? "Opens repair sign-off for broken life-support and habitat buildings." : $"Approves repair sign-off for {repairCount} offline building{(repairCount == 1 ? "" : "s")} so crew head out.")
                    : "No offline facilities are waiting for repair sign-off right now.",
                Interactable = hasRepairs,
                QuietHide = true,
                OnClick = () =>
                {
                    if (col != null)
                    {
                        col.ApproveWaitingRepairsForDecision(currentEntry, out string msg);
                        if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
                        col.CompleteOpenDecisionWindow(deferred: false);
                    }
                    CloseModal(releaseClock: true);
                }
            });

            choices.Add(new ChoiceSpec
            {
                Label = "LEAVE IT FOR NOW",
                Caption = "Sickness will worsen and reduce available work crew across the colony.",
                Interactable = true,
                IsDeferWarning = true,
                OnClick = () =>
                {
                    col?.CompleteOpenDecisionWindow(deferred: true);
                    CloseModal(releaseClock: true);
                }
            });
        }

        // ── HGW-313 (Brian 2026-12-23): early-warning situation cards ─────────────────────────
        // Pause the clock well before battery drain, oxygen or water run out, and offer logical fixes.
        // Research locks are never touched: every build choice goes through CanStartBuildingCardFromEvent.
        ChoiceSpec EarlyBuildChoice(MainGameColony col, MainGameBuildingId id, string search, string display, string label, string caption, bool primary)
        {
            bool can = isPreviewMode || (col != null && col.CanStartBuildingCardFromEvent(id, search, out _));
            string why = "";
            if (!isPreviewMode && col != null && !can)
                col.CanStartBuildingCardFromEvent(id, search, out why);
            return new ChoiceSpec
            {
                Label = label,
                Caption = can ? caption : why,
                Interactable = can,
                IsPrimary = primary,
                BuildId = id,
                BuildName = display,
                OnClick = () => ExecuteCardChoice(col, search, display)
            };
        }

        ChoiceSpec EarlyDeferChoice(MainGameColony col, string label, string caption) => new ChoiceSpec
        {
            Label = label,
            Caption = caption,
            Interactable = true,
            IsDeferWarning = true,
            OnClick = () =>
            {
                col?.CompleteOpenDecisionWindow(deferred: true);
                CloseModal(releaseClock: true);
            }
        };

        void BuildPowerWarningContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            artImage.texture = LoadArt("event_art_dust_storm");
            kickerText.text = "EARLY WARNING";
            titleText.text = "SHIP BATTERY IS DRAINING";
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);
            string why = "The ship battery is carrying the colony load.";
            if (!isPreviewMode && col != null) col.EarlyPowerWarningActive(out why);
            if (string.IsNullOrEmpty(why)) why = "The ship battery is carrying the colony load.";
            bool labDark = !isPreviewMode && col != null && col.UnpoweredScienceLabTile() >= 0;
            if (labDark) titleText.text = "POWER IS RUNNING SHORT";
            bodyText.text = MainGameUiText.SanitizeForTmp(
                "Commander, " + why + "\n\n"
                + "If nothing changes the battery will run dry and everything on the ship grid goes dark. "
                + "Now is the time to add storm-proof generation or cable an idle generator to the grid that needs it. "
                + "The cord crew lays any new cable in continuous real time.");
            int pct = isPreviewMode || col == null ? 58 : col.ShipBatteryPercent;
            double h = isPreviewMode || col == null ? 40 : col.ShipBatteryHoursLeft();
            statusText.text = MainGameUiText.SanitizeForTmp($"Ship battery {pct}%"
                + (h >= 0 ? $"  ·  About {MainGameColony.FormatEventCountdown((float)h)} left at the current draw" : "")
                + (labDark ? "  ·  Science Lab unpowered" : ""));

            AddBestPowerRouteChoice(col, choices);
            choices.Add(EarlyBuildChoice(col, MainGameBuildingId.WindTurbine, "Windmill", "Windmill", "BUILD WINDMILL GENERATOR",
                "Selects the Windmill card from hand (storm-proof power). Cable it to the grid that needs it.", true));
            choices.Add(EarlyBuildChoice(col, MainGameBuildingId.Kilopower, "Kilopower", "Kilopower Unit", "DEPLOY KILOPOWER UNIT",
                "Selects your Kilopower Unit card from ship cargo (storm-proof power).", false));
            choices.Add(EarlyBuildChoice(col, MainGameBuildingId.Solar, "Solar Array", "Solar Array", "BUILD SOLAR ARRAY",
                "Selects the Solar Array card from hand (no power during dust storms).", false));
            choices.Add(EarlyDeferChoice(col, "KEEP WATCHING FOR NOW", "Closes this warning; it returns later if the battery keeps draining."));
        }

        /// <summary>
        /// HGW-314 (Brian 2026-12-23: "The best power routing was supposed to be part of the situation cards."):
        /// "APPLY BEST POWER ROUTE" choice on power / battery-drain situation cards when Best Power Routing has a fix.
        /// It calls ApplyBestPowerRoute, which sends the cord crew to lay the missing cable (never links silently).
        /// </summary>
        void AddBestPowerRouteChoice(MainGameColony col, List<ChoiceSpec> choices)
        {
            bool has = isPreviewMode || (col != null && !remoteCard && col.HasBestPowerRouteFix());
            if (!has) return;
            var gen = MainGameBuildingId.None;
            if (!isPreviewMode && !RouteChoiceUsable(col, -1, out gen, out _)) return;
            string label = !isPreviewMode && col != null ? col.BestPowerRouteButtonLabel() : "Apply Best Power Route";
            if (string.IsNullOrEmpty(label)) label = "Apply Best Power Route";
            choices.Add(new ChoiceSpec
            {
                Label = label.ToUpperInvariant(),
                Caption = gen != MainGameBuildingId.None
                    ? $"Picks up a {MainGameColony.GeneratorName(gen)} card so you can place it near the grid that is short."
                    : "Sends the cord crew to cable idle generators, unpowered buildings and split grids to the grid that needs them.",
                Interactable = true,
                IsPrimary = true,
                OnClick = () =>
                {
                    col?.CompleteOpenDecisionWindow(deferred: false);
                    CloseModal(releaseClock: true);
                    if (col == null) return;
                    bool applied = col.ApplyBestPowerRoute(-1, out var buildToPlace, out string msg);
                    var ctrl = MainGameController.Instance;
                    if (ctrl != null)
                    {
                        MainGamePowerCableVisuals.Refresh(ctrl);
                        MainGamePowerPanelUI.RefreshNow();
                    }
                    routeCheckAt = -10f;
                    if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
                    if (!applied && buildToPlace != MainGameBuildingId.None)
                        PlaceRoutedGenerator(col, buildToPlace);
                    else if (!applied) NoteNoOp("Apply Best Power Route", msg);
                }
            });
        }

        void BuildOxygenWarningContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            artImage.texture = LoadArt("event_art_hunger");
            kickerText.text = "EARLY WARNING";
            titleText.text = "OXYGEN IS RUNNING LOW";
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);
            bool o2Aligned = !isPreviewMode && col != null && col.EarlyWarningsAligned;
            double weeks = isPreviewMode || col == null ? 2.5 : o2Aligned ? Mathf.Max(0f, col.EarlyWarningDays(MainGameEventCardKind.OxygenWarning)) / 7.0 : col.O2Runway();
            bodyText.text = MainGameUiText.SanitizeForTmp(
                $"Commander, the colony has about {weeks * 7.0:0.#} days of breathable oxygen left. "
                + "If the stores hit zero the crew is in danger.\n\n"
                + "Check that the Atmosphere Processor is powered and cabled, or add another one while there is still time.");
            statusText.text = MainGameUiText.SanitizeForTmp($"Oxygen: {(col != null ? col.Oxygen : 0)}  ·  About {weeks * 7.0:0.#} days left");
            if (!isPreviewMode && col != null && col.IsBuiltOrBuilding(MainGameBuildingId.Oxygen) && !col.AnyPoweredOxygen())
                AddBestPowerRouteChoice(col, choices);
            choices.Add(EarlyBuildChoice(col, MainGameBuildingId.Oxygen, "Atmosphere Processor", "Atmosphere Processor", "BUILD ATMOSPHERE PROCESSOR",
                "Selects the Atmosphere Processor card from hand to make more oxygen.", choices.Count == 0));
            choices.Add(EarlyDeferChoice(col, "KEEP WATCHING FOR NOW", o2Aligned ? "Closes this warning. It comes back only if oxygen gets much worse." : "Closes this warning; it returns later if oxygen keeps falling."));
        }

        void BuildWaterWarningContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            artImage.texture = LoadArt("event_art_hunger");
            kickerText.text = "EARLY WARNING";
            titleText.text = "WATER IS RUNNING LOW";
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);
            float weeks = isPreviewMode || col == null ? 2.5f : col.DrinkingWaterRunwayWeeks();
            if (!isPreviewMode && col != null && col.NetDrinkingWaterDays() >= 0f) weeks = col.NetDrinkingWaterDays() / 7f;
            bool wAligned = !isPreviewMode && col != null && col.EarlyWarningsAligned;
            if (wAligned) weeks = Mathf.Max(0f, col.EarlyWarningDays(MainGameEventCardKind.WaterWarning)) / 7f;
            string lead = $"Commander, counting the spare ice the crew can melt, there are about {weeks * 7f:0.#} days of drinking water left.\n\n";
            bodyText.text = MainGameUiText.SanitizeForTmp(lead + "Build a Water Ice Aquifer to secure more ice before anyone goes thirsty.");
            statusText.text = MainGameUiText.SanitizeForTmp($"Water: {(col != null ? col.Water : 0)}  ·  Ice: {(col != null ? col.IceStock : 0)}  ·  About {weeks * 7f:0.#} days left");
            // HGW-318 (Brian 2026-12-24): offer the aquifer only when an open surveyed ice deposit exists and progression
            // allows another aquifer (after the first, not before step 4). Otherwise guide the current step, strictly in-world:
            // never tell the player that later ice is held back.
            bool openDeposit = isPreviewMode || (col != null && col.HasOpenSurveyedAquiferDeposit());
            // HGW-407: an aquifer already being built is not offered again.
            if (!isPreviewMode && col != null && col.AquiferUnderConstruction()) openDeposit = false;
            if (openDeposit)
            {
                choices.Add(EarlyBuildChoice(col, MainGameBuildingId.Aquifer, "Water Ice Aquifer", "Water Ice Aquifer", "BUILD WATER ICE AQUIFER",
                    "Selects the Water Ice Aquifer card from hand to drill more ice.", true));
            }
            else if (!isPreviewMode && col != null)
            {
                if (col.AquiferUnderConstruction())
                {
                    bodyText.text = MainGameUiText.SanitizeForTmp(lead
                        + "A Water Ice Aquifer is already being built. Keep the crew working and make sure it gets power so the new ice starts flowing.");
                }
                else if (!col.SecondIceSurveyOpen)
                {
                    int beds = col.TotalBeds();
                    int goal = MainGameData.BedsGoal;
                    if (col.MainGameStep <= 2)
                    {
                        string next = col.MainGameStep == 0 ? "send a Survey Team to find ice."
                            : !col.AnyPoweredOxygen() ? (col.IsBuiltOrBuilding(MainGameBuildingId.Oxygen)
                                ? "get the Atmosphere Processor finished and powered."
                                : "build the Atmosphere Processor and power it.")
                            : col.MaterialsMineUnderConstruction ? "let the Deep-Core Mining Laser finish."
                            : "get the Deep-Core Mining Laser cutting.";
                        bodyText.text = MainGameUiText.SanitizeForTmp(lead
                            + "Water discipline will stretch the stores for now. Keep the colony moving on the objective at the bottom of the screen: " + next);
                    }
                    else
                    {
                        bodyText.text = MainGameUiText.SanitizeForTmp(lead
                            + "Water discipline will stretch the stores for now. The shuttle crew is on its way, so keep quarters on schedule: "
                            + $"fit Crew Quarters in the Starship or raise Habitat Domes until {goal} beds are ready ({beds} ready).");
                        if (beds < goal && !col.BedsBeingAdded())
                        {
                            if (entry.siteIndex == 0)
                                choices.Add(ShipFitChoice(col, "FIT CREW QUARTERS IN SHIP", $"Opens the Starship interior to fit Crew Quarters ({beds} / {goal} beds ready).", true, true));
                            choices.Add(EarlyBuildChoice(col, MainGameBuildingId.Habitat, "Habitat", "Modular Habitat Dome", "BUILD MODULAR HABITAT DOME",
                                $"Selects the Modular Habitat Dome card from hand ({beds} / {goal} beds ready).", false));
                        }
                    }
                }
                else
                {
                    bool surveying = MainGameSurveyMission.Instance != null && MainGameSurveyMission.Instance.IsSearching;
                    if (col.SecondIceObjectiveFound || col.MainGameStep >= MainGameData.MainGameSteps)
                    {
                        bodyText.text = MainGameUiText.SanitizeForTmp(lead
                            + "Keep every Ice Aquifer powered so spare ice can be melted into water.");
                    }
                    else if (surveying)
                    {
                        bodyText.text = MainGameUiText.SanitizeForTmp(lead
                            + "The Survey Team is already out. Once they mark new ice, a Water Ice Aquifer can be drilled beside it.");
                    }
                    else
                    {
                        bodyText.text = MainGameUiText.SanitizeForTmp(lead
                            + "Scan the ? pin in Landing Basin on the Globe to locate another subsurface ice deposit. Once the team marks it, a Water Ice Aquifer can be drilled beside it.");
                        choices.Add(SurveyChoice(col));
                    }
                }
            }
            choices.Add(EarlyDeferChoice(col, "KEEP WATCHING FOR NOW", wAligned ? "Closes this warning. It comes back only if water gets much worse." : "Closes this warning; it returns later if water keeps falling."));
        }

        // Brian 2026-12-24: after the Deep-Core Mining Laser, the water reserve is running low again; send a Survey Team.
        void BuildWaterReserveSurveyContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            artImage.texture = LoadArt("event_art_hunger");
            kickerText.text = "EARLY WARNING";
            titleText.text = "WATER RESERVE RUNNING LOW AGAIN";
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);
            float weeks = isPreviewMode || col == null ? 3f : col.DrinkingWaterRunwayWeeks();
            bodyText.text = MainGameUiText.SanitizeForTmp(
                "Commander, the Deep-Core crew's ground readings picked up a new subsurface ice signature, and a new ? pin is now showing in Landing Basin on the Globe.\n\n"
                + "Our water reserve is running low again. Scan that ? pin on the Globe to confirm the ice, so we can drill another Water Ice Aquifer before anyone goes thirsty.");
            statusText.text = MainGameUiText.SanitizeForTmp($"Water: {(col != null ? col.Water : 0)}  ·  Ice: {(col != null ? col.IceStock : 0)}  ·  About {weeks * 7f:0.#} days left");
            if (!isPreviewMode && col != null && col.NetDrinkingWaterDays() < 0f)
            {
                titleText.text = "NEW ICE SIGNATURE FOUND";
                bodyText.text = MainGameUiText.SanitizeForTmp(
                    "Commander, the Deep-Core crew's ground readings picked up a new subsurface ice signature, and a new ? pin is now showing in Landing Basin on the Globe.\n\n"
                    + "Our water holds for now, but the shuttle crew is coming. Scan that ? pin on the Globe to confirm the ice, so we can drill another Water Ice Aquifer before they land.");
                statusText.text = MainGameUiText.SanitizeForTmp($"Water: {col.Water}  ·  Ice: {col.IceStock}  ·  Supply covers today's crew");
            }
            choices.Add(SurveyChoice(col, always: true));
            choices.Add(EarlyDeferChoice(col, "KEEP WATCHING FOR NOW", "Closes this card; the ? pin stays on the Globe."));
        }

        // HGW-318 (Brian 2026-12-24): hydroponics / food heads-up before the hunger crisis card.
        void BuildHydroponicsWarningContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            artImage.texture = LoadArt("event_art_hunger");
            kickerText.text = "EARLY WARNING";
            titleText.text = "FOOD STORES ARE THINNING";
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);
            bool aligned = !isPreviewMode && col != null && col.EarlyWarningsAligned;
            float days = isPreviewMode || col == null ? 8f : aligned ? Mathf.Max(0f, col.EarlyWarningDays(MainGameEventCardKind.HydroponicsWarning)) : col.ActiveFoodRunwayDays();
            int racks = col != null ? col.HydroCompleteCount() : 0;
            int greenhouses = col != null ? col.CountFinished(MainGameBuildingId.Greenhouse) : 0;
            bodyText.text = MainGameUiText.SanitizeForTmp(
                $"Commander, the stores hold about {days:0.#} days of meals, and what the colony grows is not keeping up with what the crew eats.\n\n"
                + (greenhouses > 0
                    ? "Fit Hydroponics Racks in the Starship or build another Solar Greenhouse now, before anyone goes hungry."
                    : "Fit Hydroponics Racks in the Starship or build a Solar Greenhouse now, before anyone goes hungry."));
            if (aligned)
            {
                var sh = col.EarlyWarningShortage(MainGameEventCardKind.HydroponicsWarning);
                kickerText.text = "SHORTAGE WARNING";
                bodyText.text = MainGameUiText.SanitizeForTmp($"Commander, {sh.Title.ToLowerInvariant()} at today's rate. What the colony grows is not keeping up with what the crew eats.\n\n{sh.Fix}");
            }
            statusText.text = MainGameUiText.SanitizeForTmp($"Meals: {(col != null ? col.Rations : 0)}  ·  About {days:0.#} days left  ·  Hydroponics Racks: {racks}  ·  Solar Greenhouses: {greenhouses}");

            bool hasStarship = isPreviewMode || entry.siteIndex == 0;
            bool rackToFit = isPreviewMode || (col != null && (col.HydroRackStateOf(0) == MainGameHydroRackState.ReadyToFit || col.HydroRackStateOf(1) == MainGameHydroRackState.ReadyToFit));
            bool rackToUpgrade = col != null && (col.CanUpgradeHydroRack(0) || col.CanUpgradeHydroRack(1));
            if (hasStarship && rackToFit)
            {
                choices.Add(ShipFitChoice(col, "FIT HYDROPONICS RACK IN SHIP", $"Opens the Starship interior to fit a Hydroponics Rack ({MainGameData.HydroRackMineralCost} Materials).", true, false));
            }
            choices.Add(EarlyBuildChoice(col, MainGameBuildingId.Greenhouse, "Greenhouse", "Solar Greenhouse", "BUILD SOLAR GREENHOUSE",
                "Selects the Solar Greenhouse card from your hand (requires Materials & power).", !(hasStarship && rackToFit)));
            if (hasStarship && !rackToFit && rackToUpgrade && (isPreviewMode || !col.ShipJobActive))
            {
                choices.Add(new ChoiceSpec
                {
                    Label = "UPGRADE HYDROPONICS RACK IN SHIP",
                    Caption = "Opens the Starship interior to upgrade a fitted Hydroponics Rack for more meals.",
                    Interactable = true,
                    OnClick = () => OpenStarshipForEvent(col)
                });
            }
            if (hasStarship && !rackToFit && !rackToUpgrade && col != null && col.HydroJobActive)
            {
                bodyText.text += MainGameUiText.SanitizeForTmp("\n\nA Hydroponics Rack is already being fitted or upgraded in the Starship.");
            }
            choices.Add(EarlyDeferChoice(col, "KEEP WATCHING FOR NOW", aligned ? "Closes this warning. It comes back only if food gets much worse." : "Closes this warning; it returns later if food keeps falling."));
        }

        void BuildDustStormContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            artImage.texture = LoadArt("event_art_dust_storm");
            kickerText.text = "COLONY CRISIS";
            titleText.text = "THE DUST STORM DRAWS NEAR";
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);
            bodyText.text = MainGameUiText.SanitizeForTmp(
                "Commander, the barometer just plunged. A planetary dust front is rolling across the basin — solar arrays will go dark, and anything unshielded outside will take a beating.\n\n"
                + "The prologue crew is braced by the Starship hull, waiting on your order before visibility hits zero.");

            string countdown = MainGameColony.FormatEventCountdown(entry.deadlineHoursLeft);
            int stormKw = 10, demandKw = 25;
            if (!isPreviewMode && col != null) col.GetStormProofPowerSummary(out stormKw, out demandKw);
            string readinessBadge = stormKw >= demandKw
                ? "<color=#5CE68A><b>READY FOR STORM</b></color>"
                : "<color=#FF6B6B><b>NEEDS POWER / SHELTER</b></color>";
            statusText.text = readinessBadge + "  ·  " + MainGameUiText.SanitizeForTmp(
                $"Hits in {countdown}  ·  Storm-proof power: {stormKw} / {demandKw} kW"
                + (stormKw < demandKw ? $" ({demandKw - stormKw} kW short)" : " (covered)"));

            // STRICT RESEARCH LOCK & CARGO CHECK: Kilopower only if actually in cargo & hand. Never unlocks research-locked reactors!
            bool canKilopower = isPreviewMode || (col != null && col.CanStartBuildingCardFromEvent(MainGameBuildingId.Kilopower, "Kilopower", out _));
            string kiloReason = "";
            if (!isPreviewMode && col != null && !canKilopower)
                col.CanStartBuildingCardFromEvent(MainGameBuildingId.Kilopower, "Kilopower", out kiloReason);

            // HGW-407 pass 3: a covered grid gets a calm ready choice first and no power-fix push.
            if (stormKw >= demandKw)
            {
                kickerText.text = "STORM WATCH";
                bodyText.text = MainGameUiText.SanitizeForTmp(
                    "Commander, a planetary dust front is rolling across the basin. Solar arrays will go dark, but our other power should cover the camp.\n\n"
                    + "A reactor can still shut down in the dust. If one does, choose Restart Reactor.");
                choices.Add(new ChoiceSpec
                {
                    Label = "READY FOR THE STORM: RIDE IT OUT",
                    Caption = "Closes this card. Your power should cover the camp.",
                    Interactable = true,
                    IsPrimary = true,
                    OnClick = () =>
                    {
                        col?.CompleteOpenDecisionWindow(deferred: true);
                        CloseModal(releaseClock: true);
                    }
                });
                if (canKilopower)
                    choices.Add(new ChoiceSpec
                    {
                        Label = "ADD A SPARE KILOPOWER UNIT",
                        Caption = "Optional: selects the Kilopower Unit card (+10 kW spare).",
                        Interactable = true,
                        OnClick = () => ExecuteCardChoice(col, "Kilopower", "Kilopower Unit"), BuildId = MainGameBuildingId.Kilopower, BuildName = "Kilopower Unit"
                    });
                return;
            }

            AddBestPowerRouteChoice(col, choices);

            choices.Add(new ChoiceSpec
            {
                Label = "DEPLOY KILOPOWER UNIT",
                Caption = canKilopower ? "Selects your storm-proof Kilopower Unit card from hand (+10 kW)." : kiloReason,
                Interactable = canKilopower,
                QuietHide = true,
                IsPrimary = choices.Count == 0,
                OnClick = () => ExecuteCardChoice(col, "Kilopower", "Kilopower Unit"), BuildId = MainGameBuildingId.Kilopower, BuildName = "Kilopower Unit"
            });

            bool canWindmill = isPreviewMode || (col != null && col.CanStartBuildingCardFromEvent(MainGameBuildingId.WindTurbine, "Windmill", out _));
            string windReason = "";
            if (!isPreviewMode && col != null && !canWindmill)
                col.CanStartBuildingCardFromEvent(MainGameBuildingId.WindTurbine, "Windmill", out windReason);

            choices.Add(new ChoiceSpec
            {
                Label = "BUILD WINDMILL GENERATOR",
                Caption = canWindmill ? "Selects the Windmill card from hand (generates power during dust storms)." : windReason,
                Interactable = canWindmill,
                OnClick = () => ExecuteCardChoice(col, "Windmill", "Windmill"), BuildId = MainGameBuildingId.WindTurbine, BuildName = "Windmill"
            });

            choices.Add(new ChoiceSpec
            {
                Label = "RIDE IT OUT ON CURRENT GRID",
                Caption = stormKw < demandKw
                    ? $"Your grid will be {demandKw - stormKw} kW short in the storm; buildings may lose power."
                    : "Your power should cover the camp.",
                Interactable = true,
                IsDeferWarning = true,
                OnClick = () =>
                {
                    col?.CompleteOpenDecisionWindow(deferred: true);
                    CloseModal(releaseClock: true);
                }
            });
        }

        void BuildColonistsContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            artImage.texture = LoadArt("event_art_colonists");
            kickerText.text = "CORPORATE DISPATCH";
            titleText.text = "COLONISTS ON THE WAY";
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);

            int incoming = MainGameData.MainGameShuttleSize;
            bodyText.text = MainGameUiText.SanitizeForTmp(
                $"Heads up, Commander. Corporate Operations has cleared the next crew shuttle for descent, bringing {incoming} new colonists to expand the settlement.\n\n"
                + "They expect pressurized bunks ready on touchdown. Make sure the colony has room before the shuttle lands.");

            string countdown = MainGameColony.FormatEventCountdown(entry.deadlineHoursLeft);
            int bedsReady = isPreviewMode ? 12 : (col != null ? col.TotalBeds() : 12);
            int bedsGoal = MainGameData.BedsGoal;
            statusText.text = MainGameUiText.SanitizeForTmp($"Shuttle lands in {countdown}  ·  Pressurized beds ready: {bedsReady} / {bedsGoal}");

            bool canHabitat = isPreviewMode || (col != null && col.CanStartBuildingCardFromEvent(MainGameBuildingId.Habitat, "Habitat", out _));
            string habReason = "";
            if (!isPreviewMode && col != null && !canHabitat)
                col.CanStartBuildingCardFromEvent(MainGameBuildingId.Habitat, "Habitat", out habReason);

            bool hasStarship = isPreviewMode || entry.siteIndex == 0;
            bool bayFree = isPreviewMode || col == null || col.HasCrewQuartersBayToFit();
            // HGW-407 pass 2: a free Crew Quarters bay is the first choice, matching the DO THIS line.
            bool quartersFirst = hasStarship && bayFree;
            var dome = new ChoiceSpec
            {
                Label = "BUILD MODULAR HABITAT DOME",
                Caption = canHabitat ? $"Selects the Modular Habitat Dome card from hand (+{MainGameData.Get(MainGameBuildingId.Habitat).Beds} beds, 6 kW)." : habReason,
                Interactable = canHabitat,
                IsPrimary = !quartersFirst,
                OnClick = () => ExecuteCardChoice(col, "Habitat", "Modular Habitat Dome")
            };
            var quarters = ShipFitChoice(col, "FIT CREW QUARTERS IN STARSHIP", $"Opens Starship interior to fit +{MainGameData.CrewQuartersBunksPerBay} bunks ({MainGameData.CrewQuartersPowerKw} kW from ship grid).", quartersFirst, true);
            if (quartersFirst) { choices.Add(quarters); choices.Add(dome); }
            else choices.Add(dome);

            choices.Add(new ChoiceSpec
            {
                Label = "PREPARE BEDS LATER",
                Caption = "New arrivals will face overcrowding and reduced morale on touchdown.",
                Interactable = true,
                IsDeferWarning = true,
                OnClick = () =>
                {
                    col?.CompleteOpenDecisionWindow(deferred: true);
                    CloseModal(releaseClock: true);
                }
            });
        }

        // M81: one-time Corporate Immigration Shuttle beat while the colony pushes toward Population 24.
        void BuildImmigrationShuttleContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            artImage.texture = LoadArt("event_art_colonists");
            kickerText.text = "CORPORATE DISPATCH";
            titleText.text = "IMMIGRATION SHUTTLE";
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);
            int crew = MainGameColony.ImmigrationShuttleCrew;
            bool ready = isPreviewMode || col == null || col.ImmigrationShuttleReady(out _, out _);
            bodyText.text = MainGameUiText.SanitizeForTmp(
                $"Commander, Corporate Operations has a second immigration shuttle in orbit with {crew} trained crew, ready to help the colony grow toward 24 people.\n\n"
                + (ready
                    ? "Your camp has the beds and food to take them in now."
                    : "Your camp is short on beds or food for them. Hold the shuttle until you are ready, or take them in on tight rations."));
            statusText.text = MainGameUiText.SanitizeForTmp(isPreviewMode || col == null
                ? $"Free beds here: 8 of {crew} needed  ·  Food: enough for 21 days with the new crew  ·  People 18 of 24"
                : col.ImmigrationShuttleReadinessLine());

            if (ready)
            {
                choices.Add(new ChoiceSpec
                {
                    Label = $"ACCEPT SHUTTLE (+{crew} CREW)",
                    Caption = $"{crew} trained colonists join this camp.",
                    Interactable = true,
                    IsPrimary = true,
                    OnClick = () => ResolveImmigrationShuttle(col, accept: true, tight: false)
                });
            }
            else
            {
                choices.Add(new ChoiceSpec
                {
                    Label = $"ACCEPT WITH TIGHT RATIONS (+{crew} CREW)",
                    Caption = "They land anyway. Expect crowding or short food until you build beds and grow more food.",
                    Interactable = true,
                    IsDeferWarning = true,
                    OnClick = () => ResolveImmigrationShuttle(col, accept: true, tight: true)
                });
            }
            choices.Add(new ChoiceSpec
            {
                Label = "HOLD SHUTTLE (WAIT UNTIL READY)",
                Caption = ready ? "The shuttle stays in orbit. Call it back anytime from the Objective Box."
                    : "The shuttle stays in orbit and asks again once you have the beds or food. Call it back anytime from the Objective Box.",
                Interactable = true,
                IsPrimary = !ready,
                OnClick = () => ResolveImmigrationShuttle(col, accept: false, tight: false)
            });
        }

        void ResolveImmigrationShuttle(MainGameColony col, bool accept, bool tight)
        {
            if (col == null) { CloseModal(releaseClock: true); return; }
            if (accept)
            {
                if (!col.AcceptImmigrationShuttle(tight, out string msg))
                {
                    ReportFailure("Immigration Shuttle", msg);
                    if (currentEntry != null && !tight) { RefreshOpenWindow(col, currentEntry); return; }
                }
                else if (!string.IsNullOrEmpty(msg))
                    MainGameHUD.Instance?.PrependNote(msg);
                col.CompleteOpenDecisionWindow(deferred: false);
            }
            else
            {
                col.HoldImmigrationShuttle();
                col.CompleteOpenDecisionWindow(deferred: true);
            }
            CloseModal(releaseClock: true);
        }


        // M90: Post-Goal-4 continuous real-time round event card.
        void BuildRoundEventContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            var id = (col != null && col.ActiveRoundEvent != MainGameRoundEventId.None)
                ? col.ActiveRoundEvent
                : MainGameRoundEventId.RivalTelemetryPing;
            MainGameColony.GetRoundEventText(id, out string title, out string counter, out string body,
                out string aLabel, out string aCap, out string bLabel, out string bCap);

            string quietStatus = "", helps = "", reward = "", expiry = "";
            bool quiet = !isPreviewMode && col != null && col.QuietSideCard(out helps, out reward, out expiry);
            if (quiet)
            {
                body = body.Replace("arriving within hours", "building toward Mars") + "\n" + helps;
                if (id == MainGameRoundEventId.ThawFoundations)
                {
                    title = col.QuietSideTitle().ToUpperInvariant();
                    if (!col.GroundThawed) body = "The Ground Survey shows which buildings sit on permafrost that will soften. Piling them now keeps the colony's work running through the thaw.\n" + helps;
                    col.ThawMissionOffer(out int n, out int total, out int cost);
                    aLabel = $"PILE {n} FOUNDATION{(n == 1 ? "" : "S")} (-{cost} MAT)";
                    aCap = (n < total ? $"Piles {n} of {total}, key buildings first" : $"Piles all {total}") + ", +4 Satisfaction.";
                }
                else aCap += $" Side mission: {reward}.";
                quietStatus = $"Answer within {MainGameColony.FormatEventCountdown(entry.deadlineHoursLeft)} or {expiry}  ·  ";
            }
            artImage.texture = LoadArt(id == MainGameRoundEventId.OrbitalSupplyWindow ? "event_art_colonists" : "event_art_dust_storm");
            kickerText.text = quiet ? "SIDE MISSION" : "MARS ROUND EVENT";
            titleText.text = MainGameUiText.SanitizeForTmp(title);
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);
            bodyText.text = MainGameUiText.SanitizeForTmp(body);
            statusText.text = MainGameUiText.SanitizeForTmp(
                quietStatus + $"Counter-building: {counter}  ·  Materials: {(col != null ? col.GetStock(MainGameResourceId.Minerals) : 42)}  ·  Satisfaction: {(col != null ? col.Satisfaction : 72)}  ·  Faith: {(col != null ? col.Faith : 68)}");

            string aWhy = "";
            bool canA = isPreviewMode || col == null || col.CanAffordRoundEventChoiceA(id, out aWhy);
            choices.Add(new ChoiceSpec
            {
                Label = aLabel,
                Caption = canA ? aCap : BlockedNote(aLabel, aWhy),
                Interactable = canA,
                IsPrimary = true,
                OnClick = () => ResolveRoundEventChoice(col, choiceA: true)
            });
            choices.Add(new ChoiceSpec
            {
                Label = bLabel,
                Caption = bCap,
                Interactable = true,
                IsPrimary = false,
                OnClick = () => ResolveRoundEventChoice(col, choiceA: false)
            });
        }

        // HGW-342: outpost crisis cards (rival sabotage, labor unrest, life-support emergency) at any founded camp.
        void BuildOutpostCrisisContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            string camp = (string.IsNullOrEmpty(entry.siteName) ? (col != null ? col.SiteDisplayName(entry.siteIndex) : "Landing Basin") : entry.siteName).ToUpperInvariant();
            string tag = "[" + camp + "] ";
            int strongMat = 0, strongFood = 0, lightMat = 0;
            if (col != null) col.OutpostCrisisCosts(entry.Kind, out strongMat, out strongFood, out lightMat);
            int mats = col != null ? col.MaterialsAvailableForSite(entry.siteIndex) : 0;
            int defense = col != null ? col.OutpostDefense(entry.siteIndex) : 0;
            string l0, c0, l1, c1, l2, c2, body, kicker;
            switch (entry.Kind)
            {
                case MainGameEventCardKind.OutpostRaid:
                    kicker = "HELIOS EXTRACTION COMBINE RAID";
                    titleText.text = tag + "RIVAL SABOTAGE ATTEMPT";
                    body = "Commander, perimeter sensors at " + camp + " picked up Helios Extraction Combine operatives cutting into the outer lines. "
                        + "They are after our equipment and stores. If nobody answers, they will sabotage a building and take food.";
                    l0 = "REINFORCE PERIMETER (-" + strongMat + " MAT)";
                    c0 = "Builds defenses (+1, now " + defense + "/3) and lifts morale (+3 Satisfaction).";
                    l1 = "SEND A PATROL (-" + lightMat + " MAT)";
                    c1 = "Drives the saboteurs off (+1 Satisfaction). Defenses unchanged.";
                    l2 = "STAND DOWN";
                    c2 = defense > 0 ? "Defenses absorb it (-1 defense, -2 Satisfaction)." : "Sabotage hits: -6 Satisfaction, -4 Food, a building breaks down.";
                    artImage.texture = LoadArt("event_art_dust_storm");
                    statusText.text = MainGameUiText.SanitizeForTmp("Perimeter defenses: " + defense + "/3  ·  Materials: " + mats);
                    break;
                case MainGameEventCardKind.OutpostUnrest:
                    kicker = "DISSATISFACTION & LABOR UNREST";
                    titleText.text = tag + "LABOR UNREST";
                    body = "The crews at " + camp + " have stopped listening to shift leads. Morale is slipping, and they say the settlement "
                        + "has been neglected. They want a real answer from you before unrest spreads.";
                    l0 = "MEET THEIR DEMANDS (-" + strongFood + " FOOD)";
                    c0 = "Extra rations and rest for this camp's crew (+8 Satisfaction).";
                    l1 = "OFFER A COMPROMISE (-" + lightMat + " MAT)";
                    c1 = "Modest concession (+3 Satisfaction).";
                    l2 = "IGNORE THE UNREST";
                    c2 = "Work slowdowns continue (-8 Satisfaction).";
                    artImage.texture = LoadArt("event_art_hunger");
                    statusText.text = MainGameUiText.SanitizeForTmp("Food at " + camp + ": " + (col != null ? col.RationsAvailableForSite(entry.siteIndex) : 0) + "  ·  Materials: " + mats);
                    break;
                default:
                    kicker = "LIFE SUPPORT & DUST EMERGENCY";
                    titleText.text = tag + "LIFE-SUPPORT EQUIPMENT EMERGENCY";
                    body = "Dust has worked into the life-support equipment at " + camp + ". Filters are clogging and seals are wearing. "
                        + "Left alone, the strain will break a building and wear the crew down.";
                    l0 = "DISPATCH REPAIR CREW (-" + strongMat + " MAT)";
                    c0 = "Approves repair on broken equipment there (+3 Satisfaction).";
                    l1 = "CONSERVE LIFE SUPPORT";
                    c1 = "Runs on reduced load to save Materials (-2 Satisfaction).";
                    l2 = "LEAVE IT FOR NOW";
                    c2 = "Equipment fails (-5 Satisfaction, a building breaks down).";
                    artImage.texture = LoadArt("event_art_dust_storm");
                    statusText.text = MainGameUiText.SanitizeForTmp("Materials: " + mats);
                    break;
            }
            kickerText.text = kicker;
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);
            bodyText.text = MainGameUiText.SanitizeForTmp(body);
            if (entry.hasDeadline)
                statusText.text = MainGameUiText.SanitizeForTmp("Answer within " + MainGameColony.FormatEventCountdown(entry.deadlineHoursLeft) + "  ·  " + statusText.text);

            bool can0 = isPreviewMode || col == null || ((MainGameEventCardKind)entry.kind == MainGameEventCardKind.OutpostUnrest ? col.RationsAvailableForSite(entry.siteIndex) >= strongFood : mats >= strongMat);
            bool can1 = isPreviewMode || col == null || mats >= lightMat;
            choices.Add(new ChoiceSpec
            {
                Label = l0, Caption = can0 ? c0 : (entry.Kind == MainGameEventCardKind.OutpostUnrest ? $"Meeting their demands needs {strongFood} Food." : $"The strongest response needs {strongMat} Materials."), IsPrimary = true,
                Interactable = can0,
                OnClick = () => ResolveOutpostCrisisChoice(col, 0)
            });
            choices.Add(new ChoiceSpec
            {
                Label = l1, Caption = can1 ? c1 : $"The lighter response needs {lightMat} Materials.",
                Interactable = can1,
                OnClick = () => ResolveOutpostCrisisChoice(col, 1)
            });
            choices.Add(new ChoiceSpec
            {
                Label = l2, Caption = c2, IsDeferWarning = true, Interactable = true,
                OnClick = () => ResolveOutpostCrisisChoice(col, 2)
            });
        }

        void ResolveOutpostCrisisChoice(MainGameColony col, int choice)
        {
            if (col == null) { CloseModal(releaseClock: true); return; }
            bool ok = col.ResolveOutpostCrisis(choice, out string msg);
            if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
            if (!ok) { KeepOrCloseAfterFailure(col, "Outpost crisis", msg); return; } // cannot afford: keep the card open so the player can pick another response
            CloseModal(releaseClock: true);
        }

        void ResolveRoundEventChoice(MainGameColony col, bool choiceA)
        {
            if (col == null) { CloseModal(releaseClock: true); return; }
            int site = currentEntry != null ? currentEntry.siteIndex : col.ActiveCampIndex;
            if (col.ResolveRoundEvent(choiceA, site, out string msg) && !string.IsNullOrEmpty(msg))
                MainGameHUD.Instance?.PrependNote(msg);
            col.CompleteOpenDecisionWindow(deferred: false);
            CloseModal(releaseClock: true);
        }

        // M91: Rival consortium sector claim warning / contest card.
        void BuildRivalContestContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            int sector = entry.tileIndex > 0 ? entry.tileIndex : 2;
            float pct = col != null ? col.RivalClaimProgress(sector) : 82f;
            int mat = 12, faith = 2;
            string why = "";
            if (col != null)
            {
                col.ContestSectorCost(sector, out mat, out faith);
                why = col.WhyCannotContestSector(sector);
            }
            artImage.texture = LoadArt("event_art_dust_storm");
            kickerText.text = "HELIOS EXTRACTION COMBINE ALERT";
            titleText.text = "SECTOR CLAIM CONTESTED";
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);
            bool locked = pct >= 99.5f;
            bodyText.text = MainGameUiText.SanitizeForTmp(locked
                ? $"The Helios Extraction Combine has locked {siteName} (100% claim). Their claim blocks founding an outpost here until we contest them.\n\n"
                  + "Deploy a counter-claim to push them back once we have the Materials and Faith."
                : $"A Helios Extraction Combine survey rig is closing in on {siteName} ({pct:0}% claim progress). If their claim reaches 100%, they lock sector rights until we contest them.\n\n"
                  + "Deploy a counter-claim now to push them back, or found our own outpost first.")
                + "\n\n" + MainGameRivalFaction.DoctrineText
                + (col != null ? "\n" + col.RivalEscalationLine() + "." : "");
            statusText.text = MainGameUiText.SanitizeForTmp(
                $"Rival claim: {pct:0}%  ·  Contest cost: {mat} Materials, {faith} Faith" + (why.Length > 0 ? $"  ·  {why}" : "")
                + (entry.hasDeadline ? "  ·  " + MainGameColony.FormatEventCountdown(entry.deadlineHoursLeft) + " left" : ""));

            choices.Add(new ChoiceSpec
            {
                Label = $"CONTEST SECTOR (-{mat} MAT, -{faith} FAITH)",
                Caption = isPreviewMode || why.Length == 0 ? "Push rival claim back -45% immediately." : why,
                MaterialsNeeded = col != null && why.StartsWith("Need ") ? mat : 0,
                BuildName = "Contesting this sector",
                Interactable = isPreviewMode || why.Length == 0,
                IsPrimary = true,
                OnClick = () =>
                {
                    if (col != null)
                    {
                        if (!col.TryContestSector(sector, out string msg)) { KeepOrCloseAfterFailure(col, "Contest Sector", msg); return; }
                        if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
                    }
                    col?.CompleteOpenDecisionWindow(deferred: false);
                    CloseModal(releaseClock: true);
                }
            });
            choices.Add(new ChoiceSpec
            {
                Label = "MONITOR FROM PLANET MAP",
                Caption = locked
                    ? "Leave the rival claim locked for now — contest it later from the Planet Map."
                    : "Leave the claim bar active — contest or found a camp before 100%.",
                Interactable = true,
                IsDeferWarning = true,
                OnClick = () =>
                {
                    col?.DismissRivalContestModal();
                    col?.CompleteOpenDecisionWindow(deferred: true);
                    CloseModal(releaseClock: true);
                    if (col != null && col.TerraformChapterActive) MainGamePlanetMapUI.OpenAt(sector);
                }
            });
        }


        // HGW-337: first contact — who the rival is and why we clash.
        void BuildRivalIntroductionContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            artImage.texture = LoadArt("event_art_dust_storm");
            kickerText.text = "FIRST CONTACT · RIVAL FACTION";
            titleText.text = MainGameRivalFaction.Name.ToUpperInvariant();
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);
            bodyText.text = MainGameUiText.SanitizeForTmp(MainGameRivalFaction.LoreParagraph
                + "\n\nTheir claims grow slowly over decades and speed up as the Ages pass. Found a camp first, or Contest Sector from the Planet Map.");
            statusText.text = MainGameUiText.SanitizeForTmp(col != null ? col.RivalEscalationLine() : MainGameRivalFaction.Doctrine);
            choices.Add(new ChoiceSpec
            {
                Label = "UNDERSTOOD",
                Caption = "Track Helios claims on the Planet Map.",
                IsPrimary = true,
                Interactable = true,
                OnClick = () =>
                {
                    col?.AcknowledgeRivalIntroduction();
                    col?.CompleteOpenDecisionWindow(deferred: false);
                    CloseModal(releaseClock: true);
                }
            });
        }

        // HGW-337: late-era Martian Autonomy / Colonist Rebellion.
        void BuildMartianRebellionContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            int site = entry.siteIndex;
            string camp = (string.IsNullOrEmpty(entry.siteName) ? siteName : entry.siteName).ToUpperInvariant();
            string why = col != null ? col.RebellionPressureReason(site) : "";
            bool fomented = col != null && col.RebellionIsRivalFomented;
            artImage.texture = LoadArt("event_art_hunger");
            kickerText.text = "MARTIAN AUTONOMY MOVEMENT";
            titleText.text = $"[{camp}] MARTIAN AUTONOMY REBELLION";
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);
            bodyText.text = MainGameUiText.SanitizeForTmp(
                $"Generations born on Mars at {camp} have raised the red-and-ochre flag of local self-rule. "
                + (why.Length > 0 ? $"They say {why}. " : "")
                + (fomented ? $"{MainGameRivalFaction.ShortName} agents are quietly supplying the separatists, hoping to split the settlements that are terraforming Mars. " : "")
                + "Work has slowed to strikes and sit-ins. How we answer will shape loyalty across the settlements for decades.");
            int loyalty = col != null ? col.SettlementLoyalty(site) : 70;
            statusText.text = MainGameUiText.SanitizeForTmp($"Settlement loyalty: {loyalty}/100  ·  Production: -15% while unresolved");

            string w1 = col != null ? col.WhyCannotResolveRebellion(1) : "";
            string w2 = col != null ? col.WhyCannotResolveRebellion(2) : "";
            choices.Add(new ChoiceSpec
            {
                Label = "GRANT LOCAL CHARTER AUTONOMY",
                Caption = "Settlement +12, colony +5 Satisfaction, -6 Faith. Loyalty +25. Output -5% for 10 yrs during handover.",
                IsPrimary = true,
                Interactable = true,
                OnClick = () => ResolveRebellionChoice(col, 0)
            });
            choices.Add(new ChoiceSpec
            {
                Label = $"NEGOTIATE POWER-SHARING (-{MainGameColony.RebellionConcessionMaterials} MAT, -{MainGameColony.RebellionConcessionFood} FOOD)",
                Caption = w1.Length > 0 && !isPreviewMode ? "Power-sharing: " + w1 : "Cultural concessions: settlement +8, colony +4 Satisfaction, +2 Faith. Loyalty +15.",
                Interactable = isPreviewMode || w1.Length == 0,
                OnClick = () => ResolveRebellionChoice(col, 1)
            });
            choices.Add(new ChoiceSpec
            {
                Label = $"CRACK DOWN WITH SECURITY PATROLS (-{MainGameColony.RebellionCrackdownMaterials} MAT)",
                Caption = "Settlement -12, colony -6 Satisfaction, +5 Faith. Loyalty -25. Output -10% for 15 yrs; unrest returns sooner.",
                IsDeferWarning = true,
                QuietHide = true,
                Interactable = isPreviewMode || w2.Length == 0,
                OnClick = () => ResolveRebellionChoice(col, 2)
            });
        }

        void ResolveRebellionChoice(MainGameColony col, int choice)
        {
            if (col == null) { CloseModal(releaseClock: true); return; }
            if (!col.ResolveRebellion(choice, out string msg))
            {
                KeepOrCloseAfterFailure(col, "Rebellion", msg);
                return; // cannot afford: keep the card open
            }
            col.CompleteOpenDecisionWindow(deferred: false);
            CloseModal(releaseClock: true);
        }

        // HGW-344: branching multi-era storyline turning points & diverging follow-ups.
        // HGW-357: Frostpunk 2-style complaint about skipping the radiation burial procedure.
        void BuildRegolithBurialComplaintContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            bool doseSick = col != null && col.CosmicSickTotal > 0;
            bool doseAngry = col == null || col.Satisfaction < 60;
            artImage.texture = LoadArt(doseSick ? "event_art_sickness" : "event_art_dust_storm");
            bool burialSide = !isPreviewMode && col != null && col.SideMissionHelpsLine("regolith_burial").Length > 0;
            kickerText.text = burialSide ? MainGameUiText.SanitizeForTmp("SIDE MISSION  ·  HELPS " + col.SideMissionHelps("regolith_burial").ToUpperInvariant()) : "COLONIST COMPLAINT  ·  RADIATION SAFETY";
            titleText.text = "BURY US UNDER THE REGOLITH";
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);
            string what = col != null ? col.BurialComplaintSummary() : "the Starship and occupied buildings";
            bodyText.text = MainGameUiText.SanitizeForTmp(
                (doseAngry ? "Commander, the crew is angry. " : "Commander, the crew is worried. ") + "We keep putting off the strict radiation burial procedure: " + what
                + " still stand exposed on the surface. Without a magnetic shield and a thick atmosphere, cosmic rays pass straight through the hulls and dome skins. "
                + (doseSick ? "People sleeping and working inside are soaking up the dose, and some are already feeling sick. " : "People sleeping and working inside are soaking up the dose and could get sick. ")
                + "Pile the Martian regolith over our shelters.");
            int unburied = col != null ? col.UnburiedOccupiedTiles().Count : 0;
            statusText.text = MainGameUiText.SanitizeForTmp(
                $"Unburied occupied structures: {unburied}  ·  {(col != null ? col.RadiationShieldingLine() : "")}  ·  Cosmic-ray sickness cases: {(col != null ? col.CosmicSickTotal : 0)}  ·  Satisfaction: {(col != null ? col.Satisfaction : 0)}");
            string burialWhy = isPreviewMode || col == null ? "" : col.WhyCannotOrderBurialNow();
            choices.Add(new ChoiceSpec
            {
                Label = "ORDER IMMEDIATE REGOLITH BURIAL",
                Caption = burialWhy.Length == 0 ? "Burial crews start on the Starship first, then every unburied occupied building (Materials each). +2 Satisfaction." : burialWhy,
                Interactable = burialWhy.Length == 0,
                IsPrimary = true,
                OnClick = () => ResolveBurialComplaintChoice(col, 0)
            });
            if (isPreviewMode || col == null || !col.BurialPromiseSpent) choices.Add(new ChoiceSpec
            {
                Label = "PROMISE BURIAL SOON",
                Caption = $"Commit to burying them within about {(int)MainGameColony.BurialPromiseDays} days. -1 Satisfaction; they will ask again.",
                Interactable = true,
                IsPrimary = false,
                OnClick = () => ResolveBurialComplaintChoice(col, 1)
            });
            choices.Add(new ChoiceSpec
            {
                Label = "DEFER THE PROCEDURE",
                Caption = burialSide ? "Keep the crews on other work. -6 Satisfaction, and the exposure may make a colonist sick. You can still bury buildings later from their menu."
                    : "Keep the crews on other work. -6 Satisfaction, and the exposure may make a colonist sick.",
                Interactable = true,
                IsDeferWarning = true,
                OnClick = () => ResolveBurialComplaintChoice(col, 2)
            });
        }

        void ResolveBurialComplaintChoice(MainGameColony col, int choice)
        {
            if (col == null) { CloseModal(releaseClock: true); return; }
            if (col.ResolveBurialComplaint(choice, out string msg) && !string.IsNullOrEmpty(msg))
                MainGameHUD.Instance?.PrependNote(msg);
            col.CompleteOpenDecisionWindow(deferred: false);
            CloseModal(releaseClock: true);
        }

        // HGW-421: Cosmic Radiation Exposure situation popup explaining why crew are getting sick & offering 1-click burial.
        void BuildCosmicRadiationExposureContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            artImage.texture = LoadArt("event_art_sickness");
            kickerText.text = "MEDICAL SITUATION  ·  COSMIC RADIATION";
            titleText.text = "COSMIC RADIATION EXPOSURE";
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);

            int unburied = col != null ? col.UnburiedUnorderedCount() : 1;
            int sickNow = col != null ? col.CountState(ColonistState.Sick) : 1;
            string what = col != null ? col.BurialComplaintSummary() : "the Starship and occupied shelters";
            string victim = col != null && !string.IsNullOrEmpty(col.CosmicPopupVictimName)
                ? col.CosmicPopupVictimName + " and other colonists are falling sick"
                : "Colonists are falling sick";

            bodyText.text = MainGameUiText.SanitizeForTmp(
                $"Commander, {victim} from galactic cosmic rays. Mars does not yet have a thick atmosphere or magnetic shield, so radiation penetrates exposed hulls and dome roofs. "
                + $"{unburied} unburied shelter{(unburied == 1 ? "" : "s")} ({what}) at {siteName} are currently exposing crew to Martian cosmic rays. "
                + "Pile regolith over unburied shelters to shield the crew — or research Medical Tech in the Science Lab to cut radiation dose and speed recovery.");

            string medLine = col != null ? col.MedicalTechSummaryLine() : "";
            statusText.text = MainGameUiText.SanitizeForTmp(
                $"{unburied} unburied shelter{(unburied == 1 ? "" : "s")}  ·  Sick crew: {sickNow}  ·  Cosmic cases: {(col != null ? col.CosmicSickTotal : 0)}  ·  Materials: {(col != null ? col.GetStock(MainGameResourceId.Minerals) : 0)}\n{medLine}");

            string burialWhy = isPreviewMode || col == null ? "" : col.WhyCannotOrderBurialNow();
            choices.Add(new ChoiceSpec
            {
                Label = "ORDER REGOLITH BURIAL ON UNBURIED SHELTERS",
                Caption = burialWhy.Length == 0
                    ? $"Immediately queue regolith burial crews on unburied shelters at {siteName} (Materials each) and treat sick crew. Stops new cosmic-ray cases once buried."
                    : burialWhy,
                Interactable = burialWhy.Length == 0,
                IsPrimary = true,
                OnClick = () => ResolveCosmicRadiationChoice(col, 0)
            });
            choices.Add(new ChoiceSpec
            {
                Label = "RUN EMERGENCY OUTBREAK PROTOCOL",
                Caption = "Treat sick crew right away and suppress new cases briefly. Remember to bury unburied shelters under regolith to fix the root cause.",
                Interactable = true,
                IsPrimary = false,
                OnClick = () => ResolveCosmicRadiationChoice(col, 1)
            });
            choices.Add(new ChoiceSpec
            {
                Label = "DEFER FOR NOW",
                Caption = $"Keep crews on current tasks. Cosmic-ray sickness will keep recurring until all {unburied} unburied shelter{(unburied == 1 ? "" : "s")} are buried.",
                Interactable = true,
                IsDeferWarning = true,
                OnClick = () => ResolveCosmicRadiationChoice(col, 2)
            });
        }

        void ResolveCosmicRadiationChoice(MainGameColony col, int choice)
        {
            if (col == null) { CloseModal(releaseClock: true); return; }
            if (col.ResolveCosmicRadiationExposure(choice, out string msg) && !string.IsNullOrEmpty(msg))
                MainGameHUD.Instance?.PrependNote(msg);
            col.CompleteOpenDecisionWindow(deferred: false);
            CloseModal(releaseClock: true);
        }

        void BuildStoryTurningPointContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            var id = col != null ? col.PendingStoryEvent : MainGameStoryEventId.SovereigntyCharter;
            var card = col != null ? col.GetStoryCardContent(id) : default;
            artImage.texture = LoadArt(string.IsNullOrEmpty(card.ArtKey) ? "event_art_discovery" : card.ArtKey);
            kickerText.text = MainGameUiText.SanitizeForTmp(string.IsNullOrEmpty(card.Kicker) ? "MARTIAN CHRONICLE" : card.Kicker);
            titleText.text = MainGameUiText.SanitizeForTmp(string.IsNullOrEmpty(card.Title) ? "MARTIAN CHRONICLE" : card.Title);
            siteText.text = MainGameUiText.SanitizeForTmp(col != null ? col.ColonyLegacyTitle : siteName);
            bodyText.text = MainGameUiText.SanitizeForTmp(card.Body ?? "");
            statusText.text = MainGameUiText.SanitizeForTmp(card.Status ?? "");

            if (card.Choices != null)
            {
                for (int i = 0; i < card.Choices.Count; i++)
                {
                    int choiceIdx = i;
                    var ch = card.Choices[i];
                    bool canClick = isPreviewMode || string.IsNullOrEmpty(ch.DisabledReason);
                    choices.Add(new ChoiceSpec
                    {
                        Label = ch.Label,
                        Caption = canClick ? ch.Caption : BlockedNote(ch.Label, ch.DisabledReason),
                        IsPrimary = ch.IsPrimary,
                        Interactable = canClick,
                        OnClick = () => ResolveStoryTurningPointChoice(col, choiceIdx)
                    });
                }
            }
        }

        void ResolveStoryTurningPointChoice(MainGameColony col, int choice)
        {
            if (col == null) { CloseModal(releaseClock: true); return; }
            if (!col.ResolveStoryEvent(choice, out string msg))
            {
                KeepOrCloseAfterFailure(col, "Story choice", msg);
                return;
            }
            col.CompleteOpenDecisionWindow(deferred: false);
            CloseModal(releaseClock: true);
        }

        void BuildNarrativeMissionContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            string id = entry != null && !string.IsNullOrEmpty(entry.narrativeMissionId)
                ? entry.narrativeMissionId
                : (col != null ? col.ActiveNarrativeMissionId : "nar_a1_winter");
            var card = col != null ? col.GetNarrativeMissionCardContent(id) : default;
            artImage.texture = LoadArt(string.IsNullOrEmpty(card.ArtKey) ? "event_art_discovery" : card.ArtKey);
            kickerText.text = MainGameUiText.SanitizeForTmp(string.IsNullOrEmpty(card.Kicker) ? "COLONY MISSION" : card.Kicker);
            titleText.text = MainGameUiText.SanitizeForTmp(string.IsNullOrEmpty(card.Title) ? "COLONY MISSION" : card.Title);
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);
            bodyText.text = MainGameUiText.SanitizeForTmp(card.Body ?? "");
            statusText.text = MainGameUiText.SanitizeForTmp(card.Status ?? "");

            if (card.Choices != null)
            {
                for (int i = 0; i < card.Choices.Count; i++)
                {
                    int choiceIdx = i;
                    var ch = card.Choices[i];
                    int have = col != null ? col.GetStock(MainGameResourceId.Minerals) : 0;
                    bool shortOfMaterials = col != null && ch.MaterialCost > 0 && have < ch.MaterialCost;
                    bool canClick = !shortOfMaterials && (isPreviewMode || string.IsNullOrEmpty(ch.DisabledReason));
                    choices.Add(new ChoiceSpec
                    {
                        Label = ch.Label,
                        Caption = shortOfMaterials ? $"Need {ch.MaterialCost} Mat, have {have}"
                            : canClick ? ch.Caption : BlockedNote(ch.Label, ch.DisabledReason),
                        IsPrimary = ch.IsPrimary && canClick,
                        Interactable = canClick,
                        KeepDisabledVisible = shortOfMaterials,
                        OnClick = () => ResolveNarrativeMissionChoice(col, id, choiceIdx)
                    });
                }
            }
        }

        void ResolveNarrativeMissionChoice(MainGameColony col, string missionId, int choice)
        {
            if (col == null) { CloseModal(releaseClock: true); return; }
            if (!col.ResolveNarrativeMissionChoice(missionId, choice, out string msg))
            {
                KeepOrCloseAfterFailure(col, "Mission choice", msg);
                return;
            }
            if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
            col.CompleteOpenDecisionWindow(deferred: false);
            CloseModal(releaseClock: true);
        }

        // M92: Post-Keep-Playing colonist petition card.
        void BuildColonistPetitionContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            var id = (col != null && col.ActivePetition != MainGamePetitionId.None)
                ? col.ActivePetition
                : MainGamePetitionId.ScienceLabFunding;
            string petitioner = col != null ? col.ActivePetitionerName : "Dr. Priya Nair";
            int loyalty = col != null ? col.PetitionLoyaltyShift : 0;
            MainGameColony.GetPetitionText(id, petitioner, out string title, out string faction, out string body,
                out string gLabel, out string gCap, out string cLabel, out string cCap, out string dLabel, out string dCap);

            string quietStatus = "";
            if (!isPreviewMode && col != null && col.QuietSideCard(out string helps, out string reward, out string expiry))
            {
                body += "\n" + helps;
                gCap += $" Side mission: {reward}.";
                quietStatus = $"Answer within {MainGameColony.FormatEventCountdown(entry.deadlineHoursLeft)} or {expiry}  ·  ";
            }
            artImage.texture = LoadArt("event_art_colonists");
            kickerText.text = MainGameUiText.SanitizeForTmp(faction);
            titleText.text = MainGameUiText.SanitizeForTmp(title);
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);
            bodyText.text = MainGameUiText.SanitizeForTmp(body);
            string loyaltyStr = loyalty >= 0 ? $"+{loyalty}" : loyalty.ToString();
            statusText.text = MainGameUiText.SanitizeForTmp(
                quietStatus + $"Petitioner: {petitioner}  ·  Crew Loyalty Shift: {loyaltyStr}  ·  Satisfaction: {(col != null ? col.Satisfaction : 74)}  ·  Faith: {(col != null ? col.Faith : 68)}");

            string gWhy = "", cWhy = "";
            bool canGrant = isPreviewMode || col == null || col.CanAffordPetitionChoice(id, 0, out gWhy);
            bool canComp = isPreviewMode || col == null || col.CanAffordPetitionChoice(id, 1, out cWhy);
            choices.Add(new ChoiceSpec
            {
                Label = gLabel,
                Caption = canGrant ? gCap : BlockedNote(gLabel, gWhy),
                Interactable = canGrant,
                IsPrimary = true,
                OnClick = () => ResolvePetitionChoice(col, 0)
            });
            choices.Add(new ChoiceSpec
            {
                Label = cLabel,
                Caption = canComp ? cCap : BlockedNote(cLabel, cWhy),
                Interactable = canComp,
                IsPrimary = false,
                OnClick = () => ResolvePetitionChoice(col, 1)
            });
            choices.Add(new ChoiceSpec
            {
                Label = dLabel,
                Caption = dCap,
                Interactable = true,
                IsDeferWarning = true,
                OnClick = () => ResolvePetitionChoice(col, 2)
            });
        }

        void ResolvePetitionChoice(MainGameColony col, int choice)
        {
            if (col == null) { CloseModal(releaseClock: true); return; }
            int site = currentEntry != null ? currentEntry.siteIndex : col.ActiveCampIndex;
            if (col.ResolveColonistPetition(choice, site, out string msg) && !string.IsNullOrEmpty(msg))
                MainGameHUD.Instance?.PrependNote(msg);
            col.CompleteOpenDecisionWindow(deferred: false);
            CloseModal(releaseClock: true);
        }

        void BuildBreakdownContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            artImage.texture = LoadArt("event_art_dust_storm");
            kickerText.text = "BREAKDOWN";
            string bname = isPreviewMode || col == null ? "Kilopower Unit" : col.BreakdownBuildingName(entry);
            int hours = isPreviewMode || col == null ? 16 : col.BreakdownRepairHours(entry);
            titleText.text = MainGameUiText.SanitizeForTmp($"{bname.ToUpperInvariant()} BROKE DOWN");
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);
            bodyText.text = MainGameUiText.SanitizeForTmp(
                $"Commander, the {bname} has broken down and is offline. The crew can repair it properly, but that takes people away from other work.\n\n"
                + "We can also jury-rig a bypass to get it running again right away, at reduced output, until it is properly repaired.");
            statusText.text = MainGameUiText.SanitizeForTmp($"Offline  ·  Full repair: {hours} crew-hours  ·  Jury-rig: back online now at 50% output");

            choices.Add(new ChoiceSpec
            {
                Label = "SEND CREW FOR A FULL REPAIR",
                Caption = $"Approves the repair. A crew fixes it ({hours} crew-hours) and it comes back at full output.",
                Interactable = true,
                IsPrimary = true,
                OnClick = () =>
                {
                    if (col != null)
                    {
                        col.ChooseBreakdownFullRepair(out string msg);
                        if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
                    }
                    CloseModal(releaseClock: true);
                }
            });
            choices.Add(new ChoiceSpec
            {
                Label = "JURY-RIG A BYPASS",
                Caption = "Back online right away at 50% output, no crew needed now. Approve the full repair later from the building.",
                Interactable = true,
                OnClick = () =>
                {
                    if (col != null)
                    {
                        col.ChooseBreakdownBypass(out string msg);
                        if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
                    }
                    CloseModal(releaseClock: true);
                }
            });
            choices.Add(new ChoiceSpec
            {
                Label = "LEAVE IT OFFLINE FOR NOW",
                Caption = "Keeps your crew free for other work. It stays offline until you approve the repair.",
                Interactable = true,
                IsDeferWarning = true,
                OnClick = () =>
                {
                    if (col != null)
                    {
                        col.ChooseBreakdownLeaveOffline(out string msg);
                        if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
                    }
                    CloseModal(releaseClock: true);
                }
            });
        }

        void BuildDiscoveryContent(MainGameColony col, MainGameDecisionWindowEntry entry, string siteName, List<ChoiceSpec> choices)
        {
            artImage.texture = LoadArt("event_art_discovery");
            kickerText.text = "SCIENTIFIC DISCOVERY";

            var rId = entry.ResearchId != MainGameResearchId.None ? entry.ResearchId : MainGameResearchId.SmallNuclearReactor;
            var node = MainGameTechTree.Get(rId);
            string techName = node != null ? node.Name : MainGameResearch.DisplayName(rId);
            string techSummary = node != null && !string.IsNullOrEmpty(node.What)
                ? node.What
                : "New Martian engineering protocols are ready for deployment across all colony sites.";

            titleText.text = MainGameUiText.SanitizeForTmp(techName.ToUpperInvariant());
            siteText.text = MainGameUiText.SanitizeForTmp(siteName);

            MainGameBuildingId firstUnlockedBuilding = MainGameBuildingId.None;
            var unlockNames = new List<string>();
            if (node != null && node.Unlocks != null)
            {
                for (int i = 0; i < node.Unlocks.Length; i++)
                {
                    var b = node.Unlocks[i];
                    if (firstUnlockedBuilding == MainGameBuildingId.None) firstUnlockedBuilding = b;
                    unlockNames.Add(MainGameData.Get(b).DisplayName);
                }
            }
            string unlockSummary = unlockNames.Count > 0 ? string.Join(", ", unlockNames) : techName;

            bodyText.text = MainGameUiText.SanitizeForTmp(
                $"Breakthrough in the Science Lab, Commander! Our research team has completed {techName}: {techSummary}\n\n"
                + (unlockNames.Count > 0
                    ? $"The blueprint for {unlockSummary} is now unlocked and available in your colony deck."
                    : "This discovery is now active across every founded colony site on Mars."));

            statusText.text = MainGameUiText.SanitizeForTmp($"Research complete  ·  Unlocked: {unlockSummary}");

            if (firstUnlockedBuilding != MainGameBuildingId.None)
            {
                string bName = MainGameData.Get(firstUnlockedBuilding).DisplayName;
                string searchName = CardSearchNameFor(firstUnlockedBuilding, bName);
                bool canPlay = isPreviewMode || (col != null && col.CanStartBuildingCardFromEvent(firstUnlockedBuilding, searchName, out _));
                string whyNot = "";
                if (!isPreviewMode && col != null && !canPlay)
                    col.CanStartBuildingCardFromEvent(firstUnlockedBuilding, searchName, out whyNot);

                choices.Add(new ChoiceSpec
                {
                    Label = $"BUILD {bName.ToUpperInvariant()}",
                    Caption = canPlay ? $"Selects the newly unlocked {bName} card from your hand." : whyNot,
                    Interactable = canPlay,
                    IsPrimary = true,
                    BuildId = firstUnlockedBuilding,
                    BuildName = bName,
                    OnClick = () => ExecuteCardChoice(col, searchName, bName, firstUnlockedBuilding)
                });
            }

            choices.Add(new ChoiceSpec
            {
                Label = "CHOOSE NEXT RESEARCH PROJECT",
                Caption = "Opens the Research screen to pick your next Science Lab project.",
                Interactable = isPreviewMode || (col != null && col.HudResearchShown),
                QuietHide = true,
                IsPrimary = firstUnlockedBuilding == MainGameBuildingId.None,
                OnClick = () => OpenResearchForEvent(col, false)
            });

            choices.Add(new ChoiceSpec
            {
                Label = "CONTINUE OPERATIONS",
                Caption = "Return to colony command and deploy this breakthrough when ready.",
                IsDismiss = true,
                Interactable = true,
                OnClick = () =>
                {
                    col?.CompleteOpenDecisionWindow(deferred: false);
                    CloseModal(releaseClock: true);
                }
            });
        }

        static string CardSearchNameFor(MainGameBuildingId id, string fallback) => id switch
        {
            MainGameBuildingId.Kilopower => "Kilopower",
            MainGameBuildingId.Solar => "Solar Array",
            MainGameBuildingId.WindTurbine => "Windmill",
            MainGameBuildingId.SmallReactor => "Small Nuclear Reactor",
            MainGameBuildingId.ColonyReactor => "Colony Reactor",
            MainGameBuildingId.Greenhouse => "Greenhouse",
            MainGameBuildingId.WasteRecycler => "Waste Recycler",
            MainGameBuildingId.Habitat => "Habitat",
            _ => fallback
        };

        void OpenStarshipForEvent(MainGameColony col)
        {
            bool remote = col != null && currentEntry != null && currentEntry.siteIndex != col.ActiveCampIndex;
            if (remote)
            {
                pendingSite = currentEntry.siteIndex;
                pendingStarship = true;
                pendingCardSearch = null;
                pendingSince = Time.unscaledTime;
            }
            col?.CompleteOpenDecisionWindow(deferred: false);
            CloseModal(releaseClock: true);
            if (remote)
            {
                EnsureEventSiteInView(col, out _);
                return;
            }
            ReturnToCampView();
            MainGameStarshipInteriorUI.Open();
            if (!MainGameStarshipInteriorUI.IsOpen && !MainGameShipView3D.IsOpen) ReportFailure("Starship", "The Starship can't be opened right now.");
        }

        void ExecuteCardChoice(MainGameColony col, string cardSearchName, string displayName, MainGameBuildingId id = MainGameBuildingId.None)
        {
            bool fromRouting = routingWindowOpen;
            bool remote = !fromRouting && col != null && currentEntry != null && currentEntry.siteIndex != col.ActiveCampIndex;
            if (id == MainGameBuildingId.None) id = BuildingIdForSearch(cardSearchName);
            if (remote)
            {
                pendingSite = currentEntry.siteIndex;
                pendingCardSearch = cardSearchName;
                pendingCardDisplay = displayName;
                pendingStarship = false;
                pendingSince = Time.unscaledTime;
            }
            if (fromRouting) CloseRoutingWindow();
            else
            {
                col?.CompleteOpenDecisionWindow(deferred: false);
                CloseModal(releaseClock: true);
            }
            if (remote)
            {
                // Build the card at the event's camp, not the camp in view.
                EnsureEventSiteInView(col, out _);
                return;
            }
            ReturnToCampView();
            bool ok = BottomBarActionsUI.AdvisorPlayBuildingCard(cardSearchName, id);
            if (!ok)
            {
                BottomBarActionsUI.CanPlayHandCard(cardSearchName, id, out string why);
                ReportFailure(displayName, string.IsNullOrEmpty(why) ? $"The {displayName} card can't be placed right now." : why);
            }
        }

        void ApplyChoices(MainGameEventWindowStyle style, Color accent, List<ChoiceSpec> choices)
        {
            bool light = style == MainGameEventWindowStyle.LightDispatch;

            for (int i = 0; i < choiceBlocks.Length; i++)
            {
                bool active = i < choices.Count;
                choiceBlocks[i].SetActive(active);
                if (!active)
                {
                    choiceActions[i] = null;
                    continue;
                }

                var c = choices[i];
                choiceActions[i] = c.KeepDisabledVisible && !c.Interactable ? null : c.OnClick;
                choiceButtons[i].interactable = c.Interactable;
                choiceLabels[i].text = MainGameUiText.SanitizeForTmp($"—  {c.Label}  —");
                choiceCaptions[i].text = MainGameUiText.SanitizeForTmp(c.Caption ?? "");

                if (light)
                {
                    choiceBgImgs[i].color = c.IsPrimary ? LightBtnPrimary : LightBtnSecondary;
                    choiceBorderImgs[i].color = c.IsPrimary ? LightBtnPrimary : LightBtnBorder;
                    choiceLabels[i].color = c.IsPrimary ? Color.white : LightTitleText;
                    choiceCaptions[i].color = c.IsDeferWarning ? CaptionWarnLight : (c.IsPrimary ? CaptionPrimaryLight : CaptionSecondaryLight);
                }
                else
                {
                    choiceBgImgs[i].color = c.IsPrimary ? DarkBtnPrimary : (c.IsDeferWarning ? DarkBtnDefer : DarkBtnSecondary);
                    choiceBorderImgs[i].color = c.IsPrimary ? accent : DarkBtnBorder;
                    choiceLabels[i].color = Color.white;
                    choiceCaptions[i].color = c.IsDeferWarning ? CaptionWarnDark : (c.IsPrimary ? CaptionPrimaryDark : CaptionSecondaryDark);
                }

                if (!c.Interactable)
                {
                    choiceBgImgs[i].color = light ? new Color(0.75f, 0.75f, 0.78f, 0.40f) : new Color(0.20f, 0.22f, 0.26f, 0.55f);
                    choiceBorderImgs[i].color = light ? new Color(0.60f, 0.60f, 0.64f, 0.45f) : new Color(0.32f, 0.35f, 0.40f, 0.55f);
                    var lc = choiceLabels[i].color;
                    choiceLabels[i].color = new Color(lc.r, lc.g, lc.b, 0.48f);
                    choiceCaptions[i].color = light ? CaptionSecondaryLight : CaptionSecondaryDark;
                }
            }
            FitDecisionLayout(Mathf.Min(choices.Count, choiceBlocks.Length));
        }

        // HGW-407 pass 3: size every row to its own text so the body never runs under the status strip and each
        // caption sits below its own button. The artwork gives up height first, then the whole card scales to fit.
        static void SetRowHeight(Component c, float h)
        {
            var le = c.GetComponent<LayoutElement>();
            if (le == null) return;
            le.minHeight = h;
            le.preferredHeight = h;
            le.flexibleHeight = 0f;
        }

        static float TextHeight(TextMeshProUGUI t, float width)
        {
            if (t == null || string.IsNullOrEmpty(t.text)) return 0f;
            return Mathf.Ceil(t.GetPreferredValues(t.text, width, 0f).y);
        }

        void FitDecisionLayout(int count)
        {
            if (cardBorderImg == null || bodyText == null) return;
            var borderRt = cardBorderImg.rectTransform;
            var contentRt = (RectTransform)bodyText.transform.parent;
            var canvasRt = (RectTransform)canvas.transform;
            float viewH = canvasRt.rect.height > 100f ? canvasRt.rect.height : 720f;
            float maxH = Mathf.Min(700f, viewH - 20f);
            const float cardW = 500f;
            const float innerW = cardW - 2f - 56f;

            float total = 0f;
            int rows = 0;
            void Row(Component c, float h) { SetRowHeight(c, h); total += h; rows++; }

            Row(kickerText, 16f);
            Row(titleText, 28f);
            Row(siteText, 16f);
            Row(dividerImg, 1f);
            float bodyH = TextHeight(bodyText, innerW) + 4f;
            if (campTroubleLayout) bodyH = Mathf.Max(bodyH, 60f);
            Row(bodyText, bodyH);
            statusText.textWrappingMode = TextWrappingModes.Normal;
            Row(statusBgImg, Mathf.Max(30f, TextHeight(statusText, innerW - 18f) + 10f));
            var spacer = contentRt.Find("Spacer");
            if (spacer != null) Row(spacer, 2f);

            float btnH = count > 3 ? 30f : 34f;
            for (int i = 0; i < count; i++)
            {
                var lbl = choiceLabels[i];
                lbl.enableAutoSizing = true;
                lbl.fontSizeMin = 9f;
                lbl.fontSizeMax = 12.5f;
                lbl.textWrappingMode = TextWrappingModes.NoWrap;
                SetRowHeight(choiceBorderImgs[i], btnH);
                var cap = choiceCaptions[i];
                cap.alignment = TextAlignmentOptions.Top;
                float capH = TextHeight(cap, innerW) + 2f;
                SetRowHeight(cap, capH);
                Row(choiceBlocks[i].transform, btnH + 3f + capH);
            }
            total += Mathf.Max(0, rows - 1) * 5f + 16f;

            float artH = Mathf.Clamp(maxH - total, 96f, 206f);
            var artRt = artImage.rectTransform;
            artRt.sizeDelta = new Vector2(0f, artH);
            float vis = artH / 206f;
            artImage.uvRect = new Rect(0f, (1f - vis) * 0.6f, 1f, vis);
            contentRt.offsetMax = new Vector2(-28f, -(artH + 6f));

            float cardH = Mathf.Max(360f, artH + total);
            borderRt.sizeDelta = new Vector2(cardW, cardH);
            float scale = Mathf.Min(1f, maxH / cardH);
            borderRt.localScale = new Vector3(scale, scale, 1f);
        }

        // ── Visual Verification Preview API (read-only UI preview for Play-mode screenshots) ──

        public void PreviewWindowForScreenshot(MainGameEventCardKind kind, string siteName = "Landing Basin", float deadlineHours = 72f, MainGameResearchId researchId = MainGameResearchId.SmallNuclearReactor)
        {
            isPreviewMode = true;
            if (remoteBannerRoot != null) remoteBannerRoot.SetActive(false);
            var entry = new MainGameDecisionWindowEntry
            {
                kind = (int)kind,
                siteIndex = 0,
                siteName = siteName,
                researchId = (int)researchId,
                hasDeadline = kind != MainGameEventCardKind.ScientificDiscovery,
                deadlineHoursLeft = deadlineHours,
                priority = kind == MainGameEventCardKind.ColonistsOnTheWay ? 2 : (kind == MainGameEventCardKind.ScientificDiscovery ? 1 : 0)
            };
            currentEntry = entry;
            modalRoot.SetActive(true);
            RefreshOpenWindow(MainGameController.Instance?.Colony, entry);
        }

        public void PreviewRemoteAlertForScreenshot(string siteName = "Tharsis Highlands", MainGameEventCardKind kind = MainGameEventCardKind.Hunger, float deadlineHours = 62f)
        {
            isPreviewMode = true;
            if (modalRoot != null) modalRoot.SetActive(false);
            shownRemoteCrisis = new MainGameDecisionWindowEntry
            {
                kind = (int)kind,
                siteIndex = 3,
                siteName = siteName,
                hasDeadline = true,
                deadlineHoursLeft = deadlineHours
            };
            remoteAccentImg.color = AccentForKind(kind);
            remoteTitleText.color = AccentForKind(kind);
            remoteTitleText.text = MainGameUiText.SanitizeForTmp($"CRISIS AT {siteName.ToUpperInvariant()} — PEOPLE ARE HUNGRY");
            remoteSubText.text = MainGameUiText.SanitizeForTmp($"Deadline running in real time: {MainGameColony.FormatEventCountdown(deadlineHours)} remaining");
            remoteGoLabel.text = MainGameUiText.SanitizeForTmp("JUMP TO " + siteName.ToUpperInvariant());
            remoteBannerRoot.SetActive(true);
        }

        public void EndScreenshotPreview()
        {
            isPreviewMode = false;
            CloseModal(releaseClock: false);
            if (remoteBannerRoot != null) remoteBannerRoot.SetActive(false);
        }
    }
}

