using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    public enum MainGameEventCardKind
    {
        None = 0,
        Hunger = 1,
        Sickness = 2,
        DustStorm = 3,
        ColonistsOnTheWay = 4,
        ScientificDiscovery = 5,
        Breakdown = 6, // breakdown decision events (Brian 2026-12-20)
        // HGW-313 (Brian 2026-12-23): early-warning situation cards that pause the clock WELL BEFORE a crisis.
        PowerWarning = 7,  // ship battery draining / power deficit / Science Lab without power
        OxygenWarning = 8, // breathable oxygen running low
        WaterWarning = 9,  // drinking water (plus spare ice) running low
        HydroponicsWarning = 10, // HGW-318: food stores / food growing heading low before hunger
        WaterReserveSurvey = 11, // Brian 2026-12-24: after the Deep-Core, water reserve running low again -> Survey Team for the next ice
        ImmigrationShuttle = 12, // M81: one-time Corporate Immigration Shuttle beat toward Population 24
        RoundEvent = 13,         // M90: post-Goal-4 continuous real-time round event
        RivalContest = 14,       // M91: rival consortium sector claim warning / contest
        ColonistPetition = 15,   // M92: post-Keep-Playing colonist petition card
        // HGW-342: outpost crises that can fire at ANY founded camp (tagged with the settlement name).
        OutpostRaid = 16,        // rival consortium raid / perimeter sabotage
        OutpostUnrest = 17,      // outpost dissatisfaction / labor unrest
        OutpostHazard = 18,      // life-support / dust-storm equipment emergency
        // HGW-337: rival faction lore + late-era Martian autonomy arc.
        RivalIntroduction = 19,  // first contact: who the rival is and why they clash
        MartianRebellion = 20,   // [SITE] Martian Autonomy Rebellion
        // HGW-344: branching multi-era storyline turning points & diverging follow-ups.
        StoryTurningPoint = 21,  // Martian Chronicle branching story card
        RegolithBurialComplaint = 22, // HGW-357: colonists complain about skipped radiation burial procedure
        CampTrouble = 23, // camp trouble marker with a contract-cancellation deadline
        NarrativeMission = 24, // Age I-V narrative missions, political policy cards & dynamic filler contracts
        CosmicRadiationExposure = 25 // HGW-421: clear situation popup explaining cosmic-ray sickness from unburied shelters
    }

    /// <summary>HGW-313: early-warning situation cards (power / oxygen / water).</summary>
    public static class MainGameEarlyWarnings
    {
        public static bool IsEarlyWarning(MainGameEventCardKind k) =>
            k == MainGameEventCardKind.PowerWarning || k == MainGameEventCardKind.OxygenWarning || k == MainGameEventCardKind.WaterWarning
            || k == MainGameEventCardKind.HydroponicsWarning || k == MainGameEventCardKind.WaterReserveSurvey;
    }

    public enum MainGameEventWindowStyle
    {
        DarkUrgent = 0,
        LightDispatch = 1,
        CelebratoryDiscovery = 2
    }

    [Serializable]
    public class MainGameDecisionWindowEntry
    {
        public int kind;
        public int siteIndex;
        public string siteName = "";
        public int researchId;
        public bool hasDeadline;
        public float deadlineHoursLeft = -1f;
        public int priority; // 0 = urgent crisis, 1 = celebratory discovery, 2 = corporate dispatch
        public int createdWeek;
        /// <summary>Breakdown windows: the broken building's tile at its site (-1 otherwise). Old saves read 0 but are never Breakdown.</summary>
        public int tileIndex = -1;
        /// <summary>Breakdown windows: the building's hex cell, so the tile can be found again if board order changes on load.</summary>
        public bool hasTileCell;
        public int tileCellX;
        public int tileCellY;
        /// <summary>Camp trouble card: identifies the exact trouble record.</summary>
        public int troubleAge;
        public int troubleWave;
        public int troubleProblemId;
        /// <summary>Narrative / political mission id (blank for other card kinds).</summary>
        public string narrativeMissionId = "";

        public MainGameEventCardKind Kind => (MainGameEventCardKind)kind;
        public MainGameResearchId ResearchId => (MainGameResearchId)researchId;

        public MainGameEventWindowStyle Style => Kind switch
        {
            MainGameEventCardKind.ColonistsOnTheWay => MainGameEventWindowStyle.LightDispatch,
            MainGameEventCardKind.ImmigrationShuttle => MainGameEventWindowStyle.LightDispatch,
            MainGameEventCardKind.ColonistPetition => MainGameEventWindowStyle.LightDispatch,
            MainGameEventCardKind.ScientificDiscovery => MainGameEventWindowStyle.CelebratoryDiscovery,
            _ => MainGameEventWindowStyle.DarkUrgent
        };

        public bool IsCrisis =>
            Kind == MainGameEventCardKind.Hunger
            || Kind == MainGameEventCardKind.Sickness
            || Kind == MainGameEventCardKind.DustStorm
            || Kind == MainGameEventCardKind.Breakdown
            || Kind == MainGameEventCardKind.OutpostRaid
            || Kind == MainGameEventCardKind.OutpostUnrest
            || Kind == MainGameEventCardKind.OutpostHazard;

        public MainGameDecisionWindowEntry Clone() => new()
        {
            kind = kind,
            siteIndex = siteIndex,
            siteName = siteName ?? "",
            researchId = researchId,
            hasDeadline = hasDeadline,
            deadlineHoursLeft = deadlineHoursLeft,
            priority = priority,
            createdWeek = createdWeek,
            tileIndex = tileIndex,
            hasTileCell = hasTileCell,
            tileCellX = tileCellX,
            tileCellY = tileCellY,
            troubleAge = troubleAge,
            troubleWave = troubleWave,
            troubleProblemId = troubleProblemId
        };
    }

    [Serializable]
    public class MainGameDecisionCooldownSave
    {
        public int siteIndex;
        public int kind;
        public float hoursLeft;
    }

    [Serializable]
    public class MainGameOutbreakSave
    {
        public int siteIndex;
        public float treatmentHoursLeft;
        public float cooldownHoursLeft;
        public float recoveryAccum;
    }

    public sealed partial class MainGameColony
    {
        // Per-site queues: siteIndex -> pending decision windows (ordered by priority, then least time left).
        readonly Dictionary<int, List<MainGameDecisionWindowEntry>> siteEventQueues = new();
        // Per-site cooldowns (continuous game hours) so deferred/expired windows don't immediately re-pop.
        readonly Dictionary<long, float> siteEventCooldownHours = new();
        // Currently presented window at the active site (saved back into its site queue on camp switch).
        MainGameDecisionWindowEntry openDecisionWindow;
        // Remote site crisis alert keys dismissed for now (does not clear the crisis or pause its deadline).
        readonly HashSet<string> dismissedRemoteCrisisKeys = new();

        float eventEvalAccumHours;
        const float EventEvalIntervalHours = 0.5f;

        // HGW-372 (Brian 2026-12-27: "I was hit with a whole lot of situations all at once."): after a menu Continue,
        // situation cards are paced. The first card may show right away; each later NEW card waits until
        // LoadPacingGapHours of colony time have passed since the previous card closed. Cards already open or queued in
        // the save are never held. Pacing ends LoadPacingWindowHours after the load. Nothing is dropped or disabled.
        public const float LoadPacingGapHours = 6f;
        public const float LoadPacingWindowHours = 72f;
        bool loadPacingActive;
        float loadPacingHoursSinceLoad;
        float loadPacingHoursSinceClose = float.MaxValue;
        int loadPacingShown;
        readonly HashSet<MainGameDecisionWindowEntry> loadPacingSavedEntries = new();
        public bool LoadPacingActive => loadPacingActive;
        public int LoadPacingShown => loadPacingShown;
        const float DeferCooldownHours = 96f;     // 4 colony days before a deferred unresolved crisis re-surfaces
        const float ExpireCooldownHours = 48f;    // 2 colony days after an expired crisis penalty
        const float ActionCooldownHours = 72f;    // 3 colony days grace after player takes a constructive choice

        // Crisis Director (HGW-413): single-crisis pacing & anti-chaining so closing one modal never chains another.
        const float GlobalCrisisDirectorGapHours = 48f;     // 2 colony days breathing room between non-lethal crises
        const float GlobalRealTimeModalGapSeconds = 4f;     // minimum real-time gap after closing any modal
        const float OutbreakPostImmunityHours = 336f;       // 14 colony days recovery/immunity after Outbreak Protocol
        float crisisDirectorCooldownHours;
        float crisisDirectorRealGapUntil;
        readonly Dictionary<int, float> outbreakImmunityHours = new();

        public bool IsCrisisDirectorCoolingDown() =>
            crisisDirectorCooldownHours > 0.01f || Time.unscaledTime < crisisDirectorRealGapUntil;

        public void NoteCrisisDirectorTriggered(float gameHours = GlobalCrisisDirectorGapHours)
        {
            crisisDirectorCooldownHours = Mathf.Max(crisisDirectorCooldownHours, gameHours);
            crisisDirectorRealGapUntil = Mathf.Max(crisisDirectorRealGapUntil, Time.unscaledTime + GlobalRealTimeModalGapSeconds);
        }

        public float OutbreakImmunityHoursLeft(int siteIndex) =>
            outbreakImmunityHours.TryGetValue(siteIndex, out float h) ? Mathf.Max(0f, h) : 0f;

        /// <summary>True while Outbreak Protocol is actively treating or within its 14-day post-treatment recovery immunity window.</summary>
        public bool IsSicknessSuppressedAt(int siteIndex) =>
            OutbreakTreatmentActiveAt(siteIndex) || OutbreakCooldownHoursLeft(siteIndex) > 0.01f || OutbreakImmunityHoursLeft(siteIndex) > 0.01f;

        /// <summary>HGW-416: true when sickness is driven by cosmic-ray exposure in unburied shelters rather than waste buildup.</summary>
        public bool IsRadiationDrivenSickness()
        {
            if (!CosmicRadiationHazardous || UnburiedOccupiedTiles().Count == 0) return false;
            if (WasteRecyclerOfflineCount > 0) return false;
            int wasteNeed = Roster.Count * MainGameData.WastePerColonistPerDay;
            if (WasteCapacityPerDay < wasteNeed) return false;
            if (WasteBacklog >= MainGameData.WasteStorage / 2) return false;
            return true;
        }

        /// <summary>Root-cause hint explaining why sickness risk is building at the active camp.</summary>
        public string SicknessRootCauseHint()
        {
            if (WasteRecyclerOfflineCount > 0)
                return "Root cause: Waste Recycler has no power — restore power to stop waste buildup.";
            int wasteNeed = Roster.Count * MainGameData.WastePerColonistPerDay;
            if (WasteCapacityPerDay < wasteNeed && CountSitesOf(MainGameBuildingId.WasteRecycler) == 0)
                return "Root cause: waste output exceeds recycler capacity — build a Waste Recycler.";
            var sum = GetPowerSummary();
            if (sum != null && (sum.ColonyShortKw > 0 || sum.SplitGridShortKw > 0))
                return $"Root cause: grid is short {Math.Max(sum.ColonyShortKw, sum.SplitGridShortKw)} kW — add power so life support stays online.";
            if (UnburiedOccupiedTiles().Count > 0)
                return "Root cause: unburied shelters are exposing crew to cosmic rays — order regolith burial.";
            return "";
        }

        /// <summary>
        /// Prevention over firefighting (HGW-413): calm early heads-up BEFORE a red crisis triggers,
        /// giving the player time to add power, food, or waste capacity proactively.
        /// </summary>
        public bool TryGetPreventionHeadsUp(out string headsUp)
        {
            if (TryGetProactivePreventionAdvisory(out headsUp)) return true;
            headsUp = "";
            if (ContractCancelled || LivingPlanetWon || Board == null || Roster.Count == 0) return false;
            var sum = GetPowerSummary();
            if (sum != null && sum.ColonySupplyKw > 0 && sum.ColonyShortKw == 0 && !PowerFixAlreadyUnderway())
            {
                int spare = sum.ColonySupplyKw - sum.ColonyLoadKw;
                if (spare >= 0 && spare < 10)
                {
                    var gen = NextGeneratorToSuggest();
                    string genName = gen != MainGameBuildingId.None ? MainGameData.Get(gen).DisplayName : "a generator";
                    headsUp = $"Heads-up: power headroom is tight (+{spare} kW spare). Plan a {genName} before adding more load.";
                    return true;
                }
            }
            int wasteNeed = Roster.Count * MainGameData.WastePerColonistPerDay;
            if (WasteCapacityPerDay < wasteNeed && CountSitesOf(MainGameBuildingId.WasteRecycler) == 0 && ActiveSickCount() == 0)
            {
                headsUp = "Heads-up: crew waste exceeds recycler capacity. Plan a Waste Recycler before sickness starts.";
                return true;
            }
            float foodDays = NetFoodRunwayDays();
            if (foodDays >= EarlyFoodRunwayDays && foodDays <= 18f && !FoodProductionUnderway())
            {
                headsUp = $"Heads-up: food reserves trending down (~{Mathf.RoundToInt(foodDays)}d left). Plan a Solar Greenhouse soon.";
                return true;
            }
            return false;
        }

        static bool IsCrisisDirectorPacedKind(MainGameEventCardKind kind) =>
            kind == MainGameEventCardKind.Sickness
            || kind == MainGameEventCardKind.PowerWarning
            || kind == MainGameEventCardKind.OxygenWarning
            || kind == MainGameEventCardKind.WaterWarning
            || kind == MainGameEventCardKind.HydroponicsWarning
            || kind == MainGameEventCardKind.Breakdown
            || kind == MainGameEventCardKind.RegolithBurialComplaint
            || kind == MainGameEventCardKind.ColonistsOnTheWay
            || kind == MainGameEventCardKind.Hunger;

        public MainGameDecisionWindowEntry OpenDecisionWindow => openDecisionWindow;

        static long CooldownKey(int siteIndex, MainGameEventCardKind kind) => ((long)siteIndex << 16) | (uint)kind;

        static string RemoteAlertKey(MainGameDecisionWindowEntry e) =>
            e == null ? "" : $"{e.siteIndex}:{(int)e.Kind}:{e.createdWeek}";

        List<MainGameDecisionWindowEntry> QueueForSite(int siteIndex)
        {
            if (!siteEventQueues.TryGetValue(siteIndex, out var list))
            {
                list = new List<MainGameDecisionWindowEntry>();
                siteEventQueues[siteIndex] = list;
            }
            return list;
        }

        public string SiteDisplayName(int siteIndex)
        {
            if (siteIndex >= 0 && siteIndex < PlanetSectors.Count)
                return PlanetSectors[siteIndex].Def.Name;
            return "Landing Basin";
        }

        bool IsSiteInhabited(int siteIndex)
        {
            if (siteIndex < 0 || siteIndex >= PlanetSectors.Count) return false;
            var s = PlanetSectors[siteIndex];
            // Founding crews on the way (!Founded) and sites with nobody there raise no windows.
            if (!s.Founded) return false;
            return CampCrewCount(siteIndex) > 0;
        }

        bool IsOnCooldown(int siteIndex, MainGameEventCardKind kind) =>
            siteEventCooldownHours.TryGetValue(CooldownKey(siteIndex, kind), out float h) && h > 0.01f;

        void SetCooldown(int siteIndex, MainGameEventCardKind kind, float hours)
        {
            siteEventCooldownHours[CooldownKey(siteIndex, kind)] = Mathf.Max(0f, hours);
        }

        /// <summary>
        /// Continuous real-time tick called from MainGameTimeLapse alongside AdvancePowerHours.
        /// Deadlines count down smoothly in continuous colony hours at BOTH the active site and all other founded sites.
        /// Nothing pauses when the player is away.
        /// </summary>
        public void AdvanceDecisionWindowHours(double deltaHours)
        {
            if (deltaHours <= 0.0 || ContractCancelled) return;
            float dh = (float)deltaHours;

            TickLoadPacing(dh);
            if (crisisDirectorCooldownHours > 0f)
                crisisDirectorCooldownHours = Mathf.Max(0f, crisisDirectorCooldownHours - dh);
            TickWanderingMonsterDirector(dh);

            // 1. Tick cooldowns continuously across all sites.
            if (siteEventCooldownHours.Count > 0)
            {
                var keys = new List<long>(siteEventCooldownHours.Keys);
                for (int i = 0; i < keys.Count; i++)
                {
                    long k = keys[i];
                    float left = siteEventCooldownHours[k] - dh;
                    if (left <= 0f) siteEventCooldownHours.Remove(k);
                    else siteEventCooldownHours[k] = left;
                }
            }

            // 2. Tick deadlines continuously for ALL sites (active AND non-visited remote sites).
            TickAllSiteDeadlines(dh);
            AdvanceOutbreakProtocolHours(dh);
            AdvanceOutpostCrisisHours(dh); // HGW-342: per founded camp raid / unrest / life-support schedule
            EnsureSiteAgeProblems(); // HGW-387: every founded site gets its Age problem

            // 3. Periodically evaluate crisis & heads-up triggers (active site + inhabited remote sites).
            eventEvalAccumHours += dh;
            if (eventEvalAccumHours >= EventEvalIntervalHours)
            {
                eventEvalAccumHours = 0f;
                EvaluateAllSiteEventTriggers();
            }
        }

        void TickAllSiteDeadlines(float dh)
        {
            // Also tick the open window's live deadline if it's timed (when clock is running).
            if (openDecisionWindow != null && openDecisionWindow.hasDeadline)
            {
                SyncLiveDeadline(openDecisionWindow, dh);
                if (openDecisionWindow.deadlineHoursLeft <= 0f)
                {
                    var expired = openDecisionWindow;
                    openDecisionWindow = null;
                    NoteLoadPacingClosed(); // HGW-372
                    OnDecisionWindowExpired(expired);
                }
            }

            foreach (var kv in siteEventQueues)
            {
                int site = kv.Key;
                var list = kv.Value;
                bool inhabited = IsSiteInhabited(site);
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var e = list[i];
                    if (!inhabited)
                    {
                        list.RemoveAt(i);
                        continue;
                    }
                    if (!e.hasDeadline) continue;
                    SyncLiveDeadline(e, dh);
                    if (e.deadlineHoursLeft <= 0f)
                    {
                        list.RemoveAt(i);
                        OnDecisionWindowExpired(e);
                    }
                }
            }
        }

        void SyncLiveDeadline(MainGameDecisionWindowEntry e, float dh)
        {
            if (e == null || !e.hasDeadline) return;
            // For active-site storm & shuttle windows, stay locked to the exact continuous ETA.
            if (e.siteIndex == ActiveCampIndex)
            {
                if (e.Kind == MainGameEventCardKind.DustStorm && StormLandWeek >= 0 && !DustStormActive)
                {
                    e.deadlineHoursLeft = Mathf.Max(0f, (float)HoursUntilWeekMark(StormLandWeek));
                    return;
                }
                if (e.Kind == MainGameEventCardKind.ColonistsOnTheWay && ShuttleLandWeek >= 0 && !ShuttleLanded)
                {
                    e.deadlineHoursLeft = Mathf.Max(0f, (float)HoursUntilWeekMark(ShuttleLandWeek));
                    return;
                }
            }
            else if (e.Kind == MainGameEventCardKind.DustStorm || e.Kind == MainGameEventCardKind.ColonistsOnTheWay)
            {
                var snap = e.siteIndex >= 0 && e.siteIndex < PlanetSectors.Count ? StoredCampSnapshot(PlanetSectors[e.siteIndex]) : null;
                if (snap?.colony != null)
                {
                    if (e.Kind == MainGameEventCardKind.DustStorm && snap.colony.stormLandWeek >= 0 && !snap.colony.dustStormActive)
                    {
                        e.deadlineHoursLeft = Mathf.Max(0f, (float)HoursUntilWeekMark(snap.colony.stormLandWeek));
                        return;
                    }
                    if (e.Kind == MainGameEventCardKind.ColonistsOnTheWay && snap.colony.shuttleLandWeek >= 0 && !snap.colony.shuttleLanded)
                    {
                        e.deadlineHoursLeft = Mathf.Max(0f, (float)HoursUntilWeekMark(snap.colony.shuttleLandWeek));
                        return;
                    }
                }
            }
            e.deadlineHoursLeft = Mathf.Max(0f, e.deadlineHoursLeft - dh);
        }

        void OnDecisionWindowExpired(MainGameDecisionWindowEntry e)
        {
            if (e == null) return;
            SetCooldown(e.siteIndex, e.Kind, ExpireCooldownHours);
            string site = string.IsNullOrEmpty(e.siteName) ? SiteDisplayName(e.siteIndex) : e.siteName;

            if (AgeEventsOn && IsQuietKind(e.Kind)) { ExpireQuietSide(e); return; }
            if (AgeEventsOn && e.Kind == MainGameEventCardKind.RivalContest)
            {
                if (activeRivalContestSector == e.tileIndex) activeRivalContestSector = -1;
                string left = $"[{e.siteName}] The rival contest ran out. The Helios claim stands.";
                Note(left);
                ToastAgeEventExpired(e, left);
                return;
            }
            if (IsOutpostCrisis(e.Kind))
            {
                ExpireOutpostCrisis(e);
            }
            else if (e.siteIndex == ActiveCampIndex)
            {
                switch (e.Kind)
                {
                    case MainGameEventCardKind.Hunger:
                        Satisfaction = Math.Max(0, Satisfaction - 6);
                        GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote($"{site}: Food shortage went unanswered — morale dropped.");
                        break;
                    case MainGameEventCardKind.Sickness:
                        Satisfaction = Math.Max(0, Satisfaction - 5);
                        GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote($"{site}: Sickness spread while unaddressed — morale dropped.");
                        break;
                    case MainGameEventCardKind.DustStorm:
                        GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote($"{site}: The dust storm arrived.");
                        break;
                    case MainGameEventCardKind.ColonistsOnTheWay:
                        GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote($"{site}: Corporate shuttle arrival window elapsed.");
                        break;
                }
            }
            else if (e.IsCrisis)
            {
                if (e.Kind == MainGameEventCardKind.Hunger) AdjustStoredSatisfaction(e.siteIndex, -6);
                else if (e.Kind == MainGameEventCardKind.Sickness) AdjustStoredSatisfaction(e.siteIndex, -5);
                GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote($"{site}: Unanswered {CrisisShortLabel(e.Kind)} deadline expired.");
            }
        }

        public void EvaluateAllSiteEventTriggers()
        {
            if (ContractCancelled) return;
            BeginPowerSolvePin();
            BeginShortageDaysCache();
            try
            {
            EvaluateActiveSiteTriggers();
            EvaluateRemoteSiteTriggers();
            EvaluateBreakdownTriggers();
            EvaluateEarlyWarningTriggers();
            EvaluateImmigrationShuttleTrigger(); // M81
            EvaluateExterminateSliceTriggers(); // M90/M91/M92
            EvaluateRivalArcTriggers(); // HGW-337: rival first contact + Martian Autonomy rebellion
            EvaluateStorylineTriggers(); // HGW-344: branching multi-era storylines
            EvaluateCosmicRadiationExposureTrigger(); // HGW-421: cosmic-ray sickness situation popup
            EvaluateRegolithBurialTrigger(); // HGW-357: radiation burial complaint
            PruneResolvedWindows();
                    }
            finally { EndShortageDaysCache(); EndPowerSolvePin(); }
}

        void EvaluateActiveSiteTriggers()
        {
            int site = ActiveCampIndex;
            if (!IsSiteInhabited(site)) return;

            // 1. Hunger. HGW-407: counts food being grown. In Ages I-V the shortage warning covers the run-up,
            // so this card is the starvation alert and comes once per starvation.
            float foodDays = HungerFoodDays();
            bool anyHungry = AnyColonistHungry();
            bool starving = anyHungry || (foodDays >= 0f && foodDays < 1f);
            if (TerraformChapterActive && !starving && (foodDays < 0f || foodDays >= 5f)) starvationAlerted.Remove(site);
            bool hungerDue = TerraformChapterActive ? starving && !starvationAlerted.Contains(site) : (foodDays >= 0f && foodDays < 4.0f) || anyHungry;
            if (hungerDue && !HasWindowFor(site, MainGameEventCardKind.Hunger) && !IsOnCooldown(site, MainGameEventCardKind.Hunger))
            {
                if (TerraformChapterActive)
                {
                    starvationAlerted.Add(site);
                    if (geoscapeShortageCamp != ActiveCampIndex) { geoscapeShortageWarned.Clear(); geoscapeShortageCamp = ActiveCampIndex; }
                    geoscapeShortageWarned.Add(GeoscapeShortageKind.Food);
                }
                float deadlineH = Mathf.Clamp(Mathf.Max(1f, foodDays) * 24f, 24f, 96f);
                EnqueueEventWindow(new MainGameDecisionWindowEntry
                {
                    kind = (int)MainGameEventCardKind.Hunger,
                    siteIndex = site,
                    siteName = SiteDisplayName(site),
                    hasDeadline = true,
                    deadlineHoursLeft = deadlineH,
                    priority = 0,
                    createdWeek = Week
                });
            }

            // 2. Sickness: any sick crew, or waste backlog alongside offline/unrepaired life-support.
            // Active-fix suppression: if a Waste Recycler is already under construction and nobody is sick yet, don't nag.
            int sickCount = ActiveSickCount();
            bool repairNeeded = HasPendingRepairSignoffs(out _);
            bool wasteFixBuilding = CountSitesOf(MainGameBuildingId.WasteRecycler) > 0;
            bool sickNow = sickCount > 0 || (!wasteFixBuilding && WasteBacklog >= Math.Max(4, Roster.Count) && repairNeeded);
            if (SicknessEpisodeDue(site, sickNow, sickCount)
                && !HasWindowFor(site, MainGameEventCardKind.Sickness) && !IsOnCooldown(site, MainGameEventCardKind.Sickness)
                && !SicknessHeldByTreatment(site))
            {
                if (TerraformChapterActive) NoteEpisode(MainGameEventCardKind.Sickness, site, sickCount);
                EnqueueEventWindow(new MainGameDecisionWindowEntry
                {
                    kind = (int)MainGameEventCardKind.Sickness,
                    siteIndex = site,
                    siteName = SiteDisplayName(site),
                    hasDeadline = true,
                    deadlineHoursLeft = 96f, // 4 colony days
                    priority = 0,
                    createdWeek = Week
                });
            }

            // 3. The Dust Storm Draws Near: warn at most once per scheduled storm (StormLandWeek), within 21 colony days before landfall.
            if (StormLandWeek < 0) dustStormWarnedWeek = -1;
            if (StormLandWeek >= 0 && !DustStormActive && dustStormWarnedWeek != StormLandWeek)
            {
                float stormHours = (float)HoursUntilWeekMark(StormLandWeek);
                if (stormHours > 0.5f && stormHours <= 21f * 24f
                    && !HasWindowFor(site, MainGameEventCardKind.DustStorm) && !IsOnCooldown(site, MainGameEventCardKind.DustStorm))
                {
                    dustStormWarnedWeek = StormLandWeek;
                    EnqueueEventWindow(new MainGameDecisionWindowEntry
                    {
                        kind = (int)MainGameEventCardKind.DustStorm,
                        siteIndex = site,
                        siteName = SiteDisplayName(site),
                        hasDeadline = true,
                        deadlineHoursLeft = stormHours,
                        priority = 0,
                        createdWeek = Week
                    });
                }
            }

            // 4. Colonists on the Way: lighter heads-up before corporate shuttle lands when beds < goal.
            // HGW-407: wait while beds are being fitted or built, and skip it when those beds cover the goal.
            // HGW-407 pass 2: finishing one Crew Quarters bay used to pop this card in the gap before the next bay.
            // While beds are being added, hold it off for a day after that work ends.
            if (BedsBeingAdded() && ShuttleLandWeek >= 0 && !ShuttleLanded)
                SetCooldown(site, MainGameEventCardKind.ColonistsOnTheWay, Mathf.Max(24f,
                    siteEventCooldownHours.TryGetValue(CooldownKey(site, MainGameEventCardKind.ColonistsOnTheWay), out float held) ? held : 0f));
            if (ShuttleLandWeek >= 0 && !ShuttleLanded && TotalBeds() < MainGameData.BedsGoal && !BedsBeingAdded())
            {
                float shuttleHours = (float)HoursUntilWeekMark(ShuttleLandWeek);
                if (shuttleHours > 0.5f && shuttleHours <= 28f * 24f
                    && OncePerEvent(MainGameEventCardKind.ColonistsOnTheWay, site, ShuttleLandWeek)
                    && !HasWindowFor(site, MainGameEventCardKind.ColonistsOnTheWay) && !IsOnCooldown(site, MainGameEventCardKind.ColonistsOnTheWay))
                {
                    NoteOncePerEvent(MainGameEventCardKind.ColonistsOnTheWay, site, ShuttleLandWeek);
                    EnqueueEventWindow(new MainGameDecisionWindowEntry
                    {
                        kind = (int)MainGameEventCardKind.ColonistsOnTheWay,
                        siteIndex = site,
                        siteName = SiteDisplayName(site),
                        hasDeadline = true,
                        deadlineHoursLeft = shuttleHours,
                        priority = 2,
                        createdWeek = Week
                    });
                }
            }
        }

        // ── HGW-313 (Brian 2026-12-23): early-warning situation cards ─────────────────────────────
        // "Maybe we need to add more situation cards to help the player avoid battery drain issues. They need to be
        // warned well before time." / "The situation cards should block it and players from extreme circumstances."
        public const int EarlyPowerBatteryPercent = 60;     // warn once the ship battery is at or below 60 %
        public const double EarlyPowerHoursLeft = 48.0;     // ... or under 2 colony days of charge left at the current draw
        public const double EarlyOxygenRunwayWeeks = 3.0;   // warn under 3 weeks of breathable oxygen
        public const float EarlyWaterRunwayWeeks = 3.0f;    // warn under 3 weeks of drinking water (tank + spare ice)
        public const float EarlyFoodRunwayDays = 10f;       // HGW-318: hydroponics heads-up under 10 colony days of meals (hunger card at 4)

        /// <summary>Power early warning: battery draining early, a real power deficit, or a finished Science Lab with no power.</summary>
        public bool EarlyPowerWarningActive(out string why)
        {
            why = "";
            if (ContractCancelled) return false;
            int pct = ShipBatteryPercent;
            double h = ShipBatteryHoursLeft();
            bool drawing = ShipBatteryDrawKw() > 0;
            // Active-fix suppression: if new power covering the deficit is already being built/cabled, don't re-pop PowerWarning unless battery is critically empty.
            if (PowerFixAlreadyUnderway() && pct > 5) return false;
            if (drawing && ShipBatteryKwh > 0.0001 && (pct <= EarlyPowerBatteryPercent || (h >= 0 && h < EarlyPowerHoursLeft)))
            {
                why = h >= 0
                    ? $"Ship battery {pct}%, about {FormatEventCountdown((float)h)} left at the current draw."
                    : $"Ship battery {pct}%.";
                return true;
            }
            var sum = GetPowerSummary();
            int labTile = UnpoweredScienceLabTile();
            if (labTile >= 0)
            {
                why = "A Science Lab has no power, so research cannot make progress.";
                return true;
            }
            if (sum != null && (sum.ColonyShortKw > 0 || sum.SplitGridShortKw > 0) && drawing && h >= 0 && h < 72.0)
            {
                why = $"Power deficit of {Math.Max(sum.ColonyShortKw, sum.SplitGridShortKw)} kW; the ship battery has about {FormatEventCountdown((float)h)} left.";
                return true;
            }
            return false;
        }

        public int UnpoweredScienceLabTile()
        {
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                var t = Board.At(i);
                if (t.Building != MainGameBuildingId.ScienceLab || t.Broken) continue;
                if (!IsPowered(i)) return i;
            }
            return -1;
        }

        public bool EarlyOxygenWarningActive()
        {
            if (ContractCancelled || O2Need() <= 0) return false;
            return O2Runway() < EarlyOxygenRunwayWeeks;
        }

        public float DrinkingWaterRunwayWeeks()
        {
            int perIce = Math.Max(1, MainGameData.WaterPerIce);
            int drinkable = Water + Math.Max(0, IceStock - IceReservedForProcessors()) * perIce;
            float weeklyNeed = Math.Max(1, Roster.Count * MainGameData.WaterPerColonistPerWeek);
            return drinkable / weeklyNeed;
        }

        /// <summary>
        /// HGW-318 (Brian 2026-12-24): food is heading low, or the colony grows less than it eats and has no food
        /// production being built, well before the hunger crisis card.
        /// </summary>
        public bool EarlyHydroponicsWarningActive()
        {
            if (ContractCancelled || Roster.Count == 0) return false;
            float days = ActiveFoodRunwayDays();
            if (days < 4.0f || AnyColonistHungry()) return false;
            int weeklyNeed = Math.Max(1, Roster.Count * MainGameData.RationsPerColonistPerDay * (int)MainGameColonyTime.DaysPerWeek);
            bool growingShort = ForecastFoodYield(ignorePower: true) < weeklyNeed; // ignore transient nighttime power dips when checking built food capacity
            if (!growingShort) return days < EarlyFoodRunwayDays;
            if (days < EarlyFoodRunwayDays) return true;
            // Growing short but stores still comfortable: only warn when nothing is being built to grow more.
            if (FoodProductionUnderway()) return false;
            return days < EarlyFoodRunwayDays * 2f;
        }

        bool FoodProductionUnderway()
        {
            if (HydroJobActive) return true;
            foreach (var site in Board.Sites)
                if (site.Id == MainGameBuildingId.Greenhouse) return true;
            return false;
        }

        /// <summary>
        /// Brian 2026-12-24: right after the Deep-Core Mining Laser is built, one situation card says the water reserve is
        /// running low again and offers a Survey Team for the next ice (its ? is now marked). Once per run (saved).
        /// </summary>
        void EvaluateWaterReserveSurveyCard(int site)
        {
            if (WaterReserveSurveyCardOffered) return;
            if (!HasFinishedMaterialsMine() || MainGameStep < 2) return;
            if (SecondIceObjectiveFound || SecondIceDrill() || !SecondIceSurveyOpen) { WaterReserveSurveyCardOffered = true; return; }
            if (MainGamePrologueGlobe.Active && MainGamePrologueGlobe.Scanning(this)) { WaterReserveSurveyCardOffered = true; return; }
            if (HasWindowFor(site, MainGameEventCardKind.WaterReserveSurvey)) return;
            WaterReserveSurveyCardOffered = true;
            EnqueueEventWindow(new MainGameDecisionWindowEntry
            {
                kind = (int)MainGameEventCardKind.WaterReserveSurvey,
                siteIndex = site,
                siteName = SiteDisplayName(site),
                hasDeadline = false,
                deadlineHoursLeft = -1f,
                priority = 1,
                createdWeek = Week
            });
            MainGameController.Instance?.EnsureSecondIceSurveyTarget();
            MainGameIceMarkers.Instance?.EnsureMarkersForActiveObjectives();
        }

        public bool EarlyWaterWarningActive()
        {
            if (ContractCancelled || Roster.Count == 0) return false;
            return DrinkingWaterRunwayWeeks() < EarlyWaterRunwayWeeks;
        }

        /// <summary>HGW-407: days of drinking water left counting what the Command Post and powered aquifers make. -1 = covered.</summary>
        public float NetDrinkingWaterDays()
        {
            int perIce = Math.Max(1, MainGameData.WaterPerIce);
            int need = Roster.Count * MainGameData.WaterPerColonistPerWeek;
            int ice = 0;
            foreach (var t in Board.Tiles)
                if (t.Building == MainGameBuildingId.Aquifer && !t.Broken && IsPowered(t.Index))
                    ice += MainGameData.Get(MainGameBuildingId.Aquifer).IceHarvestPerWeek;
            int spare = Math.Max(0, ice - IceReservedForProcessors());
            int made = MainGameData.CommandPostWaterPerWeek + spare * perIce;
            int drain = need - made;
            if (drain <= 0) return -1f;
            int drinkable = Water + Math.Max(0, IceStock - IceReservedForProcessors()) * perIce;
            return drinkable / (float)drain * 7f;
        }

        /// <summary>HGW-407: the water card only pops when water is really falling and the player can act on it.</summary>
        public bool WaterWarningCardDue()
        {
            if (!EarlyWaterWarningActive()) return false;
            float days = NetDrinkingWaterDays();
            if (days < 0f || days >= EarlyWaterRunwayWeeks * 7f) return false;
            bool urgent = days < 4f;
            if (AquiferUnderConstruction()) return false;
            if (MainGameStep == 0) return urgent;
            if (HasOpenSurveyedAquiferDeposit()) return true;
            if (SecondIceSurveyOpen && !SecondIceObjectiveFound && MainGameStep < MainGameData.MainGameSteps) return true;
            return urgent;
        }

        static readonly MainGameEventCardKind[] AlignedWarningKinds = { MainGameEventCardKind.OxygenWarning, MainGameEventCardKind.WaterWarning, MainGameEventCardKind.HydroponicsWarning };

        void EvaluateEarlyWarningTriggers()
        {
            int site = ActiveCampIndex;
            if (!IsSiteInhabited(site)) return;
            void Offer(MainGameEventCardKind kind, float deadlineHours)
            {
                if (HasWindowFor(site, kind) || IsOnCooldown(site, kind)) return;
                EnqueueEventWindow(new MainGameDecisionWindowEntry
                {
                    kind = (int)kind,
                    siteIndex = site,
                    siteName = SiteDisplayName(site),
                    hasDeadline = deadlineHours > 0f,
                    deadlineHoursLeft = deadlineHours > 0f ? deadlineHours : -1f,
                    priority = 1, // heads-up: after urgent crises, before corporate dispatches
                    createdWeek = Week
                });
            }
            // Brian 2026-12-24 ("Maybe you should combine the two."): the battery-drain early warning is no longer its
            // own card. The single power situation window (Best Power Routing, MainGamePowerAdvisorUI) pops up for it too.

            if (EarlyWarningsAligned)
            {
                // HGW-409: Ages I-V early warnings share the SHORTAGE WARNING's figures and come once per shortage.
                EvaluateWaterReserveSurveyCard(site);
                foreach (var kind in AlignedWarningKinds)
                {
                    if (!AlignedEarlyWarningDue(kind, site)) continue;
                    if (HasWindowFor(site, kind) || IsOnCooldown(site, kind) || GlobeCarriesShortage(kind, site)) continue;
                    if (kind == MainGameEventCardKind.HydroponicsWarning && HasWindowFor(site, MainGameEventCardKind.Hunger)) continue;
                    if (kind == MainGameEventCardKind.WaterWarning && HasWindowFor(site, MainGameEventCardKind.WaterReserveSurvey)) continue;
                    Offer(kind, -1f);
                    NoteAlignedEarlyWarning(kind, site);
                }
                return;
            }
            if (EarlyOxygenWarningActive())
                Offer(MainGameEventCardKind.OxygenWarning, (float)(O2Runway() * 7.0 * 24.0));
            EvaluateWaterReserveSurveyCard(site);
            if (WaterWarningCardDue() && !HasWindowFor(site, MainGameEventCardKind.WaterReserveSurvey))
                Offer(MainGameEventCardKind.WaterWarning, NetDrinkingWaterDays() * 24f);
            // HGW-318: only before the hunger crisis card takes over (under 4 days or anyone hungry).
            if (EarlyHydroponicsWarningActive() && !HasWindowFor(site, MainGameEventCardKind.Hunger))
                Offer(MainGameEventCardKind.HydroponicsWarning, ActiveFoodRunwayDays() * 24f);
        }

        void EvaluateRemoteSiteTriggers()
        {
            if (inLongAdvance && RealtimeClock) KeepOutpostsFed();
            for (int i = 0; i < PlanetSectors.Count; i++)
            {
                if (i == ActiveCampIndex) continue;
                var s = PlanetSectors[i];
                // Founding crews on the way (!Founded) and empty sites (Crew.Count == 0) raise no windows.
                if (!s.Founded || s.Crew.Count <= 0) continue;

                // Remote food shortage: under 4 days of rations for that site's crew, or stalled out of food.
                float remoteFoodDays = RemoteNetFoodDays(s);
                if (TerraformChapterActive && !s.Stalled && (remoteFoodDays < 0f || remoteFoodDays >= 5f)) starvationAlerted.Remove(i);
                if ((s.Stalled || (remoteFoodDays >= 0f && remoteFoodDays < 4.0f))
                    && !(TerraformChapterActive && starvationAlerted.Contains(i))
                    && !HasWindowFor(i, MainGameEventCardKind.Hunger) && !IsOnCooldown(i, MainGameEventCardKind.Hunger))
                {
                    if (TerraformChapterActive) starvationAlerted.Add(i);
                    float deadlineH = Mathf.Clamp(Mathf.Max(1f, remoteFoodDays) * 24f, 24f, 96f);
                    EnqueueEventWindow(new MainGameDecisionWindowEntry
                    {
                        kind = (int)MainGameEventCardKind.Hunger,
                        siteIndex = i,
                        siteName = s.Def.Name,
                        hasDeadline = true,
                        deadlineHoursLeft = deadlineH,
                        priority = 0,
                        createdWeek = Week
                    });
                }

                // Remote sickness (HGW-275): any sick crew at that camp, or its stored waste backlog alongside
                // offline/unrepaired buildings — the same check the camp in view uses.
                // Dust storm / colonists on the way at a stored camp (Brian 2026-12-20: all events fire wherever the player is).
                var rsnap = StoredCampSnapshot(s);
                if (rsnap?.colony != null)
                {
                    var rc = rsnap.colony;
                    if (rc.stormLandWeek >= 0 && !rc.dustStormActive)
                    {
                        float stormHours = (float)HoursUntilWeekMark(rc.stormLandWeek);
                        if (stormHours > 0.5f && stormHours <= 21f * 24f
                            && OncePerEvent(MainGameEventCardKind.DustStorm, i, rc.stormLandWeek)
                            && !HasWindowFor(i, MainGameEventCardKind.DustStorm) && !IsOnCooldown(i, MainGameEventCardKind.DustStorm))
                        {
                            NoteOncePerEvent(MainGameEventCardKind.DustStorm, i, rc.stormLandWeek);
                            EnqueueEventWindow(new MainGameDecisionWindowEntry
                            {
                                kind = (int)MainGameEventCardKind.DustStorm,
                                siteIndex = i,
                                siteName = s.Def.Name,
                                hasDeadline = true,
                                deadlineHoursLeft = stormHours,
                                priority = 0,
                                createdWeek = Week
                            });
                        }
                    }
                    if (rc.shuttleLandWeek >= 0 && !rc.shuttleLanded && StoredBeds(rc, i) < MainGameData.BedsGoal)
                    {
                        float shuttleHours = (float)HoursUntilWeekMark(rc.shuttleLandWeek);
                        if (shuttleHours > 0.5f && shuttleHours <= 28f * 24f
                            && OncePerEvent(MainGameEventCardKind.ColonistsOnTheWay, i, rc.shuttleLandWeek)
                            && !HasWindowFor(i, MainGameEventCardKind.ColonistsOnTheWay) && !IsOnCooldown(i, MainGameEventCardKind.ColonistsOnTheWay))
                        {
                            NoteOncePerEvent(MainGameEventCardKind.ColonistsOnTheWay, i, rc.shuttleLandWeek);
                            EnqueueEventWindow(new MainGameDecisionWindowEntry
                            {
                                kind = (int)MainGameEventCardKind.ColonistsOnTheWay,
                                siteIndex = i,
                                siteName = s.Def.Name,
                                hasDeadline = true,
                                deadlineHoursLeft = shuttleHours,
                                priority = 2,
                                createdWeek = Week
                            });
                        }
                    }
                }

                int remoteSick = RemoteSickCount(s);
                if (SicknessEpisodeDue(i, RemoteSicknessCondition(i), remoteSick)
                    && !HasWindowFor(i, MainGameEventCardKind.Sickness) && !IsOnCooldown(i, MainGameEventCardKind.Sickness)
                    && !SicknessHeldByTreatment(i))
                {
                    if (TerraformChapterActive) NoteEpisode(MainGameEventCardKind.Sickness, i, remoteSick);
                    EnqueueEventWindow(new MainGameDecisionWindowEntry
                    {
                        kind = (int)MainGameEventCardKind.Sickness,
                        siteIndex = i,
                        siteName = s.Def.Name,
                        hasDeadline = true,
                        deadlineHoursLeft = 96f, // 4 colony days
                        priority = 0,
                        createdWeek = Week
                    });
                }
            }
        }

        /// <summary>Sick colonists stored for a camp the player is not viewing.</summary>
        static int RemoteSickCount(MainGamePlanetSector s)
        {
            int n = 0;
            if (s?.Crew == null) return n;
            for (int i = 0; i < s.Crew.Count; i++)
                if (s.Crew[i] != null && s.Crew[i].sickWeeksLeft > 0) n++;
            return n;
        }

        /// <summary>Mirrors the active-camp sickness check for a stored camp: sick crew, or waste backlog with repairs waiting.</summary>
        bool RemoteSicknessCondition(int siteIndex)
        {
            if (siteIndex < 0 || siteIndex >= PlanetSectors.Count) return false;
            var s = PlanetSectors[siteIndex];
            if (RemoteSickCount(s) > 0) return true;
            var snap = StoredCampSnapshot(s);
            if (snap?.colony == null) return false;
            if (snap.colony.wasteBacklog < Math.Max(4, s.Crew.Count)) return false;
            if (snap.colony.tiles == null) return false;
            bool signoffSaved = snap.colony.repairSignoffSaved;
            foreach (var ts in snap.colony.tiles)
            {
                if (ts == null || ts.building == (int)MainGameBuildingId.None) continue;
                if (signoffSaved && ts.repairApproved) continue;
                bool repairable = ts.broken && ts.repairLeft > 0 && ts.brokenBy != (int)MainGameHazard.Flood;
                bool bypassed = ts.bypassed && !ts.broken;
                bool scrammed = ts.scramLeft > 0 && IsReactor((MainGameBuildingId)ts.building);
                if (repairable || bypassed || scrammed) return true;
            }
            return false;
        }

        /// <summary>Called from MainGameTech.ApplyResearchUnlocks whenever a research project finishes.</summary>
        public void EnqueueScientificDiscovery(MainGameResearchId researchId)
        {
            if (researchId == MainGameResearchId.None) return;
            int site = ActiveCampIndex;
            if (!IsSiteInhabited(site)) return;
            // Avoid duplicate discovery windows for the same research id (any site: windows pop wherever the player is).
            if (openDecisionWindow != null && openDecisionWindow.Kind == MainGameEventCardKind.ScientificDiscovery && openDecisionWindow.ResearchId == researchId)
                return;
            foreach (var kv in siteEventQueues)
                for (int i = 0; i < kv.Value.Count; i++)
                    if (kv.Value[i].Kind == MainGameEventCardKind.ScientificDiscovery && kv.Value[i].ResearchId == researchId)
                        return;

            EnqueueEventWindow(new MainGameDecisionWindowEntry
            {
                kind = (int)MainGameEventCardKind.ScientificDiscovery,
                siteIndex = site,
                siteName = SiteDisplayName(site),
                researchId = (int)researchId,
                hasDeadline = false,
                deadlineHoursLeft = -1f,
                priority = 1,
                createdWeek = Week
            });
        }

        /// <summary>HGW-421: explain cosmic-ray sickness from unburied shelters and offer direct burial / medical triage.</summary>
        void EvaluateCosmicRadiationExposureTrigger()
        {
            if (!CosmicRadiationExposureDue()) return;
            int site = ActiveCampIndex;
            if (HasWindowOfKindAnywhere(MainGameEventCardKind.CosmicRadiationExposure)) return;
            if (openDecisionWindow != null && openDecisionWindow.Kind == MainGameEventCardKind.CosmicRadiationExposure) return;
            EnqueueEventWindow(new MainGameDecisionWindowEntry
            {
                kind = (int)MainGameEventCardKind.CosmicRadiationExposure,
                siteIndex = site,
                siteName = SiteDisplayName(site),
                hasDeadline = false,
                priority = 1,
                createdWeek = Week
            });
        }

        /// <summary>HGW-357: colonists complain when the Starship / occupied buildings stay unburied while cosmic rays are hazardous.</summary>
        void EvaluateRegolithBurialTrigger()
        {
            if (!BurialComplaintDue()) return;
            int site = ActiveCampIndex;
            if (HasWindowOfKindAnywhere(MainGameEventCardKind.RegolithBurialComplaint)) return;
            if (openDecisionWindow != null && openDecisionWindow.Kind == MainGameEventCardKind.RegolithBurialComplaint) return;
            if (!BurialCardMayOpen()) return;
            EnqueueEventWindow(new MainGameDecisionWindowEntry
            {
                kind = (int)MainGameEventCardKind.RegolithBurialComplaint,
                siteIndex = site,
                siteName = SiteDisplayName(site),
                hasDeadline = false,
                priority = 2,
                createdWeek = Week
            });
        }

        void EnqueueEventWindow(MainGameDecisionWindowEntry entry)
        {
            if (entry == null) return;
            var q = QueueForSite(entry.siteIndex);
            q.Add(entry);
            SortSiteQueue(q);
        }

        static void SortSiteQueue(List<MainGameDecisionWindowEntry> q)
        {
            q.Sort((a, b) =>
            {
                int p = a.priority.CompareTo(b.priority);
                if (p != 0) return p;
                float da = a.hasDeadline ? a.deadlineHoursLeft : float.MaxValue;
                float db = b.hasDeadline ? b.deadlineHoursLeft : float.MaxValue;
                return da.CompareTo(db);
            });
        }

        bool HasWindowFor(int siteIndex, MainGameEventCardKind kind)
        {
            if (openDecisionWindow != null && openDecisionWindow.siteIndex == siteIndex && openDecisionWindow.Kind == kind)
                return true;
            if (!siteEventQueues.TryGetValue(siteIndex, out var q)) return false;
            for (int i = 0; i < q.Count; i++)
                if (q[i].Kind == kind) return true;
            return false;
        }

        bool IsConditionStillValid(MainGameDecisionWindowEntry e)
        {
            // Camp trouble can cancel the contract at any founded camp, even one without crew present.
            if (e != null && e.Kind == MainGameEventCardKind.CampTrouble)
            {
                var p = CampTroubleForCard(e);
                return !ContractCancelled && p != null && CampTroubleCardDue(p);
            }
            if (e == null || !IsSiteInhabited(e.siteIndex)) return false;
            if (e.Kind == MainGameEventCardKind.ScientificDiscovery) return true;
            if (e.Kind == MainGameEventCardKind.ImmigrationShuttle) return ImmigrationShuttleWindowValid(e);
            if (e.Kind == MainGameEventCardKind.RoundEvent || e.Kind == MainGameEventCardKind.RivalContest || e.Kind == MainGameEventCardKind.ColonistPetition) return ExterminateWindowValid(e);
            if (IsOutpostCrisis(e.Kind)) return OutpostCrisisStillValid(e);
            if (e.Kind == MainGameEventCardKind.RivalIntroduction || e.Kind == MainGameEventCardKind.MartianRebellion) return RivalArcWindowValid(e);
            if (e.Kind == MainGameEventCardKind.StoryTurningPoint) return StoryTurningPointWindowValid(e);
            if (e.Kind == MainGameEventCardKind.NarrativeMission) return NarrativeMissionWindowValid(e);
            if (e.Kind == MainGameEventCardKind.CosmicRadiationExposure) return CosmicRadiationExposureDue();
            if (e.Kind == MainGameEventCardKind.RegolithBurialComplaint) return BurialComplaintDue();
            if (e.Kind == MainGameEventCardKind.Breakdown) return BreakdownStillPending(e);
            // HGW-313 early warnings live at the camp in view only; they close on their own once the problem is fixed.
            if (MainGameEarlyWarnings.IsEarlyWarning(e.Kind))
            {
                if (e.siteIndex != ActiveCampIndex) return false;
                if (EarlyWarningsAligned && ShortageFor(e.Kind) != GeoscapeShortageKind.None)
                    return AlignedEarlyWarningActive(e.Kind)
                        && !(e.Kind == MainGameEventCardKind.HydroponicsWarning && HasWindowFor(e.siteIndex, MainGameEventCardKind.Hunger));
                return e.Kind switch
                {
                    MainGameEventCardKind.PowerWarning => EarlyPowerWarningActive(out _),
                    MainGameEventCardKind.OxygenWarning => EarlyOxygenWarningActive(),
                    MainGameEventCardKind.WaterWarning => WaterWarningCardDue(),
                    MainGameEventCardKind.HydroponicsWarning => EarlyHydroponicsWarningActive() && !HasWindowFor(e.siteIndex, MainGameEventCardKind.Hunger),
                    MainGameEventCardKind.WaterReserveSurvey => !SecondIceObjectiveFound && !SecondIceDrill(),
                    _ => false
                };
            }

            if (e.siteIndex == ActiveCampIndex)
            {
                return e.Kind switch
                {
                    MainGameEventCardKind.Hunger => AnyColonistHungry() || (!FoodProductionUnderway() && HungerFoodDays() >= 0f && HungerFoodDays() < 5.0f),
                    MainGameEventCardKind.Sickness => !SicknessHeldByTreatment(e.siteIndex) && (ActiveSickCount() > 0 || (CountSitesOf(MainGameBuildingId.WasteRecycler) == 0 && WasteBacklog >= Math.Max(4, Roster.Count) && HasPendingRepairSignoffs(out _))),
                    MainGameEventCardKind.DustStorm => StormLandWeek >= 0 && !DustStormActive && HoursUntilWeekMark(StormLandWeek) > 0f,
                    MainGameEventCardKind.ColonistsOnTheWay => ShuttleLandWeek >= 0 && !ShuttleLanded && TotalBeds() < MainGameData.BedsGoal && !BedsBeingAdded(),
                    _ => false
                };
            }
            else
            {
                var s = PlanetSectors[e.siteIndex];
                if (e.Kind == MainGameEventCardKind.Hunger)
                {
                    float left = RemoteNetFoodDays(s);
                    return s.Stalled || (left >= 0f && left < 5.0f);
                }
                if (e.Kind == MainGameEventCardKind.Sickness)
                    return RemoteSicknessCondition(e.siteIndex);
                if (e.Kind == MainGameEventCardKind.DustStorm || e.Kind == MainGameEventCardKind.ColonistsOnTheWay)
                {
                    var snap = StoredCampSnapshot(s);
                    if (snap?.colony == null) return true;
                    if (e.Kind == MainGameEventCardKind.DustStorm)
                        return snap.colony.stormLandWeek >= 0 && !snap.colony.dustStormActive && HoursUntilWeekMark(snap.colony.stormLandWeek) > 0f;
                    return snap.colony.shuttleLandWeek >= 0 && !snap.colony.shuttleLanded && StoredBeds(snap.colony, e.siteIndex) < MainGameData.BedsGoal;
                }
                return true;
            }
        }

        void PruneResolvedWindows()
        {
            foreach (var kv in siteEventQueues)
            {
                var q = kv.Value;
                for (int i = q.Count - 1; i >= 0; i--)
                {
                    // Camp trouble cards are rebuilt from the saved trouble records, so queued copies are not needed.
                    if (q[i] == null || q[i].Kind == MainGameEventCardKind.CampTrouble || !IsConditionStillValid(q[i]))
                        q.RemoveAt(i);
                }
            }
        }

        void TickLoadPacing(float dh)
        {
            if (!loadPacingActive) return;
            loadPacingHoursSinceLoad += dh;
            if (loadPacingHoursSinceClose < float.MaxValue) loadPacingHoursSinceClose += dh;
            if (loadPacingHoursSinceLoad >= LoadPacingWindowHours)
            {
                loadPacingActive = false;
                loadPacingSavedEntries.Clear();
            }
        }

        void BeginLoadPacing()
        {
            loadPacingActive = true;
            loadPacingHoursSinceLoad = 0f;
            loadPacingHoursSinceClose = float.MaxValue;
            loadPacingShown = 0;
            loadPacingSavedEntries.Clear();
            if (openDecisionWindow != null) loadPacingSavedEntries.Add(openDecisionWindow);
            foreach (var kv in siteEventQueues)
                foreach (var e in kv.Value)
                    if (e != null) loadPacingSavedEntries.Add(e);
        }

        /// <summary>HGW-372: true while a newly raised card must wait its turn after a Continue.</summary>
        bool LoadPacingHoldsNewCards =>
            loadPacingActive && loadPacingShown >= 1 && loadPacingHoursSinceClose < LoadPacingGapHours;

        void NoteLoadPacingClosed()
        {
            if (loadPacingActive) loadPacingHoursSinceClose = 0f;
        }

        /// <summary>
        /// Pop the next highest-priority valid decision window across ALL founded camps, if none is open
        /// (Brian 2026-12-20: "All events should go off no matter where the player is focusing their attention.").
        /// Order: priority, then least time left, then the camp in view, then site index.
        /// </summary>
        public MainGameDecisionWindowEntry TryPopNextActiveDecisionWindow()
        {
            var troubleCard = PrepareCampTroubleCard(preemptOther: false);
            if (troubleCard != null) return troubleCard;
            if (openDecisionWindow != null)
            {
                // An open window whose problem was fixed (or whose camp emptied) closes on its own.
                if (IsConditionStillValid(openDecisionWindow)) return openDecisionWindow;
                openDecisionWindow = null;
                NoteLoadPacingClosed(); // HGW-372: closed on its own (problem fixed)
            }
            PruneResolvedWindows();
            int active = ActiveCampIndex;
            List<MainGameDecisionWindowEntry> bestQ = null;
            int bestIdx = -1;
            MainGameDecisionWindowEntry best = null;
            foreach (var kv in siteEventQueues)
            {
                if (!IsSiteInhabited(kv.Key)) continue;
                var q = kv.Value;
                for (int i = 0; i < q.Count; i++)
                {
                    var e = q[i];
                    if (e == null || !IsConditionStillValid(e)) continue;
                    if (heldDecisionWindows.Count > 0 && heldDecisionWindows.TryGetValue(e, out float until))
                    {
                        if (Time.unscaledTime < until) continue;
                        heldDecisionWindows.Remove(e);
                    }
                    if (best == null || ComesBefore(e, best, active)) { best = e; bestQ = q; bestIdx = i; }
                }
            }
            if (best == null) return null;
            bool savedEntry = loadPacingSavedEntries.Contains(best);
            if (!savedEntry && LoadPacingHoldsNewCards) return null; // HGW-372: stays queued until its turn
            // Crisis Director (HGW-413): prevent modal chaining and enforce breathing room between non-lethal crises.
            bool urgentLethal = (best.Kind == MainGameEventCardKind.Hunger && AnyColonistHungry())
                || (best.Kind == MainGameEventCardKind.DustStorm && best.hasDeadline && best.deadlineHoursLeft <= 6f);
            if (!urgentLethal && Time.unscaledTime < crisisDirectorRealGapUntil) return null;
            if (!urgentLethal && IsCrisisDirectorPacedKind(best.Kind) && (crisisDirectorCooldownHours > 0.01f || (TerraformChapterActive && IsWanderingMonsterPeaceActive))) return null;
            bestQ.RemoveAt(bestIdx);
            openDecisionWindow = best;
            if (!urgentLethal && TerraformChapterActive && IsCrisisDirectorPacedKind(best.Kind)) NoteWanderingMonsterEncounter();
            if (loadPacingActive) loadPacingShown++;
            return openDecisionWindow;
        }

        // HGW-407: a card with nothing the player can do yet waits in its queue and is checked again later.
        readonly Dictionary<MainGameDecisionWindowEntry, float> heldDecisionWindows = new();
        public void HoldOpenDecisionWindow(float seconds)
        {
            if (openDecisionWindow == null) return;
            var e = openDecisionWindow;
            openDecisionWindow = null;
            var q = QueueForSite(e.siteIndex);
            q.Add(e);
            SortSiteQueue(q);
            heldDecisionWindows[e] = Time.unscaledTime + seconds;
        }

        static bool ComesBefore(MainGameDecisionWindowEntry a, MainGameDecisionWindowEntry b, int active)
        {
            if (a.priority != b.priority) return a.priority < b.priority;
            float da = a.hasDeadline ? a.deadlineHoursLeft : float.MaxValue;
            float db = b.hasDeadline ? b.deadlineHoursLeft : float.MaxValue;
            if (Mathf.Abs(da - db) > 0.001f) return da < db;
            bool aa = a.siteIndex == active, ba = b.siteIndex == active;
            if (aa != ba) return aa;
            return a.siteIndex < b.siteIndex;
        }

        /// <summary>True when the open decision window belongs to a camp other than the one in view.</summary>
        public bool OpenDecisionWindowIsRemote => openDecisionWindow != null && openDecisionWindow.siteIndex != ActiveCampIndex;

        public void CompleteOpenDecisionWindow(bool deferred)
        {
            if (openDecisionWindow == null) return;
            var e = openDecisionWindow;
            openDecisionWindow = null;
            NoteLoadPacingClosed(); // HGW-372
            NoteCrisisDirectorTriggered(IsCrisisDirectorPacedKind(e.Kind) ? GlobalCrisisDirectorGapHours : 12f);
            // Breakdowns are tracked per building (BreakdownDecided), so no per-kind cooldown that would hide the next breakdown.
            if (e.Kind != MainGameEventCardKind.ScientificDiscovery && e.Kind != MainGameEventCardKind.Breakdown
                && e.Kind != MainGameEventCardKind.CampTrouble)
            {
                float cd = e.Kind == MainGameEventCardKind.ColonistsOnTheWay ? 48f : ActionCooldownHours;
                if (deferred)
                {
                    cd = e.Kind switch
                    {
                        MainGameEventCardKind.DustStorm => 168f,
                        MainGameEventCardKind.RivalContest => 168f,
                        MainGameEventCardKind.PowerWarning => 120f,
                        MainGameEventCardKind.OxygenWarning => 120f,
                        MainGameEventCardKind.WaterWarning => 120f,
                        MainGameEventCardKind.HydroponicsWarning => 120f,
                        MainGameEventCardKind.Hunger => CanStartBuildingCardFromEvent(MainGameBuildingId.Greenhouse, "Greenhouse", out _) ? DeferCooldownHours : 120f,
                        _ => DeferCooldownHours
                    };
                }
                SetCooldown(e.siteIndex, e.Kind, cd);
            }
        }

        /// <summary>
        /// Called before switching camps: any currently open window at the camp being left is saved back to that site's
        /// queue — not lost and not answered — so it is waiting when the player returns.
        /// </summary>
        public void OnBeforeCampSwitch()
        {
            if (openDecisionWindow != null)
            {
                var q = QueueForSite(openDecisionWindow.siteIndex);
                q.Insert(0, openDecisionWindow);
                SortSiteQueue(q);
                openDecisionWindow = null;
            }
        }

        // ── Cross-site alerts & markers (never auto-switches camps) ─────────────────────────

        public bool TryGetMostUrgentRemoteCrisis(out MainGameDecisionWindowEntry crisis)
        {
            crisis = null;
            float bestDeadline = float.MaxValue;
            int bestPriority = int.MaxValue;

            foreach (var kv in siteEventQueues)
            {
                int site = kv.Key;
                if (site == ActiveCampIndex) continue;
                if (!IsSiteInhabited(site)) continue;
                var q = kv.Value;
                for (int i = 0; i < q.Count; i++)
                {
                    var e = q[i];
                    if (!e.IsCrisis) continue;
                    if (dismissedRemoteCrisisKeys.Contains(RemoteAlertKey(e))) continue;
                    float d = e.hasDeadline ? e.deadlineHoursLeft : float.MaxValue;
                    if (e.priority < bestPriority || (e.priority == bestPriority && d < bestDeadline))
                    {
                        bestPriority = e.priority;
                        bestDeadline = d;
                        crisis = e;
                    }
                }
            }
            return crisis != null;
        }

        public void DismissRemoteCrisisAlert(MainGameDecisionWindowEntry crisis)
        {
            if (crisis == null) return;
            dismissedRemoteCrisisKeys.Add(RemoteAlertKey(crisis));
        }

        /// <summary>Short crisis summary for Camp Switcher & Planet Map markers (empty when no crisis at that site).</summary>
        public string GetSiteCrisisMarker(int siteIndex)
        {
            if (!IsSiteInhabited(siteIndex)) return "";
            MainGameDecisionWindowEntry best = null;
            if (openDecisionWindow != null && openDecisionWindow.siteIndex == siteIndex && openDecisionWindow.IsCrisis)
                best = openDecisionWindow;
            if (best == null && siteEventQueues.TryGetValue(siteIndex, out var q))
            {
                for (int i = 0; i < q.Count; i++)
                {
                    if (!q[i].IsCrisis) continue;
                    if (best == null || q[i].priority < best.priority
                        || (q[i].priority == best.priority && q[i].deadlineHoursLeft < best.deadlineHoursLeft))
                        best = q[i];
                }
            }
            if (best == null) return "";
            string label = CrisisShortLabel(best.Kind);
            return best.hasDeadline ? $"{label} ({FormatEventCountdown(best.deadlineHoursLeft)})" : label;
        }

        public bool AnyRemoteSiteHasCrisis(out int siteIndex, out string summary)
        {
            siteIndex = -1;
            summary = "";
            float bestDeadline = float.MaxValue;
            for (int i = 0; i < PlanetSectors.Count; i++)
            {
                if (i == ActiveCampIndex || !IsSiteInhabited(i)) continue;
                if (!siteEventQueues.TryGetValue(i, out var q)) continue;
                for (int j = 0; j < q.Count; j++)
                {
                    var e = q[j];
                    if (!e.IsCrisis) continue;
                    float d = e.hasDeadline ? e.deadlineHoursLeft : float.MaxValue;
                    if (d < bestDeadline)
                    {
                        bestDeadline = d;
                        siteIndex = i;
                        summary = $"{PlanetSectors[i].Def.Name}: {CrisisShortLabel(e.Kind)}";
                    }
                }
            }
            return siteIndex >= 0;
        }

        public static string CrisisShortLabel(MainGameEventCardKind kind) => kind switch
        {
            MainGameEventCardKind.Hunger => "food running low",
            MainGameEventCardKind.Sickness => "sickness spreading",
            MainGameEventCardKind.DustStorm => "dust storm approaching",
            MainGameEventCardKind.ColonistsOnTheWay => "colonists on the way",
            MainGameEventCardKind.Breakdown => "building broken down",
            MainGameEventCardKind.PowerWarning => "ship battery draining",
            MainGameEventCardKind.OxygenWarning => "oxygen running low",
            MainGameEventCardKind.WaterWarning => "water running low",
            MainGameEventCardKind.HydroponicsWarning => "food growing short",
            MainGameEventCardKind.WaterReserveSurvey => "water reserve running low again",
            MainGameEventCardKind.RoundEvent => "round event",
            MainGameEventCardKind.RivalContest => "rival contest",
            MainGameEventCardKind.RivalIntroduction => "Helios Extraction Combine first contact",
            MainGameEventCardKind.MartianRebellion => "Martian Autonomy Rebellion",
            MainGameEventCardKind.StoryTurningPoint => "Martian Chronicle turning point",
            MainGameEventCardKind.NarrativeMission => "colony narrative mission",
            MainGameEventCardKind.CosmicRadiationExposure => "cosmic radiation exposure",
            MainGameEventCardKind.RegolithBurialComplaint => "radiation burial complaint",
            MainGameEventCardKind.CampTrouble => "camp trouble",
            MainGameEventCardKind.ColonistPetition => "colonist petition",
            MainGameEventCardKind.OutpostRaid => "rival sabotage attempt",
            MainGameEventCardKind.OutpostUnrest => "labor unrest",
            MainGameEventCardKind.OutpostHazard => "life-support equipment emergency",
            _ => "colony alert"
        };

        public static string FormatEventCountdown(float hours)
        {
            if (hours <= 0.5f) return "imminent";
            if (hours >= 365f * 24f) return MainGameAgeEventData.Span(hours / 24f);
            if (hours < 24f)
            {
                int h = Mathf.Max(1, Mathf.CeilToInt(hours));
                return h == 1 ? "1 hour" : $"{h} hours";
            }
            int days = Mathf.FloorToInt(hours / 24f);
            int remH = Mathf.FloorToInt(hours - days * 24f);
            if (days >= 2 || remH == 0)
                return days == 1 ? "1 day" : $"{days} days";
            return $"{days}d {remH}h";
        }

        // ── Live Colony Metrics for Event Card Text & Status Bars ───────────────────────────

        public float ActiveFoodRunwayDays()
        {
            int dailyEat = Math.Max(1, Roster.Count * MainGameData.RationsPerColonistPerDay);
            return Rations / (float)dailyEat;
        }

        readonly HashSet<int> starvationAlerted = new();

        /// <summary>HGW-407: days of food left after counting what the camp grows; -1 when growing covers what the crew eats.</summary>
        public float NetFoodRunwayDays()
        {
            if (Roster.Count == 0) return -1f;
            if (Board == null) return ActiveFoodRunwayDays();
            return GeoscapeShortageDays(GeoscapeShortageKind.Food);
        }

        float HungerFoodDays() => TerraformChapterActive ? NetFoodRunwayDays() : ActiveFoodRunwayDays();

        float RemoteNetFoodDays(MainGamePlanetSector s)
        {
            if (!TerraformChapterActive) return s.Rations / (float)Math.Max(1, s.Crew.Count * MainGameData.RationsPerColonistPerDay);
            int eat = Math.Max(1, s.Crew.Count * MainGameData.RationsPerColonistPerDay * DaysPerOldWeek);
            int grown = RemoteWeeklyFoodYield(s);
            return grown >= eat ? -1f : s.Rations / (float)(eat - grown) * DaysPerOldWeek;
        }

        /// <summary>Net food days and whether anyone is hungry at a hunger card's camp.</summary>
        public void DecisionSiteHunger(MainGameDecisionWindowEntry e, out float days, out int hungry)
        {
            hungry = 0;
            if (e != null && e.siteIndex != ActiveCampIndex && e.siteIndex >= 0 && e.siteIndex < PlanetSectors.Count)
            {
                var s = PlanetSectors[e.siteIndex];
                days = RemoteNetFoodDays(s);
                if (s.Stalled) hungry = s.Crew.Count;
                return;
            }
            days = NetFoodRunwayDays();
            foreach (var c in Roster) if (c.Hungry) hungry++;
        }

        public int TargetMealStock() => Math.Max(16, Roster.Count * MainGameData.RationsPerColonistPerDay * 7);

        public bool AnyColonistHungry()
        {
            for (int i = 0; i < Roster.Count; i++)
                if (Roster[i].Hungry) return true;
            return false;
        }

        public int ActiveSickCount()
        {
            int n = 0;
            for (int i = 0; i < Roster.Count; i++)
                if (Roster[i].SickWeeksLeft > 0) n++;
            return n;
        }

        public bool HasPendingRepairSignoffs(out int count)
        {
            count = 0;
            for (int i = 0; i < Board.Tiles.Count; i++)
                if (NeedsRepairSignoff(i)) count++;
            return count > 0;
        }

        /// <summary>Approves repair sign-off for waiting broken buildings so colonists walk out and repair them normally.</summary>
        public int ApproveAllWaitingRepairs(out string summary)
        {
            int approved = 0;
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                if (!NeedsRepairSignoff(i)) continue;
                if (ApproveRepair(i, out _)) approved++;
            }
            summary = approved == 0
                ? "No offline facilities are waiting for repair sign-off."
                : approved == 1 ? "Approved repair sign-off for 1 facility — crew will head out."
                : $"Approved repair sign-off for {approved} facilities — crew will head out.";
            return approved;
        }

        public void GetStormProofPowerSummary(out int stormProofKw, out int demandKw)
        {
            stormProofKw = 0;
            demandKw = 0;
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                var t = Board.At(i);
                if (t.Building == MainGameBuildingId.None || t.Broken) continue;
                if (t.Building == MainGameBuildingId.Kilopower)
                    stormProofKw += MainGameData.KilopowerPowerOutput;
                else if (t.Building == MainGameBuildingId.WindTurbine)
                    stormProofKw += Math.Max(1, MainGameData.Get(MainGameBuildingId.WindTurbine).PowerOutput);
                else if (t.Building == MainGameBuildingId.SmallReactor && t.ScramLeft <= 0)
                    stormProofKw += MainGameData.SmallReactorPowerOutput;
                else if (t.Building == MainGameBuildingId.ColonyReactor && t.ScramLeft <= 0)
                    stormProofKw += MainGameData.ColonyReactorPowerOutput;

                int use = MainGameData.PowerLoadKw(t.Building);
                if (use > 0) demandKw += use;
            }
            // HGW-407: count ship rooms and everything still being built, so the storm check matches the real load.
            foreach (var s in Board.Sites)
            {
                if (s == null) continue;
                if (s.Id == MainGameBuildingId.Kilopower) stormProofKw += MainGameData.KilopowerPowerOutput;
                else if (s.Id == MainGameBuildingId.WindTurbine) stormProofKw += Math.Max(1, MainGameData.Get(MainGameBuildingId.WindTurbine).PowerOutput);
                int use = MainGameData.PowerLoadKw(s.Id);
                if (use > 0) demandKw += use;
            }
            if (ShipTile() >= 0) demandKw += ShipRoomsKw() + ShipRoomsKwPending();
            if (demandKw <= 0) demandKw = 10;
        }

        /// <summary>
        /// Strict research-lock & hand check for decision-window building card choices.
        /// Research locks NEVER get touched. Returns true ONLY when the card is genuinely unlocked (or in cargo)
        /// AND currently playable from the player's hand.
        /// </summary>
        public bool CanStartBuildingCardFromEvent(MainGameBuildingId id, string cardSearchName, out string reason)
        {
            reason = "";
            // Strict research gate check for research-gated buildings (never bypasses research locks!).
            var reqResearch = RequiredResearchForBuilding(id);
            if (reqResearch != MainGameResearchId.None && !Research.IsUnlocked(reqResearch))
            {
                reason = $"Locked behind {MainGameResearch.DisplayName(reqResearch)} research.";
                return false;
            }
            if (id == MainGameBuildingId.Kilopower)
            {
                if (!KilopowerInCargo)
                {
                    reason = "No Kilopower Unit left in ship cargo.";
                    return false;
                }
            }
            else if (!Unlocked.Contains(id))
            {
                reason = $"{MainGameData.Get(id).DisplayName} card is not unlocked yet.";
                return false;
            }

            // Check that the card is actually in the player's hand right now.
            var deck = GameDevTV.RTS.Player.CardDeckController.Instance;
            if (deck != null)
            {
                int idx = GameDevTV.RTS.UI.Containers.BottomBarActionsUI.FindHandBuildingCard(cardSearchName, id);
                if (idx < 0)
                {
                    reason = $"{MainGameData.Get(id).DisplayName} card is not in your hand right now.";
                    return false;
                }
                var bld = ((GameDevTV.RTS.Player.UnlockBuildingCardSO)deck.Hand[idx]).buildingToUnlock;
                if (GameDevTV.RTS.Environment.BuildingSiteRegistry.IsMineBuilding(bld)
                    && !GameDevTV.RTS.Environment.DiscoverySystem.HasDiscoveredMineDeposit(bld))
                {
                    reason = $"No discovered deposit for {MainGameData.Get(id).DisplayName} yet.";
                    return false;
                }
            }
            // HGW-318 (Brian 2026-12-24): never offer a Water Ice Aquifer from a situation card when there is no open
            // surveyed ice deposit to put it on (e.g. the second ice has not been surveyed yet).
            int matCost = PlacementCost(id);
            int haveMats = GetStock(MainGameResourceId.Minerals);
            if (matCost > 0 && haveMats < matCost)
            {
                reason = $"Need {matCost} Materials (have {haveMats}).";
                return false;
            }
            if (id == MainGameBuildingId.Aquifer && !HasOpenSurveyedAquiferDeposit())
            {
                reason = AquiferUnderConstruction()
                    ? "A Water Ice Aquifer is already being built."
                    : ExtraAquiferHeldByProgression()
                        ? ExtraAquiferHeldReason
                        : "No open surveyed ice deposit yet. Scan the ? pin on the Globe to locate another ice deposit.";
                return false;
            }
            return true;
        }

        public static MainGameResearchId RequiredResearchForBuilding(MainGameBuildingId id)
        {
            foreach (var n in MainGameTechTree.Nodes)
            {
                if (n.Unlocks == null) continue;
                for (int i = 0; i < n.Unlocks.Length; i++)
                    if (n.Unlocks[i] == id) return n.Id;
            }
            return MainGameResearchId.None;
        }

        // ── Save / Load (backward compatible with old saves) ────────────────────────────────

        void CaptureDecisionWindows(MainGameColonySnapshot s)
        {
            CaptureOutbreakProtocol(s);
            CaptureCriticalPathAndWandering(s);
            s.decisionWindows.Clear();
            s.decisionCooldowns.Clear();
            if (openDecisionWindow != null)
                s.decisionWindows.Add(openDecisionWindow.Clone());
            foreach (var kv in siteEventQueues)
            {
                var q = kv.Value;
                for (int i = 0; i < q.Count; i++)
                    s.decisionWindows.Add(q[i].Clone());
            }
            foreach (var kv in siteEventCooldownHours)
            {
                if (kv.Value <= 0.01f) continue;
                s.decisionCooldowns.Add(new MainGameDecisionCooldownSave
                {
                    siteIndex = (int)(kv.Key >> 16),
                    kind = (int)(kv.Key & 0xFFFF),
                    hoursLeft = kv.Value
                });
            }
        }

        void RestoreDecisionWindows(MainGameColonySnapshot s)
        {
            siteEventQueues.Clear();
            siteEventCooldownHours.Clear();
            openDecisionWindow = null;
            dismissedRemoteCrisisKeys.Clear();
            loadPacingActive = false;
            loadPacingSavedEntries.Clear();
            if (s.decisionWindows != null)
            {
                for (int i = 0; i < s.decisionWindows.Count; i++)
                {
                    var e = s.decisionWindows[i];
                    if (e == null || e.Kind == MainGameEventCardKind.None) continue;
                    EnqueueEventWindow(e.Clone());
                }
            }
            if (s.decisionCooldowns != null)
            {
                for (int i = 0; i < s.decisionCooldowns.Count; i++)
                {
                    var cd = s.decisionCooldowns[i];
                    if (cd == null || cd.hoursLeft <= 0.01f) continue;
                    siteEventCooldownHours[CooldownKey(cd.siteIndex, (MainGameEventCardKind)cd.kind)] = cd.hoursLeft;
                }
            }
            // HGW-372: pace newly raised situation cards after a menu Continue (not after a camp switch).
            if (MainGameSaveSlots.ContinueLoadIn) BeginLoadPacing();
        }

        static void ShareDecisionWindowsAcrossCamps(MainGameColonySnapshot from, MainGameColonySnapshot to)
        {
            if (from == null || to == null) return;
            to.decisionWindows = new List<MainGameDecisionWindowEntry>();
            if (from.decisionWindows != null)
                for (int i = 0; i < from.decisionWindows.Count; i++)
                    if (from.decisionWindows[i] != null) to.decisionWindows.Add(from.decisionWindows[i].Clone());

            to.outbreakProtocol = new List<MainGameOutbreakSave>();
            if (from.outbreakProtocol != null)
                foreach (var o in from.outbreakProtocol)
                    if (o != null) to.outbreakProtocol.Add(new MainGameOutbreakSave { siteIndex = o.siteIndex, treatmentHoursLeft = o.treatmentHoursLeft, cooldownHoursLeft = o.cooldownHoursLeft, recoveryAccum = o.recoveryAccum });

            to.decisionCooldowns = new List<MainGameDecisionCooldownSave>();
            if (from.decisionCooldowns != null)
                for (int i = 0; i < from.decisionCooldowns.Count; i++)
                    if (from.decisionCooldowns[i] != null)
                        to.decisionCooldowns.Add(new MainGameDecisionCooldownSave
                        {
                            siteIndex = from.decisionCooldowns[i].siteIndex,
                            kind = from.decisionCooldowns[i].kind,
                            hoursLeft = from.decisionCooldowns[i].hoursLeft
                        });
        }
        // ── Breakdown decision events (Brian 2026-12-20, 4:52 PM ET: "Maybe repairs should be events too") ──
        // A building that breaks down raises a decision window at its site with three choices: full repair, jury-rig a
        // bypass (online right away at half output), or leave it offline. Unanswered windows stay queued (no deadline).

        /// <summary>A broken building at the camp in view still waiting for the player's breakdown decision.</summary>
        public bool BreakdownAwaitsDecision(int tile)
        {
            if (!IsRepairableBroken(tile)) return false;
            var t = Board.At(tile);
            return !t.RepairApproved && !t.BreakdownDecided;
        }

        static bool SnapshotTileAwaitsDecision(MainGameTileSave ts, bool signoffSaved) =>
            ts != null && ts.building != (int)MainGameBuildingId.None && ts.broken && ts.repairLeft > 0
            && ts.brokenBy != (int)MainGameHazard.Flood && !ts.breakdownDecided
            && (!signoffSaved || !ts.repairApproved);

        bool SameBreakdownBuilding(MainGameDecisionWindowEntry e, int siteIndex, int tile, bool hasCell, int cx, int cy)
        {
            if (e.Kind != MainGameEventCardKind.Breakdown || e.siteIndex != siteIndex) return false;
            if (hasCell && e.hasTileCell) return e.tileCellX == cx && e.tileCellY == cy;
            return e.tileIndex == tile;
        }

        bool HasBreakdownWindow(int siteIndex, int tile, bool hasCell = false, int cx = 0, int cy = 0)
        {
            if (!hasCell && siteIndex == ActiveCampIndex && breakdownCellOf != null)
            {
                var c = breakdownCellOf(tile);
                if (c.HasValue) { hasCell = true; cx = c.Value.x; cy = c.Value.y; }
            }
            if (openDecisionWindow != null && SameBreakdownBuilding(openDecisionWindow, siteIndex, tile, hasCell, cx, cy)) return true;
            if (!siteEventQueues.TryGetValue(siteIndex, out var q)) return false;
            for (int i = 0; i < q.Count; i++)
                if (SameBreakdownBuilding(q[i], siteIndex, tile, hasCell, cx, cy)) return true;
            return false;
        }

        System.Func<int, UnityEngine.Vector2Int?> breakdownCellOf;
        int dustStormWarnedWeek = -1;
        System.Func<UnityEngine.Vector2Int, int> breakdownTileOf;

        /// <summary>Set by the controller: board index to hex cell and back (board order can change when a camp loads).</summary>
        public void SetBreakdownCellFns(System.Func<int, UnityEngine.Vector2Int?> cellOf, System.Func<UnityEngine.Vector2Int, int> tileOf)
        {
            breakdownCellOf = cellOf;
            breakdownTileOf = tileOf;
        }

        /// <summary>The building's tile on the board in view for a breakdown window (by hex cell when known).</summary>
        public int BreakdownTileNow(MainGameDecisionWindowEntry e)
        {
            if (e == null) return -1;
            if (e.hasTileCell && breakdownTileOf != null)
            {
                int i = breakdownTileOf(new UnityEngine.Vector2Int(e.tileCellX, e.tileCellY));
                if (i >= 0) return i;
            }
            return e.tileIndex;
        }

        void EnqueueBreakdownWindow(int site, int tile, string siteName, bool hasCell = false, int cellX = 0, int cellY = 0)
        {
            if (!hasCell && site == ActiveCampIndex && breakdownCellOf != null)
            {
                var c = breakdownCellOf(tile);
                if (c.HasValue) { hasCell = true; cellX = c.Value.x; cellY = c.Value.y; }
            }
            EnqueueEventWindow(new MainGameDecisionWindowEntry
            {
                hasTileCell = hasCell,
                tileCellX = cellX,
                tileCellY = cellY,
                kind = (int)MainGameEventCardKind.Breakdown,
                siteIndex = site,
                siteName = siteName ?? SiteDisplayName(site),
                tileIndex = tile,
                hasDeadline = false,
                deadlineHoursLeft = -1f,
                priority = 0,
                createdWeek = Week
            });
        }

        /// <summary>Raises breakdown windows for newly broken buildings at the camp in view and at stored camps.</summary>
        void EvaluateBreakdownTriggers()
        {
            int active = ActiveCampIndex;
            if (IsSiteInhabited(active) && !HasWindowFor(active, MainGameEventCardKind.Breakdown))
            {
                for (int i = 0; i < Board.Tiles.Count; i++)
                    if (BreakdownAwaitsDecision(i) && !HasBreakdownWindow(active, i))
                    {
                        EnqueueBreakdownWindow(active, i, SiteDisplayName(active));
                        break; // One breakdown popup at a time; others remain actionable in BUILDINGS OFFLINE.
                    }
            }
            for (int s = 0; s < PlanetSectors.Count; s++)
            {
                if (s == active || !IsSiteInhabited(s)) continue;
                var snap = StoredCampSnapshot(PlanetSectors[s]);
                if (snap?.colony?.tiles == null) continue;
                foreach (var ts in snap.colony.tiles)
                    if (SnapshotTileAwaitsDecision(ts, snap.colony.repairSignoffSaved) && !HasBreakdownWindow(s, ts.index, ts.hasCell, ts.cellX, ts.cellY))
                        EnqueueBreakdownWindow(s, ts.index, PlanetSectors[s].Def.Name, ts.hasCell, ts.cellX, ts.cellY);
            }
        }

        // Globe days re-read every stored camp twice per simulated day. SnapshotJson is replaced with a new
        // string whenever a camp is written, so a reference match is the current parse (same rule as the warming plan).
        static readonly System.Collections.Generic.Dictionary<MainGamePlanetSector, (string json, MainGameGameSnapshot snap)> storedCampParseCache = new();

        static MainGameGameSnapshot StoredCampSnapshot(MainGamePlanetSector sector)
        {
            if (sector == null || string.IsNullOrEmpty(sector.SnapshotJson)) return null;
            if (storedCampParseCache.TryGetValue(sector, out var hit) && ReferenceEquals(hit.json, sector.SnapshotJson))
                return hit.snap;
            try
            {
                var snap = UnityEngine.JsonUtility.FromJson<MainGameGameSnapshot>(sector.SnapshotJson);
                storedCampParseCache[sector] = (sector.SnapshotJson, snap);
                return snap;
            }
            catch (System.Exception) { return null; }
        }

        /// <summary>Building name for a breakdown window (active board, or the stored snapshot of another camp).</summary>
        public string BreakdownBuildingName(MainGameDecisionWindowEntry e)
        {
            if (e == null) return "building";
            if (e.siteIndex == ActiveCampIndex)
            {
                int nt = BreakdownTileNow(e);
                return nt >= 0 && nt < Board.Tiles.Count ? BuildingDisplayName(Board.At(nt)) : "building";
            }
            if (e.siteIndex < 0 || e.siteIndex >= PlanetSectors.Count) return "building";
            var snap = StoredCampSnapshot(PlanetSectors[e.siteIndex]);
            if (snap?.colony?.tiles != null)
                foreach (var ts in snap.colony.tiles)
                    if (ts.index == e.tileIndex && ts.building != 0)
                        return ts.building == (int)MainGameBuildingId.CommandPost ? MainGameOutpostHub.HubName : MainGameData.Get((MainGameBuildingId)ts.building).DisplayName;
            return "building";
        }

        /// <summary>Crew-hours the full repair needs.</summary>
        public int BreakdownRepairHours(MainGameDecisionWindowEntry e)
        {
            if (e == null) return 0;
            if (e.siteIndex == ActiveCampIndex)
            {
                int rt = BreakdownTileNow(e);
                return rt >= 0 && rt < Board.Tiles.Count ? Board.At(rt).RepairLeft : 0;
            }
            if (e.siteIndex < 0 || e.siteIndex >= PlanetSectors.Count) return 0;
            var snap = StoredCampSnapshot(PlanetSectors[e.siteIndex]);
            if (snap?.colony?.tiles != null)
                foreach (var ts in snap.colony.tiles)
                    if (ts.index == e.tileIndex) return ts.repairLeft;
            return 0;
        }

        bool BreakdownStillPending(MainGameDecisionWindowEntry e)
        {
            if (e.siteIndex == ActiveCampIndex) return BreakdownAwaitsDecision(BreakdownTileNow(e));
            if (e.siteIndex < 0 || e.siteIndex >= PlanetSectors.Count) return false;
            var snap = StoredCampSnapshot(PlanetSectors[e.siteIndex]);
            if (snap?.colony?.tiles == null) return false;
            var ts = FindStoredBreakdownTile(snap.colony, e); // by hex cell when known (board order can change on load)
            return SnapshotTileAwaitsDecision(ts, snap.colony.repairSignoffSaved);
        }

        /// <summary>Removes any queued (not open) breakdown window for a building at the camp in view.</summary>
        public void DropBreakdownWindow(int tile)
        {
            int site = ActiveCampIndex;
            if (!siteEventQueues.TryGetValue(site, out var q)) return;
            q.RemoveAll(e => e.Kind == MainGameEventCardKind.Breakdown && BreakdownTileNow(e) == tile);
        }

        void Note(string text) => GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(text);

        /// <summary>Choice 1: approve the normal crew repair.</summary>
        public bool ChooseBreakdownFullRepair(out string message)
        {
            message = "";
            var e = openDecisionWindow;
            if (e == null || e.Kind != MainGameEventCardKind.Breakdown) { message = "No breakdown decision is open."; return false; }
            if (e.siteIndex != ActiveCampIndex) return ChooseRemoteBreakdown(e, 1, out message);
            int tile = BreakdownTileNow(e);
            bool ok = ApproveRepair(tile, out message);
            if (tile >= 0 && tile < Board.Tiles.Count) Board.At(tile).BreakdownDecided = true;
            CompleteOpenDecisionWindow(deferred: false);
            return ok;
        }

        /// <summary>Choice 2: jury-rig a bypass. Online right away at half output, no crew now; full repair later.</summary>
        public bool ChooseBreakdownBypass(out string message)
        {
            message = "";
            var e = openDecisionWindow;
            if (e == null || e.Kind != MainGameEventCardKind.Breakdown) { message = "No breakdown decision is open."; return false; }
            if (e.siteIndex != ActiveCampIndex) return ChooseRemoteBreakdown(e, 2, out message);
            int tile = BreakdownTileNow(e);
            if (!IsRepairableBroken(tile)) { message = "That building is no longer broken."; CompleteOpenDecisionWindow(deferred: false); return false; }
            var t = Board.At(tile);
            string name = BuildingDisplayName(t);
            t.Broken = false;
            t.Bypassed = true;
            t.RepairApproved = false;
            t.BreakdownDecided = true;
            if (t.RepairLeft <= 0) t.RepairLeft = MainGameHazardData.DefaultRepair;
            message = $"JURY-RIGGED: the {name} is back online at 50% output. Right-click it and Approve Full Repair when a crew is free ({t.RepairLeft} crew-hours).";
            CompleteOpenDecisionWindow(deferred: false);
            AssignJobs(null);
            return true;
        }

        /// <summary>Choice 3: leave it offline. No crew assigned; repair later from the building or its alert row.</summary>
        public bool ChooseBreakdownLeaveOffline(out string message)
        {
            message = "";
            var e = openDecisionWindow;
            if (e == null || e.Kind != MainGameEventCardKind.Breakdown) { message = "No breakdown decision is open."; return false; }
            if (e.siteIndex != ActiveCampIndex) return ChooseRemoteBreakdown(e, 3, out message);
            int tile = BreakdownTileNow(e);
            if (tile >= 0 && tile < Board.Tiles.Count)
            {
                var t = Board.At(tile);
                t.BreakdownDecided = true;
                message = $"The {BuildingDisplayName(t)} stays offline. Right-click it and Approve Repair when you want a crew on it.";
            }
            CompleteOpenDecisionWindow(deferred: true);
            return true;
        }

    
        // ── Events across all camps (Brian 2026-12-20: "All events should go off no matter where the player is focusing their attention.") ──
        // Windows from any founded camp pop right away wherever the player is looking, and every choice acts on the
        // window's own camp: the live board when that camp is in view, otherwise its stored snapshot.

        static void StoreCampSnapshot(MainGamePlanetSector sector, MainGameGameSnapshot snap)
        {
            if (sector == null || snap == null) return;
            sector.SnapshotJson = UnityEngine.JsonUtility.ToJson(snap);
        }

        void AdjustStoredSatisfaction(int siteIndex, int delta)
        {
            if (siteIndex < 0 || siteIndex >= PlanetSectors.Count || siteIndex == ActiveCampIndex) return;
            var s = PlanetSectors[siteIndex];
            var snap = StoredCampSnapshot(s);
            if (snap?.colony == null) return;
            snap.colony.satisfaction = Math.Max(0, snap.colony.satisfaction + delta);
            StoreCampSnapshot(s, snap);
        }

        /// <summary>Beds at a stored camp, from its snapshot tiles (broken buildings give none).</summary>
        static int StoredBeds(MainGameColonySnapshot c, int siteIndex)
        {
            if (c?.tiles == null) return 0;
            int beds = 0;
            foreach (var ts in c.tiles)
            {
                if (ts == null || ts.building == (int)MainGameBuildingId.None || ts.broken) continue;
                var b = (MainGameBuildingId)ts.building;
                if (b == MainGameBuildingId.CommandPost)
                {
                    if (siteIndex != 0) continue; // outpost hubs have no Starship bunks counted here
                    int fitted = 0;
                    if (c.crewQuartersState != null)
                        for (int k = 0; k < c.crewQuartersState.Length; k++)
                            if (c.crewQuartersState[k] == (int)MainGameHydroRackState.Complete) fitted++;
                    beds += MainGameData.ShipStartBunks + MainGameData.CrewQuartersBunksPerBay * fitted;
                    continue;
                }
                int n = MainGameData.Get(b).Beds;
                if (b == MainGameBuildingId.Habitat) n += MainGameData.HabitatUpgradeBeds * Math.Max(0, ts.upgradeTier);
                if (ts.bypassed) n = (int)Math.Floor(n * BreakdownBypassOutput);
                beds += n;
            }
            return beds;
        }

        /// <summary>Sick crew and crew size at the window's camp (live roster in view, stored crew otherwise).</summary>
        public void DecisionSiteCrew(MainGameDecisionWindowEntry e, out int sick, out int total)
        {
            sick = 0; total = 0;
            if (e == null) return;
            if (e.siteIndex == ActiveCampIndex)
            {
                sick = ActiveSickCount();
                total = Roster.Count;
                return;
            }
            if (e.siteIndex < 0 || e.siteIndex >= PlanetSectors.Count) return;
            var crew = PlanetSectors[e.siteIndex].Crew;
            total = crew?.Count ?? 0;
            sick = RemoteSickCount(PlanetSectors[e.siteIndex]);
        }

        /// <summary>Rations and meal target at the window's camp.</summary>
        public void DecisionSiteFood(MainGameDecisionWindowEntry e, out int rations, out int target)
        {
            if (e != null && e.siteIndex != ActiveCampIndex && e.siteIndex >= 0 && e.siteIndex < PlanetSectors.Count)
            {
                var s = PlanetSectors[e.siteIndex];
                rations = s.Rations;
                target = Math.Max(16, s.Crew.Count * MainGameData.RationsPerColonistPerDay * 7);
                return;
            }
            rations = Rations;
            target = TargetMealStock();
        }

        static bool SnapshotTileNeedsSignoff(MainGameTileSave ts)
        {
            if (ts == null || ts.building == (int)MainGameBuildingId.None || ts.repairApproved) return false;
            bool repairable = ts.broken && ts.repairLeft > 0 && ts.brokenBy != (int)MainGameHazard.Flood;
            bool bypassed = ts.bypassed && !ts.broken;
            bool scrammed = ts.scramLeft > 0 && IsReactor((MainGameBuildingId)ts.building);
            return repairable || bypassed || scrammed;
        }

        /// <summary>Buildings at the window's camp waiting for repair sign-off.</summary>
        public bool DecisionSitePendingRepairs(MainGameDecisionWindowEntry e, out int count)
        {
            if (e == null || e.siteIndex == ActiveCampIndex) return HasPendingRepairSignoffs(out count);
            count = 0;
            if (e.siteIndex < 0 || e.siteIndex >= PlanetSectors.Count) return false;
            var snap = StoredCampSnapshot(PlanetSectors[e.siteIndex]);
            if (snap?.colony?.tiles == null) return false;
            foreach (var ts in snap.colony.tiles)
                if (SnapshotTileNeedsSignoff(ts)) count++;
            return count > 0;
        }

        /// <summary>Sickness choice "Approve facility repairs" for the window's camp.</summary>
        public int ApproveWaitingRepairsForDecision(MainGameDecisionWindowEntry e, out string summary)
        {
            if (e == null || e.siteIndex == ActiveCampIndex) return ApproveAllWaitingRepairs(out summary);
            int approved = 0;
            var s = e.siteIndex >= 0 && e.siteIndex < PlanetSectors.Count ? PlanetSectors[e.siteIndex] : null;
            var snap = StoredCampSnapshot(s);
            if (snap?.colony?.tiles != null)
            {
                foreach (var ts in snap.colony.tiles)
                {
                    if (!SnapshotTileNeedsSignoff(ts)) continue;
                    ts.repairApproved = true;
                    ts.breakdownDecided = true;
                    approved++;
                }
                if (approved > 0)
                {
                    snap.colony.repairSignoffSaved = true;
                    StoreCampSnapshot(s, snap);
                }
            }
            string site = string.IsNullOrEmpty(e.siteName) ? SiteDisplayName(e.siteIndex) : e.siteName;
            summary = approved == 0
                ? $"No offline facilities at {site} are waiting for repair sign-off."
                : approved == 1 ? $"{site}: approved repair sign-off for 1 facility — crew will head out."
                : $"{site}: approved repair sign-off for {approved} facilities — crew will head out.";
            return approved;
        }

        static MainGameTileSave FindStoredBreakdownTile(MainGameColonySnapshot c, MainGameDecisionWindowEntry e)
        {
            if (c?.tiles == null) return null;
            if (e.hasTileCell)
                foreach (var ts in c.tiles)
                    if (ts != null && ts.hasCell && ts.cellX == e.tileCellX && ts.cellY == e.tileCellY) return ts;
            foreach (var ts in c.tiles)
                if (ts != null && ts.index == e.tileIndex) return ts;
            return null;
        }

        /// <summary>Breakdown choices for a camp not in view, applied to that camp's stored snapshot. choice: 1 full repair, 2 bypass, 3 leave offline.</summary>
        bool ChooseRemoteBreakdown(MainGameDecisionWindowEntry e, int choice, out string message)
        {
            message = "";
            var s = e.siteIndex >= 0 && e.siteIndex < PlanetSectors.Count ? PlanetSectors[e.siteIndex] : null;
            var snap = StoredCampSnapshot(s);
            var ts = snap?.colony != null ? FindStoredBreakdownTile(snap.colony, e) : null;
            string site = string.IsNullOrEmpty(e.siteName) ? SiteDisplayName(e.siteIndex) : e.siteName;
            if (ts == null || ts.building == (int)MainGameBuildingId.None)
            {
                message = $"That building at {site} is no longer there.";
                CompleteOpenDecisionWindow(deferred: false);
                return false;
            }
            string name = ts.building == (int)MainGameBuildingId.CommandPost ? MainGameOutpostHub.HubName : MainGameData.Get((MainGameBuildingId)ts.building).DisplayName;
            bool repairable = ts.broken && ts.repairLeft > 0 && ts.brokenBy != (int)MainGameHazard.Flood;
            bool ok = true;
            bool deferred = false;
            if (choice == 1)
            {
                if (!repairable) { message = $"{site}: the {name} is no longer broken."; ok = false; }
                else if (ts.repairApproved) { message = $"{site}: the {name} repair is already approved."; ok = false; }
                else
                {
                    ts.repairApproved = true;
                    ts.breakdownDecided = true;
                    snap.colony.repairSignoffSaved = true;
                    message = $"{site}: repair approved — an Engineer or Builder will repair the {name} ({ts.repairLeft} crew-hours).";
                }
            }
            else if (choice == 2)
            {
                if (!repairable) { message = $"{site}: the {name} is no longer broken."; ok = false; }
                else
                {
                    ts.broken = false;
                    ts.bypassed = true;
                    ts.repairApproved = false;
                    ts.breakdownDecided = true;
                    if (ts.repairLeft <= 0) ts.repairLeft = MainGameHazardData.DefaultRepair;
                    message = $"{site}: JURY-RIGGED — the {name} is back online at 50% output. Approve Full Repair there later ({ts.repairLeft} crew-hours).";
                }
            }
            else
            {
                ts.breakdownDecided = true;
                deferred = true;
                message = $"{site}: the {name} stays offline. Approve Repair there when you want a crew on it.";
            }
            StoreCampSnapshot(s, snap);
            CompleteOpenDecisionWindow(deferred: deferred);
            return ok;
        }

        // ── Outbreak Protocol (Brian 2026-12-20, approved) ──────────────────────────────────
        // Clickable hand card + Medical Alert choice. Starts continuous real-time treatment at a sick camp: sick crew
        // recover a full week of sickness over 24 colony hours instead of waiting out passive daily recovery.
        // Works for the camp in view and for stored (remote) camps. No research lock is involved.

        public const float OutbreakTreatmentHours = 24f;
        public const float OutbreakCooldownHours = 24f;
        const float OutbreakRecoverySickDays = 7f; // one full sickness (CycleCount(1) = 7 days on the real-time clock)

        readonly Dictionary<int, float> outbreakTreatmentHours = new();
        readonly Dictionary<int, float> outbreakCooldownHours = new();
        readonly Dictionary<int, float> outbreakRecoveryAccum = new();

        /// <summary>HGW-421: Medical Tech treatment speed multiplier at a camp.</summary>
        public float OutbreakMedicalBayMultiplier(int siteIndex) => MedicalTechTier() switch
        {
            3 => 2.50f,
            2 => 1.75f,
            1 => 1.35f,
            _ => 1.00f
        };

        public bool OutbreakTreatmentActiveAt(int siteIndex) =>
            outbreakTreatmentHours.TryGetValue(siteIndex, out float h) && h > 0.01f;

        public float OutbreakTreatmentHoursLeft(int siteIndex) =>
            outbreakTreatmentHours.TryGetValue(siteIndex, out float h) ? Mathf.Max(0f, h) : 0f;

        int SickCountAtSite(int siteIndex)
        {
            if (siteIndex < 0 || siteIndex >= PlanetSectors.Count) return 0;
            return siteIndex == ActiveCampIndex ? ActiveSickCount() : RemoteSickCount(PlanetSectors[siteIndex]);
        }

        /// <summary>Founded, inhabited camps with sick crew (active and remote).</summary>
        public List<int> SickSites()
        {
            var list = new List<int>();
            for (int i = 0; i < PlanetSectors.Count; i++)
                if (IsSiteInhabited(i) && SickCountAtSite(i) > 0) list.Add(i);
            return list;
        }

        /// <summary>Hand card is seated only while at least one sick camp can actually start treatment.</summary>
        public bool WantsOutbreakProtocolCard()
        {
            if (ContractCancelled) return false;
            foreach (int i in SickSites())
                if (OutbreakSiteCanStart(i)) return true;
            return false;
        }

        bool OutbreakSiteCanStart(int siteIndex)
        {
            if (!IsSiteInhabited(siteIndex) || SickCountAtSite(siteIndex) <= 0) return false;
            if (OutbreakTreatmentActiveAt(siteIndex)) return false;
            return !(outbreakCooldownHours.TryGetValue(siteIndex, out float cd) && cd > 0.01f);
        }

        /// <summary>Empty when the protocol can start; siteIndex -1 = any sick camp (hand card).</summary>
        public string WhyCannotStartOutbreakProtocol(int siteIndex = -1)
        {
            if (ContractCancelled) return "The colony is no longer operating.";
            var sick = SickSites();
            if (siteIndex >= 0)
            {
                if (SickCountAtSite(siteIndex) <= 0) return "No sick colonists at " + SiteDisplayName(siteIndex) + ".";
                if (OutbreakTreatmentActiveAt(siteIndex))
                    return "Outbreak Protocol already running at " + SiteDisplayName(siteIndex) + " (" + FormatEventCountdown(OutbreakTreatmentHoursLeft(siteIndex)) + " left).";
                if (!OutbreakSiteCanStart(siteIndex))
                    return "Outbreak Protocol at " + SiteDisplayName(siteIndex) + " is cooling down (" + FormatEventCountdown(outbreakCooldownHours[siteIndex]) + ").";
                return "";
            }
            if (sick.Count == 0) return "No sick colonists at any camp.";
            foreach (int i in sick) if (OutbreakSiteCanStart(i)) return "";
            foreach (int i in sick) if (OutbreakTreatmentActiveAt(i)) return "Outbreak Protocol is already treating the sick crew.";
            return "Outbreak Protocol is cooling down.";
        }

        public string OutbreakProtocolTooltip()
        {
            var sick = SickSites();
            string sites = sick.Count == 0 ? "no sick camps" : string.Join(", ", sick.ConvertAll(i => SiteDisplayName(i) + " (" + SickCountAtSite(i) + " sick)"));
            string why = WhyCannotStartOutbreakProtocol();
            return "Treat sick colonists at every sick camp (" + sites + "). Sick crew recover over 24 colony hours of continuous real time instead of a week. "
                 + "Cooldown 24 h per camp. " + MedicalTechSummaryLine() + (why.Length > 0 ? " " + why : "");
        }

        /// <summary>Starts treatment at one camp (siteIndex >= 0) or at every sick camp that can take it (-1).</summary>
        public bool TryStartOutbreakProtocol(int siteIndex, out string message)
        {
            string why = WhyCannotStartOutbreakProtocol(siteIndex);
            if (why.Length > 0) { message = why; return false; }
            var targets = new List<int>();
            if (siteIndex >= 0) targets.Add(siteIndex);
            else foreach (int i in SickSites()) if (OutbreakSiteCanStart(i)) targets.Add(i);
            var names = new List<string>();
            foreach (int i in targets)
            {
                outbreakTreatmentHours[i] = OutbreakTreatmentHours;
                outbreakRecoveryAccum[i] = 0f;
                outbreakImmunityHours[i] = OutbreakPostImmunityHours;
                names.Add(SiteDisplayName(i));
                CloseSicknessWindowForSite(i);
            }
            if (targets.Count > 0) NoteWanderingMonsterEncounter(OutbreakPostImmunityHours);
            string rootHint = SicknessRootCauseHint();
            message = "OUTBREAK PROTOCOL started at " + string.Join(", ", names)
                + " - sick crew recover over 24 colony hours with 14 days of recovery protection."
                + (rootHint.Length > 0 ? " " + rootHint : "");
            return targets.Count > 0;
        }

        /// <summary>HGW-407/413: no new sickness card while Outbreak Protocol is treating, cooling down, or in its 14-day recovery immunity window.</summary>
        readonly HashSet<int> treatedSick = new();

        bool SicknessHeldByTreatment(int site)
        {
            if (IsSicknessSuppressedAt(site)) return true;
            if (site != ActiveCampIndex || treatedSick.Count == 0) return false;
            int sick = 0;
            foreach (var c in Roster)
            {
                if (c == null) continue;
                if (c.SickWeeksLeft <= 0) { treatedSick.Remove(c.Id); continue; }
                if (!treatedSick.Contains(c.Id)) return false;
                sick++;
            }
            if (sick == 0) treatedSick.Clear();
            return sick > 0;
        }

        void CloseSicknessWindowForSite(int siteIndex)
        {
            if (openDecisionWindow != null && openDecisionWindow.siteIndex == siteIndex && openDecisionWindow.Kind == MainGameEventCardKind.Sickness)
            {
                openDecisionWindow = null;
                NoteLoadPacingClosed(); // HGW-372
                NoteCrisisDirectorTriggered(GlobalCrisisDirectorGapHours);
            }
            if (siteEventQueues.TryGetValue(siteIndex, out var q))
                for (int i = q.Count - 1; i >= 0; i--)
                    if (q[i].Kind == MainGameEventCardKind.Sickness) q.RemoveAt(i);
            SetCooldown(siteIndex, MainGameEventCardKind.Sickness, OutbreakPostImmunityHours);
        }

        void AdvanceOutbreakProtocolHours(float dh)
        {
            if (outbreakImmunityHours.Count > 0)
            {
                foreach (int key in new List<int>(outbreakImmunityHours.Keys))
                {
                    float left = outbreakImmunityHours[key] - dh;
                    if (left <= 0.01f) outbreakImmunityHours.Remove(key);
                    else outbreakImmunityHours[key] = left;
                }
            }
            if (outbreakCooldownHours.Count > 0)
            {
                foreach (int key in new List<int>(outbreakCooldownHours.Keys))
                {
                    float left = outbreakCooldownHours[key] - dh;
                    if (left <= 0.01f) outbreakCooldownHours.Remove(key);
                    else outbreakCooldownHours[key] = left;
                }
            }
            if (outbreakTreatmentHours.Count == 0) return;
            foreach (int site in new List<int>(outbreakTreatmentHours.Keys))
            {
                float left = outbreakTreatmentHours[site];
                float step = Mathf.Min(dh, left);
                float accum = (outbreakRecoveryAccum.TryGetValue(site, out float a) ? a : 0f)
                              + step * (OutbreakRecoverySickDays / OutbreakTreatmentHours) * OutbreakMedicalBayMultiplier(site);
                int whole = Mathf.FloorToInt(accum + 1e-4f);
                left -= dh;
                bool ending = left <= 0.01f;
                if (whole > 0 || ending) ApplyOutbreakRecovery(site, whole, ending);
                accum -= whole;
                if (ending || SickCountAtSite(site) <= 0)
                {
                    outbreakTreatmentHours.Remove(site);
                    outbreakRecoveryAccum.Remove(site);
                    outbreakCooldownHours[site] = OutbreakCooldownHours;
                    outbreakImmunityHours[site] = OutbreakPostImmunityHours;
                    SetCooldown(site, MainGameEventCardKind.Sickness, OutbreakPostImmunityHours);
                    string hint = site == ActiveCampIndex ? SicknessRootCauseHint() : "";
                    GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(SiteDisplayName(site) + ": Outbreak Protocol complete - sick crew recovered (14-day protection active)."
                        + (hint.Length > 0 ? " " + hint : ""));
                }
                else
                {
                    outbreakTreatmentHours[site] = left;
                    outbreakRecoveryAccum[site] = Mathf.Max(0f, accum);
                }
            }
        }

        /// <summary>Removes sick-days from sick crew at a camp; on the last tick anyone with a day or less left recovers.</summary>
        public float OutbreakCooldownHoursLeft(int siteIndex) =>
            outbreakCooldownHours.TryGetValue(siteIndex, out float h) ? Mathf.Max(0f, h) : 0f;

        public bool CanStartOutbreakAt(int siteIndex) => !ContractCancelled && OutbreakSiteCanStart(siteIndex);

        float geoscapeSickFrac;

        /// <summary>HGW-407 pass 5: Outbreak Protocol and sick recovery run on Globe time at their usual rates.</summary>
        void AdvanceGeoscapeSickness(float days)
        {
            float hours = days * 24f;
            float before = OutbreakTreatmentHoursLeft(ActiveCampIndex);
            AdvanceOutbreakProtocolHours(hours);
            // Cooldown starts when treatment ends, even inside one long step.
            if (before > 0f && hours > before && outbreakCooldownHours.ContainsKey(ActiveCampIndex))
            {
                float left = outbreakCooldownHours[ActiveCampIndex] - (hours - before);
                if (left <= 0.01f) outbreakCooldownHours.Remove(ActiveCampIndex);
                else outbreakCooldownHours[ActiveCampIndex] = left;
            }
            if (treatedSick.Count > 0 && ActiveSickCount() == 0) treatedSick.Clear();
            geoscapeSickFrac += RealtimeClock ? days : days / DaysPerOldWeek;
            int whole = Mathf.FloorToInt(geoscapeSickFrac);
            if (whole <= 0) return;
            geoscapeSickFrac -= whole;
            foreach (var c in Roster)
            {
                if (c == null) continue;
                if (c.State != ColonistState.Sick)
                {
                    if (c.SickWeeksLeft > 0) c.SickWeeksLeft = Mathf.Max(0, c.SickWeeksLeft - whole);
                    continue;
                }
                c.SickWeeksLeft = Mathf.Max(0, c.SickWeeksLeft - whole);
                if (c.SickWeeksLeft <= 0) c.TrySetState(ColonistState.Idle, Week);
            }
        }

        void ApplyOutbreakRecovery(int site, int sickDays, bool finishing)
        {
            int sickState = (int)ColonistState.Sick;
            if (site == ActiveCampIndex)
            {
                foreach (var c in Roster)
                {
                    if (c == null || (c.SickWeeksLeft <= 0 && c.State != ColonistState.Sick)) continue;
                    // Completing Outbreak Protocol fully cures all active sick cases at this site.
                    c.SickWeeksLeft = finishing ? 0 : Mathf.Max(0, c.SickWeeksLeft - sickDays);
                    if (c.SickWeeksLeft <= 0 && c.State == ColonistState.Sick) c.TrySetState(ColonistState.Idle, Week);
                }
                return;
            }
            if (site < 0 || site >= PlanetSectors.Count) return;
            var s = PlanetSectors[site];
            if (s.Crew != null)
                foreach (var c in s.Crew)
                {
                    if (c == null || (c.sickWeeksLeft <= 0 && c.state != sickState)) continue;
                    c.sickWeeksLeft = finishing ? 0 : Mathf.Max(0, c.sickWeeksLeft - sickDays);
                    if (c.sickWeeksLeft <= 0 && c.state == sickState) c.state = (int)ColonistState.Idle;
                }
            var snap = StoredCampSnapshot(s);
            if (snap?.colony?.roster != null)
            {
                foreach (var c in snap.colony.roster)
                {
                    if (c == null || (c.sickWeeksLeft <= 0 && c.state != sickState)) continue;
                    c.sickWeeksLeft = finishing ? 0 : Mathf.Max(0, c.sickWeeksLeft - sickDays);
                    if (c.sickWeeksLeft <= 0 && c.state == sickState) c.state = (int)ColonistState.Idle;
                }
                StoreCampSnapshot(s, snap);
            }
        }

        void CaptureOutbreakProtocol(MainGameColonySnapshot s)
        {
            s.outbreakProtocol = new List<MainGameOutbreakSave>();
            var sites = new HashSet<int>(outbreakTreatmentHours.Keys);
            sites.UnionWith(outbreakCooldownHours.Keys);
            foreach (int i in sites)
                s.outbreakProtocol.Add(new MainGameOutbreakSave
                {
                    siteIndex = i,
                    treatmentHoursLeft = OutbreakTreatmentHoursLeft(i),
                    cooldownHoursLeft = outbreakCooldownHours.TryGetValue(i, out float cd) ? cd : 0f,
                    recoveryAccum = outbreakRecoveryAccum.TryGetValue(i, out float a) ? a : 0f
                });
        }

        void RestoreOutbreakProtocol(MainGameColonySnapshot s)
        {
            outbreakTreatmentHours.Clear();
            outbreakCooldownHours.Clear();
            outbreakRecoveryAccum.Clear();
            if (s.outbreakProtocol == null) return;
            foreach (var o in s.outbreakProtocol)
            {
                if (o == null) continue;
                if (o.treatmentHoursLeft > 0.01f)
                {
                    outbreakTreatmentHours[o.siteIndex] = o.treatmentHoursLeft;
                    outbreakRecoveryAccum[o.siteIndex] = Mathf.Max(0f, o.recoveryAccum);
                }
                else if (o.cooldownHoursLeft > 0.01f) outbreakCooldownHours[o.siteIndex] = o.cooldownHoursLeft;
            }
        }
}
}
