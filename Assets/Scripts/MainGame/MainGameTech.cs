using System;
using System.Collections.Generic;
using System.Text;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK item 26 research tree (APPROVED 2026-12-04, Brian t9u; started t13u). New buildings come from research:
    /// the Science Lab makes research points with a Scientist on shift, and the ISRU/Industry nodes put the Regolith
    /// Processor, Sabatier Plant + CO2 Collector (Brian t14u: no CO2 building before the thing that needs it) and the
    /// Small Nuclear Reactor in the hand. The prologue landing kit (steps 0–6) still unlocks as before.
    /// </summary>
    public sealed partial class MainGameColony
    {
        const ColonistTrait LabOperator = ColonistTrait.Scientist;
        const ColonistTrait SabatierOperator = ColonistTrait.Engineer | ColonistTrait.Generalist;

        /// <summary>Research points made in the last End Shift (field bench + labs).</summary>
        public int ResearchPointsLastShift { get; private set; }

        public int MethaneMadeThisWeek { get; private set; }
        public int OxidizerMadeThisWeek { get; private set; }

        public int ScienceLabCount => CountFinished(MainGameBuildingId.ScienceLab);
        public int SabatierPlantCount => CountFinished(MainGameBuildingId.SabatierPlant);
        public int SmallReactorCount => CountFinished(MainGameBuildingId.SmallReactor);

        void WireResearchGate()
        {
            Research ??= new MainGameResearch();
            Research.Gate = ResearchGate;
            Research.LabBuilt = () => ScienceLabCount > 0;
            Research.CurrentAge = () => CurrentEra;
        }

        /// <summary>Brian 2026-12-16 (t690u): a finished lab marks the Science Lab node done (AnyOf ScienceLab, DONE line).</summary>
        void SyncLabResearch()
        {
            if (MainGameStep >= 4) Unlocked.Add(MainGameBuildingId.ScienceLab);
            if (Research != null && ScienceLabCount > 0 && !Research.IsUnlocked(MainGameResearchId.ScienceLab))
                Research.Grant(MainGameResearchId.ScienceLab);
        }

        string ResearchGate(MainGameResearchId id)
        {
            var node = MainGameTechTree.Get(id);
            if (node == null) return null;
            // Brian 2026-12-16 (t690u): the Science Lab is built, not researched; it opens after the beds goal (step 4).
            if (id == MainGameResearchId.ScienceLab)
                return MainGameStep < 4
                    ? "No research needed: the Science Lab card opens after " + MainGameData.BedsGoal + " beds"
                    : "No research needed: build the Science Lab from your hand";
            // Brian 2026-12-16 (t690u): no research of any kind until a Science Lab is finished.
            if (ScienceLabCount == 0)
                return "Needs a finished Science Lab";
            if (node.NeedsLab && ScienceLabCount == 0)
                return "Needs a finished Science Lab";
            // PK 32 (b): tier 3 is for the industrial base after Keep Playing, and builds on a working tier 2.
            if (id == MainGameResearchId.ColonyReactor)
            {
                if (!TerraformChapterActive) return "Opens after Keep Playing";
                if (SmallReactorCount == 0) return "Needs a finished Small Nuclear Reactor";
            }
            return null;
        }

        /// <summary>
        /// Part C (2026-12-11): Scientists on research right now — the field-bench researcher plus a Scientist on shift
        /// in each powered Science Lab. Each works one lab-hour per work hour.
        /// </summary>
        public int StaffedScientists()
        {
            int n = CountState(ColonistState.Researching);
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.ScienceLab || t.Broken) continue;
                if (!IsPowered(t.Index)) continue;
                n += CountCrew(t.Index, ColonistState.Operating);
            }
            return n;
        }

        /// <summary>Research points a full week of work hours makes now: staffed Scientists x 56 / 16 (rounded down).</summary>
        public int ResearchPointsPerShift() =>
            (int)(StaffedScientists() * WorkHoursPerBuildWeek / MainGameData.LabHoursPerResearchPoint);

        /// <summary>Part C: one work hour in the labs (real-time clock).</summary>
        void TickResearchHour(List<string> log)
        {
            if (Research == null) return;
            WireResearchGate();
            SyncLabResearch();
            if (Research.Active == MainGameResearchId.None) return;
            int before = Research.WeeksRemaining;
            Research.AddLabHours(StaffedResearchRate(), log); // substitutes research at 25%
            ResearchPointsLastShift += Math.Max(0, before - Research.WeeksRemaining);
            ApplyResearchUnlocks(log);
        }

        void TickResearch(List<string> log)
        {
            if (Research == null) return;
            WireResearchGate();
            SyncLabResearch();
            if (RealtimeClock)
            {
                ApplyResearchUnlocks(log); // research already ran hour by hour
                ResearchPointsLastShift = 0;
                return;
            }
            int before = Research.WeeksRemaining;
            Research.AddLabHours(StaffedScientists() * WorkHoursPerBuildWeek, log);
            ResearchPointsLastShift = Math.Max(0, before - Research.WeeksRemaining);
            ApplyResearchUnlocks(log);
        }

        void ApplyResearchUnlocks(List<string> log)
        {
            foreach (var id in Research.TakeCompleted())
            {
                var node = MainGameTechTree.Get(id);
                if (node == null) continue;
                foreach (var b in node.Unlocks)
                {
                    if (!Unlocked.Add(b)) continue;
                    log?.Add($"New card from research: {MainGameData.Get(b).DisplayName}.");
                }
                EnqueueScientificDiscovery(id);
            }
        }

        /// <summary>Old saves (before the tree): grant the node for any tree building the save already uses, so nothing breaks.</summary>
        void MigrateResearchTree(bool hadRegolith, bool hadCo2Unlock)
        {
            WireResearchGate();
            bool regBuilt = CountFinished(MainGameBuildingId.RegolithProcessor) > 0 || SiteFor(MainGameBuildingId.RegolithProcessor);
            if (hadRegolith || regBuilt)
            {
                Research.Grant(MainGameResearchId.ScienceLab);
                Research.Grant(MainGameResearchId.RegolithProcessing);
                Unlocked.Add(MainGameBuildingId.ScienceLab);
                Unlocked.Add(MainGameBuildingId.RegolithProcessor);
            }
            // Brian t14u: built CO2 Collectors keep working, but no new ones until Sabatier Fuel is researched.
            if (!Research.IsUnlocked(MainGameResearchId.SabatierFuel))
                Unlocked.Remove(MainGameBuildingId.Co2Collector);
            foreach (var n in MainGameTechTree.Nodes)
            {
                if (!Research.IsUnlocked(n.Id)) continue;
                foreach (var b in n.Unlocks) Unlocked.Add(b);
            }
            // Brian 2026-12-16 (t690u): the Science Lab card is free after the beds goal; a built lab marks its node done.
            if (MainGameStep >= 4 || ScienceLabCount > 0) Unlocked.Add(MainGameBuildingId.ScienceLab);
            SyncLabResearch();
            _ = hadCo2Unlock;
        }

        bool SiteFor(MainGameBuildingId id)
        {
            foreach (var s in Board.Sites) if (s.Id == id) return true;
            return false;
        }

        void ResetSabatierWeek()
        {
            MethaneMadeThisWeek = 0;
            OxidizerMadeThisWeek = 0;
        }

        /// <summary>Ice the Sabatier Plant must leave alone: the Atmosphere Processors' next shift plus this shift's drinking water.</summary>
        int IceReservedForAir()
        {
            int need = Roster.Count * MainGameData.WaterPerColonistPerWeek;
            int gap = Math.Max(0, need - Water - MainGameData.CommandPostWaterPerWeek);
            int perIce = Math.Max(1, MainGameData.WaterPerIce);
            return IceReservedForProcessors() + (gap + perIce - 1) / perIce;
        }

        readonly Dictionary<int, string> sabSliceKeys = new Dictionary<int, string>();

        void SettleSabatierPlants(List<string> log)
        {
            int ran = 0, dark = 0, idle = 0, starved = 0;
            float sabSpeed = 1f;
            var sabList = lifeHourCacheActive ? lifeHourSabatier : Board.Tiles;
            foreach (var t in sabList)
            {
                if (t.Building != MainGameBuildingId.SabatierPlant || t.Broken) continue;
                if (!IsPowered(t.Index)) { dark++; continue; }
                if (FirstCrew(t.Index, ColonistState.Operating) == null) { idle++; continue; }
                sabSpeed = OperatorSpeedAt(t.Index, SabatierOperator) * BypassOutputFactor(t); // jury-rigged: half
                // PK item 44: on the real-time clock the plant runs half-week batches (every 3.5 days), same weekly totals.
                int parts = SettleScale >= 0.9999f ? 1 : 2;
                if (!sabSliceKeys.TryGetValue(t.Index, out string key))
                {
                    key = "sab:" + t.Index;
                    sabSliceKeys[t.Index] = key;
                }
                if (parts > 1)
                {
                    sliceAcc.TryGetValue(key, out double prog);
                    prog = Math.Min(1.0 / parts, prog + SettleScale * sabSpeed);
                    sliceAcc[key] = prog;
                    if (prog < 1.0 / parts - 1e-9) { ran++; continue; }
                }
                int co2 = MainGameData.SabatierCo2PerWeek / parts, ice = MainGameData.SabatierIcePerWeek / parts;
                int meth = MainGameData.SabatierMethanePerWeek / parts, ox = MainGameData.SabatierOxidizerPerWeek / parts;
                if (GetStock(MainGameResourceId.Co2) < co2
                    || IceStock - IceReservedForAir() < ice) { starved++; continue; }
                if (parts > 1) sliceAcc[key] = 0;
                TrySpendStock(MainGameResourceId.Co2, co2);
                IceStock -= ice;
                AddStock(MainGameResourceId.Methane, meth);
                AddStock(MainGameResourceId.Oxidizer, ox);
                MethaneMadeThisWeek += meth;
                OxidizerMadeThisWeek += ox;
                ran++;
            }
            if (log == null) return;
            if (ran > 0) log.Add($"+{MethaneMadeThisWeek} methane and +{OxidizerMadeThisWeek} oxygen fuel from the Sabatier plant (for the rover and the hopper).");
            if (dark > 0) log.Add("The Sabatier Plant had no power, so it made no fuel.");
            if (idle > 0) log.Add("Sabatier Plant idle — no Engineer or Generalist on shift.");
            if (starved > 0) log.Add($"Sabatier Plant waiting — it needs {MainGameData.SabatierCo2PerWeek} CO2 and {MainGameData.SabatierIcePerWeek} spare ice every 7 days (air and drinking water keep their ice).");
        }

        /// <summary>Stats panel: research line (once the tree matters) and fuel line.</summary>
        public void AppendTechSummary(StringBuilder sb)
        {
            if (sb == null || Research == null) return;
            WireResearchGate();
            bool show = MainGameStep >= 4 || Research.Active != MainGameResearchId.None;
            if (show)
            {
                sb.Append("RESEARCH · ");
                if (Research.Active != MainGameResearchId.None)
                    sb.Append(MainGameResearch.DisplayName(Research.Active)).Append(' ')
                      .Append(MainGameResearch.PointsFor(Research.Active) - Research.WeeksRemaining).Append('/')
                      .Append(MainGameResearch.PointsFor(Research.Active)).Append(" pts");
                else sb.Append("nothing running");
                sb.Append(" · +").Append(MainGameColony.PerDay(ResearchPointsPerShift())).Append(" pts/day · Labs ").Append(ScienceLabCount).AppendLine();
            }
            if (SabatierPlantCount > 0 || GetStock(MainGameResourceId.Methane) > 0)
                sb.Append("FUEL · methane ").Append(GetStock(MainGameResourceId.Methane))
                  .Append(" · oxygen ").Append(GetStock(MainGameResourceId.Oxidizer))
                  .Append(" · Sabatier ").Append(SabatierPlantCount)
                  .Append(HasRover || HasHopper ? $" · {(HasRover ? "rover" : "")}{(HasRover && HasHopper ? " + " : "")}{(HasHopper ? "hopper" : "")}" : " · for rovers and the hopper").AppendLine();
        }

        public static string ScienceLabCardText() =>
            $"<b>Science Lab</b>\nCosts <b>{MainGameData.ScienceLabMineralCost} Materials</b>, {MainGameData.BuildTimeText(MainGameBuildingId.ScienceLab)}.\n"
            + $"A Scientist on shift makes <b>1 research point every {MainGameData.LabHoursPerResearchPoint:0} lab-hours</b> (2 workdays).\n"
            + "No research needed. Finishing one opens the Research card (all research needs a lab). Needs power.";

        public static string SabatierPlantCardText() =>
            $"<b>Sabatier Plant</b>\nCosts <b>{MainGameData.SabatierMineralCost} Materials</b>, {MainGameData.BuildTimeText(MainGameBuildingId.SabatierPlant)}.\n"
            + $"Every 7 days turns <b>{MainGameData.SabatierCo2PerWeek} CO2 + {MainGameData.SabatierIcePerWeek} ice</b> into <b>+{MainGameData.SabatierMethanePerWeek} methane and +{MainGameData.SabatierOxidizerPerWeek} oxygen fuel</b>.\n"
            + "Never takes the ice the Atmosphere Processor or drinking water needs. The pressurized rover and the hopper burn this fuel (Mobility research).\n"
            + "Needs power and an Engineer or Generalist on shift. Feed it with CO2 Collectors.";

        public static string SmallReactorCardText() =>
            $"<b>Small Nuclear Reactor</b> · reactor tier 2\nCosts <b>{MainGameData.SmallReactorMineralCost} Materials</b>, {MainGameData.BuildTimeText(MainGameBuildingId.SmallReactor)}.\n"
            + $"<b>Power {MainGameData.SmallReactorPowerOutput}</b>: a compact fission plant that keeps working in dust storms and at night. No crew.\n"
            + RingLine(MainGameBuildingId.SmallReactor)
            + $"The cord crew cables it when it is placed near the grid. Rare dust-storm scram ({MainGameData.SmallReactorScramPercent}%); you choose Restart Reactor and an Engineer restarts it.";

        public static string ScienceLabBadgeText() => $"1 pt per\n{MainGameData.LabHoursPerResearchPoint:0} lab-h\na Scientist";
        public static string SabatierBadgeText() => $"+{MainGameColony.PerDay(MainGameData.SabatierMethanePerWeek)} CH4\n+{MainGameColony.PerDay(MainGameData.SabatierOxidizerPerWeek)} O2 fuel\n/day";
        public static string SmallReactorBadgeText() => "+POWER\nstorm-\nproof";
    }
}
