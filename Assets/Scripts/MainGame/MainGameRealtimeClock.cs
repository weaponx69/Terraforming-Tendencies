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
    /// for that day. Mines, refineries, greenhouse/rack harvests, research, shuttle, storm, hazards and the contract
    /// stay in the weekly settlement (EndWeek), which runs after day 7.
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
            if (rtWeekRolled) ResetRealtimeWeek();
            rtHours = Math.Min(HoursPerWeek, rtHours + 1);
            bool crewWorking = ColonistsWorking;

            if (crewWorking)
            {
                foreach (var t in Board.Tiles)
                {
                    if (t.Building != MainGameBuildingId.Aquifer || t.Broken) continue;
                    int cap = MainGameData.Get(MainGameBuildingId.Aquifer).IceHarvestPerWeek;
                    int h = Get(rtAqHours, t.Index) + 1;
                    rtAqHours[t.Index] = h;
                    int due = cap * h / HoursPerWeek - Get(rtAqGot, t.Index);
                    if (due <= 0) continue;
                    rtAqGot[t.Index] = Get(rtAqGot, t.Index) + due;
                    int gained = 0;
                    foreach (var ice in Board.Tiles)
                    {
                        if (!ice.Revealed || ice.DepositLeft <= 0) continue;
                        if (ice.Feature != MainGameFeature.Ice && ice.Feature != MainGameFeature.Glacier) continue;
                        if (Dist(t.Index, ice.Index) > MainGameData.HarvestRange) continue;
                        int take = Math.Min(due - gained, ice.DepositLeft);
                        ice.DepositLeft -= take;
                        gained += take;
                        if (gained >= due) break;
                    }
                    IceStock += gained;
                    IceHarvestedThisWeek += gained;
                }

                foreach (var t in Board.Tiles)
                {
                    if (t.Building != MainGameBuildingId.Oxygen || t.Broken) continue;
                    if (!IsPowered(t.Index)) continue;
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
                if (take < breatheDue && !rtAirCritical)
                {
                    rtAirCritical = true;
                    rtLog.Add("AIR CRITICAL: not enough oxygen");
                    MainGameRadioChatter.OnLowAir(this);
                }
            }

            bool finished = false;
            if (MainGameWorkday.IsWorkHour(hourEnded + 0.5f) && crewWorking && HazardPauseShifts <= 0)
            {
                for (int i = Board.Sites.Count - 1; i >= 0; i--)
                {
                    var s = Board.Sites[i];
                    if (!SiteCrewed(s)) continue;
                    s.WorkHours += SiteCrewRate(s); // Part C: one crew-hour per builder on the pad
                    if (s.WorkHours + 1e-3f < SiteWorkHoursTotal(s)) continue;
                    s.WeeksDone = s.WeeksTotal;
                    CompleteSite(s, rtLog);
                    finished = true;
                }
                // Part C: ship fits, repairs and research also run hour by hour in work hours.
                if (TickShipFitsHour(rtLog)) finished = true;
                TickRepairsHour(rtLog);
                TickResearchHour(rtLog);
                if (finished) AssignJobs(null);
            }

            if (hourEnded == 23)
            {
                var order = new List<MainGameColonist>(Roster);
                EatAndWasteDay(order, ref rtWasteProcessed, ref rtDaysOverWaste);
            }
            return finished;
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
            if (AirProducedThisWeek > 0) log.Add($"+{AirProducedThisWeek} air this week from the Atmosphere Processor.");
            rtWeekRolled = true;
        }
    }
}
