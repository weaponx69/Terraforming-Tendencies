using System;
using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// Planet map (PK item 18 phase 1, approved Brian t678s2514). Opens after Keep Playing on Prologue Complete,
    /// and from the Planet Map button once the terraform chapter runs. Shows the sectors and their specialties,
    /// the shared planet meters (with oxygen), and lets the player found an outpost camp or send it food.
    /// The clock stays paused while it is open and after it closes.
    /// </summary>
    public sealed partial class MainGamePlanetMapUI : MonoBehaviour
    {
        public static MainGamePlanetMapUI Instance { get; private set; }
        public static bool IsShowing => Instance != null && Instance.panel != null && Instance.panel.activeSelf;

        Canvas canvas;
        GameObject panel;
        GameObject openButton;
        TextMeshProUGUI metersText;
        TextMeshProUGUI detailText;
        TextMeshProUGUI noteText;
        Button foundButton;
        TextMeshProUGUI foundLabel;
        Button supplyButton;
        Button autoButton;
        TextMeshProUGUI autoLabel;
        Button doThisButton;
        TextMeshProUGUI doThisLabel;
        TextMeshProUGUI supplyLabel;
        Button goButton;
        TextMeshProUGUI goLabel;
        Button recallButton;
        TextMeshProUGUI recallLabel;
        // Fix #8 (Brian 2026-12-19): send crew by role from Home Base to the selected outpost.
        Button requestCrewButton;
        TextMeshProUGUI requestCrewLabel;
        GameObject crewPanel;
        TextMeshProUGUI crewHeader;
        readonly Button[] crewRoleButtons = new Button[MainGameColony.CrewRequestRoles.Length];
        readonly TextMeshProUGUI[] crewRoleLabels = new TextMeshProUGUI[MainGameColony.CrewRequestRoles.Length];
        bool pickingCrewRoles;
        int crewPanelSector = -1;
        Button reconButton;
        TextMeshProUGUI reconLabel;
        // PR B (Item 74): Tier 4 Mars Rail / Maglev link button + M79 convoy & rail overlays.
        Button railButton;
        TextMeshProUGUI railLabel;
        Transform mapOverlayRoot;
        readonly List<GameObject> mapOverlayObjects = new();
        // Visual city lights & urban glow around founded sectors on the Planet Map.
        Transform cityLightsBackRoot;
        Transform cityLightsFrontRoot;
        readonly List<GameObject> cityLightObjects = new();
        int cityLightsSignature = int.MinValue;
        static Sprite cityGlowSprite;
        static Sprite cityNodeSprite;
        // PR B continuous time: convoy dots glide every frame along their route.
        readonly List<(RectTransform dot, MainGameSupplyConvoy convoy, Vector2 from, Vector2 to)> convoyDots = new();
        int overlayConvoyCount = -1;
        int overlayRailCount = -1;
        // PK 26 Mobility + PR B: build the researched flatbed / rover / hopper.
        Button vehicleButton;
        TextMeshProUGUI vehicleLabel;
        TextMeshProUGUI openLabel;
        readonly List<(Image bg, TextMeshProUGUI label, Outline ring)> tiles = new();
        // M80: bold claim outline behind each sector tile (owned / frontier), plus the M78 camps count in the title.
        readonly List<Image> claimFrames = new();
        TextMeshProUGUI mapTitle;
        static readonly Color OwnedClaim = new Color(0.36f, 0.95f, 0.55f, 1f);
        static readonly Color SurveyedClaim = new Color(0.35f, 0.80f, 1f, 1f);
        static readonly Color UnclaimedFrontier = new Color(1f, 0.72f, 0.28f, 1f);
        // M91: Rival claim bar per sector tile + Contest Sector action button.
        readonly List<(GameObject root, RectTransform fillRt, Image fillImg, TextMeshProUGUI label)> rivalBars = new();
        Button contestButton;
        TextMeshProUGUI contestLabel;
        static readonly Color RivalContestedFrame = new Color(0.98f, 0.48f, 0.18f, 1f);
        static readonly Color RivalClaimedFrame = new Color(0.95f, 0.24f, 0.20f, 1f);
        // Item 18 phases 2–7: planetary projects, trade routes and the planet's look.
        readonly List<(Button button, TextMeshProUGUI label)> projectButtons = new();
        TextMeshProUGUI projectsHeader;
        // 2026-12-19 UI fix: the project list scrolls; rows grow to fit their readable text.
        RectTransform projectsContent;
        GameObject projectsBox;
        public RectTransform GuideProjectsPanel => projectsBox != null && projectsBox.activeInHierarchy ? (RectTransform)projectsBox.transform : null;
        const float ProjectsViewportTop = 240f;
        const float ProjectsViewportH = 592f;
        readonly List<Button> mapTimeSkipButtons = new();
        const float ProjectTitleSize = 17f;
        const float ProjectBodySize = 14f;
        Button tradeButton;
        TextMeshProUGUI tradeLabel;
        Button charterLawButton;
        TextMeshProUGUI charterLawLabel;
        Image mapImage;
        MainGameMarsGlobe3D marsGlobe;
        public MainGameMarsGlobe3D Globe => marsGlobe;
        Image northCap;
        Image southCap;
        Image sea;
        Image equatorBand;
        // Clarity pass (t690u): the How to win panel.
        GameObject winPanel;
        GameObject chroniclePanel;
        TextMeshProUGUI chronicleToggleLabel;
        TextMeshProUGUI chronicleBody;
        TextMeshProUGUI winHeader;
        TextMeshProUGUI winToggleLabel;
        readonly List<(TextMeshProUGUI name, Image fill, TextMeshProUGUI now, TextMeshProUGUI pushers, Image row)> winRows = new();
        const float WinBarWidth = 250f;
        int selected = -1;
        bool heldClock;

        // HGW-398: XCOM 2 Geoscape time progression, "?" anomaly / "!" timed opportunity scanning & auto-pause event banner
        bool geoscapeScanning;
        bool wasGeoscapeScanning;
        int geoscapeSpeedIdx = 1; // 0 = 1x (8 d/s), 1 = 5x (40 d/s), 2 = 20x (160 d/s)
        static readonly float[] GeoscapeDaysPerSec = { 8f, 40f, 160f };
        static readonly float[] GeoscapeSpeedMults = { 1f, 5f, 20f };
        static readonly string[] GeoscapeSpeedLabels = { "1x", "5x", "20x" };
        string selectedAnomalyId = "";
        MainGameGeoscapeEvent activeGeoscapeEvent;
        float nextGeoscapeRefreshAt;

        GameObject geoscapeBar;
        Button geoscapeScanBtn;
        Image geoscapeScanBtnImg;
        TextMeshProUGUI geoscapeScanBtnLabel;
        TextMeshProUGUI geoscapeClockText;
        Button closeMapBtn;
        readonly Button[] geoscapeSpeedBtns = new Button[3];
        readonly Image[] geoscapeSpeedImgs = new Image[3];

        GameObject anomalyCard;
        TextMeshProUGUI anomalyHeaderText;
        TextMeshProUGUI anomalyTitleText;
        TextMeshProUGUI anomalyDetailText;
        Image anomalyProgressFill;
        RectTransform anomalyProgressFillRt;
        TextMeshProUGUI anomalyProgressText;
        Button anomalyActionBtn;
        Image anomalyActionBtnImg;
        TextMeshProUGUI anomalyActionBtnLabel;

        GameObject eventBanner;
        Image eventHeaderBg;
        TextMeshProUGUI eventHeaderText;
        TextMeshProUGUI eventTitleText;
        TextMeshProUGUI eventDetailText;
        Button eventPrimaryBtn;
        TextMeshProUGUI eventPrimaryBtnLabel;
        Button eventResumeBtn;
        TextMeshProUGUI eventResumeBtnLabel;
        // HGW-404: scan context remembered across a Geoscape pause so "Continue Scan" can resume it.
        bool bannerScanContext;
        string bannerScanId = "";
        string lastRunningScanId = "";
        // HGW-404: non-blocking Geoscape toast (routine updates never pause globe time).
        GameObject geoscapeToast;
        TextMeshProUGUI geoscapeToastHeader;
        TextMeshProUGUI geoscapeToastText;
        CanvasGroup geoscapeToastGroup;
        float geoscapeToastUntil;
        const float GeoscapeToastSeconds = 5f;
        public bool IsGeoscapeToastVisible => geoscapeToast != null && geoscapeToast.activeSelf;
        public string GeoscapeToastShown { get; private set; } = "";
        public string EventResumeLabel => eventResumeBtnLabel != null ? eventResumeBtnLabel.text : "";
        public bool EventBannerVisible => eventBanner != null && eventBanner.activeSelf;

        public bool IsGeoscapeScanning => geoscapeScanning;
        public string SelectedAnomalyId => selectedAnomalyId;
        public MainGameGeoscapeEvent ActiveGeoscapeEvent => activeGeoscapeEvent;
        // Brian t744u-t745u: visual next-step strip so the Planet Map is clear at a glance.
        GameObject stepStrip;
        readonly List<(Image bg, TextMeshProUGUI label)> stepChips = new();
        readonly List<TextMeshProUGUI> stepArrows = new();
        Button stepActionButton;
        TextMeshProUGUI stepActionLabel;
        Image stepActionBg;
        int stepAction; // 0 none, 1 back to base, 2 open research, 3 build vehicle
        MainGameVehicle stepBuildVehicle = MainGameVehicle.None;
        float nextStepTick;

        static MainGameColony Colony => MainGameController.Instance != null ? MainGameController.Instance.Colony : null;

        public static MainGamePlanetMapUI Ensure()
        {
            if (Instance != null) return Instance;
            if (!Application.isPlaying) return null;
            var go = new GameObject("MainGamePlanetMap_Canvas");
            Instance = go.AddComponent<MainGamePlanetMapUI>();
            Instance.Build();
            return Instance;
        }

        public static void Open()
        {
            var ui = Ensure();
            if (ui == null || Colony == null) return;
            ui.Show();
        }

        /// <summary>HGW-423: Open the Globe and immediately focus/select a specific anomaly or counter-mission pin.</summary>
        public static void OpenAtAnomaly(string anomalyId)
        {
            Open();
            var ui = Instance;
            var c = Colony;
            if (ui == null || c == null || string.IsNullOrEmpty(anomalyId)) return;
            var a = c.FindGlobeAnomaly(anomalyId);
            if (a == null) return;
            ui.selectedAnomalyId = a.id;
            if (a.sectorIndex >= 0 && a.sectorIndex < c.PlanetSectors.Count)
            {
                ui.Select(a.sectorIndex);
                ui.marsGlobe?.FocusSector(a.sectorIndex, true);
            }
            ui.RefreshCleanNote();
        }

        /// <summary>Open the map on one sector, optionally with a note (bot playthrough shots).</summary>
        public static void OpenAt(int index, string note = null)
        {
            Open();
            var ui = Instance;
            if (ui == null || Colony == null || index < 0 || index >= Colony.PlanetSectors.Count) return;
            ui.Select(index);
            ui.marsGlobe?.FocusSector(index, true);
            if (!string.IsNullOrEmpty(note)) ui.noteText.text = MainGameUiText.SanitizeForTmp(note);
            ui.RefreshCleanNote();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        CanvasGroup geoscapeBarGroup;

        /// <summary>HGW-407 pass 4: the Globe time bar steps aside while a decision card is open.</summary>
        void LateUpdate()
        {
            FitCleanProjectsPanel();
            if (geoscapeBar == null) return;
            if (geoscapeBarGroup == null)
            {
                geoscapeBarGroup = geoscapeBar.GetComponent<CanvasGroup>();
                if (geoscapeBarGroup == null) geoscapeBarGroup = geoscapeBar.AddComponent<CanvasGroup>();
            }
            bool hide = MainGameDecisionWindowUI.IsOpen;
            geoscapeBarGroup.alpha = hide ? 0f : 1f;
            geoscapeBarGroup.blocksRaycasts = !hide;
        }

        void Update()
        {
            var c = Colony;
            if (prologueMode && IsShowing && c != null)
            {
                if (openButton != null && openButton.activeSelf) openButton.SetActive(false);
                var pk = Keyboard.current;
                if (pk != null && pk.mKey.wasPressedThisFrame && !PauseMenuUI.IsOpen && !MainMenuUI.IsOpen && !MainGameDecisionWindowUI.IsOpen) { Close(); return; }
                UpdatePrologue(c);
                if (prologueMode) TickRegionView(c);
                return;
            }
            bool canOpen = MainGamePrologueGlobe.GlobeLoopActive(c);
            if (canOpen && !c.TerraformChapterActive && (MainMenuUI.IsOpen || MainGameDecisionWindowUI.IsOpen
                || (MainGameHUD.Instance != null && MainGameHUD.Instance.BriefingBlocksClicks) || MainGameMilestoneCutsceneUI.IsOpen)) canOpen = false;
            if (clean && WantsLegacy()) { EnsureLegacyForBot(); return; }
            bool showOpen = canOpen && !IsShowing;
            // HGW-423: bottom timeline bar was removed in HGW-413, so always keep the bottom-right OPEN GLOBE (M) button visible at every camp.
            if (openButton != null && openButton.activeSelf != showOpen)
                openButton.SetActive(showOpen);

            // HGW-398: Hotkey M toggles the 3D Mars Globe in Ages I-V.
            if (canOpen && !PauseMenuUI.IsOpen && !MainMenuUI.IsOpen)
            {
                var kb = Keyboard.current;
                var es = UnityEngine.EventSystems.EventSystem.current;
                bool typing = es != null && es.currentSelectedGameObject != null
                    && es.currentSelectedGameObject.GetComponent<TMP_InputField>() != null;
                if (!typing && kb != null && kb.mKey.wasPressedThisFrame)
                {
                    if (IsShowing) Close();
                    else Open();
                }
            }

            if (IsShowing && stepStrip != null && Time.unscaledTime >= nextStepTick)
            {
                nextStepTick = Time.unscaledTime + 0.5f;
                RefreshNextStep(c);
                RefreshCleanSteps();
                RefreshCleanNote();
            }
            if (IsShowing && c != null)
            {
                TickGeoscape(c);
                if (marsGlobe != null)
                {
                    marsGlobe.SetGeoscapeState(geoscapeScanning, GeoscapeSpeedMults[geoscapeSpeedIdx], selectedAnomalyId, c.ActiveGlobeScanId);
                    marsGlobe.Tick(c, selected);
                }
                else TickConvoyDots(c);
                TickRegionView(c);
            }
            // t1484u: lower-right cluster bottom row stays aligned with the card bottoms as the timeline auto-hides/expands.
            if (openButton != null)
            {
                var obrt = (RectTransform)openButton.transform;
                float wantY = MainGameUiLayout.LiveCardBottomMargin;
                if (!Mathf.Approximately(obrt.anchoredPosition.y, wantY))
                    obrt.anchoredPosition = new Vector2(obrt.anchoredPosition.x, wantY);
            }
            if (canOpen && openLabel != null)
            {
                string nm = clean ? "OPEN GLOBE (M)" : "Planet Map";
                string want = clean ? nm : (c.ActiveCampIndex == 0 ? nm : nm + " · " + c.ActiveCamp.Def.Name);
                if (openLabel.text != want) openLabel.text = want;
            }
        }

        void Show()
        {
            if (MainGamePrologueGlobe.Active)
            {
                if (IsShowing || MainMenuUI.IsOpen || MainGameDecisionWindowUI.IsOpen || MainGameMilestoneCutsceneUI.IsOpen
                    || (MainGameHUD.Instance != null && MainGameHUD.Instance.BriefingBlocksClicks)) return;
                ShowPrologue(Colony);
                return;
            }
            if (selected < 0)
            {
                // First open: point at the nearest sector the player can expand into.
                var c = Colony;
                for (int i = 0; i < c.PlanetSectors.Count; i++)
                    if (!c.PlanetSectors[i].Founded && c.WhyCannotFoundCamp(i) != "Too far: found a camp in a neighboring sector first.") { selected = i; break; }
                if (selected < 0) selected = 0;
            }
            // An open Starship/building action popup must not float over the Planet Map and cover Close map.
            GameDevTV.RTS.UI.Containers.BuildingContextMenuUI.Instance?.Hide();
            panel.SetActive(true);
            noteText.text = "";
            geoscapeScanning = false;
            Colony?.EnsureGlobeAnomalies();
            HideRegionView();
            if (clean) Colony?.AdoptLegacyRegionScans();
            ResetCleanGlobe();
            if (!clean && string.IsNullOrEmpty(selectedAnomalyId) && Colony != null)
            {
                foreach (var a in Colony.GlobeAnomalies)
                {
                    if (a != null && !a.completed && !a.expired) { selectedAnomalyId = a.id; break; }
                }
            }
            var clock = MainGameTimeLapse.Instance;
            if (clock != null && !heldClock) { clock.HoldForBriefing(true); heldClock = true; }
            Refresh();
            RefreshGeoscapeUi(Colony);
            if (marsGlobe != null && Colony != null)
            {
                marsGlobe.SetGeoscapeState(geoscapeScanning, GeoscapeSpeedMults[geoscapeSpeedIdx], selectedAnomalyId, Colony.ActiveGlobeScanId);
                marsGlobe.Tick(Colony, selected);
            }
            var running = Colony?.ActiveGlobeAnomaly;
            if (clean && running != null && running.sectorIndex == Colony.ActiveCampIndex && MainGameRegionScan.ViewTile(Colony, running) >= 0) OpenRegionView();
        }

        public void Close()
        {
            if (!IsShowing) return;
            HideRegionView();
            if (prologueMode) { ClosePrologue(); return; }
            if (geoscapeScanning) FlushOwedGeoscapeDays();
            geoscapeScanning = false;
            if (winPanel != null && winPanel.activeSelf) { winPanel.SetActive(false); if (winToggleLabel != null) winToggleLabel.text = "How to win"; }
            if (chroniclePanel != null && chroniclePanel.activeSelf) { chroniclePanel.SetActive(false); if (chronicleToggleLabel != null) chronicleToggleLabel.text = "Chronicle"; }
            panel.SetActive(false);
            if (heldClock)
            {
                heldClock = false;
                MainGameTimeLapse.Instance?.ReleaseBriefingHold(); // back to 1x, or still paused if the player had paused (Brian t481u)
            }
            var c = Colony;
            if (c != null) MainGameHUD.Instance?.Refresh(c);
            MainGameHUD.Instance?.PresentUpgradeIfPending();
        }

        /// <summary>A load replaces the colony: close without touching the clock (the load sets it).</summary>
        public void HideForLoad()
        {
            if (prologueMode)
            {
                prologueMode = false; surveyLaunching = false;
                if (eventBanner != null) eventBanner.SetActive(false);
                regionsTab.gameObject.SetActive(true); moreTab.gameObject.SetActive(true);
            }
            HideRegionView();
            if (geoscapeScanning) FlushOwedGeoscapeDays();
            geoscapeScanning = false;
            activeGeoscapeEvent = default;
            bannerScanContext = false;
            selectedAnomalyId = "";
            heldClock = false;
            selected = -1;
            if (panel != null) panel.SetActive(false);
            MainGameConnectPowerVisuals.FlushDeferredCableVisuals(MainGameController.Instance);
        }

        /// <summary>
        /// Q/E while the Planet Map is open: step the selected sector (founded or not) instead of paging
        /// the old terrain sector list behind the map. Returns false when the map is closed.
        /// </summary>
        public static bool TryPage(int direction)
        {
            if (!IsShowing || Colony == null) return false;
            var ui = Instance;
            if (ui.prologueMode) return true;
            int count = Colony.PlanetSectors.Count;
            if (count <= 0) return false;
            int next = ((ui.selected < 0 ? 0 : ui.selected) + (direction >= 0 ? 1 : -1)) % count;
            if (next < 0) next += count;
            ui.Select(next);
            return true;
        }

        void ClickSector(int index)
        {
            if (prologueMode) { if (index == 0 && !regionOpen) OpenRegionView(); return; }
            if (clean && Colony != null && Colony.TerraformChapterActive && !Colony.ContractCancelled && index == Colony.ActiveCampIndex)
            {
                Colony.MarkSectorSurveyed(index);
                noteText.text = "";
                OpenRegionView();
                return;
            }
            Select(index);
        }

        void Select(int index)
        {
            if (prologueMode) return;
            if (regionOpen) CloseRegionView();
            selected = index;
            OnCleanSelect();
            marsGlobe?.FocusSectorIfNeeded(index);
            Colony?.MarkSectorSurveyed(index); // M80: scouting a sector on the map surveys it
            noteText.text = "";
            Refresh();
        }

        void Found()
        {
            var c = Colony;
            if (c == null) return;
            var log = new List<string>();
            c.TryFoundCamp(selected, log);
            noteText.text = MainGameUiText.SanitizeForTmp(c.LastPlanetNote);
            Refresh();
        }

        void ContestSector()
        {
            var c = Colony;
            if (c == null) return;
            c.TryContestSector(selected, out string msg);
            noteText.text = MainGameUiText.SanitizeForTmp(msg);
            MainGameHUD.Instance?.Refresh(c);
            Refresh();
        }

        void GoToCamp()
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null) return;
            if (!ctrl.SwitchToCamp(selected, out string why))
            {
                noteText.text = MainGameUiText.SanitizeForTmp(why);
                Refresh();
                return;
            }
            heldClock = false; // the reload restores the clock paused
            panel.SetActive(false);
        }

        void Recall()
        {
            var c = Colony;
            if (c == null) return;
            c.TryRecallColonist(selected, new List<string>());
            noteText.text = MainGameUiText.SanitizeForTmp(c.LastPlanetNote);
            MainGameHUD.Instance?.Refresh(c);
            Refresh();
        }


        // ---------------- Fix #8: Request Crew by Role from Home Base ----------------

        void BuildCrewPanel(Transform box)
        {
            crewPanel = new GameObject("Request Crew Panel", typeof(RectTransform), typeof(Image));
            crewPanel.transform.SetParent(box, false);
            var rt = crewPanel.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(1120f, 186f);
            rt.anchoredPosition = new Vector2(0f, -201f);
            crewPanel.GetComponent<Image>().color = new Color(0.06f, 0.09f, 0.14f, 0.98f);
            crewHeader = Label(crewPanel.transform, "Header", "", 16f, FontStyles.Normal, new Vector2(0f, 66f), new Vector2(1090f, 46f), TextAlignmentOptions.Center);
            crewHeader.enableAutoSizing = true; crewHeader.fontSizeMin = 10f; crewHeader.fontSizeMax = 16f;
            crewHeader.color = new Color(1f, 0.92f, 0.7f, 1f);
            int n = crewRoleButtons.Length;
            const float w = 262f, gap = 10f;
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                int row = i < 4 ? 0 : 1;
                int col = i < 4 ? i : i - 4;
                int inRow = row == 0 ? 4 : n - 4;
                float x = (col - (inRow - 1) * 0.5f) * (w + gap);
                if (row == 1) x -= 90f; // leave room for Close on the right
                float y = row == 0 ? 10f : -46f;
                crewRoleButtons[i] = MakeButton(crewPanel.transform, "Crew Role " + MainGameColony.CrewRoleName(MainGameColony.CrewRequestRoles[i]) + " Button",
                    MainGameColony.CrewRoleName(MainGameColony.CrewRequestRoles[i]), new Vector2(0.5f, 0.5f), new Vector2(x, y),
                    new Vector2(w, 50f), new Color(0.2f, 0.34f, 0.46f, 1f), () => RequestCrewRole(idx), 15f, out crewRoleLabels[i]);
                crewRoleLabels[i].enableAutoSizing = true; crewRoleLabels[i].fontSizeMin = 9f; crewRoleLabels[i].fontSizeMax = 15f;
            }
            MakeButton(crewPanel.transform, "Crew Panel Close Button", "Close", new Vector2(0.5f, 0.5f), new Vector2(470f, -46f),
                new Vector2(150f, 50f), new Color(0.3f, 0.3f, 0.34f, 1f), ToggleCrewPanel, 15f, out _);
            crewPanel.SetActive(false);
        }

        void ToggleCrewPanel()
        {
            pickingCrewRoles = !pickingCrewRoles;
            crewPanelSector = selected;
            Refresh();
        }

        void RequestCrewRole(int idx)
        {
            var c = Colony;
            if (c == null) return;
            c.TrySendCrewToOutpost(selected, MainGameColony.CrewRequestRoles[idx], new List<string>());
            noteText.text = MainGameUiText.SanitizeForTmp(c.LastPlanetNote);
            MainGameHUD.Instance?.Refresh(c);
            Refresh();
        }

        void RefreshCrewRequest(MainGameColony c, bool outpost)
        {
            if (requestCrewButton == null || crewPanel == null) return;
            if (crewPanelSector != selected) pickingCrewRoles = false;
            requestCrewButton.gameObject.SetActive(outpost);
            if (!outpost) pickingCrewRoles = false;
            if (outpost)
            {
                int incoming = c.IncomingCrewCount(selected);
                requestCrewButton.interactable = true;
                requestCrewLabel.text = MainGameUiText.SanitizeForTmp(pickingCrewRoles ? "Hide crew roles"
                    : incoming > 0 ? $"Request Crew\n({incoming} on the way)" : "Request Crew\nfrom Home Base");
            }
            crewPanel.SetActive(pickingCrewRoles);
            if (!pickingCrewRoles) return;
            crewPanel.transform.SetAsLastSibling();
            var sb = new System.Text.StringBuilder();
            sb.Append($"<b>Request Crew from Home Base to {c.PlanetSectors[selected].Def.Name}</b>  ·  Home Base crew {c.HomeCrewCount} (keeps at least 1)  ·  {c.CrewTransportPreview(selected)}");
            foreach (var t in c.CrewTransfers)
                if (t.ToCamp == selected)
                    sb.Append($"\n<color=#FFE08A>{t.Who} on the way by {t.TransportName}: {MainGameColony.ConvoyTimeText(t.DaysLeft)} left</color>");
            crewHeader.text = MainGameUiText.SanitizeForTmp(sb.ToString());
            for (int i = 0; i < crewRoleButtons.Length; i++)
            {
                var role = MainGameColony.CrewRequestRoles[i];
                int n = c.HomeIdleCrewOfRole(role);
                string why = c.WhyCannotSendCrew(selected, role);
                crewRoleButtons[i].interactable = why.Length == 0;
                crewRoleLabels[i].text = MainGameUiText.SanitizeForTmp($"{MainGameColony.CrewRoleName(role)}\n<size=85%>{n} idle at Home Base</size>");
            }
        }

        void BuildVehicle()
        {
            var c = Colony;
            if (c == null) return;
            c.TryBuildVehicle(c.NextVehicleToBuild(), new List<string>());
            noteText.text = MainGameUiText.SanitizeForTmp(c.LastPlanetNote);
            MainGameHUD.Instance?.Refresh(c);
            Refresh();
        }

        void SendSupplies()
        {
            var c = Colony;
            if (c == null) return;
            c.TrySendSupplies(selected, new List<string>());
            noteText.text = MainGameUiText.SanitizeForTmp(c.LastPlanetNote);
            Refresh();
        }

        void RoverRecon()
        {
            var c = Colony;
            if (c == null) return;
            c.TryStartRoverRecon(new List<string>());
            noteText.text = MainGameUiText.SanitizeForTmp(c.LastPlanetNote);
            MainGameHUD.Instance?.Refresh(c);
            Refresh();
        }

        void ToggleSelectedAuto()
        {
            var c = Colony;
            if (c == null) return;
            c.ToggleCampAutoMode(selected, out string msg);
            noteText.text = MainGameUiText.SanitizeForTmp(msg);
            MainGameHUD.Instance?.Refresh(c);
            Refresh();
        }

        void JumpToGlobalDoThis()
        {
            var ctrl = MainGameController.Instance;
            var c = Colony;
            if (c == null || ctrl == null) return;
            var ga = c.GetGlobalNextAction();
            if (!ga.HasAction) return;
            if (ga.OpenPlanetMap)
            {
                Select(ga.TargetSector);
                noteText.text = MainGameUiText.SanitizeForTmp(ga.ShortLabel);
                return;
            }
            if (ga.TargetSector != c.ActiveCampIndex)
            {
                if (ctrl.SwitchToCamp(ga.TargetSector, out string why))
                {
                    Close();
                    if (ga.OpenPlanPanel && !ga.IsCrisis)
                        MainGameWarmingPlanUI.Instance?.Close(); // Plan (G) stays tucked away; only G or the Plan button opens it
                }
                else
                {
                    noteText.text = MainGameUiText.SanitizeForTmp(why);
                }
                return;
            }
            Close();
            if (ga.OpenPlanPanel && !ga.IsCrisis)
                MainGameWarmingPlanUI.Instance?.Close(); // Plan (G) stays tucked away; only G or the Plan button opens it
        }

        void BuildRailLink()
        {
            var c = Colony;
            if (c == null) return;
            c.TryBuildRailLink(selected, new List<string>());
            noteText.text = MainGameUiText.SanitizeForTmp(c.LastPlanetNote);
            MainGameHUD.Instance?.Refresh(c);
            Refresh();
        }

        public void Refresh()
        {
            var c = Colony;
            if (c == null || panel == null) return;
            if (prologueMode) { RefreshPrologue(c); return; }
            metersText.text = MainGameUiText.SanitizeForTmp(
                $"Year {c.Year} · Air {c.PlanetAtmosphere:0.000} atm · O2 {(MainGameRealisticPlanetData.Enabled ? MainGameRealisticWorks.Pa(c.RealisticPlanet.S.o2) : c.PlanetOxygen.ToString("0.00") + "%")} ({(c.Breathable ? "breathable" : "not breathable")}) · Temp {c.PlanetTemperature:0.0}°C · Water {c.PlanetWater:0.0}% · Soil {c.SoilCleaned:0.0}% · Plants {c.PlantCover:0.0}% · Shield {(c.MagneticShieldOnline ? "ON" : "OFF")}");
            RefreshLook(c);
            RefreshCityLights(c);
            RefreshGeoscapeUi(c);
            int foundedCamps = c.FoundedCampCount;
            if (mapTitle != null)
            {
                string title = $"PLANET MAP — MARS    <size=70%><color=#FFC75C>CAMPS {foundedCamps}/{MainGameColony.MaxPlanetCamps}</color></size>";
                if (mapTitle.text != title) mapTitle.text = title;
            }

            for (int i = 0; i < tiles.Count && i < c.PlanetSectors.Count; i++)
            {
                var s = c.PlanetSectors[i];
                var def = s.Def;
                string where = i == c.ActiveCampIndex ? " · YOU ARE HERE" : "";
                string siteCrisis = c.GetSiteCrisisMarker(i);
                string crisisTag = string.IsNullOrEmpty(siteCrisis) ? "" : $" · ALERT: {siteCrisis}";
                string autoTag = s.Founded && s.AutoMode ? " · <color=#7EF5A0>AUTO</color>" : "";
                var claim = c.SectorClaim(i);
                float rivalPct = !s.Founded ? c.RivalClaimProgress(i) : 0f;
                bool rivalClaimed = !s.Founded && c.IsSectorRivalClaimed(i);
                string claimTag = claim == MainGameSectorClaim.Owned ? "<color=#5CF28C><b>OWNED</b></color> · "
                    : s.TravelShiftsLeft > 0 ? ""
                    : rivalClaimed ? "<color=#FF5B52><b>RIVAL CLAIMED</b></color> · "
                    : rivalPct >= 1f ? $"<color=#FF9838><b>CONTESTED {rivalPct:0}%</b></color> · "
                    : claim == MainGameSectorClaim.FrontierSurveyed ? "<color=#59CCFF><b>SURVEYED / UNCLAIMED</b></color> · "
                    : claim == MainGameSectorClaim.FrontierUnclaimed ? "<color=#FFB847><b>UNCLAIMED</b></color> · "
                    : "";
                string status = s.IsHome ? $"HOME CAMP · {c.CampCrewCount(i)} crew{autoTag}{where}{crisisTag}"
                    : s.Founded ? (s.FloodShifts > 0 ? $"OUTPOST · FLOODED{autoTag}{where}"
                        : def.Specialty == MainGameSectorSpecialty.LowlandBasin && c.Built(MainGamePlanetProject.HigherGround) > 0 ? $"OUTPOST · ON HIGHER GROUND{autoTag}{where}"
                        : s.Stalled && i != c.ActiveCampIndex ? $"OUTPOST · {s.Crew.Count} crew · OUT OF FOOD{autoTag}" : $"OUTPOST · {c.CampCrewCount(i)} crew{autoTag}{where}{crisisTag}")
                    : s.TravelShiftsLeft > 0 ? $"ON THE WAY · {(s.TravelShiftsLeft) * 7} day{((s.TravelShiftsLeft) * 7 == 1 ? "" : "s")}"
                    : rivalClaimed ? "Locked by Helios · contest to claim"
                    : rivalPct >= 1f ? (c.WhyCannotFoundCamp(i).StartsWith("Too far") ? "Too far"
                        : !c.HasVehicle(c.TripVehicle(i)) ? $"Needs {MainGameColony.VehicleName(c.TripVehicle(i))}"
                        : "Contest or found")
                    : c.WhyCannotFoundCamp(i).StartsWith("Too far") ? "Unexplored · too far"
                    : !c.HasVehicle(c.TripVehicle(i)) ? $"Needs {MainGameColony.VehicleName(c.TripVehicle(i))}"
                    : "Can found";
                string urbanTag = s.Founded && (s.SettlementPopulation >= 100 || s.CivicDistricts > 0)
                    ? $" · <color=#FFD67A>{MainGameEraData.FormatPopulation(s.SettlementPopulation)} pop{(s.CivicDistricts > 0 ? $" · {s.CivicDistricts} dist" : "")}</color>"
                    : "";
                tiles[i].label.text = MainGameUiText.SanitizeForTmp($"<b>{def.Name}</b>\n{MainGamePlanetData.SpecialtyName(def.Specialty)}\n<size=80%>{claimTag}{status}{urbanTag}</size>");
                var baseCol = SpecialtyColor(def.Specialty);
                // Green-end pass: land tiles go green with the planet's look; polar tiles stay icy.
                if (def.Specialty != MainGameSectorSpecialty.PolarIce && def.Specialty != MainGameSectorSpecialty.HomeCamp)
                    baseCol = Color.Lerp(baseCol, new Color(0.30f, 0.58f, 0.28f, 1f), Mathf.Clamp01(c.PlanetLook) * 0.8f);
                // M80: owned sectors take a clear owned tint; unowned stay muted.
                tiles[i].bg.color = s.Founded ? Color.Lerp(baseCol, new Color(0.10f, 0.42f, 0.30f, 1f), 0.55f)
                    : Color.Lerp(baseCol, new Color(0.2f, 0.12f, 0.1f, 1f), 0.45f);
                if (i < claimFrames.Count)
                {
                    claimFrames[i].color = claim == MainGameSectorClaim.Owned ? OwnedClaim
                        : rivalClaimed ? RivalClaimedFrame
                        : rivalPct >= 1f ? RivalContestedFrame
                        : claim == MainGameSectorClaim.FrontierSurveyed ? SurveyedClaim
                        : claim == MainGameSectorClaim.FrontierUnclaimed ? UnclaimedFrontier
                        : new Color(0f, 0f, 0f, 0f);
                }
                if (i < rivalBars.Count)
                {
                    bool showBar = !s.Founded && rivalPct > 0.01f;
                    var rb = rivalBars[i];
                    rb.root.SetActive(showBar);
                    tiles[i].label.margin = showBar ? new Vector4(0f, 0f, 0f, 18f) : Vector4.zero;
                    if (showBar)
                    {
                        float frac = Mathf.Clamp01(rivalPct / 100f);
                        rb.fillRt.anchorMax = new Vector2(frac, 1f);
                        rb.fillImg.color = rivalPct >= 75f ? RivalClaimedFrame : RivalContestedFrame;
                        rb.label.text = rivalClaimed
                            ? "RIVAL CLAIMED 100% — CONTEST REQUIRED"
                            : $"RIVAL CLAIMING: {rivalPct:0}%";
                    }
                }
                tiles[i].ring.effectColor = i == selected ? new Color(1f, 0.9f, 0.3f, 1f) : i == c.ActiveCampIndex ? new Color(0.4f, 1f, 0.5f, 1f) : new Color(0f, 0f, 0f, 0.6f);
                tiles[i].ring.effectDistance = i == selected || i == c.ActiveCampIndex ? new Vector2(4f, -4f) : new Vector2(2f, -2f);
            }

            if (selected < 0 || selected >= c.PlanetSectors.Count) selected = 0;
            var sel = c.PlanetSectors[selected];
            bool here = selected == c.ActiveCampIndex;
            string info = $"<b>{sel.Def.Name}</b> — {MainGamePlanetData.SpecialtyName(sel.Def.Specialty)}{(here ? " (you are here)" : "")}\n{sel.Def.Blurb}\n";
            if (sel.Founded)
            {
                string kitText = sel.IsHome ? "" : c.TradeRouteText(selected) + (here ? " (only while you are away; here you play it by hand.) " : " ");
                if (sel.InboxMaterials > 0 || sel.InboxIce > 0) kitText += $"Waiting here: {sel.InboxMaterials} Materials, {sel.InboxIce} ice. ";
                if (sel.FloodShifts > 0)
                    info += $"<color=#f99>Flooded: the sea reached this camp. Half its food was lost; no work or trade for {(sel.FloodShifts) * 7} more days.</color>\n";
                if (sel.Def.Specialty == MainGameSectorSpecialty.LowlandBasin)
                {
                    if (c.Built(MainGamePlanetProject.HigherGround) > 0)
                        info += c.HellasFarmland
                            ? $"<color=#9f9>On higher ground: the camp sits on the rocky rim, safe from the sea. The old low site is farmland (+{MainGameWorksData.HigherGroundFarmRations} rations).</color>\n"
                            : $"<color=#9f9>On higher ground: the camp sits on the rocky rim, safe from the sea. The old low site becomes farmland at {MainGameWorksData.PlantSafeC:0}°C (+{MainGameWorksData.HigherGroundFarmRations} rations).</color>\n";
                    else if (c.Queued(MainGamePlanetProject.HigherGround) > 0)
                        info += "<color=#fc9>Moving to higher ground: crew and key buildings are going up to the rocky rim. No trade until the move is done.</color>\n";
                    else if (c.Built(MainGamePlanetProject.LowlandLevee) == 0 && c.Queued(MainGamePlanetProject.LowlandLevee) == 0 && !c.Flooded)
                        info += $"<color=#fc9>Low ground: this camp floods at {MainGameWorksData.FloodWater:0}% water. Prepare: build the Lowland levee and stay, or move to higher ground (Projects).</color>\n";
                }
                if (here)
                    info += $"{c.Roster.Count} crew here. {kitText}Planetary projects take Materials from this camp.";
                else
                {
                    var names = new List<string>();
                    foreach (var cr in sel.Crew) names.Add(cr.name);
                    info += $"{sel.Crew.Count} crew: {string.Join(", ", names)}. Food {sel.Rations} (eats {sel.Crew.Count} a day).\n{kitText}It runs on its own while you're elsewhere.";
                }
            }
            else
            {
                c.TripFuel(selected, false, out int tch4, out int to2);
                int ts = c.TravelShifts(selected);
                info += $"Found a camp here: costs {MainGameColony.CampCostText}, taken from the camp you are at. "
                    + $"Trip by {MainGameColony.VehicleName(c.TripVehicle(selected))}: {tch4} methane + {to2} oxygen fuel, {(ts) * 7} day{((ts) * 7 == 1 ? "" : "s")} on the way.";
                string tripRisk = c.TripRiskText(selected, false);
                if (tripRisk.Length > 0) info += $" <color=#FF9A5A>{tripRisk}</color>";
                float selRival = c.RivalClaimProgress(selected);
                if (selRival > 0.01f)
                {
                    c.ContestSectorCost(selected, out int cMat, out int cFaith);
                    info += c.IsSectorRivalClaimed(selected)
                        ? $"\n<color=#FF6B6B><b>RIVAL CLAIMED (100%):</b> Sector locked by the Helios Extraction Combine. Click Contest Sector (-{cMat} Materials, -{cFaith} Faith) to break their claim.</color>"
                        : $"\n<color=#FFB05C><b>RIVAL CLAIMING ({selRival:0}%):</b> Helios Extraction Combine advancing. Found a camp first or Contest Sector (-{cMat} Materials, -{cFaith} Faith) to push them back -45%.</color>";
                    // HGW-337: rival faction lore and escalation stage on the Planet Map sector details.
                    info += "\n" + MainGameRivalFaction.MapLoreLine + "\n<color=#FFB0A0>" + c.RivalEscalationLine() + "</color>";
                }
                else if (selected > 0 && c.RivalClaimsEligible)
                {
                    info += "\n" + MainGameRivalFaction.MapLoreLine;
                }
                // PR B (Item 74): upfront Outpost Starter Checklist + never-stranded guarantee.
                info += "\n<size=84%>" + c.OutpostFoundingChecklist(selected) + "</size>";
            }
            if (sel.Founded && !here)
            {
                if (c.HasRailLink(c.ActiveCampIndex, selected))
                    info += "\n<size=85%><color=#7CE8FF>Mars Rail / Maglev linked: zero-methane electric convoys, 2 h.</color></size>";
                else
                {
                    string runRisk = c.TripRiskText(selected, true);
                    if (runRisk.Length > 0) info += $"\n<size=85%><color=#FF9A5A>Supply run {runRisk}</color></size>";
                }
            }
            if (sel.Founded)
            {
                foreach (var cv in c.ActiveConvoys)
                {
                    if (cv.ToCamp != selected && cv.FromCamp != selected) continue;
                    info += $"\n<size=83%><color=#FFE08A>Convoy in transit: {cv.CargoSummary} ({c.PlanetSectors[cv.FromCamp].Def.Name} -> {c.PlanetSectors[cv.ToCamp].Def.Name}, {cv.TransportName}, {MainGameColony.ConvoyTimeText(cv.DaysLeft)} left)</color></size>";
                }
            }
            if (c.HasFlatbed || c.HasRover || c.HasHopper || c.RailLinkCount > 0) info += $"\n<size=85%>{c.GarageLine()}</size>";
            detailText.text = MainGameUiText.SanitizeForTmp(info);

            foundButton.gameObject.SetActive(!sel.Founded);
            if (autoButton != null)
            {
                autoButton.gameObject.SetActive(sel.Founded);
                if (sel.Founded)
                {
                    bool isAuto = c.IsCampAutoMode(selected);
                    autoButton.GetComponent<Image>().color = isAuto
                        ? new Color(0.14f, 0.48f, 0.30f, 1f)
                        : new Color(0.16f, 0.28f, 0.44f, 1f);
                    autoLabel.text = isAuto ? "AUTO Mode: ON" : "AUTO Mode: OFF";
                }
            }
            if (doThisButton != null)
            {
                var ga = c.GetGlobalNextAction();
                doThisButton.gameObject.SetActive(ga.HasAction);
                if (ga.HasAction)
                {
                    doThisButton.GetComponent<Image>().color = ga.IsCrisis
                        ? new Color(0.72f, 0.20f, 0.16f, 1f)
                        : new Color(0.85f, 0.58f, 0.16f, 1f);
                    doThisLabel.text = ga.IsCrisis
                        ? $"DO THIS: {ga.CampName}!"
                        : $"DO THIS: {ga.CampName} >";
                }
            }
            if (!sel.Founded)
            {
                string why = c.WhyCannotFoundCamp(selected);
                foundButton.interactable = why.Length == 0;
                foundLabel.text = MainGameUiText.SanitizeForTmp(why.Length == 0 ? "Found camp here" : (c.IsSectorRivalClaimed(selected) ? "Rival claimed — contest" : c.FoundCampShortWhy(selected)));
                // 2026-12-18: the full reason lives in the note band under the buttons, not inside the button.
                if (!clean && why.Length > 0 && string.IsNullOrEmpty(noteText.text))
                    noteText.text = MainGameUiText.SanitizeForTmp(why);
            }
            if (contestButton != null)
            {
                bool showContest = !sel.Founded && c.RivalClaimProgress(selected) > 0.01f;
                contestButton.gameObject.SetActive(showContest);
                if (showContest)
                {
                    c.ContestSectorCost(selected, out int cMat, out int cFaith);
                    string cWhy = c.WhyCannotContestSector(selected);
                    contestButton.interactable = cWhy.Length == 0;
                    contestLabel.text = MainGameUiText.SanitizeForTmp($"Contest Sector (-{cMat} Mat, -{cFaith} Faith)");
                }
            }
            bool other = sel.Founded && !here;
            goButton.gameObject.SetActive(other);
            if (other)
            {
                string why = c.WhyCannotSwitchTo(selected);
                goButton.interactable = why.Length == 0;
                goLabel.text = MainGameUiText.SanitizeForTmp(why.Length == 0 ? (sel.IsHome ? "Go home to this camp" : "Go to this camp") : why);
            }
            supplyButton.gameObject.SetActive(other);
            if (other)
            {
                string why = c.WhyCannotSendSupplies(selected);
                supplyButton.interactable = why.Length == 0;
                // 2026-12-19 UI fix: a blocked supply run put its whole rover/hopper how-to inside the button, where it was
                // cut off with "...". The button now shows a short reason and the full instruction goes in the note band
                // under the buttons (same as the Found camp button), where it fits in full.
                supplyLabel.text = MainGameUiText.SanitizeForTmp(why.Length == 0 ? $"Send {MainGamePlanetData.SupplyRunRations} rations" : ShortSupplyWhy(why));
                if (!clean && why.Length > 0 && string.IsNullOrEmpty(noteText.text))
                    noteText.text = MainGameUiText.SanitizeForTmp(why);
            }
            bool outpost = sel.Founded && !sel.IsHome;
            recallButton.gameObject.SetActive(outpost);
            RefreshCrewRequest(c, outpost);
            if (outpost)
            {
                string why = c.WhyCannotRecall(selected);
                recallButton.interactable = why.Length == 0;
                string recallText = why.Length == 0 ? "Recall 1 colonist home" : why;
                if (recallText == "Nobody is left at this outpost.") recallText = "Nobody is left\nat this outpost.";
                recallLabel.text = MainGameUiText.SanitizeForTmp(recallText);
            }
            bool showRecon = here && sel.Founded;
            reconButton.gameObject.SetActive(showRecon);
            if (showRecon)
            {
                string rw = c.WhyCannotStartRoverRecon();
                bool active = c.RoverReconActive;
                reconButton.interactable = !active && rw.Length == 0;
                if (active)
                    reconLabel.text = MainGameUiText.SanitizeForTmp(
                        $"Rover recon — {c.RoverReconShiftsLeft} shift{(c.RoverReconShiftsLeft == 1 ? "" : "s")} left");
                else if (rw.Length == 0)
                    reconLabel.text = MainGameUiText.SanitizeForTmp("Rover recon (2 shifts, fuel)");
                else
                    reconLabel.text = MainGameUiText.SanitizeForTmp(rw);
                if (!clean && rw.Length > 0 && string.IsNullOrEmpty(noteText.text))
                    noteText.text = MainGameUiText.SanitizeForTmp(rw);
            }
            // PR B Tier 4 Mars Rail / Maglev button (mutually exclusive with reconButton since other == !here).
            bool showRail = other && (c.HasRailLink(c.ActiveCampIndex, selected) || (c.Research != null && c.Research.IsUnlocked(MainGameResearchId.MarsRail)));
            if (railButton != null)
            {
                railButton.gameObject.SetActive(showRail);
                if (showRail)
                {
                    if (c.HasRailLink(c.ActiveCampIndex, selected))
                    {
                        railButton.interactable = false;
                        railLabel.text = MainGameUiText.SanitizeForTmp("Mars Rail / Maglev linked (0-fuel electric)");
                    }
                    else
                    {
                        string rwhy = c.WhyCannotBuildRailLink(selected);
                        railButton.interactable = rwhy.Length == 0;
                        railLabel.text = MainGameUiText.SanitizeForTmp(rwhy.Length == 0
                            ? $"Build Mars Rail ({MainGameMobilityData.RailIronCost} iron, {MainGameMobilityData.RailMaterialsCost} Mat)"
                            : rwhy);
                    }
                }
            }
            // PR B Tier 1: offer Autonomous Flatbed Rover build in top-left button whenever researched and not yet built.
            var nextVeh = c.NextVehicleToBuild();
            bool showFlatbedBtn = nextVeh == MainGameVehicle.AutonomousFlatbed;
            vehicleButton.gameObject.SetActive(showFlatbedBtn);
            if (showFlatbedBtn)
            {
                string vwhy = c.WhyCannotBuildVehicle(MainGameVehicle.AutonomousFlatbed);
                vehicleButton.interactable = vwhy.Length == 0;
                MainGameColony.VehicleCost(MainGameVehicle.AutonomousFlatbed, out int fi, out int fm);
                vehicleLabel.text = MainGameUiText.SanitizeForTmp($"Build Flatbed ({fi} iron, {fm} Mat)");
            }
            RefreshTransportOverlays(c);
            RefreshNextStep(c);
            // HUD Slice 1: PLANETARY PROJECTS list hidden until the prologue contract is done.
            bool projectsShown = c.HudPlanetProjectsShown;
            if (clean) projectsShown = projectsShown && drawer == 1;
            if (projectsBox != null && projectsBox.activeSelf != projectsShown) projectsBox.SetActive(projectsShown);
            if (projectsShown) RefreshProjects(c, sel, outpost);
            RefreshWin(c);
            RefreshChronicle(c);
            LayoutNoteBand();
            RefreshCleanGlobe(c);
        }

        /// <summary>
        /// 2026-12-19 UI fix: the Rover recon / Mars Rail buttons sit in the strip just under the action row, and the
        /// note band started at the same height, so a note (for example "No pressurized rover ...") was drawn over the
        /// button label. When either of those buttons is showing, the note moves below it; otherwise it keeps its band.
        /// </summary>
        /// <summary>Short button label for a blocked supply run; the full reason is shown in the note band.</summary>
        static string ShortSupplyWhy(string why)
        {
            if (why.StartsWith("Needs a pressurized rover")) return "Needs a pressurized rover";
            if (why.StartsWith("Needs a hopper")) return "Needs a hopper";
            int cut = why.IndexOfAny(new[] { '.', ':', ';' });
            string first = cut > 0 ? why.Substring(0, cut) : why;
            return first.Length <= 34 ? first : "Can't send supplies";
        }

        void LayoutNoteBand()
        {
            if (noteText == null) return;
            bool lowerRow = (reconButton != null && reconButton.gameObject.activeSelf)
                || (railButton != null && railButton.gameObject.activeSelf)
                || (autoButton != null && autoButton.gameObject.activeSelf)
                || (doThisButton != null && doThisButton.gameObject.activeSelf);
            var rt = noteText.rectTransform;
            if (lowerRow)
            {
                rt.sizeDelta = new Vector2(1130f, 42f);
                rt.anchoredPosition = new Vector2(0f, -408f);
            }
            else
            {
                rt.sizeDelta = new Vector2(1130f, 80f);
                rt.anchoredPosition = new Vector2(0f, -387f);
            }
        }

        void ToggleWin()
        {
            if (winPanel == null) return;
            if (chroniclePanel != null && chroniclePanel.activeSelf) { chroniclePanel.SetActive(false); if (chronicleToggleLabel != null) chronicleToggleLabel.text = "Chronicle"; }
            winPanel.SetActive(!winPanel.activeSelf);
            if (clean) drawer = 0;
            if (winToggleLabel != null) winToggleLabel.text = winPanel.activeSelf ? "Back to map" : "How to win";
            Refresh();
        }

        void ToggleChronicle()
        {
            if (chroniclePanel == null) return;
            if (winPanel != null && winPanel.activeSelf) { winPanel.SetActive(false); if (winToggleLabel != null) winToggleLabel.text = "How to win"; }
            chroniclePanel.SetActive(!chroniclePanel.activeSelf);
            if (clean) drawer = 0;
            if (chronicleToggleLabel != null) chronicleToggleLabel.text = chroniclePanel.activeSelf ? "Back to map" : "Chronicle";
            Refresh();
        }

        void RefreshChronicle(MainGameColony c)
        {
            if (chroniclePanel == null || !chroniclePanel.activeSelf || chronicleBody == null) return;
            chronicleBody.text = MainGameUiText.SanitizeForTmp(c.ChroniclePanelText(22));
        }

        /// <summary>The How to win panel: each win meter, how close it is, and what pushes it.</summary>
        void RefreshWin(MainGameColony c)
        {
            if (winPanel == null || !winPanel.activeSelf) return;
            int g = c.TerraformMilestone, n = MainGameWorksData.Goals.Length;
            int metCount = 0;
            var meters = c.WinMeters();
            foreach (var m in meters) if (m.Met) metCount++;
            winHeader.text = MainGameUiText.SanitizeForTmp(
                (c.LivingPlanetWon ? "<b>Mars is a living planet.</b> " : $"<b>{metCount} of {meters.Count} win meters are met.</b> ")
                + $"You win when ALL {meters.Count} are met at the same time, in any order and by any mix of projects. "
                + (g < n ? $"Current step ({g + 1} of {n}): {MainGameWorksData.Goals[g].Title}." : ""));
            for (int i = 0; i < winRows.Count && i < meters.Count; i++)
            {
                var m = meters[i]; var row = winRows[i];
                row.row.color = m.Met ? new Color(0.10f, 0.26f, 0.16f, 1f) : new Color(0.10f, 0.14f, 0.20f, 1f);
                row.name.text = MainGameUiText.SanitizeForTmp($"<b>{(m.Met ? "✓ " : "")}{m.Name}</b>");
                row.now.text = MainGameUiText.SanitizeForTmp($"{m.Now} of {m.Target}  ({Mathf.RoundToInt(m.Progress * 100f)}%)");
                var frt = row.fill.rectTransform;
                frt.sizeDelta = new Vector2(Mathf.Max(2f, WinBarWidth * m.Progress), frt.sizeDelta.y);
                row.fill.color = m.Met ? new Color(0.35f, 0.85f, 0.45f, 1f) : Color.Lerp(new Color(0.85f, 0.45f, 0.2f, 1f), new Color(0.35f, 0.7f, 0.9f, 1f), m.Progress);
                row.pushers.text = MainGameUiText.SanitizeForTmp("<b>Pushed by:</b> " + m.Pushers);
            }
        }

        /// <summary>HGW-407 pass 7: in Age I a locked PROJECTS row keeps its real requirement but reads as a requirement, not a competing instruction.</summary>
        string ProjectsRowText(MainGameColony c, MainGamePlanetProject p, string text)
        {
            if (!clean || string.IsNullOrEmpty(text) || !c.TerraformChapterActive || (c.CurrentEra != MarsEra.FrontierLanding && c.CriticalMission == null)) return text;
            string lockReason = c.ProjectResearchLockReason(p);
            if (lockReason.Length == 0 || text != lockReason) return text;
            var req = MainGameColony.RequiredResearchForProject(p);
            if (req == MainGameResearchId.None) return text;
            string name = MainGameResearch.DisplayName(req);
            if (c.Research != null && c.Research.Active == req) return $"Requires {name} research (under way now).";
            if (c.ScienceLabCount == 0) return $"Requires a Science Lab and {name} research.";
            if (lockReason.StartsWith("Advance to ", StringComparison.Ordinal)) return $"Requires {name} research: " + char.ToLowerInvariant(lockReason[0]) + lockReason.Substring(1);
            return $"Requires {name} research.";
        }

        void RefreshProjects(MainGameColony c, MainGamePlanetSector sel, bool outpost)
        {
            int g = c.TerraformMilestone;
            int n = MainGameWorksData.Goals.Length;
            string next = g < n ? c.GoalProgress(g) : "Mars is a living planet.";
            projectsHeader.text = MainGameUiText.SanitizeForTmp(
                $"<b>Goal {Math.Min(g + 1, n)} of {n}:</b> {next}\n<size=85%>Warming target {c.TemperatureTarget:0}°C · polar CO2 left {c.PolarCo2Left:0.0000} atm · "
                + $"loss {c.AtmosphericLossPerYear:0.0000} atm/yr{(c.MagneticShieldOnline ? " (shielded)" : "")} · Materials here {c.GetStock(MainGameResourceId.Minerals)}\n"
                + $"<b>{c.ColonyLegacyTitle}</b> · {c.PopulationLine()} · {MainGameEraData.EraShortName(c.CurrentEra)} · Districts {c.TotalCivicDistricts} · Ledger {MainGameLedger.Points}"
                + $"\nLaws: {c.ActiveLawsSummary()}" + (c.EarthDropsPhasedOut ? $" · Self-sufficient (Yr {c.EarthDropsPhasedOutYear})" : "")
                + (c.HasNextEra ? $"\n{c.NextEraRequirementSummary()}\n{c.NextEraDeadlineLine()}" : "") + "</size>");
            if (MainGameRealisticPlanetData.Enabled && !clean)
                projectsHeader.text = MainGameUiText.SanitizeForTmp(
                    $"<b>Goal {Math.Min(g + 1, n)} of {n}:</b> {next}\n<size=85%>Warming target {c.TemperatureTarget:0}°C · CO2 {MainGameRealisticWorks.Pa(c.RealisticPlanet.S.co2)} · Materials here {c.GetStock(MainGameResourceId.Minerals)}\n"
                    + $"{c.NextEraRequirementSummary()}\n{c.NextEraDeadlineLine()}</size>");
            if (clean)
            {
                // HGW-407 pass 7: in Age I the PROJECTS header names the same next step as the Objective Box, from the same source.
                if (c.TerraformChapterActive && (c.CurrentEra == MarsEra.FrontierLanding || c.CriticalMission != null))
                {
                    string boxStep = MainGameObjectiveBoxUI.ShownNextStepOnGlobe(c);
                    if (!string.IsNullOrEmpty(boxStep)) next = boxStep;
                }
                projectsHeader.text = MainGameUiText.SanitizeForTmp(c.TerraformChapterActive
                    ? $"<b>Next goal:</b> {next}"
                    : $"<b>Next goal:</b> {next}\n<size=85%>Materials here: {c.GetStock(MainGameResourceId.Minerals)}</size>");
                if (cleanProjectsMaterials != null)
                    cleanProjectsMaterials.text = MainGameUiText.SanitizeForTmp($"Materials here: {c.GetStock(MainGameResourceId.Minerals)}");
            }
            RefreshLongSkipLabels();
            bool canSkip = c.CanTimeSkip(out _);
            foreach (var sb in mapTimeSkipButtons)
                if (sb != null) sb.interactable = canSkip;
            for (int i = 0; i < projectButtons.Count; i++)
            {
                var p = (MainGamePlanetProject)i;
                var d = MainGameWorksData.Def(p);
                int built = c.Built(p), queued = c.Queued(p);
                if (p == MainGamePlanetProject.GreenhouseFactory)
                {
                    int brokenGhg = c.GhgFactoryBrokenHere;
                    int unpowered = Math.Max(0, c.GhgFactoryCount - c.GhgFactoryPoweredCount);
                    string countGhg = $" · {built}/{d.Max} built";
                    string buildingGhg = queued > 0 ? $" · {queued} building{(MainGameRealisticPlanetData.Enabled ? "" : " on colony map")}" : "";
                    if (brokenGhg > 0) buildingGhg += $" · {brokenGhg} broken";
                    if (MainGameRealisticPlanetData.Enabled && c.GhgCommissioningCount > 0) buildingGhg += $" · {c.GhgCommissioningCount} commissioning, {MainGameWorksData.FormatYears((float)c.GhgCommissioningLeft)} left";
                    if (unpowered > 0) buildingGhg += $" · {unpowered} unpowered";
                    string lockReason = ProjectsRowText(c, p, c.ProjectResearchLockReason(p));
                    bool canPlace = false;
                    string stateGhg;
                    if (!c.TerraformChapterActive)
                    {
                        stateGhg = "<color=#fc9>Finish the prologue contract first.</color>";
                    }
                    else if (lockReason.Length > 0)
                    {
                        stateGhg = $"<color=#fc9>{lockReason}</color>";
                    }
                    else if (!c.CampShowsBuildingCard(MainGameBuildingId.GhgFactory))
                    {
                        stateGhg = $"<color=#fc9>{MainGameColony.GhgOutpostReason}</color>";
                    }
                    else if (built + queued >= d.Max)
                    {
                        stateGhg = built >= d.Max ? $"<color=#fc9>Built (max {d.Max}).</color>" : "<color=#fc9>Being built on colony map.</color>";
                    }
                    else
                    {
                        int mats = c.GetStock(MainGameResourceId.Minerals);
                        if (mats < MainGameData.GhgFactoryMineralCost)
                        {
                            stateGhg = $"<color=#fc9>Build on colony map: needs {MainGameData.GhgFactoryMineralCost} Materials (you have {mats}).</color>";
                        }
                        else
                        {
                            canPlace = true;
                            stateGhg = $"<color=#9f9>Build on colony map: {MainGameData.GhgFactoryMineralCost} Materials, {MainGameData.GhgFactoryPowerKw} kW — click to place</color>";
                        }
                    }
                    projectButtons[i].button.interactable = canPlace;
                    projectButtons[i].label.text = MainGameUiText.SanitizeForTmp($"<b>{d.Name}</b> <color=#8fe3a0><b>[{d.Tag}]</b></color>{countGhg}{buildingGhg}\n<size={ProjectBodySize:0}>{d.Effect}. {stateGhg}</size>");
                    continue;
                }
                string why = ProjectsRowText(c, p, c.WhyCannotStartProject(p));
                string count = d.Max == 1 ? "" : d.Max > 1 ? $" · {built}/{d.Max}" : built > 0 ? $" · {built} so far" : "";
                if (p == MainGamePlanetProject.GhgExpansion) count = $" · {c.GhgExpansionUnits} units added";
                if (p == MainGamePlanetProject.OxygenDome && built > 0) count = $" · {c.RealisticPlanet.DomesFilled}/{built} filled";
                string building = "";
                foreach (var j in c.WorksJobs) if (j.Project == p) { building = $" · building, {MainGameWorksData.FormatYears(j.YearsLeft)} left"; break; }
                string state = why.Length == 0 ? $"<color=#9f9>Start: {d.Cost} Materials, {MainGameWorksData.FormatYears(d.DurationYears)}</color>" : $"<color=#fc9>{why}</color>";
                // Card hazards: a project is a strong card; its hazard is announced a few shifts ahead.
                var pr = c.ProjectRisk(p);
                if (c.TerraformChapterActive)
                    state += $" <color=#FF9A5A>Risk {pr.Chance * 100f:0}% {MainGameHazardData.HazardName(pr.Hazard)} ({MainGameHazardData.ImpendingLeadShifts * 7} days' warning{(pr.Strain > 0 ? ", ↑ " + MainGameHazardData.StrainName(pr.Category) : "")})</color>";
                projectButtons[i].button.interactable = why.Length == 0;
                projectButtons[i].label.text = MainGameUiText.SanitizeForTmp($"<b>{d.Name}</b> <color=#8fe3a0><b>[{d.Tag}]</b></color>{count}{building}\n<size={ProjectBodySize:0}>{d.Effect}. {state}</size>");
            }
            LayoutProjectRows();
            tradeButton.gameObject.SetActive(outpost);
            if (outpost)
                tradeLabel.text = MainGameUiText.SanitizeForTmp(c.TradeRouteText(selected) + "  (click to change)");
            if (charterLawButton != null)
            {
                charterLawButton.gameObject.SetActive(!outpost && c.TerraformChapterActive);
                charterLawButton.interactable = c.MartianLawsUnlocked;
                if (charterLawLabel != null)
                    charterLawLabel.text = MainGameUiText.SanitizeForTmp(c.MartianLawsUnlocked
                        ? $"Charter Law: {MainGameEraData.GovernanceName(c.ActiveGovernanceLaw)} · {MainGameEraData.PopulationLawName(c.ActivePopulationLaw)}  (click to cycle)"
                        : "Martian Charter Laws unlock in Age II (100+ population)");
            }
        }

        /// <summary>Sizes each project row to its text (never below a readable minimum) and stacks the rows in the scroll content.</summary>
        void LayoutProjectRows()
        {
            if (projectsContent == null) return;
            float y = 0f;
            for (int i = 0; i < projectButtons.Count; i++)
            {
                var label = projectButtons[i].label;
                var rt = (RectTransform)projectButtons[i].button.transform;
                if (i == (int)MainGamePlanetProject.SolarSailFleet) { rt.gameObject.SetActive(false); continue; }
                float textW = rt.sizeDelta.x - 12f;
                if (clean)
                {
                    label.lineSpacing = 3f;
                    label.paragraphSpacing = 4f;
                }
                float pref = label.GetPreferredValues(label.text, textW, 0f).y;
                float h = Mathf.Max(58f, Mathf.Ceil(pref) + (clean ? 16f : 10f));
                rt.sizeDelta = new Vector2(rt.sizeDelta.x, h);
                rt.anchoredPosition = new Vector2(0f, -y);
                y += h + (clean ? 8f : 4f);
            }
            projectsContent.sizeDelta = new Vector2(0f, Mathf.Max(0f, y - 4f));
        }

        void StartProject(int index)
        {
            var c = Colony;
            if (c == null) return;
            var proj = (MainGamePlanetProject)index;
            if (proj == MainGamePlanetProject.GreenhouseFactory)
            {
                if (!c.CampShowsBuildingCard(MainGameBuildingId.GhgFactory))
                {
                    noteText.text = MainGameUiText.SanitizeForTmp(MainGameColony.GhgOutpostReason);
                    Refresh();
                    return;
                }
                if (!c.IsProjectResearchUnlocked(proj))
                {
                    noteText.text = MainGameUiText.SanitizeForTmp(c.ProjectResearchLockReason(proj));
                    Refresh();
                    return;
                }
                Close();
                MainGameController.Instance?.RefreshHandUnlocks();
                var deck = GameDevTV.RTS.Player.CardDeckController.Instance;
                var bar = UnityEngine.Object.FindAnyObjectByType<GameDevTV.RTS.UI.Containers.BottomBarActionsUI>();
                if (deck != null && bar != null)
                {
                    for (int h = 0; h < deck.Hand.Count; h++)
                    {
                        if (deck.Hand[h] is GameDevTV.RTS.Player.UnlockBuildingCardSO u
                            && u.buildingToUnlock != null
                            && MainGameCardMap.TryGetMainGameId(u.buildingToUnlock, out var bid)
                            && bid == MainGameBuildingId.GhgFactory)
                        {
                            bar.PlayBuildingCard(h, u.buildingToUnlock);
                            return;
                        }
                    }
                }
                MainGameHUD.Instance?.ShowNote(new List<string> { "Select the Greenhouse-Gas Factory card in your hand to place it on the colony map." });
                return;
            }
            bool started = c.TryStartProject(proj, new List<string>());
            bool beat4Handoff = false;
            if (started)
            {
                c.OnPrologueProjectStarted(proj);
                if (proj == MainGamePlanetProject.NanorodLoft && clean && c.WantsPrologueBeat4AdvanceTime)
                {
                    if (drawer == 1) drawer = 0;
                    beat4Handoff = true;
                }
            }
            noteText.text = beat4Handoff ? "" : MainGameUiText.SanitizeForTmp(c.LastPlanetNote);
            MainGameHUD.Instance?.Refresh(c);
            Refresh();
        }

        void RunMissionAdvance()
        {
            var c = Colony;
            if (c == null) return;
            if (MainGameLongStepData.Enabled) geoscapeScanning = false;
            bool ok = c.AdvanceToNextMissionEvent(out string summary);
            MainGameHUD.Instance?.ShowNote(new List<string> { summary });
            if (c.ContractCancelled) MainGameController.Instance?.TryTriggerMainGameContractGameOver();
            if (ok) MainGameTimeLapse.RecordPlay();
            if (clean) noteText.text = MainGameUiText.SanitizeForTmp(summary ?? "");
            Refresh();
        }

        void RunMapTimeSkip(float years, bool nextEvent)
        {
            var c = Colony;
            if (c == null) return;
            if (MainGameLongStepData.Enabled) geoscapeScanning = false;
            bool ok = nextEvent ? c.AdvanceToNextMissionEvent(out string summary) : c.TryAdvanceTimeSkip(years, out summary);
            MainGameHUD.Instance?.ShowNote(new List<string> { summary });
            if (c.ContractCancelled) MainGameController.Instance?.TryTriggerMainGameContractGameOver();
            if (ok) MainGameTimeLapse.RecordPlay();
            if (clean) noteText.text = MainGameUiText.SanitizeForTmp(summary ?? "");
            Refresh();
        }

        void CycleTrade()
        {
            var c = Colony;
            if (c == null) return;
            c.CycleTradeRoute(selected);
            noteText.text = MainGameUiText.SanitizeForTmp(c.LastPlanetNote);
            Refresh();
        }

        /// <summary>PR B / M79: draw Mars Rail links and live in-transit supply convoy dots/paths on the Planet Map.</summary>
        /// <summary>Every frame while the map is open: advance convoys with the continuous clock and glide their dots.</summary>
        void TickConvoyDots(MainGameColony c)
        {
            c.AdvanceSupplyConvoys();
            if (c.ActiveConvoys.Count != overlayConvoyCount || c.RailLinkCount != overlayRailCount)
            {
                RefreshTransportOverlays(c);
                Refresh();
                return;
            }
            for (int i = 0; i < convoyDots.Count; i++)
            {
                var (dot, cv, a, b) = convoyDots[i];
                if (dot != null) dot.anchoredPosition = Vector2.Lerp(a, b, MainGameColony.ConvoyProgress(cv));
            }
        }

        void RefreshTransportOverlays(MainGameColony c)
        {
            if (marsGlobe != null) return;
            if (mapOverlayRoot == null || c == null) return;
            foreach (var go in mapOverlayObjects) if (go != null) Destroy(go);
            mapOverlayObjects.Clear();
            convoyDots.Clear();
            overlayConvoyCount = c.ActiveConvoys.Count;
            overlayRailCount = c.RailLinkCount;

            // Draw Tier 4 Mars Rail / Maglev lines (electric cyan)
            foreach (var link in c.RailLinks)
            {
                if (link.a < 0 || link.a >= MainGamePlanetData.Sectors.Length || link.b < 0 || link.b >= MainGamePlanetData.Sectors.Length) continue;
                Vector2 pA = MainGamePlanetData.Sectors[link.a].MapPos;
                Vector2 pB = MainGamePlanetData.Sectors[link.b].MapPos;
                DrawMapLine(pA, pB, 5f, new Color(0.35f, 0.90f, 1f, 0.85f), "RailLink");
            }

            // Draw M79 active supply convoys (amber path + moving progress dot)
            foreach (var cv in c.ActiveConvoys)
            {
                if (cv.FromCamp < 0 || cv.FromCamp >= MainGamePlanetData.Sectors.Length || cv.ToCamp < 0 || cv.ToCamp >= MainGamePlanetData.Sectors.Length) continue;
                Vector2 pA = MainGamePlanetData.Sectors[cv.FromCamp].MapPos;
                Vector2 pB = MainGamePlanetData.Sectors[cv.ToCamp].MapPos;
                DrawMapLine(pA, pB, 3f, new Color(1f, 0.82f, 0.30f, 0.75f), "ConvoyPath");
                Vector2 dotPos = Vector2.Lerp(pA, pB, MainGameColony.ConvoyProgress(cv));
                var dot = new GameObject("ConvoyDot", typeof(RectTransform), typeof(Image));
                dot.transform.SetParent(mapOverlayRoot, false);
                var drt = dot.GetComponent<RectTransform>();
                drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0.5f, 0.5f);
                drt.sizeDelta = new Vector2(18f, 18f);
                drt.anchoredPosition = dotPos;
                convoyDots.Add((drt, cv, pA, pB));
                var img = dot.GetComponent<Image>();
                img.color = new Color(1f, 0.92f, 0.32f, 1f);
                img.raycastTarget = false;
                mapOverlayObjects.Add(dot);
            }
        }

        void DrawMapLine(Vector2 a, Vector2 b, float thickness, Color color, string name)
        {
            Vector2 diff = b - a;
            float len = diff.magnitude;
            if (len < 1f) return;
            var line = new GameObject(name, typeof(RectTransform), typeof(Image));
            line.transform.SetParent(mapOverlayRoot, false);
            var lrt = line.GetComponent<RectTransform>();
            lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(0.5f, 0.5f);
            lrt.sizeDelta = new Vector2(len, thickness);
            lrt.anchoredPosition = (a + b) * 0.5f;
            lrt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg);
            var img = line.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            mapOverlayObjects.Add(line);
        }


        /// <summary>Warm golden-amber city-light halos &amp; satellite clusters on founded sectors, scaling with SettlementPopulation &amp; CivicDistricts.</summary>
        void RefreshCityLights(MainGameColony c)
        {
            if (marsGlobe != null) return;
            if (cityLightsBackRoot == null || c == null || c.PlanetSectors == null) return;

            int sig = 23;
            for (int i = 0; i < c.PlanetSectors.Count; i++)
            {
                var s = c.PlanetSectors[i];
                long pop = s.Founded ? Math.Max(s.SettlementPopulation, c.CampCrewCount(i)) : 0;
                int popBucket = pop >= 100_000 ? 6 : pop >= 25_000 ? 5 : pop >= 5_000 ? 4 : pop >= 1_000 ? 3 : pop >= 100 ? 2 : pop > 0 ? 1 : 0;
                sig = sig * 31 + (s.Founded ? 1 : 0);
                sig = sig * 31 + popBucket;
                sig = sig * 31 + s.CivicDistricts;
            }
            if (sig == cityLightsSignature && cityLightObjects.Count > 0) return;
            cityLightsSignature = sig;

            for (int i = 0; i < cityLightObjects.Count; i++)
                if (cityLightObjects[i] != null) Destroy(cityLightObjects[i]);
            cityLightObjects.Clear();

            EnsureCityLightSprites();

            const float halfW = 544f;
            const float halfH = 178f;

            for (int i = 0; i < c.PlanetSectors.Count && i < MainGamePlanetData.Sectors.Length; i++)
            {
                var s = c.PlanetSectors[i];
                if (!s.Founded) continue;

                long pop = Math.Max(s.SettlementPopulation, c.CampCrewCount(i));
                int districts = Math.Max(0, s.CivicDistricts);
                Vector2 center = MainGamePlanetData.Sectors[i].MapPos;

                // Determine visual scale: outpost (<100), town (100-5k), city/metropolis (5k-100k+ / multiple districts)
                float tier01;
                int nodeCount;
                Vector2 haloSize;
                float haloAlpha;
                if (pop < 100 && districts == 0)
                {
                    tier01 = 0.12f;
                    nodeCount = 4;
                    haloSize = new Vector2(330f, 138f);
                    haloAlpha = 0.34f;
                }
                else if (pop < 5_000 && districts < 6)
                {
                    float t = Mathf.Clamp01(Mathf.Log10(Mathf.Max(100f, pop) / 100f) / Mathf.Log10(50f));
                    tier01 = Mathf.Lerp(0.28f, 0.58f, t);
                    nodeCount = Mathf.RoundToInt(Mathf.Lerp(10f, 20f, t)) + Mathf.Min(6, districts);
                    haloSize = new Vector2(Mathf.Lerp(355f, 410f, t), Mathf.Lerp(158f, 198f, t));
                    haloAlpha = Mathf.Lerp(0.46f, 0.62f, t);
                }
                else
                {
                    float popLog = Mathf.Clamp01((Mathf.Log10(Mathf.Max(5_000f, pop)) - 3.7f) / 2.3f);
                    float distFrac = Mathf.Clamp01(districts / 40f);
                    float t = Mathf.Clamp01(Mathf.Max(popLog, distFrac));
                    tier01 = Mathf.Lerp(0.65f, 1.0f, t);
                    nodeCount = Mathf.RoundToInt(Mathf.Lerp(24f, 48f, t));
                    haloSize = new Vector2(Mathf.Lerp(430f, 540f, t), Mathf.Lerp(210f, 275f, t));
                    haloAlpha = Mathf.Lerp(0.66f, 0.84f, t);
                }

                // Soft wide outer amber urban glow behind the sector tile
                SpawnCityGlow(cityLightsBackRoot, $"CityHaloOuter_{i}", center, haloSize,
                    new Color(1.00f, 0.64f, 0.18f, haloAlpha * 0.68f), cityGlowSprite);
                // Brighter warm golden inner core halo
                SpawnCityGlow(cityLightsBackRoot, $"CityHaloInner_{i}", center, haloSize * 0.78f,
                    new Color(1.00f, 0.82f, 0.36f, haloAlpha * 0.82f), cityGlowSprite);

                // Deterministic radiating satellite city-light nodes around the sector perimeter and out across Mars
                uint seed = (uint)(i * 2654435761u ^ 0x51A7F3u);
                for (int n = 0; n < nodeCount; n++)
                {
                    float ang = NextCityFloat(ref seed) * Mathf.PI * 2f;
                    float spread = Mathf.Lerp(0.15f, 1.0f, Mathf.Pow(NextCityFloat(ref seed), 0.75f));
                    float rx = Mathf.Lerp(148f, haloSize.x * 0.50f, spread);
                    float ry = Mathf.Lerp(55f, haloSize.y * 0.50f, spread);

                    float clusterJitter = (NextCityFloat(ref seed) - 0.5f) * 18f * tier01;
                    Vector2 pos = new Vector2(
                        Mathf.Clamp(center.x + Mathf.Cos(ang) * rx + clusterJitter, -halfW, halfW),
                        Mathf.Clamp(center.y + Mathf.Sin(ang) * ry + clusterJitter * 0.6f, -halfH, halfH));

                    float sz = Mathf.Lerp(4.5f, 11.5f, (1f - spread * 0.55f) * tier01) * (0.75f + NextCityFloat(ref seed) * 0.55f);
                    Color nodeCol = Color.Lerp(
                        new Color(1.00f, 0.89f, 0.54f, 0.96f),
                        new Color(1.00f, 0.66f, 0.22f, 0.84f),
                        spread);

                    Transform layer = (n % 4 == 0 && spread < 0.35f && cityLightsFrontRoot != null)
                        ? cityLightsFrontRoot
                        : cityLightsBackRoot;
                    SpawnCityGlow(layer, $"CityNode_{i}_{n}", pos, new Vector2(sz, sz), nodeCol, cityNodeSprite);
                }
            }
        }

        void SpawnCityGlow(Transform parent, string name, Vector2 anchoredPos, Vector2 size, Color color, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            cityLightObjects.Add(go);
        }

        static void EnsureCityLightSprites()
        {
            if (cityGlowSprite == null)
                cityGlowSprite = CreateRadialSprite(64, power: 2.15f);
            if (cityNodeSprite == null)
                cityNodeSprite = CreateRadialSprite(16, power: 1.45f);
        }

        static Sprite CreateRadialSprite(int size, float power)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = $"CityLightRadial_{size}",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float half = (size - 1) * 0.5f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = d >= 1f ? 0f : Mathf.Pow(1f - d, power);
                    byte ab = (byte)Mathf.Clamp(Mathf.RoundToInt(a * 255f), 0, 255);
                    pixels[y * size + x] = new Color32(255, 255, 255, ab);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        static float NextCityFloat(ref uint s)
        {
            s ^= s << 13;
            s ^= s >> 17;
            s ^= s << 5;
            return (s & 0x00FFFFFFu) / 16777216f;
        }

        /// <summary>Visible change (phase 6): the disc greens, the caps shrink as CO2 and ice go, and a sea fills the low south.</summary>
        void RefreshLook(MainGameColony c)
        {
            if (marsGlobe != null)
            {
                var mainCam = Camera.main;
                if (mainCam != null && mainCam.clearFlags == CameraClearFlags.SolidColor)
                    mainCam.backgroundColor = Color.Lerp(new Color(0.55f, 0.36f, 0.28f), new Color(0.45f, 0.62f, 0.82f), c.PlanetLook);
                return;
            }
            if (mapImage == null) return;
            float look = c.PlanetLook;
            mapImage.color = Color.Lerp(new Color(0.42f, 0.18f, 0.10f, 1f), new Color(0.22f, 0.55f, 0.22f, 1f), Mathf.Clamp01(look * 1.15f));
            if (equatorBand != null) equatorBand.color = Color.Lerp(new Color(0.65f, 0.32f, 0.16f, 0.5f), new Color(0.35f, 0.70f, 0.28f, 0.45f), look);
            float capLeft = Mathf.Clamp01(c.PolarCo2Left / MainGameWorksData.PolarCo2Reservoir) * 0.5f + Mathf.Clamp01(1f - c.PlanetWater / MainGameWorksData.WaterCap) * 0.5f;
            var capCol = new Color(0.85f, 0.9f, 0.95f, 0.1f + 0.3f * capLeft);
            northCap.color = capCol;
            southCap.color = capCol;
            var srt = sea.rectTransform;
            float h = Mathf.Lerp(0f, 190f, Mathf.Clamp01(c.WaterLook));
            srt.sizeDelta = new Vector2(srt.sizeDelta.x, h);
            sea.color = new Color(0.10f, 0.36f, 0.78f, h > 0.5f ? Mathf.Lerp(0.55f, 0.85f, Mathf.Clamp01(c.PlanetWater / MainGameWorksData.WinWater)) : 0f);
            var cam = Camera.main;
            if (cam != null && cam.clearFlags == CameraClearFlags.SolidColor)
                cam.backgroundColor = Color.Lerp(new Color(0.55f, 0.36f, 0.28f), new Color(0.45f, 0.62f, 0.82f), look);
        }

        static Color SpecialtyColor(MainGameSectorSpecialty s) => s switch
        {
            MainGameSectorSpecialty.HomeCamp => new Color(0.30f, 0.55f, 0.38f, 1f),
            MainGameSectorSpecialty.PolarIce => new Color(0.62f, 0.74f, 0.84f, 1f),
            MainGameSectorSpecialty.WarmEquator => new Color(0.78f, 0.47f, 0.24f, 1f),
            MainGameSectorSpecialty.MineralHighlands => new Color(0.55f, 0.40f, 0.36f, 1f),
            MainGameSectorSpecialty.LowlandBasin => new Color(0.45f, 0.30f, 0.26f, 1f),
            _ => Color.gray
        };

        void Build()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1350;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            // Lower-right chrome cluster (Brian 2026-12-21): bottom right, above the timeline, left of the Details chip.
            openButton = MakeButton(transform, "Planet Map Button", "Planet Map", new Vector2(1f, 0f),
                new Vector2(-(12f + 104f + 6f + 132f + 6f), MainGameUiLayout.LiveCardBottomMargin),
                new Vector2(280f, 34f), new Color(0.15f, 0.32f, 0.5f, 0.95f), Open, 18f, out openLabel).gameObject;
            openButton.SetActive(false);
            if (openLabel != null)
            {
                // Lower-right cluster: keep "Planet Map · <camp>" on one line.
                openLabel.textWrappingMode = TextWrappingModes.NoWrap;
                openLabel.enableAutoSizing = true;
                openLabel.fontSizeMax = 18f;
                openLabel.fontSizeMin = 12f;
            }

            panel = new GameObject("Planet Map", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(transform, false);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one; prt.offsetMin = prt.offsetMax = Vector2.zero;
            // 2026-12-18: opaque navy so the hand cards and the 3D scene never bleed through the map text.
            panel.GetComponent<Image>().color = new Color(0.03f, 0.05f, 0.09f, 1f);

            var box = new GameObject("Box", typeof(RectTransform), typeof(Image));
            box.transform.SetParent(panel.transform, false);
            var brt = box.GetComponent<RectTransform>();
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0.5f);
            brt.sizeDelta = new Vector2(1180f, 860f);
            brt.anchoredPosition = new Vector2(-330f, 0f);
            box.GetComponent<Image>().color = new Color(0.05f, 0.07f, 0.1f, 1f);

            // Planetary projects (item 18 phases 2–5) and the trade route of the selected outpost (phase 7).
            var pbox = new GameObject("Projects", typeof(RectTransform), typeof(Image));
            projectsBox = pbox;
            pbox.transform.SetParent(panel.transform, false);
            var pbrt = pbox.GetComponent<RectTransform>();
            pbrt.anchorMin = pbrt.anchorMax = pbrt.pivot = new Vector2(0.5f, 0.5f);
            pbrt.sizeDelta = new Vector2(620f, 860f);
            pbrt.anchoredPosition = new Vector2(600f, 0f);
            pbox.GetComponent<Image>().color = new Color(0.06f, 0.08f, 0.11f, 1f);
            Label(pbox.transform, "Projects Title", "PLANETARY PROJECTS", 26f, FontStyles.Bold, new Vector2(0f, 400f), new Vector2(580f, 36f), TextAlignmentOptions.Center);
            projectsHeader = Label(pbox.transform, "Goal", "", 16f, FontStyles.Normal, new Vector2(0f, 335f), new Vector2(590f, 96f), TextAlignmentOptions.TopLeft);
            projectsHeader.color = new Color(0.8f, 0.92f, 1f, 1f);
            projectsHeader.enableAutoSizing = true;
            projectsHeader.fontSizeMin = 9f;
            projectsHeader.fontSizeMax = 16f;
            // 2026-12-19 UI fix: 15 projects squeezed into ~40 px rows shrank the text to ~8 px and ran lines together.
            // Rows are now tall enough for readable text, and the list scrolls (mouse wheel or drag) inside a masked viewport.
            // Real multi-year Time Skip bar right above the Projects list (replaces old fake completion skips).
            // HGW-414: XCOM 2-style Mission-Driven Time Progression (replaces arbitrary manual year-skip buttons).
            var skipSpecs = new (string label, float yrs, bool nextEvent, float x, float w)[]
            {
                ("Next Mission Event", 0f, true, 0f, 590f),
            };
            mapTimeSkipButtons.Clear();
            if (MainGameLongStepData.Enabled) { BuildLongSkipButtons(pbox.transform); skipSpecs = new (string label, float yrs, bool nextEvent, float x, float w)[0]; }
            foreach (var sp in skipSpecs)
            {
                float yrs = sp.yrs;
                bool ne = sp.nextEvent;
                var sb = MakeButton(pbox.transform, "PlanetMap TimeSkip " + sp.label + " Button", "Skip " + sp.label,
                    new Vector2(0.5f, 0.5f), new Vector2(sp.x, 263f), new Vector2(sp.w, 34f),
                    ne ? new Color(0.18f, 0.36f, 0.50f, 1f) : new Color(0.12f, 0.24f, 0.38f, 1f),
                    () => RunMapTimeSkip(yrs, ne), 14f, out _);
                mapTimeSkipButtons.Add(sb);
            }

            var viewport = new GameObject("Projects Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            viewport.transform.SetParent(pbox.transform, false);
            var vrt = viewport.GetComponent<RectTransform>();
            vrt.anchorMin = vrt.anchorMax = vrt.pivot = new Vector2(0.5f, 0.5f);
            vrt.sizeDelta = new Vector2(600f, ProjectsViewportH);
            vrt.anchoredPosition = new Vector2(0f, ProjectsViewportTop - ProjectsViewportH * 0.5f);
            viewport.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);
            var content = new GameObject("Projects Content", typeof(RectTransform));
            content.transform.SetParent(viewport.transform, false);
            projectsContent = content.GetComponent<RectTransform>();
            projectsContent.anchorMin = new Vector2(0f, 1f); projectsContent.anchorMax = new Vector2(1f, 1f); projectsContent.pivot = new Vector2(0.5f, 1f);
            projectsContent.offsetMin = new Vector2(0f, -ProjectsViewportH); projectsContent.offsetMax = Vector2.zero;
            var scroll = viewport.GetComponent<ScrollRect>();
            scroll.viewport = vrt;
            scroll.content = projectsContent;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            // 2026-12-19 UI fix: the project list scrolled but had no visible scrollbar, so players could not tell there were
            // more projects below. Add a draggable vertical bar in the gap to the right of the project rows (rows are 574 wide
            // in the 600 wide viewport, leaving 13 px), so it never covers project text. Permanent visibility keeps the
            // viewport size unchanged.
            var projectsBar = MainGameUiScrollbar.Add(viewport.transform, scroll, 1f, 2f, 2f);
            ((RectTransform)projectsBar.transform).offsetMin += new Vector2(2f, 0f);
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            int projCount = MainGameWorksData.Projects.Length;
            for (int i = 0; i < projCount; i++)
            {
                int idx = i;
                var pb = MakeButton(content.transform, "Project " + MainGameWorksData.Projects[i].Name + " Button", MainGameWorksData.Projects[i].Name,
                    new Vector2(0.5f, 1f), new Vector2(0f, -i * 70f), new Vector2(574f, 66f), new Color(0.16f, 0.24f, 0.32f, 1f), () => StartProject(idx), ProjectTitleSize, out var pl);
                pl.alignment = TextAlignmentOptions.TopLeft;
                pl.enableAutoSizing = false;
                pl.fontSize = ProjectTitleSize;
                pl.overflowMode = TextOverflowModes.Overflow;
                projectButtons.Add((pb, pl));
            }
            tradeButton = MakeButton(pbox.transform, "Trade Route Button", "Trade route", new Vector2(0.5f, 0.5f), new Vector2(0f, -385f),
                new Vector2(590f, 54f), new Color(0.38f, 0.3f, 0.14f, 1f), CycleTrade, 15f, out tradeLabel);
            charterLawButton = MakeButton(pbox.transform, "Charter Law Button", "Charter Laws", new Vector2(0.5f, 0.5f), new Vector2(0f, -385f),
                new Vector2(590f, 54f), new Color(0.16f, 0.30f, 0.44f, 1f), () =>
                {
                    var ctrl = MainGameController.Instance;
                    if (ctrl == null || ctrl.Colony == null) return;
                    string msg = ctrl.Colony.CycleNextCharterLaw();
                    if (!string.IsNullOrEmpty(msg)) MainGameHUD.Instance?.PrependNote(msg);
                    Refresh();
                }, 14f, out charterLawLabel);

            mapTitle = Label(box.transform, "Title", "PLANET MAP — MARS", 30f, FontStyles.Bold, new Vector2(-90f, 395f), new Vector2(560f, 44f), TextAlignmentOptions.Center);
            mapTitle.enableAutoSizing = true; mapTitle.fontSizeMin = 20f; mapTitle.fontSizeMax = 30f;
            metersText = Label(box.transform, "Meters", "", 18f, FontStyles.Normal, new Vector2(0f, 350f), new Vector2(1140f, 32f), TextAlignmentOptions.Center);
            metersText.enableAutoSizing = true;
            metersText.fontSizeMin = 11f;
            metersText.fontSizeMax = 18f;
            metersText.color = new Color(0.75f, 0.9f, 1f, 1f);

            // The planet: a rust-red disc area with latitude bands, sectors laid on top.
            var map = new GameObject("Planet", typeof(RectTransform), typeof(Image));
            map.transform.SetParent(box.transform, false);
            var mrt = map.GetComponent<RectTransform>();
            mrt.anchorMin = mrt.anchorMax = mrt.pivot = new Vector2(0.5f, 0.5f);
            mrt.sizeDelta = new Vector2(1120f, 396f);
            mrt.anchoredPosition = new Vector2(0f, 78f);
            mapImage = map.GetComponent<Image>();
            mapImage.color = new Color(0.02f, 0.04f, 0.08f, 1f);
            northCap = Band(map.transform, 190f, new Color(0.85f, 0.9f, 0.95f, 0f));
            northCap.gameObject.SetActive(false);
            southCap = Band(map.transform, -190f, new Color(0.85f, 0.9f, 0.95f, 0f));
            southCap.gameObject.SetActive(false);
            equatorBand = Band(map.transform, 0f, new Color(0.65f, 0.32f, 0.16f, 0f));
            equatorBand.gameObject.SetActive(false);
            // The sea rises from the low southern basins as liquid water grows.
            var seaGo = new GameObject("Sea", typeof(RectTransform), typeof(Image));
            seaGo.transform.SetParent(map.transform, false);
            var seaRt = seaGo.GetComponent<RectTransform>();
            seaRt.anchorMin = new Vector2(0f, 0f); seaRt.anchorMax = new Vector2(1f, 0f); seaRt.pivot = new Vector2(0.5f, 0f);
            seaRt.sizeDelta = new Vector2(0f, 0f);
            seaRt.anchoredPosition = Vector2.zero;
            sea = seaGo.GetComponent<Image>();
            sea.color = new Color(0.15f, 0.35f, 0.65f, 0f);
            sea.raycastTarget = false;

            var overlayGo = new GameObject("TransportOverlays", typeof(RectTransform));
            overlayGo.transform.SetParent(map.transform, false);
            var ort = overlayGo.GetComponent<RectTransform>();
            ort.anchorMin = Vector2.zero; ort.anchorMax = Vector2.one; ort.offsetMin = ort.offsetMax = Vector2.zero;
            mapOverlayRoot = overlayGo.transform;

            var cityBackGo = new GameObject("CityLightsBack", typeof(RectTransform));
            cityBackGo.transform.SetParent(map.transform, false);
            var cbrt = cityBackGo.GetComponent<RectTransform>();
            cbrt.anchorMin = Vector2.zero; cbrt.anchorMax = Vector2.one; cbrt.offsetMin = cbrt.offsetMax = Vector2.zero;
            cityLightsBackRoot = cityBackGo.transform;

            var c = Colony;
            for (int i = 0; i < MainGamePlanetData.Sectors.Length; i++)
            {
                int idx = i;
                var def = MainGamePlanetData.Sectors[i];
                var frameGo = new GameObject("Claim Frame " + def.Name, typeof(RectTransform), typeof(Image));
                frameGo.transform.SetParent(map.transform, false);
                var frt = frameGo.GetComponent<RectTransform>();
                frt.anchorMin = frt.anchorMax = frt.pivot = new Vector2(0.5f, 0.5f);
                frt.anchoredPosition = def.MapPos;
                frt.sizeDelta = new Vector2(290f + 14f, 104f + 14f);
                var frameImg = frameGo.GetComponent<Image>();
                frameImg.raycastTarget = false;
                frameImg.color = new Color(0f, 0f, 0f, 0f);
                claimFrames.Add(frameImg);
                var b = MakeButton(map.transform, "Sector " + def.Name, def.Name, new Vector2(0.5f, 0.5f), def.MapPos,
                    new Vector2(290f, 104f), SpecialtyColor(def.Specialty), () => ClickSector(idx), 19f, out var label);
                var ring = b.gameObject.AddComponent<Outline>();
                tiles.Add((b.GetComponent<Image>(), label, ring));

                // M91: bottom-anchored Rival Claim Bar inside each sector tile (hidden when 0%).
                var barGo = new GameObject("Rival Claim Bar", typeof(RectTransform), typeof(Image));
                barGo.transform.SetParent(b.transform, false);
                var rivalBarRt = barGo.GetComponent<RectTransform>();
                rivalBarRt.anchorMin = new Vector2(0f, 0f);
                rivalBarRt.anchorMax = new Vector2(1f, 0f);
                rivalBarRt.pivot = new Vector2(0.5f, 0f);
                rivalBarRt.offsetMin = new Vector2(8f, 4f);
                rivalBarRt.offsetMax = new Vector2(-8f, 18f);
                var barBg = barGo.GetComponent<Image>();
                barBg.color = new Color(0.08f, 0.05f, 0.05f, 0.92f);
                barBg.raycastTarget = false;

                var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
                fillGo.transform.SetParent(barGo.transform, false);
                var fillRt = fillGo.GetComponent<RectTransform>();
                fillRt.anchorMin = new Vector2(0f, 0f);
                fillRt.anchorMax = new Vector2(0f, 1f);
                fillRt.offsetMin = Vector2.zero;
                fillRt.offsetMax = Vector2.zero;
                var fillImg = fillGo.GetComponent<Image>();
                fillImg.color = RivalContestedFrame;
                fillImg.raycastTarget = false;

                var barLbl = Label(barGo.transform, "RivalLabel", "", 10.5f, FontStyles.Bold, Vector2.zero, new Vector2(266f, 14f), TextAlignmentOptions.Center);
                barLbl.color = Color.white;
                barLbl.raycastTarget = false;
                barGo.SetActive(false);
                rivalBars.Add((barGo, fillRt, fillImg, barLbl));
            }

            var cityFrontGo = new GameObject("CityLightsFront", typeof(RectTransform));
            cityFrontGo.transform.SetParent(map.transform, false);
            var cfrt = cityFrontGo.GetComponent<RectTransform>();
            cfrt.anchorMin = Vector2.zero; cfrt.anchorMax = Vector2.one; cfrt.offsetMin = cfrt.offsetMax = Vector2.zero;
            cityLightsFrontRoot = cityFrontGo.transform;

            // XCOM 2-style rotatable 3D Mars Globe (HGW-396) replacing the flat Mars rectangle.
            marsGlobe = map.AddComponent<MainGameMarsGlobe3D>();
            marsGlobe.Initialize(mrt, tiles, claimFrames, Select);
            marsGlobe.SetAnomalyCallback(SelectAnomaly);
            BuildGeoscapeOverlays(mrt);

            // Map bottom is -120, action buttons top is -295: use the whole gap so long sector text fits.
            detailText = Label(box.transform, "Detail", "", 18f, FontStyles.Normal, new Vector2(0f, -207f), new Vector2(1100f, 170f), TextAlignmentOptions.TopLeft);
            detailText.enableAutoSizing = true; detailText.fontSizeMin = 11f; detailText.fontSizeMax = 18f;
            detailText.overflowMode = TextOverflowModes.Truncate;
            foundButton = MakeButton(box.transform, "Found Camp Button", "Found camp here", new Vector2(0.5f, 0.5f), new Vector2(-370f, -320f),
                new Vector2(360f, 50f), new Color(0.15f, 0.45f, 0.28f, 1f), Found, 18f, out foundLabel);
            contestButton = MakeButton(box.transform, "Contest Sector Button", "Contest Sector", new Vector2(0.5f, 0.5f), new Vector2(10f, -320f),
                new Vector2(340f, 50f), new Color(0.68f, 0.24f, 0.16f, 1f), ContestSector, 17f, out contestLabel);
            contestButton.gameObject.SetActive(false);
            goButton = MakeButton(box.transform, "Go To Camp Button", "Go to this camp", new Vector2(0.5f, 0.5f), new Vector2(-370f, -320f),
                new Vector2(360f, 50f), new Color(0.15f, 0.45f, 0.28f, 1f), GoToCamp, 18f, out goLabel);
            supplyButton = MakeButton(box.transform, "Send Supplies Button", "Send rations", new Vector2(0.5f, 0.5f), new Vector2(0f, -320f),
                new Vector2(360f, 50f), new Color(0.2f, 0.36f, 0.5f, 1f), SendSupplies, 18f, out supplyLabel);
            // 2026-12-20 UI fix: these two buttons were 176 wide, so "Nobody is left at this outpost." and
            // "Request Crew from Home Base" shrank to about 13 px and 12 px. The left buttons have spare width, so
            // these two are wider and their labels wrap onto two lines at the same 18 px as the other bottom buttons.
            goButton.GetComponent<RectTransform>().sizeDelta = new Vector2(300f, 50f);
            goButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(-400f, -320f);
            supplyButton.GetComponent<RectTransform>().sizeDelta = new Vector2(300f, 50f);
            supplyButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(-92f, -320f);
            recallButton = MakeButton(box.transform, "Recall Colonist Button", "Recall 1 colonist home", new Vector2(0.5f, 0.5f), new Vector2(182f, -320f),
                new Vector2(232f, 50f), new Color(0.45f, 0.32f, 0.18f, 1f), Recall, 18f, out recallLabel);
            requestCrewButton = MakeButton(box.transform, "Request Crew Button", "Request Crew", new Vector2(0.5f, 0.5f), new Vector2(422f, -320f),
                new Vector2(232f, 50f), new Color(0.42f, 0.3f, 0.12f, 1f), ToggleCrewPanel, 18f, out requestCrewLabel);
            requestCrewButton.gameObject.SetActive(false);
            BuildCrewPanel(box.transform);
            // Between action row (bottom ~-345) and the note band (top -387); avoids detail text and recall/supply row.
            reconButton = MakeButton(box.transform, "Rover Recon Button", "Rover recon", new Vector2(0.5f, 0.5f), new Vector2(0f, -366f),
                new Vector2(400f, 36f), new Color(0.22f, 0.4f, 0.55f, 1f), RoverRecon, 17f, out reconLabel);
            railButton = MakeButton(box.transform, "Mars Rail Button", "Build Mars Rail", new Vector2(0.5f, 0.5f), new Vector2(0f, -366f),
                new Vector2(460f, 36f), new Color(0.14f, 0.36f, 0.52f, 1f), BuildRailLink, 16f, out railLabel);
            railButton.gameObject.SetActive(false);
            autoButton = MakeButton(box.transform, "Camp Auto Mode Button", "AUTO Mode: OFF", new Vector2(0.5f, 0.5f), new Vector2(-415f, -366f),
                new Vector2(240f, 36f), new Color(0.16f, 0.28f, 0.44f, 1f), ToggleSelectedAuto, 15f, out autoLabel);
            autoLabel.enableAutoSizing = true; autoLabel.fontSizeMin = 10f; autoLabel.fontSizeMax = 15f;
            doThisButton = MakeButton(box.transform, "Global Do This Button", "DO THIS >", new Vector2(0.5f, 0.5f), new Vector2(415f, -366f),
                new Vector2(260f, 36f), new Color(0.85f, 0.58f, 0.16f, 1f), JumpToGlobalDoThis, 15f, out doThisLabel);
            doThisLabel.enableAutoSizing = true; doThisLabel.fontSizeMin = 10f; doThisLabel.fontSizeMax = 15f;
            // 2026-12-18: action-button labels stay on one line inside the button (never spill over the text above/below).
            foreach (var bl in new[] { foundLabel, goLabel, supplyLabel, recallLabel, requestCrewLabel, reconLabel, railLabel })
            {
                bl.textWrappingMode = TextWrappingModes.NoWrap;
                bl.overflowMode = TextOverflowModes.Ellipsis;
                bl.enableAutoSizing = true;
                bl.fontSizeMin = 11f;
                bl.fontSizeMax = 18f;
            }
            foreach (var bl in new[] { recallLabel, requestCrewLabel })
            {
                bl.textWrappingMode = TextWrappingModes.Normal;
                bl.overflowMode = TextOverflowModes.Overflow;
                bl.enableAutoSizing = false;
                bl.fontSize = 18f;
            }

            vehicleButton = MakeButton(box.transform, "Build Vehicle Button", "Build rover", new Vector2(0.5f, 0.5f), new Vector2(-272f, 395f),
                new Vector2(190f, 44f), new Color(0.42f, 0.3f, 0.12f, 1f), BuildVehicle, 15f, out vehicleLabel);
            vehicleLabel.enableAutoSizing = true;
            vehicleLabel.fontSizeMin = 9f;
            vehicleLabel.fontSizeMax = 15f;
            vehicleButton.gameObject.SetActive(false);
            MakeButton(box.transform, "Chronicle Button", "Chronicle", new Vector2(0.5f, 0.5f), new Vector2(290f, 395f),
                new Vector2(170f, 44f), new Color(0.22f, 0.3f, 0.46f, 1f), ToggleChronicle, 18f, out chronicleToggleLabel);
            closeMapBtn = MakeButton(box.transform, "Back To Camp Button", "Close map", new Vector2(0.5f, 0.5f), new Vector2(480f, 395f),
                new Vector2(180f, 44f), new Color(0.3f, 0.3f, 0.34f, 1f), Close, 18f, out _);
            BuildNextStepStrip(box.transform);

            // Long notes ("Not enough Materials: ... Get Materials from ...") wrap to 3-4 lines; give them the band
            // between the action buttons (bottom -345) and the box bottom (-430), top-aligned and kept inside it.
            noteText = Label(box.transform, "Note", "", 16f, FontStyles.Italic, new Vector2(0f, -408f), new Vector2(1130f, 46f), TextAlignmentOptions.Top);
            noteText.enableAutoSizing = true; noteText.fontSizeMin = 11f; noteText.fontSizeMax = 18f;
            noteText.overflowMode = TextOverflowModes.Truncate;
            noteText.color = new Color(1f, 0.92f, 0.55f, 1f);

            // Clarity pass (t690u): "How to win" toggles a panel over the map with the six win meters.
            MakeButton(box.transform, "How To Win Button", "How to win", new Vector2(0.5f, 0.5f), new Vector2(-480f, 395f),
                new Vector2(200f, 44f), new Color(0.18f, 0.42f, 0.3f, 1f), ToggleWin, 18f, out winToggleLabel);
            winPanel = new GameObject("How To Win", typeof(RectTransform), typeof(Image));
            winPanel.transform.SetParent(box.transform, false);
            var wrt = winPanel.GetComponent<RectTransform>();
            wrt.anchorMin = wrt.anchorMax = wrt.pivot = new Vector2(0.5f, 0.5f);
            wrt.sizeDelta = new Vector2(1180f, 800f);
            wrt.anchoredPosition = new Vector2(0f, -58f);
            winPanel.GetComponent<Image>().color = new Color(0.04f, 0.06f, 0.09f, 1f);
            Label(winPanel.transform, "Win Title", "HOW TO WIN: A LIVING PLANET", 30f, FontStyles.Bold, new Vector2(0f, 365f), new Vector2(1100f, 40f), TextAlignmentOptions.Center);
            winHeader = Label(winPanel.transform, "Win Header", "", 17f, FontStyles.Normal, new Vector2(0f, 312f), new Vector2(1110f, 56f), TextAlignmentOptions.Center);
            winHeader.color = new Color(0.8f, 0.95f, 1f, 1f);
            const int winRowCount = 8;
            for (int i = 0; i < winRowCount; i++)
            {
                float y = 248f - i * 74f;
                var rowGo = new GameObject("Win Row " + i, typeof(RectTransform), typeof(Image));
                rowGo.transform.SetParent(winPanel.transform, false);
                var rrt = rowGo.GetComponent<RectTransform>();
                rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(0.5f, 0.5f);
                rrt.sizeDelta = new Vector2(1150f, 68f);
                rrt.anchoredPosition = new Vector2(0f, y);
                var rowImg = rowGo.GetComponent<Image>();
                rowImg.raycastTarget = false;
                var nm = Label(rowGo.transform, "Name", "", 19f, FontStyles.Bold, new Vector2(-440f, 16f), new Vector2(240f, 28f), TextAlignmentOptions.Left);
                var now = Label(rowGo.transform, "Now", "", 15f, FontStyles.Normal, new Vector2(-300f, -16f), new Vector2(520f, 24f), TextAlignmentOptions.Left);
                now.color = new Color(0.85f, 0.92f, 1f, 1f);
                var barBg = new GameObject("Bar", typeof(RectTransform), typeof(Image));
                barBg.transform.SetParent(rowGo.transform, false);
                var brt2 = barBg.GetComponent<RectTransform>();
                brt2.anchorMin = brt2.anchorMax = brt2.pivot = new Vector2(0.5f, 0.5f);
                brt2.sizeDelta = new Vector2(WinBarWidth, 18f);
                brt2.anchoredPosition = new Vector2(-300f + 0f, 24f - 0f);
                brt2.anchoredPosition = new Vector2(-170f, 16f);
                barBg.GetComponent<Image>().color = new Color(0.02f, 0.03f, 0.05f, 1f);
                barBg.GetComponent<Image>().raycastTarget = false;
                var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
                fillGo.transform.SetParent(barBg.transform, false);
                var frt2 = fillGo.GetComponent<RectTransform>();
                frt2.anchorMin = new Vector2(0f, 0f); frt2.anchorMax = new Vector2(0f, 1f); frt2.pivot = new Vector2(0f, 0.5f);
                frt2.sizeDelta = new Vector2(2f, 0f);
                frt2.anchoredPosition = Vector2.zero;
                var fill = fillGo.GetComponent<Image>();
                fill.raycastTarget = false;
                var push = Label(rowGo.transform, "Pushers", "", 13f, FontStyles.Normal, new Vector2(300f, 0f), new Vector2(530f, 64f), TextAlignmentOptions.Left);
                push.enableAutoSizing = true; push.fontSizeMin = 9f; push.fontSizeMax = 14f;
                push.color = new Color(0.82f, 0.9f, 0.82f, 1f);
                winRows.Add((nm, fill, now, push, rowImg));
            }
            Label(winPanel.transform, "Win Footer", "Projects are cards in your hand and in the Projects box on the right. Each card is tagged with what it does (+heat, +air, +water, +O2, +plants).", 16f,
                FontStyles.Italic, new Vector2(0f, -362f), new Vector2(1100f, 40f), TextAlignmentOptions.Center).color = new Color(1f, 0.92f, 0.55f, 1f);
            winPanel.SetActive(false);

            // HGW-344: Martian Chronicle overlay panel showing dynamic Colony Legacy Title, storyline branches & dated history.
            chroniclePanel = new GameObject("Martian Chronicle", typeof(RectTransform), typeof(Image));
            chroniclePanel.transform.SetParent(box.transform, false);
            var crt = chroniclePanel.GetComponent<RectTransform>();
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(1180f, 800f);
            crt.anchoredPosition = new Vector2(0f, -58f);
            chroniclePanel.GetComponent<Image>().color = new Color(0.04f, 0.06f, 0.09f, 1f);
            Label(chroniclePanel.transform, "Chronicle Title", "MARTIAN CHRONICLE & COLONY LEGACY", 30f, FontStyles.Bold, new Vector2(0f, 365f), new Vector2(1100f, 40f), TextAlignmentOptions.Center);
            chronicleBody = Label(chroniclePanel.transform, "Chronicle Body", "", 17f, FontStyles.Normal, new Vector2(0f, -25f), new Vector2(1110f, 690f), TextAlignmentOptions.TopLeft);
            chronicleBody.color = new Color(0.9f, 0.94f, 0.98f, 1f);
            chronicleBody.enableAutoSizing = true;
            chronicleBody.fontSizeMin = 12f;
            chronicleBody.fontSizeMax = 17f;
            chronicleBody.overflowMode = TextOverflowModes.Truncate;
            chroniclePanel.SetActive(false);
            if (!WantsLegacy()) ApplyCleanGlobe(box);

            panel.SetActive(false);
        }


        // ---- Brian t744u-t745u: visual next-step strip (UI only; no rule, cost or research changes) ----

        void BuildNextStepStrip(Transform box)
        {
            stepStrip = new GameObject("Next Step Strip", typeof(RectTransform), typeof(Image));
            stepStrip.transform.SetParent(box, false);
            var rt = stepStrip.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(1140f, 58f);
            rt.anchoredPosition = new Vector2(0f, 302f);
            stepStrip.GetComponent<Image>().color = new Color(0.08f, 0.12f, 0.18f, 1f);
            stepStrip.GetComponent<Image>().raycastTarget = false;

            const float chipW = 140f, gap = 4f;
            float x0 = -566f + chipW / 2f;
            for (int i = 0; i < 5; i++)
            {
                var go = new GameObject("Step " + (i + 1), typeof(RectTransform), typeof(Image));
                go.transform.SetParent(stepStrip.transform, false);
                var crt = go.GetComponent<RectTransform>();
                crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0.5f);
                crt.sizeDelta = new Vector2(chipW, 50f);
                crt.anchoredPosition = new Vector2(x0 + i * (chipW + gap), 0f);
                var img = go.GetComponent<Image>();
                img.raycastTarget = false;
                var lab = Label(go.transform, "Text", "", 14f, FontStyles.Bold, Vector2.zero, new Vector2(chipW - 8f, 46f), TextAlignmentOptions.Center);
                lab.enableAutoSizing = true; lab.fontSizeMin = 9f; lab.fontSizeMax = 14f;
                stepChips.Add((img, lab));
                if (i < 4)
                {
                    stepArrows.Add(Label(stepStrip.transform, "Arrow " + i, ">", 18f, FontStyles.Bold, new Vector2(x0 + i * (chipW + gap) + chipW / 2f + gap / 2f, 0f),
                        new Vector2(gap + 4f, 30f), TextAlignmentOptions.Center));
                    stepArrows[stepArrows.Count - 1].color = new Color(0.6f, 0.7f, 0.85f, 1f);
                }
            }

            stepActionButton = MakeButton(stepStrip.transform, "Next Step Action Button", "", new Vector2(0.5f, 0.5f), new Vector2(370f, 0f),
                new Vector2(392f, 50f), new Color(0.2f, 0.45f, 0.75f, 1f), OnStepAction, 18f, out stepActionLabel);
            stepActionBg = stepActionButton.GetComponent<Image>();
            stepActionLabel.fontStyle = FontStyles.Bold;
            stepActionLabel.enableAutoSizing = true; stepActionLabel.fontSizeMin = 11f; stepActionLabel.fontSizeMax = 19f;
            var cb = stepActionButton.colors;
            cb.disabledColor = Color.white; // keep the Rover Ready banner and short-stock label readable
            stepActionButton.colors = cb;
        }

        void OnStepAction()
        {
            var c = Colony;
            if (c == null) return;
            if (stepAction == 1) { Close(); return; }
            if (stepAction == 2)
            {
                Close();
                GameDevTV.RTS.UI.MainGameResearchPickerUI.Instance?.Open();
                return;
            }
            if (stepAction == 3 && stepBuildVehicle != MainGameVehicle.None)
            {
                c.TryBuildVehicle(stepBuildVehicle, new List<string>());
                noteText.text = MainGameUiText.SanitizeForTmp(c.LastPlanetNote);
                MainGameHUD.Instance?.Refresh(c);
                Refresh();
            }
        }

        static string Title(string vehicleName) => vehicleName.Length == 0 ? vehicleName : char.ToUpperInvariant(vehicleName[0]) + vehicleName.Substring(1);

        void SetChip(int i, bool done, bool current, string text)
        {
            if (i >= stepChips.Count) return;
            var (bg, lab) = stepChips[i];
            bg.color = done ? new Color(0.12f, 0.36f, 0.2f, 1f) : current ? new Color(0.62f, 0.45f, 0.1f, 1f) : new Color(0.14f, 0.17f, 0.22f, 1f);
            lab.color = done || current ? Color.white : new Color(0.62f, 0.66f, 0.72f, 1f);
            lab.text = MainGameUiText.SanitizeForTmp((done ? "<color=#8CFFA0>[OK]</color> " : current ? "<color=#FFE08A>></color> " : "") + text);
        }

        void SetAction(int action, string text, Color col, bool interactable)
        {
            stepAction = action;
            stepActionButton.gameObject.SetActive(true);
            stepActionButton.interactable = interactable && action != 0;
            stepActionBg.color = col;
            stepActionLabel.text = MainGameUiText.SanitizeForTmp(text);
        }

        static readonly Color ActionBlue = new Color(0.16f, 0.42f, 0.78f, 1f);
        static readonly Color ActionGreen = new Color(0.14f, 0.55f, 0.3f, 1f);
        static readonly Color ActionAmber = new Color(0.5f, 0.36f, 0.1f, 1f);
        static readonly Color ActionReady = new Color(0.1f, 0.34f, 0.26f, 1f);
        static readonly Color ActionGrey = new Color(0.28f, 0.3f, 0.35f, 1f);

        string FuelChip(MainGameColony c, int index, bool supply)
        {
            c.TripFuel(index, supply, out int ch4, out int o2);
            int haveCh4 = c.GetStock(MainGameResourceId.Methane), haveO2 = c.GetStock(MainGameResourceId.Oxidizer);
            string a = haveCh4 >= ch4 ? "#8CFFA0" : "#FF9A7A";
            string b = haveO2 >= o2 ? "#8CFFA0" : "#FF9A7A";
            return $"<color={a}>{ch4} CH4</color> + <color={b}>{o2} O2</color>";
        }

        /// <summary>Which sector the fuel chip should describe: the selected one if it is a trip target, else any neighbor.</summary>
        int FuelSector(MainGameColony c, MainGameVehicle forVehicle)
        {
            if (selected >= 0 && selected < c.PlanetSectors.Count && selected != c.ActiveCampIndex && MainGameColony.VehicleFor(selected) == forVehicle)
                return selected;
            for (int i = 0; i < c.PlanetSectors.Count; i++)
                if (i != c.ActiveCampIndex && MainGameColony.VehicleFor(i) == forVehicle) return i;
            return -1;
        }

        void RefreshNextStep(MainGameColony c)
        {
            if (stepStrip == null || c == null) return;
            var research = c.Research;
            stepBuildVehicle = MainGameVehicle.None;

            // Brian 2026-12-30: selecting a polar sector while the colony has a Pressurized Rover and no Hopper
            // used to replace the rover banner with the Hopper build checklist, so there was no option to send the rover.
            // Keep the rover option; the Hopper stays the faster upgrade once researched and built.

            if (c.HasRover)
            {
                // Rover ready: collapse the checklist into one clean banner with fuel chips.
                for (int i = 0; i < stepChips.Count; i++) stepChips[i].bg.gameObject.SetActive(false);
                foreach (var a in stepArrows) a.gameObject.SetActive(false);
                int fs = FuelSector(c, MainGameVehicle.PressurizedRover);
                string fuel = fs >= 0 ? "   Fuel per trip: " + FuelChip(c, fs, false) : "";
                var rt = stepActionButton.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(1128f, 50f);
                rt.anchoredPosition = Vector2.zero;
                if (!c.HasHopper && research != null && research.IsUnlocked(MainGameResearchId.Hopper))
                {
                    // HGW-420: keep Hopper buildable via roverBtn / stepActionButton once researched,
                    // while still letting the player send the Pressurized Rover to any sector (including polar caps).
                    SetBuildAction(c, MainGameVehicle.Hopper);
                    return;
                }
                stepAction = 0;
                stepActionButton.gameObject.SetActive(true);
                stepActionButton.interactable = false;
                stepActionBg.color = ActionReady;
                string hop = c.HasHopper ? "   Hopper ready (polar caps)"
                    : "   Polar caps: send the Pressurized Rover (slower), or research Hopper for fast hops";
                string flat = c.HasFlatbed ? "   Flatbed ready (0-fuel supply)" : "";
                stepActionLabel.text = MainGameUiText.SanitizeForTmp($"<color=#8CFFA0>[OK]</color> <b>ROVER READY</b>  -  Click a neighboring sector, then Found camp here{fuel}{flat}{hop}");
                return;
            }

            for (int i = 0; i < stepChips.Count; i++) stepChips[i].bg.gameObject.SetActive(true);
            foreach (var a in stepArrows) a.gameObject.SetActive(true);
            var art = stepActionButton.GetComponent<RectTransform>();
            art.sizeDelta = new Vector2(392f, 50f);
            art.anchoredPosition = new Vector2(370f, 0f);

            bool lab = c.ScienceLabCount > 0;
            bool sab = research != null && research.IsUnlocked(MainGameResearchId.SabatierFuel);
            bool rov = research != null && research.IsUnlocked(MainGameResearchId.PressurizedRover);
            MainGameColony.VehicleCost(MainGameVehicle.PressurizedRover, out int iron, out int mats);
            // step: 0 lab, 1 sabatier, 2 rover research, 3 build
            int cur = !lab && !sab && !rov ? 0 : !sab && !rov ? 1 : !rov ? 2 : 3;
            string sabTxt = research != null && research.Active == MainGameResearchId.SabatierFuel ? $"2. Sabatier Fuel\n<size=80%>researching, {research.WeeksRemaining} pts left</size>" : "2. Research\nSabatier Fuel";
            string rovTxt = research != null && research.Active == MainGameResearchId.PressurizedRover ? $"3. Pressurized Rover\n<size=80%>researching, {research.WeeksRemaining} pts left</size>" : "3. Research\nPressurized Rover";
            SetChip(0, cur > 0, cur == 0, "1. Science Lab");
            SetChip(1, cur > 1, cur == 1, sabTxt);
            SetChip(2, cur > 2, cur == 2, rovTxt);
            SetChip(3, false, cur == 3, $"4. Build Rover\n<size=80%>{iron} Iron + {mats} Mats</size>");
            SetChip(4, false, false, "5. Pick a sector\n& launch");

            if (cur == 0)
            {
                // HGW-407: one consistent Age I next step. The Objective Box asks for the Waste Recycler before the
                // Science Lab, so the Planet Map says the same thing instead of "Build a Science Lab first".
                if (!c.IsBuiltOrBuilding(MainGameBuildingId.WasteRecycler))
                    SetAction(1, "Build a Waste Recycler first\n<size=80%>Back to Base</size>", ActionGrey, true);
                else if (c.IsUnderConstruction(MainGameBuildingId.ScienceLab))
                    SetAction(1, "Science Lab is being built\n<size=80%>Back to Base</size>", ActionGrey, true);
                else
                    SetAction(1, "Build a Science Lab first\n<size=80%>Back to Base</size>", ActionGrey, true);
            }
            else if ((cur == 1 || cur == 2) && MainGameGuidance.AgeOneResearchStep(c) != MainGameResearchId.None)
            {
                // HGW-407 pass 3: follow the Objective Box's current Age I research step.
                var step = MainGameGuidance.AgeOneResearchStep(c);
                string stepName = MainGameResearch.DisplayName(step);
                SetAction(2, research != null && research.Active == step
                    ? $"Open Research: {stepName}\n<size=80%>in progress</size>"
                    : $"Open Research > {stepName}", ActionBlue, true);
            }
            else if (cur == 1)
                SetAction(2, research != null && research.Active == MainGameResearchId.SabatierFuel ? "Open Research: Sabatier Fuel\n<size=80%>in progress</size>" : "Open Research > Sabatier Fuel", ActionBlue, true);
            else if (cur == 2)
                SetAction(2, research != null && research.Active == MainGameResearchId.PressurizedRover ? "Open Research: Pressurized Rover\n<size=80%>in progress</size>" : "Open Research > Pressurized Rover", ActionBlue, true);
            else
                SetBuildAction(c, MainGameVehicle.PressurizedRover);
        }

        void RefreshHopperStep(MainGameColony c)
        {
            var research = c.Research;
            for (int i = 0; i < stepChips.Count; i++) stepChips[i].bg.gameObject.SetActive(true);
            foreach (var a in stepArrows) a.gameObject.SetActive(true);
            var art = stepActionButton.GetComponent<RectTransform>();
            art.sizeDelta = new Vector2(392f, 50f);
            art.anchoredPosition = new Vector2(370f, 0f);
            bool hop = research != null && research.IsUnlocked(MainGameResearchId.Hopper);
            MainGameColony.VehicleCost(MainGameVehicle.Hopper, out int iron, out int mats);
            SetChip(0, true, false, "1. Science Lab");
            SetChip(1, true, false, "2. Rover ready");
            SetChip(2, hop, !hop, research != null && research.Active == MainGameResearchId.Hopper ? $"3. Hopper\n<size=80%>researching, {research.WeeksRemaining} pts left</size>" : "3. Research\nHopper");
            SetChip(3, false, hop, $"4. Build Hopper\n<size=80%>{iron} Iron + {mats} Mats</size>");
            SetChip(4, false, false, "5. Launch to\nthe polar cap");
            if (!hop) SetAction(2, "Open Research > Hopper", ActionBlue, true);
            else SetBuildAction(c, MainGameVehicle.Hopper);
        }

        void SetBuildAction(MainGameColony c, MainGameVehicle v)
        {
            MainGameColony.VehicleCost(v, out int iron, out int mats);
            int haveIron = c.GetStock(MainGameResourceId.Iron), haveMats = c.GetStock(MainGameResourceId.Minerals);
            bool ok = c.WhyCannotBuildVehicle(v).Length == 0;
            stepBuildVehicle = v;
            string name = Title(MainGameColony.VehicleName(v));
            if (ok) SetAction(3, $"BUILD {name.ToUpperInvariant()}\n<size=80%>{iron} Iron + {mats} Mats</size>", ActionGreen, true);
            else
            {
                string a = haveIron >= iron ? "#8CFFA0" : "#FF9A7A";
                string b = haveMats >= mats ? "#8CFFA0" : "#FF9A7A";
                // HGW-404 (Brian t2059u): stay clickable when Iron/Materials are short so the click shows why instead of doing nothing.
                SetAction(3, $"Build {name}\n<size=80%>Iron <color={a}>{haveIron}/{iron}</color>  -  Mats <color={b}>{haveMats}/{mats}</color></size>", ActionAmber, true);
            }
        }

        static Image Band(Transform parent, float y, Color col)
        {
            var go = new GameObject("Band", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0.5f); rt.anchorMax = new Vector2(1f, 0.5f);
            rt.sizeDelta = new Vector2(0f, 40f);
            rt.anchoredPosition = new Vector2(0f, y);
            var img = go.GetComponent<Image>();
            img.color = col;
            img.raycastTarget = false;
            return img;
        }

        static TextMeshProUGUI Label(Transform parent, string name, string text, float size, FontStyles style, Vector2 pos, Vector2 sz, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = sz;
            rt.anchoredPosition = pos;
            var t = go.AddComponent<TextMeshProUGUI>();
            t.text = MainGameUiText.SanitizeForTmp(text);
            t.fontSize = size;
            t.fontStyle = style;
            t.alignment = align;
            t.color = Color.white;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.raycastTarget = false;
            return t;
        }

        static Button MakeButton(Transform parent, string name, string text, Vector2 anchor, Vector2 pos, Vector2 size, Color col,
            UnityEngine.Events.UnityAction onClick, float fontSize, out TextMeshProUGUI label)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            go.GetComponent<Image>().color = col;
            var b = go.GetComponent<Button>();
            if (onClick != null) b.onClick.AddListener(onClick);
            label = Label(go.transform, "Text", text, fontSize, FontStyles.Normal, Vector2.zero, size - new Vector2(12f, 6f), TextAlignmentOptions.Center);
            var lrt = label.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = new Vector2(6f, 3f); lrt.offsetMax = new Vector2(-6f, -3f);
            return b;
        }
    
        // ── HGW-388 guide spotlight targets (read-only) ──
        public RectTransform GuideOpenButton => openButton != null && openButton.activeInHierarchy ? (RectTransform)openButton.transform
            : clean && !IsShowing && MainGameHUD.Instance != null ? MainGameHUD.Instance.GuideAdvanceTimeOnGlobeRect : null;
        /// <summary>HGW-401: Close map / Return to Colony button for walkthrough handoff once Materials are ready.</summary>
        public RectTransform GuideCloseButton => closeMapBtn != null && closeMapBtn.gameObject.activeInHierarchy ? (RectTransform)closeMapBtn.transform : null;
        /// <summary>HGW-404 (Brian t2059u): guide callout "Build Pressurized Rover" runs the same build (or shows why it cannot) as the step button.</summary>
        public void GuidePressBuildRover()
        {
            if (stepAction == 3 && stepBuildVehicle != MainGameVehicle.None) OnStepAction();
        }

        public RectTransform GuideBuildRoverButton => clean ? (roverBtn != null && roverBtn.gameObject.activeInHierarchy && stepBuildVehicle == MainGameVehicle.PressurizedRover ? (RectTransform)roverBtn.transform : null) :
            stepActionButton != null && stepAction == 3 && stepBuildVehicle == MainGameVehicle.PressurizedRover
            && stepActionButton.gameObject.activeInHierarchy ? (RectTransform)stepActionButton.transform : null;
        public RectTransform GuideBuildHopperButton => clean ? (roverBtn != null && roverBtn.gameObject.activeInHierarchy && stepBuildVehicle == MainGameVehicle.Hopper ? (RectTransform)roverBtn.transform : null) :
            stepActionButton != null && stepAction == 3 && stepBuildVehicle == MainGameVehicle.Hopper
            && stepActionButton.gameObject.activeInHierarchy ? (RectTransform)stepActionButton.transform : null;
        public RectTransform GuideFoundButton => foundButton != null && foundButton.gameObject.activeInHierarchy ? (RectTransform)foundButton.transform
            : clean && IsShowing && foundButton != null && foundButton.gameObject.activeSelf ? GuideSectorTarget(selected) : null;
        public int GuideSelected => selected;

        /// <summary>HGW-409: opens PROJECTS scrolled to one project.</summary>
        public void GuideOpenProject(MainGamePlanetProject p)
        {
            if (clean && drawer != 1) ToggleDrawer(1);
            Refresh();
            int i = (int)p;
            if (projectsContent == null || i < 0 || i >= projectButtons.Count) return;
            var rt = (RectTransform)projectButtons[i].button.transform;
            var vp = projectsContent.parent as RectTransform;
            float max = Mathf.Max(0f, projectsContent.rect.height - (vp != null ? vp.rect.height : ProjectsViewportH));
            projectsContent.anchoredPosition = new Vector2(projectsContent.anchoredPosition.x, Mathf.Clamp(-rt.anchoredPosition.y, 0f, max));
        }

        public bool IsProjectsDrawerOpen => !clean || drawer == 1;

        public RectTransform GuideProjectTarget(MainGamePlanetProject p)
        {
            if (!IsShowing) return null;
            if (clean && drawer != 1) return projectsTab != null && projectsTab.gameObject.activeInHierarchy ? (RectTransform)projectsTab.transform : null;
            int i = (int)p;
            if (i < 0 || i >= projectButtons.Count) return null;
            var b = projectButtons[i].button;
            if (b == null || !b.gameObject.activeInHierarchy) return null;
            if (projectsContent != null)
            {
                var rt = (RectTransform)b.transform;
                var vp = projectsContent.parent as RectTransform;
                float vh = vp != null ? vp.rect.height : ProjectsViewportH;
                float top = -rt.anchoredPosition.y - rt.rect.height * 0.5f;
                float bot = -rt.anchoredPosition.y + rt.rect.height * 0.5f;
                float cur = projectsContent.anchoredPosition.y;
                if (top < cur + 8f || bot > cur + vh - 8f)
                {
                    float max = Mathf.Max(0f, projectsContent.rect.height - vh);
                    projectsContent.anchoredPosition = new Vector2(projectsContent.anchoredPosition.x, Mathf.Clamp(top - 16f, 0f, max));
                }
            }
            return (RectTransform)b.transform;
        }
        /// <summary>HGW-400: Geoscape SCAN ANOMALY / ADVANCE TIME button on the 3D globe bar.</summary>
        public RectTransform GuideGeoscapeActionButton =>
            geoscapeScanBtn != null && geoscapeScanBtn.gameObject.activeInHierarchy
                ? (RectTransform)geoscapeScanBtn.transform
                : null;
        public string GuideGeoscapeActionLabel => geoscapeScanBtnLabel != null ? geoscapeScanBtnLabel.text : "";
        void BuildGeoscapeOverlays(RectTransform viewport)
        {
            // 1. Top-center Geoscape Time & Scan Control Bar inside the 3D globe viewport
            geoscapeBar = new GameObject("Geoscape Time Bar", typeof(RectTransform), typeof(Image));
            geoscapeBar.transform.SetParent(viewport, false);
            var gbrt = geoscapeBar.GetComponent<RectTransform>();
            gbrt.anchorMin = new Vector2(0.5f, 1f); gbrt.anchorMax = new Vector2(0.5f, 1f);
            gbrt.pivot = new Vector2(0.5f, 1f);
            gbrt.anchoredPosition = new Vector2(0f, -8f);
            gbrt.sizeDelta = new Vector2(656f, 44f);
            geoscapeBar.GetComponent<Image>().color = new Color(0.05f, 0.09f, 0.16f, 0.94f);
            var gbOut = geoscapeBar.AddComponent<Outline>();
            gbOut.effectColor = new Color(0.28f, 0.72f, 0.98f, 0.80f);
            gbOut.effectDistance = new Vector2(1.5f, -1.5f);

            geoscapeScanBtn = MakeButton(geoscapeBar.transform, "Geoscape Scan Toggle Button", "SCAN ANOMALY",
                new Vector2(0.5f, 0.5f), new Vector2(-212f, 0f), new Vector2(204f, 34f),
                new Color(0.14f, 0.46f, 0.68f, 1f), ToggleGeoscapeScan, 14f, out geoscapeScanBtnLabel);
            geoscapeScanBtnImg = geoscapeScanBtn.GetComponent<Image>();

            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var sb = MakeButton(geoscapeBar.transform, "Geoscape Speed " + GeoscapeSpeedLabels[i], GeoscapeSpeedLabels[i],
                    new Vector2(0.5f, 0.5f), new Vector2(-78f + i * 50f, 0f), new Vector2(44f, 32f),
                    new Color(0.10f, 0.18f, 0.30f, 1f), () => PressGeoscapeSpeed(idx), 13f, out _);
                geoscapeSpeedBtns[i] = sb;
                geoscapeSpeedImgs[i] = sb.GetComponent<Image>();
            }

            geoscapeClockText = Label(geoscapeBar.transform, "Geoscape Clock", "Year 2203 · PAUSED",
                14f, FontStyles.Bold, new Vector2(186f, 0f), new Vector2(252f, 32f), TextAlignmentOptions.MidlineRight);
            geoscapeClockText.color = new Color(0.84f, 0.94f, 1f, 1f);
            geoscapeClockText.textWrappingMode = TextWrappingModes.NoWrap;
            geoscapeClockText.enableAutoSizing = true;
            geoscapeClockText.fontSizeMin = 10f;
            geoscapeClockText.fontSizeMax = 14f;

            // 2. Bottom-left Selected "?" Anomaly / "!" Timed Opportunity / Discovered Deposit Tactical Card
            anomalyCard = new GameObject("Geoscape Anomaly Card", typeof(RectTransform), typeof(Image));
            anomalyCard.transform.SetParent(viewport, false);
            var acrt = anomalyCard.GetComponent<RectTransform>();
            acrt.anchorMin = new Vector2(0f, 0f); acrt.anchorMax = new Vector2(0f, 0f);
            acrt.pivot = new Vector2(0f, 0f);
            acrt.anchoredPosition = new Vector2(12f, 44f);
            acrt.sizeDelta = new Vector2(316f, 156f);
            anomalyCard.GetComponent<Image>().color = new Color(0.05f, 0.08f, 0.15f, 0.95f);
            var acOut = anomalyCard.AddComponent<Outline>();
            acOut.effectColor = new Color(1f, 0.80f, 0.24f, 0.90f);
            acOut.effectDistance = new Vector2(1.5f, -1.5f);

            anomalyHeaderText = Label(anomalyCard.transform, "Header", "? RESOURCE ANOMALY", 11.5f, FontStyles.Bold,
                new Vector2(0f, 62f), new Vector2(296f, 18f), TextAlignmentOptions.MidlineLeft);
            anomalyHeaderText.color = new Color(1f, 0.86f, 0.34f, 1f);

            anomalyTitleText = Label(anomalyCard.transform, "Title", "", 15.5f, FontStyles.Bold,
                new Vector2(0f, 40f), new Vector2(296f, 22f), TextAlignmentOptions.MidlineLeft);
            anomalyTitleText.color = Color.white;
            anomalyTitleText.enableAutoSizing = true; anomalyTitleText.fontSizeMin = 11f; anomalyTitleText.fontSizeMax = 15.5f;

            anomalyDetailText = Label(anomalyCard.transform, "Detail", "", 12.5f, FontStyles.Normal,
                new Vector2(0f, 12f), new Vector2(296f, 34f), TextAlignmentOptions.TopLeft);
            anomalyDetailText.color = new Color(0.80f, 0.90f, 0.98f, 1f);
            anomalyDetailText.enableAutoSizing = true; anomalyDetailText.fontSizeMin = 10f; anomalyDetailText.fontSizeMax = 12.5f;

            var barBg = new GameObject("ProgressBg", typeof(RectTransform), typeof(Image));
            barBg.transform.SetParent(anomalyCard.transform, false);
            var pbrt = barBg.GetComponent<RectTransform>();
            pbrt.anchorMin = pbrt.anchorMax = pbrt.pivot = new Vector2(0.5f, 0.5f);
            pbrt.anchoredPosition = new Vector2(0f, -18f);
            pbrt.sizeDelta = new Vector2(296f, 16f);
            barBg.GetComponent<Image>().color = new Color(0.10f, 0.14f, 0.22f, 1f);

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(barBg.transform, false);
            anomalyProgressFillRt = fillGo.GetComponent<RectTransform>();
            anomalyProgressFillRt.anchorMin = new Vector2(0f, 0f);
            anomalyProgressFillRt.anchorMax = new Vector2(0f, 1f);
            anomalyProgressFillRt.offsetMin = Vector2.zero;
            anomalyProgressFillRt.offsetMax = Vector2.zero;
            anomalyProgressFill = fillGo.GetComponent<Image>();
            anomalyProgressFill.color = new Color(0.26f, 0.90f, 0.66f, 1f);

            anomalyProgressText = Label(barBg.transform, "ProgLbl", "0 / 20 days", 11f, FontStyles.Bold,
                Vector2.zero, new Vector2(292f, 16f), TextAlignmentOptions.Center);
            anomalyProgressText.color = Color.white;

            anomalyActionBtn = MakeButton(anomalyCard.transform, "Anomaly Action Button", "SCAN ANOMALY",
                new Vector2(0.5f, 0.5f), new Vector2(0f, -52f), new Vector2(296f, 34f),
                new Color(0.14f, 0.48f, 0.70f, 1f), OnAnomalyCardAction, 14f, out anomalyActionBtnLabel);
            anomalyActionBtnImg = anomalyActionBtn.GetComponent<Image>();
            anomalyCard.SetActive(false);

            // 3. XCOM 2-style Centered Auto-Pause Event Callout Banner
            eventBanner = new GameObject("Geoscape Event Banner", typeof(RectTransform), typeof(Image));
            eventBanner.transform.SetParent(viewport, false);
            var ebrt = eventBanner.GetComponent<RectTransform>();
            ebrt.anchorMin = ebrt.anchorMax = ebrt.pivot = new Vector2(0.5f, 0.5f);
            ebrt.anchoredPosition = new Vector2(0f, 10f);
            ebrt.sizeDelta = new Vector2(520f, 204f);
            eventBanner.GetComponent<Image>().color = new Color(0.04f, 0.08f, 0.15f, 0.98f);
            var ebOut = eventBanner.AddComponent<Outline>();
            ebOut.effectColor = new Color(0.32f, 0.92f, 0.70f, 0.96f);
            ebOut.effectDistance = new Vector2(2f, -2f);

            var hdrGo = new GameObject("EventHeaderBg", typeof(RectTransform), typeof(Image));
            hdrGo.transform.SetParent(eventBanner.transform, false);
            var hrt = hdrGo.GetComponent<RectTransform>();
            hrt.anchorMin = new Vector2(0f, 1f); hrt.anchorMax = new Vector2(1f, 1f);
            hrt.pivot = new Vector2(0.5f, 1f);
            hrt.sizeDelta = new Vector2(0f, 36f);
            eventHeaderBg = hdrGo.GetComponent<Image>();
            eventHeaderBg.color = new Color(0.10f, 0.42f, 0.36f, 1f);

            eventHeaderText = Label(hdrGo.transform, "EventHeader", "SCAN COMPLETE · TIME AUTO-PAUSED",
                14f, FontStyles.Bold, Vector2.zero, new Vector2(500f, 30f), TextAlignmentOptions.Center);
            eventHeaderText.color = Color.white;

            eventTitleText = Label(eventBanner.transform, "EventTitle", "", 20f, FontStyles.Bold,
                new Vector2(0f, 36f), new Vector2(484f, 30f), TextAlignmentOptions.Center);
            eventTitleText.color = new Color(1f, 0.94f, 0.56f, 1f);
            eventTitleText.enableAutoSizing = true; eventTitleText.fontSizeMin = 13f; eventTitleText.fontSizeMax = 20f;

            eventDetailText = Label(eventBanner.transform, "EventDetail", "", 14.5f, FontStyles.Normal,
                new Vector2(0f, -10f), new Vector2(480f, 58f), TextAlignmentOptions.Top);
            eventDetailText.color = new Color(0.88f, 0.94f, 1f, 1f);
            eventDetailText.enableAutoSizing = true; eventDetailText.fontSizeMin = 11f; eventDetailText.fontSizeMax = 14.5f;

            eventPrimaryBtn = MakeButton(eventBanner.transform, "Event Primary Button", "Drop into Sector",
                new Vector2(0.5f, 0.5f), new Vector2(-114f, -68f), new Vector2(226f, 40f),
                new Color(0.16f, 0.52f, 0.32f, 1f), OnEventPrimaryAction, 15f, out eventPrimaryBtnLabel);

            eventResumeBtn = MakeButton(eventBanner.transform, "Event Resume Button", "Resume Scanning",
                new Vector2(0.5f, 0.5f), new Vector2(124f, -68f), new Vector2(214f, 40f),
                new Color(0.14f, 0.34f, 0.54f, 1f), OnEventResumeAction, 15f, out eventResumeBtnLabel);

            eventBanner.SetActive(false);

            // 4. HGW-404: non-blocking toast for routine updates (never pauses Geoscape time, fades after ~5 s).
            geoscapeToast = new GameObject("Geoscape Toast", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            geoscapeToast.transform.SetParent(viewport, false);
            var trt = geoscapeToast.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0.5f, 1f); trt.anchorMax = new Vector2(0.5f, 1f);
            trt.pivot = new Vector2(0.5f, 1f);
            trt.anchoredPosition = new Vector2(0f, -58f);
            trt.sizeDelta = new Vector2(520f, 50f);
            geoscapeToast.GetComponent<Image>().color = new Color(0.04f, 0.08f, 0.15f, 0.92f);
            geoscapeToast.GetComponent<Image>().raycastTarget = false;
            var tOut = geoscapeToast.AddComponent<Outline>();
            tOut.effectColor = new Color(1f, 0.78f, 0.24f, 0.85f);
            tOut.effectDistance = new Vector2(1.5f, -1.5f);
            geoscapeToastGroup = geoscapeToast.GetComponent<CanvasGroup>();
            geoscapeToastGroup.blocksRaycasts = false;
            geoscapeToastGroup.interactable = false;
            geoscapeToastHeader = Label(geoscapeToast.transform, "ToastHeader", "", 11.5f, FontStyles.Bold,
                new Vector2(0f, 13f), new Vector2(500f, 16f), TextAlignmentOptions.Center);
            geoscapeToastHeader.color = new Color(1f, 0.84f, 0.36f, 1f);
            geoscapeToastText = Label(geoscapeToast.transform, "ToastText", "", 14f, FontStyles.Bold,
                new Vector2(0f, -9f), new Vector2(500f, 22f), TextAlignmentOptions.Center);
            geoscapeToastText.color = Color.white;
            geoscapeToastText.enableAutoSizing = true; geoscapeToastText.fontSizeMin = 10f; geoscapeToastText.fontSizeMax = 14f;
            geoscapeToast.SetActive(false);
        }

        public void SelectAnomaly(string id)
        {
            var c = Colony;
            if (c == null) return;
            if (prologueMode)
            {
                if (MainGamePrologueGlobe.Current(c) == MainGamePrologueGlobe.Survey.None) return;
                if (!regionOpen) OpenRegionView();
                var allowed = MainGameRegionScan.PrologueAllowed(c);
                if (allowed.Count > 0) SelectRegionDeposit(allowed[0].Tile);
                else selectedAnomalyId = MainGamePrologueGlobe.PinId;
                RefreshPrologue(c);
                return;
            }
            var a = c.FindGlobeAnomaly(id);
            if (a == null || !a.IsActiveOnGlobe) return;
            if (clean && a.sectorIndex == c.ActiveCampIndex && MainGameRegionScan.ViewTile(c, a) >= 0)
            {
                if (!regionOpen) OpenRegionView();
                selectedAnomalyId = a.id;
                RefreshGeoscapeUi(c);
                RefreshRegionView(c);
                return;
            }
            selectedAnomalyId = a.id;
            sectorCardOpen = false;
            selected = a.sectorIndex;
            if (clean) noteText.text = "";
            if (!clean || marsGlobe == null || !marsGlobe.AnomalyInView(a.id)) marsGlobe?.FocusLatLon(a.latDeg, a.lonDeg);
            Refresh();
            RefreshGeoscapeUi(c);
        }

        public void SetGeoscapeSpeed(int idx)
        {
            geoscapeSpeedIdx = Mathf.Clamp(idx, 0, GeoscapeDaysPerSec.Length - 1);
            if (prologueMode && geoscapeScanning) MainGameTimeLapse.Instance?.StartGlobeRun(PrologueSpeed());
            RefreshGeoscapeUi(Colony);
        }

        public void StartGeoscapeScan()
        {
            var c = Colony;
            if (prologueMode) { StartPrologueTime(); return; }
            if (c == null || !c.TerraformChapterActive || c.ContractCancelled) return;
            activeGeoscapeEvent = default;
            if (eventBanner != null) eventBanner.SetActive(false);
            var selA = c.FindGlobeAnomaly(selectedAnomalyId);
            if (selA != null && !selA.completed && !selA.expired)
            {
                // HGW-424: Open non-combat XCOM-style Crew Select modal before any Globe mission launches.
                if (c.FindActiveDeploymentForMission(selA.id) == null)
                {
                    MainGameCrewDeployUI.OpenForMission(c, selA, transform, () =>
                    {
                        c.BeginMissionAdvanceLeg();
                        geoscapeScanning = true;
                        c.OnPrologueAdvanceTimePressed();
                        RefreshGeoscapeUi(c);
                    });
                    return;
                }
                c.SetActiveGlobeScan(selA.id);
            }
            c.BeginMissionAdvanceLeg();
            geoscapeScanning = true;
            c.OnPrologueAdvanceTimePressed();
            RefreshGeoscapeUi(c);
        }

        public void PauseGeoscapeScan()
        {
            if (prologueMode) { PausePrologueTime(); return; }
            // Stop on this click. Days already credited but not yet simulated stay owed
            // and continue under the frame budget after unpause. They are not simulated
            // on the pause click, and they are not dropped.
            geoscapeScanning = false;
            RefreshGeoscapeUi(Colony);
        }

        public void PauseGeoscapeForCampTroubleCard()
        {
            bool changed = geoscapeScanning;
            geoscapeScanning = false;
            if (activeGeoscapeEvent.Kind == MainGameGeoscapeEventKind.SiteAgeProblem)
            {
                activeGeoscapeEvent = default;
                if (eventBanner != null) eventBanner.SetActive(false);
                changed = true;
            }
            if (changed && IsShowing) RefreshGeoscapeUi(Colony);
        }

        void ToggleGeoscapeScan()
        {
            if (geoscapeScanning) PauseGeoscapeScan();
            else StartGeoscapeScan();
        }

        /// <summary>Top clock pill while the Globe is open: pause a running advance, or resume it in one click.
        /// An auto-pause banner is resumed the same way its Keep Advancing button does, so the pill never ignores the click.</summary>
        public void TogglePauseFromTopPill()
        {
            if (prologueMode)
            {
                if (geoscapeScanning) PausePrologueTime();
                else StartPrologueTime();
                return;
            }
            if (geoscapeScanning) { PauseGeoscapeScan(); return; }
            if (EventBannerVisible)
            {
                OnEventResumeAction();
                return;
            }
            StartGeoscapeScan();
        }

        // ── HGW-425: QRF one-click dispatch ──
        string qrfCardTeamId = "";

        /// <summary>Ready QRF team that can answer this pin right now (null if none).</summary>
        MainGameQrfTeamSave QrfTeamForPin(MainGameColony c, MainGameGlobeAnomalySave a)
        {
            qrfCardTeamId = "";
            if (prologueMode || c == null || a == null || a.completed || a.expired) return null;
            if (c.FindActiveDeploymentForMission(a.id) != null) return null;
            if (geoscapeScanning && c.ActiveGlobeScanId == a.id) return null;
            var team = c.FindNearestReadyQrf(a, out _);
            if (team != null) qrfCardTeamId = team.teamId;
            return team;
        }

        string QrfPinLabel(MainGameColony c, MainGameGlobeAnomalySave a, MainGameQrfTeamSave team)
        {
            var prev = c.ComputeQrfOddsPreview(team, a);
            return $"DISPATCH {team.name.ToUpperInvariant()}  -  {MainGameAgeEventData.Short(prev.TravelDaysOneWay)}  -  {prev.TotalOddsPct}%";
        }

        /// <summary>After a one-click QRF dispatch, run Globe time so the team travels at game speed.</summary>
        public void QrfAfterDispatch(string missionId)
        {
            var c = Colony;
            if (c == null) return;
            if (eventBanner != null) eventBanner.SetActive(false);
            activeGeoscapeEvent = default;
            if (!string.IsNullOrEmpty(missionId)) selectedAnomalyId = missionId;
            c.BeginMissionAdvanceLeg();
            geoscapeScanning = true;
            c.OnPrologueAdvanceTimePressed();
            Refresh();
            RefreshGeoscapeUi(c);
        }

        string QrfAlertMissionId(MainGameColony c)
        {
            if (c == null) return "";
            if (eventBanner != null && eventBanner.activeSelf)
            {
                if (activeGeoscapeEvent.ActionLabel == "View Opportunity" && !string.IsNullOrEmpty(c.OpportunityAlertId))
                    return c.OpportunityAlertId;
                foreach (var a in c.GlobeAnomalies)
                    if (a != null && !a.completed && !a.expired && a.name == activeGeoscapeEvent.Title) return a.id;
                return "";
            }
            if (geoscapeToast != null && geoscapeToast.activeSelf && geoscapeToastText != null)
            {
                foreach (var a in c.GlobeAnomalies)
                    if (a != null && !a.completed && !a.expired && a.name == geoscapeToastText.text) return a.id;
            }
            return "";
        }

        void RefreshQrfUi(MainGameColony c, MainGameGlobeAnomalySave selA)
        {
            if (c == null) return;
            MainGameQrfUI.RefreshHud(c);
            // Globe pin card: the primary action becomes DISPATCH QRF when a Ready team fits.
            var team = QrfTeamForPin(c, selA);
            if (team != null && anomalyCard != null && anomalyCard.activeSelf)
            {
                anomalyActionBtnLabel.text = MainGameUiText.SanitizeForTmp(QrfPinLabel(c, selA, team));
                anomalyActionBtnImg.color = new Color(0.95f, 0.42f, 0.16f, 1f);
            }
            // Globe alert (event banner or opportunity toast): offer DISPATCH QRF beneath it.
            GameObject alertEl = null;
            bool alertVisible = false;
            if (eventBanner != null && eventBanner.activeSelf) { alertEl = eventBanner; alertVisible = true; }
            else if (geoscapeToast != null) { alertEl = geoscapeToast; alertVisible = geoscapeToast.activeSelf; }
            string alertMission = alertVisible ? QrfAlertMissionId(c) : "";
            MainGameQrfUI.UpdateAlertDispatch(c, alertEl, alertVisible && IsShowing, alertMission);
        }

        void OnAnomalyCardAction()
        {
            if (prologueMode) { ToggleGeoscapeScan(); return; }
            var c = Colony;
            if (c == null) return;
            var a = c.FindGlobeAnomaly(selectedAnomalyId);
            if (a == null) return;
            if (!a.completed && !string.IsNullOrEmpty(qrfCardTeamId) && QrfTeamForPin(c, a) != null)
            {
                if (c.DispatchQrf(qrfCardTeamId, a.id, out string qrfErr)) { QrfAfterDispatch(a.id); return; }
                noteText.text = MainGameUiText.SanitizeForTmp(qrfErr);
            }
            if (a.completed)
            {
                if (MainGameRegionScan.IsRegionScan(a) && a.sectorIndex == c.ActiveCampIndex) { Close(); return; }
                selected = a.sectorIndex;
                GoToCamp();
                return;
            }
            if (geoscapeScanning && c.ActiveGlobeScanId == a.id)
                PauseGeoscapeScan();
            else
                StartGeoscapeScan();
        }

        void OnEventPrimaryAction()
        {
            if (prologueMode) { Close(); return; }
            var evt = activeGeoscapeEvent;
            activeGeoscapeEvent = default;
            if (eventBanner != null) eventBanner.SetActive(false);
            if (clean && evt.ActionLabel == "Review Projects") { drawer = 1; Refresh(); return; }
            if (evt.ActionLabel == "Got It") { Refresh(); RefreshGeoscapeUi(Colony); return; }
            if (evt.ActionLabel == "View Opportunity" && Colony != null && !string.IsNullOrEmpty(Colony.OpportunityAlertId))
            {
                SelectAnomaly(Colony.OpportunityAlertId);
                RefreshGeoscapeUi(Colony);
                return;
            }
            if (evt.ActionLabel == "View Salvage" && Colony != null && Colony.ActiveSalvageOpportunity() is { } salvage)
            {
                SelectAnomaly(salvage.id);
                RefreshGeoscapeUi(Colony);
                return;
            }
            if (clean) { sectorCardOpen = true; selectedAnomalyId = ""; noteText.text = ""; }
            if (evt.SectorIndex >= 0 && Colony != null && evt.SectorIndex < Colony.PlanetSectors.Count)
            {
                selected = evt.SectorIndex;
                if (Colony.PlanetSectors[selected].Founded)
                {
                    if (selected == Colony.ActiveCampIndex) Close();
                    else GoToCamp();
                    return;
                }
            }
            Refresh();
            RefreshGeoscapeUi(Colony);
        }

        void OnEventResumeAction()
        {
            if (prologueMode) { StartPrologueTime(); return; }
            if (bannerScanContext)
            {
                ContinueGeoscapeScan();
                return;
            }
            activeGeoscapeEvent = default;
            if (eventBanner != null) eventBanner.SetActive(false);
            var c = Colony;
            if (c != null && !clean)
            {
                // Auto-pick the next unscanned anomaly if the previous one just finished
                var cur = c.FindGlobeAnomaly(selectedAnomalyId);
                if (cur == null || cur.completed || cur.expired)
                {
                    foreach (var a in c.GlobeAnomalies)
                        if (a != null && !a.completed && !a.expired) { selectedAnomalyId = a.id; break; }
                }
            }
            StartGeoscapeScan();
        }

        /// <summary>HGW-407 pass 6: the scram card follows the player's Restart Reactor choice.</summary>
        void SyncScramBanner(MainGameColony c)
        {
            if (c == null || !EventBannerVisible || activeGeoscapeEvent.Header != "REACTOR SCRAMMED") return;
            if (c.ScramsAwaitingRestartCount() > 0) return;
            activeGeoscapeEvent.Header = "RESTART APPROVED";
            activeGeoscapeEvent.Kind = MainGameGeoscapeEventKind.Milestone;
            activeGeoscapeEvent.Detail = "An Engineer will restart it. Keep advancing time.";
            ShowGeoscapeEventBanner(activeGeoscapeEvent);
            if (prologueMode && eventResumeBtnLabel != null) eventResumeBtnLabel.text = "Keep Advancing";
        }

        float geoscapeOwedDays;
        const double GeoscapeFrameBudgetMs = 16.0;

        /// <summary>Finish days already credited to this scan so a pause does not drop simulated time.</summary>
        void FlushOwedGeoscapeDays()
        {
            var c = Colony;
            if (c == null || geoscapeOwedDays <= 1e-5f || LongSpeedOn) { geoscapeOwedDays = 0f; return; }
            float owed = geoscapeOwedDays;
            geoscapeOwedDays = 0f;
            string scanBefore = c.ActiveGlobeScanId ?? "";
            if (!string.IsNullOrEmpty(scanBefore)) lastRunningScanId = scanBefore;
            int scramsBefore = c.ScramsAwaitingRestartCount();
            bool labBefore = c.ScienceLabCount > 0 || c.CountStanding(MainGameBuildingId.ScienceLab) > 0;
            var researchBefore = MainGameGuidance.AgeOneResearchStep(c);
            var missionBefore = c.CriticalMission != null ? c.CriticalNextStep() : default;
            bool ok = c.AdvanceGeoscapeDays(owed, out var evt);
            DrainGeoscapeToasts(c);
            if (ok && !evt.HasEvent)
            {
                if (c.ScramsAwaitingRestartCount() > scramsBefore)
                    evt = new MainGameGeoscapeEvent { Kind = MainGameGeoscapeEventKind.CampCrisis, Header = "REACTOR SCRAMMED",
                        Title = MainGameColony.BuildingDisplayName(c.Board.At(c.ScramAwaitingRestart())) + " shut down",
                        Detail = "Choose Restart Reactor in the Objective Box to bring its power back.", SectorIndex = c.ActiveCampIndex, ActionLabel = "Return to Camp" };
                else if (!labBefore && c.CurrentEra == MarsEra.FrontierLanding && (c.ScienceLabCount > 0 || c.CountStanding(MainGameBuildingId.ScienceLab) > 0))
                    evt = new MainGameGeoscapeEvent { Kind = MainGameGeoscapeEventKind.ProjectComplete, Header = "BUILD COMPLETE",
                        Title = "Science Lab finished", Detail = "Return to camp to start research.", SectorIndex = c.ActiveCampIndex, ActionLabel = "Return to Camp" };
                else if (researchBefore != MainGameResearchId.None && c.Research != null && c.Research.IsUnlocked(researchBefore))
                    evt = new MainGameGeoscapeEvent { Kind = MainGameGeoscapeEventKind.ResearchComplete, Header = "RESEARCH COMPLETE",
                        Title = MainGameResearch.DisplayName(researchBefore), Detail = "Pick your next research project so your Science Lab stays busy.", SectorIndex = c.ActiveCampIndex, ActionLabel = "Pick Next Research" };
                else if (missionBefore.StepId != null && c.CriticalMission != null
                    && (missionBefore.Act == MainGameMissionAct.Wait || missionBefore.Act == MainGameMissionAct.Materials))
                {
                    var now = c.CriticalNextStep();
                    if (now.Act != MainGameMissionAct.Wait && now.Act != MainGameMissionAct.Materials && now.Act != MainGameMissionAct.None
                        && now.Act != MainGameMissionAct.HomeCamp && c.TakeMissionReady(now))
                        evt = new MainGameGeoscapeEvent { Kind = MainGameGeoscapeEventKind.Milestone, Header = "MISSION READY",
                            Title = c.CriticalMission.Title, Detail = now.Text, SectorIndex = c.ActiveCampIndex,
                            ActionLabel = now.Act == MainGameMissionAct.Sector || now.Act == MainGameMissionAct.Rover || now.Act == MainGameMissionAct.Hopper || now.Act == MainGameMissionAct.Visit || now.Act == MainGameMissionAct.Project ? "Got It" : "Return to Camp" };
                }
            }
            if (!evt.HasEvent) return;
            c.OnPrologueGeoscapeTickOrAutoPause(true);
            bannerScanContext = !string.IsNullOrEmpty(scanBefore) || evt.Kind == MainGameGeoscapeEventKind.ScanComplete
                || !string.IsNullOrEmpty(lastRunningScanId);
            bannerScanId = scanBefore;
            activeGeoscapeEvent = evt;
            ShowGeoscapeEventBanner(evt);
            if (c.ContractCancelled)
                MainGameController.Instance?.TryTriggerMainGameContractGameOver();
        }

        void TickGeoscape(MainGameColony c)
        {
            SyncScramBanner(c);
            TickGeoscapeToast(c);
            if (!geoscapeScanning) { wasGeoscapeScanning = false; return; }
            if (!wasGeoscapeScanning) { wasGeoscapeScanning = true; MainGameSaveSlots.SaveAutosave("before globe advance", showToast: true); }
            string scanBefore = c.ActiveGlobeScanId ?? "";
            if (!string.IsNullOrEmpty(scanBefore)) lastRunningScanId = scanBefore;
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            float days = dt * GeoscapeDaysPerSec[geoscapeSpeedIdx];
            int scramsBefore = c.ScramsAwaitingRestartCount();
            bool labBefore = c.ScienceLabCount > 0 || c.CountStanding(MainGameBuildingId.ScienceLab) > 0;
            var researchBefore = MainGameGuidance.AgeOneResearchStep(c);
            var missionBefore = c.CriticalMission != null ? c.CriticalNextStep() : default;
            MainGameGeoscapeEvent evt;
            bool ok;
            if (LongSpeedOn)
            {
                geoscapeOwedDays = 0f;
                ok = AdvanceLongSpeed(c, dt, out evt);
            }
            else
            {
                // Credit the same days this frame would have simulated and run every day-chunk.
                // Days that were credited but not simulated (an event or crisis stopped the chunk
                // before it advanced) stay owed and carry into the next scan, including across
                // an event pause. They are not dropped.
                float owedBefore = geoscapeOwedDays;
                geoscapeOwedDays += days;
                ok = c.AdvanceGeoscapeDaysBudget(geoscapeOwedDays, GeoscapeFrameBudgetMs, out float consumed, out evt);
                geoscapeOwedDays = (!ok && consumed <= 0f)
                    ? owedBefore
                    : Mathf.Max(0f, geoscapeOwedDays - consumed);
            }
            DrainGeoscapeToasts(c);
            // HGW-407 pass 4: stop for a reactor scram and for the guided early Age I steps.
            if (ok && !evt.HasEvent)
            {
                if (c.ScramsAwaitingRestartCount() > scramsBefore)
                    evt = new MainGameGeoscapeEvent { Kind = MainGameGeoscapeEventKind.CampCrisis, Header = "REACTOR SCRAMMED",
                        Title = MainGameColony.BuildingDisplayName(c.Board.At(c.ScramAwaitingRestart())) + " shut down",
                        Detail = "Choose Restart Reactor in the Objective Box to bring its power back.", SectorIndex = c.ActiveCampIndex, ActionLabel = "Return to Camp" };
                else if (!labBefore && c.CurrentEra == MarsEra.FrontierLanding && (c.ScienceLabCount > 0 || c.CountStanding(MainGameBuildingId.ScienceLab) > 0))
                    evt = new MainGameGeoscapeEvent { Kind = MainGameGeoscapeEventKind.ProjectComplete, Header = "BUILD COMPLETE",
                        Title = "Science Lab finished", Detail = "Return to camp to start research.", SectorIndex = c.ActiveCampIndex, ActionLabel = "Return to Camp" };
                else if (researchBefore != MainGameResearchId.None && c.Research != null && c.Research.IsUnlocked(researchBefore))
                    evt = new MainGameGeoscapeEvent { Kind = MainGameGeoscapeEventKind.ResearchComplete, Header = "RESEARCH COMPLETE",
                        Title = MainGameResearch.DisplayName(researchBefore), Detail = "Pick your next research project so your Science Lab stays busy.", SectorIndex = c.ActiveCampIndex, ActionLabel = "Pick Next Research" };
                else if (missionBefore.StepId != null && c.CriticalMission != null
                    && (missionBefore.Act == MainGameMissionAct.Wait || missionBefore.Act == MainGameMissionAct.Materials))
                {
                    // HGW-409: stop Globe time once the mission's next step is ready for the player.
                    var now = c.CriticalNextStep();
                    if (now.Act != MainGameMissionAct.Wait && now.Act != MainGameMissionAct.Materials && now.Act != MainGameMissionAct.None
                        && now.Act != MainGameMissionAct.HomeCamp && c.TakeMissionReady(now))
                        evt = new MainGameGeoscapeEvent { Kind = MainGameGeoscapeEventKind.Milestone, Header = "MISSION READY",
                            Title = c.CriticalMission.Title, Detail = now.Text, SectorIndex = c.ActiveCampIndex,
                            ActionLabel = now.Act == MainGameMissionAct.Sector || now.Act == MainGameMissionAct.Rover || now.Act == MainGameMissionAct.Hopper || now.Act == MainGameMissionAct.Visit || now.Act == MainGameMissionAct.Project ? "Got It" : "Return to Camp" };
                }
            }
            if (evt.HasEvent || !ok)
            {
                geoscapeScanning = false;
                c.OnPrologueGeoscapeTickOrAutoPause(evt.HasEvent);
                if (evt.HasEvent)
                {
                    // HGW-404: a ? scan was active (or just finished) when this pause hit -> offer Continue Scan.
                    bannerScanContext = !string.IsNullOrEmpty(scanBefore) || evt.Kind == MainGameGeoscapeEventKind.ScanComplete
                        || !string.IsNullOrEmpty(lastRunningScanId);
                    bannerScanId = scanBefore;
                    activeGeoscapeEvent = evt;
                    ShowGeoscapeEventBanner(evt);
                }
                // HGW-399: an expired camp trouble deadline runs the real Contract Cancelled end-of-run flow.
                if (c.ContractCancelled)
                    MainGameController.Instance?.TryTriggerMainGameContractGameOver();
                if (regionOpen) { MainGameRegionScan.Invalidate(); RefreshRegionView(c); }
                Refresh();
                if (prologueMode) RefreshGeoscapeUi(c);
                return;
            }
            c.OnPrologueGeoscapeTickOrAutoPause(false);
            if (Time.unscaledTime >= nextGeoscapeRefreshAt)
            {
                nextGeoscapeRefreshAt = Time.unscaledTime + 0.25f;
                Refresh();
                if (prologueMode) RefreshGeoscapeUi(c);
            }
        }

        void ShowGeoscapeEventBanner(MainGameGeoscapeEvent evt)
        {
            if (eventBanner == null) return;
            PlaceEventBanner(regionOpen);
            eventBanner.SetActive(true);
            eventBanner.transform.SetAsLastSibling();
            eventHeaderText.text = MainGameUiText.SanitizeForTmp($"{evt.Header} · TIME AUTO-PAUSED");
            eventTitleText.text = MainGameUiText.SanitizeForTmp(evt.Title);
            eventDetailText.text = MainGameUiText.SanitizeForTmp(evt.Detail);
            eventPrimaryBtnLabel.text = MainGameUiText.SanitizeForTmp(string.IsNullOrEmpty(evt.ActionLabel) ? "Continue" : evt.ActionLabel);
            bool urgent = evt.Kind == MainGameGeoscapeEventKind.SiteAgeProblem
                || evt.Kind == MainGameGeoscapeEventKind.CampCrisis
                || evt.Kind == MainGameGeoscapeEventKind.ColonyCrisis
                || evt.Kind == MainGameGeoscapeEventKind.FloodWarning;
            eventHeaderBg.color = urgent ? new Color(0.62f, 0.16f, 0.16f, 1f) : new Color(0.10f, 0.44f, 0.36f, 1f);
            if (eventResumeBtnLabel != null)
                eventResumeBtnLabel.text = bannerScanContext ? "Continue Scan" : "Resume Scanning";
            if (clean && eventResumeBtnLabel != null)
            {
                var cc = Colony;
                bool resumeScan = cc != null && (cc.ActiveGlobeAnomaly != null || (cc.FindGlobeAnomaly(bannerScanId) is var ba && ba != null && !ba.completed && !ba.expired));
                eventResumeBtnLabel.text = resumeScan ? "Continue Scan" : "Keep Advancing";
            }
        }

        void DrainGeoscapeToasts(MainGameColony c)
        {
            while (c != null && c.TryDequeueGeoscapeToast(out var toast))
                ShowGeoscapeToast(toast);
        }

        void ShowGeoscapeToast(MainGameGeoscapeEvent toast)
        {
            if (geoscapeToast == null) return;
            geoscapeToastHeader.text = MainGameUiText.SanitizeForTmp($"{toast.Header} · TIME KEEPS RUNNING");
            geoscapeToastText.text = MainGameUiText.SanitizeForTmp(toast.Title);
            GeoscapeToastShown = $"{toast.Header}: {toast.Title}";
            geoscapeToastUntil = Time.unscaledTime + GeoscapeToastSeconds;
            geoscapeToastGroup.alpha = 1f;
            geoscapeToast.SetActive(true);
            geoscapeToast.transform.SetAsLastSibling();
        }

        void TickGeoscapeToast(MainGameColony c)
        {
            if (!geoscapeScanning) DrainGeoscapeToasts(c);
            if (geoscapeToast == null || !geoscapeToast.activeSelf) return;
            float left = geoscapeToastUntil - Time.unscaledTime;
            if (left <= 0f) { geoscapeToast.SetActive(false); return; }
            geoscapeToastGroup.alpha = Mathf.Clamp01(left / 0.8f);
            if (eventBanner != null && eventBanner.activeSelf) { geoscapeToast.SetActive(false); return; }
            if (eventBanner != null && eventBanner.activeSelf) geoscapeToast.transform.SetSiblingIndex(Mathf.Max(0, eventBanner.transform.GetSiblingIndex() - 1));
        }

        /// <summary>HGW-404: Objective Box "Scan ? Anomaly" — focus the nearest unscanned ? anomaly (active camp's sector first).</summary>
        public void FocusNearestUnscannedAnomaly()
        {
            if (prologueMode) { marsGlobe?.FocusSector(0); SelectAnomaly(MainGamePrologueGlobe.PinId); return; }
            var c = Colony;
            if (c == null) return;
            c.EnsureGlobeAnomalies();
            if (clean && (!MainGameObjectiveBoxUI.NeedsIronForRover(c) || MainGameObjectiveBoxUI.IronScanWanted(c)) && FocusRegionScan(c)) return;
            if (MainGameObjectiveBoxUI.NeedsIronForRover(c))
            {
                var ironAnomaly = MainGameObjectiveBoxUI.FindIronAnomaly(c);
                if (ironAnomaly != null)
                {
                    SelectAnomaly(ironAnomaly.id);
                    RefreshGeoscapeUi(c);
                    return;
                }
            }
            MainGameGlobeAnomalySave best = null;
            foreach (var a in c.GlobeAnomalies)
            {
                if (a == null || a.completed || a.expired) continue;
                if (clean && MainGameRegionScan.HidesGlobePin(c, a)) continue;
                if (best == null) { best = a; continue; }
                bool aHere = a.sectorIndex == c.ActiveCampIndex, bHere = best.sectorIndex == c.ActiveCampIndex;
                if (aHere && !bHere) best = a;
                else if (aHere == bHere && a.isTimedOpportunity && !best.isTimedOpportunity) best = a;
            }
            if (best != null) SelectAnomaly(best.id);
            RefreshGeoscapeUi(c);
        }

        /// <summary>HGW-404: resume Geoscape time at the player's chosen speed, keeping the interrupted ? scan active.</summary>
        public void ContinueGeoscapeScan()
        {
            if (prologueMode) { StartPrologueTime(); return; }
            var c = Colony;
            if (c == null || !c.TerraformChapterActive || c.ContractCancelled) return;
            activeGeoscapeEvent = default;
            if (eventBanner != null) eventBanner.SetActive(false);
            string id = !string.IsNullOrEmpty(bannerScanId) ? bannerScanId : lastRunningScanId;
            var a = c.FindGlobeAnomaly(id);
            if (c.ActiveGlobeAnomaly == null && a != null && !a.completed && !a.expired)
            {
                selectedAnomalyId = a.id;
                c.SetActiveGlobeScan(a.id);
            }
            bannerScanContext = false;
            bannerScanId = "";
            geoscapeScanning = true;
            RefreshGeoscapeUi(c);
        }

        void RefreshGeoscapeUi(MainGameColony c)
        {
            if (c != null)
            {
                MainGamePreventionUI.RefreshHud(c);
                if (c.PendingMissionDebrief != null && !MainGameCrewDeployUI.IsDebriefOpen)
                {
                    geoscapeScanning = false;
                    MainGameCrewDeployUI.OpenDebrief(c, c.PendingMissionDebrief, transform, () =>
                    {
                        Refresh();
                        RefreshGeoscapeUi(c);
                    });
                }
            }
            if (geoscapeBar == null || c == null) return;
            if (prologueMode) { RefreshPrologue(c); return; }
            bool active = c.TerraformChapterActive && !c.ContractCancelled;
            geoscapeBar.SetActive(active);
            if (!active)
            {
                if (anomalyCard != null) anomalyCard.SetActive(false);
                return;
            }

            if (geoscapeBar.transform.GetSiblingIndex() != geoscapeBar.transform.parent.childCount - 1)
                geoscapeBar.transform.SetAsLastSibling();
            var selA = c.FindGlobeAnomaly(selectedAnomalyId);
            if (geoscapeScanning)
            {
                geoscapeScanBtnLabel.text = "SCANNING — PAUSE";
                geoscapeScanBtnImg.color = new Color(0.76f, 0.46f, 0.12f, 1f);
                geoscapeClockText.text = MainGameUiText.SanitizeForTmp($"Year {MainGameLongStepData.YearText(c.Year)} · Mat {c.GetStock(MainGameResourceId.Minerals)} · SCAN ({(LongSpeedOn ? MainGameLongStepData.FastSpeeds[longSpeed].label : GeoscapeSpeedLabels[geoscapeSpeedIdx])})");
                geoscapeClockText.color = new Color(0.36f, 0.96f, 0.72f, 1f);
            }
            else
            {
                bool hasUnscannedSel = selA != null && !selA.completed && !selA.expired;
                geoscapeScanBtnLabel.text = hasUnscannedSel
                    ? (c.FindActiveDeploymentForMission(selA.id) != null
                        ? "CREW IN TRANSIT — RESUME"
                        : (selA.isCounterMission ? "DEPLOY CREW — COUNTER"
                            : (selA.isTimedOpportunity ? "DEPLOY CREW — MISSION" : "DEPLOY CREW — SURVEY")))
                    : "ADVANCE MISSION";
                geoscapeScanBtnImg.color = hasUnscannedSel && selA.isTimedOpportunity
                    ? new Color(0.66f, 0.18f, 0.28f, 1f)
                    : new Color(0.14f, 0.46f, 0.68f, 1f);
                bool hasAdvisory = c.TryGetProactivePreventionAdvisory(out _);
                string missionShort = c.CriticalPathMissionHeadline();
                geoscapeClockText.text = MainGameUiText.SanitizeForTmp(hasAdvisory
                    ? $"Yr {c.Year} · {missionShort} · CHECK MARGIN"
                    : $"Yr {c.Year} · {missionShort}");
                geoscapeClockText.color = hasAdvisory ? new Color(1f, 0.84f, 0.40f, 1f) : new Color(0.84f, 0.94f, 1f, 1f);
            }

            for (int i = 0; i < 3; i++)
            {
                if (geoscapeSpeedImgs[i] != null)
                    geoscapeSpeedImgs[i].color = i == geoscapeSpeedIdx
                        ? new Color(0.20f, 0.56f, 0.80f, 1f)
                        : new Color(0.10f, 0.18f, 0.30f, 1f);
            }

            if (anomalyCard != null)
            {
                bool showCard = selA != null && selA.IsActiveOnGlobe && !activeGeoscapeEvent.HasEvent;
                anomalyCard.SetActive(showCard);
                if (showCard)
                {
                    anomalyCard.transform.SetAsLastSibling();
                    string secName = selA.sectorIndex >= 0 && selA.sectorIndex < c.PlanetSectors.Count
                        ? c.PlanetSectors[selA.sectorIndex].Def.Name : "Mars";
                    if (selA.completed)
                    {
                        anomalyHeaderText.text = MainGameUiText.SanitizeForTmp($"DISCOVERED DEPOSIT · {MainGameColony.AnomalyShortTag(selA.AnomalyType)}");
                        anomalyHeaderText.color = new Color(0.36f, 0.94f, 0.72f, 1f);
                        anomalyTitleText.text = MainGameUiText.SanitizeForTmp(selA.name);
                        anomalyDetailText.text = MainGameUiText.SanitizeForTmp($"{MainGameColony.AnomalyResourceLabel(selA.AnomalyType)} in {secName} (Year {selA.discoveredYear})");
                        anomalyProgressFillRt.anchorMax = new Vector2(1f, 1f);
                        anomalyProgressText.text = "UNLOCKED ON SECTOR BOARD";
                        anomalyActionBtnLabel.text = $"DROP INTO {secName.ToUpperInvariant()}";
                        anomalyActionBtnImg.color = new Color(0.16f, 0.50f, 0.32f, 1f);
                    }
                    else if (selA.isCounterMission)
                    {
                        int expDays = Mathf.Max(1, Mathf.CeilToInt(selA.expiresDaysRemaining));
                        string cat = MainGameColony.CounterCategoryLabel(selA.counterCategory);
                        anomalyHeaderText.text = MainGameUiText.SanitizeForTmp($"! COUNTER-MISSION · {cat} · {MainGameAgeEventData.Short(expDays).ToUpperInvariant()} LEFT");
                        anomalyHeaderText.color = new Color(1f, 0.42f, 0.34f, 1f);
                        anomalyTitleText.text = MainGameUiText.SanitizeForTmp(selA.name);
                        string brief = !string.IsNullOrEmpty(selA.intelBrief) ? selA.intelBrief + "\n" : "";
                        anomalyDetailText.text = MainGameUiText.SanitizeForTmp(
                            $"{brief}<color=#FF7A6A><b>IF IGNORED:</b> {selA.ifIgnoredSummary}</color>\n<color=#6CFFA8><b>IF COUNTERED:</b> {selA.ifCounteredSummary}</color>");
                        anomalyProgressFillRt.anchorMax = new Vector2(selA.Progress01, 1f);
                        anomalyProgressText.text = $"{selA.scanDaysDone:0.#} / {selA.scanDaysTotal:0} days ({secName})";
                        bool scanningThis = geoscapeScanning && c.ActiveGlobeScanId == selA.id;
                        string dispatchLabel = c.HasHopper ? "SEND HOPPER — COUNTER" : (c.HasRover ? "SEND ROVER — COUNTER" : "SEND ROVER / CREW — COUNTER");
                        anomalyActionBtnLabel.text = scanningThis ? "PAUSE INTERCEPT" : dispatchLabel;
                        anomalyActionBtnImg.color = scanningThis ? new Color(0.76f, 0.46f, 0.12f, 1f) : new Color(0.72f, 0.16f, 0.20f, 1f);
                    }
                    else if (selA.isTimedOpportunity)
                    {
                        int expDays = Mathf.Max(1, Mathf.CeilToInt(selA.expiresDaysRemaining));
                        anomalyHeaderText.text = MainGameUiText.SanitizeForTmp($"! EXPEDITION / OP · EXPIRES IN {MainGameAgeEventData.Span(expDays).ToUpperInvariant()}");
                        anomalyHeaderText.color = new Color(1f, 0.78f, 0.32f, 1f);
                        anomalyTitleText.text = MainGameUiText.SanitizeForTmp(selA.name);
                        bool salvageSide = MainGameObjectiveBoxUI.AnomalyGivesIron(selA) && c.SideMissionActive("orbital_salvage");
                        if (salvageSide) anomalyHeaderText.text = MainGameUiText.SanitizeForTmp($"! SIDE MISSION · EXPIRES IN {expDays} DAYS");
                        anomalyDetailText.text = MainGameUiText.SanitizeForTmp(salvageSide
                            ? $"Bonus: {selA.rewardSummary} · Helps {c.SideMissionHelps("orbital_salvage")}"
                            : $"Reward: {selA.rewardSummary} · Sector: {secName}");
                        anomalyProgressFillRt.anchorMax = new Vector2(selA.Progress01, 1f);
                        anomalyProgressText.text = $"{selA.scanDaysDone:0.#} / {selA.scanDaysTotal:0} days";
                        bool scanningThis = geoscapeScanning && c.ActiveGlobeScanId == selA.id;
                        string dispatchLabel = c.HasHopper ? "SEND HOPPER — EXPEDITION" : (c.HasRover ? "SEND ROVER — EXPEDITION" : "SEND CREW — EXPEDITION");
                        anomalyActionBtnLabel.text = scanningThis ? "PAUSE SCAN" : dispatchLabel;
                        anomalyActionBtnImg.color = scanningThis ? new Color(0.76f, 0.46f, 0.12f, 1f) : new Color(0.68f, 0.32f, 0.16f, 1f);
                    }
                    else
                    {
                        anomalyHeaderText.text = MainGameUiText.SanitizeForTmp($"? RESOURCE ANOMALY · {secName.ToUpperInvariant()}");
                        anomalyHeaderText.color = new Color(1f, 0.86f, 0.34f, 1f);
                        anomalyTitleText.text = MainGameUiText.SanitizeForTmp(selA.name);
                        anomalyDetailText.text = MainGameUiText.SanitizeForTmp($"{MainGameColony.AnomalyResourceLabel(selA.AnomalyType)} · Unlocks deposit on {secName} board");
                        anomalyProgressFillRt.anchorMax = new Vector2(selA.Progress01, 1f);
                        anomalyProgressText.text = $"{selA.scanDaysDone:0.#} / {selA.scanDaysTotal:0} days";
                        bool scanningThis = geoscapeScanning && c.ActiveGlobeScanId == selA.id;
                        anomalyActionBtnLabel.text = scanningThis ? "PAUSE SCAN" : "SCAN ANOMALY";
                        anomalyActionBtnImg.color = scanningThis ? new Color(0.76f, 0.46f, 0.12f, 1f) : new Color(0.14f, 0.48f, 0.70f, 1f);
                    }
                }
            }
            if (eventBanner != null && activeGeoscapeEvent.HasEvent)
                eventBanner.transform.SetAsLastSibling();
            RefreshQrfUi(c, selA); // HGW-425
            // HGW-425 cosmetic fix: hide the Globe pin card while the Crew Select / QRF modal is open.
            if (anomalyCard != null && MainGameCrewDeployUI.IsOpen) anomalyCard.SetActive(false);
            RefreshCleanClock(c, selA);
            RefreshLongSpeedUi(c);
            RefreshRegionCard(c, selA);
        }

        public RectTransform GuideSectorTile(int index) =>
            index >= 0 && index < tiles.Count && tiles[index].bg != null ? tiles[index].bg.rectTransform : null;
}
}
namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// HGW-408 (Brian 2026-12-29): XCOM 2-style Globe screen. The globe fills the screen, one central
    /// Scan / Advance Time control sits at the bottom, a clicked pin opens one card on the right, and
    /// Projects, Regions and the extra panels stay tucked away until opened.
    /// </summary>
    public sealed partial class MainGamePlanetMapUI
    {
        static readonly Color GNavy = new Color(0.035f, 0.07f, 0.15f, 0.96f);
        static readonly Color GGold = new Color(1f, 0.78f, 0.24f, 1f);
        static readonly Color GBlue = new Color(0.12f, 0.22f, 0.38f, 1f);
        static readonly Color GInk = new Color(0.06f, 0.06f, 0.04f, 1f);

        /// <summary>Editor playtest bots still drive the old Planet Map layout by its labels.</summary>
        public static bool LegacyLayout;
        public static bool CleanGlobe => Instance != null && Instance.clean;
        public static bool LegacyOpenButtonShown => Instance != null && Instance.openButton != null && Instance.openButton.activeSelf;

        bool clean;
        string shownNote = "";
        float noteUntil;
        bool sectorCardOpen;
        bool sectorMore;
        int drawer; // 0 none, 1 projects, 2 regions, 3 more
        GameObject sectorCard, sectorExtras, regionsDrawer, moreDrawer, globeNoteBg;
        TextMeshProUGUI sectorTitle, sectorBody, globeNote, speedCaption, closeLabel;
        Button sectorMoreBtn, projectsTab, regionsTab, moreTab, roverBtn, sectorHomeBtn;
        TextMeshProUGUI sectorMoreLabel, roverLabel, projectsTabLabel;
        readonly List<(Button b, TextMeshProUGUI t)> regionRows = new();

        static bool WantsLegacy()
        {
#if UNITY_EDITOR
            if (GameDevTV.RTS.Diagnostics.BlindUiBot.Instance != null) return true;
#endif
            return LegacyLayout;
        }

        /// <summary>Rebuilds the map in the legacy layout when an editor bot starts after the map was built.</summary>
        public static void EnsureLegacyForBot()
        {
            LegacyLayout = true;
            if (Instance == null || !Instance.clean) return;
            bool wasOpen = IsShowing;
            int sel = Instance.selected;
            bool held = Instance.heldClock;
            var old = Instance;
            Instance = null;
            old.gameObject.SetActive(false);
            Destroy(old.gameObject);
            var ui = Ensure();
            if (ui == null) return;
            ui.selected = sel;
            ui.heldClock = held;
            if (wasOpen) ui.Show();
        }

        static RectTransform Place(Component c, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var rt = (RectTransform)c.transform;
            if (parent != null && rt.parent != parent) rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one;
            return rt;
        }

        static GameObject Card(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Place(go.transform, null, anchor, pos, size);
            go.GetComponent<Image>().color = GNavy;
            var o = go.AddComponent<Outline>();
            o.effectColor = new Color(GGold.r, GGold.g, GGold.b, 0.85f);
            o.effectDistance = new Vector2(1.5f, -1.5f);
            return go;
        }

        static Button GButton(Transform parent, string name, string text, Vector2 anchor, Vector2 pos, Vector2 size, Color col,
            UnityEngine.Events.UnityAction onClick, float font, out TextMeshProUGUI label)
        {
            var b = MakeButton(parent, name, text, anchor, pos, size, col, onClick, font, out label);
            label.fontStyle = FontStyles.Bold;
            label.enableAutoSizing = true; label.fontSizeMin = 11f; label.fontSizeMax = font;
            return b;
        }

        static void Fit(TextMeshProUGUI t, float max, float min = 11f)
        {
            t.enableAutoSizing = true; t.fontSizeMax = max; t.fontSizeMin = min;
            t.textWrappingMode = TextWrappingModes.Normal; t.overflowMode = TextOverflowModes.Truncate;
        }

        void ApplyCleanGlobe(GameObject box)
        {
            clean = true;
            var mid = new Vector2(0.5f, 0.5f);
            var brt = box.GetComponent<RectTransform>();
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one; brt.offsetMin = brt.offsetMax = Vector2.zero;
            var bimg = box.GetComponent<Image>(); bimg.color = new Color(0f, 0f, 0f, 0f); bimg.raycastTarget = false;

            var mrt = mapImage.rectTransform;
            mrt.SetAsFirstSibling();
            mrt.anchorMin = Vector2.zero; mrt.anchorMax = Vector2.one; mrt.offsetMin = mrt.offsetMax = Vector2.zero;
            marsGlobe.EnableCleanLayout();
            foreach (var t in tiles) { t.label.color = Color.white; }

            var root = box.transform;
            mapTitle.gameObject.SetActive(false);

            // One way back to camp.
            Place(closeMapBtn, root, new Vector2(1f, 0f), new Vector2(-16f, 16f), new Vector2(260f, 52f));
            closeMapBtn.GetComponent<Image>().color = new Color(0.16f, 0.46f, 0.32f, 1f);
            closeLabel = closeMapBtn.GetComponentInChildren<TextMeshProUGUI>();
            closeLabel.text = "RETURN TO CAMP (M)";
            closeLabel.fontStyle = FontStyles.Bold; Fit(closeLabel, 18f);
            closeMapBtn.onClick.RemoveAllListeners();
            closeMapBtn.onClick.AddListener(() => { if (!MainGameObjectiveBoxUI.TryReturnFromGlobe()) Close(); });

            // Central Scan / Advance Time control with date and speed.
            var bar = Place(geoscapeBar.transform, root, new Vector2(0.5f, 0f), new Vector2(0f, 16f), new Vector2(560f, 150f));
            geoscapeBar.GetComponent<Image>().color = GNavy;
            geoscapeBar.GetComponent<Outline>().effectColor = GGold;
            Place(geoscapeClockText, bar, new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(530f, 30f));
            geoscapeClockText.alignment = TextAlignmentOptions.Center; Fit(geoscapeClockText, 21f, 14f);
            Place(geoscapeScanBtn, bar, new Vector2(0f, 0f), new Vector2(14f, 14f), new Vector2(340f, 92f));
            geoscapeScanBtnLabel.fontStyle = FontStyles.Bold; Fit(geoscapeScanBtnLabel, 28f, 16f);
            speedCaption = Label(bar, "Speed Caption", "SPEED", 14f, FontStyles.Bold, Vector2.zero, Vector2.zero, TextAlignmentOptions.Center);
            Place(speedCaption, bar, new Vector2(1f, 0f), new Vector2(-14f, 82f), new Vector2(180f, 22f));
            speedCaption.color = GGold;
            for (int i = 0; i < 3; i++)
            {
                Place(geoscapeSpeedBtns[i], bar, new Vector2(1f, 0f), new Vector2(-14f - (2 - i) * 62f, 14f), new Vector2(56f, 64f));
                var sl = geoscapeSpeedBtns[i].GetComponentInChildren<TextMeshProUGUI>();
                sl.fontSize = 20f; sl.fontStyle = FontStyles.Bold;
            }

            // Context card for a ? / ! pin (expanded for Counter-Mission Intel Report: If Ignored vs If Countered).
            var ac = Place(anomalyCard.transform, root, new Vector2(1f, 0.5f), new Vector2(-20f, 90f), new Vector2(472f, 368f));
            anomalyCard.GetComponent<Image>().color = GNavy;
            anomalyCard.GetComponent<Outline>().effectColor = GGold;
            Place(anomalyHeaderText, ac, new Vector2(0.5f, 1f), new Vector2(-16f, -14f), new Vector2(408f, 24f)); Fit(anomalyHeaderText, 14f, 9.5f);
            Place(anomalyTitleText, ac, new Vector2(0.5f, 1f), new Vector2(0f, -44f), new Vector2(440f, 34f)); Fit(anomalyTitleText, 23f, 14f);
            Place(anomalyDetailText, ac, new Vector2(0.5f, 1f), new Vector2(0f, -84f), new Vector2(440f, 152f)); Fit(anomalyDetailText, 15.5f, 10.5f);
            var pbg = anomalyProgressFillRt.parent as RectTransform;
            Place(pbg, ac, new Vector2(0.5f, 0f), new Vector2(0f, 90f), new Vector2(440f, 24f));
            Place(anomalyProgressText, pbg, mid, Vector2.zero, new Vector2(432f, 24f)); anomalyProgressText.fontSize = 14.5f;
            Place(anomalyActionBtn, ac, new Vector2(0.5f, 0f), new Vector2(0f, 16f), new Vector2(440f, 60f));
            anomalyActionBtnLabel.fontStyle = FontStyles.Bold; Fit(anomalyActionBtnLabel, 19f, 12f);
            GButton(ac, "Anomaly Card Close", "X", new Vector2(1f, 1f), new Vector2(-8f, -8f), new Vector2(32f, 32f), GBlue, () =>
            {
                selectedAnomalyId = "";
                RefreshGeoscapeUi(Colony);
            }, 16f, out _);

            // Context card for a region.
            sectorCard = Card(root, "Globe Region Card", new Vector2(1f, 0.5f), new Vector2(-20f, 40f), new Vector2(440f, 300f));
            var sc = sectorCard.transform;
            sectorTitle = Label(sc, "Title", "", 24f, FontStyles.Bold, Vector2.zero, Vector2.zero, TextAlignmentOptions.MidlineLeft);
            Place(sectorTitle, sc, new Vector2(0.5f, 1f), new Vector2(-14f, -14f), new Vector2(380f, 34f)); Fit(sectorTitle, 24f, 14f);
            sectorTitle.color = GGold;
            sectorBody = Label(sc, "Body", "", 17f, FontStyles.Normal, Vector2.zero, Vector2.zero, TextAlignmentOptions.TopLeft);
            Place(sectorBody, sc, new Vector2(0.5f, 1f), new Vector2(0f, -56f), new Vector2(408f, 120f)); Fit(sectorBody, 17f, 11f);
            sectorBody.color = new Color(0.88f, 0.93f, 1f, 1f);
            GButton(sc, "Region Card Close", "X", new Vector2(1f, 1f), new Vector2(-8f, -8f), new Vector2(32f, 32f), GBlue, () =>
            {
                sectorCardOpen = false; pickingCrewRoles = false; Refresh();
            }, 16f, out _);
            Place(foundButton, sc, new Vector2(0.5f, 1f), new Vector2(0f, -186f), new Vector2(408f, 58f));
            Place(goButton, sc, new Vector2(0.5f, 1f), new Vector2(0f, -186f), new Vector2(408f, 58f));
            foundLabel.fontStyle = FontStyles.Bold; goLabel.fontStyle = FontStyles.Bold;
            Fit(foundLabel, 21f); Fit(goLabel, 21f);
            sectorHomeBtn = GButton(sc, "Region Home Button", "RETURN TO THIS CAMP", new Vector2(0.5f, 1f), new Vector2(0f, -186f), new Vector2(408f, 58f),
                new Color(0.15f, 0.45f, 0.28f, 1f), () => { if (!MainGameObjectiveBoxUI.TryReturnFromGlobe()) Close(); }, 21f, out _);
            sectorMoreBtn = GButton(sc, "Region More Button", "MORE", new Vector2(0.5f, 1f), new Vector2(0f, -254f), new Vector2(408f, 32f), GBlue,
                () => { sectorMore = !sectorMore; if (!sectorMore) pickingCrewRoles = false; Refresh(); }, 15f, out sectorMoreLabel);
            sectorExtras = new GameObject("Region Extras", typeof(RectTransform));
            sectorExtras.transform.SetParent(sc, false);
            Place(sectorExtras.transform, sc, new Vector2(0.5f, 1f), new Vector2(0f, -296f), new Vector2(408f, 400f));
            Place(detailText, sectorExtras.transform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(408f, 150f));
            Fit(detailText, 15f, 11f);
            foreach (var b in new[] { contestButton, supplyButton, recallButton, requestCrewButton, reconButton, railButton, autoButton, doThisButton })
            {
                Place(b, sectorExtras.transform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(408f, 40f));
                Fit(b.GetComponentInChildren<TextMeshProUGUI>(), 16f, 10f);
            }
            Place(crewPanel.transform, root, mid, new Vector2(-120f, 0f), new Vector2(1120f, 186f));
            sectorCard.SetActive(false);

            // Event banner and toast.
            Place(eventBanner.transform, root, mid, new Vector2(0f, 60f), new Vector2(520f, 204f));
            eventBanner.transform.localScale = Vector3.one * 1.15f;
            Place(geoscapeToast.transform, root, new Vector2(0f, 0f), new Vector2(16f, 80f), new Vector2(466f, 50f));

            globeNoteBg = Card(root, "Globe Note", new Vector2(0.5f, 0f), new Vector2(0f, 178f), new Vector2(620f, 64f));
            globeNoteBg.GetComponent<Image>().raycastTarget = false;
            globeNote = Label(globeNoteBg.transform, "Text", "", 16f, FontStyles.Normal, Vector2.zero, new Vector2(600f, 58f), TextAlignmentOptions.Center);
            Fit(globeNote, 16f, 10f); globeNote.color = new Color(1f, 0.92f, 0.55f, 1f);
            noteText.gameObject.SetActive(false);
            globeNoteBg.SetActive(false);

            // Rover build stays one click away when it is the next step.
            roverBtn = GButton(root, "Globe Build Vehicle Button", "", new Vector2(0f, 1f), new Vector2(14f, -96f), new Vector2(340f, 64f),
                ActionGreen, OnStepAction, 19f, out roverLabel);
            roverBtn.gameObject.SetActive(false);

            // Tucked-away lists.
            projectsTab = GButton(root, "Globe Projects Tab", "PROJECTS", new Vector2(0f, 0f), new Vector2(16f, 16f), new Vector2(170f, 52f), GBlue, () => ToggleDrawer(1), 18f, out projectsTabLabel);
            regionsTab = GButton(root, "Globe Regions Tab", "REGIONS", new Vector2(0f, 0f), new Vector2(194f, 16f), new Vector2(160f, 52f), GBlue, () => ToggleDrawer(2), 18f, out _);
            moreTab = GButton(root, "Globe More Tab", "MORE", new Vector2(0f, 0f), new Vector2(362f, 16f), new Vector2(120f, 52f), GBlue, () => ToggleDrawer(3), 18f, out _);
            foreach (var t in new[] { projectsTab, regionsTab, moreTab })
            {
                var o = t.gameObject.AddComponent<Outline>(); o.effectColor = new Color(GGold.r, GGold.g, GGold.b, 0.6f); o.effectDistance = new Vector2(1.5f, -1.5f);
            }

            Place(projectsBox.transform, root, new Vector2(0f, 0f), new Vector2(16f, 80f), new Vector2(620f, 860f));
            projectsBox.GetComponent<Image>().color = GNavy;
            var po = projectsBox.AddComponent<Outline>(); po.effectColor = GGold; po.effectDistance = new Vector2(1.5f, -1.5f);
            Fit(projectsHeader, 17f, 12f);
            projectsHeader.rectTransform.anchoredPosition = new Vector2(0f, 330f);
            projectsHeader.rectTransform.sizeDelta = new Vector2(590f, 84f);
            GButton(projectsBox.transform, "Projects Close", "X", new Vector2(1f, 1f), new Vector2(-8f, -8f), new Vector2(32f, 32f), GBlue, () => ToggleDrawer(0), 16f, out _);
            projectsBox.SetActive(false);

            regionsDrawer = Card(root, "Globe Regions", new Vector2(0f, 0f), new Vector2(16f, 80f), new Vector2(420f, 60f + 58f * MainGamePlanetData.Sectors.Length));
            var rh = Label(regionsDrawer.transform, "Title", "REGIONS", 22f, FontStyles.Bold, Vector2.zero, Vector2.zero, TextAlignmentOptions.Center);
            Place(rh, regionsDrawer.transform, new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(380f, 30f)); rh.color = GGold;
            for (int i = 0; i < MainGamePlanetData.Sectors.Length; i++)
            {
                int idx = i;
                var rb = GButton(regionsDrawer.transform, "Region Row " + i, "", new Vector2(0.5f, 1f), new Vector2(0f, -50f - i * 58f), new Vector2(392f, 52f), GBlue,
                    () => { drawer = 0; marsGlobe?.FocusSector(idx); ClickSector(idx); }, 17f, out var rl);
                rl.alignment = TextAlignmentOptions.MidlineLeft;
                regionRows.Add((rb, rl));
            }
            regionsDrawer.SetActive(false);

            moreDrawer = Card(root, "Globe More", new Vector2(0f, 0f), new Vector2(16f, 80f), new Vector2(600f, 520f));
            var md = moreDrawer.transform;
            var mh = Label(md, "Title", "MARS", 22f, FontStyles.Bold, Vector2.zero, Vector2.zero, TextAlignmentOptions.Center);
            Place(mh, md, new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(560f, 30f)); mh.color = GGold;
            Place(metersText, md, new Vector2(0.5f, 1f), new Vector2(0f, -48f), new Vector2(570f, 60f)); Fit(metersText, 16f, 11f);
            Place(winToggleLabel.transform.parent, md, new Vector2(0.5f, 1f), new Vector2(-190f, -120f), new Vector2(180f, 48f));
            Place(chronicleToggleLabel.transform.parent, md, new Vector2(0.5f, 1f), new Vector2(0f, -120f), new Vector2(180f, 48f));
            GButton(md, "Globe Reset View", "Reset view", new Vector2(0.5f, 1f), new Vector2(190f, -120f), new Vector2(180f, 48f), GBlue,
                () => { marsGlobe?.ResetView(); ToggleDrawer(0); }, 17f, out _);
            Place(vehicleButton, md, new Vector2(0.5f, 1f), new Vector2(0f, -178f), new Vector2(560f, 44f));
            var st = Label(md, "Steps Title", "EXPANDING TO A NEW CAMP", 16f, FontStyles.Bold, Vector2.zero, Vector2.zero, TextAlignmentOptions.MidlineLeft);
            Place(st, md, new Vector2(0.5f, 1f), new Vector2(0f, -232f), new Vector2(560f, 24f)); st.color = GGold;
            Place(stepStrip.transform, md, new Vector2(0.5f, 1f), new Vector2(0f, -262f), new Vector2(570f, 240f));
            stepStrip.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
            moreDrawer.SetActive(false);

            Place(winPanel.transform, root, mid, new Vector2(0f, 20f), new Vector2(1180f, 800f));
            Place(chroniclePanel.transform, root, mid, new Vector2(0f, 20f), new Vector2(1180f, 800f));
            GButton(winPanel.transform, "Win Close", "X", new Vector2(1f, 1f), new Vector2(-8f, -8f), new Vector2(36f, 36f), GBlue, ToggleWin, 18f, out _);
            GButton(chroniclePanel.transform, "Chronicle Close", "X", new Vector2(1f, 1f), new Vector2(-8f, -8f), new Vector2(36f, 36f), GBlue, ToggleChronicle, 18f, out _);
        }

        void ToggleDrawer(int d)
        {
            drawer = drawer == d ? 0 : d;
            if (winPanel.activeSelf) ToggleWin();
            if (chroniclePanel.activeSelf) ToggleChronicle();
            Refresh();
        }

        void ResetCleanGlobe()
        {
            if (!clean) return;
            drawer = 0; sectorCardOpen = false; sectorMore = false; pickingCrewRoles = false;
            var c = Colony;
            c?.EnsureGlobeMissionBoard();
            var active = c != null ? c.ActiveGlobeAnomaly : null;
            if (active != null)
            {
                selectedAnomalyId = active.id;
                return;
            }
            selectedAnomalyId = "";
            if (c != null)
            {
                foreach (var a in c.GlobeAnomalies)
                    if (a != null && a.isCounterMission && !a.completed && !a.expired) { selectedAnomalyId = a.id; break; }
            }
        }

        void OnCleanSelect()
        {
            if (!clean) return;
            sectorCardOpen = true; sectorMore = false; selectedAnomalyId = "";
        }

        void RefreshCleanGlobe(MainGameColony c)
        {
            if (!clean || c == null) return;
            bool overlay = winPanel.activeSelf || chroniclePanel.activeSelf;
            bool ev = activeGeoscapeEvent.HasEvent;

            for (int i = 0; i < tiles.Count && i < c.PlanetSectors.Count; i++)
            {
                var s = c.PlanetSectors[i];
                string name = i < MainGameMarsGlobe3D.SectorCoords.Length ? MainGameMarsGlobe3D.SectorCoords[i].ShortName : s.Def.Name;
                string crisis = c.GetSiteCrisisMarker(i);
                string line = s.Founded ? $"{name}\n<size=75%><color=#8CFFA0>{(s.IsHome ? "HOME" : "OUTPOST")} · {c.CampCrewCount(i)} crew</color></size>"
                    : s.TravelShiftsLeft > 0 ? $"{name} <size=75%>· ON THE WAY</size>" : name;
                if (s.Founded && i == c.ActiveCampIndex)
                {
                    int q = MainGameRegionScan.HiddenCount(c);
                    if (q > 0) line = $"{name}\n<size=80%><color=#FFC73D>{q} ?</color> <color=#8CFFA0>· {(s.IsHome ? "HOME" : "OUTPOST")}</color></size>";
                }
                if (!string.IsNullOrEmpty(crisis)) line += " <color=#FF7A6A>!</color>";
                tiles[i].label.text = MainGameUiText.SanitizeForTmp($"<b>{line}</b>");
                tiles[i].bg.color = s.Founded ? new Color(0.06f, 0.22f, 0.20f, 0.96f) : new Color(0.05f, 0.09f, 0.18f, 0.9f);
                bool selPin = sectorCardOpen && i == selected;
                tiles[i].ring.effectColor = selPin ? GGold : s.Founded ? new Color(0.4f, 1f, 0.5f, 0.8f) : new Color(0.9f, 0.7f, 0.3f, 0.55f);
                tiles[i].ring.effectDistance = selPin ? new Vector2(3f, -3f) : new Vector2(1.5f, -1.5f);
                if (i < claimFrames.Count && c.RivalClaimProgress(i) < 1f) claimFrames[i].color = new Color(0f, 0f, 0f, 0f);
                if (i < regionRows.Count)
                {
                    string st = s.Founded ? (s.IsHome ? "Home camp" : "Outpost") : s.TravelShiftsLeft > 0 ? "Crew on the way"
                        : c.WhyCannotFoundCamp(i).Length == 0 ? "Ready to found" : c.FoundCampShortWhy(i);
                    if (s.Founded && i == c.ActiveCampIndex) st += $" · {MainGameRegionScan.HiddenCount(c)} ?";
                    if (c.ActiveSiteAgeProblem(i) != null) st = "<color=#FF7A6A>TROUBLE</color>";
                    regionRows[i].t.text = MainGameUiText.SanitizeForTmp($"{s.Def.Name}\n<size=75%><color=#B8C8E0>{st}</color></size>");
                }
            }

            projectsTab.gameObject.SetActive(c.HudPlanetProjectsShown);
            projectsBox.SetActive(drawer == 1 && c.HudPlanetProjectsShown && !overlay);
            regionsDrawer.SetActive(drawer == 2 && !overlay);
            moreDrawer.SetActive(drawer == 3 && !overlay);
            projectsTab.GetComponent<Image>().color = drawer == 1 ? new Color(0.55f, 0.40f, 0.10f, 1f) : GBlue;
            regionsTab.GetComponent<Image>().color = drawer == 2 ? new Color(0.55f, 0.40f, 0.10f, 1f) : GBlue;
            moreTab.GetComponent<Image>().color = drawer == 3 ? new Color(0.55f, 0.40f, 0.10f, 1f) : GBlue;
            if (drawer == 1) { projectsBox.transform.SetAsLastSibling(); FitCleanProjectsPanel(); }
            if (drawer == 2) regionsDrawer.transform.SetAsLastSibling();
            if (drawer == 3) moreDrawer.transform.SetAsLastSibling();

            bool showSector = sectorCardOpen && !ev && !overlay;
            sectorCard.SetActive(showSector);
            if (showSector && selected >= 0 && selected < c.PlanetSectors.Count)
            {
                var s = c.PlanetSectors[selected];
                bool here = selected == c.ActiveCampIndex;
                sectorTitle.text = MainGameUiText.SanitizeForTmp(s.Def.Name);
                string body = $"<color=#FFC75C>{MainGamePlanetData.SpecialtyName(s.Def.Specialty)}</color>\n";
                if (s.Founded)
                {
                    body += $"{c.CampCrewCount(selected)} crew here.";
                    string crisis = c.GetSiteCrisisMarker(selected);
                    if (!string.IsNullOrEmpty(crisis)) body += $"\n<color=#FF7A6A>{crisis}</color>";
                    if (s.FloodShifts > 0) body += "\n<color=#f99>Flooded.</color>";
                    if (!here) body += "\n<size=85%><color=#B8C8E0>Go to this camp to open its regional scan map.</color></size>";
                }
                else
                {
                    string why = c.WhyCannotFoundCamp(selected);
                    if (why.Length == 0) body += $"Ready to settle. Costs {MainGameColony.CampCostText}.";
                    else
                    {
                        int cut = why.IndexOf("To get", StringComparison.Ordinal);
                        body += cut > 0 ? why.Substring(0, cut).Trim() + "\n<size=85%><color=#B8C8E0>Open MORE for the steps.</color></size>" : why;
                    }
                }
                sectorBody.text = MainGameUiText.SanitizeForTmp(body);
                sectorHomeBtn.gameObject.SetActive(s.Founded && here);
                sectorMoreLabel.text = sectorMore ? "LESS" : "MORE";
                sectorExtras.SetActive(sectorMore);
                float h = 300f;
                if (sectorMore)
                {
                    float y = 0f;
                    foreach (var b in new[] { contestButton, supplyButton, recallButton, requestCrewButton, reconButton, railButton, autoButton, doThisButton })
                    {
                        if (!b.gameObject.activeSelf) continue;
                        ((RectTransform)b.transform).anchoredPosition = new Vector2(0f, -y);
                        y += 46f;
                    }
                    if (!s.Founded)
                    {
                        string why = c.WhyCannotFoundCamp(selected);
                        if (why.Length > 0) detailText.text = MainGameUiText.SanitizeForTmp(why);
                    }
                    detailText.rectTransform.anchoredPosition = new Vector2(0f, -y);
                    float dh = Mathf.Clamp(detailText.GetPreferredValues(detailText.text, 408f, 0f).y + 6f, 60f, 260f);
                    detailText.rectTransform.sizeDelta = new Vector2(408f, dh);
                    h = 296f + y + dh + 12f;
                }
                var crt = (RectTransform)sectorCard.transform;
                crt.sizeDelta = new Vector2(440f, h);
                crt.anchoredPosition = new Vector2(-20f, h > 600f ? 40f : 120f);
                float avail = ((RectTransform)panel.transform).rect.height - 260f;
                crt.localScale = Vector3.one * Mathf.Min(1f, avail > 0f ? avail / h : 1f);
                if (regionOpen)
                {
                    float room = ((RectTransform)panel.transform).rect.height - 320f;
                    float sc = Mathf.Min(1f, room > 0f ? room / h : 1f);
                    crt.localScale = Vector3.one * sc;
                    crt.anchoredPosition = new Vector2(-20f, ((RectTransform)panel.transform).rect.height / 2f - 215f - h * sc / 2f);
                }
            }
            if (crewPanel.activeSelf) crewPanel.transform.SetAsLastSibling();

            RefreshCleanSteps();
            if (overlay)
            {
                if (winPanel.activeSelf) winPanel.transform.SetAsLastSibling();
                if (chroniclePanel.activeSelf) chroniclePanel.transform.SetAsLastSibling();
            }
            RefreshCleanNote();
        }

        void RefreshCleanSteps()
        {
            if (!clean) return;
            bool build = stepAction == 3 && stepBuildVehicle != MainGameVehicle.None;
            roverBtn.gameObject.SetActive(build && drawer == 0);
            if (build)
            {
                var ob = MainGameObjectiveBoxUI.BoxRect;
                var rrt = (RectTransform)roverBtn.transform;
                rrt.anchoredPosition = new Vector2(rrt.anchoredPosition.x, ob != null ? Mathf.Min(-96f, -(ob.sizeDelta.y + (stepBuildVehicle == MainGameVehicle.Hopper ? 48f : 20f))) : -96f);
                roverLabel.text = stepActionLabel.text;
                roverBtn.GetComponent<Image>().color = stepActionBg.color;
            }
            for (int i = 0; i < stepChips.Count; i++)
            {
                var rt = stepChips[i].bg.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
                rt.sizeDelta = new Vector2(108f, 110f);
                rt.anchoredPosition = new Vector2(-228f + i * 114f, 0f);
                stepChips[i].label.rectTransform.sizeDelta = new Vector2(100f, 104f);
                stepChips[i].label.fontSizeMax = 15f;
            }
            foreach (var a in stepArrows) a.gameObject.SetActive(false);
            var art = (RectTransform)stepActionButton.transform;
            art.anchorMin = art.anchorMax = art.pivot = new Vector2(0.5f, 1f);
            art.sizeDelta = new Vector2(560f, 64f);
            art.anchoredPosition = new Vector2(0f, stepChips[0].bg.gameObject.activeSelf ? -124f : 0f);
        }

        void RefreshCleanNote()
        {
            if (!clean || globeNoteBg == null) return;
            string n = noteText.text;
            // The region card already explains a blocked Found; only show notes the player caused.
            bool auto = false;
            var c = Colony;
            if (c != null && selected >= 0 && selected < c.PlanetSectors.Count && !string.IsNullOrEmpty(n))
            {
                var s = c.PlanetSectors[selected];
                if (!s.Founded && n == MainGameUiText.SanitizeForTmp(c.WhyCannotFoundCamp(selected))) auto = true;
                else if (s.Founded && selected == c.ActiveCampIndex && n == MainGameUiText.SanitizeForTmp(c.WhyCannotStartRoverRecon())) auto = true;
                else if (s.Founded && selected != c.ActiveCampIndex && n == MainGameUiText.SanitizeForTmp(c.WhyCannotSendSupplies(selected))) auto = true;
            }
            if (n != shownNote) { shownNote = n; noteUntil = Time.unscaledTime + 8f; }
            bool show = !string.IsNullOrEmpty(n) && !auto && !activeGeoscapeEvent.HasEvent && Time.unscaledTime < noteUntil;
            globeNoteBg.SetActive(show);
            if (show) globeNote.text = n;
        }

        void RefreshCleanClock(MainGameColony c, MainGameGlobeAnomalySave selA)
        {
            if (!clean) return;
            int day = Mathf.Clamp(1 + Mathf.FloorToInt(c.YearFraction * MainGameWorksData.DaysPerYear), 1, 365);
            string clockLine = MainGameUiText.SanitizeForTmp($"YEAR {MainGameLongStepData.YearText(c.Year)}  ·  DAY {day}  ·  {c.GetStock(MainGameResourceId.Minerals)} MAT");
            if (geoscapeClockText.text != clockLine) geoscapeClockText.text = clockLine;
            geoscapeClockText.color = geoscapeScanning ? new Color(0.45f, 1f, 0.75f, 1f) : GGold;
            var running = c.ActiveGlobeAnomaly;
            bool scanSel = selA != null && !selA.completed && !selA.expired;
            if (geoscapeScanning)
            {
                geoscapeScanBtnLabel.text = running != null ? $"PAUSE\n<size=55%>Scanning {Mathf.RoundToInt(running.Progress01 * 100f)}%</size>" : "PAUSE\n<size=55%>Time is running</size>";
                geoscapeScanBtnImg.color = new Color(0.80f, 0.42f, 0.10f, 1f);
                geoscapeScanBtnLabel.color = Color.white;
            }
            else
            {
                geoscapeScanBtnLabel.text = scanSel ? "SCAN\n<size=55%>Time runs while scanning</size>"
                    : running != null ? "CONTINUE SCAN\n<size=55%>Time runs while scanning</size>"
                    : !prologueMode && c.TerraformChapterActive ? MainGameUiText.SanitizeForTmp(c.NextMissionAdvanceLabel())
                    : "ADVANCE TIME\n<size=55%>Stops when something happens</size>";
                geoscapeScanBtnImg.color = GGold;
                geoscapeScanBtnLabel.color = GInk;
            }
            bool missionLabel = !prologueMode && c.TerraformChapterActive && !geoscapeScanning && !scanSel && running == null;
            if (missionLabel)
            {
                geoscapeScanBtnLabel.enableAutoSizing = false;
                geoscapeScanBtnLabel.fontSize = 22f;
                geoscapeScanBtnLabel.textWrappingMode = TextWrappingModes.Normal;
                geoscapeScanBtnLabel.lineSpacing = 2f;
                cleanMissionLabelStyle = true;
            }
            else if (cleanMissionLabelStyle)
            {
                geoscapeScanBtnLabel.enableAutoSizing = true;
                geoscapeScanBtnLabel.lineSpacing = 0f;
                cleanMissionLabelStyle = false;
            }

            for (int i = 0; i < 3; i++)
            {
                geoscapeSpeedImgs[i].color = i == geoscapeSpeedIdx ? GGold : GBlue;
                geoscapeSpeedBtns[i].GetComponentInChildren<TextMeshProUGUI>().color = i == geoscapeSpeedIdx ? GInk : Color.white;
            }
            bool overlay = winPanel.activeSelf || chroniclePanel.activeSelf;
            if (overlay || sectorCardOpen) anomalyCard.SetActive(false);
            if (geoscapeBar.transform.GetSiblingIndex() < projectsBox.transform.GetSiblingIndex() && drawer == 0) geoscapeBar.transform.SetAsLastSibling();
            if (anomalyCard.activeSelf) anomalyCard.transform.SetAsLastSibling();
            if (sectorCard.activeSelf) sectorCard.transform.SetAsLastSibling();
            if (crewPanel.activeSelf) crewPanel.transform.SetAsLastSibling();
            if (overlay) (winPanel.activeSelf ? winPanel : chroniclePanel).transform.SetAsLastSibling();
            if (activeGeoscapeEvent.HasEvent) { sectorCard.SetActive(false); globeNoteBg.SetActive(false); eventBanner.transform.SetAsLastSibling(); }
        }

        public RectTransform GuideSectorTarget(int index)
        {
            var tile = GuideSectorTile(index);
            if (!clean || tile == null) return tile;
            if (RegionViewOpen) return GuideRegionBack;
            if (marsGlobe != null && marsGlobe.PinVisible(index)) return tile;
            if (drawer == 2 && index < regionRows.Count) return (RectTransform)regionRows[index].b.transform;
            return (RectTransform)regionsTab.transform;
        }
    }
}
