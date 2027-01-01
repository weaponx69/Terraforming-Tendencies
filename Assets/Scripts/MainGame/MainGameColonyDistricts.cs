using System;
using System.Collections.Generic;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Utilities;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>Click target on an openable perimeter district plot marker (HGW-359).</summary>
    public sealed class MainGameDistrictPlotClick : MonoBehaviour
    {
        public int PlotIndex;
    }

    /// <summary>
    /// HGW-359: Frostpunk 2-style clickable colony districts. Perimeter expansion plots around the active camp can be
    /// opened by the player (click the plot marker in the 3D world, or the DISTRICTS panel button). Opened districts
    /// become the era-appropriate organic residential &amp; civic clusters. Housing capacity grows with opened districts;
    /// when the settlement population outgrows it, overcrowding drains Satisfaction continuously over real time
    /// (escalating warnings) until enough districts are opened. Continuous real time only; research locks untouched.
    /// </summary>
    public sealed partial class MainGameColony
    {
        public const int DistrictBaseHousing = 150;
        public const double DistrictHousingGrowth = 1.5;
        public const int MaxOpenableDistricts = MainGameOrganicDistrictVisuals.MaxVisualClusters;

        double districtDrainAccum;
        int districtWarnLevelAnnounced;

        /// <summary>District expansion is a player decision once the terraform chapter runs and the camp is past the starter stage.</summary>
        public bool DistrictExpansionUnlocked
        {
            get
            {
                if (!TerraformChapterActive || ContractCancelled) return false;
                // HGW-419 (Brian 2026-12-30): every founded site shows its district plots; no per-site population / era hide gate.
                var s = ActiveDistrictSector();
                return s != null && s.Founded;
            }
        }

        internal MainGamePlanetSector ActiveDistrictSector()
        {
            if (planetSectors == null || planetSectors.Count == 0) return null;
            int i = Math.Clamp(ActiveCampIndex, 0, planetSectors.Count - 1);
            var s = planetSectors[i];
            return s != null && s.Founded ? s : null;
        }

        public static long DistrictHousingCapacity(int opened)
        {
            opened = Math.Clamp(opened, 0, MaxOpenableDistricts);
            return (long)Math.Round(DistrictBaseHousing * Math.Pow(DistrictHousingGrowth, opened));
        }

        /// <summary>Smallest number of opened districts whose housing covers <paramref name="pop"/>.</summary>
        public static int DistrictsNeededFor(long pop)
        {
            int n = 0;
            while (n < MaxOpenableDistricts && DistrictHousingCapacity(n) < pop) n++;
            return n;
        }

        public int OpenedDistrictsHere
        {
            get { var s = ActiveDistrictSector(); return s == null ? 0 : Math.Clamp(s.OpenedDistricts, 0, MaxOpenableDistricts); }
        }

        public long DistrictPopulationHere
        {
            get { var s = ActiveDistrictSector(); return s == null ? 0 : Math.Max(s.SettlementPopulation, s.Crew?.Count ?? 0); }
        }

        public long DistrictHousingHere => DistrictHousingCapacity(OpenedDistrictsHere);

        /// <summary>Population divided by housing capacity (1.0 = full).</summary>
        public double DistrictCrowdingRatio
        {
            get { long cap = DistrictHousingHere; return cap <= 0 ? 0 : DistrictPopulationHere / (double)cap; }
        }

        /// <summary>0 = housed, 1 = crowded (&gt;100%), 2 = overcrowded (&gt;125%), 3 = severe overcrowding (&gt;160%).</summary>
        public int DistrictCrowdingLevel
        {
            get
            {
                if (!DistrictExpansionUnlocked) return 0;
                double r = DistrictCrowdingRatio;
                if (r > 1.60) return 3;
                if (r > 1.25) return 2;
                if (r > 1.00) return 1;
                return 0;
            }
        }

        /// <summary>Satisfaction lost per Mars year at the current crowding level.</summary>
        public double DistrictSatisfactionDrainPerYear
        {
            get
            {
                switch (DistrictCrowdingLevel)
                {
                    case 1: return 20.0;
                    case 2: return 45.0;
                    case 3: return 80.0;
                    default: return 0.0;
                }
            }
        }

        public int DistrictOpenCost => 8 + 4 * OpenedDistrictsHere + 6 * (int)CurrentEra;

        /// <summary>Plots the camp may open now: grows ahead of need as the settlement grows (at least the next plots).</summary>
        public int DistrictPlotsAvailableCount
        {
            get
            {
                if (!DistrictExpansionUnlocked) return 0;
                int opened = OpenedDistrictsHere;
                int frontier = Math.Max(opened + 2, DistrictsNeededFor(DistrictPopulationHere) + 2);
                if (CurrentEra >= MarsEra.IndustrialOutposts) frontier = Math.Max(frontier, opened + 3);
                return Math.Clamp(frontier, 0, MaxOpenableDistricts);
            }
        }

        public bool IsDistrictPlotOpen(int plot)
        {
            var s = ActiveDistrictSector();
            if (s == null || plot < 0) return false;
            if (s.OpenedDistrictPlots.Count > 0) return s.OpenedDistrictPlots.Contains(plot);
            return plot < s.OpenedDistricts;
        }

        public IReadOnlyList<int> OpenedDistrictPlotsHere
        {
            get
            {
                var s = ActiveDistrictSector();
                if (s == null) return Array.Empty<int>();
                if (s.OpenedDistrictPlots.Count == 0 && s.OpenedDistricts > 0)
                    for (int i = 0; i < s.OpenedDistricts; i++) s.OpenedDistrictPlots.Add(i);
                return s.OpenedDistrictPlots;
            }
        }

        public bool CanOpenDistrictPlot(int plot, out string why)
        {
            why = null;
            var s = ActiveDistrictSector();
            if (s == null) { why = "No founded camp here."; return false; }
            if (!DistrictExpansionUnlocked) { why = "District expansion opens once the camp grows past the starter stage."; return false; }
            int opened = OpenedDistrictsHere;
            if (plot < 0 || IsDistrictPlotOpen(plot)) { why = "That district is already open."; return false; }
            if (plot >= DistrictPlotsAvailableCount) { why = "That plot is not surveyed for expansion yet."; return false; }
            if (opened >= MaxOpenableDistricts) { why = "Every district plot around this camp is open."; return false; }
            int cost = DistrictOpenCost;
            if (GetStock(MainGameResourceId.Minerals) < cost) { why = $"Opening a district needs {cost} Materials."; return false; }
            return true;
        }

        /// <summary>HGW-423: Open the exact clicked perimeter district plot.</summary>
        public bool TryOpenDistrictPlot(int plot, out string msg)
        {
            EnsureDistrictPlotsInitialized();
            if (!CanOpenDistrictPlot(plot, out msg)) return false;
            var s = ActiveDistrictSector();
            if (s.OpenedDistrictPlots.Count == 0 && s.OpenedDistricts > 0)
                for (int i = 0; i < s.OpenedDistricts; i++) s.OpenedDistrictPlots.Add(i);
            int cost = DistrictOpenCost;
            if (!TrySpendStock(MainGameResourceId.Minerals, cost)) { msg = $"Opening a district needs {cost} Materials."; return false; }
            if (!s.OpenedDistrictPlots.Contains(plot)) s.OpenedDistrictPlots.Add(plot);
            s.OpenedDistricts = Math.Min(MaxOpenableDistricts, s.OpenedDistrictPlots.Count);
            s.CivicDistricts = Math.Max(s.CivicDistricts, s.OpenedDistricts);
            s.DistrictPlotsSaved = true;
            msg = $"District {s.OpenedDistricts} opened on plot #{plot + 1} ({cost} Materials). Housing {MainGameEraData.FormatPopulation(DistrictPopulationHere)} / {MainGameEraData.FormatPopulation(DistrictHousingHere)}.";
            if (DistrictCrowdingLevel == 0) districtWarnLevelAnnounced = 0;
            RecordChronicle("Colony", $"District {s.OpenedDistricts} opened", $"Year {Year}: the colony designated a new residential & civic district on perimeter plot #{plot + 1}.");
            MainGameOrganicDistrictVisuals.RebuildNow();
            return true;
        }

        public bool TryOpenNextDistrict(out string msg)
        {
            for (int i = 0; i < DistrictPlotsAvailableCount; i++)
                if (!IsDistrictPlotOpen(i)) return TryOpenDistrictPlot(i, out msg);
            return TryOpenDistrictPlot(OpenedDistrictsHere, out msg);
        }

        /// <summary>
        /// Backward compatibility: a sector from an older save (or newly founded) starts with enough opened districts to
        /// cover its current population and whatever organic districts it already grew, so loading never starts crowded.
        /// </summary>
        internal void EnsureDistrictPlotsInitialized()
        {
            if (planetSectors == null) return;
            foreach (var s in planetSectors)
            {
                if (s == null || !s.Founded || s.DistrictPlotsSaved) continue;
                long pop = Math.Max(s.SettlementPopulation, s.Crew?.Count ?? 0);
                int visual = MainGameOrganicDistrictVisuals.LegacyVisualDistrictCount(s);
                s.OpenedDistricts = Math.Clamp(Math.Max(s.OpenedDistricts, Math.Max(Math.Max(s.CivicDistricts, visual), DistrictsNeededFor(pop))), 0, MaxOpenableDistricts);
                s.DistrictPlotsSaved = true;
            }
        }

        /// <summary>Called from AdvanceCivilizationYears with continuous dtYears (real-time hours and time-skip sub-steps).</summary>
        internal void AdvanceDistrictCrowdingYears(float dtYears, List<string> bits, List<string> log)
        {
            if (dtYears <= 0f || planetSectors == null) return;
            EnsureDistrictPlotsInitialized();

            // Remote camps run on AUTO: they open districts themselves as they grow, so only the camp in view needs the player.
            foreach (var s in planetSectors)
            {
                if (s == null || !s.Founded || s.Index == ActiveCampIndex) continue;
                long pop = Math.Max(s.SettlementPopulation, s.Crew?.Count ?? 0);
                int need = Math.Max(DistrictsNeededFor(pop), Math.Min(MaxOpenableDistricts, s.CivicDistricts));
                if (s.OpenedDistricts < need) s.OpenedDistricts = Math.Min(MaxOpenableDistricts, need);
            }

            int level = DistrictCrowdingLevel;
            if (level > 0 && AgeEventsOn && AutoHouseDuringLongStep(log)) level = 0;
            else if (level > 0 && AgeEventsOn) level = DistrictCrowdingLevel;
            if (level <= 0)
            {
                districtDrainAccum = 0;
                districtWarnLevelAnnounced = 0;
                return;
            }

            if (level > districtWarnLevelAnnounced)
            {
                districtWarnLevelAnnounced = level;
                string w = DistrictWarningText();
                log?.Add(w);
                bits?.Add("district overcrowding");
                LastCivilizationNote = w;
            }

            if (LivingPlanetWon || Satisfaction <= 0) return;
            // The Age's one housing warning comes before any Satisfaction is lost.
            if (longStepping && AgeEventsOn && !cardFlow.ageCrowdWarned) return;
            if (longStepping || longStepSampling || AgeEventsOn)
            {
                // Long steps: overcrowding settles Satisfaction down to a floor instead of ending the run unseen.
                districtDrainAccum += DistrictSatisfactionDrainPerYear * dtYears;
                int drop = (int)Math.Min(100, Math.Floor(districtDrainAccum));
                districtDrainAccum -= Math.Floor(districtDrainAccum);
                drop = Math.Min(drop, Math.Max(0, Satisfaction - (MainGameData.WorkThreshold + 5)));
                if (drop > 0) ApplyMoraleAndRecompute(-drop);
                return;
            }
            districtDrainAccum += DistrictSatisfactionDrainPerYear * dtYears;
            int whole = (int)Math.Floor(districtDrainAccum);
            if (whole > 0)
            {
                districtDrainAccum -= whole;
                ApplyMoraleAndRecompute(-whole);
            }
        }

        public string DistrictWarningText()
        {
            string hp = $"{MainGameEraData.FormatPopulation(DistrictPopulationHere)} people / {MainGameEraData.FormatPopulation(DistrictHousingHere)} housing";
            switch (DistrictCrowdingLevel)
            {
                case 3: return $"SEVERE OVERCROWDING: {hp}. Satisfaction is collapsing — open new districts on the perimeter now!";
                case 2: return $"OVERCROWDED DISTRICTS: {hp}. Satisfaction is falling fast — open more districts.";
                case 1: return $"CROWDED DISTRICTS: {hp}. Open a new district on the perimeter.";
                default: return $"Housing: {hp}.";
            }
        }
    }

    /// <summary>Runtime visuals + UI for HGW-359 clickable district plots.</summary>
    public sealed class MainGameColonyDistrictRuntime : MonoBehaviour
    {
        public static MainGameColonyDistrictRuntime Instance { get; private set; }

        Canvas canvas;
        GameObject panel;
        TextMeshProUGUI panelText;
        Button openButton;
        TextMeshProUGUI openLabel;
        GameObject banner;
        TextMeshProUGUI bannerText;
        Image bannerImg;

        GameObject markerRoot;
        readonly List<GameObject> markers = new();
        int markerSig = int.MinValue;
        float nextMarkerCheck;

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void IsolatedSaveRoot()
        {
            // Verification only: redirect saves to an isolated folder when explicitly requested.
            string root = System.Environment.GetEnvironmentVariable("HGW_ISOLATED_SAVE_ROOT");
            if (!string.IsNullOrEmpty(root))
            {
                System.IO.Directory.CreateDirectory(root);
                MainGameSaveSlots.RootOverride = root;
            }
        }
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ensure()
        {
            if (TTFastBoot.InBootScene) return;
            if (FindAnyObjectByType<MainGameColonyDistrictRuntime>() != null) return;
            var go = new GameObject("MainGameColonyDistrictRuntime");
            DontDestroyOnLoad(go);
            go.AddComponent<MainGameColonyDistrictRuntime>();
        }

        void Awake() { Instance = this; BuildUi(); }
        void OnDestroy() { if (Instance == this) Instance = null; }

        void BuildUi()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 41;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            panel = new GameObject("Districts Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(transform, false);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = prt.anchorMax = new Vector2(1f, 0.5f);
            prt.pivot = new Vector2(1f, 0f);
            prt.anchoredPosition = new Vector2(-14f, 150f);
            prt.sizeDelta = new Vector2(270f, 122f);
            panel.GetComponent<Image>().color = new Color(0.05f, 0.08f, 0.16f, 0.92f);
            var po = panel.AddComponent<Outline>();
            po.effectColor = new Color(0.85f, 0.48f, 0.12f, 1f);
            po.effectDistance = new Vector2(2f, -2f);

            var tgo = new GameObject("Text", typeof(RectTransform));
            tgo.transform.SetParent(panel.transform, false);
            var trt = tgo.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0f, 0.36f); trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(10f, 0f); trt.offsetMax = new Vector2(-10f, -6f);
            panelText = tgo.AddComponent<TextMeshProUGUI>();
            panelText.fontSize = 16f;
            panelText.color = new Color(0.95f, 0.92f, 0.86f, 1f);
            panelText.alignment = TextAlignmentOptions.TopLeft;
            panelText.raycastTarget = false;

            var bgo = new GameObject("Open District Button", typeof(RectTransform), typeof(Image), typeof(Button));
            bgo.transform.SetParent(panel.transform, false);
            var brt = bgo.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0f, 0f); brt.anchorMax = new Vector2(1f, 0.34f);
            brt.offsetMin = new Vector2(8f, 7f); brt.offsetMax = new Vector2(-8f, -2f);
            bgo.GetComponent<Image>().color = new Color(0.10f, 0.16f, 0.30f, 0.98f);
            openButton = bgo.GetComponent<Button>();
            openButton.onClick.AddListener(OnOpenClicked);
            var lgo = new GameObject("Label", typeof(RectTransform));
            lgo.transform.SetParent(bgo.transform, false);
            var lrt = lgo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero; lrt.offsetMax = Vector2.zero;
            openLabel = lgo.AddComponent<TextMeshProUGUI>();
            openLabel.fontSize = 17f;
            openLabel.fontStyle = FontStyles.Bold;
            openLabel.alignment = TextAlignmentOptions.Center;
            openLabel.color = Color.white;
            openLabel.raycastTarget = false;

            banner = new GameObject("District Crowding Banner", typeof(RectTransform), typeof(Image));
            banner.transform.SetParent(transform, false);
            var nrt = banner.GetComponent<RectTransform>();
            nrt.anchorMin = nrt.anchorMax = new Vector2(0.5f, 1f);
            nrt.pivot = new Vector2(0.5f, 1f);
            nrt.anchoredPosition = new Vector2(0f, -176f); // below the outpost power banner
            nrt.sizeDelta = new Vector2(860f, 40f);
            bannerImg = banner.GetComponent<Image>();
            bannerImg.raycastTarget = false;
            var bt = new GameObject("Text", typeof(RectTransform));
            bt.transform.SetParent(banner.transform, false);
            var btrt = bt.GetComponent<RectTransform>();
            btrt.anchorMin = Vector2.zero; btrt.anchorMax = Vector2.one;
            btrt.offsetMin = new Vector2(10f, 2f); btrt.offsetMax = new Vector2(-10f, -2f);
            bannerText = bt.AddComponent<TextMeshProUGUI>();
            bannerText.fontSize = 19f;
            bannerText.fontStyle = FontStyles.Bold;
            bannerText.alignment = TextAlignmentOptions.Center;
            bannerText.color = Color.white;
            bannerText.raycastTarget = false;
            banner.SetActive(false);
            panel.SetActive(false);
        }

        void OnOpenClicked()
        {
            var col = MainGameController.Instance?.Colony;
            if (col == null) return;
            if (col.TryOpenNextDistrict(out string msg)) RefreshMarkers(true);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(msg);
        }

        void Update()
        {
            var ctrl = MainGameController.Instance;
            var col = ctrl != null ? ctrl.Colony : null;
            bool inGame = MainGameController.IsActive && col != null;
            if (!inGame)
            {
                if (panel.activeSelf) panel.SetActive(false);
                if (banner.activeSelf) banner.SetActive(false);
                ClearMarkers();
                return;
            }
            col.EnsureDistrictPlotsInitialized();
            bool hideForOverlay = GameDevTV.RTS.UI.MainGameShipView3D.IsOpen
                || GameDevTV.RTS.UI.BuildingInteriorView.IsOpen
                || GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing
                || GameDevTV.RTS.UI.MainMenuUI.IsOpen
                || GameDevTV.RTS.UI.PauseMenuUI.IsOpen;
            bool unlocked = col.DistrictExpansionUnlocked && !hideForOverlay;
            if (panel.activeSelf != unlocked) panel.SetActive(unlocked);

            if (unlocked)
            {
                int level = col.DistrictCrowdingLevel;
                string status = level == 0 ? "<color=#8FE39A>Housed</color>"
                    : level == 1 ? "<color=#FFD67A>Crowded</color>"
                    : level == 2 ? "<color=#FF9A4A>Overcrowded</color>"
                    : "<color=#FF5A4A>Severe overcrowding</color>";
                panelText.text = $"<b>DISTRICTS</b>  {col.OpenedDistrictsHere} open\n"
                    + $"Pop {MainGameEraData.FormatPopulation(col.DistrictPopulationHere)} / Housing {MainGameEraData.FormatPopulation(col.DistrictHousingHere)}\n"
                    + status + (level > 0 ? $"  <size=85%>-{col.DistrictSatisfactionDrainPerYear:0} Sat/yr</size>" : "");
                int next = col.OpenedDistrictsHere;
                bool can = col.CanOpenDistrictPlot(next, out _);
                openButton.interactable = can;
                openLabel.text = next >= MainGameColony.MaxOpenableDistricts ? "ALL DISTRICTS OPEN" : $"OPEN DISTRICT ({col.DistrictOpenCost} Mat)";

                if (banner.activeSelf != (level > 0)) banner.SetActive(level > 0);
                if (level > 0)
                {
                    bannerText.text = col.DistrictWarningText();
                    bannerImg.color = level == 1 ? new Color(0.45f, 0.34f, 0.05f, 0.9f)
                        : level == 2 ? new Color(0.55f, 0.25f, 0.04f, 0.92f)
                        : new Color(0.55f, 0.06f, 0.05f, 0.94f);
                }
            }
            else if (banner.activeSelf) banner.SetActive(false);

            HandleMarkerClick(col);
            if (Time.unscaledTime >= nextMarkerCheck)
            {
                nextMarkerCheck = Time.unscaledTime + 0.75f;
                RefreshMarkers(false);
            }
        }

        void HandleMarkerClick(MainGameColony col)
        {
            var mouse = Mouse.current;
            var cam = Camera.main;
            if (mouse == null || cam == null || markers.Count == 0) return;
            if (MainGameCampPathToolUI.ModeActive) return;
            if (!mouse.leftButton.wasReleasedThisFrame) return;
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es != null && es.IsPointerOverGameObject()) return;
            int plot = PlotUnderCursor(cam, mouse.position.ReadValue());
            if (plot < 0) return;
            if (col.TryOpenDistrictPlot(plot, out string msg)) RefreshMarkers(true);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(msg);
        }

        /// <summary>Plot marker under the cursor: direct ray hits first, then a forgiving screen-space fallback (HGW-363 style).</summary>
        public int PlotUnderCursor(Camera cam, Vector2 cursor)
        {
            Ray ray = cam.ScreenPointToRay(cursor);
            var hits = Physics.RaycastAll(ray, 5000f, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                var pc = h.collider.GetComponentInParent<MainGameDistrictPlotClick>();
                if (pc != null) return pc.PlotIndex;
                if (h.collider.GetComponentInParent<GameDevTV.RTS.Units.BaseBuilding>() != null) break;
            }
            float best = 22f * Mathf.Clamp(Screen.height / 1080f, 0.6f, 2.5f);
            int bestPlot = -1;
            foreach (var m in markers)
            {
                if (m == null) continue;
                Vector3 sp = cam.WorldToScreenPoint(m.transform.position + Vector3.up * 1.5f);
                if (sp.z <= 0f) continue;
                float d = Vector2.Distance(new Vector2(sp.x, sp.y), cursor);
                if (d < best) { best = d; bestPlot = m.GetComponent<MainGameDistrictPlotClick>().PlotIndex; }
            }
            return bestPlot;
        }

        public Vector3? MarkerWorldPosition(int plot)
        {
            foreach (var m in markers)
                if (m != null && m.GetComponent<MainGameDistrictPlotClick>().PlotIndex == plot) return m.transform.position;
            return null;
        }

        public int MarkerCount => markers.Count;

        void ClearMarkers()
        {
            if (markerRoot != null)
            {
                if (Application.isPlaying) Object.Destroy(markerRoot);
                else Object.DestroyImmediate(markerRoot);
            }
            markerRoot = null;
            markers.Clear();
            markerSig = int.MinValue;
        }

        public void RefreshMarkers(bool force)
        {
            var ctrl = MainGameController.Instance;
            var col = ctrl != null ? ctrl.Colony : null;
            if (col == null || !col.DistrictExpansionUnlocked) { if (markerRoot != null) ClearMarkers(); return; }
            int opened = col.OpenedDistrictsHere;
            int avail = col.DistrictPlotsAvailableCount;
            int camp = col.ActiveCampIndex;
            int sig = ((camp * 397 + opened) * 397 + avail) * 397 + (int)col.CurrentEra;
            if (!force && sig == markerSig && markerRoot != null) return;
            ClearMarkers();
            markerSig = sig;
            if (avail <= opened) return;
            if (!MainGameOrganicDistrictVisuals.TryGetPlotLayout(col, out var centers)) return;

            EnsureMaterials();
            markerRoot = new GameObject("MainGameDistrictPlotMarkers");
            for (int i = 0; i < avail && i < centers.Count; i++)
            {
                if (col.IsDistrictPlotOpen(i)) continue;
                Vector2 c = centers[i];
                float y = ColonyTileGrid.SampleTerrainY(new Vector3(c.x, 0f, c.y));
                if (float.IsNaN(y)) y = 0f;
                // HGW-419: plots in dips / on slopes sat below the terrain rim between them and the camp camera, so the rings
                // and stakes were hidden and only the floating label showed. Seat the marker on the highest ground under its footprint.
                for (int k = 0; k < 16; k++)
                {
                    float a = k / 16f * Mathf.PI * 2f;
                    for (float rr = 3.2f; rr <= 6.4f; rr += 3.2f)
                    {
                        float sy = ColonyTileGrid.SampleTerrainY(new Vector3(c.x + Mathf.Cos(a) * rr, 0f, c.y + Mathf.Sin(a) * rr));
                        if (!float.IsNaN(sy) && sy > y) y = sy;
                    }
                }
                var go = new GameObject($"DistrictPlot_{i}");
                go.transform.SetParent(markerRoot.transform, false);
                go.transform.position = new Vector3(c.x, y + 0.12f, c.y);
                var click = go.AddComponent<MainGameDistrictPlotClick>();
                click.PlotIndex = i;

                // Surveyed expansion zone: glowing amber boundary ring, corner survey stakes with flags, floating label.
                bool next = i == opened;
                var ring = new GameObject("PlotBoundaryRing");
                ring.transform.SetParent(go.transform, false);
                ring.transform.localPosition = new Vector3(0f, 0.25f, 0f);
                var lr = ring.AddComponent<LineRenderer>();
                const int seg = 64;
                lr.useWorldSpace = false;
                lr.loop = true;
                lr.positionCount = seg;
                for (int k = 0; k < seg; k++)
                {
                    float a = k / (float)seg * Mathf.PI * 2f;
                    lr.SetPosition(k, new Vector3(Mathf.Cos(a) * 6.4f, 0f, Mathf.Sin(a) * 6.4f));
                }
                lr.startWidth = lr.endWidth = next ? 1.15f : 0.8f;
                lr.sharedMaterial = next ? ringMat : ringDimMat;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                var pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pad.name = "PlotPad";
                Object.Destroy(pad.GetComponent<Collider>());
                pad.transform.SetParent(go.transform, false);
                pad.transform.localPosition = new Vector3(0f, 0.08f, 0f);
                pad.transform.localScale = new Vector3(12.2f, 0.03f, 12.2f);
                pad.GetComponent<Renderer>().sharedMaterial = next ? plotMat : plotDimMat;

                for (int k = 0; k < 4; k++)
                {
                    float a = Mathf.PI * 0.25f + k * Mathf.PI * 0.5f;
                    var post = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    post.name = "SurveyStake";
                    Object.Destroy(post.GetComponent<Collider>());
                    post.transform.SetParent(go.transform, false);
                    post.transform.localPosition = new Vector3(Mathf.Cos(a) * 6.4f, 4.2f, Mathf.Sin(a) * 6.4f);
                    post.transform.localScale = new Vector3(0.55f, 8.4f, 0.55f);
                    post.GetComponent<Renderer>().sharedMaterial = postMat;

                    var flag = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    flag.name = "SurveyFlag";
                    Object.Destroy(flag.GetComponent<Collider>());
                    flag.transform.SetParent(go.transform, false);
                    flag.transform.localPosition = new Vector3(Mathf.Cos(a) * 6.4f + 1.1f, 7.4f, Mathf.Sin(a) * 6.4f);
                    flag.transform.localScale = new Vector3(2.2f, 1.3f, 0.12f);
                    flag.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                    flag.GetComponent<Renderer>().sharedMaterial = next ? ringMat : ringDimMat;
                }
                var box = go.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 1.25f, 0f);
                box.size = new Vector3(8.5f, 2.5f, 8.5f);

                var labelGo = new GameObject("PlotLabel");
                labelGo.transform.SetParent(go.transform, false);
                labelGo.transform.localPosition = new Vector3(0f, 6.2f, 0f);
                var tmp = labelGo.AddComponent<TextMeshPro>();
                tmp.text = next ? $"<b>OPEN DISTRICT</b>\n<size=70%>click · {col.DistrictOpenCost} Mat</size>" : "<b>DISTRICT PLOT</b>\n<size=70%>opens after the previous</size>";
                tmp.fontSize = 11f;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = next ? new Color(1f, 0.84f, 0.42f, 1f) : new Color(0.85f, 0.85f, 0.85f, 0.9f);
                tmp.rectTransform.sizeDelta = new Vector2(14f, 4f);
                var bb = MainGameBillboardLabel.Ensure(labelGo);
                bb.AnchorToGround = false;
                bb.SetReadability(60f, 1.0f, 2.2f, 6f);
                labelGo.SetActive(next); // only the next openable plot carries a label, so neighbouring plot labels never overlap
                markers.Add(go);
            }
            FrameDistrictPlots();
        }

        int framedCamp = -1;
        /// <summary>
        /// HGW-419: at the default camp zoom the perimeter district plots sit off the left/right edges or under the top HUD.
        /// Pull the camera back once per camp so those plots are in the open view, unless the player already moved the camera.
        /// </summary>
        void FrameDistrictPlots()
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null || markers.Count == 0) return;
            if (framedCamp == col.ActiveCampIndex) return;
            var pi = GameDevTV.RTS.Player.PlayerInput.Instance;
            if (pi == null) return;
            framedCamp = col.ActiveCampIndex;
            if (pi.MainGameTargetZoom < 190f) pi.PlaytestSetZoomDistance(210f);
        }

        Material plotMat, plotDimMat, ringMat, ringDimMat, postMat;

        void EnsureMaterials()
        {
            if (plotMat != null) return;
            plotMat = MakeMat("DistrictPlot_Pad", new Color(1.0f, 0.66f, 0.16f, 0.22f), true);
            plotDimMat = MakeMat("DistrictPlot_PadDim", new Color(0.85f, 0.70f, 0.45f, 0.12f), true);
            ringMat = MakeUnlit("DistrictPlot_Ring", new Color(1.0f, 0.62f, 0.10f, 1f));
            ringDimMat = MakeUnlit("DistrictPlot_RingDim", new Color(0.80f, 0.66f, 0.40f, 1f));
            postMat = MakeMat("DistrictPlot_Stake", new Color(0.95f, 0.55f, 0.12f, 1f), false);
        }

        static Material MakeUnlit(string name, Color c)
        {
            var sh = Shader.Find("HDRP/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            var m = sh != null ? new Material(sh) : TTShader.CreateLit(name);
            m.name = name;
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            return m;
        }

        static Material MakeMat(string name, Color c, bool transparent)
        {
            var m = TTShader.CreateLit(name);
            if (m == null) return null;
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (transparent)
            {
                if (m.HasProperty("_SurfaceType")) m.SetFloat("_SurfaceType", 1f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            return m;
        }
    }
}
