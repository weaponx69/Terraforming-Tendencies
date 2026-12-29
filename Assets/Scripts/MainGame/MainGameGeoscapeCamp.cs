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

        void AdvanceGeoscapeCamp(float days, List<string> log)
        {
            if (!RealtimeClock || ContractCancelled || Board == null || days <= 0f) return;
            float hours = days * 24f;

            // Event-card cooldowns and the processing retarget timer count every hour.
            if (siteEventCooldownHours.Count > 0)
            {
                foreach (long k in new List<long>(siteEventCooldownHours.Keys))
                {
                    float left = siteEventCooldownHours[k] - hours;
                    if (left <= 0f) siteEventCooldownHours.Remove(k);
                    else siteEventCooldownHours[k] = left;
                }
            }
            if (ProcessingRetargeting)
            {
                processingRetargetHoursLeft -= hours;
                if (processingRetargetHoursLeft <= 0.0001f)
                {
                    processingMode = processingPendingMode;
                    processingPendingMode = -1;
                    processingRetargetHoursLeft = 0f;
                    processingTradeoffLine = "Processing retargeted to " + MainGameExploitSlice.ModeName(ProcessingMode) + ".";
                    GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(processingTradeoffLine);
                }
            }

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
                if (finished) { MarkPowerDirty(); AssignJobs(null); }
            }

            AdvanceGeoscapeCable(workHours * 3600f);
            if (SupplyPodActive) AdvanceSupplyPod(workHours * 3600f);

            // HGW-407 survival: ice, air and the ship battery every hour; the colonist day every 24 h, as on the colony clock.
            AdvancePowerHours(hours);
            geoscapeLifeHourFrac += hours;
            int lifeHours = (int)Math.Floor(geoscapeLifeHourFrac);
            geoscapeLifeHourFrac -= lifeHours;
            for (int i = 0; i < lifeHours && !ContractCancelled; i++) AdvanceGeoscapeLifeHour();
            if (lifeHours > 0) geoscapeShortageCheck = true;

            // Once a day, as SettleDay does at midnight.
            geoscapeCampDayFrac += days;
            while (geoscapeCampDayFrac >= 1f && !ContractCancelled)
            {
                geoscapeCampDayFrac -= 1f;
                if (rtWeekRolled) ResetRealtimeWeek();
                EatAndWasteDay(new List<MainGameColonist>(Roster), ref rtWasteProcessed, ref rtDaysOverWaste);
                SettleDayCore(true);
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
                if (HazardPauseShifts > 0) HazardPauseShifts--;
                DecayStrain(cardStrain);
                DecayStrain(tripStrain);
                if (RoverRepairShifts > 0 && --RoverRepairShifts == 0) log.Add("The pressurized rover is repaired and back in service.");
                if (HopperRepairShifts > 0 && --HopperRepairShifts == 0) log.Add("The hopper is repaired and cleared to fly.");
                TickTravel(log);
                TickRoverRecon(log);
                foreach (var s in planetSectors)
                    if (s.Founded && s.FloodShifts > 0) s.FloodShifts--;
                ApplyCampFlood(log);
            }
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
                if (rtLog.Count > 60) rtLog.RemoveRange(0, rtLog.Count - 60);
            }
            bool crewWorking = TickLifeSupportHour();
            SettleScale = 1f / HoursPerOldWeek;
            try
            {
                int gen = EnergyGeneration();
                if (Energy < gen) Energy = Math.Min(gen, Energy + Math.Max(0, Slice("energy", gen)));
                else if (Energy > gen) Energy = gen;
                if (crewWorking && ProcessingMode == MainGameProcessingMode.WaterFromSulfate) SettleSulfateProcessing();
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
        public float GeoscapeShortageDays(GeoscapeShortageKind kind)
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
                            if (t.Broken || !IsPowered(t.Index)) continue;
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
                            if (t.Broken || !IsPowered(t.Index)) continue;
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
                return d * 24.0 <= (warned ? GeoscapePowerWarnHours * 1.5 : GeoscapePowerWarnHours)
                    || (ShipBatteryPercent <= (warned ? EarlyPowerBatteryPercent + 15 : EarlyPowerBatteryPercent));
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
                if (k != pick) more += (more.Length > 0 ? ", " : " Also low: ") + k.ToString().ToLowerInvariant();
            }
            if (more.Length > 0) more += ".";
            evt = new MainGameGeoscapeEvent
            {
                Kind = MainGameGeoscapeEventKind.ColonyCrisis,
                Header = "SHORTAGE WARNING",
                Title = s.Title,
                Detail = s.Fix + more,
                SectorIndex = ActiveCampIndex,
                ActionLabel = "Return to Camp"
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
            var s = new GeoscapeShortage { Kind = k };
            switch (k)
            {
                case GeoscapeShortageKind.Air:
                    s.Title = Oxygen <= 0 ? "Air has run out" : "Air runs out " + ShortageIn(d);
                    if (DarkBuildingFix(MainGameBuildingId.Oxygen, "Atmosphere Processor", ref s)) break;
                    if (CountSitesOf(MainGameBuildingId.Oxygen) > 0) { s.Fix = "An Atmosphere Processor is being built. Keep the crew working."; break; }
                    if (IceStock <= 0 && CountFinished(MainGameBuildingId.Oxygen) > 0) { AquiferFix(ref s, "The Atmosphere Processor needs ice. "); break; }
                    BuildFix(MainGameBuildingId.Oxygen, "Atmosphere Processor", ref s, "Check the Atmosphere Processor is powered and has ice.");
                    break;
                case GeoscapeShortageKind.Power:
                {
                    double h = ShipBatteryHoursLeft();
                    s.Title = h > 0 ? $"Ship battery runs out in about {DrainLeftText(h)}" : "The ship battery is empty";
                    var sum = GetPowerSummary();
                    if (sum.ScrammedReactors.Count > 0) s.Fix = ScramAwaitingRestart() >= 0 ? "Choose Restart Reactor." : "The reactor restart is under way.";
                    else if (PowerFixAlreadyUnderway()) s.Fix = "New power is on the way. Keep the crew working.";
                    else if (sum.UnconnectedGenerators.Count > 0) s.Fix = "Cable your idle generator to the Starship.";
                    else if (!sum.ShipHasGenerator && AnyGeneratorOnBoard()) s.Fix = "Right-click the Starship and choose Connect Power.";
                    else
                    {
                        var gen = NextGeneratorToSuggest();
                        if (gen == MainGameBuildingId.Kilopower) BuildFix(gen, "Kilopower", ref s, "Add more power.");
                        else if (gen == MainGameBuildingId.WindTurbine) BuildFix(gen, "Windmill", ref s, "Add more power.");
                        else BuildFix(MainGameBuildingId.Solar, "Solar Array", ref s, "Add more power or switch off a building you don't need.");
                    }
                    break;
                }
                case GeoscapeShortageKind.Food:
                    s.Title = AvailableRations <= 0 ? "Food has run out" : "Food runs out " + ShortageIn(d);
                    if (DarkBuildingFix(MainGameBuildingId.Greenhouse, "Solar Greenhouse", ref s)) break;
                    if (FoodProductionUnderway() || CountSitesOf(MainGameBuildingId.OutdoorFarm) > 0) { s.Fix = Cap(FoodFix()); break; }
                    if (OutdoorFarmViable && CanStartBuildingCardFromEvent(MainGameBuildingId.OutdoorFarm, "Outdoor Farm", out _))
                        BuildFix(MainGameBuildingId.OutdoorFarm, "Outdoor Farm", ref s, Cap(FoodFix()));
                    else BuildFix(MainGameBuildingId.Greenhouse, "Greenhouse", ref s, Cap(FoodFix()));
                    break;
                case GeoscapeShortageKind.Water:
                    s.Title = d <= 0f ? "Water has run out" : "Water runs out " + ShortageIn(d);
                    AquiferFix(ref s, "");
                    break;
                case GeoscapeShortageKind.Waste:
                    s.Title = d <= 0f ? "Waste is overflowing" : "Waste overflows " + ShortageIn(d);
                    if (DarkBuildingFix(MainGameBuildingId.WasteRecycler, "Waste Recycler", ref s)) break;
                    if (NeedsAnotherWasteRecycler() && WasteRecyclerOfflineCount == 0)
                        BuildFix(MainGameBuildingId.WasteRecycler, "Waste Recycler", ref s, Cap(WasteFix()));
                    else s.Fix = Cap(WasteFix());
                    break;
            }
            return s;
        }

        bool DarkBuildingFix(MainGameBuildingId id, string name, ref GeoscapeShortage s)
        {
            foreach (var t in Board.Tiles)
            {
                if (t.Building != id || SiteOnTile(t.Index)) continue;
                if (t.Broken) { s.Fix = $"Repair the broken {name}."; return true; }
                if (IsPowered(t.Index)) continue;
                s.Fix = CableWorkPending(t.Index) ? $"The cord crew is cabling the {name}."
                    : NeedsPowerConnection(t.Index) ? $"Right-click the {name} and choose Connect Power."
                    : $"The {name} has no power. Add more power.";
                return true;
            }
            return false;
        }

        void AquiferFix(ref GeoscapeShortage s, string lead)
        {
            if (DarkBuildingFix(MainGameBuildingId.Aquifer, "Ice Aquifer", ref s)) { s.Fix = lead + s.Fix; return; }
            if (AquiferUnderConstruction()) { s.Fix = lead + "An Ice Aquifer is being built. Keep the crew working."; return; }
            if (HasOpenSurveyedAquiferDeposit()) BuildFix(MainGameBuildingId.Aquifer, "Aquifer", ref s, "Build another Ice Aquifer.");
            else s.Fix = UnscannedAnomalyCount(ActiveCampIndex) > 0 ? "Scan a ? in this region to find more ice." : "Find more ice and build an Ice Aquifer.";
            s.Fix = lead + s.Fix;
        }

        void BuildFix(MainGameBuildingId id, string key, ref GeoscapeShortage s, string fallback)
        {
            string name = MainGameData.Get(id).DisplayName;
            if (CanStartBuildingCardFromEvent(id, key, out string why))
            {
                s.Fix = (CountFinished(id) > 0 ? "Build another " : "Build a ") + name + ".";
                if (name.StartsWith("A") || name.StartsWith("I") || name.StartsWith("O")) s.Fix = s.Fix.Replace("Build a ", "Build an ");
                s.CardKey = key;
                var deck = GameDevTV.RTS.Player.CardDeckController.Instance;
                int idx = GameDevTV.RTS.UI.Containers.BottomBarActionsUI.FindHandBuildingCard(key, id);
                if (deck != null && idx >= 0 && !string.IsNullOrEmpty(deck.Hand[idx].cardName)) s.CardKey = deck.Hand[idx].cardName;
                s.Button = "Build " + name;
                return;
            }
            int cost = PlacementCost(id), have = GetStock(MainGameResourceId.Minerals);
            if (Unlocked.Contains(id) && cost > have) s.Fix = $"Gather {cost - have} more Materials for a {name}.";
            else s.Fix = fallback;
        }
    }
}
