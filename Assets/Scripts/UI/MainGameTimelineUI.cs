using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// Card-populated forward-only timeline as a full-width bottom scrubber (video-editor style).
    /// Hold the left mouse on the bar and time runs toward the cursor at the HOLD SPEED picked on the strip
    /// (1x/10x/100x/1000x); release stops it. Never snaps, never rewinds (PK 'Time bar hold-to-run', t271u).
    /// Mara week reports are clickable audio marks.
    /// </summary>
    public partial class MainGameTimelineUI : MonoBehaviour
    {
        RectTransform root;
        RectTransform weekRow;
        RectTransform jobRow;
        RectTransform playheadRt;
        Image playheadStem;
        Image playheadHead;
        Image playheadHit;
        TextMeshProUGUI playheadLabel;
        TextMeshProUGUI jobLabel;
        readonly List<MainGameTimeline.Mark> marks = new(16);
        readonly Dictionary<string, Button> jobButtons = new();
        readonly List<string> stale = new(8);
        string lastJobFingerprint = "";
        double spanStart;
        double spanEnd;
        // Scrolling window (Brian t408u, 2026-12-11): the bar scrolls so NOW never gets closer to the right end than
        // 1 - WindowPinFrac of the bar. Before NOW reaches that point the window is the old week 0..1 view. While a hold is
        // in progress the window stays put (the target under the cursor never slides away); on release it eases forward.
        const float WindowPinFrac = 0.6f;
        const float WindowMaxFrac = 0.85f;
        double winStart;
        bool winInit;
        MainGameColony cachedColony;
        MainGameTimeLapse cachedClock;
        bool holding;
        bool holdRan;
        double holdTargetAbs = -1;
        Vector2 holdPointer;
        Camera holdCam;
        RectTransform targetRt;
        Image targetStem;
        TextMeshProUGUI targetLabel;
        RectTransform travelRt;
        readonly Dictionary<MainGameTimeLapse.Speed, Button> speedButtons = new();
        readonly Dictionary<string, double> markTimes = new();

        // Minimal auto-hide timeline (Brian 2026-12-21: "make the timeline auto-hide when the cursor is not over it and
        // put it into minimal mode so that its just a thin line"). Idle: the strip shrinks to a thin line at the bottom
        // edge (track + playhead tick + small event ticks). Moving the cursor to the bottom edge (about 30 px zone)
        // expands the full strip with hint and HOLD SPEED row; leaving it collapses again after a short grace delay.
        // Holding / scrubbing the bar keeps it expanded. Layout of cards etc. still uses the full TimelineStripHeight.
        public static float MinimalHeight => MainGameUiLayout.ObjectiveUnderCardsHeight; // t1485u: same height as the DO THIS bar (44)
        const float MinimalHoverZone = 48f; // covers the whole 44-unit minimal bar
        const float MinimalLeaveGrace = 0.25f;
        public static bool MinimalActive { get; private set; }
        const float MinimalAnimSpeed = 700f; // px/s: ~0.15 s between the thin line and the full strip
        float visualHeight = MainGameUiLayout.TimelineStripHeight;
        /// <summary>Live on-screen timeline height (canvas units): smoothly slides between MinimalHeight and TimelineStripHeight.
        /// Bottom-docked HUD (cards, DO THIS line, lower-right cluster, Status pill) follows this (Brian 2026-12-21, t1484u).</summary>
        public static float CurrentVisualHeight { get; private set; } = MainGameUiLayout.TimelineStripHeight;
        Image chromeImg;
        RectTransform speedRowRt;
        RectTransform minimalSpeedRowRt;
        readonly Dictionary<MainGameTimeLapse.Speed, Button> minimalSpeedButtons = new();
        RectTransform timeSkipRowRt;
        readonly List<Button> timeSkipButtons = new();
        // HGW-403: Simple Ages I-V colony bar: Pause / 1x (colony runs at 1x real time) + OPEN GLOBE (M).
        GameObject buildModeBar;
        TextMeshProUGUI buildModeStatusText;
        TextMeshProUGUI buildModeGlobeBtnLabel;
        // HGW-403: simple Pause / 1x toggle for the Ages I-V colony clock.
        Image buildModePauseImg, buildModeRunImg;
        TextMeshProUGUI buildModePauseLabel, buildModeRunLabel;
        const float TimeSkipRowWidth = 286f;
        RectTransform hoverZone;
        RectMask2D minimalMask;
        readonly List<GameObject> minimalTicks = new(16);
        bool minimal;
        bool minimalInit;
        float lastOverTime = -10f;
        static Sprite tickSprite;
        RectTransform minimalTrack;

        /// <summary>Speed a timeline hold runs the clock at (picked on the strip's HOLD SPEED row).</summary>
        /// <summary>
        /// Default hold speed (Brian t495u, 2026-12-12): 10x, so holding the bar lets you watch the Survey Team walk out
        /// (a 5-hex walk takes ~5.4 s). 100x, 1000x, 10,000x and 100,000x stay one click away on the strip.
        /// </summary>
        public const MainGameTimeLapse.Speed DefaultRunSpeed = MainGameTimeLapse.Speed.Fast;
        public static MainGameTimeLapse.Speed RunSpeed { get; private set; } = DefaultRunSpeed;
        public static readonly MainGameTimeLapse.Speed[] RunSpeeds =
        {
            MainGameTimeLapse.Speed.Normal, MainGameTimeLapse.Speed.Fast,
            MainGameTimeLapse.Speed.Faster, MainGameTimeLapse.Speed.Fastest,
            MainGameTimeLapse.Speed.Warp, MainGameTimeLapse.Speed.Hyper,
        };
        public bool Holding => holding;
        public double HoldTargetAbsolute => holdTargetAbs;
        public RectTransform GuideRect => root;
        /// <summary>HGW-407 pass 3: the 1000x button on the minimal speed row.</summary>
        public RectTransform GuideFastForwardRect =>
            minimalSpeedButtons.TryGetValue(MainGameTimeLapse.Speed.Fastest, out var b) && b != null && b.gameObject.activeInHierarchy
                ? (RectTransform)b.transform : null;

        /// <summary>HGW-400/403: the Ages I-V "OPEN GLOBE (M)" button, or null when the simple colony bar is hidden.</summary>
        public RectTransform GuideAdvanceTimeOnGlobeRect =>
            buildModeGlobeBtnLabel != null && buildModeGlobeBtnLabel.gameObject.activeInHierarchy
                ? buildModeGlobeBtnLabel.transform.parent as RectTransform
                : null;

        public static MainGameTimelineUI Build(Transform hudRoot)
        {
            var go = new GameObject("ColonyTimeline");
            go.transform.SetParent(hudRoot, false);
            var ui = go.AddComponent<MainGameTimelineUI>();
            ui.BuildInternal();
            // HGW-413: Colony bottom time bar removed completely (Pause toggle moved to top clock; OPEN GLOBE stays bottom-right).
            CurrentVisualHeight = 0f;
            BuildBarOverhang = 0f;
            MinimalActive = false;
            var hz = hudRoot.Find("TimelineHoverZone");
            if (hz != null) hz.gameObject.SetActive(false);
            go.SetActive(false);
            return ui;
        }

        void BuildInternal()
        {
            root = gameObject.AddComponent<RectTransform>();
            root.anchorMin = new Vector2(0f, 0f);
            root.anchorMax = new Vector2(1f, 0f);
            root.pivot = new Vector2(0.5f, 0f);
            root.anchoredPosition = Vector2.zero;
            root.sizeDelta = new Vector2(0f, MainGameUiLayout.TimelineStripHeight);
            root.offsetMin = new Vector2(8f, root.offsetMin.y);
            root.offsetMax = new Vector2(-8f, root.offsetMax.y);

            var chrome = gameObject.AddComponent<Image>();
            chromeImg = chrome;
            chrome.color = new Color(0.04f, 0.06f, 0.09f, 0.94f);
            // The whole strip is a UI hit area (2026-12-12): gaps between the rows and the hint/speed row used to let
            // clicks fall through to the world, so clicking the timebar over the Starship opened Enter Ship.
            chrome.raycastTarget = true;

            // 2026-12-18 taller strip (112): bottom stamp band 4..26, event-chip area 28..84 (three 18 px lanes),
            // hint / HOLD SPEED row 86..110.
            weekRow = MakeRow("WeekRow", 4f, 22f, new Color(0.08f, 0.12f, 0.16f, 0.95f));
            jobRow = MakeRow("JobRow", 28f, 56f, new Color(0.06f, 0.09f, 0.12f, 0.96f));
            WireScrubSurface(weekRow.gameObject);
            WireScrubSurface(jobRow.gameObject);
            WireScrubSurface(gameObject); // hold on the strip background works like the rows

            BuildPlayhead();
            BuildTargetMarker();
            BuildSpeedRow();
            speedRowRt = root.Find("HoldSpeedRow") as RectTransform;
            BuildMinimalSpeedRow();
            BuildTimeSkipRow();
            minimalMask = gameObject.AddComponent<RectMask2D>();
            minimalMask.enabled = false;
            // Invisible hover strip along the bottom edge: wakes the minimal timeline even where the thin line is not hit.
            var hz = new GameObject("TimelineHoverZone", typeof(RectTransform), typeof(Image));
            hz.transform.SetParent(root.parent, false);
            hoverZone = (RectTransform)hz.transform;
            hoverZone.anchorMin = new Vector2(0f, 0f);
            hoverZone.anchorMax = new Vector2(1f, 0f);
            hoverZone.pivot = new Vector2(0.5f, 0f);
            hoverZone.anchoredPosition = Vector2.zero;
            hoverZone.sizeDelta = new Vector2(0f, MinimalHoverZone);
            var hzImg = hz.GetComponent<Image>();
            hzImg.color = new Color(0f, 0f, 0f, 0f);
            hzImg.raycastTarget = true;
            hz.transform.SetSiblingIndex(root.GetSiblingIndex());

            var labelGo = new GameObject("JobHint");
            labelGo.transform.SetParent(root, false);
            jobLabel = labelGo.AddComponent<TextMeshProUGUI>();
            jobLabel.fontSize = 19f; // readability (t769u); 2026-12-18 bigger
            jobLabel.fontStyle = FontStyles.Bold;
            jobLabel.color = new Color(0.95f, 0.97f, 1f, 1f);
            jobLabel.raycastTarget = false;
            jobLabel.alignment = TextAlignmentOptions.Left;
            jobLabel.text = MainGameUiText.SanitizeForTmp(IdleHint(null));
            var lrt = jobLabel.rectTransform;
            lrt.anchorMin = new Vector2(0f, 1f);
            lrt.anchorMax = new Vector2(1f, 1f);
            lrt.pivot = new Vector2(0f, 1f);
            lrt.anchoredPosition = new Vector2(8f, -3f);
            lrt.sizeDelta = new Vector2(-16f - SpeedRowWidth - 12f, 25f);
        }

        void BuildPlayhead()
        {
            var phGo = new GameObject("Playhead");
            phGo.transform.SetParent(root, false);
            playheadRt = phGo.AddComponent<RectTransform>();
            playheadRt.anchorMin = new Vector2(0f, 0f);
            playheadRt.anchorMax = new Vector2(0f, 1f);
            playheadRt.pivot = new Vector2(0.5f, 0.5f);
            playheadRt.sizeDelta = new Vector2(28f, -2f);
            playheadRt.anchoredPosition = Vector2.zero;

            playheadHit = phGo.AddComponent<Image>();
            playheadHit.color = new Color(1f, 1f, 1f, 0.01f);
            playheadHit.raycastTarget = false; // the bar under it takes the hold

            var stemGo = new GameObject("Stem");
            stemGo.transform.SetParent(phGo.transform, false);
            playheadStem = stemGo.AddComponent<Image>();
            playheadStem.color = new Color(1f, 0.82f, 0.2f, 1f);
            playheadStem.raycastTarget = false;
            var stemRt = playheadStem.rectTransform;
            stemRt.anchorMin = new Vector2(0.5f, 0f);
            stemRt.anchorMax = new Vector2(0.5f, 1f);
            stemRt.pivot = new Vector2(0.5f, 0.5f);
            stemRt.sizeDelta = new Vector2(3f, -10f);
            stemRt.anchoredPosition = new Vector2(0f, -2f);

            var headGo = new GameObject("Head");
            headGo.transform.SetParent(phGo.transform, false);
            playheadHead = headGo.AddComponent<Image>();
            playheadHead.color = new Color(1f, 0.88f, 0.25f, 1f);
            playheadHead.raycastTarget = false;
            var headRt = playheadHead.rectTransform;
            headRt.anchorMin = new Vector2(0.5f, 1f);
            headRt.anchorMax = new Vector2(0.5f, 1f);
            headRt.pivot = new Vector2(0.5f, 1f);
            headRt.anchoredPosition = new Vector2(0f, -1f);
            headRt.sizeDelta = new Vector2(12f, 10f);
            headGo.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            var nowGo = new GameObject("NowLabel");
            nowGo.transform.SetParent(phGo.transform, false);
            playheadLabel = nowGo.AddComponent<TextMeshProUGUI>();
            playheadLabel.fontSize = 17f; // readability (t769u); 2026-12-18 bigger
            playheadLabel.fontStyle = FontStyles.Bold;
            playheadLabel.color = new Color(1f, 0.92f, 0.45f, 1f);
            playheadLabel.alignment = TextAlignmentOptions.Center;
            playheadLabel.raycastTarget = false;
            playheadLabel.text = MainGameUiText.SanitizeForTmp("NOW");
            var nrt = playheadLabel.rectTransform;
            nrt.anchorMin = new Vector2(0.5f, 0f);
            nrt.anchorMax = new Vector2(0.5f, 0f);
            nrt.pivot = new Vector2(0f, 0.5f);
            // 2026-12-18: the now stamp sits centred under the playhead in the bottom stamp band, clear of the event chips.
            nrt.pivot = new Vector2(0.5f, 0.5f);
            nrt.anchoredPosition = new Vector2(0f, 15f);
            nrt.sizeDelta = new Vector2(110f, 21f);
            playheadLabel.outlineWidth = 0.2f;
            playheadLabel.outlineColor = new Color(0f, 0.02f, 0.05f, 1f);

            WireScrubSurface(phGo);
        }

        const float SpeedRowWidth = 468f; // 6 buttons (t281u added 10,000x / 100,000x)
        float holdMessageUntil;

        static string IdleHint(string nearest) => nearest != null
            ? $"Hold the bar to run time ({SpeedText(RunSpeed)})  -  Next: {nearest}"
            : $"Hold the bar to run time ({SpeedText(RunSpeed)})";

        public static string SpeedText(MainGameTimeLapse.Speed sp) => sp switch
        {
            MainGameTimeLapse.Speed.Normal => "1x",
            MainGameTimeLapse.Speed.Slow => "1x",
            MainGameTimeLapse.Speed.Fast => "10x",
            MainGameTimeLapse.Speed.Faster => "100x",
            MainGameTimeLapse.Speed.Fastest => "1000x",
            MainGameTimeLapse.Speed.Warp => "10,000x",
            _ => "100,000x",
        };

        void BuildSpeedRow()
        {
            var row = new GameObject("HoldSpeedRow");
            row.transform.SetParent(root, false);
            var rrt = row.AddComponent<RectTransform>();
            rrt.anchorMin = rrt.anchorMax = new Vector2(1f, 1f);
            rrt.pivot = new Vector2(1f, 1f);
            rrt.anchoredPosition = new Vector2(-8f, -3f);
            rrt.sizeDelta = new Vector2(SpeedRowWidth, 24f);

            var capGo = new GameObject("HoldSpeedCaption");
            capGo.transform.SetParent(row.transform, false);
            var cap = capGo.AddComponent<TextMeshProUGUI>();
            cap.fontSize = 16f; // readability (t769u); 2026-12-18 bigger
            cap.fontStyle = FontStyles.Bold;
            cap.color = new Color(0.95f, 0.97f, 1f, 1f);
            cap.alignment = TextAlignmentOptions.Right;
            cap.raycastTarget = false;
            cap.text = MainGameUiText.SanitizeForTmp("HOLD SPEED");
            var crt = cap.rectTransform;
            crt.anchorMin = new Vector2(0f, 0f);
            crt.anchorMax = new Vector2(0f, 1f);
            crt.pivot = new Vector2(0f, 0.5f);
            crt.anchoredPosition = Vector2.zero;
            crt.sizeDelta = new Vector2(96f, 0f);

            float x = 102f;
            foreach (var sp in RunSpeeds)
            {
                var go = new GameObject("HoldSpeed_" + SpeedText(sp));
                go.transform.SetParent(row.transform, false);
                var img = go.AddComponent<Image>();
                var btn = go.AddComponent<Button>();
                var rt = img.rectTransform;
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(x, 0f);
                float bw = SpeedText(sp).Length > 6 ? 68f : SpeedText(sp).Length > 5 ? 60f : 50f;
                rt.sizeDelta = new Vector2(bw, 0f);
                x += bw + 4f;

                var tGo = new GameObject("Label");
                tGo.transform.SetParent(go.transform, false);
                var t = tGo.AddComponent<TextMeshProUGUI>();
                t.fontSize = 16f; // readability (t769u); 2026-12-18 bigger
                t.fontStyle = FontStyles.Bold;
                t.alignment = TextAlignmentOptions.Center;
                t.raycastTarget = false;
                t.enableAutoSizing = true;
                t.fontSizeMin = 12f;
                t.fontSizeMax = 16f;
                t.text = SpeedText(sp);
                var trt = t.rectTransform;
                trt.anchorMin = Vector2.zero;
                trt.anchorMax = Vector2.one;
                trt.offsetMin = trt.offsetMax = Vector2.zero;

                var captured = sp;
                btn.onClick.AddListener(() => SelectRunSpeed(captured));
                speedButtons[sp] = btn;
            }
            RefreshSpeedButtons();
        }

        /// <summary>Pick the speed a timeline hold runs at (the strip's HOLD SPEED buttons).</summary>
        public void SelectRunSpeed(MainGameTimeLapse.Speed sp)
        {
            if (System.Array.IndexOf(RunSpeeds, sp) < 0) sp = MainGameTimeLapse.Speed.Normal;
            RunSpeed = sp;
            RefreshSpeedButtons();
            if (jobLabel != null && !holding)
            {
                jobLabel.text = MainGameUiText.SanitizeForTmp(
                    $"Hold speed {SpeedText(sp)}");
                holdMessageUntil = Time.unscaledTime + 3f;
            }
        }

        void RefreshSpeedButtons()
        {
            foreach (var kv in speedButtons)
            {
                if (kv.Value == null) continue;
                bool on = kv.Key == RunSpeed;
                var img = kv.Value.GetComponent<Image>();
                if (img != null)
                    img.color = on ? new Color(1f, 0.74f, 0.22f, 1f) : new Color(0.15f, 0.21f, 0.29f, 0.96f);
                var t = kv.Value.GetComponentInChildren<TextMeshProUGUI>();
                if (t != null) t.color = on ? new Color(0.05f, 0.04f, 0.01f, 1f) : new Color(0.96f, 0.98f, 1f, 1f);
            }
        }

        /// <summary>HGW-364: Compact Pause / 1x / 10x / 100x / 1000x controls that stay accessible even in minimal timeline mode.</summary>
        void BuildMinimalSpeedRow()
        {
            var row = new GameObject("MinimalSpeedRow");
            row.transform.SetParent(root, false);
            minimalSpeedRowRt = row.AddComponent<RectTransform>();
            minimalSpeedRowRt.anchorMin = minimalSpeedRowRt.anchorMax = new Vector2(1f, 0.5f);
            minimalSpeedRowRt.pivot = new Vector2(1f, 0.5f);
            minimalSpeedRowRt.anchoredPosition = new Vector2(-10f, 0f);
            minimalSpeedRowRt.sizeDelta = new Vector2(236f, 26f);

            var specs = new (MainGameTimeLapse.Speed sp, string label, float w)[]
            {
                (MainGameTimeLapse.Speed.Pause, "II", 34f),
                (MainGameTimeLapse.Speed.Normal, "1x", 38f),
                (MainGameTimeLapse.Speed.Fast, "10x", 44f),
                (MainGameTimeLapse.Speed.Faster, "100x", 50f),
                (MainGameTimeLapse.Speed.Fastest, "1000x", 54f),
            };
            float x = 0f;
            minimalSpeedButtons.Clear();
            foreach (var item in specs)
            {
                var go = new GameObject("MinSpeed_" + item.label);
                go.transform.SetParent(row.transform, false);
                var img = go.AddComponent<Image>();
                var btn = go.AddComponent<Button>();
                var rt = img.rectTransform;
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(x, 0f);
                rt.sizeDelta = new Vector2(item.w, 0f);
                x += item.w + 4f;

                var tGo = new GameObject("Label");
                tGo.transform.SetParent(go.transform, false);
                var t = tGo.AddComponent<TextMeshProUGUI>();
                t.fontSize = 14f;
                t.fontStyle = FontStyles.Bold;
                t.alignment = TextAlignmentOptions.Center;
                t.raycastTarget = false;
                t.text = item.label;
                var trt = t.rectTransform;
                trt.anchorMin = Vector2.zero;
                trt.anchorMax = Vector2.one;
                trt.offsetMin = trt.offsetMax = Vector2.zero;

                var captured = item.sp;
                btn.onClick.AddListener(() =>
                {
                    var clk = MainGameTimeLapse.Instance;
                    if (clk == null) return;
                    if (captured == MainGameTimeLapse.Speed.Pause) clk.ManualPause();
                    else clk.SetSpeed(captured);
                    RefreshMinimalSpeedButtons();
                });
                minimalSpeedButtons[item.sp] = btn;
            }
            RefreshMinimalSpeedButtons();
        }

        void RefreshMinimalSpeedButtons()
        {
            var cur = MainGameTimeLapse.Instance != null ? MainGameTimeLapse.Instance.CurrentSpeed : MainGameTimeLapse.Speed.Normal;
            foreach (var kv in minimalSpeedButtons)
            {
                if (kv.Value == null) continue;
                bool on = kv.Key == cur;
                var img = kv.Value.GetComponent<Image>();
                if (img != null)
                    img.color = on ? new Color(1f, 0.74f, 0.22f, 1f) : new Color(0.12f, 0.18f, 0.26f, 0.94f);
                var t = kv.Value.GetComponentInChildren<TextMeshProUGUI>();
                if (t != null) t.color = on ? new Color(0.05f, 0.04f, 0.01f, 1f) : new Color(0.95f, 0.98f, 1f, 1f);
            }
        }

        void BuildTimeSkipRow()
        {
            var row = new GameObject("TimeSkipRow");
            row.transform.SetParent(root, false);
            timeSkipRowRt = row.AddComponent<RectTransform>();
            timeSkipRowRt.anchorMin = timeSkipRowRt.anchorMax = new Vector2(1f, 1f);
            timeSkipRowRt.pivot = new Vector2(1f, 1f);
            timeSkipRowRt.anchoredPosition = new Vector2(-8f - SpeedRowWidth - 10f, -3f);
            timeSkipRowRt.sizeDelta = new Vector2(TimeSkipRowWidth, 24f);

            var capGo = new GameObject("TimeSkipCaption");
            capGo.transform.SetParent(row.transform, false);
            var cap = capGo.AddComponent<TextMeshProUGUI>();
            cap.fontSize = 15f;
            cap.fontStyle = FontStyles.Bold;
            cap.color = new Color(0.98f, 0.86f, 0.45f, 1f);
            cap.alignment = TextAlignmentOptions.Right;
            cap.raycastTarget = false;
            cap.text = MainGameUiText.SanitizeForTmp("SKIP");
            var crt = cap.rectTransform;
            crt.anchorMin = new Vector2(0f, 0f);
            crt.anchorMax = new Vector2(0f, 1f);
            crt.pivot = new Vector2(0f, 0.5f);
            crt.anchoredPosition = Vector2.zero;
            crt.sizeDelta = new Vector2(44f, 0f);

            var specs = new (string label, float yrs, bool nextEvent, float w)[]
            {
                ("+1 Yr", 1f, false, 50f),
                ("+5 Yr", 5f, false, 50f),
                ("+10 Yr", 10f, false, 56f),
                ("Next Event", 0f, true, 76f),
            };
            bool longRow = MainGameLongStepData.Enabled;
            cap.text = "MISSION";
            specs = new (string label, float yrs, bool nextEvent, float w)[]
            {
                ("Next Mission Event", 0f, true, 226f),
            };
            float x = 48f;
            timeSkipButtons.Clear();
            foreach (var sp in specs)
            {
                var go = new GameObject("TimeSkip_" + sp.label);
                go.transform.SetParent(row.transform, false);
                var img = go.AddComponent<Image>();
                img.color = sp.nextEvent ? new Color(0.18f, 0.34f, 0.48f, 0.98f) : new Color(0.13f, 0.24f, 0.38f, 0.98f);
                var btn = go.AddComponent<Button>();
                var rt = img.rectTransform;
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(x, 0f);
                rt.sizeDelta = new Vector2(sp.w, 0f);
                x += sp.w + 3f;

                var tGo = new GameObject("Label");
                tGo.transform.SetParent(go.transform, false);
                var t = tGo.AddComponent<TextMeshProUGUI>();
                t.fontSize = 14f;
                t.fontStyle = FontStyles.Bold;
                t.alignment = TextAlignmentOptions.Center;
                t.color = new Color(0.96f, 0.98f, 1f, 1f);
                t.raycastTarget = false;
                t.enableAutoSizing = true;
                t.fontSizeMin = 10f;
                t.fontSizeMax = 14f;
                t.text = MainGameUiText.SanitizeForTmp(sp.label);
                var trt = t.rectTransform;
                trt.anchorMin = Vector2.zero;
                trt.anchorMax = Vector2.one;
                trt.offsetMin = trt.offsetMax = Vector2.zero;

                float yrs = sp.yrs;
                bool ne = sp.nextEvent;
                int slot = timeSkipButtons.Count;
                if (longRow && !ne)
                {
                    t.fontSizeMin = 8f;
                    btn.onClick.AddListener(() => TriggerTimeSkip(TimelineSkipYears(slot), ne));
                }
                else btn.onClick.AddListener(() => TriggerTimeSkip(yrs, ne));
                timeSkipButtons.Add(btn);
            }
            row.SetActive(false);
        }

        /// <summary>Skips that suit the Age: +10/+100/+1,000 years, and ten times that from Age III.</summary>
        static float TimelineSkipYears(int slot)
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (MainGameRealisticPlanetData.Enabled) return MainGameLongStepData.RealisticSkip(col != null ? col.CurrentEra : MarsEra.FrontierLanding, slot + 1);
            float scale = col != null && col.CurrentEra >= MarsEra.AtmosphericDawn ? 10f : 1f;
            return 10f * Mathf.Pow(10f, slot) * scale;
        }

        void TriggerTimeSkip(float years, bool nextEvent)
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null) return;
            bool ok = nextEvent ? col.AdvanceToNextMissionEvent(out string summary) : col.TryAdvanceTimeSkip(years, out summary);
            MainGameHUD.Instance?.ShowNote(new List<string> { summary });
            if (jobLabel != null)
            {
                jobLabel.text = MainGameUiText.SanitizeForTmp(summary);
                holdMessageUntil = Time.unscaledTime + 5f;
            }
            if (ok) MainGameTimeLapse.RecordPlay();
        }

        void EnsureBuildModeBar()
        {
            if (buildModeBar != null || root == null) return;
            buildModeBar = new GameObject("Geoscape Build Mode Bar", typeof(RectTransform), typeof(Image));
            buildModeBar.transform.SetParent(root, false);
            var rt = buildModeBar.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = new Vector2(0f, 30f);
            buildModeBar.GetComponent<Image>().color = new Color(0.055f, 0.085f, 0.145f, 0.98f);

            var accent = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            accent.transform.SetParent(buildModeBar.transform, false);
            var art = accent.GetComponent<RectTransform>();
            art.anchorMin = new Vector2(0f, 1f); art.anchorMax = new Vector2(1f, 1f);
            art.pivot = new Vector2(0.5f, 1f);
            art.sizeDelta = new Vector2(0f, 2f);
            accent.GetComponent<Image>().color = new Color(0.28f, 0.68f, 0.96f, 0.85f);

            // HGW-403 (Brian t2052u): the colony clock runs at regular 1x real time; the bar is just Pause / 1x + OPEN GLOBE (M).
            buildModePauseImg = MakeColonyClockButton("Colony Pause Button", "II  PAUSE", 18f, 118f, () =>
            {
                MainGameTimeLapse.Instance?.ManualPause();
                RefreshColonyClockButtons();
            }, out buildModePauseLabel);
            buildModeRunImg = MakeColonyClockButton("Colony 1x Button", ">  1x", 142f, 96f, () =>
            {
                var clk = MainGameTimeLapse.Instance;
                if (clk != null && clk.IsPaused) clk.SetSpeed(MainGameTimeLapse.Speed.Normal);
                RefreshColonyClockButtons();
            }, out buildModeRunLabel);

            var statusGo = new GameObject("Build Mode Status", typeof(RectTransform));
            statusGo.transform.SetParent(buildModeBar.transform, false);
            buildModeStatusText = statusGo.AddComponent<TextMeshProUGUI>();
            buildModeStatusText.fontSize = 16f;
            buildModeStatusText.fontStyle = FontStyles.Normal;
            buildModeStatusText.alignment = TextAlignmentOptions.MidlineLeft;
            buildModeStatusText.color = new Color(0.86f, 0.92f, 0.98f, 1f);
            buildModeStatusText.textWrappingMode = TextWrappingModes.NoWrap;
            buildModeStatusText.enableAutoSizing = true;
            buildModeStatusText.fontSizeMin = 11f;
            buildModeStatusText.fontSizeMax = 16f;
            var srt = buildModeStatusText.rectTransform;
            srt.anchorMin = new Vector2(0f, 0f); srt.anchorMax = new Vector2(1f, 1f);
            srt.offsetMin = new Vector2(256f, 4f);
            srt.offsetMax = new Vector2(-290f, -4f);

            var btnGo = new GameObject("Open Globe Button", typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(buildModeBar.transform, false);
            var brt = btnGo.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(1f, 0.5f); brt.anchorMax = new Vector2(1f, 0.5f);
            brt.pivot = new Vector2(1f, 0.5f);
            brt.anchoredPosition = new Vector2(-18f, 0f);
            brt.sizeDelta = new Vector2(256f, 42f);
            var bImg = btnGo.GetComponent<Image>();
            bImg.color = new Color(0.14f, 0.44f, 0.68f, 1f);
            var btn = btnGo.GetComponent<Button>();
            btn.targetGraphic = bImg;
            btn.onClick.AddListener(MainGamePlanetMapUI.Open);

            var lblGo = new GameObject("Label", typeof(RectTransform));
            lblGo.transform.SetParent(btnGo.transform, false);
            buildModeGlobeBtnLabel = lblGo.AddComponent<TextMeshProUGUI>();
            buildModeGlobeBtnLabel.text = "OPEN GLOBE (M)";
            buildModeGlobeBtnLabel.fontSize = 17f;
            buildModeGlobeBtnLabel.fontStyle = FontStyles.Bold;
            buildModeGlobeBtnLabel.alignment = TextAlignmentOptions.Center;
            buildModeGlobeBtnLabel.color = Color.white;
            var lrt = buildModeGlobeBtnLabel.rectTransform;
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero; lrt.offsetMax = Vector2.zero;

            buildModeBar.SetActive(false);
        }

        Image MakeColonyClockButton(string name, string label, float x, float w, UnityEngine.Events.UnityAction onClick, out TextMeshProUGUI tmp)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(buildModeBar.transform, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0.5f); rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(x, 0f);
            rt.sizeDelta = new Vector2(w, 36f);
            var img = go.GetComponent<Image>();
            img.color = new Color(0.12f, 0.18f, 0.26f, 1f);
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);
            var lgo = new GameObject("Label", typeof(RectTransform));
            lgo.transform.SetParent(go.transform, false);
            tmp = lgo.AddComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = 16f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            tmp.color = Color.white;
            var lrt = tmp.rectTransform;
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero; lrt.offsetMax = Vector2.zero;
            return img;
        }

        void RefreshColonyClockButtons()
        {
            var clk = MainGameTimeLapse.Instance;
            bool paused = clk == null || clk.IsPaused || Time.timeScale <= 0.001f;
            var on = new Color(1f, 0.74f, 0.22f, 1f);
            var off = new Color(0.12f, 0.18f, 0.26f, 1f);
            var onText = new Color(0.05f, 0.04f, 0.01f, 1f);
            if (buildModePauseImg != null) buildModePauseImg.color = paused ? on : off;
            if (buildModeRunImg != null) buildModeRunImg.color = paused ? off : on;
            if (buildModePauseLabel != null) buildModePauseLabel.color = paused ? onText : Color.white;
            if (buildModeRunLabel != null) buildModeRunLabel.color = paused ? Color.white : onText;
        }

        void RefreshTimeSkipRow(MainGameColony col)
        {
            bool geoscapeBuild = MainGamePrologueGlobe.GlobeLoopActive(col);
            EnsureBuildModeBar();
            if (buildModeBar != null)
            {
                if (buildModeBar.activeSelf != geoscapeBuild)
                    buildModeBar.SetActive(geoscapeBuild);
                if (geoscapeBuild)
                {
                    buildModeBar.transform.SetAsLastSibling();
                    // The compact multi-speed row must not sit on top of the simple Ages I-V bar.
                    if (minimalSpeedRowRt != null && minimalSpeedRowRt.gameObject.activeSelf)
                        minimalSpeedRowRt.gameObject.SetActive(false);
                    RefreshColonyClockButtons();
                    if (buildModeStatusText != null && !col.TerraformChapterActive)
                    {
                        var sv = MainGamePrologueGlobe.Current(col);
                        double eta = MainGamePrologueGlobe.NextJobIn(col, out string job);
                        string extra = sv != MainGamePrologueGlobe.Survey.None
                            ? (MainGamePrologueGlobe.Searching ? " · Scan in progress on the Globe" : " · 1 ? ready to scan on the Globe")
                            : eta > 0 ? $" · {job} in {MainGameColony.SpanText(eta / 3600.0)}" : "";
                        buildModeStatusText.text = MainGameUiText.SanitizeForTmp($"{MainGamePrologueGlobe.ClockText(col)} · Prologue{extra}");
                    }
                    else if (buildModeStatusText != null)
                    {
                        col.EnsureGlobeAnomalies();
                        int scans = col.UnscannedAnomalyCount();
                        string camp = col.ActiveCamp != null ? col.ActiveCamp.Def.Name : "Colony";
                        string scanHint = scans > 0 ? $" · {scans} ? anomalies ready to scan on Mars Globe" : "";
                        buildModeStatusText.text = MainGameUiText.SanitizeForTmp(
                            $"Year {MainGameLongStepData.YearText(col.Year)} · Age {MainGameColony.AgeRoman((int)col.CurrentEra)} · {camp}{scanHint}");
                    }
                    if (timeSkipRowRt != null && timeSkipRowRt.gameObject.activeSelf)
                        timeSkipRowRt.gameObject.SetActive(false);
                    return;
                }
            }

            if (timeSkipRowRt == null) return;
            bool show = !minimal && col != null && col.TerraformChapterActive && !col.ContractCancelled;
            if (timeSkipRowRt.gameObject.activeSelf != show)
            {
                timeSkipRowRt.gameObject.SetActive(show);
                if (jobLabel != null)
                {
                    float rightPad = SpeedRowWidth + 12f + (show ? TimeSkipRowWidth + 14f : 0f);
                    jobLabel.rectTransform.sizeDelta = new Vector2(-16f - rightPad, 25f);
                }
            }
            if (!show) return;
            bool can = col.CanTimeSkip(out _);
            foreach (var b in timeSkipButtons)
                if (b != null) b.interactable = can;
            if (MainGameLongStepData.Enabled)
                for (int i = 0; i < 3 && i < timeSkipButtons.Count; i++)
                {
                    var lbl = timeSkipButtons[i] != null ? timeSkipButtons[i].GetComponentInChildren<TextMeshProUGUI>() : null;
                    string want = "+" + TimelineSkipYears(i).ToString("N0");
                    if (lbl != null && lbl.text != want) lbl.text = want;
                }
        }

        void BuildTargetMarker()
        {
            var travelGo = new GameObject("HoldTravel");
            travelGo.transform.SetParent(root, false);
            var travelImg = travelGo.AddComponent<Image>();
            travelImg.color = new Color(0.35f, 0.85f, 1f, 0.28f);
            travelImg.raycastTarget = false;
            travelRt = travelImg.rectTransform;
            travelRt.pivot = new Vector2(0f, 0f);
            travelGo.SetActive(false);

            var go = new GameObject("HoldTarget");
            go.transform.SetParent(root, false);
            targetRt = go.AddComponent<RectTransform>();
            targetRt.anchorMin = targetRt.anchorMax = new Vector2(0f, 0f);
            targetRt.pivot = new Vector2(0.5f, 0f);
            targetRt.anchoredPosition = new Vector2(0f, 2f);
            targetRt.sizeDelta = new Vector2(4f, 82f);
            targetStem = go.AddComponent<Image>();
            targetStem.color = new Color(0.35f, 0.9f, 1f, 1f);
            targetStem.raycastTarget = false;

            var lGo = new GameObject("TargetLabel");
            lGo.transform.SetParent(go.transform, false);
            targetLabel = lGo.AddComponent<TextMeshProUGUI>();
            targetLabel.fontSize = 17f; // readability (t769u); 2026-12-18 bigger
            targetLabel.fontStyle = FontStyles.Bold;
            targetLabel.color = new Color(0.7f, 0.97f, 1f, 1f);
            targetLabel.alignment = TextAlignmentOptions.Center;
            targetLabel.raycastTarget = false;
            var lrt = targetLabel.rectTransform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 1f);
            lrt.pivot = new Vector2(0.5f, 0f);
            lrt.anchoredPosition = new Vector2(0f, 1f);
            lrt.sizeDelta = new Vector2(150f, 21f);
            go.SetActive(false);
        }

        void WireScrubSurface(GameObject go, string markId = null)
        {
            var et = go.GetComponent<EventTrigger>() ?? go.AddComponent<EventTrigger>();
            void Add(EventTriggerType type, System.Action<BaseEventData> action)
            {
                var entry = new EventTrigger.Entry { eventID = type };
                entry.callback.AddListener(ed => action(ed));
                et.triggers.Add(entry);
            }
            Add(EventTriggerType.PointerDown, ed =>
            {
                if (ed is PointerEventData pe && pe.button == PointerEventData.InputButton.Left)
                    BeginHold(pe, markId);
            });
            Add(EventTriggerType.Drag, ed =>
            {
                if (ed is PointerEventData pe && pe.button == PointerEventData.InputButton.Left)
                    MoveHold(pe);
            });
            Add(EventTriggerType.PointerUp, ed =>
            {
                if (ed is PointerEventData pe && pe.button == PointerEventData.InputButton.Left)
                    EndHold();
            });
        }

        void BeginHold(PointerEventData pe, string markId)
        {
            if (MainGamePrologueGlobe.Active) return;
            holding = true;
            holdRan = false;
            holdPointer = pe.position;
            holdCam = pe.pressEventCamera;
            if (markId != null && markTimes.TryGetValue(markId, out double t)) holdTargetAbs = t;
            else if (!TryPointerToAbsolute(pe.position, holdCam, out holdTargetAbs)) { holding = false; return; }
            ApplyHold();
        }

        void MoveHold(PointerEventData pe)
        {
            if (!holding) return;
            // The target only follows a moving cursor, so a week roll-over does not re-aim a still mouse.
            if ((pe.position - holdPointer).sqrMagnitude < 1f) return;
            holdPointer = pe.position;
            if (TryPointerToAbsolute(pe.position, holdCam, out double abs)) holdTargetAbs = abs;
            ApplyHold();
        }

        void EndHold()
        {
            if (!holding) return;
            holding = false;
            var clock = cachedClock ?? MainGameTimeLapse.Instance;
            if (clock != null && clock.JogStopAbsolute >= 0) clock.EndJog();
            if (jobLabel != null && clock != null)
            {
                double now = MainGameTimeline.AbsoluteNow(cachedColony, clock);
                jobLabel.text = MainGameUiText.SanitizeForTmp(holdRan
                    ? (now >= holdTargetAbs - 1.0 ? $"Arrived at {Stamp(holdTargetAbs)}" : $"Stopped at {Stamp(now)}")
                    : "Forward only - hold ahead of NOW");
                holdMessageUntil = Time.unscaledTime + 3f;
            }
            holdTargetAbs = -1;
            UpdateTargetMarker();
        }

        /// <summary>While held: run the clock at <see cref="RunSpeed"/> toward the target; stop there.</summary>
        void ApplyHold()
        {
            var clock = cachedClock ?? MainGameTimeLapse.Instance;
            if (clock == null || !holding) return;
            double now = MainGameTimeline.AbsoluteNow(cachedColony, clock);
            string msg;
            if (holdTargetAbs > now + 0.5)
            {
                bool running = clock.BeginJogTo(RunSpeed, holdTargetAbs);
                if (running) { holdRan = true; MainGameCameraTeach.NoteTimelineHold(); } // first-run teaching, step 3 (Brian t407u)
                msg = running
                    ? $"Running to {Stamp(holdTargetAbs)} at {SpeedText(RunSpeed)} - release to stop"
                    : "Time can't run right now";
            }
            else
            {
                if (clock.JogStopAbsolute >= 0) clock.EndJog();
                msg = holdRan ? $"Arrived at {Stamp(holdTargetAbs)}" : "Forward only - hold ahead of NOW";
            }
            if (jobLabel != null) jobLabel.text = MainGameUiText.SanitizeForTmp(msg);
            UpdateTargetMarker();
        }

        bool TryPointerToAbsolute(Vector2 screen, Camera cam, out double abs)
        {
            abs = -1;
            if (root == null || spanEnd <= spanStart + 1) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, cam, out var local))
                return false;
            float w = root.rect.width;
            if (w < 1f) return false;
            float x01 = Mathf.Clamp01((local.x - root.rect.xMin) / w);
            abs = spanStart + x01 * (spanEnd - spanStart);
            return true;
        }

        static string Stamp(double abs)
        {
            if (abs < 0) abs = 0;
            int day = (int)System.Math.Floor(abs / MainGameTimeLapse.SecondsPerDay);
            float hour = (float)((abs - day * (double)MainGameTimeLapse.SecondsPerDay)
                / MainGameTimeLapse.SecondsPerHour);
            return $"D{day + 1} {MainGameWorkday.ClockText(hour)}";
        }

        void UpdateTargetMarker()
        {
            if (targetRt == null || travelRt == null) return;
            bool show = holding && holdTargetAbs >= 0 && spanEnd > spanStart + 1 && cachedClock != null;
            double now = show ? MainGameTimeline.AbsoluteNow(cachedColony, cachedClock) : 0;
            bool ahead = show && holdTargetAbs > now + 0.5;
            if (targetRt.gameObject.activeSelf != show) targetRt.gameObject.SetActive(show);
            if (travelRt.gameObject.activeSelf != ahead) travelRt.gameObject.SetActive(ahead);
            if (!show) return;
            float span = (float)(spanEnd - spanStart);
            float t01 = Mathf.Clamp01((float)((holdTargetAbs - spanStart) / span));
            float n01 = Mathf.Clamp01((float)((now - spanStart) / span));
            targetRt.anchorMin = targetRt.anchorMax = new Vector2(t01, 0f);
            targetStem.color = ahead ? new Color(0.35f, 0.9f, 1f, 1f) : new Color(0.6f, 0.65f, 0.7f, 0.9f);
            if (targetLabel != null)
                targetLabel.text = ahead ? MainGameUiText.SanitizeForTmp("TO " + Stamp(holdTargetAbs)) : "";
            travelRt.anchorMin = new Vector2(Mathf.Min(n01, t01), 0f);
            travelRt.anchorMax = new Vector2(Mathf.Max(n01, t01), 0f);
            travelRt.offsetMin = new Vector2(0f, 4f);
            travelRt.offsetMax = new Vector2(0f, 84f);
        }

        RectTransform MakeRow(string name, float yFromBottom, float h, Color bg)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var img = go.AddComponent<Image>();
            img.color = bg;
            img.raycastTarget = true;
            var rt = img.rectTransform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, yFromBottom);
            rt.sizeDelta = new Vector2(-16f, h);
            return rt;
        }

        void Update()
        {
            if (!holding) return;
            // Released outside the strip (or the window): stop like a normal release.
            var mouse = Mouse.current;
            if (mouse != null && !mouse.leftButton.isPressed) { EndHold(); return; }
            ApplyHold();
        }

        void LateUpdate()
        {
            UpdateMinimalMode();
            if (cachedClock == null || playheadRt == null) return;
            if (spanEnd > spanStart + 1)
            {
                double len = spanEnd - spanStart;
                double before = winStart;
                UpdateWindow(MainGameTimeline.AbsoluteNow(cachedColony, cachedClock), Time.unscaledDeltaTime);
                if (winStart != before)
                {
                    spanStart = winStart;
                    spanEnd = winStart + len;
                    ApplyMarkPositions();
                }
            }
            UpdatePlayheadPosition(cachedClock);
            if (jobRow != null && !Mathf.Approximately(jobRow.rect.width, lastChipRowW)) LayoutChips();
            UpdateTargetMarker();
            UpdateBatteryMarks(); // t737u
            if (minimal) HideForMinimal();
        }

        public void Refresh(MainGameColony colony, MainGameTimeLapse clock)
        {
            cachedColony = colony;
            cachedClock = clock;
            if (root == null || clock == null) return;
            MainGameTimeline.Collect(colony, clock, marks);

            double now = MainGameTimeline.AbsoluteNow(colony, clock);
            UpdateWindow(now, 0f);
            spanStart = winStart;
            spanEnd = spanStart + MainGameTimeLapse.SecondsPerWeekNormal;
            for (int i = 0; i < marks.Count; i++)
            {
                var kind = marks[i].Kind;
                if (kind != MainGameTimeline.MarkKind.CardJob && kind != MainGameTimeline.MarkKind.Comms)
                    continue;
                if (marks[i].AbsoluteSeconds > spanEnd)
                    spanEnd = marks[i].AbsoluteSeconds + MainGameTimeLapse.SecondsPerHour;
            }
            if (spanEnd <= spanStart + 1) spanEnd = spanStart + MainGameTimeLapse.SecondsPerWeekNormal;

            UpdatePlayheadPosition(clock);
            ApplyMarkPositions();
            UpdateBatteryMarks(); // t737u

            var fp = new System.Text.StringBuilder(128);
            bool chipsChanged = false;
            stale.Clear();
            foreach (var kv in jobButtons) stale.Add(kv.Key);

            string nearest = null;
            double nearestDelta = double.MaxValue;
            for (int i = 0; i < marks.Count; i++)
            {
                var m = marks[i];
                if (m.Kind != MainGameTimeline.MarkKind.CardJob && m.Kind != MainGameTimeline.MarkKind.Comms)
                    continue;
                fp.Append(m.Id).Append('@').Append((long)m.AbsoluteSeconds).Append(';');
                stale.Remove(m.Id);
                if (!jobButtons.ContainsKey(m.Id)) chipsChanged = true;
                EnsureJobButton(m, now);
                double d = m.AbsoluteSeconds - now;
                if (d >= 0 && d < nearestDelta) { nearestDelta = d; nearest = m.Label; }
            }
            for (int i = 0; i < stale.Count; i++)
            {
                if (jobButtons.TryGetValue(stale[i], out var btn) && btn != null)
                    Destroy(btn.gameObject);
                jobButtons.Remove(stale[i]);
                chipsChanged = true;
            }
            if (chipsChanged) LayoutChips(); // new / removed chips: refit widths and lanes

            string nextFp = fp.ToString();
            if (nextFp != lastJobFingerprint || jobLabel != null)
            {
                lastJobFingerprint = nextFp;
                if (jobLabel != null && !holding && !clock.JumpActive && Time.unscaledTime >= holdMessageUntil)
                    jobLabel.text = MainGameUiText.SanitizeForTmp(IdleHint(nearest));
            }
            RefreshTimeSkipRow(colony);
        }

        /// <summary>Slide the visible window so NOW keeps room ahead of it. UI only: no clock or sim state is touched.</summary>
        void UpdateWindow(double now, float dt)
        {
            double desired = System.Math.Max(0.0, now - WindowPinFrac * (double)MainGameTimeLapse.SecondsPerWeekNormal);
            if (!winInit || now < winStart - 1.0)
            {
                winStart = desired; // first frame, new run or load: no animation
                winInit = true;
                return;
            }
            if (holding || desired <= winStart) return;
            double eased = winStart + (desired - winStart) * (dt <= 0f ? 1.0 : 1.0 - System.Math.Exp(-8.0 * dt));
            double keepOnScreen = now - WindowMaxFrac * (double)MainGameTimeLapse.SecondsPerWeekNormal;
            winStart = System.Math.Min(desired, System.Math.Max(eased, keepOnScreen));
        }

        /// <summary>Place every job / comms mark for the current window; marks that slid off the left are hidden.</summary>
        void ApplyMarkPositions()
        {
            if (spanEnd <= spanStart + 1) return;
            foreach (var kv in jobButtons)
            {
                var btn = kv.Value;
                if (btn == null || !markTimes.TryGetValue(kv.Key, out double t)) continue;
                float t01 = (float)((t - spanStart) / (spanEnd - spanStart));
                bool visible = t01 >= 0f;
                if (btn.gameObject.activeSelf != visible) btn.gameObject.SetActive(visible);
                if (!visible) continue;
                var rt = btn.GetComponent<RectTransform>();
                t01 = Mathf.Clamp01(t01);
                rt.anchorMin = new Vector2(t01, 0f);
                rt.anchorMax = new Vector2(t01, 0f);
            }
            LayoutChips();
        }

        void UpdatePlayheadPosition(MainGameTimeLapse clock)
        {
            if (playheadRt == null || clock == null || spanEnd <= spanStart + 1) return;
            double now = MainGameTimeline.AbsoluteNow(cachedColony, clock);
            float play01 = Mathf.Clamp01((float)((now - spanStart) / (spanEnd - spanStart)));
            // 2026-12-18: keep the playhead stretched over the full strip height. Collapsing it to a point at mid-height
            // moved the "D1 14:07" now stamp up into the event-chip lanes, so chips covered the day/time readout.
            playheadRt.anchorMin = new Vector2(play01, 0f);
            playheadRt.anchorMax = new Vector2(play01, 1f);

            if (playheadLabel != null)
            {
                string stamp = Stamp(now);
                playheadLabel.text = MainGameUiText.SanitizeForTmp(stamp);
                playheadLabel.color = clock.JogActive || !clock.IsPaused
                    ? new Color(1f, 0.97f, 0.7f, 1f)
                    : new Color(1f, 0.9f, 0.5f, 1f);
            }
            if (playheadStem != null)
                playheadStem.color = clock.JogActive || !clock.IsPaused
                    ? new Color(1f, 0.95f, 0.35f, 1f)
                    : new Color(1f, 0.75f, 0.2f, 1f);
        }

        void EnsureJobButton(MainGameTimeline.Mark m, double now)
        {
            float t01 = Mathf.Clamp01((float)((m.AbsoluteSeconds - spanStart) / (spanEnd - spanStart)));
            bool comms = m.Kind == MainGameTimeline.MarkKind.Comms;
            markTimes[m.Id] = m.AbsoluteSeconds;
            if (!jobButtons.TryGetValue(m.Id, out var btn) || btn == null)
            {
                var go = new GameObject("Mark_" + m.Id);
                go.transform.SetParent(jobRow, false);
                btn = go.AddComponent<Button>();
                var img = go.AddComponent<Image>();
                img.color = MarkColor(m, true);
                var rt = img.rectTransform;
                rt.anchorMin = new Vector2(t01, 0f);
                rt.anchorMax = new Vector2(t01, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.sizeDelta = new Vector2(comms ? 104f : 88f, ChipHeight); // width fitted to the label in LayoutChips

                var textGo = new GameObject("Label");
                textGo.transform.SetParent(go.transform, false);
                var tmp = textGo.AddComponent<TextMeshProUGUI>();
                if (TMP_Settings.defaultFontAsset != null) tmp.font = TMP_Settings.defaultFontAsset;
                tmp.fontSize = 16f; // readability (t769u); 2026-12-18 bigger
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = Color.white;
                // HGW-416: avoid TMP outlineWidth/CreateMaterialInstance NRE when jobRow is inactive during save restore.
                tmp.raycastTarget = false;
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                tmp.overflowMode = TextOverflowModes.Ellipsis;
                // 2026-12-18: full label (data already caps it at 28 chars); the chip widens to fit in LayoutChips.
                tmp.text = MainGameUiText.SanitizeForTmp(string.IsNullOrEmpty(m.Label) ? "?" : m.Label);
                var trt = tmp.rectTransform;
                trt.anchorMin = Vector2.zero;
                trt.anchorMax = Vector2.one;
                trt.offsetMin = new Vector2(6f, 0f);
                trt.offsetMax = new Vector2(-6f, 0f);

                string id = m.Id;
                double target = m.AbsoluteSeconds;
                var kind = m.Kind;
                if (comms) btn.onClick.AddListener(() => OnClickMark(id, target, kind));
                else WireScrubSurface(go, id); // hold on a job mark: time runs to that job
                jobButtons[m.Id] = btn;
            }
            else
            {
                var rt = btn.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(t01, 0f);
                rt.anchorMax = new Vector2(t01, 0f);
                btn.interactable = m.Clickable && (comms || m.AbsoluteSeconds > now + 0.5);
                var img = btn.GetComponent<Image>();
                if (img != null) img.color = MarkColor(m, btn.interactable);
            }
        }

        static Color MarkColor(MainGameTimeline.Mark m, bool active)
        {
            if (m.Kind == MainGameTimeline.MarkKind.Comms)
                return active
                    ? new Color(0.55f, 0.35f, 0.75f, 0.95f)
                    : new Color(0.28f, 0.22f, 0.35f, 0.85f);
            return active
                ? new Color(0.22f, 0.55f, 0.85f, 0.95f)
                : new Color(0.25f, 0.28f, 0.32f, 0.85f);
        }

        // ── 2026-12-18 readability: full-width chips in up to three vertical lanes so labels never overlap or get cut ──
        const float ChipHeight = 18f;
        const float ChipLaneStep = 19f;
        const int ChipLanes = 3;
        const float ChipMaxWidth = 320f;
        float lastChipRowW = -1f;
        readonly List<RectTransform> chipOrder = new(16);
        readonly List<float> chipX = new(16);
        readonly List<float> chipW = new(16);
        readonly List<float>[] laneRight = { new List<float>(), new List<float>(), new List<float>() };

        void LayoutChips()
        {
            if (jobRow == null) return;
            float rowW = jobRow.rect.width;
            lastChipRowW = rowW;
            chipOrder.Clear();
            foreach (var kv in jobButtons)
            {
                var btn = kv.Value;
                if (btn == null || !btn.gameObject.activeSelf || !markTimes.TryGetValue(kv.Key, out double t)) continue;
                var rt = btn.GetComponent<RectTransform>();
                var tmp = btn.GetComponentInChildren<TextMeshProUGUI>();
                float w = 72f;
                if (tmp != null)
                {
                    tmp.fontSize = 16f;
                    w = Mathf.Clamp(tmp.GetPreferredValues(tmp.text).x + 14f, 64f, ChipMaxWidth);
                }
                float t01 = spanEnd > spanStart + 1 ? Mathf.Clamp01((float)((t - spanStart) / (spanEnd - spanStart))) : 0f;
                float x = t01 * rowW;
                if (rowW > w) x = Mathf.Clamp(x, w * 0.5f + 1f, rowW - w * 0.5f - 1f); // keep whole chip inside the track
                rt.sizeDelta = new Vector2(w, ChipHeight);
                rt.anchoredPosition = new Vector2(x - t01 * rowW, rt.anchoredPosition.y);
                chipOrder.Add(rt);
            }
            chipOrder.Sort((a, b) => ChipCentre(a, rowW).CompareTo(ChipCentre(b, rowW)));
            for (int l = 0; l < ChipLanes; l++) laneRight[l].Clear();
            for (int i = 0; i < chipOrder.Count; i++)
            {
                var rt = chipOrder[i];
                float cx = ChipCentre(rt, rowW);
                float w = rt.sizeDelta.x;
                float left = cx - w * 0.5f;
                int lane = -1;
                for (int l = 0; l < ChipLanes && lane < 0; l++)
                {
                    bool free = true;
                    foreach (var r in laneRight[l]) if (left < r + 4f) { free = false; break; }
                    if (free) lane = l;
                }
                if (lane < 0)
                {
                    // Crowded: use the lane whose last chip ends furthest left (least overlap).
                    lane = 0;
                    float best = float.MaxValue;
                    for (int l = 0; l < ChipLanes; l++)
                    {
                        float r = float.MinValue;
                        foreach (var v in laneRight[l]) r = Mathf.Max(r, v);
                        if (r < best) { best = r; lane = l; }
                    }
                }
                laneRight[lane].Add(cx + w * 0.5f);
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, 0f + lane * ChipLaneStep);
            }
        }

        static float ChipCentre(RectTransform rt, float rowW)
        {
            return rt.anchorMin.x * rowW + rt.anchoredPosition.x;
        }

        static string ShortLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return "?";
            if (label.Length <= 12) return label;
            return label.Substring(0, 11) + ".";
        }

        void OnClickMark(string id, double absoluteSeconds, MainGameTimeline.MarkKind kind)
        {
            if (kind == MainGameTimeline.MarkKind.Comms)
            {
                if (MainGameTimeline.TryGetComms(id, out var speaker, out var role, out var speech))
                {
                    MainGameRadioChatter.OnMaraReport(
                        new MainGameWeekBriefing(speaker, role, speech, MainGameBriefingTone.Progress), id);
                    if (jobLabel != null)
                        jobLabel.text = MainGameUiText.SanitizeForTmp("Playing: " + speaker);
                }
            }
            // Card job marks no longer jump: holding on them runs time there (WireScrubSurface).
        }
    
        bool PointerOverTimeline(float zoneHeight)
        {
            var mouse = Mouse.current;
            if (mouse == null || root == null) return false;
            var parent = root.parent as RectTransform;
            if (parent == null) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, mouse.position.ReadValue(), null, out var local))
                return false;
            Rect pr = parent.rect;
            float fromBottom = local.y - pr.yMin;
            return fromBottom >= -2f && fromBottom <= zoneHeight && local.x >= pr.xMin && local.x <= pr.xMax;
        }

        void UpdateMinimalMode()
        {
            if (root == null) return;
            bool over = PointerOverTimeline(minimal || !minimalInit ? MinimalHoverZone : MainGameUiLayout.TimelineStripHeight + 4f);
            if (over) lastOverTime = Time.unscaledTime;
            bool keep = holding || over || Time.unscaledTime - lastOverTime < MinimalLeaveGrace;
            bool wantMinimal = !keep;
            if (!minimalInit || wantMinimal != minimal)
            {
                minimalInit = true;
                ApplyMinimal(wantMinimal);
            }
            if (minimal) { UpdateMinimalTicks(); RefreshMinimalSpeedButtons(); }
            // HGW-403: Ages I-V simple bar owns the bottom strip; keep the multi-speed minimal row hidden under it.
            if (buildModeBar != null && buildModeBar.activeSelf)
            {
                if (minimalSpeedRowRt != null && minimalSpeedRowRt.gameObject.activeSelf)
                    minimalSpeedRowRt.gameObject.SetActive(false);
                if (buildModeBar.transform.GetSiblingIndex() != root.childCount - 1)
                    buildModeBar.transform.SetAsLastSibling();
                RefreshColonyClockButtons();
            }
            AnimateVisualHeight();
        }

        void AnimateVisualHeight()
        {
            float target = minimal ? MinimalHeight : MainGameUiLayout.TimelineStripHeight;
            visualHeight = Mathf.MoveTowards(visualHeight, target, MinimalAnimSpeed * Time.unscaledDeltaTime);
            if (!Mathf.Approximately(root.sizeDelta.y, visualHeight))
                root.sizeDelta = new Vector2(root.sizeDelta.x, visualHeight);
            CurrentVisualHeight = visualHeight;
            BuildBarOverhang = buildModeBar != null && buildModeBar.activeSelf ? 30f : 0f;
            // Clip the full strip content while the strip is shorter than full height.
            bool clip = minimal || visualHeight < MainGameUiLayout.TimelineStripHeight - 0.5f;
            if (minimalMask != null && minimalMask.enabled != clip) minimalMask.enabled = clip;
        }

        /// <summary>How far the colony clock bar reaches above the timeline strip.</summary>
        public static float BuildBarOverhang { get; private set; }

        void OnDisable()
        {
            BuildBarOverhang = 0f;
            CurrentVisualHeight = 0f;
        }

        void ApplyMinimal(bool on)
        {
            minimal = on;
            MinimalActive = on;
            // Height is animated toward the target in AnimateVisualHeight (called right after).
            if (chromeImg != null) chromeImg.raycastTarget = !on;
            if (weekRow != null) weekRow.gameObject.SetActive(!on);
            // Keep the event-chip row active (TMP needs an active object to build chip labels); just fade it out.
            if (jobRow != null)
            {
                var cg = jobRow.GetComponent<CanvasGroup>();
                if (cg == null) cg = jobRow.gameObject.AddComponent<CanvasGroup>();
                cg.alpha = on ? 0f : 1f;
                cg.blocksRaycasts = !on;
                cg.interactable = !on;
            }
            if (jobLabel != null) jobLabel.gameObject.SetActive(!on);
            if (speedRowRt != null) speedRowRt.gameObject.SetActive(!on);
            if (minimalSpeedRowRt != null)
            {
                minimalSpeedRowRt.gameObject.SetActive(on);
                if (on) minimalSpeedRowRt.SetAsLastSibling();
            }
            if (timeSkipRowRt != null && on) timeSkipRowRt.gameObject.SetActive(false);
            if (playheadLabel != null) playheadLabel.gameObject.SetActive(!on);
            if (playheadHead != null) playheadHead.gameObject.SetActive(!on);
            if (targetRt != null && on) targetRt.gameObject.SetActive(false);
            if (travelRt != null && on) travelRt.gameObject.SetActive(false);
            foreach (Transform ch in root)
                if (ch.name.StartsWith("Battery", System.StringComparison.Ordinal)) ch.gameObject.SetActive(!on);
            foreach (var t in minimalTicks) if (t != null) t.SetActive(on);
            if (on && minimalTrack == null)
            {
                var tg = new GameObject("MinimalTrack", typeof(RectTransform), typeof(Image));
                tg.transform.SetParent(root, false);
                var ti = tg.GetComponent<Image>();
                ti.color = new Color(0.30f, 0.42f, 0.56f, 0.55f);
                ti.raycastTarget = false;
                minimalTrack = (RectTransform)tg.transform;
                minimalTrack.anchorMin = new Vector2(0f, 0.5f);
                minimalTrack.anchorMax = new Vector2(1f, 0.5f);
                minimalTrack.pivot = new Vector2(0.5f, 0.5f);
                minimalTrack.offsetMin = new Vector2(8f, -1.5f);
                minimalTrack.offsetMax = new Vector2(-8f, 1.5f);
                tg.transform.SetSiblingIndex(playheadRt != null ? playheadRt.GetSiblingIndex() : root.childCount - 1);
            }
            if (minimalTrack != null) minimalTrack.gameObject.SetActive(on);
            if (hoverZone != null) hoverZone.gameObject.SetActive(on);
        }

        /// <summary>Other timeline code re-shows marks every frame; keep them hidden while minimal (mask clips the rest).</summary>
        void HideForMinimal()
        {
            if (targetRt != null && targetRt.gameObject.activeSelf) targetRt.gameObject.SetActive(false);
            if (travelRt != null && travelRt.gameObject.activeSelf) travelRt.gameObject.SetActive(false);
            foreach (Transform ch in root)
                if (ch.name.StartsWith("Battery", System.StringComparison.Ordinal) && ch.gameObject.activeSelf) ch.gameObject.SetActive(false);
        }

        void UpdateMinimalTicks()
        {
            if (jobRow == null) return;
            float rowW = jobRow.rect.width;
            int n = 0;
            foreach (var kv in jobButtons)
            {
                var btn = kv.Value;
                if (btn == null) continue;
                var brt = (RectTransform)btn.transform;
                float x = brt.anchorMin.x * rowW + brt.anchoredPosition.x;
                if (n >= minimalTicks.Count)
                {
                    var go = new GameObject("MinimalTick", typeof(RectTransform), typeof(Image));
                    go.transform.SetParent(root, false);
                    var img = go.GetComponent<Image>();
                    img.raycastTarget = false;
                    var rt = (RectTransform)go.transform;
                    rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.sizeDelta = new Vector2(3f, 18f);
                    minimalTicks.Add(go);
                }
                var tick = minimalTicks[n++];
                var timg = tick.GetComponent<Image>();
                var src = btn.GetComponent<Image>();
                Color c = src != null ? src.color : new Color(0.6f, 0.75f, 0.9f, 1f);
                c.a = 0.85f;
                timg.color = c;
                var trt = (RectTransform)tick.transform;
                // jobRow is inset 8 px from the strip edges.
                trt.anchoredPosition = new Vector2(x + 8f, MinimalHeight * 0.5f);
                if (!tick.activeSelf) tick.SetActive(true);
            }
            for (int i = n; i < minimalTicks.Count; i++)
                if (minimalTicks[i] != null && minimalTicks[i].activeSelf) minimalTicks[i].SetActive(false);
        }
}
}
