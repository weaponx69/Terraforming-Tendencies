using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK item 44 (Brian t716u, 2026-12-16: "Can we take everything off weeks and move it to realtime?").
    /// On the real-time clock nothing waits for a weekly lump any more. Every game hour, production that used to land at
    /// week end (mines, Regolith Processors, CO2 Collectors, Sabatier Plants, the colony energy pool) runs at its weekly
    /// amount / 168. Every midnight the colonist side (food harvests, water, fatigue, rest, sickness, day off, experience,
    /// Satisfaction and Faith, reactor restarts and caution-ring morale) runs at its weekly amount / 7, and countdowns
    /// that were in weeks count days (1 week = 7 days). Shuttle, storm, supply drop and crew arrivals land at their exact
    /// game time. Balance is unchanged: the per-week totals are the same, only spread out. Unit-test colonies without
    /// <see cref="RealtimeClock"/> keep the old weekly lump (<see cref="SettleScale"/> stays 1).
    /// </summary>
    public sealed partial class MainGameColony
    {
        /// <summary>Hours in the old colony week; weekly amounts become amount / 168 per game hour.</summary>
        public const int HoursPerOldWeek = 168;
        public const int DaysPerOldWeek = 7;

        /// <summary>Share of an old week the running settlement covers: 1 for the weekly lump, 1/168 hourly, 1/7 daily.</summary>
        public float SettleScale { get; private set; } = 1f;

        readonly Dictionary<string, double> sliceAcc = new();
        readonly Dictionary<MainGameResourceId, int> mineGainedThisWeek = new();
        readonly Dictionary<int, int> hungryDaysSettled = new();
        int lastDayWaste, lastDayOverWaste;
        public int RationsMadeThisWeek;

        /// <summary>
        /// A weekly amount scaled to the running settlement. The fraction carries over to the next one, so 8 a week on the
        /// hourly settlement gives 1 about every 21 h and exactly 8 over 168 h.
        /// </summary>
        int Slice(string key, int weekly)
        {
            if (SettleScale >= 0.9999f || weekly == 0) return weekly;
            sliceAcc.TryGetValue(key, out double acc);
            acc += weekly * (double)SettleScale;
            int whole = (int)(acc + (acc >= 0 ? 1e-9 : -1e-9)); // toward zero
            sliceAcc[key] = acc - whole;
            return whole;
        }

        /// <summary>A weekly chance (0-1) as the chance for the running settlement, so the odds over a week are unchanged.</summary>
        double SliceChance(double weeklyChance)
        {
            if (SettleScale >= 0.9999f) return weeklyChance;
            weeklyChance = Math.Clamp(weeklyChance, 0.0, 1.0);
            return 1.0 - Math.Pow(1.0 - weeklyChance, SettleScale);
        }

        /// <summary>A countdown that was in weeks, in the units the settlement counts down: days on the real-time clock.</summary>
        public int CycleCount(int weeks) => RealtimeClock ? weeks * DaysPerOldWeek : weeks;

        /// <summary>Days a countdown stands for (rest, sick, scram), for text.</summary>
        public int CycleDays(int count) => RealtimeClock ? count : count * DaysPerOldWeek;

        /// <summary>Every game hour (real-time clock): the production that used to land in one weekly lump, at weekly / 168.</summary>
        public void SettleProductionHour()
        {
            if (!RealtimeClock || ContractCancelled) return;
            if (MainGameStep >= MainGameData.MainGameSteps && !TerraformChapterActive) return;
            SettleScale = 1f / HoursPerOldWeek;
            try
            {
                SettleIndustryHour();
                TickRemoteWarmingRigs(); // Slice 2: remote warming rig construction runs in continuous hours
                TickCampAutoModeHour(); // Slice 3: per-camp AUTO mode routine upkeep, repairs & convoys in continuous hours
                TickExploitHour(); // M83: processing retarget timer + sulfate baking, continuous hours
                TickHeaterAndPumpHour(); // M85/M86: Moderate Heater warming + Water Pump melt + stalled-melt voice
                TickExterminateSliceHour(); // M88-M92: crisis complaints, round events, rival claims, colonist petitions
                TickTerraformHour(); // HGW-339: continuous real-time planetary physics & megaproject progress
            }
            finally { SettleScale = 1f; }
        }

        /// <summary>One game hour of mines, Regolith Processors, CO2 Collectors, Sabatier Plants and the energy pool.
        /// Shared by the colony clock and Globe time; the caller sets SettleScale.</summary>
        readonly List<(MainGameResourceId type, Func<int, int> take)> mineHourSnapshot = new();
        readonly Dictionary<MainGameResourceId, string> mineSliceKeys = new();

        void SettleIndustryHour()
        {
            if (ColonistsWorking)
            {
                mineHourSnapshot.Clear();
                mineHourSnapshot.AddRange(mineSources);
                foreach (var (type, take) in mineHourSnapshot)
                {
                    if (take == null) continue;
                    if (!mineSliceKeys.TryGetValue(type, out string mineKey))
                    {
                        mineKey = "mine:" + type;
                        mineSliceKeys[type] = mineKey;
                    }
                    int want = Slice(mineKey, MineHarvestWanted(type));
                    if (want <= 0) continue;
                    int gained = take(want);
                    if (gained <= 0) continue;
                    CreditMineOutput(type, gained); // M82/M83: hematite -> Iron + Materials, sulfate -> Sulfate
                    mineGainedThisWeek.TryGetValue(type, out int had);
                    mineGainedThisWeek[type] = had + gained;
                }
                SettleRegolithProcessors(null);
                SettleCo2Collectors(null);
                SettleSabatierPlants(null);
            }
            // The colony energy pool fills toward its output, a 168th an hour, instead of refilling at week end.
            int gen = lifeHourCacheActive ? lifeHourEnergyGen : EnergyGeneration();
            if (Energy < gen) Energy = Math.Min(gen, Energy + Math.Max(0, Slice("energy", gen)));
            else if (Energy > gen) Energy = gen;
        }

        /// <summary>Every midnight (real-time clock): the colonist side of the old week, at weekly / 7.</summary>
        public void SettleDay() => SettleDayCore(false);

        /// <summary>HGW-407: on Globe time (<paramref name="geoscape"/>) the systems Globe time already runs are skipped.</summary>
        readonly List<string> settleDayLogScratch = new();
        readonly Dictionary<int, int> settleCumulativeScratch = new();

        void SettleDayCore(bool geoscape)
        {
            if (!RealtimeClock || ContractCancelled) return;
            if (MainGameStep >= MainGameData.MainGameSteps && !TerraformChapterActive) return;
            settleDayLogScratch.Clear();
            var log = settleDayLogScratch;
            SettleScale = 1f / DaysPerOldWeek;
            BeginPowerSolvePin();
            try
            {
                bool crewWorking = ColonistsWorking;
                if (geoscape)
                {
                    AssignJobs(null);
                    TickCableJob(log, false);
                    bool scrammed = AnyReactorScrammed();
                    SettleReactors(log, crewWorking);
                    if (scrammed || AnyReactorScrammed()) MarkPowerDirty();
                }
                else
                {
                    AssignJobs(log);
                    SettleSites(log, advance: false);
                    TickCableJob(log, crewWorking);
                    SettleRepairs(log, false);
                    TickHydroRack(log, advance: false);
                    TickCrewQuarters(log, advance: false);
                    TickWorkshop(log, advance: false);
                    SettleReactors(log, crewWorking);
                }

                // Waste and hunger since the last midnight settle (TickHour eats and makes waste at each midnight).
                rtWasteForWeek = Math.Max(0, rtWasteProcessed - lastDayWaste);
                rtOverWasteForWeek = Math.Max(0, rtDaysOverWaste - lastDayOverWaste);
                lastDayWaste = rtWasteProcessed;
                lastDayOverWaste = rtDaysOverWaste;
                settleCumulativeScratch.Clear(); var cumulative = settleCumulativeScratch;
                foreach (var c in Roster)
                {
                    cumulative[c.Id] = c.HungryDaysThisWeek;
                    hungryDaysSettled.TryGetValue(c.Id, out int done);
                    c.HungryDaysThisWeek = Math.Max(0, c.HungryDaysThisWeek - done);
                }
                geoscapeSettling = geoscape;
                try { SettleNeeds(log, crewWorking); }
                finally { geoscapeSettling = false; }
                foreach (var c in Roster)
                {
                    if (!cumulative.TryGetValue(c.Id, out int all)) continue;
                    c.HungryDaysThisWeek = all;
                    hungryDaysSettled[c.Id] = all;
                }

                Research?.AddCuriosityProgress(Slice("curiosity", CuriosityResearchBonus()));
                if (!geoscape) TickResearch(log);

                bool airCritical = rtAirCriticalDay;
                ApplySatisfaction(airCritical);
                ApplyFaith(airCritical, rtProcessorProducedDay);
                rtAirCriticalDay = rtProcessorProducedDay = false;
                stepMarked = MainGameStep;
                AssignJobs(log);
                // Sustained blackout (empty battery + power deficit) drains morale/faith and cancels contract if unrecovered.
                if (IsShipGridBlackout())
                {
                    blackoutDays++;
                    ApplyMoraleAndRecompute(-8);
                    Faith = Math.Max(0, Faith - 10);
                    log.Add($"BLACKOUT (day {blackoutDays}): ship battery empty with power deficit (-8 Satisfaction, -10 Faith).");
                }
                else
                {
                    blackoutDays = 0;
                }

                // Bankrupt/stalled colony: 0 Materials with no active Materials income decays Faith and cancels contract.
                if ((TerraformChapterActive || Week >= 2) && GetStock(MainGameResourceId.Minerals) <= 0 && !HasWorkingMaterialsIncome())
                {
                    insolventDays++;
                    if (insolventDays >= 3)
                    {
                        Faith = Math.Max(0, Faith - 8);
                        ApplyMoraleAndRecompute(-4);
                        log.Add($"CORPORATE AUDIT (day {insolventDays}): 0 Materials and no Materials income (-8 Faith, -4 Satisfaction).");
                    }
                }
                else
                {
                    insolventDays = 0;
                }

                if (TerraformChapterActive && !geoscape) TickTerraformDay(log); // HGW-339: daily continuous milestone, ship & deadline checks

                // Brian 2026-12-23: loss conditions apply in every stage until Mars is a living planet.
                if (!LivingPlanetWon)
                {
                    if (Oxygen <= 0)
                        CancelContract("The corporation cancelled the contract. The mission ran out of air.");
                    else if (blackoutDays >= 5)
                        CancelContract("The corporation cancelled the contract. Sustained colony blackout left life support unpowered.");
                    else if (insolventDays >= 10)
                        CancelContract("The corporation cancelled the contract. The colony went bankrupt with 0 Materials and no income.");
                    else if (Satisfaction <= 0)
                        CancelContract("The corporation cancelled the contract. Colonist satisfaction is too low.");
                    else if (Faith <= 0 && !TryExtendContractForAirReserves(O2Need(), log))
                        CancelContract("The corporation lost faith in this mission and cancelled the contract.");
                }
                if (ContractCancelled) log.Add(ContractMessage);
            }
            finally { SettleScale = 1f; EndPowerSolvePin(); }

            // The 7-day report gets each event once; production totals are added when the report is written.
            foreach (var line in log)
            {
                if (string.IsNullOrEmpty(line) || line.StartsWith("+")) continue;
                // Same kind of line as an earlier day (same opening words): keep only the newest.
                string head = line.Length > 24 ? line.Substring(0, 24) : line;
                int at = rtLog.FindIndex(l => l.StartsWith(head));
                if (at >= 0) rtLog.RemoveAt(at);
                rtLog.Add(line);
            }
        }

        void ResetContinuousWeek()
        {
            mineGainedThisWeek.Clear();
            hungryDaysSettled.Clear();
            lastDayWaste = lastDayOverWaste = 0;
            RationsMadeThisWeek = 0;
        }

        /// <summary>Production lines for the 7-day report (the hourly settlement keeps its per-hour lines out of it).</summary>
        void AppendPeriodProduction(List<string> log)
        {
            foreach (var kv in mineGainedThisWeek)
                if (kv.Value > 0) log.Add($"+{kv.Value} {MainGameResourceIdUtil.ToTypeName(kv.Key)} from mines over the last 7 days.");
            if (RegolithMaterialsThisWeek > 0)
                log.Add($"+{RegolithMaterialsThisWeek} Materials and +{RegolithIronThisWeek} iron from regolith processing over the last 7 days.");
            if (Co2CollectedThisWeek > 0) log.Add($"+{Co2CollectedThisWeek} CO2 collected from the air over the last 7 days.");
            if (MethaneMadeThisWeek > 0 || OxidizerMadeThisWeek > 0)
                log.Add($"+{MethaneMadeThisWeek} methane and +{OxidizerMadeThisWeek} oxygen fuel from the Sabatier plant over the last 7 days.");
            if (RationsMadeThisWeek > 0) log.Add($"+{RationsMadeThisWeek} rations grown over the last 7 days.");
        }

        /// <summary>
        /// The 7-day mark on the real-time clock. Nothing is settled in a lump here any more: the report collects what
        /// happened, the calendar counter moves, and the timed events whose mark this is (shuttle, storm, supply drop,
        /// crew arrival) land.
        /// </summary>
        List<string> EndWeekRealtime()
        {
            var log = new List<string>();
            TakeRealtimeWeek(log, out _, out _, out _, out _);
            AppendPeriodProduction(log);
            ResetContinuousWeek();
            ResetRegolithWeek();
            ResetCo2Week();
            ResetSabatierWeek();
            SettleShipBattery(log);

            if (!ShuttleLanded && ShuttleLandWeek >= 0 && Week + 1 >= ShuttleLandWeek)
            {
                ShuttleLanded = true;
                AddShuttleColonists(MainGameData.MainGameShuttleSize);
                log.Add($"{MainGameData.MainGameShuttleSize} colonists landed");
                MainGameRadioChatter.OnShuttleLanded(this, MainGameData.MainGameShuttleSize);
            }
            ArriveRequestedCrew(log);
            LandSupplyDrop(log);
            if (MainGameStep <= 5 && StormLandWeek >= 0 && !DustStormActive && StormLandWeek - Week <= 3 && Week + 1 < StormLandWeek)
                MainGameRadioChatter.OnDustStormIncoming(this);
            if (MainGameStep <= 5 && StormLandWeek >= 0 && Week + 1 >= StormLandWeek)
            {
                bool stormArrived = !DustStormActive;
                DustStormActive = true;
                if (stormArrived) MainGameRadioChatter.OnDustStormHere(this);
            }

            Week++;
            AssignJobs(log);

            stormGraceEndOfWeekPass = true;
            try { StoryCheck(log); }
            finally { stormGraceEndOfWeekPass = false; }
            stepMarked = MainGameStep;
            if (TerraformChapterActive)
            {
                // Planetary physics, megaprojects, population ships, deadlines & milestones now run continuously
                // in SettleProductionHour / SettleDay; only periodic camp trade & hazard/ground summaries remain here.
                TickTerraform(log);
                TickHazards(log);
                TickCampGround(log);
                RunDependenceContract(log);
            }
            if (Oxygen <= 0 && !LivingPlanetWon && !ContractCancelled)
                CancelContract("The corporation cancelled the contract. The mission ran out of air.");
            if (ContractCancelled)
            {
                if (!log.Contains(ContractMessage)) log.Add(ContractMessage);
            }
            else
                AppendHeadsUp(log);
            MainGameRadioChatter.OnWeekLog(this, log);
            return log;
        }

        // ── Real-time text helpers ──────────────────────────────────────────

        /// <summary>Game hours until the calendar reaches week mark <paramref name="weekMark"/> (when a weekly-scheduled event lands).</summary>
        public double HoursUntilWeekMark(int weekMark)
        {
            if (weekMark < 0) return -1;
            var tl = MainGameTimeLapse.Instance;
            double into = tl != null ? tl.WeekSeconds / MainGameTimeLapse.SecondsPerHour : 0.0;
            return Math.Max(0.0, (weekMark - Week - 1) * (double)HoursPerOldWeek + (HoursPerOldWeek - into));
        }

        /// <summary>Time left on a countdown that ends at a week mark <paramref name="weeksLeft"/> marks away: "9.5 days".</summary>
        public string WeeksLeftSpan(int weeksLeft) => SpanText(HoursUntilWeekMark(Week + Math.Max(1, weeksLeft)));

        /// <summary>"3.5 days" / "14 h" for a span of game hours.</summary>
        public static string SpanText(double hours)
        {
            if (hours < 0) return "";
            if (hours < 1) return "under 1 h";
            if (hours < 48) return $"{Math.Ceiling(hours):0} h";
            double days = hours / 24.0;
            return days < 10 ? $"{days:0.#} days" : $"{Math.Round(days):0} days";
        }

        /// <summary>A whole-week span as days for text: 2 weeks -> "14 days".</summary>
        public static string WeeksAsDays(int weeks) => weeks * DaysPerOldWeek == 1 ? "1 day" : $"{weeks * DaysPerOldWeek} days";

        /// <summary>A weekly rate as a per-day figure for text: 50 a week -> "7.1".</summary>
        public static string PerDay(float weekly)
        {
            float d = weekly / DaysPerOldWeek;
            return Math.Abs(d - (float)Math.Round(d)) < 0.05f ? $"{Math.Round(d):0}" : $"{d:0.#}";
        }
    }
}
