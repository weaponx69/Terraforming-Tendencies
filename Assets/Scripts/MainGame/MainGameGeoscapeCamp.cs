using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-407 pass 6: camp timers that only ran on the colony clock now also run on Globe time, at their usual rates.
    /// Globe time and colony-clock time are separate spans, so each span is settled once.
    /// </summary>
    public sealed partial class MainGameColony
    {
        float geoscapeCampDayFrac;
        float geoscapeCampWeekFrac;
        float geoscapeWorkHourFrac;
        float geoscapeLifeHourFrac;
        bool geoscapeSettling;

        readonly List<long> cooldownKeyScratch = new List<long>();
        readonly List<MainGameColonist> eatRosterScratch = new List<MainGameColonist>();

        void AdvanceGeoscapeCamp(float days, List<string> log)
        {
            if (!RealtimeClock || ContractCancelled || Board == null || days <= 0f) return;
            float hours = days * 24f;

            // Event-card cooldowns and the processing retarget timer count every hour.
            if (siteEventCooldownHours.Count > 0)
            {
                cooldownKeyScratch.Clear();
                foreach (long k in siteEventCooldownHours.Keys) cooldownKeyScratch.Add(k);
                foreach (long k in cooldownKeyScratch)
                {
                    float left = siteEventCooldownHours[k] - hours;
                    if (left <= 0f) siteEventCooldownHours.Remove(k);
                    else siteEventCooldownHours[k] = left;
                }
            }
            // HGW-407 survival stage 2: decision-window deadlines. Cooldowns, Outbreak Protocol and outpost crises have their own paths.
            TickLoadPacing(hours);
            TickWanderingMonsterDirector(hours);
            // A deadline that would run out before its warning is shown waits for the next step.
            if (!WarnGeoscapeDeadlines(hours)) TickAllSiteDeadlines(hours);

            // Crew work runs in work hours, 8 a day.
            float workHours = hours * (WorkHoursPerBuildWeek / HoursPerOldWeek);
            geoscapeWorkHourFrac += workHours;
            int wholeHours = (int)Math.Floor(geoscapeWorkHourFrac);
            geoscapeWorkHourFrac -= wholeHours;
            for (int i = 0; i < wholeHours; i++)
            {
                bool finished = false;
                if (ShipJobActive && (ColonistsWorking || HydroJobActive) && !OutdoorWorkPaused)
                {
                    if (!HydroFitCrewed()) AssignJobs(null);
                    if (TickShipFitsHour(log)) finished = true;
                }
                if (ColonistsWorking && AnyApprovedRepair())
                {
                    CrewRepairs();
                    int before = log.Count;
                    TickRepairsHour(log);
                    if (log.Count > before) finished = true;
                }
                if (ColonistsWorking && !OutdoorWorkPaused) CreditRoleExperienceHour(log);
                if (finished) { MarkPowerDirty(); AssignJobs(null); }
            }

            AdvanceGeoscapeCable(workHours * 3600f);
            if (SupplyPodActive) AdvanceSupplyPod(workHours * 3600f);

            // HGW-407 survival: ice, air and the ship battery every hour; the colonist day every 24 h, as on the colony clock.
            AdvancePowerHours(hours);
            geoscapeLifeHourFrac += hours;
            int lifeHours = (int)Math.Floor(geoscapeLifeHourFrac);
            geoscapeLifeHourFrac -= lifeHours;
            if (lifeHours > 0 && !ContractCancelled)
            {
                BeginPowerSolvePin();
                if (lifeHours > 1) BeginLifeHourTileCache();
                try
                {
                    for (int i = 0; i < lifeHours && !ContractCancelled; i++) AdvanceGeoscapeLifeHour();
                }
                finally
                {
                    if (lifeHours > 1) EndLifeHourTileCache();
                    EndPowerSolvePin();
                }
            }
            if (lifeHours > 0) geoscapeShortageCheck = true;

            // Once a day, as SettleDay does at midnight.
            geoscapeCampDayFrac += days;
            while (geoscapeCampDayFrac >= 1f && !ContractCancelled)
            {
                geoscapeCampDayFrac -= 1f;
                if (rtWeekRolled) ResetRealtimeWeek();
                eatRosterScratch.Clear();
                eatRosterScratch.AddRange(Roster);
                EatAndWasteDay(eatRosterScratch, ref rtWasteProcessed, ref rtDaysOverWaste);
                SettleDayCore(true);
                AdvanceGeoscapeComplaints();
                if (cableJob == null)
                {
                    autoCableRecoverPolls = 5;
                    RetryQueuedAutoCables();
                }
            }

            // Once a week, as EndWeekRealtime does.
            geoscapeCampWeekFrac += days / DaysPerOldWeek;
            while (geoscapeCampWeekFrac >= 1f)
            {
                geoscapeCampWeekFrac -= 1f;
                if (CrewRequestPending && Week >= crewRequestArriveWeek) ArriveRequestedCrew(log);
                var camps = new List<string>();
                TickPlanetCamps(log, camps);
                if (camps.Count > 0) LastCampReport = "Planet camps: " + string.Join("; ", camps) + ".";
                TickGeoscapeHazards(log);
                // Thaw wear builds up quietly in AdvanceQuietSides (MainGameQuietSides.cs).
                ApplyCampFlood(log);
            }
            WarnGeoscapeHazards();
        }

        bool AnyApprovedRepair()
        {
            foreach (var t in Board.Tiles)
                if (RepairableDamage(t) && t.RepairLeft > 0 && t.RepairApproved) return true;
            return false;
        }

        /// <summary>Walks the cord crew out and lays cable for <paramref name="seconds"/> of work time, then moves to the next queued line.</summary>
        void AdvanceGeoscapeCable(float seconds)
        {
            int guard = 0;
            while (seconds > 0f && guard++ < 16)
            {
                if (cableJob == null)
                {
                    if (autoCableQueue.Count == 0 && bestRouteQueue.Count == 0) return;
                    RetryQueuedAutoCables();
                    if (cableJob == null) return;
                }
                if (!ColonistsWorking || HazardPauseShifts > 0) return;
                if (CableCrewCount() < EffectiveCableCrewSize)
                {
                    TryCrewCableJob(null);
                    if (CableCrewCount() < EffectiveCableCrewSize) return;
                }
                float walk = 0f;
                foreach (var c in Roster) if (IsCableCrew(c)) walk = Math.Max(walk, c.WalkSecondsLeft);
                if (walk > 0f)
                {
                    float step = Math.Min(walk, seconds);
                    foreach (var c in Roster)
                        if (c.State == ColonistState.Building && c.WalkSecondsLeft > 0f)
                            c.WalkSecondsLeft = Math.Max(0f, c.WalkSecondsLeft - step);
                    seconds -= step;
                    if (seconds <= 0f) return;
                }
                float total = CableLaySeconds(cableJob.Route.Count);
                float speed = Math.Max(0.01f, CableCrewSpeed());
                float need = Math.Max(0.01f, (total - cableJob.Elapsed) / speed);
                if (seconds < need) { AdvanceCableJob(seconds); return; }
                if (!AdvanceCableJob(need + 0.01f)) return;
                seconds -= need;
                if (UnityEngine.Application.isPlaying && MainGameController.Instance != null)
                    MainGamePowerCableVisuals.Refresh(MainGameController.Instance);
            }
        }

        /// <summary>HGW-407 pass 6: a finished Science Lab with no power, when no other lab has power; else -1.</summary>
        public int UnpoweredLab()
        {
            int dark = -1;
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.ScienceLab || t.Broken || SiteOnTile(t.Index)) continue;
                if (IsPowered(t.Index)) return -1;
                if (dark < 0) dark = t.Index;
            }
            return dark;
        }

        /// <summary>True when the player can send the cord crew to the unpowered lab.</summary>
        public bool LabNeedsCable()
        {
            int lab = UnpoweredLab();
            return lab >= 0 && NeedsPowerConnection(lab) && !CableWorkPending(lab) && !IsUnplugged(lab) && !PowerSwitchedOff(lab);
        }

        /// <summary>Why research is slow or stopped, or "" when the lab is powered and staffed.</summary>
        public string ResearchStallLine()
        {
            int lab = UnpoweredLab();
            if (lab >= 0)
            {
                if (CableWorkPending(lab))
                    return cableJob != null && cableJob.Target == lab && CableCrewCount() < EffectiveCableCrewSize
                        ? "The Science Lab cable is waiting for free crew."
                        : "The cord crew is cabling the Science Lab.";
                if (IsUnplugged(lab) || PowerSwitchedOff(lab)) return "The Science Lab is switched off. Right-click it to turn it on.";
                if (NeedsPowerConnection(lab)) return "The Science Lab has no power. Cable it first.";
                return "The Science Lab has no power. Build more power.";
            }
            if (Research != null && Research.Active != MainGameResearchId.None && StaffedResearchRate() <= 0f)
                return AnyIdleSubstitute() ? "" : "No one is free to research.";
            return "";
        }

        public string CableLab()
        {
            int lab = UnpoweredLab();
            if (lab < 0) return "";
            if (cableJob != null || !CableCrewAvailableForAuto())
            {
                QueueBestRouteCable(lab, -1, false);
                return "The cord crew will cable the Science Lab next.";
            }
            TryStartConnectPower(lab, out string msg);
            return msg;
        }

        // ── HGW-407 survival on Globe time (Brian 2026-12-29) ──

        void AdvanceGeoscapeLifeHour()
        {
            // The hourly counters cover one 7-day span; start a new span when it is used up.
            if (!rtWeekRolled && rtHours >= HoursPerOldWeek)
            {
                ResetRealtimeWeek();
                ResetContinuousWeek();
                ResetRegolithWeek();
                ResetCo2Week();
                ResetSabatierWeek();
                if (rtLog.Count > 60) rtLog.RemoveRange(0, rtLog.Count - 60);
            }
            TickLifeSupportHour();
            SettleScale = 1f / HoursPerOldWeek;
            try
            {
                SettleIndustryHour();
                TickGeoscapeAutoModeHour();
                TickExploitHour();
                TickHeaterAndPumpHour();
            }
            finally { SettleScale = 1f; }
        }

        public enum GeoscapeShortageKind { None, Air, Power, Food, Water, Waste }

        public struct GeoscapeShortage
        {
            public GeoscapeShortageKind Kind;
            public string Title;
            public string Fix;
            public string CardKey;
            public string Button;
            public string Line => Title + ". " + Fix;
        }

        public const float GeoscapeShortageWarnDays = 14f;
        const float GeoscapeShortageClearDays = 21f;
        const double GeoscapePowerWarnHours = 72.0;

        readonly HashSet<GeoscapeShortageKind> geoscapeShortageWarned = new();
        bool geoscapeStabilityWarned;
        int geoscapeShortageCamp = -1;
        bool geoscapeShortageCheck;

        static readonly GeoscapeShortageKind[] GeoscapeShortageOrder =
        {
            GeoscapeShortageKind.Air, GeoscapeShortageKind.Power, GeoscapeShortageKind.Food,
            GeoscapeShortageKind.Water, GeoscapeShortageKind.Waste
        };

        /// <summary>Days until this supply runs out (or waste overflows) at today's rates; -1 when it is covered.</summary>
        int shortageDaysCacheDepth;
        readonly float[] shortageDaysCache = new float[6];
        readonly bool[] shortageDaysHave = new bool[6];

        internal void BeginShortageDaysCache()
        {
            if (shortageDaysCacheDepth++ == 0)
                System.Array.Clear(shortageDaysHave, 0, shortageDaysHave.Length);
        }

        internal void EndShortageDaysCache()
        {
            if (shortageDaysCacheDepth > 0) shortageDaysCacheDepth--;
        }

        public float GeoscapeShortageDays(GeoscapeShortageKind kind)
        {
            int ki = (int)kind;
            if (shortageDaysCacheDepth > 0 && ki >= 0 && ki < shortageDaysHave.Length && shortageDaysHave[ki])
                return shortageDaysCache[ki];
            float computed = ComputeGeoscapeShortageDays(kind);
            if (shortageDaysCacheDepth > 0 && ki >= 0 && ki < shortageDaysHave.Length)
            {
                shortageDaysCache[ki] = computed;
                shortageDaysHave[ki] = true;
            }
            return computed;
        }

        float ComputeGeoscapeShortageDays(GeoscapeShortageKind kind)
        {
            int n = Roster.Count;
            if (n == 0 || Board == null) return -1f;
            bool working = ColonistsWorking;
            switch (kind)
            {
                case GeoscapeShortageKind.Air:
                {
                    int need = O2Need();
                    if (need <= 0) return -1f;
                    float made = 0f, iceUse = 0f, iceIn = 0f;
                    if (working)
                        foreach (var t in Board.Tiles)
                        {
                            if (t.Broken) continue;
                            if (t.Building != MainGameBuildingId.Oxygen && t.Building != MainGameBuildingId.Aquifer) continue;
                            if (!IsPowered(t.Index)) continue;
                            if (t.Building == MainGameBuildingId.Oxygen) { made += OxygenProducedFor(t); iceUse += IceConsumedFor(t); }
                            else if (t.Building == MainGameBuildingId.Aquifer)
                            {
                                int cap = MainGameData.Get(MainGameBuildingId.Aquifer).IceHarvestPerWeek;
                                iceIn += t.Bypassed ? cap / 2 : cap;
                            }
                        }
                    float iceDrain = iceUse - iceIn;
                    if (iceDrain > 0f && made > 0f)
                    {
                        float iceWeeks = IceStock / iceDrain;
                        float after = made * (iceIn / iceUse);
                        float stored = Oxygen + (made - need) * iceWeeks;
                        if (stored <= 0f) return Oxygen / (need - made) * 7f;
                        if (after >= need) return -1f;
                        return (iceWeeks + stored / (need - after)) * 7f;
                    }
                    return made >= need ? -1f : Oxygen / (need - made) * 7f;
                }
                case GeoscapeShortageKind.Power:
                {
                    double h = ShipBatteryHoursLeft();
                    if (h >= 0) return (float)(h / 24.0);
                    if (ShipBatteryKwh > 0.0001) return -1f;
                    var g = ShipGrid();
                    return g != null && g.WantedKw > g.GeneratorKw ? 0f : -1f;
                }
                case GeoscapeShortageKind.Food:
                {
                    int need = n * MainGameData.RationsPerColonistPerDay * DaysPerOldWeek;
                    int made = working ? ForecastFoodYield() : 0;
                    if (made >= need) return -1f;
                    return AvailableRations / (float)(need - made) * 7f;
                }
                case GeoscapeShortageKind.Water:
                {
                    int perIce = Math.Max(1, MainGameData.WaterPerIce);
                    float need = n * MainGameData.WaterPerColonistPerWeek;
                    if (IsHydroponicsPowered())
                        for (int r = 0; r < HydroRackCount; r++)
                            if (hydroRacks[r].State == MainGameHydroRackState.Complete) need += HydroWaterFor(HydroRackLevelOf(r));
                    int wasteDay = Math.Min(WasteCapacityPerDay, n * MainGameData.WastePerColonistPerDay);
                    float made = MainGameData.CommandPostWaterPerWeek + wasteDay / Math.Max(1, MainGameData.WastePerRecycledWater) * DaysPerOldWeek;
                    float iceIn = 0f, iceUse = 0f;
                    if (working)
                        foreach (var t in Board.Tiles)
                        {
                            if (t.Broken) continue;
                            if (t.Building != MainGameBuildingId.Aquifer && t.Building != MainGameBuildingId.Oxygen) continue;
                            if (!IsPowered(t.Index)) continue;
                            if (t.Building == MainGameBuildingId.Aquifer)
                            {
                                int cap = MainGameData.Get(MainGameBuildingId.Aquifer).IceHarvestPerWeek;
                                iceIn += t.Bypassed ? cap / 2 : cap;
                            }
                            else if (t.Building == MainGameBuildingId.Oxygen) iceUse += IceConsumedFor(t);
                        }
                    made += Math.Max(0f, iceIn - iceUse) * perIce;
                    if (made >= need) return -1f;
                    int drinkable = Water + Math.Max(0, IceStock - IceReservedForProcessors()) * perIce;
                    return drinkable / (need - made) * 7f;
                }
                case GeoscapeShortageKind.Waste:
                {
                    int net = n * MainGameData.WastePerColonistPerDay - WasteCapacityPerDay;
                    if (net <= 0) return -1f;
                    return Math.Max(0, MainGameData.WasteStorage - WasteBacklog) / (float)net;
                }
            }
            return -1f;
        }

        bool GeoscapeShortageDue(GeoscapeShortageKind kind, bool warned)
        {
            float d = GeoscapeShortageDays(kind);
            if (d < 0f) return false;
            if (kind == GeoscapeShortageKind.Power)
            {
                // Active-fix suppression: don't halt the Globe when new power is already under construction unless battery is critically low.
                if (PowerFixAlreadyUnderway() && ShipBatteryPercent > 5) return false;
                return d * 24.0 <= (warned ? GeoscapePowerWarnHours * 1.5 : GeoscapePowerWarnHours)
                    || (ShipBatteryPercent <= (warned ? EarlyPowerBatteryPercent + 15 : EarlyPowerBatteryPercent));
            }
            if (kind == GeoscapeShortageKind.Food && FoodProductionUnderway() && d >= 1.5f) return false;
            return d <= (warned ? GeoscapeShortageClearDays : GeoscapeShortageWarnDays);
        }

        public bool GeoscapeShortageShown(GeoscapeShortageKind k) =>
            RealtimeClock && TerraformChapterActive && !ContractCancelled && !LivingPlanetWon && Board != null
            && GeoscapeShortageDue(k, geoscapeShortageWarned.Contains(k));

        /// <summary>The most urgent shortage coming up, for the Objective Box.</summary>
        GeoscapeShortage geoscapeShortageCache;
        float geoscapeShortageCacheAt = -1f;

        public bool TryGetGeoscapeShortage(out GeoscapeShortage s)
        {
            s = default;
            if (!RealtimeClock || !TerraformChapterActive || ContractCancelled || LivingPlanetWon || Board == null) return false;
            float now = UnityEngine.Time.unscaledTime;
            if (now >= geoscapeShortageCacheAt)
            {
                geoscapeShortageCacheAt = now + 0.25f;
                geoscapeShortageCache = default;
                foreach (var k in GeoscapeShortageOrder)
                    if (GeoscapeShortageDue(k, geoscapeShortageWarned.Contains(k))) { geoscapeShortageCache = DescribeGeoscapeShortage(k); break; }
            }
            s = geoscapeShortageCache;
            return s.Kind != GeoscapeShortageKind.None;
        }

        /// <summary>Pauses Globe time once per shortage. A shortage can warn again only after it has cleared.</summary>
        bool TryGeoscapeShortagePause(out MainGameGeoscapeEvent evt)
        {
            evt = default;
            if (!RealtimeClock || !TerraformChapterActive || ContractCancelled || LivingPlanetWon || Board == null) return false;
            if (geoscapeShortageCamp != ActiveCampIndex) { geoscapeShortageWarned.Clear(); geoscapeShortageCamp = ActiveCampIndex; geoscapeShortageCheck = true; }
            if (!geoscapeShortageCheck) return false;
            geoscapeShortageCheck = false;
            GeoscapeShortageKind pick = GeoscapeShortageKind.None;
            foreach (var k in GeoscapeShortageOrder)
            {
                bool warned = geoscapeShortageWarned.Contains(k);
                bool due = GeoscapeShortageDue(k, warned);
                if (warned && !due) geoscapeShortageWarned.Remove(k);
                else if (!warned && due && pick == GeoscapeShortageKind.None) pick = k;
            }
            if (pick == GeoscapeShortageKind.None) return false;
            var s = DescribeGeoscapeShortage(pick);
            geoscapeShortageCacheAt = -1f;
            // Several shortages at once share one card, so resuming does not stop again right away.
            string more = "";
            foreach (var k in GeoscapeShortageOrder)
            {
                if (geoscapeShortageWarned.Contains(k) || !GeoscapeShortageDue(k, false)) continue;
                geoscapeShortageWarned.Add(k);
                NoteShortageWarnedForCards(k);
                if (k != pick) more += (more.Length > 0 ? ", " : " Also low: ") + k.ToString().ToLowerInvariant();
            }
            if (more.Length > 0) more += ".";
            bool underway = (pick == GeoscapeShortageKind.Power && PowerFixAlreadyUnderway())
                || (!string.IsNullOrEmpty(s.Fix) && (s.Fix.Contains("on the way") || s.Fix.Contains("being built")));
            evt = new MainGameGeoscapeEvent
            {
                Kind = MainGameGeoscapeEventKind.ColonyCrisis,
                Header = "SHORTAGE WARNING",
                Title = s.Title,
                Detail = s.Fix + more,
                SectorIndex = ActiveCampIndex,
                ActionLabel = underway ? "Keep Advancing" : "Return to Camp"
            };
            return true;
        }

        /// <summary>The existing blackout / low stability alert, once per episode.</summary>
        bool GeoscapeStabilityAlertDue()
        {
            bool low = IsShipGridBlackout() || Satisfaction <= 15 || Faith <= 15;
            if (!low)
            {
                if (Satisfaction > 25 && Faith > 25) geoscapeStabilityWarned = false;
                return false;
            }
            if (geoscapeStabilityWarned) return false;
            geoscapeStabilityWarned = true;
            return true;
        }

        /// <summary>Shorter Globe steps while the battery drains, so its warning is not stepped over.</summary>
        float GeoscapeChunkLimit()
        {
            if (!RealtimeClock || Board == null || geoscapeShortageWarned.Contains(GeoscapeShortageKind.Power)) return 1f;
            double h = ShipBatteryHoursLeft();
            if (h < 0) return 1f;
            return h <= GeoscapePowerWarnHours + 48.0 || ShipBatteryPercent <= EarlyPowerBatteryPercent + 20 ? 0.25f : 1f;
        }

        static string ShortageIn(float days)
        {
            if (days < 1f) return "within a day";
            int d = (int)Math.Round(days);
            return d == 1 ? "in about 1 day" : $"in about {d} days";
        }

        GeoscapeShortage DescribeGeoscapeShortage(GeoscapeShortageKind k)
        {
            float d = GeoscapeShortageDays(k);
            string campPrefix = (ActiveCamp != null ? ActiveCamp.Def.Name : "Colony") + ": ";
            var s = new GeoscapeShortage { Kind = k };
            switch (k)
            {
                case GeoscapeShortageKind.Air:
                    s.Title = campPrefix + (Oxygen <= 0 ? "Air has run out" : "Air runs out " + ShortageIn(d));
                    if (DarkBuildingFix(MainGameBuildingId.Oxygen, "Atmosphere Processor", ref s)) break;
                    if (CountSitesOf(MainGameBuildingId.Oxygen) > 0) { s.Fix = "An Atmosphere Processor is being built. Keep the crew working."; break; }
                    if (IceStock <= 0 && CountFinished(MainGameBuildingId.Oxygen) > 0) { AquiferFix(ref s, "The Atmosphere Processor needs ice. "); break; }
                    BuildFix(MainGameBuildingId.Oxygen, "Atmosphere Processor", ref s, "Keep the Atmosphere Processor powered and supplied with ice.");
                    break;
                case GeoscapeShortageKind.Power:
                {
                    double h = ShipBatteryHoursLeft();
                    s.Title = campPrefix + (h > 0 ? $"Ship battery runs out in about {DrainLeftText(h)}" : "Ship battery is empty");
                    var sum = GetPowerSummary();
                    if (sum.ScrammedReactors.Count > 0) s.Fix = ScramAwaitingRestart() >= 0 ? "Choose Restart Reactor." : "The reactor restart is under way.";
                    else if (PowerFixAlreadyUnderway()) s.Fix = "New power is on the way. Keep the crew working.";
                    else if (sum.UnconnectedGenerators.Count > 0) s.Fix = "Cable your idle generator to the Starship.";
                    else if (!sum.ShipHasGenerator && AnyGeneratorOnBoard()) s.Fix = "Right-click the Starship and choose Connect Power.";
                    else
                    {
                        var gen = NextGeneratorToSuggest();
                        const string shed = "Right-click a building you don't need and switch it off.";
                        if (gen == MainGameBuildingId.Kilopower && CanStartBuildingCardFromEvent(gen, "Kilopower", out _)) BuildFix(gen, "Kilopower", ref s, shed);
                        else if (gen == MainGameBuildingId.WindTurbine) BuildFix(gen, "Windmill", ref s, shed);
                        else if (Unlocked.Contains(MainGameBuildingId.WindTurbine)) BuildFix(MainGameBuildingId.WindTurbine, "Windmill", ref s, shed);
                        else BuildFix(MainGameBuildingId.Solar, "Solar Array", ref s, shed);
                    }
                    break;
                }
                case GeoscapeShortageKind.Food:
                    s.Title = campPrefix + (AvailableRations <= 0 ? "Food has run out" : "Food runs out " + ShortageIn(d));
                    if (DarkBuildingFix(MainGameBuildingId.Greenhouse, "Solar Greenhouse", ref s)) break;
                    FoodShortageFix(ref s);
                    break;
                case GeoscapeShortageKind.Water:
                    s.Title = campPrefix + (d <= 0f ? "Water has run out" : "Water runs out " + ShortageIn(d));
                    AquiferFix(ref s, "");
                    break;
                case GeoscapeShortageKind.Waste:
                    s.Title = campPrefix + (d <= 0f ? "Waste is overflowing" : "Waste overflows " + ShortageIn(d));
                    if (DarkBuildingFix(MainGameBuildingId.WasteRecycler, "Waste Recycler", ref s)) break;
                    if (WasteRecyclerSitesCount > 0) { s.Fix = "A Waste Recycler is being built. Keep the crew working."; break; }
                    if (NeedsAnotherWasteRecycler() && WasteRecyclerOfflineCount == 0)
                    {
                        if (!ShortageBuildingOpen(MainGameBuildingId.WasteRecycler) && ShortageBuildingOpen(MainGameBuildingId.Habitat))
                            BuildFix(MainGameBuildingId.Habitat, "Habitat", ref s, "Keep the Command Post running.");
                        else BuildFix(MainGameBuildingId.WasteRecycler, "Waste Recycler", ref s, "Keep the Command Post running.");
                    }
                    else if (WasteRecyclerOfflineCount > 0) s.Fix = "Keep the Waste Recycler powered and staffed.";
                    else s.Fix = "Keep the Waste Recycler running.";
                    break;
            }
            return s;
        }

        bool DarkBuildingFix(MainGameBuildingId id, string name, ref GeoscapeShortage s)
        {
            foreach (var t in Board.Tiles)
            {
                if (t.Building != id || SiteOnTile(t.Index)) continue;
                if (t.Broken)
                {
                    s.Fix = t.RepairApproved ? $"The crew is repairing the {name}." : $"Right-click the broken {name} and approve its repair.";
                    return true;
                }
                if (IsPowered(t.Index)) continue;
                if (CableWorkPending(t.Index)) s.Fix = $"The cord crew is cabling the {name}.";
                else if (IsUnplugged(t.Index) || PowerSwitchedOff(t.Index)) s.Fix = $"Right-click the {name} and turn its power back on.";
                else if (NeedsPowerConnection(t.Index)) s.Fix = $"Right-click the {name} and choose Connect Power.";
                else
                {
                    var p = DescribeGeoscapeShortage(GeoscapeShortageKind.Power);
                    s.Fix = $"The {name} has no power. {p.Fix}";
                    s.CardKey = p.CardKey;
                    s.Button = p.Button;
                }
                return true;
            }
            return false;
        }

        void AquiferFix(ref GeoscapeShortage s, string lead)
        {
            if (DarkBuildingFix(MainGameBuildingId.Aquifer, "Ice Aquifer", ref s)) { s.Fix = lead + s.Fix; return; }
            if (AquiferUnderConstruction()) { s.Fix = lead + "An Ice Aquifer is being built. Keep the crew working."; return; }
            if (HasOpenSurveyedAquiferDeposit()) BuildFix(MainGameBuildingId.Aquifer, "Aquifer", ref s, "Keep the Ice Aquifer powered.");
            else if (ExtraAquiferHeldByProgression()) s.Fix = "Finish your current objective to unlock another Ice Aquifer.";
            else if (UnscannedAnomalyCount(ActiveCampIndex) > 0) s.Fix = "Scan a ? in this region to find more ice.";
            else if (WasteRecyclerActiveCount == 0 && ShortageBuildingOpen(MainGameBuildingId.WasteRecycler) && CountSitesOf(MainGameBuildingId.WasteRecycler) == 0)
            {
                BuildFix(MainGameBuildingId.WasteRecycler, "Waste Recycler", ref s, "Keep the Command Post running.");
                s.Fix = "No more ice is known here. " + s.Fix;
            }
            else s.Fix = "No more ice is known here. Send water from another camp on the Globe.";
            s.Fix = lead + s.Fix;
        }

        void FoodShortageFix(ref GeoscapeShortage s)
        {
            if (CountSitesOf(MainGameBuildingId.Greenhouse) > 0) { s.Fix = "A Solar Greenhouse is being built. Keep the crew working."; return; }
            if (CountSitesOf(MainGameBuildingId.OutdoorFarm) > 0) { s.Fix = "An Outdoor Farm is being built. Keep the crew working."; return; }
            if (HydroJobActive) { s.Fix = Cap(HydroFoodFix()); return; }
            if (CountFinished(MainGameBuildingId.Greenhouse) > 0 && ColonistsWorking && ForecastGreenhouseYield() == 0)
            { s.Fix = "The Solar Greenhouse needs a Grower or Generalist on shift."; return; }
            if (AnyHydroRackComplete && !IsHydroponicsPowered())
            {
                var p = DescribeGeoscapeShortage(GeoscapeShortageKind.Power);
                s.Fix = "The Hydroponics Rack has no power. " + p.Fix; s.CardKey = p.CardKey; s.Button = p.Button; return;
            }
            if (OutdoorFarmViable && CanStartBuildingCardFromEvent(MainGameBuildingId.OutdoorFarm, "Outdoor Farm", out _))
            { BuildFix(MainGameBuildingId.OutdoorFarm, "Outdoor Farm", ref s, ""); return; }
            if (CanStartBuildingCardFromEvent(MainGameBuildingId.Greenhouse, "Greenhouse", out _))
            { BuildFix(MainGameBuildingId.Greenhouse, "Greenhouse", ref s, ""); return; }

            int kit = HydroNextKit(), up = HydroNextUpgrade();
            int hydroCost = kit >= 0 ? HydroFitCost(kit) : up >= 0 ? HydroUpgradeCost(HydroRackLevelOf(up)) : -1;
            bool hub = ActiveCampIndex != 0 && !OutpostCommandCenterBuilt;
            if (hub && hydroCost >= 0) hydroCost += MainGameOutpostHub.CommandCenterCost;
            int have = GetStock(MainGameResourceId.Minerals);
            string hydro = hydroCost >= 0 ? Cap(HydroFoodFix()) : "";
            bool ghOpen = ShortageBuildingOpen(MainGameBuildingId.Greenhouse);
            if (hydro.Length > 0 && (have >= hydroCost || !ghOpen || hydroCost < PlacementCost(MainGameBuildingId.Greenhouse)))
            {
                s.Fix = have >= hydroCost ? hydro : MaterialsStep(hydroCost - have, kit >= 0 ? "a Hydroponics Rack" : "a Hydroponics Rack upgrade");
                return;
            }
            BuildFix(MainGameBuildingId.Greenhouse, "Greenhouse", ref s, "Send food from another camp on the Globe.");
        }

        /// <summary>Researched and unlocked, so the only thing in the way can be Materials or a missing card.</summary>
        bool ShortageBuildingOpen(MainGameBuildingId id)
        {
            var req = RequiredResearchForBuilding(id);
            if (req != MainGameResearchId.None && (Research == null || !Research.IsUnlocked(req))) return false;
            return id == MainGameBuildingId.Kilopower ? KilopowerInCargo : Unlocked.Contains(id);
        }

        string MaterialsStep(int more, string what)
        {
            int have = GetStock(MainGameResourceId.Minerals);
            int need = have + more;
            if (HasWorkingMaterialsIncome())
                return $"Not enough Materials for {what}: need {need}, have {have}. Wait for your mine or processor to make more.";
            if (CampMissionUsesBuilding(ActiveCampIndex, MainGameBuildingId.RegolithProcessor)
                && ShortageBuildingOpen(MainGameBuildingId.RegolithProcessor))
            {
                int cost = PlacementCost(MainGameBuildingId.RegolithProcessor);
                if (have >= cost)
                    return $"Not enough Materials for {what}: need {need}, have {have}. A Regolith Processor makes more Materials.";
            }
            if (ActiveCampIndex != 0 && MainGameExploitSlice.CampHasPad(MainGameExploitSlice.Sulfate))
                return $"Not enough Materials for {what}: need {need}, have {have}. Extract Sulfate (Processing -> Materials) or send a supply run from Landing Basin.";
            return $"Not enough Materials for {what}: need {need}, have {have}. Send a supply run from Landing Basin or claim a supply opportunity on the Globe.";
        }

        void BuildFix(MainGameBuildingId id, string key, ref GeoscapeShortage s, string fallback)
        {
            string name = MainGameData.Get(id).DisplayName;
            string a = "AEIOU".IndexOf(name[0]) >= 0 ? "an " : "a ";
            if (CanStartBuildingCardFromEvent(id, key, out _))
            {
                s.Fix = (CountFinished(id) > 0 ? "Build another " : "Build " + a) + name + ".";
                s.CardKey = key;
                var deck = GameDevTV.RTS.Player.CardDeckController.Instance;
                int idx = GameDevTV.RTS.UI.Containers.BottomBarActionsUI.FindHandBuildingCard(key, id);
                if (deck != null && idx >= 0 && !string.IsNullOrEmpty(deck.Hand[idx].cardName)) s.CardKey = deck.Hand[idx].cardName;
                s.Button = "Build " + name;
                return;
            }
            var req = RequiredResearchForBuilding(id);
            if (req != MainGameResearchId.None && Research != null && !Research.IsUnlocked(req))
            {
                string r = MainGameResearch.DisplayName(req);
                if (Research.Active == req) s.Fix = $"{r} research is under way. It unlocks the {name}.";
                else if (Research.WhyCannotBegin(req, ignoreActive: true) == null)
                    s.Fix = Research.Active == MainGameResearchId.None ? $"Research {r} to unlock the {name}." : $"After this research, research {r} to unlock the {name}.";
                else s.Fix = fallback;
                return;
            }
            if (!ShortageBuildingOpen(id)) { s.Fix = fallback; return; }
            int cost = PlacementCost(id), have = GetStock(MainGameResourceId.Minerals);
            if (cost > have) s.Fix = MaterialsStep(cost - have, a + name);
            else s.Fix = fallback;
        }

        // ── HGW-407 survival stage 2: hazards, deadlines, AUTO upkeep and complaints on Globe time ──

        MainGameGeoscapeEvent geoscapeCampAlert;
        readonly HashSet<MainGameImpendingHazard> geoscapeHazardsWarned = new();
        readonly HashSet<long> geoscapeDeadlinesWarned = new();

        bool TryGeoscapeCampAlertPause(out MainGameGeoscapeEvent evt)
        {
            evt = geoscapeCampAlert;
            geoscapeCampAlert = default;
            // Another pause may have come first; don't show a warning for something already over.
            if (evt.Header == "HAZARD WARNING" && impendingHazards.Count == 0) evt = default;
            if (evt.Header == "DEADLINE WARNING" && !HasWindowFor(evt.SectorIndex, geoscapeDeadlineKind)) evt = default;
            return evt.HasEvent;
        }
        MainGameEventCardKind geoscapeDeadlineKind;

        void GeoscapeCampAlert(string header, string title, string detail, int site)
        {
            if (geoscapeCampAlert.HasEvent) return;
            geoscapeCampAlert = new MainGameGeoscapeEvent
            {
                Kind = MainGameGeoscapeEventKind.ColonyCrisis,
                Header = header, Title = title, Detail = detail, SectorIndex = site,
                ActionLabel = site == ActiveCampIndex ? "Return to Camp" : "Drop into " + SiteDisplayName(site)
            };
        }

        /// <summary>One warning per impending hazard, up to 7 days before it strikes.</summary>
        void WarnGeoscapeHazards()
        {
            if (geoscapeHazardsWarned.Count > 0) geoscapeHazardsWarned.RemoveWhere(h => !impendingHazards.Contains(h));
            if (geoscapeCampAlert.HasEvent) return;
            MainGameImpendingHazard first = null;
            float soonest = float.MaxValue;
            foreach (var ih in impendingHazards)
            {
                if (geoscapeHazardsWarned.Contains(ih)) continue;
                float left = (ih.ShiftsLeft - geoscapeCampWeekFrac) * DaysPerOldWeek;
                if (left > DaysPerOldWeek || left >= soonest) continue;
                first = ih; soonest = left;
            }
            if (first == null) return;
            // Hazards coming together share one warning.
            int more = 0;
            foreach (var ih in impendingHazards)
            {
                if (geoscapeHazardsWarned.Contains(ih)) continue;
                if ((ih.ShiftsLeft - geoscapeCampWeekFrac) * DaysPerOldWeek > 2 * DaysPerOldWeek) continue;
                geoscapeHazardsWarned.Add(ih);
                if (ih != first) more++;
            }
            string name = Cap(MainGameHazardData.HazardName(first.Kind));
            string also = more > 0 ? $" {more} more hazard{(more == 1 ? "" : "s")} also on the way." : "";
            GeoscapeCampAlert("HAZARD WARNING", $"{name} expected {ShortageIn(soonest)}",
                $"Caused by {first.Source}.{also} Keep spare power and Materials ready, and approve repairs after it hits.", ActiveCampIndex);
        }

        void TickGeoscapeHazards(List<string> log)
        {
            int before = impendingHazards.Count;
            int broken = BrokenCount();
            TickHazards(log);
            if (impendingHazards.Count >= before) return;
            MarkPowerDirty();
            // A broken building opens its own breakdown card; otherwise say what happened once.
            if (BrokenCount() <= broken && !string.IsNullOrEmpty(LastHazardNote))
                GeoscapeCampAlert("HAZARD STRUCK", "A hazard hit the camp", LastHazardNote, ActiveCampIndex);
        }

        /// <summary>One warning per decision deadline that carries a cost, about a day before it runs out.
        /// Early-warning cards cost nothing when they expire and the shortage warning already covers them.</summary>
        bool WarnGeoscapeDeadlines(float hours)
        {
            bool hold = false;
            if (geoscapeDeadlinesWarned.Count > 0)
                geoscapeDeadlinesWarned.RemoveWhere(k => !HasWindowFor((int)(k >> 16), (MainGameEventCardKind)(k & 0xFFFF)));
            void Check(MainGameDecisionWindowEntry e)
            {
                if (e == null || !e.hasDeadline || MainGameEarlyWarnings.IsEarlyWarning(e.Kind) || geoscapeCampAlert.HasEvent) return;
                if (IsExpiringAgeEvent(e.Kind)) return;
                if (e.deadlineHoursLeft - hours > 24f) return;
                long key = CooldownKey(e.siteIndex, e.Kind);
                if (!geoscapeDeadlinesWarned.Add(key)) return;
                if (e.deadlineHoursLeft <= hours) hold = true;
                geoscapeDeadlineKind = e.Kind;
                string site = SiteDisplayName(e.siteIndex);
                GeoscapeCampAlert("DEADLINE WARNING", $"{site}: {CrisisShortLabel(e.Kind)}",
                    $"This decision runs out in {FormatEventCountdown(e.deadlineHoursLeft)}. Answer it at {site}.", e.siteIndex);
            }
            Check(openDecisionWindow);
            foreach (var kv in siteEventQueues)
                foreach (var e in kv.Value) Check(e);
            return hold;
        }

        /// <summary>AUTO upkeep. Outposts the Globe's own supply runs already feed are left to those runs.</summary>
        void TickGeoscapeAutoModeHour()
        {
            if (!TerraformChapterActive || ContractCancelled) return;
            bool globeRuns = HasFlatbed || HasRover || HasHopper;
            for (int i = 0; i < planetSectors.Count; i++)
            {
                var s = planetSectors[i];
                if (!s.Founded || !s.AutoMode || i == ActiveCampIndex) continue;
                if (i > 0 && globeRuns && planetSectors[0].Founded) continue;
                TickBackgroundAutoCampHour(s);
            }
        }

        /// <summary>M88, M89 and M91 once a Globe day. Round events (M90) and petitions (M92)
        /// build up quietly in AdvanceQuietSides (MainGameQuietSides.cs).</summary>
        void AdvanceGeoscapeComplaints()
        {
            if (ContractCancelled) return;
            powerComplaintCooldownHours = Math.Max(0f, powerComplaintCooldownHours - 23f);
            envComplaintCooldownHours = Math.Max(0f, envComplaintCooldownHours - 23f);
            TickPowerShortageComplaint();
            TickEnvComplaints();
            TickRivalClaimsHour();
        }
    }
}
