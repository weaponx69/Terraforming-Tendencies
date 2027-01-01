using System;
using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    public enum MainGameGlobeAnomalyType
    {
        SubsurfaceIceAquifer = 0,
        OreVein = 1,
        GeothermalVent = 2,
        RegolithCache = 3,
        LavaTubeCavern = 4
    }

    [Serializable]
    public class MainGameGlobeAnomalySave
    {
        public string id = "";
        public int sectorIndex;
        public int type;
        public string name = "";
        public float latDeg;
        public float lonDeg;
        public float scanDaysTotal = 21f;
        public float scanDaysDone;
        public bool completed;
        public bool unlockedOnBoard;
        public int discoveredYear;
        // HGW-398 scope addition (Brian 2026-12-28): time-limited special Geoscape opportunities
        public bool isTimedOpportunity;
        public float expiresDaysRemaining;
        public bool expired;
        public string rewardSummary = "";
        // HGW-421 (Brian 2026-12-30): XCOM 2 / Zero Company Counter-Mission (Dark Event) fields.
        public bool isCounterMission;
        public int counterCategory; // 0 = Impending Disaster, 1 = Political Flashpoint, 2 = Rival / Colony Threat
        public string counterId = "";
        public string ifIgnoredSummary = "";
        public string ifCounteredSummary = "";
        public string intelBrief = "";

        public MainGameGlobeAnomalyType AnomalyType => (MainGameGlobeAnomalyType)Mathf.Clamp(type, 0, 4);
        public float Progress01 => scanDaysTotal <= 0.01f ? (completed ? 1f : 0f) : Mathf.Clamp01(scanDaysDone / scanDaysTotal);
        public float DaysRemaining => Mathf.Max(0f, scanDaysTotal - scanDaysDone);
        public bool IsActiveOnGlobe => !expired && (!completed || !isTimedOpportunity);
    }

    public enum MainGameGeoscapeEventKind
    {
        None = 0,
        ScanComplete,
        ProjectComplete,
        ResearchComplete,
        SiteAgeProblem,
        CampCrisis,
        Milestone,
        FloodWarning,
        ColonyCrisis,
        EraDeadline,
        LivingPlanet,
        ContractCancelled
    }

    public struct MainGameGeoscapeEvent
    {
        public MainGameGeoscapeEventKind Kind;
        public string Header;
        public string Title;
        public string Detail;
        public int SectorIndex;
        public string ActionLabel;
        public bool HasEvent => Kind != MainGameGeoscapeEventKind.None;
    }

    /// <summary>
    /// HGW-398: XCOM 2-style Geoscape time progression & 3D Mars globe "?" resource scanning.
    /// Time passes continuously on the 3D Mars globe at real uncompressed planetary rates,
    /// advancing orbital/ground scans, planetary projects, research, industry, convoys, and crises,
    /// and auto-pausing on every meaningful event.
    /// </summary>
    public sealed partial class MainGameColony
    {
        readonly List<MainGameGlobeAnomalySave> globeAnomalies = new();
        string activeGlobeScanId = "";
        double geoscapeDayFrac;

        public IReadOnlyList<MainGameGlobeAnomalySave> GlobeAnomalies => globeAnomalies;
        public string ActiveGlobeScanId => activeGlobeScanId;

        // HGW-404 (Brian t2058u): routine Geoscape updates (finished construction, finished planetary project,
        // finished research) no longer auto-pause the globe. They are queued here and shown as non-blocking toasts.
        readonly List<MainGameGeoscapeEvent> geoscapeToasts = new();
        public bool HasGeoscapeToast => geoscapeToasts.Count > 0;
        public bool TryDequeueGeoscapeToast(out MainGameGeoscapeEvent toast)
        {
            toast = default;
            if (geoscapeToasts.Count == 0) return false;
            toast = geoscapeToasts[0];
            geoscapeToasts.RemoveAt(0);
            return true;
        }
        void QueueGeoscapeToast(MainGameGeoscapeEvent toast)
        {
            if (geoscapeToasts.Count >= 4) geoscapeToasts.RemoveAt(0);
            geoscapeToasts.Add(toast);
        }

        public MainGameGlobeAnomalySave ActiveGlobeAnomaly
        {
            get
            {
                if (string.IsNullOrEmpty(activeGlobeScanId)) return null;
                for (int i = 0; i < globeAnomalies.Count; i++)
                {
                    var a = globeAnomalies[i];
                    if (a != null && a.id == activeGlobeScanId && !a.completed && !a.expired) return a;
                }
                return null;
            }
        }

        public MainGameGlobeAnomalySave FindGlobeAnomaly(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < globeAnomalies.Count; i++)
                if (globeAnomalies[i] != null && globeAnomalies[i].id == id) return globeAnomalies[i];
            return null;
        }

        public void SetActiveGlobeScan(string id)
        {
            var a = FindGlobeAnomaly(id);
            activeGlobeScanId = (a != null && !a.completed && !a.expired) ? a.id : "";
        }

        public static string AnomalyShortTag(MainGameGlobeAnomalyType t) => t switch
        {
            MainGameGlobeAnomalyType.SubsurfaceIceAquifer => "ICE",
            MainGameGlobeAnomalyType.OreVein => "ORE",
            MainGameGlobeAnomalyType.GeothermalVent => "GEO",
            MainGameGlobeAnomalyType.RegolithCache => "REG",
            MainGameGlobeAnomalyType.LavaTubeCavern => "TUBE",
            _ => "RES"
        };

        public static string AnomalyResourceLabel(MainGameGlobeAnomalyType t) => t switch
        {
            MainGameGlobeAnomalyType.SubsurfaceIceAquifer => "Subsurface Water Ice",
            MainGameGlobeAnomalyType.OreVein => "Iron & Silicate Ore",
            MainGameGlobeAnomalyType.GeothermalVent => "Geothermal Thermal Vent",
            MainGameGlobeAnomalyType.RegolithCache => "Mineral-Rich Regolith",
            MainGameGlobeAnomalyType.LavaTubeCavern => "Lava Tube Deposit",
            _ => "Resource Deposit"
        };

        public static string AnomalyUnlockBlurb(MainGameGlobeAnomalyType t) => t switch
        {
            MainGameGlobeAnomalyType.SubsurfaceIceAquifer => "Ice Aquifer site unlocked on sector board — ready for a Water Ice Aquifer.",
            MainGameGlobeAnomalyType.OreVein => "Deep ore vein revealed on sector board — ready for a Deep-Core Mining Laser.",
            MainGameGlobeAnomalyType.GeothermalVent => "Geothermal pocket uncovered on sector board — ready for thermal extraction.",
            MainGameGlobeAnomalyType.RegolithCache => "Mineral-rich regolith bed revealed on sector board — ready for mining & processing.",
            MainGameGlobeAnomalyType.LavaTubeCavern => "Subsurface lava tube deposit unlocked on sector board — rich ice & minerals ready to build.",
            _ => "Resource deposit revealed on sector board."
        };

        // Base Martian lat/lon matching MainGameMarsGlobe3D.SectorCoords so anomalies orbit their real sector.
        static readonly (float lat, float lon)[] SectorBaseLatLon =
        {
            ( 18.4f,  77.5f), // 0: Landing Basin (Jezero)
            (-42.4f,  70.5f), // 1: Hellas Rim
            ( 19.0f, -133.5f), // 2: Tharsis Ridge
            (-13.9f, -59.2f), // 3: Valles Floor
            ( 72.0f,  25.0f), // 4: Polar Shelf
            ( 10.5f, 118.0f), // 5: Dust Plains
        };

        struct AnomalyTemplate
        {
            public string Suffix;
            public string Name;
            public MainGameGlobeAnomalyType Type;
            public float DLat;
            public float DLon;
            public float Days;
            public AnomalyTemplate(string suf, string name, MainGameGlobeAnomalyType type, float dLat, float dLon, float days)
            { Suffix = suf; Name = name; Type = type; DLat = dLat; DLon = dLon; Days = days; }
        }

        static readonly AnomalyTemplate[][] SectorAnomalyTemplates =
        {
            // 0: Landing Basin (Jezero)
            new[] {
                new AnomalyTemplate("ice1", "Jezero Delta Ice Pocket", MainGameGlobeAnomalyType.SubsurfaceIceAquifer, 7.5f, -10.5f, 18f),
                new AnomalyTemplate("ore1", "Syrtis Basalt Ore Vein", MainGameGlobeAnomalyType.OreVein, -8.0f, 11.0f, 24f),
                new AnomalyTemplate("reg1", "Isidis Regolith Cache", MainGameGlobeAnomalyType.RegolithCache, 4.0f, 16.5f, 21f),
            },
            // 1: Hellas Rim
            new[] {
                new AnomalyTemplate("ice1", "Hellas Basin Brine Aquifer", MainGameGlobeAnomalyType.SubsurfaceIceAquifer, 8.5f, -12.0f, 22f),
                new AnomalyTemplate("geo1", "Dao Vallis Thermal Vent", MainGameGlobeAnomalyType.GeothermalVent, -6.5f, 14.0f, 30f),
                new AnomalyTemplate("ore1", "Rim Silicate Ore Seam", MainGameGlobeAnomalyType.OreVein, 9.5f, 10.0f, 26f),
            },
            // 2: Tharsis Ridge
            new[] {
                new AnomalyTemplate("geo1", "Pavonis Geothermal Fissure", MainGameGlobeAnomalyType.GeothermalVent, -9.0f, 12.0f, 28f),
                new AnomalyTemplate("lav1", "Ascraeus Lava Tube Cavern", MainGameGlobeAnomalyType.LavaTubeCavern, 8.5f, -11.0f, 32f),
                new AnomalyTemplate("ore1", "Tharsis Iron-Rich Ridge", MainGameGlobeAnomalyType.OreVein, -5.0f, -14.5f, 24f),
            },
            // 3: Valles Floor
            new[] {
                new AnomalyTemplate("ore1", "Coprates Canyon Ore Vein", MainGameGlobeAnomalyType.OreVein, 7.0f, 13.0f, 24f),
                new AnomalyTemplate("ice1", "Melas Chasma Ice Lens", MainGameGlobeAnomalyType.SubsurfaceIceAquifer, -8.0f, -10.0f, 20f),
                new AnomalyTemplate("reg1", "Canyon Floor Mineral Bed", MainGameGlobeAnomalyType.RegolithCache, 8.5f, -9.5f, 22f),
            },
            // 4: Polar Shelf
            new[] {
                new AnomalyTemplate("ice1", "Borealis Deep Glacier Vein", MainGameGlobeAnomalyType.SubsurfaceIceAquifer, -6.0f, -18.0f, 16f),
                new AnomalyTemplate("reg1", "Polar Layered Mineral Shelf", MainGameGlobeAnomalyType.RegolithCache, -7.5f, 19.0f, 24f),
            },
            // 5: Dust Plains
            new[] {
                new AnomalyTemplate("reg1", "Elysium Regolith Deposit", MainGameGlobeAnomalyType.RegolithCache, 8.0f, -12.0f, 20f),
                new AnomalyTemplate("lav1", "Cerberus Lava Tube Cache", MainGameGlobeAnomalyType.LavaTubeCavern, -8.5f, 11.5f, 30f),
                new AnomalyTemplate("ice1", "Utopia Subsurface Ice Sheet", MainGameGlobeAnomalyType.SubsurfaceIceAquifer, 10.0f, 10.5f, 22f),
            }
        };

        /// <summary>Ensure "?" resource anomalies exist around every founded (and adjacent explored) sector on the 3D globe.</summary>
        public void EnsureGlobeAnomalies()
        {
            if (!TerraformChapterActive || planetSectors == null) return;
            for (int s = 0; s < planetSectors.Count && s < SectorBaseLatLon.Length && s < SectorAnomalyTemplates.Length; s++)
            {
                var sec = planetSectors[s];
                if (sec == null) continue;
                bool adjacentToFounded = false;
                if (!sec.Founded && sec.Def.Neighbors != null)
                {
                    foreach (int nb in sec.Def.Neighbors)
                        if (nb >= 0 && nb < planetSectors.Count && planetSectors[nb].Founded) { adjacentToFounded = true; break; }
                }
                if (!sec.Founded && !adjacentToFounded) continue;

                var templates = SectorAnomalyTemplates[s];
                int maxCount = sec.Founded ? templates.Length : Math.Min(1, templates.Length);
                for (int k = 0; k < maxCount; k++)
                {
                    var tpl = templates[k];
                    string id = $"s{s}_{tpl.Suffix}";
                    if (FindGlobeAnomaly(id) != null) continue;
                    float lat = Mathf.Clamp(SectorBaseLatLon[s].lat + tpl.DLat, -78f, 78f);
                    float lon = SectorBaseLatLon[s].lon + tpl.DLon;
                    if (lon > 180f) lon -= 360f;
                    if (lon < -180f) lon += 360f;
                    globeAnomalies.Add(new MainGameGlobeAnomalySave
                    {
                        id = id,
                        sectorIndex = s,
                        type = (int)tpl.Type,
                        name = tpl.Name,
                        latDeg = lat,
                        lonDeg = lon,
                        scanDaysTotal = tpl.Days,
                        scanDaysDone = 0f,
                        completed = false,
                        unlockedOnBoard = false,
                        discoveredYear = 0
                    });
                }
            }
            EnsureTimedOpportunities();
            EnsureGlobeMissionBoard();
        }

        static readonly (string key, string name, MainGameGlobeAnomalyType type, int sector, float lat, float lon, float scanDays, float expireDays, string reward)[] TimedOpportunityPool =
        {
            ("opp_pod", "Expiring Earth Supply Pod", MainGameGlobeAnomalyType.RegolithCache, 0, 27.5f, 58.0f, 9f, 28f, "+45 Minerals, +25 Ice, +30 Rations"),
            ("opp_salvage", "Orbital Salvage Window", MainGameGlobeAnomalyType.OreVein, 0, 6.0f, 96.5f, 11f, 34f, "+40 Iron, +35 Minerals"),
            ("opp_surge", "Transient Geothermal Surge", MainGameGlobeAnomalyType.GeothermalVent, 1, -29.0f, 84.0f, 12f, 36f, "+35 Minerals, +30 Ice & Thermal Deposit"),
            ("opp_dust", "Dust-Cleared Mineral Cache", MainGameGlobeAnomalyType.SubsurfaceIceAquifer, 0, 31.0f, 90.0f, 8f, 24f, "+50 Ice & +25 Minerals"),
        };

        void EnsureTimedOpportunities()
        {
            if (AgeEventsOn) return; // opened by the per-Age event budget
            int activeTimed = 0;
            for (int i = 0; i < globeAnomalies.Count; i++)
            {
                var a = globeAnomalies[i];
                if (a != null && a.isTimedOpportunity && !a.completed && !a.expired) activeTimed++;
            }
            if (activeTimed >= 2) return;

            for (int k = 0; k < TimedOpportunityPool.Length && activeTimed < 2; k++)
            {
                var o = TimedOpportunityPool[k];
                if (o.key == "opp_salvage" && HoldSalvageSpawn()) continue; // HGW-409: opens as a side mission
                string id = $"{o.key}_y{Math.Max(1, Year / 10)}";
                if (FindGlobeAnomaly(id) != null) continue;
                int sec = o.sector < planetSectors.Count && planetSectors[o.sector].Founded ? o.sector : 0;
                globeAnomalies.Add(new MainGameGlobeAnomalySave
                {
                    id = id,
                    sectorIndex = sec,
                    type = (int)o.type,
                    name = o.name,
                    latDeg = o.lat,
                    lonDeg = o.lon,
                    scanDaysTotal = o.scanDays,
                    scanDaysDone = 0f,
                    completed = false,
                    unlockedOnBoard = false,
                    discoveredYear = 0,
                    isTimedOpportunity = true,
                    expiresDaysRemaining = o.expireDays,
                    expired = false,
                    rewardSummary = o.reward
                });
                activeTimed++;
            }
        }

        void GrantTimedOpportunityReward(MainGameGlobeAnomalySave opp)
        {
            if (opp == null || !opp.isTimedOpportunity) return;
            if (opp.isCounterMission && TryResolveCounterMissionCompleted(opp)) return;
            if (TryGrantNarrativeExpeditionReward(opp)) return;
            if (opp.id.StartsWith("opp_pod"))
            {
                AddStock(MainGameResourceId.Minerals, 45);
                IceStock += 25;
                Rations += 30;
            }
            else if (opp.id.StartsWith("opp_salvage"))
            {
                AddStock(MainGameResourceId.Iron, 40);
                AddStock(MainGameResourceId.Minerals, 35);
            }
            else if (opp.id.StartsWith("opp_surge"))
            {
                AddStock(MainGameResourceId.Minerals, 35);
                IceStock += 30;
            }
            else
            {
                IceStock += 50;
                AddStock(MainGameResourceId.Minerals, 25);
            }
        }

        public int UnscannedAnomalyCount(int sectorIndex = -1)
        {
            int n = 0;
            for (int i = 0; i < globeAnomalies.Count; i++)
            {
                var a = globeAnomalies[i];
                if (a == null || a.completed || a.expired) continue;
                if (sectorIndex >= 0 && a.sectorIndex != sectorIndex) continue;
                n++;
            }
            return n;
        }

        /// <summary>
        /// Advance real game days continuously on the 3D Mars globe (no scope compression).
        /// Runs planetary projects, research, colony industry, convoys, crises, and the active "?" scan,
        /// returning a populated <paramref name="pauseEvent"/> the instant any meaningful event requires player attention.
        /// </summary>
        public bool AdvanceGeoscapeDays(float days, out MainGameGeoscapeEvent pauseEvent)
        {
            return AdvanceGeoscapeDaysBudget(days, double.PositiveInfinity, out _, out pauseEvent);
        }

        /// <summary>
        /// Same 1-day (or smaller) chunks and the same checks as AdvanceGeoscapeDays.
        /// Stops only between chunks once budgetMs has elapsed, and reports how many days were simulated
        /// so the Globe can carry the rest into later frames. Infinite budget matches the old full advance.
        /// </summary>
        public bool AdvanceGeoscapeDaysBudget(float days, double budgetMs, out float consumed, out MainGameGeoscapeEvent pauseEvent)
        {
            consumed = 0f;
            pauseEvent = default;
            if (!TerraformChapterActive || ContractCancelled || days <= 0f) return false;
            EnsureGlobeAnomalies();
            if (HasDueCampTroubleCard)
            {
                pauseEvent = CampTroublePauseEvent();
                return true;
            }

            // HGW-401: Sub-step in <= 1 day chunks so 20x speed or frame spikes never overshoot any crisis, deadline, or scan.
            const float MaxChunkDays = 1f;
            float remaining = days;
            geoscapeBudgetClock.Restart();
            deferGeoscapeVisuals = true;
            GameDevTV.RTS.Player.Supplies.DeferClimateNotify = true;
            geoscapeVisualsDirty = false;
            try
            {
            int chunkIndex = 0;
            while (remaining > 1e-5f)
            {
                float chunk = Mathf.Min(Mathf.Min(MaxChunkDays, GeoscapeChunkLimit()), remaining);
                remaining -= chunk;
                consumed += chunk;
                bool ok = AdvanceGeoscapeDaysChunk(chunk, out pauseEvent, skipLeadingTriggerEval: chunkIndex > 0);
                chunkIndex++;
                // A crisis already waiting stops the chunk before any day is simulated.
                // Do not count that chunk as consumed, or those credited days are lost.
                if (!ok && pauseEvent.HasEvent && pauseEvent.Kind == MainGameGeoscapeEventKind.CampCrisis
                    && pauseEvent.Header == "SITE CRISIS")
                    consumed -= chunk;
                if (!ContractCancelled && HasDueCampTroubleCard)
                {
                    NoteWanderingMonsterEncounter();
                    pauseEvent = CampTroublePauseEvent();
                    ClearSiteTroubleEvent();
                    return ok;
                }
                if (!ok || pauseEvent.HasEvent || ContractCancelled) return ok;
                if (remaining > 1e-5f && budgetMs < double.PositiveInfinity
                    && geoscapeBudgetClock.Elapsed.TotalMilliseconds >= budgetMs)
                    return true;
            }
            return true;
            }
            finally
            {
                deferGeoscapeVisuals = false;
                GameDevTV.RTS.Player.Supplies.FlushDeferredClimateNotify();
                if (geoscapeVisualsDirty)
                {
                    geoscapeVisualsDirty = false;
                    UpdatePlanetLook();
                    if (Application.isPlaying) MainGameController.Instance?.RefreshHandUnlocks();
                }
            }
        }

        readonly System.Diagnostics.Stopwatch geoscapeBudgetClock = new System.Diagnostics.Stopwatch();
        bool deferGeoscapeVisuals;
        bool geoscapeVisualsDirty;

        readonly List<string> chunkLogScratch = new();
        readonly List<string> chunkBitsScratch = new();
        readonly List<string> chunkSitesScratch = new();

        bool AdvanceGeoscapeDaysChunk(float days, out MainGameGeoscapeEvent pauseEvent, bool skipLeadingTriggerEval = false)
        {
            pauseEvent = default;
            if (!TerraformChapterActive || ContractCancelled || days <= 0f) return false;

            // Do not advance if a camp crisis is already waiting.
            if (!skipLeadingTriggerEval) EvaluateAllSiteEventTriggers();
            if (AnyCampCrisisPending(out string pending0))
            {
                pauseEvent = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.CampCrisis,
                    Header = "SITE CRISIS",
                    Title = pending0,
                    Detail = "A colony situation requires your decision before time can continue.",
                    SectorIndex = ActiveCampIndex,
                    ActionLabel = "Go to Site"
                };
                AnnounceAgeEvent(ref pauseEvent);
 return false;
            }

            float stepYears = days / 365f;
            int milestone0 = TerraformMilestone;
            bool floodWarn0 = FloodWarned, flooded0 = Flooded;
            int eraAlert0 = EraDeadlineAlertSerial;
            int problemCount0 = CountActiveSiteAgeProblems();
            bool depRisk0 = DependenceContractAtRisk;
            int sick0 = CountState(ColonistState.Sick);

            chunkLogScratch.Clear();
            chunkBitsScratch.Clear();
            chunkSitesScratch.Clear();
            var log = chunkLogScratch;
            var bits = chunkBitsScratch;
            var completedSites = chunkSitesScratch;

            // Advance real calendar & parallel planetary/colony systems at exact uncompressed rates.
            AdvanceCalendarYears(stepYears);
            AdvanceTimeSkipCalendarWeeks(stepYears, log);
            AdvanceGeoscapeSickness(days);

            var doneProjects = AdvancePlanetWorksYears(stepYears, log);
            float calWeeks = days / (float)DaysPerOldWeek;
            float workWeeks = stepYears * (MainGameWorksData.HoursPerYear / (float)HoursPerOldWeek) * (WorkHoursPerBuildWeek / (float)HoursPerOldWeek);
            SettleTimeSkipRepairsAndSites(workWeeks, log, completedSites, repairs: !RealtimeClock);
            if (longStepping) AdvanceLongStepCamp(days, log);
            else AdvanceGeoscapeCamp(days, log); // HGW-407 pass 6: camp timers and crew jobs on Globe time
            if ((!RealtimeClock || Board == null) && longStepping) SettleTimeSkipIndustry(Mathf.Min(calWeeks, 52f));
            else if (!RealtimeClock || Board == null) SettleTimeSkipIndustry(calWeeks); // else AdvanceGeoscapeCamp runs the colony's own production
            SettleTimeSkipAutoConvoys(longStepping ? Mathf.Min(workWeeks, 52f) : workWeeks);
            if (inLongAdvance && !longStepping && RealtimeClock) KeepOutpostsFed();
            AdvanceSupplyConvoys();

            // Advance Science Lab research proportionally (never touching research locks).
            string finishedResearch = null;
            if (Research != null && Research.Active != MainGameResearchId.None)
            {
                WireResearchGate();
                SyncLabResearch();
                if (CountState(ColonistState.Researching) == 0 && AnyIdleSubstitute()) AssignJobs(null);
                float rRate = StaffedResearchRate();
                if (rRate > 0f)
                {
                    float labHours = stepYears * MainGameWorksData.HoursPerYear * (WorkHoursPerBuildWeek / (float)HoursPerOldWeek) * rRate;
                    int beforeRem = Research.WeeksRemaining;
                    var activeId = Research.Active;
                    Research.AddLabHours(labHours, log);
                    ApplyResearchUnlocks(log);
                    if (Research.Active == MainGameResearchId.None && beforeRem > 0)
                        finishedResearch = MainGameResearch.DisplayName(activeId);
                }
            }

            if (longStepping)
            {
                LongStepPlanet.Advance(stepYears, log);
                AdvanceLongStepPopulation(stepYears, bits, log);
                AdvanceCivilizationYears(stepYears, bits, log, isTimeSkip: true);
                AdvanceLongStepBurial(stepYears, log);
            }
            else
            {
            SimulatePlanetPhysicsYears(stepYears, log, null, isTimeSkip: !RealtimeClock);
            AdvancePopulationYears(stepYears, bits, log);
            AdvanceCivilizationYears(stepYears, bits, log, isTimeSkip: true);
            AdvanceRegolithBurialYears(stepYears, log);
            }
            AdvanceCampPathYears(stepYears, log);
            CheckWarmingDeadline(log);
            CheckTerraformMilestones(log);
            EnsureSiteAgeProblems();
            ClearSiteTroubleEvent();
            if (AgeEventsOn)
            {
                AdvanceLongStepOutposts(stepYears * MainGameWorksData.HoursPerYear);
                AdvanceAgeEvents(days);
            }
            else if (longStepping)
            {
                AdvanceLongStepTrouble(days);
                AdvanceLongStepOutposts(stepYears * MainGameWorksData.HoursPerYear * 0.035f);
            }
            else if (!wanderingEncounterUsedThisLeg && !IsWanderingMonsterPeaceActive)
            {
            AdvanceSiteTroubleDays(days); // HGW-399: random camp trouble popups + contract deadline countdowns
            AdvanceOutpostCrisisHours(stepYears * MainGameWorksData.HoursPerYear * 0.035f);
            }
            EvaluateAllSiteEventTriggers();

            // Tick countdown timers on all active time-limited special opportunities.
            for (int i = 0; i < globeAnomalies.Count; i++)
            {
                var opp = globeAnomalies[i];
                if (opp == null || !opp.isTimedOpportunity || opp.completed || opp.expired) continue;
                opp.expiresDaysRemaining -= days;
                if (AgeEventsOn && activeGlobeScanId == opp.id) opp.expiresDaysRemaining = Mathf.Max(opp.expiresDaysRemaining, 0.01f);
                if (opp.expiresDaysRemaining <= 0f)
                {
                    opp.expiresDaysRemaining = 0f;
                    opp.expired = true;
                    if (activeGlobeScanId == opp.id) activeGlobeScanId = "";
                    if (opp.isCounterMission)
                    {
                        ApplyCounterMissionExpiredPenalty(opp);
                    }
                    else if (AgeEventsOn)
                    {
                        QueueGeoscapeToast(new MainGameGeoscapeEvent { Kind = MainGameGeoscapeEventKind.Milestone, Header = "EXPIRED",
                            Title = $"{opp.name} expired", Detail = opp.rewardSummary, SectorIndex = opp.sectorIndex, ActionLabel = "Continue" });
                    }
                }
            }

            // HGW-424: advance Prevention streaks and active Mars Globe Crew Deployments with real game days.
            AdvancePreventionStreaks(days);
            bool crewMissionResolved = AdvanceCrewDeployments(days);
            AdvanceQrfTeams(days); // HGW-425

            // Advance active "?" globe anomaly or timed opportunity scan (when not driven by an active crew deployment).
            MainGameGlobeAnomalySave completedScan = null;
            var activeScan = ActiveGlobeAnomaly;
            if (activeScan != null && FindActiveDeploymentForMission(activeScan.id) == null)
            {
                activeScan.scanDaysDone += days;
                if (activeScan.scanDaysDone >= activeScan.scanDaysTotal)
                {
                    activeScan.scanDaysDone = activeScan.scanDaysTotal;
                    activeScan.completed = true;
                    activeScan.discoveredYear = Year;
                    activeGlobeScanId = "";
                    completedScan = activeScan;

                    if (activeScan.isTimedOpportunity)
                    {
                        GrantTimedOpportunityReward(activeScan);
                        EnsureGlobeMissionBoard();
                    }

                    // If this anomaly belongs to the active camp, unlock its real deposit on the board immediately!
                    if (Application.isPlaying && MainGameController.Instance != null && activeScan.sectorIndex == ActiveCampIndex)
                        ApplyPendingGeoscapeUnlocksOnActiveBoard(MainGameController.Instance);
                }
            }

            geoscapeDayFrac += days;
            SyncClimateToSupplies();
            if (deferGeoscapeVisuals) geoscapeVisualsDirty = true;
            else
            {
                UpdatePlanetLook();
                if (Application.isPlaying) MainGameController.Instance?.RefreshHandUnlocks();
            }

            // Check auto-pause events in priority order.
            if (crewMissionResolved && pendingMissionDebrief != null)
            {
                pauseEvent = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.ScanComplete,
                    Header = "CREW MISSION DEBRIEF",
                    Title = pendingMissionDebrief.MissionTitle ?? "Mission Complete",
                    Detail = pendingMissionDebrief.Summary ?? "",
                    SectorIndex = ActiveCampIndex,
                    ActionLabel = "View Debrief"
                };
 return true;
            }
            if (completedScan != null)
            {
                string secName = completedScan.sectorIndex >= 0 && completedScan.sectorIndex < planetSectors.Count
                    ? planetSectors[completedScan.sectorIndex].Def.Name : "Mars";
                bool secFounded = completedScan.sectorIndex >= 0 && completedScan.sectorIndex < planetSectors.Count
                    && planetSectors[completedScan.sectorIndex].Founded;
                pauseEvent = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.ScanComplete,
                    Header = completedScan.isCounterMission ? "THREAT COUNTERED" : (completedScan.isTimedOpportunity ? "OPPORTUNITY CLAIMED" : "SCAN COMPLETE"),
                    Title = completedScan.isCounterMission ? $"{completedScan.name} Neutralized!" : (completedScan.isTimedOpportunity ? $"{completedScan.name} Secured!" : $"{completedScan.name} Discovered!"),
                    Detail = completedScan.isCounterMission
                        ? $"Threat countered in {secName}: {completedScan.ifCounteredSummary}."
                        : (completedScan.isTimedOpportunity
                            ? $"Recovered before expiration in {secName}: {completedScan.rewardSummary}. {AnomalyUnlockBlurb(completedScan.AnomalyType)}"
                            : $"{AnomalyResourceLabel(completedScan.AnomalyType)} located in {secName}. {AnomalyUnlockBlurb(completedScan.AnomalyType)}"),
                    SectorIndex = completedScan.sectorIndex,
                    ActionLabel = secFounded ? $"Drop into {secName}" : $"Inspect {secName}"
                };
                if (MainGameRegionScan.IsRegionScan(completedScan))
                {
                    pauseEvent.Title = $"{completedScan.name} Found!";
                    pauseEvent.Detail = $"Revealed in {secName}. It is ready to build on at camp.";
                }
                LastSkipNote = $"Scan complete: {completedScan.name} discovered in {secName}.";
 return true;
            }

            if (ContractCancelled)
            {
                pauseEvent = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.ContractCancelled,
                    Header = "MISSION HALTED",
                    Title = "Contract Cancelled",
                    Detail = ContractMessage,
                    SectorIndex = ActiveCampIndex,
                    ActionLabel = "Acknowledge"
                };
 return true;
            }

            if (LivingPlanetWon)
            {
                pauseEvent = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.LivingPlanet,
                    Header = "LIVING WORLD",
                    Title = "Mars Is a Living Planet!",
                    Detail = "Terraforming objectives complete across all planetary meters.",
                    SectorIndex = ActiveCampIndex,
                    ActionLabel = "Celebrate"
                };
 return true;
            }

            if (TerraformMilestone > milestone0)
            {
                int reached = TerraformMilestone - 1;
                string gTitle = reached >= 0 && reached < MainGameWorksData.Goals.Length
                    ? MainGameWorksData.Goals[reached].Title : "Terraforming Milestone";
                pauseEvent = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.Milestone,
                    Header = "PLANETARY MILESTONE",
                    Title = gTitle,
                    Detail = $"Year {Year}: Mars crossed a major terraforming threshold.",
                    SectorIndex = ActiveCampIndex,
                    ActionLabel = "Continue"
                };
 return true;
            }

            if (doneProjects != null && doneProjects.Count > 0)
            {
                string joined = string.Join(", ", doneProjects);
                QueueGeoscapeToast(new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.ProjectComplete,
                    Header = "PROJECT FINISHED",
                    Title = joined,
                    Detail = $"Completed in Year {Year}. Start the next planetary project from the sidebar.",
                    SectorIndex = -1,
                    ActionLabel = "Review Projects"
                });
            }

            if (completedSites.Count > 0)
            {
                string joinedSites = string.Join(", ", completedSites);
                QueueGeoscapeToast(new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.ProjectComplete,
                    Header = "CONSTRUCTION COMPLETE",
                    Title = joinedSites,
                    Detail = $"Crews finished building {joinedSites} at the active colony.",
                    SectorIndex = ActiveCampIndex,
                    ActionLabel = "Drop into Colony"
                });
            }

            if (!string.IsNullOrEmpty(finishedResearch))
            {
                QueueGeoscapeToast(new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.ResearchComplete,
                    Header = "RESEARCH COMPLETE",
                    Title = finishedResearch,
                    Detail = $"Science Labs finished {finishedResearch} in Year {Year}.",
                    SectorIndex = ActiveCampIndex,
                    ActionLabel = "Drop into Colony"
                });
            }

            var troubleEvt = LastSiteTroubleEvent;
            if (troubleEvt.Kind == 3)
            {
                QueueGeoscapeToast(new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.SiteAgeProblem, Header = "CAMP TROUBLE MISSED",
                    Title = SiteAgeProblemTitle(troubleEvt.ProblemId), Detail = LastSiteTroubleMiss,
                    SectorIndex = troubleEvt.Site, ActionLabel = "Continue"
                });
                ClearSiteTroubleEvent();
            }
            if (troubleEvt.Kind == 1 || troubleEvt.Kind == 2)
            {
                string camp = troubleEvt.Site >= 0 && troubleEvt.Site < planetSectors.Count ? planetSectors[troubleEvt.Site].Def.Name : "Colony";
                string trouble = SiteAgeProblemTitle(troubleEvt.ProblemId);
                int left = Mathf.Max(0, Mathf.CeilToInt(troubleEvt.DaysLeft));
                bool critical = troubleEvt.Kind == 2;
                string more = troubleEvt.Count > 1 ? $" (+{troubleEvt.Count - 1} more camp{(troubleEvt.Count > 2 ? "s" : "")})" : "";
                pauseEvent = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.SiteAgeProblem,
                    Header = critical ? "TROUBLE DEADLINE CRITICAL" : "CAMP TROUBLE",
                    Title = $"{camp}: {trouble}{more}",
                    Detail = critical
                        ? $"Only {MainGameAgeEventData.Span(left)} left, then {SiteTroubleMissCostText(troubleEvt.Age)}. Drop into {camp} and resolve it on site."
                        : $"New trouble at {camp}. {MainGameAgeEventData.Span(left)} left, then {SiteTroubleMissCostText(troubleEvt.Age)}. Drop into {camp} and resolve it on site.",
                    SectorIndex = troubleEvt.Site,
                    ActionLabel = $"Drop into {camp}"
                };
                ClearSiteTroubleEvent();
 return true;
            }

            if (CountActiveSiteAgeProblems() > problemCount0)
            {
                int probSite = ActiveCampIndex;
                string probTitle = "New Site Age Problem";
                for (int i = 0; i < planetSectors.Count; i++)
                {
                    var p = ActiveSiteAgeProblem(i);
                    if (p != null) { probSite = i; probTitle = SiteAgeProblemTitle(p.problemId); break; }
                }
                string secName = probSite >= 0 && probSite < planetSectors.Count ? planetSectors[probSite].Def.Name : "Colony";
                pauseEvent = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.SiteAgeProblem,
                    Header = "SITE ALERT",
                    Title = $"{secName}: {probTitle}",
                    Detail = $"A new Age {AgeRoman((int)CurrentEra)} problem emerged at {secName}. Drop in to resolve it.",
                    SectorIndex = probSite,
                    ActionLabel = $"Drop into {secName}"
                };
 return true;
            }

            if (AnyCampCrisisPending(out string campCrisis))
            {
                NoteWanderingMonsterEncounter();
                pauseEvent = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.CampCrisis,
                    Header = "SITE CRISIS",
                    Title = campCrisis,
                    Detail = "A colony event needs your command decision.",
                    SectorIndex = ActiveCampIndex,
                    ActionLabel = "Go to Site"
                };
                AnnounceAgeEvent(ref pauseEvent);
 return true;
            }

            if (!flooded0 && Flooded)
            {
                pauseEvent = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.FloodWarning,
                    Header = "HELLAS FLOODED",
                    Title = "Rising Seas Reached Hellas Basin",
                    Detail = "Low-elevation structures in Hellas are submerged.",
                    SectorIndex = 1,
                    ActionLabel = "Inspect Hellas"
                };
 return true;
            }

            if (!floodWarn0 && FloodWarned)
            {
                pauseEvent = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.FloodWarning,
                    Header = "FLOOD WARNING",
                    Title = "Hellas Basin Sea-Level Alert",
                    Detail = "Prepare levees or relocate low-elevation infrastructure in Hellas.",
                    SectorIndex = 1,
                    ActionLabel = "Inspect Hellas"
                };
 return true;
            }

            if (!depRisk0 && DependenceContractAtRisk)
            {
                pauseEvent = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.ColonyCrisis,
                    Header = "CONTRACT AT RISK",
                    Title = "Earth Dependence Too High",
                    Detail = DependenceWarning(),
                    SectorIndex = ActiveCampIndex,
                    ActionLabel = "Drop into Colony"
                };
 return true;
            }

            // HGW-409: one MEDICAL ALERT per outbreak; the sickness card covers further cases.
            if (sick0 == 0 && CountState(ColonistState.Sick) > sick0)
            {
                string rootHint = SicknessRootCauseHint();
                bool radSick = IsRadiationDrivenSickness();
                var medEvt = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.ColonyCrisis,
                    Header = "MEDICAL ALERT",
                    Title = radSick ? "Radiation Sickness — Bury Shelters Under Regolith" : "Colonist Fell Sick",
                    Detail = (radSick
                        ? "Radiation sickness — bury shelters under regolith, and run Outbreak Protocol to treat sick crew."
                        : "Drop into the colony to run Outbreak Protocol." + (rootHint.Length > 0 ? " " + rootHint : "")),
                    SectorIndex = ActiveCampIndex,
                    ActionLabel = "Drop into Colony"
                };
                // Crisis Director: if Outbreak Protocol is active/immune or another crisis just fired, show a non-blocking toast instead of halting Advance Time.
                if (IsSicknessSuppressedAt(ActiveCampIndex) || IsCrisisDirectorCoolingDown())
                    QueueGeoscapeToast(medEvt);
                else
                {
                    NoteCrisisDirectorTriggered();
                    pauseEvent = medEvt;
 return true;
                }
            }

            if (TryGeoscapeCampAlertPause(out var campAlert))
            {
                pauseEvent = campAlert;
 return true;
            }

            if (TakeOpportunityAlert(out var oppAlert))
            {
                // Routine opportunities do not halt Advance Time; surface as a non-blocking toast.
                QueueGeoscapeToast(oppAlert);
            }
            if (TryTakeSideMissionAlert(out var sideAlert) && (!longStepping || AgeEventsOn))
            {
                QueueGeoscapeToast(sideAlert);
            }

            if (TryGeoscapeShortagePause(out var shortage))
            {
                pauseEvent = shortage;
 return true;
            }
            if (longStepping && TryLongStepRemotePause(out var remote))
            {
                pauseEvent = remote;
 return true;
            }

            if (GeoscapeStabilityAlertDue())
            {
                pauseEvent = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.ColonyCrisis,
                    Header = "COLONY ALERT",
                    Title = IsShipGridBlackout() ? "Power Grid Blackout" : "Colony Stability Low",
                    Detail = "Drop into the colony to stabilize power, Satisfaction, or Faith.",
                    SectorIndex = ActiveCampIndex,
                    ActionLabel = "Drop into Colony"
                };
 return true;
            }

            if (EraDeadlineAlertSerial != eraAlert0)
            {
                pauseEvent = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.EraDeadline,
                    Header = MissionAlertIsCurrent ? "CRITICAL MISSION DEADLINE" : EraOverdue ? "ERA DEADLINE MISSED" : "ERA DEADLINE",
                    Title = MissionAlertIsCurrent ? MissionAlertTitle : NextEraDeadlineLine(),
                    Detail = MissionAlertIsCurrent ? MissionAlertDetail : "Review planetary progress and active terraforming projects.",
                    SectorIndex = -1,
                    ActionLabel = "Acknowledge"
                };
 return true;
            }

 return true;
        }

        int CountActiveSiteAgeProblems()
        {
            int c = 0;
            if (planetSectors == null) return 0;
            for (int i = 0; i < planetSectors.Count; i++)
                if (ActiveSiteAgeProblem(i) != null) c++;
            return c;
        }

        /// <summary>
        /// Unlocks real buildable resource deposits on the active sector's colony board for any completed
        /// Geoscape "?" anomaly scans in this sector that haven't been applied to the board yet.
        /// </summary>
        public int ApplyPendingGeoscapeUnlocksOnActiveBoard(MainGameController ctrl)
        {
            if (ctrl == null || Board == null) return 0;
            int unlocked = 0;
            for (int i = 0; i < globeAnomalies.Count; i++)
            {
                var a = globeAnomalies[i];
                if (a == null || !a.completed || a.unlockedOnBoard || a.sectorIndex != ActiveCampIndex) continue;
                UnlockAnomalyDepositOnActiveBoard(ctrl, a);
                a.unlockedOnBoard = true;
                unlocked++;
            }
            if (unlocked > 0)
            {
                MainGameRevealGhosts.RefreshIceGhostsForRevealedPads();
                MainGameRevealGhosts.RefreshDepositGhostsForExploredNodes();
                ctrl.RefreshHandUnlocks();
            }
            return unlocked;
        }

        void UnlockAnomalyDepositOnActiveBoard(MainGameController ctrl, MainGameGlobeAnomalySave anomaly)
        {
            if (MainGameRegionScan.IsRegionScan(anomaly)) { UnlockRegionDeposit(ctrl, anomaly); return; }
            var t = anomaly.AnomalyType;
            int homeTile = FindCommandPostTile();

            if (t == MainGameGlobeAnomalyType.SubsurfaceIceAquifer || t == MainGameGlobeAnomalyType.LavaTubeCavern)
            {
                int iceTile = FindNearestUnrevealedIceTile(ctrl, homeTile);
                if (iceTile < 0) iceTile = LegacyIceSite(anomaly);
                if (iceTile < 0) iceTile = SeedRichIceDepositNearCamp(ctrl, homeTile);
                if (iceTile >= 0)
                {
                    RevealIceTilesForSurvey(new List<int> { iceTile });
                    Board.At(iceTile).Lit = true;
                    MainGameIceMarkers.Instance?.OnTileRevealed(iceTile);
                    MainGameResourceFog.RevealNearTile(ctrl, iceTile);
                    DiscoverySystem.MarkTypeKnownWithoutMassReveal("Ice");
                }
            }

            if (t != MainGameGlobeAnomalyType.SubsurfaceIceAquifer)
            {
                SectorNode.NodeType want = t switch
                {
                    MainGameGlobeAnomalyType.OreVein => SectorNode.NodeType.Minerals,
                    MainGameGlobeAnomalyType.GeothermalVent => SectorNode.NodeType.Feature,
                    MainGameGlobeAnomalyType.RegolithCache => SectorNode.NodeType.Regolith,
                    MainGameGlobeAnomalyType.LavaTubeCavern => SectorNode.NodeType.Iron,
                    _ => SectorNode.NodeType.Minerals
                };
                RevealNearestSectorNodeOfType(ctrl, homeTile, want);
            }
        }

        int FindCommandPostTile()
        {
            if (Board == null) return 0;
            for (int i = 0; i < Board.Tiles.Count; i++)
                if (Board.At(i).Building == MainGameBuildingId.CommandPost) return i;
            return 0;
        }

        int FindNearestUnrevealedIceTile(MainGameController ctrl, int homeTile)
        {
            if (Board == null || !ctrl.TryGetCell(homeTile, out Vector2Int homeCell)) return -1;
            int best = -1, bestDist = int.MaxValue;
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                var tile = Board.At(i);
                if (tile.DepositLeft <= 0 || tile.Revealed) continue;
                if (!ctrl.TryGetCell(i, out Vector2Int c)) continue;
                int d = ColonyTileGrid.HexDistance(homeCell, c);
                if (d < bestDist) { bestDist = d; best = i; }
            }
            return best;
        }

        int SeedRichIceDepositNearCamp(MainGameController ctrl, int homeTile)
        {
            if (Board == null || !ctrl.TryGetCell(homeTile, out Vector2Int homeCell)) return -1;
            int best = -1, bestDist = int.MaxValue;
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                var tile = Board.At(i);
                if (tile.Building != MainGameBuildingId.None || tile.DepositLeft > 0) continue;
                if (!ctrl.TryGetCell(i, out Vector2Int c)) continue;
                int d = ColonyTileGrid.HexDistance(homeCell, c);
                if (d < 2 || d > 7) continue;
                if (d < bestDist) { bestDist = d; best = i; }
            }
            if (best >= 0)
            {
                var tile = Board.At(best);
                tile.Feature = MainGameFeature.Ice;
                tile.DepositLeft = 60;
            }
            return best;
        }

        void RevealNearestSectorNodeOfType(MainGameController ctrl, int homeTile, SectorNode.NodeType want)
        {
            var sm = SectorManager.Instance;
            if (sm?.Sectors == null || sm.Sectors.Count == 0) return;
            Vector3 homeWorld = ctrl.TryGetCell(homeTile, out Vector2Int hc)
                ? ColonyTileGrid.CellToWorld(hc, 0f) : Vector3.zero;

            SectorNode bestExact = null, bestAny = null;
            float bestExactD = float.MaxValue, bestAnyD = float.MaxValue;
            for (int s = 0; s < sm.Sectors.Count; s++)
            {
                var sec = sm.Sectors[s];
                if (sec?.Nodes == null) continue;
                foreach (var n in sec.Nodes)
                {
                    if (n == null || n.type == SectorNode.NodeType.Nexus || n.isExplored) continue;
                    float d = (n.position - homeWorld).sqrMagnitude;
                    if (n.type == want && d < bestExactD) { bestExactD = d; bestExact = n; }
                    if (d < bestAnyD) { bestAnyD = d; bestAny = n; }
                }
            }

            var pick = bestExact ?? bestAny;
            if (pick != null && ctrl.TryGetTileIndex(pick.position, out int nodeTile))
            {
                Board.At(nodeTile).Revealed = true;
                Board.At(nodeTile).Lit = true;
                MainGameResourceFog.RevealNearTile(ctrl, nodeTile);
                string typeKey = pick.type switch
                {
                    SectorNode.NodeType.Iron => "Iron",
                    SectorNode.NodeType.Regolith => "Regolith",
                    SectorNode.NodeType.Gas => "Gas",
                    _ => "Minerals"
                };
                DiscoverySystem.MarkTypeKnownWithoutMassReveal(typeKey);
            }
        }

        internal void CaptureGlobeAnomalies(MainGameColonySnapshot s)
        {
            if (s == null) return;
            s.globeAnomalies ??= new List<MainGameGlobeAnomalySave>();
            s.globeAnomalies.Clear();
            for (int i = 0; i < globeAnomalies.Count; i++)
            {
                var a = globeAnomalies[i];
                if (a == null) continue;
                s.globeAnomalies.Add(new MainGameGlobeAnomalySave
                {
                    id = a.id,
                    sectorIndex = a.sectorIndex,
                    type = a.type,
                    name = a.name,
                    latDeg = a.latDeg,
                    lonDeg = a.lonDeg,
                    scanDaysTotal = a.scanDaysTotal,
                    scanDaysDone = a.scanDaysDone,
                    completed = a.completed,
                    unlockedOnBoard = a.unlockedOnBoard,
                    discoveredYear = a.discoveredYear,
                    isTimedOpportunity = a.isTimedOpportunity,
                    expiresDaysRemaining = a.expiresDaysRemaining,
                    expired = a.expired,
                    rewardSummary = a.rewardSummary ?? "",
                    isCounterMission = a.isCounterMission,
                    counterCategory = a.counterCategory,
                    counterId = a.counterId ?? "",
                    ifIgnoredSummary = a.ifIgnoredSummary ?? "",
                    ifCounteredSummary = a.ifCounteredSummary ?? "",
                    intelBrief = a.intelBrief ?? ""
                });
            }
            s.activeGlobeScanId = activeGlobeScanId ?? "";
        }

        internal void RestoreGlobeAnomalies(MainGameColonySnapshot s)
        {
            globeAnomalies.Clear();
            activeGlobeScanId = "";
            if (s?.globeAnomalies != null)
            {
                for (int i = 0; i < s.globeAnomalies.Count; i++)
                {
                    var a = s.globeAnomalies[i];
                    if (a == null || string.IsNullOrEmpty(a.id)) continue;
                    globeAnomalies.Add(new MainGameGlobeAnomalySave
                    {
                        id = a.id,
                        sectorIndex = a.sectorIndex,
                        type = a.type,
                        name = a.name,
                        latDeg = a.latDeg,
                        lonDeg = a.lonDeg,
                        scanDaysTotal = a.scanDaysTotal > 0.1f ? a.scanDaysTotal : 21f,
                        scanDaysDone = a.scanDaysDone,
                        completed = a.completed,
                        unlockedOnBoard = a.unlockedOnBoard,
                        discoveredYear = a.discoveredYear,
                        isTimedOpportunity = a.isTimedOpportunity,
                        expiresDaysRemaining = a.expiresDaysRemaining,
                        expired = a.expired,
                        rewardSummary = a.rewardSummary ?? "",
                        isCounterMission = a.isCounterMission,
                        counterCategory = a.counterCategory,
                        counterId = a.counterId ?? "",
                        ifIgnoredSummary = a.ifIgnoredSummary ?? "",
                        ifCounteredSummary = a.ifCounteredSummary ?? "",
                        intelBrief = a.intelBrief ?? ""
                    });
                }
            }
            activeGlobeScanId = s?.activeGlobeScanId ?? "";
            EnsureGlobeAnomalies();
        }

        internal static void ShareGlobeAnomaliesAcrossCamps(MainGameColonySnapshot from, MainGameColonySnapshot to)
        {
            if (from == null || to == null) return;
            to.globeAnomalies ??= new List<MainGameGlobeAnomalySave>();
            to.globeAnomalies.Clear();
            if (from.globeAnomalies != null)
            {
                for (int i = 0; i < from.globeAnomalies.Count; i++)
                {
                    var a = from.globeAnomalies[i];
                    if (a == null) continue;
                    to.globeAnomalies.Add(new MainGameGlobeAnomalySave
                    {
                        id = a.id,
                        sectorIndex = a.sectorIndex,
                        type = a.type,
                        name = a.name,
                        latDeg = a.latDeg,
                        lonDeg = a.lonDeg,
                        scanDaysTotal = a.scanDaysTotal,
                        scanDaysDone = a.scanDaysDone,
                        completed = a.completed,
                        unlockedOnBoard = a.unlockedOnBoard,
                        discoveredYear = a.discoveredYear,
                        isTimedOpportunity = a.isTimedOpportunity,
                        expiresDaysRemaining = a.expiresDaysRemaining,
                        expired = a.expired,
                        rewardSummary = a.rewardSummary ?? "",
                        isCounterMission = a.isCounterMission,
                        counterCategory = a.counterCategory,
                        counterId = a.counterId ?? "",
                        ifIgnoredSummary = a.ifIgnoredSummary ?? "",
                        ifCounteredSummary = a.ifCounteredSummary ?? "",
                        intelBrief = a.intelBrief ?? ""
                    });
                }
            }
            to.activeGlobeScanId = from.activeGlobeScanId ?? "";
        }
    }
}
