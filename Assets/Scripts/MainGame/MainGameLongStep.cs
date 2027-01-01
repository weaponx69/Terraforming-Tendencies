using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-409: settings for the event-driven long-step Globe simulator. Nothing here depends on a particular
    /// terraforming rate; the planet model is plugged in through <see cref="IMainGameLongStepPlanet"/>.
    /// </summary>
    public static class MainGameLongStepData
    {
        /// <summary>The one switch for the faster Globe speeds and longer skips.</summary>
        public static bool Enabled = true;

        /// <summary>Longest single step, so coupled processes stay in step with each other.</summary>
        public const double MaxStepYears = 100.0;
        /// <summary>First step while the planet's rates are still being observed.</summary>
        public const double ProbeStepYears = 0.25;
        /// <summary>Steps this short use the ordinary daily Globe simulation.</summary>
        public const double DailyBelowDays = 2.0;
        /// <summary>Days of the ordinary camp simulation used to measure net rates.</summary>
        public const int SampleDays = 7;
        /// <summary>Safety bound on steps in one call.</summary>
        public const int MaxStepsPerCall = 20000;
        /// <summary>Horizon used by Next Event when no deadline is ahead.</summary>
        public const double OpenHorizonYears = 100000.0;

        /// <summary>Days of need a stable colony stores of food, water, air and ice during long steps.</summary>
        public const int SupplyReserveDays = 365;

        /// <summary>Storage cap for each industrial stock during long steps: ten of the costliest planetary project.</summary>
        public static int StockCap
        {
            get
            {
                int most = 100;
                var all = MainGameWorksData.Projects;
                for (int i = 0; i < all.Length; i++)
                    if (i != (int)MainGamePlanetProject.GhgExpansion) most = Math.Max(most, all[i].Cost);
                return most * 10;
            }
        }

        /// <summary>Faster Globe speeds in real units, unlocked as the Ages lengthen.</summary>
        public static (string label, float daysPerSec, MarsEra from)[] FastSpeeds => MainGameRealisticPlanetData.Enabled ? RealisticFastSpeeds : LegacyFastSpeeds;

        static readonly (string label, float daysPerSec, MarsEra from)[] RealisticFastSpeeds =
        {
            ("1 yr/s", 365f, MarsEra.FrontierLanding),
            ("10 yr/s", 3650f, MarsEra.FrontierLanding),
            ("100 yr/s", 36500f, MarsEra.AtmosphericDawn),
            ("1,000 yr/s", 365000f, MarsEra.LivingWorld),
        };

        static readonly (string label, float daysPerSec, MarsEra from)[] LegacyFastSpeeds =
        {
            ("1 yr/s", 365f, MarsEra.FrontierLanding),
            ("10 yr/s", 3650f, MarsEra.FrontierLanding),
            ("100 yr/s", 36500f, MarsEra.IndustrialOutposts),
            ("1,000 yr/s", 365000f, MarsEra.AtmosphericDawn),
        };

        public static readonly (string label, float years)[] LongSkips =
        {
            ("+10", 10f), ("+100", 100f), ("+1,000", 1000f), ("+10,000", 10000f),
        };

        /// <summary>Skips sized to the Age: years and decades in Ages I-III, up to a century in Age IV and a millennium in Age V.</summary>
        public static float RealisticSkip(MarsEra era, int slot)
        {
            float[] row = era >= MarsEra.LivingWorld ? SkipV : era >= MarsEra.GreenFrontier ? SkipIV : era >= MarsEra.AtmosphericDawn ? SkipIII : SkipEarly;
            return row[Math.Clamp(slot, 0, row.Length - 1)];
        }
        static readonly float[] SkipEarly = { 1f, 5f, 10f, 25f };
        static readonly float[] SkipIII = { 10f, 25f, 50f, 100f };
        static readonly float[] SkipIV = { 25f, 50f, 100f, 250f };
        static readonly float[] SkipV = { 50f, 100f, 500f, 1000f };

        public static string YearText(int year) => year >= 10000 ? year.ToString("N0") : year.ToString();
    }

    /// <summary>A value the stepper should land on instead of stepping past.</summary>
    public struct MainGameLongStepThreshold
    {
        public string Key;
        public double Value;
        public double Target;
    }

    /// <summary>
    /// The planet side of the long-step simulator. The realistic terraforming model replaces this adapter;
    /// the stepper only asks it to advance and which thresholds are ahead.
    /// </summary>
    public interface IMainGameLongStepPlanet
    {
        void Advance(double years, List<string> log);
        void CollectThresholds(List<MainGameLongStepThreshold> into);
    }

    public sealed partial class MainGameColony
    {
        sealed class CurrentPlanetLongStep : IMainGameLongStepPlanet
        {
            readonly MainGameColony c;
            readonly List<string> parts = new();
            public CurrentPlanetLongStep(MainGameColony colony) { c = colony; }

            public void Advance(double years, List<string> log)
            {
                // Short sub-steps keep the coupled meters (air, heat, water, plants, oxygen) in order.
                int n = Math.Max(1, (int)Math.Ceiling(years / 0.5));
                float sub = (float)(years / n);
                float heater = c.RealtimeClock ? c.ModerateHeaterHeatHere : 0f;
                float pump = c.RealtimeClock ? c.WaterPumpMeltBonusHere : 0f;
                for (int i = 0; i < n; i++)
                {
                    parts.Clear();
                    c.SimulatePlanetPhysicsYears(sub, log, parts, isTimeSkip: !c.RealtimeClock);
                    float hours = sub * MainGameWorksData.HoursPerYear;
                    if (heater > 0f && c.PlanetTemperature < c.TemperatureTarget)
                    {
                        float target = c.TemperatureTarget;
                        float share = Mathf.Clamp01(heater / Mathf.Max(heater, target - MainGameWorksData.BaseTemperature));
                        double k = MainGameWorksData.TempApproachPerShift / 168.0 * share;
                        c.PlanetTemperature = (float)(target - (target - c.PlanetTemperature) * Math.Exp(-k * hours));
                    }
                    if (pump > 0f && c.LiquidWaterPossible && c.PlanetWater < MainGameWorksData.WaterCap)
                        c.PlanetWater = Mathf.Min(MainGameWorksData.WaterCap, c.PlanetWater + pump / 168f * hours);
                }
            }

            public void CollectThresholds(List<MainGameLongStepThreshold> into)
            {
                var goals = MainGameWorksData.Goals;
                if (c.TerraformMilestone >= 0 && c.TerraformMilestone < goals.Length)
                {
                    var g = goals[c.TerraformMilestone];
                    double v = c.LongStepMeter(g.Meter);
                    if (!double.IsNaN(v)) into.Add(new MainGameLongStepThreshold { Key = "goal" + g.Meter, Value = v, Target = g.Target });
                }
                int h = c.SectorOf(MainGameSectorSpecialty.LowlandBasin);
                if (h >= 0 && c.planetSectors[h].Founded)
                {
                    if (!c.FloodWarned) into.Add(new MainGameLongStepThreshold { Key = "floodW", Value = c.PlanetWater, Target = MainGameWorksData.FloodWarnWater });
                    else if (!c.Flooded) into.Add(new MainGameLongStepThreshold { Key = "floodW", Value = c.PlanetWater, Target = MainGameWorksData.FloodWater });
                }
                if (c.HasNextEra)
                    into.Add(new MainGameLongStepThreshold { Key = "pop", Value = c.planetaryPopExact, Target = MainGameEraData.EraMinPopulation(c.NextEra) });
                if (!(AgeEventsOn ? c.cardFlow.ageCrowdWarned : c.longStepCrowdWarned) && c.DistrictHousingHere > 0)
                    into.Add(new MainGameLongStepThreshold { Key = "housing", Value = c.DistrictPopulationHere, Target = c.DistrictHousingHere + 1 });
            }
        }

        IMainGameLongStepPlanet longStepPlanet;
        public IMainGameLongStepPlanet LongStepPlanet
        {
            get => longStepPlanet ??= MainGameRealisticPlanetData.Enabled ? new RealisticPlanetLongStep(this) : new CurrentPlanetLongStep(this);
            set { longStepPlanet = value; longStepRates.Clear(); }
        }

        double LongStepMeter(char m) => m switch
        {
            'P' => PlanetAtmosphere, 'T' => PlanetTemperature, 'W' => PlanetWater, 'C' => PlantCover,
            'O' => PlanetOxygen, 'S' => SoilCleaned, 'N' => PopulationTotal, 'M' => PlanetMaterialsMined,
            'B' => realisticPlanet.S.microbes, 'D' => realisticPlanet.S.diatoms, 'H' => realisticPlanet.S.domeFill, 'L' => realisticPlanet.S.lichen,
            _ => double.NaN
        };

        readonly Dictionary<string, double> longStepRates = new();
        readonly List<MainGameLongStepThreshold> longStepThresholds = new();
        readonly Dictionary<string, double> longStepBefore = new();
        double longStepGrowth = MainGameLongStepData.ProbeStepYears;
        bool longStepping;
        bool longStepSampling;
        int longSampledMaterialSpend, longSampledFoodSent;
        int longStepDailyRun;
        bool longStepUpkeepWarned;
        bool longStepCrowdWarned;
        bool longStepIdleWarned;
        readonly HashSet<int> longStepRemoteWarned = new();
        public int LongStepsTaken { get; private set; }
        public string LongStepLastReason { get; private set; } = "";

        // ── Entry points ──

        /// <summary>Advances Globe time by up to <paramref name="days"/> in large event-to-event steps.</summary>
        public bool AdvanceGeoscapeLong(double days, out MainGameGeoscapeEvent pauseEvent) =>
            AdvanceGeoscapeLong(days, false, out pauseEvent, out _);

        bool inLongAdvance;
        bool AdvanceGeoscapeLong(double days, bool stopOnFinish, out MainGameGeoscapeEvent pauseEvent, out double advanced)
        {
            inLongAdvance = true;
            try { return AdvanceGeoscapeLongCore(days, stopOnFinish, out pauseEvent, out advanced); }
            finally { inLongAdvance = false; }
        }

        bool AdvanceGeoscapeLongCore(double days, bool stopOnFinish, out MainGameGeoscapeEvent pauseEvent, out double advanced)
        {
            pauseEvent = default;
            advanced = 0;
            if (!TerraformChapterActive || ContractCancelled || days <= 0) return false;
            EnsureGlobeAnomalies();
            if (HasDueCampTroubleCard) { pauseEvent = CampTroublePauseEvent(); return true; }
            if (RealtimeClock && Roster.Count > 0 && !ColonistsWorking && !longStepIdleWarned && TryLongStepRemotePause(out pauseEvent)) return true;

            double remaining = days;
            int guard = 0;
            while (remaining > 1e-4 && guard++ < MainGameLongStepData.MaxStepsPerCall)
            {
                // A shortage the player chose to run past, or a colony in trouble, plays out day by day.
                if (LongStepNeedsDaily())
                {
                    if (++longStepDailyRun > 30)
                    {
                        longStepDailyRun = 0;
                        pauseEvent = new MainGameGeoscapeEvent { Kind = MainGameGeoscapeEventKind.ColonyCrisis, Header = "COLONY ALERT",
                            Title = "The colony still needs attention", Detail = "Fix the colony's supplies or stability before advancing at this speed.",
                            SectorIndex = ActiveCampIndex, ActionLabel = "Return to Camp" };
                        return true;
                    }
                    double d = Math.Min(remaining, 1.0);
                    double before = CurrentYearExact;
                    bool ok = AdvanceGeoscapeDays((float)d, out pauseEvent);
                    double moved = (CurrentYearExact - before) * 365.0;
                    advanced += moved; remaining -= d;
                    if (!ok || pauseEvent.HasEvent || ContractCancelled) return ok;
                    if (TryLongStepRemotePause(out pauseEvent)) return true;
                    continue;
                }

                longStepDailyRun = 0;
                if (RealtimeClock && Board != null && !LongStepRatesFresh())
                {
                    // Measure net rates over one ordinary week of camp life.
                    double sample = MainGameLongStepData.SampleDays;
                    double next0 = NextLongStepEventDays(out _);
                    if (next0 > sample + 1)
                    {
                        var s0 = LongStepSnapshot();
                        longSampledMaterialSpend = 0; longSampledFoodSent = 0;
                        double before = CurrentYearExact;
                        bool ok;
                        longStepSampling = true;
                        try { ok = AdvanceGeoscapeDays((float)sample, out pauseEvent); }
                        finally { longStepSampling = false; }
                        double moved = (CurrentYearExact - before) * 365.0;
                        advanced += moved; remaining -= moved;
                        if (!ok || pauseEvent.HasEvent || ContractCancelled) return ok;
                        var s1 = LongStepSnapshot();
                        // One-off spending and outpost transfers are not a daily drain; upkeep and transfers run on their own.
                        s1.stocks[(int)MainGameResourceId.Minerals] += longSampledMaterialSpend;
                        s1.food += longSampledFoodSent;
                        StoreLongStepRates(s0, s1, moved);
                        continue;
                    }
                    double d = Math.Min(remaining, Math.Max(0.05, next0));
                    double b0 = CurrentYearExact;
                    bool ok2 = AdvanceGeoscapeDays((float)d, out pauseEvent);
                    advanced += (CurrentYearExact - b0) * 365.0; remaining -= d;
                    if (!ok2 || pauseEvent.HasEvent || ContractCancelled) return ok2;
                    continue;
                }

                double next = NextLongStepEventDays(out string why);
                double cap = Math.Min(MainGameLongStepData.MaxStepYears, longStepGrowth) * 365.0;
                double step = Math.Min(remaining, Math.Min(cap, next));
                LongStepLastReason = step >= next - 1e-6 ? why : "";

                if (step < MainGameLongStepData.DailyBelowDays && next < MainGameLongStepData.DailyBelowDays)
                {
                    double d = Math.Min(remaining, Math.Max(step, 0.05));
                    double before = CurrentYearExact;
                    bool ok = AdvanceGeoscapeDays((float)d, out pauseEvent);
                    advanced += (CurrentYearExact - before) * 365.0; remaining -= d;
                    if (!ok || pauseEvent.HasEvent || ContractCancelled) return ok;
                    if (TryLongStepRemotePause(out pauseEvent)) return true;
                    continue;
                }

                longStepThresholds.Clear();
                LongStepPlanet.CollectThresholds(longStepThresholds);
                longStepBefore.Clear();
                foreach (var t in longStepThresholds) longStepBefore[t.Key] = t.Value;

                var era0 = CurrentEra;
                int jobs0 = worksJobs.Count;
                var res0 = Research != null ? Research.Active : MainGameResearchId.None;
                int sites0 = Board != null ? Board.Sites.Count : 0;

                bool done;
                longStepping = true;
                try { done = AdvanceGeoscapeDaysChunk((float)step, out pauseEvent); }
                finally { longStepping = false; }
                if (!done) return false;
                advanced += step; remaining -= step;
                LongStepsTaken++;

                longStepThresholds.Clear();
                LongStepPlanet.CollectThresholds(longStepThresholds);
                foreach (var t in longStepThresholds)
                    if (longStepBefore.TryGetValue(t.Key, out double v0)) longStepRates[t.Key] = (t.Value - v0) / step;
                longStepGrowth = Math.Min(MainGameLongStepData.MaxStepYears, longStepGrowth * 2.0);
                if (CurrentEra != era0 || worksJobs.Count != jobs0) longStepGrowth = MainGameLongStepData.ProbeStepYears;

                if (ContractCancelled || pauseEvent.HasEvent) return true;
                if (CurrentEra != era0)
                {
                    longStepGrowth = MainGameLongStepData.ProbeStepYears;
                    pauseEvent = new MainGameGeoscapeEvent
                    {
                        Kind = MainGameGeoscapeEventKind.Milestone, Header = "NEW AGE",
                        Title = MainGameEraData.EraName(CurrentEra),
                        Detail = $"Year {MainGameLongStepData.YearText(Year)}: a new Age begins.",
                        SectorIndex = -1, ActionLabel = "Continue"
                    };
                    return true;
                }
                if (stopOnFinish)
                {
                    string fin = null;
                    var kind = MainGameGeoscapeEventKind.ProjectComplete;
                    if (worksJobs.Count < jobs0) fin = "A planetary project finished";
                    else if (res0 != MainGameResearchId.None && Research.Active != res0) { fin = "Research completed: " + MainGameResearch.DisplayName(res0); kind = MainGameGeoscapeEventKind.ResearchComplete; }
                    else if (Board != null && Board.Sites.Count < sites0) fin = "Construction finished at camp";
                    if (fin != null)
                    {
                        pauseEvent = new MainGameGeoscapeEvent { Kind = kind, Header = "FINISHED", Title = fin, Detail = fin, SectorIndex = ActiveCampIndex, ActionLabel = "Continue" };
                        return true;
                    }
                }
                if (TryLongStepRemotePause(out pauseEvent)) return true;
            }
            return true;
        }

        /// <summary>Time Skip on the long-step simulator.</summary>
        bool TryAdvanceLongSkip(double requestedYears, bool nextEvent, out string summary)
        {
            if (!CanTimeSkip(out string why)) { summary = why; LastSkipNote = why; return false; }
            float t0 = PlanetTemperature, p0 = PlanetAtmosphere, w0 = PlanetWater, c0 = PlantCover, o0 = PlanetOxygen, s0 = SoilCleaned;
            int pop0 = PopulationTotal;
            longStepGrowth = MainGameLongStepData.ProbeStepYears;
            bool ok = AdvanceGeoscapeLong(requestedYears * 365.0, nextEvent, out var evt, out double advanced);
            if (!ok && advanced <= 0)
            {
                summary = evt.HasEvent ? $"Time Skip held: {evt.Title} needs your decision." : "Time Skip held.";
                LastSkipNote = summary;
                return false;
            }
            SkipsTaken++;
            var bits = new List<string>();
            if (Math.Abs(PlanetTemperature - t0) >= 0.05f) bits.Add($"temp {t0:0.0}→{PlanetTemperature:0.0}°C");
            if (Math.Abs(PlanetAtmosphere - p0) >= 0.0005f) bits.Add($"air {p0:0.000}→{PlanetAtmosphere:0.000} atm");
            if (Math.Abs(PlanetWater - w0) >= 0.05f) bits.Add($"water {w0:0.0}→{PlanetWater:0.0}%");
            if (Math.Abs(SoilCleaned - s0) >= 0.05f) bits.Add($"soil {s0:0.0}→{SoilCleaned:0.0}%");
            if (Math.Abs(PlantCover - c0) >= 0.05f) bits.Add($"plants {c0:0.0}→{PlantCover:0.0}%");
            if (Math.Abs(PlanetOxygen - o0) >= 0.005f) bits.Add($"O2 {o0:0.00}→{PlanetOxygen:0.00}{(MainGameRealisticPlanetData.Enabled ? " kPa" : "%")}");
            if (PopulationTotal != pop0) bits.Add($"pop {pop0}→{PopulationTotal}");
            string stop = evt.HasEvent ? (string.IsNullOrEmpty(evt.Title) ? evt.Header : evt.Title) : "";
            float years = (float)(advanced / 365.0);
            summary = $"Year {MainGameLongStepData.YearText(Year)} (+{MainGameWorksData.FormatYears(years)}): {(bits.Count > 0 ? string.Join(", ", bits) : "steady conditions")}."
                + (stop.Length > 0 ? $" [Stopped: {stop}]" : "");
            LastSkipNote = summary;
            if (years >= 5f) QueueTimeSkipCutscene(years, t0, p0, pop0, stop);
            return true;
        }

        double NextEventHorizonYears()
        {
            double horizon = MainGameLongStepData.OpenHorizonYears;
            if (CriticalDeadlineYear > 0) horizon = Math.Min(horizon, Math.Max(1.0, CriticalYearsLeft + 1.0));
            if (!MainGameRealisticPlanetData.Enabled && !WarmingGoalReached && Year < WarmingDeadlineYear) horizon = Math.Min(horizon, WarmingDeadlineYear - CurrentYearExact + 1.0);
            return horizon;
        }

        // ── Next event ──

        bool LongStepNeedsDaily()
        {
            if (!RealtimeClock || Board == null) return false;
            // Structural Cascade Prevention (HGW-414): balanced camps or camps with fixes underway hold steady across long mission advances.
            if (HasColonyStabilizationBuffer() && Satisfaction > 15 && Faith > 15 && (Roster.Count == 0 || ColonistsWorking))
                return false;
            foreach (var k in GeoscapeShortageOrder)
            {
                float d = GeoscapeShortageDays(k);
                if (d < 0f) continue;
                if (geoscapeShortageWarned.Contains(k) || GeoscapeShortageDue(k, false)) return true;
            }
            if (IsShipGridBlackout() || blackoutDays > 0 || insolventDays > 0) return true;
            if (GetStock(MainGameResourceId.Minerals) <= 0 && !HasWorkingMaterialsIncome()) return true;
            if (Satisfaction <= 15 || Faith <= 15 || (Roster.Count > 0 && !ColonistsWorking)) return true;
            return false;
        }

        /// <summary>Days until the next important event.</summary>
        public double NextLongStepEventDays(out string why)
        {
            double best = double.MaxValue;
            string reason = "";
            void At(double d, string r)
            {
                if (double.IsNaN(d) || d < 0) return;
                if (d < best) { best = d; reason = r; }
            }
            void YearAt(double y, string r) { if (y > CurrentYearExact) At((y - CurrentYearExact) * 365.0 + 0.01, r); }

            // Deadlines and their warnings.
            var m = CriticalMission;
            if (MainGameRealisticPlanetData.Enabled)
            {
                int rdl = CriticalDeadlineYear;
                if (rdl > 0)
                {
                    for (int i = 0; i < MainGameRealisticPlanetData.DeadlineWarnShares.Length; i++)
                        if ((realisticPlanet.S.ageWarnMask & (1 << i)) == 0)
                        {
                            double y = rdl - RealisticWarnYears(i);
                            if (y <= CurrentYearExact) At(0.05, "deadline warning");
                            else YearAt(y, "deadline warning");
                        }
                    YearAt(rdl, "critical deadline");
                }
                foreach (double y in realisticPlanet.S.ghgCommissioning) At(Math.Max(0.05, y * 365.0 + 0.01), "ghg commissioning");
            }
            else if (m != null && CriticalDeadlineYear > 0)
            {
                int dl = CriticalDeadlineYear;
                for (int i = 0; i < m.WarnYears.Length; i++)
                    if ((missionWarnMask[(int)m.Era] & (1 << i)) == 0)
                    {
                        double y = dl - m.WarnYears[i];
                        if (y <= CurrentYearExact) At(0.05, "deadline warning");
                        else YearAt(y, "deadline warning");
                    }
                YearAt(dl, "critical deadline");
            }
            else if (HasNextEra)
            {
                int bit = 1 << (int)NextEra;
                if ((EraDeadlineWarnMask & bit) == 0) YearAt(NextEraDeadlineYear - MainGameEraData.EraDeadlineWarnYears, "era warning");
                if ((EraDeadlineMissedMask & bit) == 0) YearAt(NextEraDeadlineYear, "era deadline");
            }
            if (!MainGameRealisticPlanetData.Enabled && !WarmingGoalReached) YearAt(WarmingDeadlineYear, "0°C deadline");
            if (DependenceTermPending && DependenceDeadlineWeek >= 0)
                At(Math.Max(0.05, (DependenceDeadlineWeek - Week - skipWeekFrac) * DaysPerOldWeek + 0.01), "dependence deadline");

            // Projects, research, construction, scans, travel.
            float speed = Math.Max(0.01f, LawProjectSpeedMultiplier());
            foreach (var j in worksJobs) At(Math.Max(0.05, j.YearsLeft / speed * 365.0 + 0.01), "project");
            if (Research != null && Research.Active != MainGameResearchId.None && Research.WeeksRemaining > 0)
            {
                float r = StaffedResearchRate();
                if (r > 0f)
                {
                    double perDay = 24.0 * (WorkHoursPerBuildWeek / (double)HoursPerOldWeek) * r;
                    double left = Research.WeeksRemaining * MainGameData.LabHoursPerResearchPoint - Research.LabHours;
                    At(Math.Max(0.05, left / perDay + 0.01), "research");
                }
            }
            double workPerDay = 24.0 * (WorkHoursPerBuildWeek / (double)HoursPerOldWeek);
            if (Board != null)
                foreach (var s in Board.Sites)
                {
                    float need = s.CrewHoursTotal > 0f ? s.CrewHoursTotal : Math.Max(8f, MainGameData.MineralCost(s.Id) * 2f + 8f);
                    At(Math.Max(0.05, (need - s.WorkHours) / workPerDay + 0.01), "construction");
                }
            var scan = ActiveGlobeAnomaly;
            if (scan != null) At(Math.Max(0.05, scan.DaysRemaining + 0.01), "scan");
            foreach (var s in planetSectors)
            {
                if (s.RemoteRig == 1) At(Math.Max(0.05, s.RemoteRigHoursLeft / (MainGameRealisticPlanetData.Enabled ? 24.0 : workPerDay) + 0.01), "remote rig");
                if (!s.Founded && s.TravelShiftsLeft > 0) At(Math.Max(0.05, (s.TravelShiftsLeft - geoscapeCampWeekFrac) * DaysPerOldWeek + 0.01), "travel");
            }
            if (reconShiftsLeft > 0) At(Math.Max(0.05, (reconShiftsLeft - geoscapeCampWeekFrac) * DaysPerOldWeek + 0.01), "recon");
            if (CrewRequestPending) At(Math.Max(0.05, (crewRequestArriveWeek - Week) * (double)DaysPerOldWeek + 0.01), "crew");
            foreach (var ih in impendingHazards) At(Math.Max(0.05, (ih.ShiftsLeft - geoscapeCampWeekFrac) * DaysPerOldWeek + 0.01), "hazard");
            if (HazardPauseShifts > 0) At(Math.Max(0.05, (HazardPauseShifts - geoscapeCampWeekFrac) * DaysPerOldWeek + 0.01), "storm");

            // Shortages.
            if (RealtimeClock && Board != null)
            {
                foreach (var k in GeoscapeShortageOrder)
                {
                    float d = GeoscapeShortageDays(k);
                    if (d < 0f) continue;
                    double warn = k == GeoscapeShortageKind.Power ? PowerWarnDays() : GeoscapeShortageWarnDays;
                    At(Math.Max(0.05, d - warn + 0.05), "shortage");
                }
                foreach (var s in planetSectors)
                {
                    double d = RemoteFoodDays(s);
                    if (d >= 0 && !longStepRemoteWarned.Contains(s.Index)) At(Math.Max(0.05, d - GeoscapeShortageWarnDays + 0.05), "outpost food");
                }
                if (longRatesValid)
                {
                    if (longSatRate < -0.01 && Satisfaction > MainGameData.WorkThreshold) At((Satisfaction - MainGameData.WorkThreshold + 1) / -longSatRate, "satisfaction");
                    if (longFaithRate < -0.01 && Faith > 16) At((Faith - 15) / -longFaithRate, "faith");
                    if (!longStepUpkeepWarned)
                    {
                        double net = longStockRates[(int)MainGameResourceId.Minerals] - LongStepUpkeepPerYear() / 365.0;
                        if (net < 0 && LongStepUpkeepPerYear() > 0) At(Math.Max(0.05, GetStock(MainGameResourceId.Minerals) / -net + 0.05), "upkeep");
                    }
                    for (int i = 0; i < longStockRates.Length; i++)
                    {
                        if (i == (int)MainGameResourceId.Minerals || longStockRates[i] >= -1e-6) continue;
                        int have = GetStock((MainGameResourceId)i);
                        if (have > 0) At(Math.Max(1.0, have / -longStockRates[i] + 0.05), "input stock");
                    }
                }
            }

            // Colony ships and births that would add crew.
            if (Board != null && PopulationTotal > 0 && PopulationTarget > PopulationTotal && LongStepNewcomerRoom() > 0)
            {
                if (NextShipDays >= 0f) At(Math.Max(0.05, NextShipDays + 0.01), "colony ship");
                if (Roster.Count >= 6)
                {
                    double perDay = Roster.Count * MainGamePopulationData.BirthRatePerYear / 365.0;
                    At(Math.Max(0.05, (1.0 - birthAccum) / perDay + 0.01), "birth");
                }
            }

            if (AgeEventsOn)
            {
                double story = NextAgeStoryYear();
                if (story > 0) YearAt(story, "story");
                double nmy = NextNarrativeMissionYear();
                if (nmy > 0) YearAt(nmy, "narrative mission");
                if (AgeEventBudgetOpen)
                {
                    double due = Math.Max(cardFlow.ageEventNextYear, AgeProgress >= cardFlow.ageEventNextShare ? 0 : AgeYearAt(cardFlow.ageEventNextShare));
                    At(Math.Max(0.05, (due - CurrentYearExact) * 365.0 + 0.01), "side event");
                }
                if (CurrentEra >= MarsEra.AtmosphericDawn && rebellionSite < 0 && cardFlow.ageRebellions < MainGameAgeEventData.RebellionsPerAge)
                    YearAt(AgeYearAt(0.4), "rebellion");
                if (AgeCrowdPauseDue) At(0.05, "overcrowding");
            }
            else
            {
            if (SovereigntyStage == 0) YearAt(MainGameWorksData.LandingYear + 20, "story");
            else if (SovereigntyStage == 1) YearAt(sovereigntyStage1Year + 45, "story");
            if (BiosphereStage == 1) YearAt(biosphereStage1Year + 35, "story");
            if (HeliosStage == 1) YearAt(heliosStage1Year + 40, "story");
            if (!longStepCrowdWarned && DistrictExpansionUnlocked && DistrictCrowdingLevel > 0) At(0.05, "overcrowding");
            }

            // Rival claims stop at their warning.
            if (RivalClaimsEligible)
                for (int i = 1; i < planetSectors.Count && i < rivalClaimProgress.Length; i++)
                {
                    var s = planetSectors[i];
                    if (s.Founded || s.TravelShiftsLeft > 0) continue;
                    float rate = RivalClaimPercentPerYear(i) * EraOverdueRivalClaimMultiplier * ChronicleRivalClaimMultiplier;
                    if (rate <= 0f) continue;
                    if ((rivalWarnedMask & (1 << i)) == 0) At(Math.Max(0.05, (RivalClaimWarnThreshold - rivalClaimProgress[i]) / rate * 365.0 + 0.01), "rival");
                    else if ((rivalLockedNotifiedMask & (1 << i)) == 0) At(Math.Max(0.05, (100f - rivalClaimProgress[i]) / rate * 365.0 + 0.01), "rival");
                }

            // Planet thresholds from observed rates.
            longStepThresholds.Clear();
            LongStepPlanet.CollectThresholds(longStepThresholds);
            foreach (var t in longStepThresholds)
            {
                if (t.Value >= t.Target) continue;
                if (!longStepRates.TryGetValue(t.Key, out double r)) { At(MainGameLongStepData.ProbeStepYears * 365.0, "probe"); continue; }
                if (r <= 0) continue;
                double d = (t.Target - t.Value) / r;
                if (t.Key == "housing" && t.Value > 0) d = Math.Min(d, Math.Log(t.Target / t.Value) / (r / t.Value));
                // Approach in halves while far off, since rates can change.
                At(d > 30 ? d * 0.75 : Math.Max(0.05, d + 0.05), "goal");
            }

            why = reason;
            return best;
        }

        double PowerWarnDays()
        {
            double h = ShipBatteryHoursLeft();
            if (h <= 0) return 0;
            double draw = ShipBatteryKwh / h;
            double pctHours = MainGameData.ShipBatteryCapacityKwh * (EarlyPowerBatteryPercent + 0.5) / 100.0 / draw;
            return Math.Max(GeoscapePowerWarnHours, pctHours) / 24.0;
        }

        void FinishLongStepCrewWork(float workHours, float days, List<string> log)
        {
            int budget = (int)Math.Min(workHours, 24 * 60);
            bool finished = false;
            for (int i = 0; i < budget; i++)
            {
                bool ship = ShipJobActive && (ColonistsWorking || HydroJobActive) && !OutdoorWorkPaused;
                bool fix = ColonistsWorking && !OutdoorWorkPaused && AnyApprovedRepair();
                if (!ship && !fix) break;
                if (ship)
                {
                    if (!HydroFitCrewed()) AssignJobs(null);
                    if (!HydroFitCrewed() && !fix) break;
                    if (TickShipFitsHour(log)) finished = true;
                }
                if (fix)
                {
                    CrewRepairs();
                    int before = log.Count;
                    TickRepairsHour(log);
                    if (log.Count > before) finished = true;
                }
            }
            for (int d = 0; d < Math.Min(days, 120); d++)
            {
                bool restarting = false;
                foreach (var t in Board.Tiles) if (t.ScramLeft > 0 && t.RepairApproved) { restarting = true; break; }
                if (!restarting) break;
                SettleScale = 1f / DaysPerOldWeek;
                try { SettleReactors(log, ColonistsWorking, true); }
                finally { SettleScale = 1f; }
                finished = true;
            }
            if (finished) { MarkPowerDirty(); AssignJobs(null); }
        }

        // ── Net rates ──

        sealed class LongStepSample
        {
            public int food, water, air, ice, waste, sat, faith;
            public int[] stocks = new int[9];
        }
        bool longRatesValid;
        long longRatesSig;
        double longFoodRate, longWaterRate, longAirRate, longIceRate, longSatRate, longFaithRate;
        readonly double[] longStockRates = new double[9];
        readonly double[] longCarry = new double[16];

        LongStepSample LongStepSnapshot()
        {
            var s = new LongStepSample { food = Rations, water = Water, air = Oxygen, ice = IceStock, waste = WasteBacklog, sat = Satisfaction, faith = Faith };
            for (int i = 0; i < s.stocks.Length; i++) s.stocks[i] = GetStock((MainGameResourceId)i);
            return s;
        }

        long LongStepSignature()
        {
            unchecked
            {
                long h = ActiveCampIndex * 7919L + Roster.Count * 31L + (ColonistsWorking ? 1 : 0) + (long)ProcessingMode * 131;
                foreach (var t in Board.Tiles)
                {
                    if (t.Building == MainGameBuildingId.None || t.Building == MainGameBuildingId.PowerCable) continue;
                    h = h * 31 + (int)t.Building + (t.Broken ? 1000 : 0) + (t.Bypassed ? 2000 : 0) + (t.ScramLeft > 0 ? 4000 : 0) + (IsPowered(t.Index) ? 8000 : 0);
                }
                h = h * 31 + mineSources.Count + (int)CurrentSuitStage * 17;
                for (int i = 0; i < longStockRates.Length; i++)
                    if (longStockRates[i] < -1e-6 && GetStock((MainGameResourceId)i) <= 0) h = h * 31 + i + 1;
                return h;
            }
        }

        bool LongStepRatesFresh() => longRatesValid && longRatesSig == LongStepSignature();

        void StoreLongStepRates(LongStepSample a, LongStepSample b, double days)
        {
            if (days <= 0.5) return;
            longFoodRate = (b.food - a.food) / days;
            longWaterRate = (b.water - a.water) / days;
            longAirRate = (b.air - a.air) / days;
            longIceRate = (b.ice - a.ice) / days;
            longSatRate = (b.sat - a.sat) / days;
            longFaithRate = (b.faith - a.faith) / days;
            for (int i = 0; i < longStockRates.Length; i++) longStockRates[i] = (b.stocks[i] - a.stocks[i]) / days;
            longRatesValid = true;
            longRatesSig = LongStepSignature();
        }

        int Carry(int slot, double amount)
        {
            longCarry[slot] += amount;
            double whole = Math.Truncate(longCarry[slot]);
            longCarry[slot] -= whole;
            return (int)Math.Clamp(whole, -1e9, 1e9);
        }

        static int Grow(int now, int add, int cap)
        {
            if (add <= 0) return Math.Max(0, now + add);
            if (now >= cap) return now;
            return (int)Math.Min(cap, (long)now + add);
        }

        void AddCapped(MainGameResourceId id, int add) => stocks[id] = Grow(GetStock(id), add, MainGameLongStepData.StockCap);

        /// <summary>Stock left after <paramref name="days"/> of a decline that had <paramref name="runway"/> days in it.</summary>
        static int Drain(int now, double runway, double days) =>
            runway <= 0 ? now : Math.Max(0, (int)Math.Floor(now * Math.Max(0.0, 1.0 - days / runway)));

        // ── Camp ──

        void AdvanceLongStepCamp(float days, List<string> log)
        {
            if (!RealtimeClock || ContractCancelled || Board == null || days <= 0f) return;
            float hours = days * 24f;
            if (siteEventCooldownHours.Count > 0)
                foreach (long k in new List<long>(siteEventCooldownHours.Keys))
                {
                    float left = siteEventCooldownHours[k] - hours;
                    if (left <= 0f) siteEventCooldownHours.Remove(k); else siteEventCooldownHours[k] = left;
                }
            TickLoadPacing(hours);
            // Non-critical decision deadlines expire; the cost is the player's.
            TickAllSiteDeadlines(hours);
            if (ContractCancelled) return;
            if (ProcessingRetargeting) { processingRetargetHoursLeft = Math.Max(0.0001f, processingRetargetHoursLeft - hours); TickExploitHour(); }

            float workHours = hours * (WorkHoursPerBuildWeek / HoursPerOldWeek);
            FinishLongStepCrewWork(workHours, days, log);
            AdvanceGeoscapeCable(workHours * 3600f);
            if (SupplyPodActive) AdvanceSupplyPod(workHours * 3600f);

            AdvanceLongStepConvoys(hours);
            AdvancePowerHours(hours);

            int n = Math.Max(1, Roster.Count);
            int reserve = MainGameLongStepData.SupplyReserveDays;
            float air = GeoscapeShortageDays(GeoscapeShortageKind.Air);
            float food = GeoscapeShortageDays(GeoscapeShortageKind.Food);
            float water = GeoscapeShortageDays(GeoscapeShortageKind.Water);
            float waste = GeoscapeShortageDays(GeoscapeShortageKind.Waste);

            if (air >= 0f) Oxygen = Math.Max(1, Drain(Oxygen, air, days));
            else Oxygen = Grow(Oxygen, Carry(0, Math.Max(0, longAirRate) * days), Math.Max(100, O2Need() * reserve / 7));

            if (food >= 0f) Rations = Drain(Rations, food, days);
            else Rations = Grow(Rations, Carry(1, Math.Max(0, longFoodRate) * days), Math.Max(100, n * MainGameData.RationsPerColonistPerDay * reserve));

            int perIce = Math.Max(1, MainGameData.WaterPerIce);
            if (water >= 0f)
            {
                int spare = Math.Max(0, IceStock - IceReservedForProcessors());
                int drink = Water + spare * perIce;
                int left = Drain(drink, water, days);
                int use = drink - left;
                int fromWater = Math.Min(Water, use);
                Water -= fromWater;
                IceStock = Math.Max(0, IceStock - (use - fromWater) / perIce);
            }
            else Water = Grow(Water, Carry(2, Math.Max(0, longWaterRate) * days), Math.Max(100, n * MainGameData.WaterPerColonistPerWeek * reserve / 7));

            if (longIceRate > 0) IceStock = Grow(IceStock, Carry(3, longIceRate * days), Math.Max(200, n * 30));
            else if (longIceRate < 0 && water < 0f) IceStock = Math.Max(Math.Min(IceStock, IceReservedForProcessors()), IceStock + Carry(3, longIceRate * days));

            if (waste >= 0f)
            {
                int net = n * MainGameData.WastePerColonistPerDay - WasteCapacityPerDay;
                WasteBacklog = Math.Min(MainGameData.WasteStorage, WasteBacklog + Carry(4, net * (double)days));
            }
            else WasteBacklog = Math.Max(0, WasteBacklog - Carry(4, Math.Max(0, WasteCapacityPerDay - n * MainGameData.WastePerColonistPerDay) * (double)days));

            // Industry, up to storage.
            for (int i = 0; i < longStockRates.Length; i++)
            {
                if (Math.Abs(longStockRates[i]) < 1e-9) continue;
                int add = Carry(5 + i, longStockRates[i] * days);
                if (add != 0) AddCapped((MainGameResourceId)i, add);
            }
            Energy = EnergyGeneration();

            // Morale drifts the way it was drifting, within its range.
            if (Math.Abs(longSatRate) > 1e-6)
            {
                int target = (int)Math.Clamp(Satisfaction + longSatRate * days, 0, 100);
                if (target != Satisfaction) ApplyMoraleAndRecompute(target - Satisfaction);
            }
            if (Math.Abs(longFaithRate) > 1e-6) Faith = (int)Math.Clamp(Faith + longFaithRate * days, 0, 100);

            geoscapeShortageCheck = true;
            if (cableJob == null && (autoCableQueue.Count > 0 || bestRouteQueue.Count > 0)) RetryQueuedAutoCables();

            // Weekly camp systems in bulk.
            geoscapeCampWeekFrac += days / DaysPerOldWeek;
            int weeks = (int)Math.Floor(geoscapeCampWeekFrac);
            geoscapeCampWeekFrac -= weeks;
            if (weeks > 0)
            {
                if (CrewRequestPending && Week >= crewRequestArriveWeek) ArriveRequestedCrew(log);
                AdvanceLongStepRemoteCamps(weeks, log);
                HazardPauseShifts = Math.Max(0, HazardPauseShifts - weeks);
                RoverRepairShifts = Math.Max(0, RoverRepairShifts - weeks);
                HopperRepairShifts = Math.Max(0, HopperRepairShifts - weeks);
                for (int i = 0; i < Math.Min(weeks, 64) && (cardStrain.Count > 0 || tripStrain.Count > 0); i++) { DecayStrain(cardStrain); DecayStrain(tripStrain); }
                for (int i = impendingHazards.Count - 1; i >= 0; i--)
                {
                    var ih = impendingHazards[i];
                    ih.ShiftsLeft -= weeks;
                    if (ih.ShiftsLeft > 0) continue;
                    impendingHazards.RemoveAt(i);
                    Strike(ih.Kind, ih.Source, MainGameBuildingId.None, log);
                    MarkPowerDirty();
                }
                ApplyCampFlood(log);
            }
            WarnGeoscapeHazards();
        }

        void AdvanceLongStepConvoys(float hours)
        {
            double now = ClockSeconds();
            if (double.IsNaN(now)) return;
            foreach (var cv in activeConvoys) cv.LastClockSeconds = now - hours;
            foreach (var t in crewTransfers) t.LastClockSeconds = now - hours;
            AdvanceSupplyConvoys();
        }

        int RemoteEat(MainGamePlanetSector s) => s.Crew.Count * MainGameData.RationsPerColonistPerDay * DaysPerOldWeek;

        double RemoteFoodDays(MainGamePlanetSector s)
        {
            if (!s.Founded || s.Index == ActiveCampIndex || s.Crew.Count == 0 || s.Stalled) return -1;
            int net = RemoteWeeklyFoodYield(s) - RemoteEat(s) + RemoteTradeRations(s.Index);
            if (net >= 0) return -1;
            if (HomeFeedsOutposts() && s.Index > 0) return -1;
            return s.Rations / (double)-net * DaysPerOldWeek;
        }

        /// <summary>Landing Basin's surplus harvest and transport can keep every outpost fed.</summary>
        bool HomeFeedsOutposts()
        {
            if (!(HasFlatbed || HasRover || HasHopper) || planetSectors.Count < 2 || !planetSectors[0].Founded) return false;
            double surplus;
            if (ActiveCampIndex == 0)
            {
                if (AvailableRations <= 60 || GeoscapeShortageDays(GeoscapeShortageKind.Food) >= 0f) return false;
                surplus = ForecastFoodYield() - Roster.Count * MainGameData.RationsPerColonistPerDay * DaysPerOldWeek;
                if (longRatesValid) surplus = Math.Max(surplus, longFoodRate * DaysPerOldWeek);
            }
            else
            {
                var home = planetSectors[0];
                if (home.Crew.Count == 0 || home.Rations <= 60) return false;
                surplus = RemoteWeeklyFoodYield(home) - RemoteEat(home);
            }
            if (surplus <= 0) return false;
            int deficit = 0;
            for (int i = 1; i < planetSectors.Count; i++)
            {
                var s = planetSectors[i];
                if (i == ActiveCampIndex || !s.Founded || s.Crew.Count == 0) continue;
                deficit += Math.Max(0, RemoteEat(s) - RemoteWeeklyFoodYield(s) - RemoteTradeRations(i));
            }
            return surplus >= deficit;
        }

        void KeepOutpostsFed()
        {
            if (!HomeFeedsOutposts()) return;
            for (int i = 1; i < planetSectors.Count; i++)
            {
                var s = planetSectors[i];
                if (i == ActiveCampIndex || !s.Founded || s.Crew.Count == 0) continue;
                int eat = RemoteEat(s);
                if (RemoteWeeklyFoodYield(s) >= eat || s.Rations >= eat * 2) continue;
                int send = eat * 4 - s.Rations;
                if (ActiveCampIndex == 0)
                {
                    if (Rations - send <= 60) return;
                    Rations -= send;
                    if (longStepSampling) longSampledFoodSent += send;
                }
                else
                {
                    var home = planetSectors[0];
                    if (home.Rations - send <= 60) return;
                    home.Rations -= send;
                }
                s.Rations += send;
                s.Stalled = false;
            }
        }

        int RemoteTradeRations(int target)
        {
            int sum = 0;
            foreach (var s in planetSectors)
            {
                if (!s.Founded || s.Index == ActiveCampIndex || s.Crew.Count == 0 || s.Stalled) continue;
                int to = s.RouteTarget >= 0 && s.RouteTarget < planetSectors.Count && planetSectors[s.RouteTarget].Founded ? s.RouteTarget : s.Index;
                if (to != target) continue;
                if (s.Def.Specialty == MainGameSectorSpecialty.WarmEquator) sum += PlanetTemperature >= MainGameWorksData.PlantSafeC ? MainGameWorksData.EquatorRationsWarm : MainGameWorksData.EquatorRations;
                else if (s.Def.Specialty == MainGameSectorSpecialty.LowlandBasin && HellasFarmland) sum += MainGameWorksData.HigherGroundFarmRations;
            }
            return sum;
        }

        void AdvanceLongStepRemoteCamps(int weeks, List<string> log)
        {
            foreach (var s in planetSectors)
                if (!s.Founded && s.TravelShiftsLeft > 0) s.TravelShiftsLeft = Math.Max(1, s.TravelShiftsLeft - (weeks - 1));
            TickTravel(log);
            if (reconShiftsLeft > 0) { reconShiftsLeft = Math.Max(1, reconShiftsLeft - (weeks - 1)); TickRoverRecon(log); }

            int cap = MainGameLongStepData.StockCap;
            int reserveWeeks = MainGameLongStepData.SupplyReserveDays / 7;
            bool fed = HomeFeedsOutposts();
            foreach (var s in planetSectors)
            {
                if (!s.Founded) continue;
                if (s.Index == ActiveCampIndex) { s.FloodShifts = Math.Max(0, s.FloodShifts - weeks); continue; }
                if (s.Crew.Count == 0) continue;
                int eat = RemoteEat(s);
                int net = RemoteWeeklyFoodYield(s) - eat;
                if (fed && net < 0)
                {
                    // Steady supply runs from Landing Basin's surplus keep the outpost stocked.
                    s.Rations = Math.Max(s.Rations, eat * 4);
                    s.Stalled = false;
                    longStepRemoteWarned.Remove(s.Index);
                    net = 0;
                }
                long food = s.Rations + (long)net * weeks;
                if (net >= 0) { s.Rations = Grow(s.Rations, (int)Math.Min(int.MaxValue, (long)net * weeks), Math.Max(100, eat * reserveWeeks)); s.Stalled = false; longStepRemoteWarned.Remove(s.Index); }
                else if (food < eat)
                {
                    s.Rations = (int)Math.Max(0, food);
                    if (!s.Stalled) log?.Add($"{s.Def.Name} camp is out of food and stopped work. Send supplies from the planet map.");
                    s.Stalled = true;
                    continue;
                }
                else { s.Rations = (int)food; s.Stalled = false; }

                int working = Math.Max(0, weeks - s.FloodShifts);
                s.FloodShifts = Math.Max(0, s.FloodShifts - weeks);
                if (working <= 0) continue;
                if (s.BgMaterials > 0) s.InboxMaterials = Grow(s.InboxMaterials, (int)Math.Min(int.MaxValue, (long)s.BgMaterials * working), cap);
                if (s.BgIce > 0 && LiquidWaterPossible && !MainGameRealisticPlanetData.Enabled)
                    PlanetWater = Math.Min(MainGameWorksData.WaterCap, PlanetWater + s.BgIce * MainGameWorksData.WaterPerHarvestedIce * working);
                LongStepTrade(s, working, cap);
            }
        }

        void LongStepTrade(MainGamePlanetSector s, int weeks, int cap)
        {
            int mats = 0, ice = 0, rations = 0;
            switch (s.Def.Specialty)
            {
                case MainGameSectorSpecialty.MineralHighlands: mats = MainGameWorksData.HighlandsMaterials; break;
                case MainGameSectorSpecialty.LowlandBasin:
                    if (Queued(MainGamePlanetProject.HigherGround) > 0) return;
                    mats = MainGameWorksData.LowlandMaterials;
                    if (HellasFarmland) rations = MainGameWorksData.HigherGroundFarmRations;
                    break;
                case MainGameSectorSpecialty.WarmEquator: rations = PlanetTemperature >= MainGameWorksData.PlantSafeC ? MainGameWorksData.EquatorRationsWarm : MainGameWorksData.EquatorRations; break;
                case MainGameSectorSpecialty.PolarIce: ice = MainGameWorksData.PolarIce; break;
                default: return;
            }
            int target = s.RouteTarget >= 0 && s.RouteTarget < planetSectors.Count && planetSectors[s.RouteTarget].Founded ? s.RouteTarget : s.Index;
            int M(int per) => (int)Math.Min(int.MaxValue, (long)per * weeks);
            if (mats > 0) RecordMinedMaterials(mats * (float)weeks);
            if (target == ActiveCampIndex)
            {
                if (mats > 0) AddCapped(MainGameResourceId.Minerals, M(mats));
                if (ice > 0) IceStock = Grow(IceStock, M(ice), cap);
                if (rations > 0) Rations = Grow(Rations, M(rations), Math.Max(100, Roster.Count * MainGameLongStepData.SupplyReserveDays));
                return;
            }
            var t = planetSectors[target];
            if (mats > 0) t.InboxMaterials = Grow(t.InboxMaterials, M(mats), cap);
            if (ice > 0) t.InboxIce = Grow(t.InboxIce, M(ice), cap);
            if (rations > 0) t.Rations = Grow(t.Rations, M(rations), Math.Max(100, t.Crew.Count * MainGameLongStepData.SupplyReserveDays));
        }

        bool TryLongStepRemotePause(out MainGameGeoscapeEvent evt)
        {
            evt = default;
            if (ColonistsWorking) longStepIdleWarned = false;
            else if (RealtimeClock && Roster.Count > 0 && !longStepIdleWarned)
            {
                longStepIdleWarned = true;
                evt = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.ColonyCrisis, Header = "COLONY ALERT",
                    Title = "The crew has stopped working", Detail = "Raise Satisfaction at camp before advancing more time.",
                    SectorIndex = ActiveCampIndex, ActionLabel = "Return to Camp"
                };
                return true;
            }
            int crowd = DistrictExpansionUnlocked ? DistrictCrowdingLevel : 0;
            if (AgeEventsOn)
            {
                EnsureAgeEventBudget();
                longStepCrowdWarned = cardFlow.ageCrowdWarned;
            }
            if (crowd <= 0) longStepCrowdWarned = false;
            else if (!longStepCrowdWarned)
            {
                longStepCrowdWarned = true;
                if (AgeEventsOn) cardFlow.ageCrowdWarned = true;
                evt = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.ColonyCrisis, Header = "OVERCROWDING",
                    Title = "The colony needs more housing", Detail = DistrictWarningText() + (AgeEventsOn ? " If you keep advancing, colony builders open districts themselves with Materials." : ""),
                    SectorIndex = ActiveCampIndex, ActionLabel = "Return to Camp"
                };
                return true;
            }
            foreach (var s in planetSectors)
            {
                double d = RemoteFoodDays(s);
                if (d < 0 || d > GeoscapeShortageWarnDays + 0.5 || !longStepRemoteWarned.Add(s.Index)) continue;
                evt = new MainGameGeoscapeEvent
                {
                    Kind = MainGameGeoscapeEventKind.ColonyCrisis, Header = "SHORTAGE WARNING",
                    Title = $"{s.Def.Name} runs out of food {ShortageIn((float)d)}",
                    Detail = $"Send supplies to {s.Def.Name} or grow more food there.",
                    SectorIndex = s.Index, ActionLabel = "Drop into " + s.Def.Name
                };
                return true;
            }
            return false;
        }

        // ── Buildings ──

        static bool LongStepWears(MainGameTile t) => t.Building != MainGameBuildingId.None && t.Building != MainGameBuildingId.CommandPost;

        double LongStepUpkeepPerYear()
        {
            if (Board == null) return 0;
            double sum = 0;
            foreach (var t in Board.Tiles)
                if (LongStepWears(t) && !t.Broken)
                    sum += MainGameEraData.RefurbishMaterialsCost(t.Building) / Math.Max(1f, EffectiveLifespanYears(t));
            return sum;
        }

        void AdvanceLongStepBuildings(float years, List<string> log)
        {
            double upkeep = LongStepUpkeepPerYear() * years;
            int cost = Carry(15, upkeep);
            int have = GetStock(MainGameResourceId.Minerals);
            bool paid = cost <= have;
            if (cost > 0) TrySpendStock(MainGameResourceId.Minerals, Math.Min(cost, have));
            if (paid && have > 0) longStepUpkeepWarned = longStepUpkeepWarned && have < 10;
            foreach (var t in Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None) continue;
                if (!LongStepWears(t)) { t.AgeYears += years; continue; }
                if (t.Broken) continue;
                float life = Math.Max(1f, EffectiveLifespanYears(t));
                float span = life * MainGameEraData.AgingWarnFraction;
                float age = t.AgeYears + years;
                if (age >= span)
                {
                    if (paid)
                    {
                        t.AgeYears = age % span;
                        t.BuiltEra = (int)CurrentEra;
                        t.EndOfLifeWarned = false;
                        continue;
                    }
                    t.AgeYears = Math.Min(age, life * 0.95f);
                    t.EndOfLifeWarned = true;
                    continue;
                }
                t.AgeYears = age;
            }
            if (!paid && !longStepUpkeepWarned)
            {
                longStepUpkeepWarned = true;
                GeoscapeCampAlert("UPKEEP WARNING", "Not enough Materials for building upkeep",
                    $"Keeping the colony's buildings in repair takes about {LongStepUpkeepPerYear():0.#} Materials a year. Add a mine or a Regolith Processor.", ActiveCampIndex);
                log?.Add("Building upkeep ran out of Materials.");
            }
        }

        // ── Population ──

        int LongStepNewcomerRoom()
        {
            int room = RoomForNewcomers(Math.Max(0, PopulationTarget - PopulationTotal));
            if (room <= 0 || !RealtimeClock) return room;
            // Only take people the colony can keep feeding without starting a decline.
            int made = ColonistsWorking ? ForecastFoodYield() : 0;
            int per = MainGameData.RationsPerColonistPerDay * DaysPerOldWeek;
            int fed = made / Math.Max(1, per) - Roster.Count;
            int k = Math.Max(0, Math.Min(room, fed));
            if (k <= 0) return 0;
            foreach (var kind in GeoscapeShortageOrder) if (GeoscapeShortageDays(kind) >= 0f) return 0;
            if (longRatesValid && longAirRate > 0 && O2Need() > 0)
            {
                double perHead = O2Need() / 7.0 / Math.Max(1, Roster.Count);
                k = Math.Min(k, (int)Math.Floor(longAirRate / perHead));
            }
            else if (longRatesValid && O2Need() > 0) return 0;
            return Math.Max(0, k);
        }

        void AdvanceLongStepPopulation(float years, List<string> bits, List<string> log)
        {
            if (years <= 0f) return;
            ageYearsAccum += years;
            int whole = (int)Math.Floor(ageYearsAccum + 1e-5f);
            if (whole > 0)
            {
                ageYearsAccum -= whole;
                var handed = new List<string>();
                foreach (var c in Roster) LongStepAge(c, whole, handed);
                foreach (var s in planetSectors)
                {
                    if (!s.Founded || s.Index == ActiveCampIndex) continue;
                    for (int i = 0; i < s.Crew.Count; i++)
                    {
                        var cs = s.Crew[i];
                        var c = ColonistOf(cs, Week);
                        c.Age = cs.age > 0 ? cs.age : MainGamePopulationData.DefaultAge(cs.id);
                        if (!LongStepAge(c, whole, handed)) { cs.age = c.Age; cs.ageYears = c.Age; continue; }
                        var save = SaveOf(c);
                        save.state = cs.state;
                        save.jobTile = cs.jobTile;
                        s.Crew[i] = save;
                    }
                }
                if (handed.Count > 0) bits?.Add($"{handed.Count} retired and their children took over");
            }

            if (TerraformChapterActive)
            {
                if (NextShipDays < 0f) StartPopulationClock();
                double left = NextShipDays - years * 365.0;
                if (left <= 0)
                {
                    double interval = MainGamePopulationData.ShipIntervalDays;
                    long ships = 1 + (long)Math.Floor(-left / interval);
                    left += ships * interval;
                    var parts = new List<string>();
                    for (long i = 0; i < ships; i++)
                    {
                        int room = LongStepNewcomerRoom();
                        if (room <= 0) break;
                        int before = Roster.Count;
                        LandColonyShip(log, parts);
                        if (Roster.Count == before) break;
                        while (Roster.Count - before > room) { Roster.RemoveAt(Roster.Count - 1); SettlersLanded--; }
                    }
                }
                NextShipDays = (float)left;
            }

            if (Roster.Count >= 6)
            {
                birthAccum += Roster.Count * MainGamePopulationData.BirthRatePerYear * years;
                int born = (int)Math.Floor(birthAccum + 1e-5f);
                if (born > 0)
                {
                    birthAccum -= born;
                    born = Math.Min(born, LongStepNewcomerRoom());
                    for (int k = 0; k < born; k++)
                    {
                        var parent = Roster[(BornOnMars * 5 + k * 3) % Roster.Count];
                        AddNewcomer(NeededTrait(k), MainGameData.ColonistSkillRookie, MainGamePopulationData.ComeOfAge, FamilyOf(parent.Name), Math.Max(2, parent.Generation + 1), bornOnMars: true);
                        BornOnMars++;
                    }
                }
            }
        }

        bool LongStepAge(MainGameColonist c, int years, List<string> handed)
        {
            if (c.Age <= 0) c.Age = MainGamePopulationData.DefaultAge(c.Id);
            int start = 20 + (c.Id % 9);
            int span = MainGamePopulationData.RetireAge - start;
            int total = c.Age + years;
            if (total < MainGamePopulationData.RetireAge) return AgeAndMaybeHandOver(c, years, handed);
            int over = total - MainGamePopulationData.RetireAge;
            int gens = over / span;
            c.Age = MainGamePopulationData.RetireAge - 1;
            AgeAndMaybeHandOver(c, 1, handed);
            if (gens > 0) { c.Generation += gens; Retirements += gens; BornOnMars += gens; }
            c.Age = start + over % span;
            c.AgeYears = c.Age;
            return true;
        }

        // ── Routine events during long steps ──

        void AdvanceLongStepTrouble(float days)
        {
            EnsureSiteAgeProblems();
            foreach (var p in siteAgeProblems)
            {
                if (p.resolved || p.pending) continue;
                if (!p.deadlineSet) ArmSiteTroubleDeadline(p);
                p.remainingDays = Mathf.Max(0f, p.remainingDays - days);
                if (p.remainingDays <= 0f) { RaiseSiteTroubleEvent(3, p); MissSiteTrouble(p); }
            }
        }

        void AdvanceLongStepOutposts(float dh)
        {
            for (int i = 0; i < planetSectors.Count; i++)
            {
                if (!planetSectors[i].Founded || !IsSiteInhabited(i)) continue;
                var st = OutpostState(i);
                st.raidCooldownHours = Mathf.Max(0f, st.raidCooldownHours - dh);
                st.unrestCooldownHours = Mathf.Max(0f, st.unrestCooldownHours - dh);
                st.hazardCooldownHours = Mathf.Max(0f, st.hazardCooldownHours - dh);
            }
        }

        void AdvanceLongStepBurial(float years, List<string> log)
        {
            if (years <= 0f || Board == null) return;
            float workHours = years * MainGameWorksData.HoursPerYear * (8f / 24f);
            if (!OutdoorWorkPaused && ColonistsWorking)
                foreach (var t in Board.Tiles)
                {
                    if (!t.BurialOrdered || t.RegolithBuried || !IsColonistOccupiedBuilding(t.Building)) continue;
                    t.BurialHoursDone += BurialCrewSize * workHours;
                    if (t.BurialHoursDone + 1e-3f >= BurialCrewHoursTotal(t.Building)) CompleteBurial(t, log);
                }
            float days = years * 365f;
            var unburied = UnburiedOccupiedTiles();
            int total = unburied.Count + BuriedOccupiedCount();
            if (!CosmicRadiationHazardous || total == 0 || unburied.Count == 0)
            {
                burialExposedDays = 0f;
                cosmicDoseDays = Math.Max(0f, cosmicDoseDays - 0.5f * days);
            }
            else
            {
                burialExposedDays += days;
                cosmicDoseDays = (cosmicDoseDays + days * unburied.Count / (float)total) % CosmicSickDoseDays;
            }
            burialComplaintDelayDays = Math.Max(0f, burialComplaintDelayDays - days);
        }
    }
}
