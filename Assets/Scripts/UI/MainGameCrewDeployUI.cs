using System;
using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// HGW-424 Feature 1 UI: Non-combat XCOM-style Crew Select modal (before any Globe mission launches)
    /// and Mission Debrief & Commendation screen (on mission completion).
    /// Bold navy studio palette; zero clutter; intuitive without instructions.
    /// </summary>
    public sealed class MainGameCrewDeployUI : MonoBehaviour
    {
        static MainGameCrewDeployUI instance;
        public static bool IsOpen => instance != null && ((instance.selectPanel != null && instance.selectPanel.activeSelf) || (instance.debriefPanel != null && instance.debriefPanel.activeSelf));
        public static bool IsSelectOpen => instance != null && instance.selectPanel != null && instance.selectPanel.activeSelf;
        public static bool IsDebriefOpen => instance != null && instance.debriefPanel != null && instance.debriefPanel.activeSelf;

        static readonly Color NavyBg = new Color(0.055f, 0.095f, 0.165f, 0.97f);
        static readonly Color PanelBg = new Color(0.085f, 0.145f, 0.240f, 0.96f);
        static readonly Color CardBg = new Color(0.110f, 0.185f, 0.295f, 0.96f);
        static readonly Color CardSelBg = new Color(0.140f, 0.340f, 0.460f, 0.98f);
        static readonly Color AccentCyan = new Color(0.32f, 0.88f, 1.00f, 1f);
        static readonly Color AccentGold = new Color(1.00f, 0.84f, 0.30f, 1f);
        static readonly Color AccentGreen = new Color(0.28f, 0.86f, 0.54f, 1f);
        static readonly Color AccentAmber = new Color(0.96f, 0.62f, 0.20f, 1f);
        static readonly Color AccentRed = new Color(0.92f, 0.32f, 0.28f, 1f);

        GameObject rootCanvasGo;
        RectTransform crewSelectCard;
        RectTransform crewFooter;
        bool qrfEditorMode;
        string qrfEditingTeamId = "";
        Action onQrfSavedCallback;
        GameObject selectPanel;
        GameObject debriefPanel;

        // Crew select state
        MainGameColony activeColony;
        MainGameGlobeAnomalySave activeMission;
        Action onLaunchedCallback;
        readonly List<int> selectedCrewIds = new();
        MainGameVehicle selectedVehicle = MainGameVehicle.PressurizedRover;
        MissionGearLoadout selectedGear = MissionGearLoadout.StandardFieldKit;

        // Crew select UI refs
        TMP_Text headerBadge;
        TMP_Text titleText;
        TMP_Text subtitleText;
        TMP_Text roleHintText;
        TMP_Text workforceText;
        TMP_Text errorText;
        Transform crewListContent;
        Button roverBtn;
        Image roverBtnImg;
        TMP_Text roverBtnLabel;
        Button hopperBtn;
        Image hopperBtnImg;
        TMP_Text hopperBtnLabel;
        readonly Button[] gearBtns = new Button[4];
        readonly Image[] gearBtnImgs = new Image[4];
        readonly TMP_Text[] gearBtnLabels = new TMP_Text[4];
        TMP_Text oddsPctText;
        Image oddsFillImg;
        RectTransform oddsFillRt;
        TMP_Text oddsBreakdownText;
        TMP_Text etaText;
        Button launchBtn;
        Image launchBtnImg;
        TMP_Text launchBtnLabel;

        // Debrief UI refs
        Image debriefHeaderBg;
        TMP_Text debriefHeaderText;
        TMP_Text debriefTitleText;
        TMP_Text debriefOddsRollText;
        TMP_Text debriefSummaryText;
        TMP_Text debriefRewardText;
        Transform debriefCrewContent;
        Action onDebriefClosedCallback;

        public static MainGameCrewDeployUI Ensure(Transform parent = null)
        {
            if (instance != null) return instance;
            var go = new GameObject("MainGameCrewDeployUI");
            if (parent != null) go.transform.SetParent(parent, false);
            else DontDestroyOnLoad(go);
            instance = go.AddComponent<MainGameCrewDeployUI>();
            instance.BuildUi(parent);
            return instance;
        }

        public static void OpenForMission(MainGameColony colony, MainGameGlobeAnomalySave mission, Transform parent, Action onLaunched)
        {
            if (colony == null || mission == null) return;
            var ui = Ensure(parent);
            ui.ShowSelect(colony, mission, onLaunched);
        }

        /// <summary>HGW-425: the crew-select screen doubles as the QRF team editor (new team when teamId is empty).</summary>
        public static void OpenForQrfTeam(MainGameColony colony, string teamId, Transform parent, Action onSaved)
        {
            if (colony == null) return;
            var ui = Ensure(parent);
            ui.qrfEditorMode = true;
            ui.qrfEditingTeamId = teamId ?? "";
            ui.onQrfSavedCallback = onSaved;
            ui.ShowSelect(colony, null, null);
        }

        public static void OpenDebrief(MainGameColony colony, MainGameMissionDebrief debrief, Transform parent, Action onClosed)
        {
            if (colony == null || debrief == null) return;
            var ui = Ensure(parent);
            ui.ShowDebrief(colony, debrief, onClosed);
        }

        public static void CloseAll()
        {
            if (instance == null) return;
            if (instance.selectPanel != null) instance.selectPanel.SetActive(false);
            if (instance.debriefPanel != null) instance.debriefPanel.SetActive(false);
        }

        void BuildUi(Transform parent)
        {
            // HGW-425 cosmetic fix: always use a dedicated full-screen overlay canvas (the Planet Map canvas is not
            // guaranteed to be screen-centred), above the guide spotlight (6100) so nothing draws over the modal.
            rootCanvasGo = new GameObject("CrewDeployCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            rootCanvasGo.transform.SetParent(transform, false);
            var c = rootCanvasGo.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 6300;
            var cs = rootCanvasGo.GetComponent<CanvasScaler>();
            cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            cs.referenceResolution = new Vector2(1920f, 1080f);
            cs.matchWidthOrHeight = 0.5f;
            Transform root = rootCanvasGo.transform;

            BuildSelectPanel(root);
            BuildDebriefPanel(root);
        }

        void BuildSelectPanel(Transform root)
        {
            selectPanel = MakeRect("CrewSelectOverlay", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var dim = selectPanel.AddComponent<Image>();
            dim.color = new Color(0.02f, 0.04f, 0.08f, 0.90f); // full-screen blocker: hides the Globe cards behind
            dim.raycastTarget = true;

            var card = MakeRect("CrewSelectCard", selectPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1140f, 680f));
            crewSelectCard = card.GetComponent<RectTransform>();
            var cardImg = card.AddComponent<Image>();
            cardImg.color = NavyBg;
            AddOutline(card, AccentCyan, 2f);

            // Header bar
            var hdr = MakeRect("Header", card.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -38f), new Vector2(0f, 76f));
            hdr.AddComponent<Image>().color = new Color(0.07f, 0.14f, 0.25f, 1f);
            headerBadge = MakeText(hdr.transform, "Badge", "CREW DEPLOYMENT", 13f, FontStyles.Bold, AccentGold, new Vector2(204f, 18f), new Vector2(360f, 22f), TextAlignmentOptions.Left);
            titleText = MakeText(hdr.transform, "Title", "Mission Title", 24f, FontStyles.Bold, Color.white, new Vector2(364f, -10f), new Vector2(680f, 34f), TextAlignmentOptions.Left);
            subtitleText = MakeText(hdr.transform, "Subtitle", "Distance & location", 14f, FontStyles.Normal, new Color(0.75f, 0.88f, 1f, 1f), new Vector2(918f, 8f), new Vector2(396f, 24f), TextAlignmentOptions.Right);
            roleHintText = MakeText(hdr.transform, "RoleHint", "Recommended: Engineer, Medic", 14f, FontStyles.Bold, AccentCyan, new Vector2(918f, -16f), new Vector2(396f, 24f), TextAlignmentOptions.Right);

            // Left column: Specialist Roster
            var left = MakeRect("LeftCol", card.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(296f, -38f), new Vector2(544f, -168f));
            left.AddComponent<Image>().color = PanelBg;
            MakeText(left.transform, "RosterTitle", "SELECT SPECIALIST CREW (UP TO 4)", 15f, FontStyles.Bold, AccentCyan, new Vector2(16f, -22f), new Vector2(360f, 24f), TextAlignmentOptions.Left, topLeft: true);
            workforceText = MakeText(left.transform, "Workforce", "Camp Workforce: 6 -> 4 while away", 13f, FontStyles.Bold, AccentGold, new Vector2(16f, -44f), new Vector2(510f, 22f), TextAlignmentOptions.Left, topLeft: true);

            var scrollGo = MakeRect("CrewScroll", left.transform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(-4f, -34f), new Vector2(-20f, -84f));
            scrollGo.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);
            scrollGo.AddComponent<RectMask2D>();
            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            scroll.viewport = scrollGo.GetComponent<RectTransform>();

            var listGo = MakeRect("CrewList", scrollGo.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            var listRt = listGo.GetComponent<RectTransform>();
            listRt.pivot = new Vector2(0.5f, 1f);
            listRt.offsetMin = new Vector2(0f, 0f);
            listRt.offsetMax = new Vector2(0f, 0f);
            var fitter = listGo.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = listRt;
            var vlg = listGo.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 2, 2);
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            crewListContent = listGo.transform;

            // Right column: Vehicle, Gear, Live Success Odds
            var right = MakeRect("RightCol", card.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-296f, -38f), new Vector2(544f, -168f));
            right.AddComponent<Image>().color = PanelBg;

            MakeText(right.transform, "VehTitle", "TRANSPORT VEHICLE", 14f, FontStyles.Bold, AccentCyan, new Vector2(16f, -20f), new Vector2(300f, 22f), TextAlignmentOptions.Left, topLeft: true);
            roverBtn = MakeButton(right.transform, "RoverBtn", "PRESSURIZED ROVER", new Vector2(142f, -64f), new Vector2(248f, 48f), CardSelBg, () => { selectedVehicle = MainGameVehicle.PressurizedRover; RefreshSelectUi(); }, out roverBtnImg, out roverBtnLabel, topLeft: true);
            hopperBtn = MakeButton(right.transform, "HopperBtn", "HOPPER", new Vector2(402f, -64f), new Vector2(248f, 48f), CardBg, () => { if (activeColony != null && activeColony.HasHopper) { selectedVehicle = MainGameVehicle.Hopper; RefreshSelectUi(); } }, out hopperBtnImg, out hopperBtnLabel, topLeft: true);

            MakeText(right.transform, "GearTitle", "MISSION GEAR LOADOUT", 14f, FontStyles.Bold, AccentCyan, new Vector2(16f, -110f), new Vector2(320f, 22f), TextAlignmentOptions.Left, topLeft: true);
            for (int i = 0; i < 4; i++)
            {
                int captured = i;
                int row = i / 2;
                int col = i % 2;
                float x = col == 0 ? 142f : 402f;
                float y = -152f - row * 54f;
                gearBtns[i] = MakeButton(right.transform, $"GearBtn_{i}", MainGameColony.GearName((MissionGearLoadout)i),
                    new Vector2(x, y), new Vector2(248f, 46f), CardBg,
                    () => { selectedGear = (MissionGearLoadout)captured; RefreshSelectUi(); },
                    out gearBtnImgs[i], out gearBtnLabels[i], topLeft: true, fontSize: 12.5f);
            }

            // Live Success Odds Box
            var oddsBox = MakeRect("OddsBox", right.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -342f), new Vector2(-32f, 210f));
            oddsBox.AddComponent<Image>().color = new Color(0.055f, 0.100f, 0.175f, 1f);
            AddOutline(oddsBox, new Color(0.24f, 0.56f, 0.78f, 0.8f), 1.5f);

            MakeText(oddsBox.transform, "OddsHdr", "LIVE SUCCESS ODDS", 13f, FontStyles.Bold, AccentCyan, new Vector2(16f, -18f), new Vector2(240f, 20f), TextAlignmentOptions.Left, topLeft: true);
            oddsPctText = MakeText(oddsBox.transform, "OddsPct", "78%", 36f, FontStyles.Bold, AccentGreen, new Vector2(320f, -26f), new Vector2(176f, 42f), TextAlignmentOptions.Right, topLeft: true);

            var barBg = MakeRect("BarBg", oddsBox.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -60f), new Vector2(-32f, 14f));
            barBg.AddComponent<Image>().color = new Color(0.12f, 0.18f, 0.28f, 1f);
            var barFill = MakeRect("BarFill", barBg.transform, new Vector2(0f, 0f), new Vector2(0.75f, 1f), Vector2.zero, Vector2.zero);
            oddsFillImg = barFill.AddComponent<Image>();
            oddsFillImg.color = AccentGreen;
            oddsFillRt = barFill.GetComponent<RectTransform>();

            etaText = MakeText(oddsBox.transform, "Eta", "Transit: 2.1d each way · On-Site: 7.0d", 13f, FontStyles.Bold, AccentGold, new Vector2(16f, -84f), new Vector2(480f, 22f), TextAlignmentOptions.Left, topLeft: true);
            oddsBreakdownText = MakeText(oddsBox.transform, "Breakdown", "", 12.5f, FontStyles.Normal, new Color(0.84f, 0.92f, 1f, 1f), new Vector2(16f, -148f), new Vector2(480f, 108f), TextAlignmentOptions.TopLeft, topLeft: true);

            // Footer bar: Error + Launch + Cancel
            errorText = MakeText(card.transform, "Error", "", 13.5f, FontStyles.Bold, AccentRed, new Vector2(24f, 34f), new Vector2(560f, 26f), TextAlignmentOptions.Left, bottomLeft: true);
            MakeButton(card.transform, "CancelBtn", "CANCEL", new Vector2(-290f, 38f), new Vector2(160f, 46f), new Color(0.22f, 0.26f, 0.34f, 1f), () => selectPanel.SetActive(false), out _, out _, bottomRight: true);
            launchBtn = MakeButton(card.transform, "LaunchBtn", "LAUNCH CREW", new Vector2(-118f, 38f), new Vector2(216f, 46f), new Color(0.14f, 0.56f, 0.36f, 1f), OnLaunchPressed, out launchBtnImg, out launchBtnLabel, bottomRight: true);
            crewFooter = MakeRect("FooterBar", card.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 38f), new Vector2(0f, 76f)).GetComponent<RectTransform>();
            crewFooter.gameObject.AddComponent<Image>().color = new Color(0.045f, 0.080f, 0.140f, 1f);
            crewFooter.transform.SetAsLastSibling();
            errorText.transform.SetAsLastSibling();
            crewFooter.parent.Find("CancelBtn").SetAsLastSibling();
            launchBtn.transform.SetAsLastSibling();

            selectPanel.SetActive(false);
        }

        void BuildDebriefPanel(Transform root)
        {
            debriefPanel = MakeRect("MissionDebriefOverlay", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            debriefPanel.AddComponent<Image>().color = new Color(0.02f, 0.04f, 0.08f, 0.80f);

            var card = MakeRect("DebriefCard", debriefPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820f, 560f));
            card.AddComponent<Image>().color = NavyBg;
            AddOutline(card, AccentGold, 2f);

            var hdr = MakeRect("DebriefHdr", card.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -32f), new Vector2(0f, 64f));
            debriefHeaderBg = hdr.AddComponent<Image>();
            debriefHeaderBg.color = new Color(0.10f, 0.44f, 0.34f, 1f);
            debriefHeaderText = MakeText(hdr.transform, "HdrTxt", "MISSION SUCCESS", 16f, FontStyles.Bold, Color.white, new Vector2(284f, 0f), new Vector2(520f, 28f), TextAlignmentOptions.Left);
            debriefOddsRollText = MakeText(hdr.transform, "OddsRoll", "Odds 82% - Roll 28", 14f, FontStyles.Bold, AccentGold, new Vector2(672f, 0f), new Vector2(246f, 28f), TextAlignmentOptions.Right);

            debriefTitleText = MakeText(card.transform, "DebriefTitle", "Mission Name", 24f, FontStyles.Bold, Color.white, new Vector2(24f, -88f), new Vector2(772f, 34f), TextAlignmentOptions.Left, topLeft: true);
            debriefSummaryText = MakeText(card.transform, "DebriefSummary", "", 14.5f, FontStyles.Normal, new Color(0.88f, 0.94f, 1f, 1f), new Vector2(24f, -130f), new Vector2(772f, 44f), TextAlignmentOptions.TopLeft, topLeft: true);
            debriefRewardText = MakeText(card.transform, "DebriefReward", "", 14.5f, FontStyles.Bold, AccentGreen, new Vector2(24f, -174f), new Vector2(772f, 36f), TextAlignmentOptions.TopLeft, topLeft: true);

            MakeText(card.transform, "CrewHdr", "CREW REPORT & COMMENDATIONS", 14f, FontStyles.Bold, AccentCyan, new Vector2(24f, -214f), new Vector2(400f, 24f), TextAlignmentOptions.Left, topLeft: true);
            // HGW-425: clip the crew report inside the card above the CONTINUE footer so rows never spill or cover the button.
            var viewport = MakeRect("DebriefCrewViewport", card.transform, new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            var vrt = viewport.GetComponent<RectTransform>();
            vrt.offsetMin = new Vector2(24f, 96f);
            vrt.offsetMax = new Vector2(-24f, -242f);
            viewport.AddComponent<RectMask2D>();
            var listGo = MakeRect("DebriefCrewList", viewport.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            var lrt = listGo.GetComponent<RectTransform>();
            lrt.pivot = new Vector2(0.5f, 1f);
            lrt.offsetMin = new Vector2(0f, 0f);
            lrt.offsetMax = new Vector2(0f, 0f);
            var fit = listGo.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = viewport.AddComponent<ScrollRect>();
            scroll.content = lrt;
            scroll.viewport = vrt;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 24f;
            var vlg = listGo.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 8f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            debriefCrewContent = listGo.transform;

            MakeButton(card.transform, "ContinueBtn", "CONTINUE", new Vector2(0f, 38f), new Vector2(220f, 46f), new Color(0.14f, 0.48f, 0.68f, 1f), OnDebriefContinue, out _, out _, bottomCenter: true);
            debriefPanel.SetActive(false);
        }

        void FitCardToScreen()
        {
            if (crewSelectCard == null || rootCanvasGo == null) return;
            var crt = rootCanvasGo.GetComponent<RectTransform>();
            float w = crt.rect.width, h = crt.rect.height;
            if (w < 10f || h < 10f) return;
            float s = Mathf.Min(1f, (w - 32f) / 1140f, (h - 32f) / 680f);
            crewSelectCard.localScale = Vector3.one * Mathf.Max(0.4f, s);
            crewSelectCard.anchoredPosition = Vector2.zero;
        }

        readonly System.Collections.Generic.List<GameObject> hiddenBehindModal = new();

        /// <summary>HGW-425 cosmetic fix: Globe pin cards / guide callouts that draw on their own canvases are hidden while the modal is open.</summary>
        void HideBehindModal(bool modalOpen)
        {
            if (modalOpen)
            {
                foreach (var rt in FindObjectsByType<RectTransform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (rt == null || !rt.gameObject.activeSelf) continue;
                    string n = rt.gameObject.name;
                    if (n == "Geoscape Anomaly Card" || n == "GuideCallout" || n == "GuideSpotlightFrame" || n.StartsWith("GuideFrame", StringComparison.Ordinal))
                    {
                        rt.gameObject.SetActive(false);
                        if (!hiddenBehindModal.Contains(rt.gameObject)) hiddenBehindModal.Add(rt.gameObject);
                    }
                }
            }
            else if (hiddenBehindModal.Count > 0)
            {
                foreach (var go in hiddenBehindModal) if (go != null) go.SetActive(true);
                hiddenBehindModal.Clear();
            }
        }

        void LateUpdate()
        {
            bool modalOpen = (selectPanel != null && selectPanel.activeSelf) || (debriefPanel != null && debriefPanel.activeSelf);
            if (selectPanel != null && selectPanel.activeSelf) FitCardToScreen();
            HideBehindModal(modalOpen);
        }

        void ShowSelect(MainGameColony colony, MainGameGlobeAnomalySave mission, Action onLaunched)
        {
            if (mission != null) { qrfEditorMode = false; qrfEditingTeamId = ""; }
            activeColony = colony;
            activeMission = mission;
            onLaunchedCallback = onLaunched;
            selectedCrewIds.Clear();
            selectedGear = MissionGearLoadout.StandardFieldKit;
            selectedVehicle = colony.HasHopper ? MainGameVehicle.Hopper : MainGameVehicle.PressurizedRover;

            if (qrfEditorMode)
            {
                var team = colony.FindQrfTeam(qrfEditingTeamId);
                if (team != null)
                {
                    selectedCrewIds.AddRange(team.crewIds);
                    selectedVehicle = team.VehicleKind == MainGameVehicle.Hopper && colony.HasHopper ? MainGameVehicle.Hopper : MainGameVehicle.PressurizedRover;
                    selectedGear = team.GearKind;
                }
                else
                {
                    // Suggest a balanced first team: one of each field role, best skill first.
                    var pool = colony.GetQrfAssignableColonists("");
                    for (int role = 0; role < 4 && selectedCrewIds.Count < 4; role++)
                        for (int i = 0; i < pool.Count; i++)
                            if ((int)MainGameColony.GetColonistFieldRole(pool[i]) == role) { selectedCrewIds.Add(pool[i].Id); break; }
                }
                activeMission = colony.FindQrfDispatchCandidate();
                errorText.text = "";
                selectPanel.SetActive(true);
                selectPanel.transform.SetAsLastSibling();
                FitCardToScreen();
                RefreshSelectUi();
                return;
            }

            // Pre-select up to 2 best-matching specialists so odds are live immediately
            var avail = colony.GetDeployableColonists();
            MainGameColony.RecommendedRolesFor(mission, out var primary, out var secondary);
            for (int i = 0; i < avail.Count && selectedCrewIds.Count < 2; i++)
            {
                var r = MainGameColony.GetColonistFieldRole(avail[i]);
                if (r == primary || r == secondary) selectedCrewIds.Add(avail[i].Id);
            }
            for (int i = 0; i < avail.Count && selectedCrewIds.Count < 2; i++)
            {
                if (!selectedCrewIds.Contains(avail[i].Id)) selectedCrewIds.Add(avail[i].Id);
            }

            errorText.text = "";
            selectPanel.SetActive(true);
            selectPanel.transform.SetAsLastSibling();
            FitCardToScreen();
            RefreshSelectUi();
        }

        void RefreshSelectUi()
        {
            if (activeColony == null) return;
            if (activeMission == null && !qrfEditorMode) return;
            if (qrfEditorMode) { RefreshQrfEditorUi(); return; }
            var prev = activeColony.ComputeMissionOddsPreview(activeMission, activeColony.ActiveCampIndex, selectedCrewIds, selectedVehicle, selectedGear);

            string kind = MainGameColony.MissionKindLabelFor(activeMission).ToUpperInvariant();
            headerBadge.text = MainGameUiText.SanitizeForTmp($"CREW DEPLOYMENT  -  {kind}");
            titleText.text = MainGameUiText.SanitizeForTmp(activeMission.name);
            string campName = activeColony.ActiveCampIndex >= 0 && activeColony.ActiveCampIndex < activeColony.PlanetSectors.Count
                ? activeColony.PlanetSectors[activeColony.ActiveCampIndex].Def.Name : "Landing Basin";
            subtitleText.text = MainGameUiText.SanitizeForTmp($"From {campName}  -  {Mathf.RoundToInt(prev.DistanceKm)} km");
            roleHintText.text = MainGameUiText.SanitizeForTmp($"Recommended: {MainGameColony.FieldRoleName(prev.PrimaryRole)} + {MainGameColony.FieldRoleName(prev.SecondaryRole)}");

            var avail = activeColony.GetDeployableColonists();
            int remainingWorkers = Math.Max(0, avail.Count - selectedCrewIds.Count);
            workforceText.text = MainGameUiText.SanitizeForTmp($"Selected: {selectedCrewIds.Count}/{MainGameColony.MaxDeployCrewSize}  -  Camp Workforce: {avail.Count} -> {remainingWorkers} while away");

            // Rebuild crew rows
            for (int i = crewListContent.childCount - 1; i >= 0; i--)
                Destroy(crewListContent.GetChild(i).gameObject);

            int shown = avail.Count; // HGW-425: full list inside the clipped ScrollRect
            for (int i = 0; i < shown; i++)
            {
                var col = avail[i];
                bool isSel = selectedCrewIds.Contains(col.Id);
                var role = MainGameColony.GetColonistFieldRole(col);
                bool matchesRec = role == prev.PrimaryRole || role == prev.SecondaryRole;
                int commCount = activeColony.GetColonistCommendationCount(col.Id);

                var rowGo = new GameObject($"CrewRow_{col.Id}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
                rowGo.transform.SetParent(crewListContent, false);
                rowGo.GetComponent<LayoutElement>().preferredHeight = 46f;
                var img = rowGo.GetComponent<Image>();
                img.color = isSel ? CardSelBg : CardBg;
                AddOutline(rowGo, isSel ? AccentCyan : new Color(0.20f, 0.30f, 0.44f, 0.7f), isSel ? 2f : 1f);

                int cid = col.Id;
                rowGo.GetComponent<Button>().onClick.AddListener(() => ToggleCrew(cid));

                // Role chip
                var chip = MakeRect("RoleChip", rowGo.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(36f, 0f), new Vector2(54f, 32f));
                chip.AddComponent<Image>().color = RoleColor(role);
                MakeText(chip.transform, "R", MainGameColony.FieldRoleShort(role), 13f, FontStyles.Bold, new Color(0.05f, 0.08f, 0.14f, 1f), new Vector2(27f, 0f), new Vector2(54f, 30f), TextAlignmentOptions.Center);

                string recTag = matchesRec ? " [MATCH]" : "";
                string commTag = commCount > 0 ? $" [*{commCount}]" : "";
                MakeText(rowGo.transform, "Name", MainGameUiText.SanitizeForTmp($"{col.Name}{commTag}"), 15f, FontStyles.Bold, Color.white, new Vector2(215f, 9f), new Vector2(280f, 22f), TextAlignmentOptions.Left);
                MakeText(rowGo.transform, "Sub", MainGameUiText.SanitizeForTmp($"{MainGameColony.FieldRoleName(role)} - {MainGameColony.SkillRankName(col.Skill)} ({col.Experience} XP){recTag}"),
                    12.5f, FontStyles.Normal, matchesRec ? AccentGold : new Color(0.76f, 0.86f, 0.96f, 1f), new Vector2(215f, -11f), new Vector2(290f, 20f), TextAlignmentOptions.Left);

                MakeText(rowGo.transform, "Sel", isSel ? "[OK] IN CREW" : "SELECT", 12.5f, FontStyles.Bold, isSel ? AccentGreen : new Color(0.68f, 0.78f, 0.90f, 1f), new Vector2(444f, 0f), new Vector2(110f, 26f), TextAlignmentOptions.Right);
            }

            if (avail.Count == 0)
            {
                var emptyGo = new GameObject("EmptyCrew", typeof(RectTransform), typeof(LayoutElement));
                emptyGo.transform.SetParent(crewListContent, false);
                emptyGo.GetComponent<LayoutElement>().preferredHeight = 48f;
                MakeText(emptyGo.transform, "Msg", "No healthy available specialists at this camp.", 14f, FontStyles.Bold, AccentRed, new Vector2(250f, 0f), new Vector2(480f, 32f), TextAlignmentOptions.Center);
            }

            // Vehicle buttons with realistic travel times
            float roverDays = activeColony.ComputeRealisticTravelDays(prev.DistanceKm, MainGameVehicle.PressurizedRover);
            float hopperDays = activeColony.ComputeRealisticTravelDays(prev.DistanceKm, MainGameVehicle.Hopper);
            roverBtnImg.color = selectedVehicle == MainGameVehicle.PressurizedRover ? CardSelBg : CardBg;
            roverBtnLabel.text = MainGameUiText.SanitizeForTmp($"PRESSURIZED ROVER\n{MainGameAgeEventData.Short(roverDays)} each way (+4%)");
            bool canHop = activeColony.HasHopper;
            hopperBtn.interactable = canHop;
            hopperBtnImg.color = !canHop ? new Color(0.14f, 0.16f, 0.20f, 0.85f) : (selectedVehicle == MainGameVehicle.Hopper ? CardSelBg : CardBg);
            hopperBtnLabel.text = MainGameUiText.SanitizeForTmp(canHop
                ? $"HOPPER\n{MainGameAgeEventData.Short(hopperDays)} each way (+6%)"
                : "HOPPER\n(Not Built Yet)");

            // Gear buttons
            int mats = activeColony.GetStock(MainGameResourceId.Minerals);
            for (int i = 0; i < 4; i++)
            {
                var g = (MissionGearLoadout)i;
                int cost = MainGameColony.GearMaterialsCost(g);
                bool afford = mats >= cost;
                gearBtns[i].interactable = afford;
                gearBtnImgs[i].color = !afford ? new Color(0.14f, 0.16f, 0.20f, 0.8f) : (selectedGear == g ? CardSelBg : CardBg);
                gearBtnLabels[i].text = MainGameUiText.SanitizeForTmp($"{MainGameColony.GearName(g)}\n{(cost > 0 ? $"{cost} Mat" : "Free")}");
            }

            // Live Success Odds
            Color oddsCol = prev.TotalOddsPct >= 75 ? AccentGreen : (prev.TotalOddsPct >= 50 ? AccentGold : AccentRed);
            oddsPctText.text = $"{prev.TotalOddsPct}%";
            oddsPctText.color = oddsCol;
            oddsFillImg.color = oddsCol;
            oddsFillRt.anchorMax = new Vector2(Mathf.Clamp01(prev.TotalOddsPct / 100f), 1f);
            etaText.text = MainGameUiText.SanitizeForTmp($"Transit: {MainGameAgeEventData.Short(prev.TravelDaysOneWay)} each way  -  On-Site: {MainGameAgeEventData.Short(prev.WorkDays)}");
            oddsBreakdownText.text = MainGameUiText.SanitizeForTmp(string.Join("\n", prev.BreakdownLines));

            bool canLaunch = selectedCrewIds.Count > 0;
            launchBtn.interactable = canLaunch;
            launchBtnImg.color = canLaunch ? new Color(0.14f, 0.56f, 0.36f, 1f) : new Color(0.20f, 0.24f, 0.30f, 0.85f);
            launchBtnLabel.text = canLaunch ? $"LAUNCH CREW ({prev.TotalOddsPct}%)" : "SELECT CREW";
        }

        void ToggleCrew(int colonistId)
        {
            if (selectedCrewIds.Contains(colonistId))
            {
                selectedCrewIds.Remove(colonistId);
            }
            else if (selectedCrewIds.Count < MainGameColony.MaxDeployCrewSize)
            {
                selectedCrewIds.Add(colonistId);
            }
            errorText.text = "";
            RefreshSelectUi();
        }

        void RefreshQrfEditorUi()
        {
            var colony = activeColony;
            var team = colony.FindQrfTeam(qrfEditingTeamId);
            string teamName = team != null ? team.name : colony.NextQrfCallSign();
            headerBadge.text = MainGameUiText.SanitizeForTmp(team != null ? "QRF TEAM EDITOR" : "FORM QRF TEAM");
            titleText.text = MainGameUiText.SanitizeForTmp(teamName.ToUpperInvariant());
            string station = colony.CampNameOf(team != null ? team.homeSector : colony.ActiveCampIndex);
            subtitleText.text = MainGameUiText.SanitizeForTmp($"Station: {station}  -  QRF {colony.QrfTeams.Count}/{colony.MaxQrfTeams()}");
            roleHintText.text = "Emergency response crew  -  Geologist, Medic, Engineer, Pilot";

            var avail = colony.GetQrfAssignableColonists(team != null ? team.teamId : "");
            int remainingWorkers = Math.Max(0, avail.Count - selectedCrewIds.Count);
            workforceText.text = MainGameUiText.SanitizeForTmp($"Selected: {selectedCrewIds.Count}/{MainGameColony.MaxDeployCrewSize}  -  Camp Workforce: {avail.Count} -> {remainingWorkers} on standby");

            for (int i = crewListContent.childCount - 1; i >= 0; i--)
                Destroy(crewListContent.GetChild(i).gameObject);
            for (int i = 0; i < avail.Count; i++)
            {
                var col = avail[i];
                bool isSel = selectedCrewIds.Contains(col.Id);
                var role = MainGameColony.GetColonistFieldRole(col);
                int commCount = colony.GetColonistCommendationCount(col.Id);
                var rowGo = new GameObject($"CrewRow_{col.Id}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
                rowGo.transform.SetParent(crewListContent, false);
                rowGo.GetComponent<LayoutElement>().preferredHeight = 46f;
                rowGo.GetComponent<Image>().color = isSel ? CardSelBg : CardBg;
                AddOutline(rowGo, isSel ? AccentCyan : new Color(0.20f, 0.30f, 0.44f, 0.7f), isSel ? 2f : 1f);
                int cid = col.Id;
                rowGo.GetComponent<Button>().onClick.AddListener(() => ToggleCrew(cid));
                var chip = MakeRect("RoleChip", rowGo.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(36f, 0f), new Vector2(54f, 32f));
                chip.AddComponent<Image>().color = RoleColor(role);
                MakeText(chip.transform, "R", MainGameColony.FieldRoleShort(role), 13f, FontStyles.Bold, new Color(0.05f, 0.08f, 0.14f, 1f), new Vector2(27f, 0f), new Vector2(54f, 30f), TextAlignmentOptions.Center);
                string commTag = commCount > 0 ? $" [*{commCount}]" : "";
                MakeText(rowGo.transform, "Name", MainGameUiText.SanitizeForTmp($"{col.Name}{commTag}"), 15f, FontStyles.Bold, Color.white, new Vector2(215f, 9f), new Vector2(280f, 22f), TextAlignmentOptions.Left);
                MakeText(rowGo.transform, "Sub", MainGameUiText.SanitizeForTmp($"{MainGameColony.FieldRoleName(role)} - {MainGameColony.SkillRankName(col.Skill)} ({col.Experience} XP)"),
                    12.5f, FontStyles.Normal, new Color(0.76f, 0.86f, 0.96f, 1f), new Vector2(215f, -11f), new Vector2(290f, 20f), TextAlignmentOptions.Left);
                MakeText(rowGo.transform, "Sel", isSel ? "[OK] ON TEAM" : "SELECT", 12.5f, FontStyles.Bold, isSel ? AccentGreen : new Color(0.68f, 0.78f, 0.90f, 1f), new Vector2(444f, 0f), new Vector2(110f, 26f), TextAlignmentOptions.Right);
            }

            MissionOddsPreview prev = null;
            float distKm = 0f;
            if (activeMission != null)
            {
                var probe = new MainGameQrfTeamSave { teamId = team != null ? team.teamId : "", name = teamName, homeSector = team != null ? team.homeSector : colony.ActiveCampIndex, teamXp = team != null ? team.teamXp : 0 };
                probe.crewIds.AddRange(selectedCrewIds);
                probe.vehicle = (int)selectedVehicle;
                probe.gear = (int)selectedGear;
                prev = colony.ComputeQrfOddsPreview(probe, activeMission);
                distKm = prev.DistanceKm;
            }
            float roverDays = prev != null ? colony.ComputeRealisticTravelDays(distKm, MainGameVehicle.PressurizedRover) : 0f;
            float hopperDays = prev != null ? colony.ComputeRealisticTravelDays(distKm, MainGameVehicle.Hopper) : 0f;
            roverBtnImg.color = selectedVehicle == MainGameVehicle.PressurizedRover ? CardSelBg : CardBg;
            roverBtnLabel.text = MainGameUiText.SanitizeForTmp(prev != null ? $"PRESSURIZED ROVER\n{MainGameAgeEventData.Short(roverDays)} response (+4%)" : "PRESSURIZED ROVER\n336 km/sol (+4%)");
            bool canHop = colony.HasHopper;
            hopperBtn.interactable = canHop;
            hopperBtnImg.color = !canHop ? new Color(0.14f, 0.16f, 0.20f, 0.85f) : (selectedVehicle == MainGameVehicle.Hopper ? CardSelBg : CardBg);
            hopperBtnLabel.text = MainGameUiText.SanitizeForTmp(canHop ? (prev != null ? $"HOPPER\n{MainGameAgeEventData.Short(hopperDays)} response (+6%)" : "HOPPER\n(+6%)") : "HOPPER\n(Not Built Yet)");
            int mats = colony.GetStock(MainGameResourceId.Minerals);
            for (int i = 0; i < 4; i++)
            {
                var g = (MissionGearLoadout)i;
                int cost = MainGameColony.GearMaterialsCost(g);
                gearBtns[i].interactable = true;
                gearBtnImgs[i].color = selectedGear == g ? CardSelBg : CardBg;
                gearBtnLabels[i].text = MainGameUiText.SanitizeForTmp($"{MainGameColony.GearName(g)}\n{(cost > 0 ? $"{cost} Mat per call" : "Free")}");
            }
            if (prev != null && selectedCrewIds.Count > 0)
            {
                Color oddsCol = prev.TotalOddsPct >= 75 ? AccentGreen : (prev.TotalOddsPct >= 50 ? AccentGold : AccentRed);
                oddsPctText.text = $"{prev.TotalOddsPct}%";
                oddsPctText.color = oddsCol;
                oddsFillImg.color = oddsCol;
                oddsFillRt.anchorMax = new Vector2(Mathf.Clamp01(prev.TotalOddsPct / 100f), 1f);
                etaText.text = MainGameUiText.SanitizeForTmp($"If sent to {activeMission.name}: {Mathf.RoundToInt(distKm)} km, {MainGameAgeEventData.Short(prev.TravelDaysOneWay)} response");
                oddsBreakdownText.text = MainGameUiText.SanitizeForTmp(string.Join("\n", prev.BreakdownLines));
            }
            else
            {
                oddsPctText.text = "--";
                oddsFillRt.anchorMax = new Vector2(0f, 1f);
                etaText.text = "No open Globe mission right now";
                oddsBreakdownText.text = "";
            }
            bool canSave = selectedCrewIds.Count > 0;
            launchBtn.interactable = canSave;
            launchBtnImg.color = canSave ? new Color(0.14f, 0.56f, 0.36f, 1f) : new Color(0.20f, 0.24f, 0.30f, 0.85f);
            launchBtnLabel.text = !canSave ? "SELECT CREW" : (team != null ? $"SAVE {teamName.ToUpperInvariant()}" : $"FORM {teamName.ToUpperInvariant()}");
        }

        void OnLaunchPressed()
        {
            if (qrfEditorMode)
            {
                if (activeColony == null) return;
                string qrfErr;
                bool ok;
                if (!string.IsNullOrEmpty(qrfEditingTeamId))
                    ok = activeColony.UpdateQrfTeam(qrfEditingTeamId, selectedCrewIds, selectedVehicle, selectedGear, out qrfErr);
                else
                    ok = activeColony.FormQrfTeam(selectedCrewIds, selectedVehicle, selectedGear, out _, out qrfErr);
                if (!ok) { errorText.text = MainGameUiText.SanitizeForTmp(qrfErr); return; }
                qrfEditorMode = false;
                selectPanel.SetActive(false);
                var qcb = onQrfSavedCallback;
                onQrfSavedCallback = null;
                qcb?.Invoke();
                return;
            }
            if (activeColony == null || activeMission == null) return;
            if (!activeColony.LaunchCrewDeployment(activeMission.id, selectedCrewIds, selectedVehicle, selectedGear, out string err))
            {
                errorText.text = MainGameUiText.SanitizeForTmp(err);
                return;
            }
            selectPanel.SetActive(false);
            var cb = onLaunchedCallback;
            onLaunchedCallback = null;
            cb?.Invoke();
        }

        void ShowDebrief(MainGameColony colony, MainGameMissionDebrief debrief, Action onClosed)
        {
            activeColony = colony;
            onDebriefClosedCallback = onClosed;

            debriefHeaderBg.color = debrief.OutcomeTier switch
            {
                MissionOutcomeTier.Outstanding => new Color(0.10f, 0.52f, 0.36f, 1f),
                MissionOutcomeTier.Success => new Color(0.12f, 0.42f, 0.58f, 1f),
                MissionOutcomeTier.PartialSetback => new Color(0.68f, 0.42f, 0.10f, 1f),
                _ => new Color(0.64f, 0.18f, 0.18f, 1f)
            };
            debriefHeaderText.text = debrief.OutcomeTier switch
            {
                MissionOutcomeTier.Outstanding => "OUTSTANDING MISSION SUCCESS",
                MissionOutcomeTier.Success => "MISSION SUCCESS",
                MissionOutcomeTier.PartialSetback => "PARTIAL SETBACK",
                _ => "CRITICAL MISSION FAILURE"
            };
            debriefOddsRollText.text = MainGameUiText.SanitizeForTmp($"Odds {debrief.SuccessOddsPct}%  -  Roll {debrief.RollValue}");
            debriefTitleText.text = MainGameUiText.SanitizeForTmp($"{debrief.MissionTitle} ({debrief.MissionKindLabel})");
            debriefSummaryText.text = MainGameUiText.SanitizeForTmp(debrief.Summary);
            debriefRewardText.text = MainGameUiText.SanitizeForTmp(string.IsNullOrEmpty(debrief.QrfTeamLine) ? debrief.RewardLine : debrief.RewardLine + "\n" + debrief.QrfTeamLine); // HGW-425
            debriefRewardText.color = debrief.OutcomeTier == MissionOutcomeTier.CriticalFailure ? AccentRed : AccentGreen;

            for (int i = debriefCrewContent.childCount - 1; i >= 0; i--)
                Destroy(debriefCrewContent.GetChild(i).gameObject);

            for (int i = 0; i < debrief.CrewReports.Count; i++)
            {
                var rep = debrief.CrewReports[i];
                var row = new GameObject($"DebriefRow_{i}", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                row.transform.SetParent(debriefCrewContent, false);
                row.GetComponent<LayoutElement>().preferredHeight = 46f;
                row.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 46f); // HGW-425: rows were the 100 px default and spilled past the card
                row.GetComponent<Image>().color = rep.Lost ? new Color(0.28f, 0.10f, 0.12f, 0.96f) : CardBg;

                string tags = "";
                if (rep.Lost) tags = "LOST IN FIELD ACCIDENT (MEMORIAL)";
                else
                {
                    tags = $"+{rep.XpGained} XP";
                    if (rep.RankedUp) tags += $"  -  RANK UP: {MainGameColony.SkillRankName(rep.SkillAfter).ToUpperInvariant()}!";
                    if (!string.IsNullOrEmpty(rep.CommendationEarned)) tags += $"  -  COMMENDATION: {rep.CommendationEarned}";
                    if (rep.Injured) tags += $"  -  INJURED ({rep.InjuryDays}d)";
                }

                MakeText(row.transform, "Who", MainGameUiText.SanitizeForTmp($"{rep.Name} ({MainGameColony.FieldRoleName(rep.Role)})"),
                    14.5f, FontStyles.Bold, Color.white, new Vector2(180f, 0f), new Vector2(320f, 26f), TextAlignmentOptions.Left);
                Color tagCol = rep.Lost ? AccentRed : (rep.RankedUp || !string.IsNullOrEmpty(rep.CommendationEarned) ? AccentGold : (rep.Injured ? AccentAmber : AccentCyan));
                MakeText(row.transform, "Outcome", MainGameUiText.SanitizeForTmp(tags),
                    13f, FontStyles.Bold, tagCol, new Vector2(540f, 0f), new Vector2(400f, 26f), TextAlignmentOptions.Right);
            }

            debriefPanel.SetActive(true);
            debriefPanel.transform.SetAsLastSibling();
        }

        void OnDebriefContinue()
        {
            if (activeColony != null) activeColony.ClearPendingMissionDebrief();
            debriefPanel.SetActive(false);
            var cb = onDebriefClosedCallback;
            onDebriefClosedCallback = null;
            cb?.Invoke();
        }

        static Color RoleColor(CrewFieldRole role) => role switch
        {
            CrewFieldRole.Geologist => new Color(0.95f, 0.76f, 0.30f, 1f),
            CrewFieldRole.Medic => new Color(0.36f, 0.90f, 0.62f, 1f),
            CrewFieldRole.Engineer => new Color(0.36f, 0.80f, 1.00f, 1f),
            _ => new Color(0.84f, 0.56f, 1.00f, 1f)
        };

        static GameObject MakeRect(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return go;
        }

        static void AddOutline(GameObject go, Color c, float dist)
        {
            var ol = go.AddComponent<Outline>();
            ol.effectColor = c;
            ol.effectDistance = new Vector2(dist, -dist);
        }

        static TMP_Text MakeText(Transform parent, string name, string text, float size, FontStyles style, Color color,
            Vector2 pos, Vector2 sizeDelta, TextAlignmentOptions align, bool topLeft = false, bool bottomLeft = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            if (topLeft) { rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 0.5f); }
            else if (bottomLeft) { rt.anchorMin = new Vector2(0f, 0f); rt.anchorMax = new Vector2(0f, 0f); rt.pivot = new Vector2(0f, 0.5f); }
            else { rt.anchorMin = new Vector2(0f, 0.5f); rt.anchorMax = new Vector2(0f, 0.5f); rt.pivot = new Vector2(0.5f, 0.5f); }
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = align;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.raycastTarget = false;
            return tmp;
        }

        static Button MakeButton(Transform parent, string name, string label, Vector2 pos, Vector2 size, Color bg, Action onClick,
            out Image img, out TMP_Text txt, bool topLeft = false, bool bottomRight = false, bool bottomCenter = false, float fontSize = 13.5f)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            if (topLeft) { rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(0f, 1f); }
            else if (bottomRight) { rt.anchorMin = new Vector2(1f, 0f); rt.anchorMax = new Vector2(1f, 0f); }
            else if (bottomCenter) { rt.anchorMin = new Vector2(0.5f, 0f); rt.anchorMax = new Vector2(0.5f, 0f); }
            else { rt.anchorMin = new Vector2(0.5f, 0.5f); rt.anchorMax = new Vector2(0.5f, 0.5f); }
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            img = go.GetComponent<Image>();
            img.color = bg;
            var btn = go.GetComponent<Button>();
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => onClick?.Invoke());

            var lgo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            lgo.transform.SetParent(go.transform, false);
            var lrt = lgo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(6f, 2f);
            lrt.offsetMax = new Vector2(-6f, -2f);
            txt = lgo.GetComponent<TextMeshProUGUI>();
            txt.text = label;
            txt.fontSize = fontSize;
            txt.fontStyle = FontStyles.Bold;
            txt.color = Color.white;
            txt.alignment = TextAlignmentOptions.Center;
            txt.textWrappingMode = TextWrappingModes.Normal;
            txt.raycastTarget = false;
            return btn;
        }
    }
}
