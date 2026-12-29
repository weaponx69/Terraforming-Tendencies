using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// Slice 1 of the approved warming & regolith plan (2026-12-21, Brian t1494u): the guided step-by-step
    /// "Zero to Regolith Production Machine to Warming" plan. Collapsed by default; a compact Plan button in the
    /// lower-right chrome cluster (left of Planet Map) or the G key opens it. Live checklist from colony state.
    /// </summary>
    public sealed class MainGameWarmingPlanUI : MonoBehaviour
    {
        public static MainGameWarmingPlanUI Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance.panel != null && Instance.panel.activeSelf;

        static readonly Color Navy = new(0.059f, 0.102f, 0.180f, 0.98f);
        static readonly Color Border = new(0.141f, 0.227f, 0.369f, 1f);
        static readonly Color RowBg = new(0.102f, 0.153f, 0.251f, 0.95f);
        static readonly Color ButtonNavy = new(0.15f, 0.32f, 0.5f, 0.95f);
        static readonly Color Amber = new(1f, 0.72f, 0.25f, 1f);
        static readonly Color Body = new(0.86f, 0.90f, 0.96f, 1f);
        static readonly Color Dim = new(0.74f, 0.81f, 0.90f, 1f); // brighter: checklist text easier to read
        static readonly Color DoneGreen = new(0.45f, 0.85f, 0.55f, 1f);

        const float ButtonW = 84f;
        const float PanelW = 900f;
        const float PanelH = 728f;

        Canvas canvas;
        GameObject openButton;
        RectTransform openRt;
        GameObject panel;
        TextMeshProUGUI headerLine;
        TextMeshProUGUI nextLine;
        readonly List<TextMeshProUGUI> actLabels = new();
        readonly List<(TextMeshProUGUI tag, TextMeshProUGUI title, TextMeshProUGUI progress, Image bg)> rows = new();
        float nextRefresh;

        // Brian t1507u: camp tabs beside Landing Basin (PlanTabSectors order).
        int selectedSector;
        TextMeshProUGUI campLine;
        readonly List<(int sector, Image bg, TextMeshProUGUI label)> tabs = new();
        readonly List<RectTransform> rowRts = new();
        readonly List<GameObject> rowGos = new();
        readonly List<RectTransform> actRts = new();
        readonly List<int> rowAct = new();
        static readonly string[] TabLabels = { "Landing Basin", "Hellas", "South Pole", "Tharsis", "North Pole", "Equatorial" };
        static readonly Color TabIdle = new(0.102f, 0.153f, 0.251f, 1f);

        // Scroll box for the act/step list (Brian t1560u): bigger, clearer checklist text.
        RectTransform listContent;
        ScrollRect listScroll;
        const float ActH = 36f;
        const float ActStep = 40f;
        const float RowH = 62f;
        const float RowStep = 68f;

        // Slice 2: Landing Basin remote warming rigs (one compact strip above the NEXT line).
        GameObject rigStrip;
        TextMeshProUGUI rigText;
        GameObject rigButton;
        Button rigButtonComp;
        TextMeshProUGUI rigButtonLabel;

        // Slice 3: Per-camp AUTO toggle + global DO THIS jump button.
        static readonly Color AutoOnGreen = new(0.14f, 0.48f, 0.30f, 1f);
        static readonly Color AutoOffNavy = new(0.15f, 0.24f, 0.38f, 1f);
        static readonly Color CrisisRed = new(0.68f, 0.20f, 0.16f, 1f);
        GameObject autoButton;
        Image autoButtonImg;
        TextMeshProUGUI autoButtonLabel;
        GameObject doThisButton;
        Image doThisButtonImg;
        TextMeshProUGUI doThisButtonLabel;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("MainGameWarmingPlanUI");
            DontDestroyOnLoad(go);
            go.AddComponent<MainGameWarmingPlanUI>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            Build();
        }

        static TextMeshProUGUI Label(Transform parent, string name, string text, float size, FontStyles style, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.text = text;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            t.richText = true;
            return t;
        }

        static void Stretch(RectTransform rt, float l, float b, float r, float t)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t);
        }

        void Build()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1365; // above the HUD (500), camp switcher (1340) and Planet Map (1350); below the pause menu (1400)
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            // Lower-right cluster: left of the Planet Map button (which starts 540 units from the right edge).
            openButton = new GameObject("Plan Button", typeof(RectTransform), typeof(Image), typeof(Button));
            openButton.transform.SetParent(transform, false);
            openRt = (RectTransform)openButton.transform;
            openRt.anchorMin = openRt.anchorMax = openRt.pivot = new Vector2(1f, 0f);
            openRt.anchoredPosition = new Vector2(-(12f + 104f + 6f + 132f + 6f + 280f + 6f), MainGameUiLayout.LiveCardBottomMargin);
            openRt.sizeDelta = new Vector2(ButtonW, 34f);
            openButton.GetComponent<Image>().color = ButtonNavy;
            openButton.GetComponent<Button>().onClick.AddListener(Toggle);
            var bl = Label(openButton.transform, "Label", "Plan (G)", 17f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            Stretch(bl.rectTransform, 2f, 0f, 2f, 0f);
            openButton.SetActive(false);

            panel = new GameObject("Warming Plan", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(transform, false);
            Stretch((RectTransform)panel.transform, 0f, 0f, 0f, 0f);
            panel.GetComponent<Image>().color = new Color(0.02f, 0.04f, 0.08f, 0.72f);
            var backdropBtn = panel.AddComponent<Button>();
            backdropBtn.transition = Selectable.Transition.None;
            backdropBtn.onClick.AddListener(Close);

            var border = new GameObject("Border", typeof(RectTransform), typeof(Image));
            border.transform.SetParent(panel.transform, false);
            var brt = (RectTransform)border.transform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0.5f);
            brt.sizeDelta = new Vector2(PanelW, PanelH);
            brt.anchoredPosition = new Vector2(0f, 62f);
            border.GetComponent<Image>().color = Border;

            var card = new GameObject("Card", typeof(RectTransform), typeof(Image));
            card.transform.SetParent(border.transform, false);
            Stretch((RectTransform)card.transform, 2f, 2f, 2f, 2f);
            card.GetComponent<Image>().color = Navy;

            var accent = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            accent.transform.SetParent(card.transform, false);
            var art = (RectTransform)accent.transform;
            art.anchorMin = new Vector2(0f, 1f); art.anchorMax = new Vector2(1f, 1f); art.pivot = new Vector2(0.5f, 1f);
            art.sizeDelta = new Vector2(0f, 4f);
            accent.GetComponent<Image>().color = Amber;
            accent.GetComponent<Image>().raycastTarget = false;

            var title = Label(card.transform, "Title", "WARMING PLAN", 30f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            Place(title.rectTransform, 20f, 10f, 20f, 38f);
            title.characterSpacing = 3f;

            headerLine = Label(card.transform, "Header", "", 19f, FontStyles.Bold, Amber, TextAlignmentOptions.Center);
            Place(headerLine.rectTransform, 20f, 50f, 20f, 26f);

            var close = new GameObject("Close", typeof(RectTransform), typeof(Image), typeof(Button));
            close.transform.SetParent(card.transform, false);
            var crt = (RectTransform)close.transform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 1f);
            crt.anchoredPosition = new Vector2(-14f, -12f);
            crt.sizeDelta = new Vector2(96f, 32f);
            close.GetComponent<Image>().color = ButtonNavy;
            close.GetComponent<Button>().onClick.AddListener(Close);
            var cl = Label(close.transform, "Label", "Close", 16f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            Stretch(cl.rectTransform, 0f, 0f, 0f, 0f);

            // Camp tab strip under the header.
            {
                var order = MainGameColony.PlanTabSectors;
                float left = 24f, gap = 6f, top = 80f, h = 30f;
                float w = (PanelW - 4f - left * 2f - gap * (order.Length - 1)) / order.Length;
                for (int i = 0; i < order.Length; i++)
                {
                    int sector = order[i];
                    var tab = new GameObject("Tab " + TabLabels[i], typeof(RectTransform), typeof(Image), typeof(Button));
                    tab.transform.SetParent(card.transform, false);
                    var trt2 = (RectTransform)tab.transform;
                    trt2.anchorMin = trt2.anchorMax = trt2.pivot = new Vector2(0f, 1f);
                    trt2.anchoredPosition = new Vector2(left + i * (w + gap), -top);
                    trt2.sizeDelta = new Vector2(w, h);
                    var timg = tab.GetComponent<Image>();
                    timg.color = TabIdle;
                    tab.GetComponent<Button>().onClick.AddListener(() => { selectedSector = sector; Refresh(); ResetListScroll(); });
                    var tl = Label(tab.transform, "Label", TabLabels[i], 16f, FontStyles.Bold, Body, TextAlignmentOptions.Center);
                    Stretch(tl.rectTransform, 2f, 0f, 2f, 0f);
                    tl.enableAutoSizing = true; tl.fontSizeMin = 11f; tl.fontSizeMax = 16f;
                    tabs.Add((sector, timg, tl));
                }
            }
            campLine = Label(card.transform, "Camp Line", "", 17f, FontStyles.Bold, Body, TextAlignmentOptions.MidlineLeft);
            Place(campLine.rectTransform, 24f, 112f, 166f, 36f);
            campLine.enableAutoSizing = true; campLine.fontSizeMin = 12f; campLine.fontSizeMax = 17f;

            // Slice 3: per-camp AUTO toggle pill on the right of the camp subtitle row.
            autoButton = new GameObject("Camp Auto Toggle", typeof(RectTransform), typeof(Image), typeof(Button));
            autoButton.transform.SetParent(card.transform, false);
            var autoRt = (RectTransform)autoButton.transform;
            autoRt.anchorMin = autoRt.anchorMax = autoRt.pivot = new Vector2(1f, 1f);
            autoRt.sizeDelta = new Vector2(132f, 28f);
            autoRt.anchoredPosition = new Vector2(-24f, -116f);
            autoButtonImg = autoButton.GetComponent<Image>();
            autoButtonImg.color = AutoOffNavy;
            autoButton.GetComponent<Button>().onClick.AddListener(ToggleSelectedAuto);
            autoButtonLabel = Label(autoButton.transform, "Label", "AUTO: OFF", 14f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            Stretch(autoButtonLabel.rectTransform, 4f, 0f, 4f, 0f);

            // Scroll box: the act/step list lives in a masked vertical ScrollRect between the camp line and the rig/NEXT strips.
            var viewport = new GameObject("Plan List Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            viewport.transform.SetParent(card.transform, false);
            var vprt = (RectTransform)viewport.transform;
            vprt.anchorMin = new Vector2(0f, 0f);
            vprt.anchorMax = new Vector2(1f, 1f);
            vprt.offsetMin = new Vector2(8f, 92f);
            vprt.offsetMax = new Vector2(-8f, -152f);
            viewport.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);
            listScroll = viewport.GetComponent<ScrollRect>();
            var contentGo = new GameObject("Plan List Content", typeof(RectTransform));
            contentGo.transform.SetParent(viewport.transform, false);
            listContent = (RectTransform)contentGo.transform;
            listContent.anchorMin = new Vector2(0f, 1f);
            listContent.anchorMax = new Vector2(1f, 1f);
            listContent.pivot = new Vector2(0.5f, 1f);
            listContent.anchoredPosition = Vector2.zero;
            listContent.sizeDelta = new Vector2(0f, 600f);
            listScroll.viewport = vprt;
            listScroll.content = listContent;
            listScroll.horizontal = false;
            listScroll.vertical = true;
            listScroll.movementType = ScrollRect.MovementType.Clamped;
            listScroll.scrollSensitivity = 40f;
            var listBar = MainGameUiScrollbar.Add(viewport.transform, listScroll, 2f, 2f, 2f);
            listScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            float y = 4f;
            for (int a = 0; a < 3; a++)
            {
                var act = Label(listContent, "Act " + a, MainGameWarmingPlan.ActTitles[a], 23f, FontStyles.Bold, Amber, TextAlignmentOptions.Left);
                Place(act.rectTransform, 28f, y, 28f, 28f);
                actLabels.Add(act);
                actRts.Add(act.rectTransform);
                y += ActStep;
                int count = a == 0 ? 2 : a == 1 ? 5 : 4;
                for (int i = 0; i < count; i++)
                {
                    var row = new GameObject("Step", typeof(RectTransform), typeof(Image));
                    row.transform.SetParent(listContent, false);
                    var rrt = (RectTransform)row.transform;
                    rrt.anchorMin = new Vector2(0f, 1f); rrt.anchorMax = new Vector2(1f, 1f); rrt.pivot = new Vector2(0.5f, 1f);
                    rrt.offsetMin = new Vector2(24f, 0f); rrt.offsetMax = new Vector2(-24f, 0f);
                    rrt.sizeDelta = new Vector2(-48f, RowH);
                    rrt.anchoredPosition = new Vector2(0f, -y);
                    var img = row.GetComponent<Image>();
                    img.color = RowBg;
                    img.raycastTarget = false;
                    var tag = Label(row.transform, "Tag", "", 20f, FontStyles.Bold, Body, TextAlignmentOptions.Center);
                    var trt = tag.rectTransform;
                    trt.anchorMin = new Vector2(0f, 0f); trt.anchorMax = new Vector2(0f, 1f); trt.pivot = new Vector2(0f, 0.5f);
                    trt.anchoredPosition = new Vector2(6f, 0f); trt.sizeDelta = new Vector2(100f, 0f);
                    var tt = Label(row.transform, "Title", "", 22f, FontStyles.Bold, Body, TextAlignmentOptions.Left);
                    var ttrt = tt.rectTransform;
                    ttrt.anchorMin = new Vector2(0f, 0.5f); ttrt.anchorMax = new Vector2(1f, 1f);
                    ttrt.offsetMin = new Vector2(112f, 0f); ttrt.offsetMax = new Vector2(-22f, -3f);
                    tt.textWrappingMode = TextWrappingModes.Normal;
                    var pr = Label(row.transform, "Progress", "", 18f, FontStyles.Normal, Dim, TextAlignmentOptions.Left);
                    var prt = pr.rectTransform;
                    prt.anchorMin = new Vector2(0f, 0f); prt.anchorMax = new Vector2(1f, 0.5f);
                    prt.offsetMin = new Vector2(112f, 3f); prt.offsetMax = new Vector2(-22f, 0f);
                    pr.textWrappingMode = TextWrappingModes.Normal;
                    rows.Add((tag, tt, pr, img));
                    rowRts.Add(rrt); rowGos.Add(row); rowAct.Add(a);
                    y += RowStep;
                }
                y += 2f;
            }

            var nextBg = new GameObject("Next", typeof(RectTransform), typeof(Image));
            nextBg.transform.SetParent(card.transform, false);
            var nrt = (RectTransform)nextBg.transform;
            nrt.anchorMin = new Vector2(0f, 0f); nrt.anchorMax = new Vector2(1f, 0f); nrt.pivot = new Vector2(0.5f, 0f);
            nrt.offsetMin = new Vector2(24f, 12f); nrt.offsetMax = new Vector2(-24f, 12f);
            nrt.sizeDelta = new Vector2(-48f, 44f);
            nextBg.GetComponent<Image>().color = new Color(0.114f, 0.267f, 0.463f, 1f);
            nextBg.GetComponent<Image>().raycastTarget = false;
            nextLine = Label(nextBg.transform, "Next Line", "", 19f, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineLeft);
            Stretch(nextLine.rectTransform, 14f, 4f, 214f, 4f);

            // Slice 3: Global DO THIS jump button inside the NEXT strip.
            doThisButton = new GameObject("Global Do This Button", typeof(RectTransform), typeof(Image), typeof(Button));
            doThisButton.transform.SetParent(nextBg.transform, false);
            var drt = (RectTransform)doThisButton.transform;
            drt.anchorMin = new Vector2(1f, 0.5f); drt.anchorMax = new Vector2(1f, 0.5f); drt.pivot = new Vector2(1f, 0.5f);
            drt.sizeDelta = new Vector2(196f, 34f);
            drt.anchoredPosition = new Vector2(-6f, 0f);
            doThisButtonImg = doThisButton.GetComponent<Image>();
            doThisButtonImg.color = Amber;
            doThisButton.GetComponent<Button>().onClick.AddListener(JumpToGlobalDoThis);
            doThisButtonLabel = Label(doThisButton.transform, "Label", "DO THIS >", 14f, FontStyles.Bold, Navy, TextAlignmentOptions.Center);
            Stretch(doThisButtonLabel.rectTransform, 6f, 0f, 6f, 0f);
            doThisButtonLabel.enableAutoSizing = true; doThisButtonLabel.fontSizeMin = 10f; doThisButtonLabel.fontSizeMax = 14f;
            nextLine.enableAutoSizing = true;
            nextLine.fontSizeMin = 12f;
            nextLine.fontSizeMax = 19f;

            // Slice 2: remote warming rig strip, just above the NEXT box.
            rigStrip = new GameObject("Remote Rig Strip", typeof(RectTransform), typeof(Image));
            rigStrip.transform.SetParent(card.transform, false);
            var grt = (RectTransform)rigStrip.transform;
            grt.anchorMin = new Vector2(0f, 0f); grt.anchorMax = new Vector2(1f, 0f); grt.pivot = new Vector2(0.5f, 0f);
            grt.offsetMin = new Vector2(24f, 57f); grt.offsetMax = new Vector2(-24f, 57f);
            grt.sizeDelta = new Vector2(-48f, 26f);
            rigStrip.GetComponent<Image>().color = RowBg;
            rigStrip.GetComponent<Image>().raycastTarget = false;
            rigText = Label(rigStrip.transform, "Rig Text", "", 15f, FontStyles.Bold, Body, TextAlignmentOptions.MidlineLeft);
            var grtxt = rigText.rectTransform;
            grtxt.anchorMin = new Vector2(0f, 0f); grtxt.anchorMax = new Vector2(1f, 1f);
            grtxt.offsetMin = new Vector2(12f, 2f); grtxt.offsetMax = new Vector2(-196f, -2f);
            rigText.enableAutoSizing = true; rigText.fontSizeMin = 11f; rigText.fontSizeMax = 15f;
            rigButton = new GameObject("Deploy Rig", typeof(RectTransform), typeof(Image), typeof(Button));
            rigButton.transform.SetParent(rigStrip.transform, false);
            var brt3 = (RectTransform)rigButton.transform;
            brt3.anchorMin = new Vector2(1f, 0.5f); brt3.anchorMax = new Vector2(1f, 0.5f); brt3.pivot = new Vector2(1f, 0.5f);
            brt3.sizeDelta = new Vector2(180f, 22f);
            brt3.anchoredPosition = new Vector2(-4f, 0f);
            rigButton.GetComponent<Image>().color = ButtonNavy;
            rigButtonComp = rigButton.GetComponent<Button>();
            rigButtonComp.onClick.AddListener(DeployRig);
            rigButtonLabel = Label(rigButton.transform, "Label", "Deploy Rig", 15f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            Stretch(rigButtonLabel.rectTransform, 4f, 0f, 4f, 0f);

            panel.SetActive(false);
        }

        void DeployRig()
        {
            var c = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (c == null || selectedSector == 0) return;
            c.TryDeployRemoteRig(selectedSector, out _);
            Refresh();
        }

        void ToggleSelectedAuto()
        {
            var c = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (c == null) return;
            c.ToggleCampAutoMode(selectedSector, out _);
            Refresh();
        }

        void JumpToGlobalDoThis()
        {
            var ctrl = MainGameController.Instance;
            var c = ctrl != null ? ctrl.Colony : null;
            if (c == null) return;
            var ga = c.GetGlobalNextAction();
            if (!ga.HasAction) return;
            if (ga.OpenPlanetMap)
            {
                Close();
                MainGamePlanetMapUI.OpenAt(ga.TargetSector);
                return;
            }
            if (ga.TargetSector != c.ActiveCampIndex)
            {
                if (ctrl.SwitchToCamp(ga.TargetSector, out _))
                {
                    if (ga.IsCrisis) { Close(); return; }
                    selectedSector = ga.TargetSector;
                    Refresh();
                }
                return;
            }
            selectedSector = ga.TargetSector;
            Refresh();
        }

        public void OpenOnSector(int sector)
        {
            if (panel == null) return;
            selectedSector = System.Array.IndexOf(MainGameColony.PlanTabSectors, sector) >= 0 ? sector : 0;
            panel.SetActive(true);
            Refresh();
        }

        void RefreshRig(MainGameColony c)
        {
            if (rigStrip == null) return;
            // HUD Slice 1: Remote Rig strip only for reached camps, and only once rigs can be deployed (after the prologue).
            if (!c.TerraformChapterActive || !c.HudPlanCampReached(selectedSector))
            {
                rigStrip.SetActive(false);
                return;
            }
            rigStrip.SetActive(true);
            rigText.text = c.RemoteRigStatusText(selectedSector);
            bool showButton = selectedSector != 0 && c.RemoteRigState(selectedSector) == 0;
            rigButton.SetActive(showButton);
            if (showButton)
            {
                bool can = c.WhyCannotDeployRemoteRig(selectedSector).Length == 0;
                rigButtonComp.interactable = can;
                rigButtonLabel.text = "Deploy Rig (" + MainGameColony.RemoteRigCost + " Mat)";
                rigButtonLabel.color = can ? Color.white : Dim;
            }
            var trt = rigText.rectTransform;
            trt.offsetMax = new Vector2(showButton ? -196f : -12f, -2f);
        }

        static void Place(RectTransform rt, float left, float top, float right, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(left, 0f); rt.offsetMax = new Vector2(-right, 0f);
            rt.sizeDelta = new Vector2(-(left + right), h);
            rt.anchoredPosition = new Vector2((left - right) * 0.5f, -top);
        }

        void ResetListScroll()
        {
            if (listScroll != null) listScroll.verticalNormalizedPosition = 1f;
            if (listContent != null) listContent.anchoredPosition = new Vector2(0f, 0f);
        }

        /// <summary>Lower-right chrome cluster placement. Inside the ship the Plan button moves to the far right corner,
        /// clear of the centered ship bar (EXIT). Outside it sits left of Planet Map, or left of Details / Hide UI when
        /// the Planet Map button is not shown.</summary>
        void PlaceOpenButton()
        {
            if (openRt == null) return;
            float x;
            if (MainGameShipView3D.IsOpen || MainGameStarshipInteriorUI.IsOpen)
            {
                x = -12f;
            }
            else
            {
                var c = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
                bool mapShown = c != null && c.TerraformChapterActive && !c.ContractCancelled && !MainGamePlanetMapUI.IsShowing && MainGamePlanetMapUI.LegacyOpenButtonShown;
                bool detailsShown = c == null || c.HudStatsDetailShown;
                const float hideUi = 12f + 104f + 6f;
                if (mapShown) x = -(hideUi + 132f + 6f + 280f + 6f);
                else if (detailsShown) x = -(hideUi + 132f + 6f);
                else x = -hideUi;
            }
            float y = MainGameUiLayout.LiveCardBottomMargin;
            if (!Mathf.Approximately(openRt.anchoredPosition.x, x) || !Mathf.Approximately(openRt.anchoredPosition.y, y))
                openRt.anchoredPosition = new Vector2(x, y);
        }

        public void Toggle()
        {
            if (panel == null) return;
            if (panel.activeSelf) Close(); else Open();
        }

        public void Open()
        {
            if (panel == null) return;
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            selectedSector = 0;
            if (col != null && System.Array.IndexOf(MainGameColony.PlanTabSectors, col.ActiveCampIndex) >= 0)
                selectedSector = col.ActiveCampIndex;
            if (col != null && !col.HudPlanCampReached(selectedSector)) selectedSector = 0;
            panel.SetActive(true);
            Refresh();
            ResetListScroll();
        }

        public void Close()
        {
            if (panel != null) panel.SetActive(false);
        }

        void Update()
        {
            bool inGame = MainGameController.IsActive && MainGameController.Instance != null && MainGameController.Instance.Colony != null;
            bool showPlan = inGame && !(MainGamePlanetMapUI.IsShowing && MainGamePlanetMapUI.CleanGlobe && !IsOpen);
            if (openButton != null && openButton.activeSelf != showPlan) openButton.SetActive(showPlan);
            if (!inGame)
            {
                if (panel != null && panel.activeSelf) panel.SetActive(false);
                return;
            }
            PlaceOpenButton();
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.gKey.wasPressedThisFrame && !kb.ctrlKey.isPressed && !kb.altKey.isPressed) Toggle();
                if (kb.escapeKey.wasPressedThisFrame && panel.activeSelf) Close();
            }
            if (panel.activeSelf && Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + 0.5f;
                Refresh();
            }
        }

        static void SetRowTop(RectTransform rt, float top, float h)
        {
            rt.sizeDelta = new Vector2(-48f, h);
            rt.anchoredPosition = new Vector2(0f, -top);
        }

        void SetListHeight(float h)
        {
            if (listContent != null) listContent.sizeDelta = new Vector2(0f, h + 6f);
        }

        void LayoutLanding()
        {
            float y = 4f;
            int idx = 0;
            for (int a = 0; a < actRts.Count; a++)
            {
                actRts[a].gameObject.SetActive(true);
                actRts[a].anchoredPosition = new Vector2(0f, -y);
                y += ActStep;
                for (; idx < rows.Count && rowAct[idx] == a; idx++)
                {
                    rowGos[idx].SetActive(true);
                    SetRowTop(rowRts[idx], y, RowH);
                    y += RowStep;
                }
                y += 4f;
            }
            SetListHeight(y);
        }

        void FillRow(int i, WarmingPlanStep s)
        {
            var r = rows[i];
            switch (s.Status)
            {
                case WarmingPlanStatus.Done:
                    r.tag.text = "[DONE]"; r.tag.color = DoneGreen; r.title.color = Body; break;
                case WarmingPlanStatus.Next:
                    r.tag.text = "[NEXT]"; r.tag.color = Amber; r.title.color = Color.white; break;
                default:
                    r.tag.text = "[  ]"; r.tag.color = Dim; r.title.color = Dim; break;
            }
            r.title.text = s.Title;
            r.progress.text = s.Progress;
            r.bg.color = s.Status == WarmingPlanStatus.Next ? new Color(0.16f, 0.22f, 0.34f, 0.98f) : RowBg;
        }

        void Refresh()
        {
            var c = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (c == null) return;
            string deadline = MainGameRealisticPlanetData.Enabled ? c.WarmingDeadlineChip() : c.WarmingGoalReached
                ? "0°C reached!"
                : "Warming deadline: Yr " + MainGameColony.WarmingDeadlineYear + " (" + c.WarmingYearsLeft + " yrs left)";
            headerLine.text = "Year " + c.Year + "  ·  Mars " + c.PlanetTemperature.ToString("0.0") + "°C  ·  " + deadline
                + "  ·  " + MainGameEarthDependence.MeterChip(c);
            // HUD Slice 1: hide tabs for camps not reached yet; if the selected camp is hidden, fall back to Landing Basin.
            if (!c.HudPlanCampReached(selectedSector)) selectedSector = 0;
            RefreshRig(c);
            int shownTabs = 0;
            for (int ti = 0; ti < tabs.Count; ti++)
            {
                var t = tabs[ti];
                bool reached = c.HudPlanCampReached(t.sector);
                if (t.bg.gameObject.activeSelf != reached) t.bg.gameObject.SetActive(reached);
                if (!reached) continue;
                // Keep the shown tabs packed from the left (same size as the full 6-tab strip).
                {
                    var trt3 = (RectTransform)t.bg.transform;
                    float gap = 6f, w = (PanelW - 4f - 24f * 2f - gap * (MainGameColony.PlanTabSectors.Length - 1)) / MainGameColony.PlanTabSectors.Length;
                    trt3.anchoredPosition = new Vector2(24f + shownTabs * (w + gap), trt3.anchoredPosition.y);
                    shownTabs++;
                }
                bool on = t.sector == selectedSector;
                bool isAuto = c.IsCampAutoMode(t.sector);
                t.bg.color = on ? Amber : (isAuto ? new Color(0.11f, 0.24f, 0.22f, 1f) : TabIdle);
                t.label.color = on ? Navy : Body;
                t.label.text = isAuto ? TabLabels[ti] + " · AUTO" : TabLabels[ti];
            }
            if (autoButton != null)
            {
                bool founded = selectedSector >= 0 && selectedSector < c.PlanetSectors.Count && c.PlanetSectors[selectedSector].Founded;
                // HUD Slice 1: AUTO toggle hidden until at least 2 camps are founded.
                autoButton.SetActive(founded && c.TerraformChapterActive && c.HudCampAutoShown);
                if (autoButton.activeSelf)
                {
                    bool isAuto = c.IsCampAutoMode(selectedSector);
                    autoButtonImg.color = isAuto ? AutoOnGreen : AutoOffNavy;
                    autoButtonLabel.text = isAuto ? "AUTO: ON" : "AUTO: OFF";
                }
            }
            if (doThisButton != null)
            {
                var ga = c.GetGlobalNextAction();
                bool showJump = c.TerraformChapterActive && ga.HasAction;
                doThisButton.SetActive(showJump);
                if (showJump)
                {
                    doThisButtonImg.color = ga.IsCrisis ? CrisisRed : Amber;
                    doThisButtonLabel.color = ga.IsCrisis ? Color.white : Navy;
                    doThisButtonLabel.text = ga.OpenPlanetMap
                        ? "DO THIS: Map >"
                        : ga.TargetSector != c.ActiveCampIndex
                            ? "DO THIS: " + ga.CampName + " >"
                            : "DO THIS: " + ga.CampName;
                }
            }

            List<WarmingPlanStep> steps;
            if (selectedSector == 0)
            {
                campLine.text = "LANDING BASIN — COMMAND, INDEPENDENCE & WARMING  ·  Founded  ·  " + (MainGameRealisticPlanetData.Enabled ? c.WarmingDeadlineChip() : "Deadline: Yr " + MainGameColony.WarmingDeadlineYear + " (0°C)");
                LayoutLanding();
                steps = MainGameWarmingPlan.Build(c);
                for (int i = 0; i < rows.Count; i++)
                    if (i < steps.Count) FillRow(i, steps[i]); else rowGos[i].SetActive(false);
                nextLine.text = MainGameWarmingPlan.NextActionLine(steps);
            }
            else
            {
                var v = c.BuildCampPlan(selectedSector);
                campLine.text = v.Mission + "  ·  " + (v.Founded ? "Founded" : "Not founded yet — open Planet Map to found") + "  ·  " + v.Deadline;
                foreach (var a in actRts) a.gameObject.SetActive(false);
                steps = v.Steps;
                float y = 4f;
                for (int i = 0; i < rows.Count; i++)
                {
                    if (i >= steps.Count) { rowGos[i].SetActive(false); continue; }
                    rowGos[i].SetActive(true);
                    rowRts[i].sizeDelta = new Vector2(-48f, RowH + 8f);
                    rowRts[i].anchoredPosition = new Vector2(0f, -y);
                    y += RowStep + 8f;
                    FillRow(i, steps[i]);
                }
                bool allDone = true;
                foreach (var st in steps) if (!st.Done) allDone = false;
                nextLine.text = allDone ? "All " + v.TabLabel + " plan steps done." : MainGameWarmingPlan.NextActionLine(steps);
                SetListHeight(y);
            }
        }
    }
}
