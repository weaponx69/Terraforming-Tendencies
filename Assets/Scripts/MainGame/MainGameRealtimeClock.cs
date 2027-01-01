using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK item 37 (Brian t122u): the colony runs on a real 24 h clock. Opt-in per colony (<see cref="RealtimeClock"/>,
    /// switched on by the controller) so unit-test colonies keep the weekly lump model.
    /// Every game hour: aquifers, Atmosphere Processors and breathing run at their weekly amounts / 168 (life support
    /// never stops); in work hours a crewed site gains one work hour. Every midnight the colony eats and makes waste
    /// for that day. PK item 44: everything else that used to wait for the weekly settlement now runs continuously too
    /// (MainGameContinuousTime.cs); the 7-day mark only writes the report and lands timed events.
    /// </summary>
    public sealed partial class MainGameColony
    {
        public bool RealtimeClock;

        /// <summary>Work hours one stored build "week" is worth: 7 workdays of 8 h.</summary>
        public const float WorkHoursPerBuildWeek = 7f * 8f;
        const int HoursPerWeek = 168;

        readonly List<string> rtLog = new();
        readonly Dictionary<int, int> rtAqHours = new(), rtAqGot = new(), rtProcHours = new(), rtProcIce = new(), rtProcAir = new();
        bool rtWeekRolled = true;
        int rtHours, rtBreathed, rtWasteProcessed, rtDaysOverWaste;
        bool rtAirCritical, rtProcessorProduced;
        /// <summary>PK item 44: air critical / processor produced since the last midnight settle (daily Faith and Satisfaction).</summary>
        bool rtAirCriticalDay, rtProcessorProducedDay;

        /// <summary>Part C: crew-hours the pad needs (Materials x 2 + 8; set at placement, else worked out from the building).</summary>
        public static float SiteWorkHoursTotal(MainGameSite s)
        {
            if (s == null) return 1f;
            if (s.CrewHoursTotal > 0f) return s.CrewHoursTotal;
            return Mathf.Max(1f, MainGameData.CrewHoursFor(s.Id));
        }

        /// <summary>Progress 0-1 through the current build "week" of work (for the old weekly displays).</summary>
        public float SiteIntraFrac(MainGameSite s)
        {
            if (!RealtimeClock || s == null)
                return MainGameTimeLapse.Instance != null ? MainGameTimeLapse.Instance.WeekProgress01 : 0f;
            return Mathf.Clamp01(s.WorkHours / SiteWorkHoursTotal(s));
        }

        public float SecondAquiferFrac()
        {
            foreach (var s in Board.Sites)
                if (s.Id == MainGameBuildingId.Aquifer) return SiteIntraFrac(s);
            return SiteIntraFrac(null);
        }

        void ResetRealtimeWeek()
        {
            rtWeekRolled = false;
            rtHours = rtBreathed = rtWasteProcessed = rtDaysOverWaste = 0;
            rtAirCritical = rtProcessorProduced = false;
            rtAqHours.Clear(); rtAqGot.Clear(); rtProcHours.Clear(); rtProcIce.Clear(); rtProcAir.Clear();
            IceHarvestedThisWeek = 0;
            AirProducedThisWeek = 0;
            foreach (var c in Roster) c.HungryDaysThisWeek = 0;
        }

        static int Get(Dictionary<int, int> d, int k) => d.TryGetValue(k, out int v) ? v : 0;

        /// <summary>One game hour ended (<paramref name="hourEnded"/> 0-23 is the hour that just finished). True if a site finished.</summary>
        public bool TickHour(int hourEnded)
        {
            if (!RealtimeClock || ContractCancelled) return false;
            if (MainGameStep >= MainGameData.MainGameSteps && !TerraformChapterActive) return false;
            bool crewWorking = TickLifeSupportHour();

            bool finished = false;
            // HGW-233: while the crew is stopped (Satisfaction under the work threshold), emergency survival pads
            // (food, water, power) and a Hydroponics Rack fit still advance, so a colony can build its way out.
            if (MainGameWorkday.IsWorkHour(hourEnded + 0.5f) && !OutdoorWorkPaused)
            {
                // Idle crew claim waiting pads during the workday too. Before, job assignment only ran at midnight,
                // placement, or when a build finished, so pads left waiting overnight (or loaded from a save) sat
                // "Waiting for crew" through the whole workday while builders stood idle.
                if (Board.Sites.Count > 0) AssignJobs(null);
                for (int i = Board.Sites.Count - 1; i >= 0; i--)
                {
                    var s = Board.Sites[i];
                    if (!crewWorking && !SiteWorksDuringStrike(s)) continue;
                    if (IsSiteWaitingForPrint(s)) continue;
                    if (!SiteCrewed(s)) continue;
                    // Part C: one crew-hour per builder on the pad. Dust storm: outdoor builds run at 0.5x (Brian t907u).
                    s.WorkHours += SiteCrewWorkRate(s) * OutdoorStormBuildMult; // substitutes work at 25% (Brian 2026-12-20)
                    if (s.WorkHours + 1e-3f < SiteWorkHoursTotal(s)) continue;
                    s.WeeksDone = s.WeeksTotal;
                    CompleteSite(s, rtLog);
                    finished = true;
                }
                // Part C: ship fits, repairs and research also run hour by hour in work hours.
                if (crewWorking)
                {
                    if (TickShipFitsHour(rtLog)) finished = true;
                    else NoteShipFitWaiting(rtLog);
                    TickRepairsHour(rtLog);
                    TickResearchHour(rtLog);
                    TickRegolithBurialWorkHour(rtLog); // HGW-357: regolith burial crews, continuous work hours
                    TickCampPathWorkHour(rtLog); // HGW-358: camp path crew grades ordered tiles, continuous work hours
                    CreditRoleExperienceHour(rtLog); // Brian 2026-12-20: substitutes learn the role they cover
                }
                else if (HydroJobActive && TickShipFitsHour(rtLog)) finished = true; // HGW-233: hydro fit is a food build
                if (finished) AssignJobs(null);
                AnnounceFinishedBuilds();
            }

            if (hourEnded == 23)
            {
                var order = new List<MainGameColonist>(Roster);
                EatAndWasteDay(order, ref rtWasteProcessed, ref rtDaysOverWaste);
            }
            // PK item 44: the old weekly lump now runs continuously (hourly production, the colonist side at midnight).
            SettleProductionHour();
            if (hourEnded == 23) { SettleDay(); TickRegolithBurialDay(rtLog); } // HGW-357: daily cosmic-ray dose
            return finished;
        }

        /// <summary>One game hour of ice pumping, air making and breathing. Shared by the colony clock and Globe time.</summary>
        bool lifeHourCacheActive;
        int lifeHourEnergyGen;
        readonly List<MainGameTile> lifeHourAquifers = new();
        readonly List<MainGameTile> lifeHourRevealedIce = new();
        readonly List<MainGameTile> lifeHourOxygen = new();
        readonly List<MainGameTile> lifeHourRegolith = new();
        readonly List<MainGameTile> lifeHourCo2 = new();
        readonly List<MainGameTile> lifeHourSabatier = new();

        void BeginLifeHourTileCache()
        {
            lifeHourAquifers.Clear();
            lifeHourRevealedIce.Clear();
            lifeHourOxygen.Clear();
            lifeHourRegolith.Clear();
            lifeHourCo2.Clear();
            lifeHourSabatier.Clear();
            var tiles = Board.Tiles;
            for (int i = 0; i < tiles.Count; i++)
            {
                var t = tiles[i];
                if (t.Revealed && (t.Feature == MainGameFeature.Ice || t.Feature == MainGameFeature.Glacier))
                    lifeHourRevealedIce.Add(t);
                if (t.Broken || t.Building == MainGameBuildingId.None) continue;
                switch (t.Building)
                {
                    case MainGameBuildingId.Aquifer: lifeHourAquifers.Add(t); break;
                    case MainGameBuildingId.Oxygen: lifeHourOxygen.Add(t); break;
                    case MainGameBuildingId.RegolithProcessor: lifeHourRegolith.Add(t); break;
                    case MainGameBuildingId.Co2Collector: lifeHourCo2.Add(t); break;
                    case MainGameBuildingId.SabatierPlant: lifeHourSabatier.Add(t); break;
                }
            }
            lifeHourEnergyGen = EnergyGeneration();
            lifeHourCacheActive = true;
        }

        void EndLifeHourTileCache()
        {
            lifeHourCacheActive = false;
        }

        bool TickLifeSupportHour()
        {
            if (rtWeekRolled) ResetRealtimeWeek();
            rtHours = Math.Min(HoursPerWeek, rtHours + 1);
            bool crewWorking = ColonistsWorking;

            if (crewWorking)
            {
                var aqList = lifeHourCacheActive ? lifeHourAquifers : Board.Tiles;
                foreach (var t in aqList)
                {
                    if (t.Building != MainGameBuildingId.Aquifer || t.Broken) continue;
                    if (!IsPowered(t.Index)) continue; // 5 kW: a dark aquifer pumps nothing
                    int cap = MainGameData.Get(MainGameBuildingId.Aquifer).IceHarvestPerWeek;
                    if (t.Bypassed) cap /= 2; // breakdown decision events: jury-rigged, half output
                    int h = Get(rtAqHours, t.Index) + 1;
                    rtAqHours[t.Index] = h;
                    int due = cap * h / HoursPerWeek - Get(rtAqGot, t.Index);
                    if (due <= 0) continue;
                    rtAqGot[t.Index] = Get(rtAqGot, t.Index) + due;
                    int gained = 0;
                    bool hasDepletedIce = false;
                    var iceList = lifeHourCacheActive ? lifeHourRevealedIce : Board.Tiles;
                    foreach (var ice in iceList)
                    {
                        if (!ice.Revealed) continue;
                        if (ice.Feature != MainGameFeature.Ice && ice.Feature != MainGameFeature.Glacier) continue;
                        if (Dist(t.Index, ice.Index) > MainGameData.HarvestRange) continue;
                        if (ice.DepositLeft <= 0) { hasDepletedIce = true; continue; }
                        int take = Math.Min(due - gained, ice.DepositLeft);
                        ice.DepositLeft -= take;
                        gained += take;
                        if (gained >= due) break;
                    }
                    // M84 Secondary Deep Vein: depleted ice pads tap the deep subsurface ice aquifer at full pump rate
                    // (aquifers cannot take Deep-Core mine upgrades, and 55% is below 2-processor life support + Sabatier).
                    if (gained < due && hasDepletedIce)
                    {
                        gained = due;
                    }
                    IceStock += gained;
                    IceHarvestedThisWeek += gained;
                }

                var oxList = lifeHourCacheActive ? lifeHourOxygen : Board.Tiles;
                foreach (var t in oxList)
                {
                    if (t.Building != MainGameBuildingId.Oxygen || t.Broken) continue;
                    if (!IsPowered(t.Index)) continue;
                    if (IsShipGridBlackout() && PowerGridAt(t.Index) == ShipGrid()) continue;
                    int h = Get(rtProcHours, t.Index) + 1;
                    int iceDue = IceConsumedFor(t) * h / HoursPerWeek - Get(rtProcIce, t.Index);
                    if (iceDue > 0 && IceStock < iceDue) continue; // starved for ice this hour
                    rtProcHours[t.Index] = h;
                    if (iceDue > 0) { IceStock -= iceDue; rtProcIce[t.Index] = Get(rtProcIce, t.Index) + iceDue; }
                    int airDue = OxygenProducedFor(t) * h / HoursPerWeek - Get(rtProcAir, t.Index);
                    if (airDue > 0)
                    {
                        Oxygen += airDue;
                        rtProcAir[t.Index] = Get(rtProcAir, t.Index) + airDue;
                        AirProducedThisWeek += airDue;
                        rtProcessorProduced = true;
                        rtProcessorProducedDay = true;
                    }
                }
            }

            // Breathing never stops.
            int need = O2Need();
            int breatheDue = need * rtHours / HoursPerWeek - rtBreathed;
            if (breatheDue > 0)
            {
                int take = Math.Min(breatheDue, Oxygen);
                Oxygen -= take;
                rtBreathed += breatheDue;
                if (take < breatheDue) rtAirCriticalDay = true;
                if (take < breatheDue && !rtAirCritical)
                {
                    rtAirCritical = true;
                    rtLog.Add("AIR CRITICAL: not enough oxygen");
                    MainGameRadioChatter.OnLowAir(this);
                }
            }
            return crewWorking;
        }

        int rtAnnounced;

        /// <summary>
        /// Builds and ship fit-outs that finished this hour: show the "Completed ..." line now as a corner note, and
        /// radio it (Hydroponics already radios itself). The line stays in rtLog, so the 7-day report still lists it.
        /// </summary>
        void AnnounceFinishedBuilds()
        {
            if (rtAnnounced > rtLog.Count) rtAnnounced = 0; // the 7-day report emptied the log
            for (; rtAnnounced < rtLog.Count; rtAnnounced++)
            {
                string line = rtLog[rtAnnounced];
                if (string.IsNullOrEmpty(line) || !line.StartsWith("Completed ", StringComparison.Ordinal)) continue;
                GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(line);
                string name = line.Substring("Completed ".Length);
                int cut = name.IndexOf(':');
                if (cut > 0) name = name.Substring(0, cut);
                name = name.Trim();
                if (name.IndexOf("Hydroponics", StringComparison.OrdinalIgnoreCase) < 0)
                    MainGameRadioChatter.OnBuildingOnline(name);
            }
            AnnounceVehicleResearch();
        }

        int vehicleResearchAnnounced;

        /// <summary>
        /// Brian t744u-t745u: when Pressurized Rover or Hopper finishes researching, say where to build it (corner note).
        /// Text only; no rule changes.
        /// </summary>
        void AnnounceVehicleResearch()
        {
            if (vehicleResearchAnnounced > rtLog.Count) vehicleResearchAnnounced = 0; // the 7-day report emptied the log
            for (; vehicleResearchAnnounced < rtLog.Count; vehicleResearchAnnounced++)
            {
                string line = rtLog[vehicleResearchAnnounced];
                if (string.IsNullOrEmpty(line) || !line.StartsWith("Research complete: ", StringComparison.Ordinal)) continue;
                string what = line.Substring("Research complete: ".Length).Trim();
                MainGameVehicle v = what == "Pressurized Rover" ? MainGameVehicle.PressurizedRover
                    : what == "Hopper" ? MainGameVehicle.Hopper : MainGameVehicle.None;
                if (v == MainGameVehicle.None || HasVehicle(v)) continue;
                VehicleCost(v, out int iron, out int mats);
                string note = v == MainGameVehicle.Hopper
                    ? $"Hopper unlocked - open the Planet Map (top right) to build it ({iron} Iron, {mats} Materials). It reaches the polar caps."
                    : $"Pressurized Rover unlocked - open the Planet Map (top right) to build it ({iron} Iron, {mats} Materials).";
                GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(note);
            }
        }

        string rtLastFitWait = "";

        /// <summary>Ship fit-out with nobody working it this work hour: say why, once, until it changes.</summary>
        void NoteShipFitWaiting(List<string> log)
        {
            string why = ShipJobActive ? ShipFitWaitText() : "";
            if (string.IsNullOrEmpty(why)) { rtLastFitWait = ""; return; }
            string job = HydroJobActive ? $"Hydroponics Rack {HydroJobRack() + 1}" : $"Crew Quarters {CrewQuartersJob() + 1}";
            string line = $"{job} {why}.";
            if (line == rtLastFitWait) return;
            rtLastFitWait = line;
            log?.Add(line);
        }

        /// <summary>EndWeek in real-time mode: hand over the hourly log and flags, and mark the week rolled.</summary>
        void TakeRealtimeWeek(List<string> log, out bool airCritical, out bool processorProduced, out int wasteProcessed, out int daysOverWaste)
        {
            log.AddRange(rtLog);
            rtLog.Clear();
            airCritical = rtAirCritical;
            processorProduced = rtProcessorProduced;
            wasteProcessed = rtWasteProcessed;
            daysOverWaste = rtDaysOverWaste;
            if (AirProducedThisWeek > 0) log.Add($"+{AirProducedThisWeek} air over the last 7 days from the Atmosphere Processor.");
            rtWeekRolled = true;
        }
    }
}
