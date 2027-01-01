using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;

namespace GameDevTV.RTS.UI
{
    /// <summary>HGW-408 stage 2: the Prologue's Globe. Same controls as Ages I-V, running the Prologue clock.</summary>
    public sealed partial class MainGamePlanetMapUI
    {
        static readonly MainGameTimeLapse.Speed[] PrologueSpeeds =
            { MainGameTimeLapse.Speed.Fastest, MainGameTimeLapse.Speed.Warp, MainGameTimeLapse.Speed.Hyper };

        bool prologueMode;
        bool surveyLaunching;
        float surveyLaunchUntil;
        float nextPrologueCheck;
        int pStep, pSites;
        bool pSearching, pShip, pCable, pMine, pStorm, pShuttle, pFound;
        MainGamePrologueGlobe.Survey pKind;
        int pScrams;
        readonly Dictionary<int, MainGameBuildingId> pSiteIds = new();
        string pShipName = "";
        readonly Dictionary<string, int> pAlerts = new();

        public bool PrologueSurveySelected => selectedAnomalyId == MainGamePrologueGlobe.PinId;
        public RectTransform GuideProloguePin => GuideRegionPin;
        public RectTransform GuideEventBanner => EventBannerVisible && eventBanner != null ? (RectTransform)eventBanner.transform : null;
        public RectTransform GuideEventPrimary => EventBannerVisible && eventPrimaryBtn != null ? (RectTransform)eventPrimaryBtn.transform : null;
        public RectTransform GuideEventResume => EventBannerVisible && eventResumeBtn != null ? (RectTransform)eventResumeBtn.transform : null;
        public MainGameGeoscapeEventKind EventKind => activeGeoscapeEvent.Kind;

        bool lastOvernightBoost;

        static bool IsOvernightRest(MainGameColony c)
        {
            if (c == null) return false;
            var clk = MainGameTimeLapse.Instance;
            return !c.ColonistsWorking || (clk != null && !MainGameWorkday.IsWorkHour(clk.HourOfDay));
        }

        void ShowPrologue(MainGameColony c)
        {
            prologueMode = true;
            lastOvernightBoost = false;
            // HGW-413 Pass 3: default Prologue Advance Time to snappy mid-high speed so multi-day waits feel responsive.
            if (geoscapeSpeedIdx < 1) geoscapeSpeedIdx = 1;
            GameDevTV.RTS.UI.Containers.BuildingContextMenuUI.Instance?.Hide();
            if (GameDevTV.RTS.Player.PlayerInput.PlacementGhostActive) GameDevTV.RTS.Player.PlayerInput.CancelActivePlacement();
            var scan = MainGameDroneScan.Instance;
            if (scan != null && (scan.ScanMode || scan.AwaitingMarkPick)) scan.SetScanMode(false);
            panel.SetActive(true);
            noteText.text = "";
            geoscapeScanning = false;
            surveyLaunching = false;
            activeGeoscapeEvent = default;
            if (eventBanner != null) eventBanner.SetActive(false);
            HideRegionView();
            ResetCleanGlobe();
            prologueTile = -1;
            selectedAnomalyId = MainGamePrologueGlobe.Scanning(c) ? MainGamePrologueGlobe.PinId : "";
            MainGameTimeLapse.Instance?.StopGlobeRun();
            marsGlobe?.FocusSector(0, true);
            MainGameCameraTeach.NoteGlobeOpened();
            RefreshPrologue(c);
            TickPrologueGlobe(c);
            if (MainGamePrologueGlobe.Scanning(c)) OpenRegionView();
        }

        void ClosePrologue()
        {
            HideRegionView();
            prologueTile = -1;
            MainGamePrologueGlobe.ExtraRequested = false;
            prologueMode = false;
            geoscapeScanning = false;
            surveyLaunching = false;
            activeGeoscapeEvent = default;
            selectedAnomalyId = "";
            if (eventBanner != null) eventBanner.SetActive(false);
            if (anomalyCard != null) anomalyCard.SetActive(false);
            panel.SetActive(false);
            regionsTab.gameObject.SetActive(true);
            moreTab.gameObject.SetActive(true);
            MainGameTimeLapse.Instance?.ReleaseGlobe();
            var c = Colony;
            if (c != null) MainGameHUD.Instance?.Refresh(c, true);
            MainGameHUD.Instance?.PresentUpgradeIfPending();
            MainGameController.Instance?.TryCelebrateMainGameVictory();
        }

        void TickPrologueGlobe(MainGameColony c)
        {
            if (marsGlobe == null) return;
            marsGlobe.SetGeoscapeState(geoscapeScanning, GeoscapeSpeedMults[geoscapeSpeedIdx], selectedAnomalyId,
                MainGamePrologueGlobe.Scanning(c) ? MainGamePrologueGlobe.PinId : "");
            marsGlobe.Tick(c, 0);
        }

        MainGameTimeLapse.Speed PrologueSpeed()
        {
            // HGW-413 Pass 3: auto-boost overnight rest hours during an active Globe scan so crew sleep zips straight to morning shift,
            // and keep multi-day Prologue waits snappy (Warp / Hyper).
            if (Colony != null && MainGamePrologueGlobe.Scanning(Colony))
            {
                if (IsOvernightRest(Colony)) return MainGameTimeLapse.Speed.Hyper;
                return geoscapeSpeedIdx == 2 ? MainGameTimeLapse.Speed.Warp : MainGameTimeLapse.Speed.Fastest;
            }
            return geoscapeSpeedIdx == 0 ? MainGameTimeLapse.Speed.Warp : MainGameTimeLapse.Speed.Hyper;
        }

        void StartPrologueTime()
        {
            var c = Colony;
            var clk = MainGameTimeLapse.Instance;
            if (c == null || clk == null || !IsShowing) return;
            if (MainGameDecisionWindowUI.IsOpen || PauseMenuUI.IsOpen) return;
            activeGeoscapeEvent = default;
            if (eventBanner != null) eventBanner.SetActive(false);
            noteText.text = "";
            var kind = MainGamePrologueGlobe.Current(c);
            if (kind != MainGamePrologueGlobe.Survey.None && !MainGamePrologueGlobe.Searching
                && (MainGamePrologueGlobe.Wanted(c) != MainGamePrologueGlobe.Survey.None || kind == MainGamePrologueGlobe.Survey.SecondIce || regionOpen)
                && (!regionOpen || selectedAnomalyId != MainGamePrologueGlobe.PinId)
                && MainGameRegionScan.PrologueAllowed(c).Count > 0)
            {
                if (!regionOpen) OpenRegionView();
                else { noteText.text = "Pick a ? on the map first."; RefreshPrologue(c); }
                return;
            }
            if (kind != MainGamePrologueGlobe.Survey.None && !MainGamePrologueGlobe.Searching
                && (selectedAnomalyId == MainGamePrologueGlobe.PinId || MainGamePrologueGlobe.Wanted(c) != MainGamePrologueGlobe.Survey.None))
            {
                if (!regionOpen) OpenRegionView();
                var allowed = MainGameRegionScan.PrologueAllowed(c);
                int tile = -1;
                foreach (var d in allowed) if (prologueTile >= 0 && d.Has(prologueTile)) tile = prologueTile;
                if (tile < 0 && allowed.Count > 0) tile = allowed[0].Tile;
                // The step's own target stays the exact tile the survey flow has always used.
                if (allowed.Count > 0 && allowed[0].Has(tile)) tile = MainGamePrologueGlobe.TargetTile();
                prologueTile = tile;
                selectedAnomalyId = MainGamePrologueGlobe.PinId;
                if (!MainGamePrologueGlobe.StartSurvey(c, out string why, tile))
                {
                    noteText.text = MainGameUiText.SanitizeForTmp(why);
                    RefreshPrologue(c);
                    return;
                }
                if (!MainGamePrologueGlobe.Searching)
                {
                    surveyLaunching = true;
                    surveyLaunchUntil = Time.unscaledTime + 4f;
                    return;
                }
            }
            RunPrologueClock(c);
        }

        void RunPrologueClock(MainGameColony c)
        {
            if (MainGamePrologueGlobe.Searching) c?.OnPrologueGlobeScanStarted();
            surveyLaunching = false;
            SnapshotPrologue(c);
            geoscapeScanning = true;
            MainGameTimeLapse.Instance.StartGlobeRun(PrologueSpeed());
            RefreshPrologue(c);
        }

        void PausePrologueTime()
        {
            geoscapeScanning = false;
            surveyLaunching = false;
            if (IsShowing) MainGameTimeLapse.Instance?.StopGlobeRun();
            if (IsShowing && Colony != null) RefreshPrologue(Colony);
        }

        void SnapshotPrologue(MainGameColony c)
        {
            pStep = c.MainGameStep;
            pSites = c.Board.Sites.Count;
            pSearching = MainGamePrologueGlobe.Scanning(c);
            pShip = c.ShipJobActive;
            pCable = c.CableJobActive;
            pMine = c.MaterialsMineUnderConstruction;
            pStorm = c.DustStormActive;
            pShuttle = c.ShuttleLanded;
            pKind = MainGamePrologueGlobe.Current(c);
            pFound = SurveyFound(c, pKind);
            pScrams = c.ScramsAwaitingRestartCount();
            SnapshotBuilds(c);
            pAlerts.Clear();
            foreach (var a in c.ForecastAlerts()) pAlerts[a.Key] = a.Severity;
        }

        void SnapshotBuilds(MainGameColony c)
        {
            pSiteIds.Clear();
            foreach (var s in c.Board.Sites) if (s != null) pSiteIds[s.Tile] = s.Id;
            pShipName = c.HydroJobActive ? "Hydroponics Rack" : c.CrewQuartersJobActive ? "Crew Quarters" : "";
        }

        string FinishedBuildName(MainGameColony c)
        {
            var names = new List<string>();
            foreach (var kv in pSiteIds)
            {
                bool still = false;
                foreach (var s in c.Board.Sites) if (s != null && s.Tile == kv.Key) { still = true; break; }
                if (!still && c.Board.At(kv.Key).Building == kv.Value) names.Add(MainGameData.Get(kv.Value).DisplayName);
            }
            if (pMine && !c.MaterialsMineUnderConstruction) names.Add("Deep-Core Mining Laser");
            if (pShip && !c.ShipJobActive && pShipName.Length > 0) names.Add(pShipName);
            if (names.Count == 0) return "Construction finished";
            return names.Count == 1 ? names[0] + " finished" : names[0] + $" and {names.Count - 1} more finished";
        }

        static bool SurveyFound(MainGameColony c, MainGamePrologueGlobe.Survey k) => MainGamePrologueGlobe.Found(c, k);

        void UpdatePrologue(MainGameColony c)
        {
            SyncScramBanner(c);
            var hud = MainGameHUD.Instance;
            // Anything that lives on the camp screen takes the player back there.
            if (!MainGamePrologueGlobe.Active || (hud != null && hud.BriefingPanelBlocking) || MainGameHUD.UpgradeScreenOpen
                || c.HasPendingUpgradeJuncture || c.HasPendingMilestoneCutscene || MainGameMilestoneCutsceneUI.IsOpen
                || MainGameShipView3D.IsOpen || MainGameStarshipInteriorUI.IsOpen || GameDevTV.RTS.Player.PlayerInput.PlacementGhostActive
                || MainGameResearchPickerUI.IsOpen || GameOverUI.AnyVisible)
            {
                ClosePrologue();
                return;
            }
            if (surveyLaunching)
            {
                if (MainGamePrologueGlobe.Searching) RunPrologueClock(c);
                else if (Time.unscaledTime > surveyLaunchUntil)
                {
                    surveyLaunching = false;
                    MainGameDroneScan.Instance?.SetScanMode(false);
                    noteText.text = "The Survey Team can't reach that site from camp.";
                    RefreshPrologue(c);
                }
            }
            if (geoscapeScanning)
            {
                var clk = MainGameTimeLapse.Instance;
                if (MainGameDecisionWindowUI.IsOpen || clk == null || !clk.GlobeRunning) PausePrologueTime();
                else
                {
                    CheckPrologueEvents(c);
                    if (geoscapeScanning && clk.CurrentSpeed != PrologueSpeed()) clk.StartGlobeRun(PrologueSpeed());
                }
            }
            if (Time.unscaledTime >= nextGeoscapeRefreshAt)
            {
                nextGeoscapeRefreshAt = Time.unscaledTime + 0.15f;
                RefreshPrologue(c);
            }
            TickPrologueGlobe(c);
        }

        void CheckPrologueEvents(MainGameColony c)
        {
            bool searching = MainGamePrologueGlobe.Searching;
            int scrams = c.ScramsAwaitingRestartCount();
            if (scrams > pScrams)
            {
                PrologueEvent(MainGameGeoscapeEventKind.CampCrisis, "REACTOR SCRAMMED",
                    MainGameColony.BuildingDisplayName(c.Board.At(c.ScramAwaitingRestart())) + " shut down",
                    "Choose Restart Reactor in the Objective Box to bring its power back.");
                return;
            }
            pScrams = scrams;
            if (pSearching && ((!pFound && SurveyFound(c, pKind)) || !searching))
            {
                bool found = SurveyFound(c, pKind);
                PrologueEvent(MainGameGeoscapeEventKind.ScanComplete, "SCAN COMPLETE",
                    found ? (pKind == MainGamePrologueGlobe.Survey.Minerals ? "Minerals found" : "Ice found") : "Survey finished",
                    NextLine(c));
                return;
            }
            if (!pSearching && !searching && pKind == MainGamePrologueGlobe.Survey.None && MainGamePrologueGlobe.Wanted(c) != MainGamePrologueGlobe.Survey.None)
            {
                PrologueEvent(MainGameGeoscapeEventKind.Milestone, "SCAN READY", MainGamePrologueGlobe.Title(MainGamePrologueGlobe.Wanted(c)), NextLine(c));
                return;
            }
            if (c.MainGameStep != pStep)
            {
                PrologueEvent(MainGameGeoscapeEventKind.Milestone, "STEP COMPLETE", $"Step {c.MainGameStep + 1}", NextLine(c));
                return;
            }
            if (c.Board.Sites.Count < pSites || (pMine && !c.MaterialsMineUnderConstruction) || (pShip && !c.ShipJobActive))
            {
                // HGW-407 pass 6: a side build finishing does not stop time when the player only has to wait.
                if (!MainGameGuideSpotlight.PrologueOnlyWaiting(c))
                {
                    PrologueEvent(MainGameGeoscapeEventKind.ProjectComplete, "BUILD COMPLETE", FinishedBuildName(c), NextLine(c));
                    return;
                }
            }
            if (pCable && !c.CableJobActive && !pSearching && c.Board.Sites.Count == 0 && !c.MaterialsMineUnderConstruction)
            {
                PrologueEvent(MainGameGeoscapeEventKind.ProjectComplete, "POWER CABLED", "The cord crew finished", NextLine(c));
                return;
            }
            if (c.DustStormActive != pStorm)
            {
                PrologueEvent(MainGameGeoscapeEventKind.ColonyCrisis, c.DustStormActive ? "DUST STORM" : "STORM PASSED",
                    c.DustStormActive ? "The dust storm has arrived" : "The dust storm is over", NextLine(c));
                return;
            }
            if (c.ShuttleLanded && !pShuttle)
            {
                PrologueEvent(MainGameGeoscapeEventKind.Milestone, "SHUTTLE LANDED", "The new crew has landed", NextLine(c));
                return;
            }
            pSites = c.Board.Sites.Count; pCable = c.CableJobActive; pShip = c.ShipJobActive; pMine = c.MaterialsMineUnderConstruction;
            SnapshotBuilds(c);
            if (Time.unscaledTime < nextPrologueCheck) return;
            nextPrologueCheck = Time.unscaledTime + 0.25f;
            foreach (var a in c.ForecastAlerts())
            {
                if (pAlerts.TryGetValue(a.Key, out int seen) && a.Severity <= seen) continue;
                pAlerts[a.Key] = a.Severity;
                if (a.Key == "materials") continue;
                PrologueEvent(MainGameGeoscapeEventKind.CampCrisis, "WARNING", "Camp needs attention", a.Text);
                return;
            }
        }

        static string NextLine(MainGameColony c)
        {
            string o = c.ObjectiveText(out _, out _) ?? "";
            o = o.Replace(MainGameGuidance.RunTimeHint, "").Replace(MainGameGuidance.FastForwardHint, "").Trim();
            int cut = o.IndexOf(". ", System.StringComparison.Ordinal);
            if (cut > 20) o = o.Substring(0, cut + 1);
            int paren = o.IndexOf(" (", System.StringComparison.Ordinal);
            if (o.Length > 84 && paren > 20) o = o.Substring(0, paren) + ".";
            return o.Length > 0 ? "Next: " + o : "";
        }

        static string Clip(string s) => s.Length <= 90 ? s : s.Substring(0, s.LastIndexOf(' ', 87) > 40 ? s.LastIndexOf(' ', 87) : 87) + "...";

        void PrologueEvent(MainGameGeoscapeEventKind kind, string header, string title, string detail)
        {
            geoscapeScanning = false;
            MainGameTimeLapse.Instance?.StopGlobeRun();
            bannerScanContext = false;
            activeGeoscapeEvent = new MainGameGeoscapeEvent
            {
                Kind = kind, Header = header, Title = title, Detail = Clip(detail ?? ""), SectorIndex = 0, ActionLabel = "Return to Camp"
            };
            MainGameRegionScan.Invalidate();
            ShowGeoscapeEventBanner(activeGeoscapeEvent);
            if (regionOpen) RefreshRegionView(Colony);
            eventResumeBtnLabel.text = MainGamePrologueGlobe.Scanning(Colony) ? "Continue Scan"
                : MainGamePrologueGlobe.Wanted(Colony) != MainGamePrologueGlobe.Survey.None ? "Find the ?" : "Keep Advancing";
            RefreshPrologue(Colony);
        }

        void RefreshPrologue(MainGameColony c)
        {
            if (c == null || !clean) return;
            projectsTab.gameObject.SetActive(false);
            regionsTab.gameObject.SetActive(false);
            moreTab.gameObject.SetActive(false);
            roverBtn.gameObject.SetActive(false);
            projectsBox.SetActive(false);
            regionsDrawer.SetActive(false);
            moreDrawer.SetActive(false);
            sectorCard.SetActive(false);
            crewPanel.SetActive(false);
            if (geoscapeToast != null) geoscapeToast.SetActive(false);
            if (tiles.Count > 0)
            {
                int q = MainGameRegionScan.PrologueAllowed(c).Count;
                tiles[0].label.text = MainGameUiText.SanitizeForTmp(q > 0
                    ? $"<b>Landing Basin\n<size=80%><color=#FFC73D>{q} ?</color> <color=#8CFFA0>· HOME</color></size></b>"
                    : $"<b>Landing Basin\n<size=75%><color=#8CFFA0>HOME · {c.Colonists} crew</color></size></b>");
                tiles[0].bg.color = new Color(0.06f, 0.22f, 0.20f, 0.96f);
                tiles[0].ring.effectColor = new Color(0.4f, 1f, 0.5f, 0.8f);
                if (claimFrames.Count > 0) claimFrames[0].color = new Color(0f, 0f, 0f, 0f);
                if (rivalBars.Count > 0) rivalBars[0].root.SetActive(false);
                tiles[0].label.margin = Vector4.zero;
            }

            geoscapeBar.SetActive(true);
            var kind = MainGamePrologueGlobe.Current(c);
            bool searching = MainGamePrologueGlobe.Scanning(c);
            bool canScan = kind != MainGamePrologueGlobe.Survey.None && !searching
                && (selectedAnomalyId == MainGamePrologueGlobe.PinId || MainGamePrologueGlobe.Wanted(c) != MainGamePrologueGlobe.Survey.None
                    || kind == MainGamePrologueGlobe.Survey.SecondIce || regionOpen);
            float prog = MainGamePrologueGlobe.Progress01();
            geoscapeClockText.text = MainGameUiText.SanitizeForTmp($"{MainGamePrologueGlobe.ClockText(c)}  ·  {c.GetStock(MainGameResourceId.Minerals)} MAT");
            geoscapeClockText.color = geoscapeScanning ? new Color(0.45f, 1f, 0.75f, 1f) : GGold;
            bool waitingMorning = searching && prog < 0.01f && IsOvernightRest(c);
            if (geoscapeScanning)
            {
                bool wantBoost = searching && IsOvernightRest(c);
                if (wantBoost != lastOvernightBoost)
                {
                    lastOvernightBoost = wantBoost;
                    MainGameTimeLapse.Instance?.StartGlobeRun(PrologueSpeed());
                }
                double eta = MainGamePrologueGlobe.NextJobIn(c, out string job);
                string sub = waitingMorning ? "Waiting for morning shift"
                    : searching ? $"Scanning {Mathf.RoundToInt(prog * 100f)}%"
                    : eta > 0 ? $"{job} in {MainGameColony.SpanText(eta / 3600.0)}" : "Time is running";
                geoscapeScanBtnLabel.text = MainGameUiText.SanitizeForTmp($"PAUSE\n<size=55%>{sub}</size>");
                geoscapeScanBtnImg.color = new Color(0.80f, 0.42f, 0.10f, 1f);
                geoscapeScanBtnLabel.color = Color.white;
            }
            else
            {
                geoscapeScanBtnLabel.text = searching ? "CONTINUE SCAN\n<size=55%>Time runs while scanning</size>"
                    : canScan && !regionOpen ? "ZOOM INTO REGION\n<size=55%>Pick a ? to scan</size>"
                    : canScan && selectedAnomalyId != MainGamePrologueGlobe.PinId ? "PICK A ?\n<size=55%>Then press SCAN</size>"
                    : canScan ? "SCAN\n<size=55%>Time runs while scanning</size>"
                    : "ADVANCE TIME\n<size=55%>Stops when something happens</size>";
                geoscapeScanBtnImg.color = GGold;
                geoscapeScanBtnLabel.color = GInk;
            }
            for (int i = 0; i < 3; i++)
            {
                geoscapeSpeedImgs[i].color = i == geoscapeSpeedIdx ? GGold : GBlue;
                geoscapeSpeedBtns[i].GetComponentInChildren<TextMeshProUGUI>().color = i == geoscapeSpeedIdx ? GInk : Color.white;
            }

            bool ev = activeGeoscapeEvent.HasEvent;
            bool card = kind != MainGamePrologueGlobe.Survey.None && selectedAnomalyId == MainGamePrologueGlobe.PinId && !ev && regionOpen;
            anomalyCard.SetActive(card);
            if (card)
            {
                anomalyHeaderText.text = "? SURVEY SITE · LANDING BASIN";
                anomalyHeaderText.color = new Color(1f, 0.86f, 0.34f, 1f);
                anomalyTitleText.text = MainGamePrologueGlobe.Title(kind);
                anomalyDetailText.text = MainGameUiText.SanitizeForTmp(searching ? MainGameSurveyMission.Instance.ProgressLine() : MainGamePrologueGlobe.Detail(kind));
                anomalyProgressFillRt.anchorMax = new Vector2(prog, 1f);
                anomalyProgressText.text = waitingMorning ? "Waiting for morning shift"
                    : searching ? $"Scanning {Mathf.RoundToInt(prog * 100f)}%" : "Not scanned yet";
                anomalyActionBtnLabel.text = geoscapeScanning ? "PAUSE SCAN" : searching ? "CONTINUE SCAN" : "SCAN";
                anomalyActionBtnImg.color = geoscapeScanning ? new Color(0.76f, 0.46f, 0.12f, 1f) : new Color(0.14f, 0.48f, 0.70f, 1f);
                anomalyCard.transform.SetAsLastSibling();
            }
            string n = noteText.text;
            if (n != shownNote) { shownNote = n; noteUntil = Time.unscaledTime + 8f; }
            bool showNote = !string.IsNullOrEmpty(n) && !ev && Time.unscaledTime < noteUntil;
            globeNoteBg.SetActive(showNote);
            if (showNote) globeNote.text = n;
            if (ev) eventBanner.transform.SetAsLastSibling();
        }
    }
}
