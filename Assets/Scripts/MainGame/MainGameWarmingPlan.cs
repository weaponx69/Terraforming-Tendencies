using System;
using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Camp Specialization, Remote Warming Rigs and Realistic Warming Deadline - Slice 1 (APPROVED 2026-12-21, Brian t1494u).
    /// A realistic 100-year warming deadline to 0 C, the corporate supply-drop taper after Independence, and the live
    /// 3-act "Zero to Regolith Production Machine to Warming" step-by-step plan shown by MainGameWarmingPlanUI.
    /// All derived from existing colony state (no new save fields), so older saves load unchanged.
    /// </summary>
    public sealed partial class MainGameColony
    {
        /// <summary>Years after landing by which Mars must reach 0 C (liquid water).</summary>
        // HGW-409 (Brian 2026-12-29): 2404, 90 years after the 2314 Age III target, so Age III warming tech has time to work.
        public const int WarmingDeadlineYears = 220;
        public const int WarmingDeadlineYear = MainGameWorksData.LandingYear + WarmingDeadlineYears;

        /// <summary>Corporate drop volume after Independence (EARTH under 50%).</summary>
        public const int CorporateDropPercentAfterIndependence = 50;
        /// <summary>Corporate drop volume once the Hellas Regolith Production Machine is online.</summary>
        public const int CorporateDropPercentRegolithMachine = 25;

        /// <summary>High-Gear Regolith: this many finished mines + powered Regolith Processors across camps, plus the Hellas trade route.</summary>
        public const int HighGearRegolithSources = 2;

        public const int HellasSectorIndex = 4;

        public bool WarmingGoalReached => (MainGameRealisticPlanetData.Enabled ? realisticPlanet.WaterStands && realisticPlanet.WaterCover >= 0.1 : PlanetTemperature + 0.0001f >= 0f)
            || (TerraformChapterActive && TerraformMilestone > MainGameWorksData.GoalIndex("thaw"));
        public int WarmingYearsLeft => Math.Max(0, WarmingDeadlineYear - Year);
        public bool WarmingDeadlineMissed => !MainGameRealisticPlanetData.Enabled && TerraformChapterActive && !ContractCancelled && !LivingPlanetWon
            && Year >= WarmingDeadlineYear && !WarmingGoalReached;

        /// <summary>Colony is independent of Earth: EARTH dependence under 50%.</summary>
        public bool EarthIndependenceReached =>
            MainGameEarthDependence.DependencePercent(this) < MainGameDependenceContractData.DeadlineMaxPercent;

        /// <summary>Compact top-readout chip.</summary>
        public string WarmingDeadlineChip()
        {
            if (!TerraformChapterActive) return "";
            if (MainGameRealisticPlanetData.Enabled) return RealisticDeadlineYear > 0 ? $"Age deadline Yr {RealisticDeadlineYear:N0} ({Math.Max(0, RealisticDeadlineYear - Year):N0} yrs left)" : "";
            if (WarmingGoalReached) return "0°C reached!";
            int left = WarmingYearsLeft;
            return "Deadline Yr " + WarmingDeadlineYear + " (" + left + " yr" + (left == 1 ? "" : "s") + " left)";
        }

        /// <summary>End of week / day: corporate pulls the plug if the deadline passes with Mars still below 0 C.</summary>
        void CheckWarmingDeadline(List<string> log)
        {
            if (!WarmingDeadlineMissed) return;
            CancelContract("Mars failed to reach 0°C before the terraforming deadline (Year " + WarmingDeadlineYear + ") — corporate pulled the plug.");
            log?.Add(ContractMessage);
        }

        // ── Corporate drop taper ─────────────────────────────────────────────

        public int CorporateDropPercent
        {
            get
            {
                if (!EarthIndependenceReached) return 100;
                return HellasRegolithMachineOnline ? CorporateDropPercentRegolithMachine : CorporateDropPercentAfterIndependence;
            }
        }

        public string CorporateDropTaperNote()
        {
            int p = CorporateDropPercent;
            if (p >= 100) return "Corporate drops: full volume until Independence (EARTH under 50%).";
            if (p == CorporateDropPercentAfterIndependence)
                return "Corporate drops tapered to " + p + "%: Mars is independent, so Martian industry carries more of the load.";
            return "Corporate drops tapered to " + p + "%: the Hellas Regolith Production Machine is online and Martian industry carries the load.";
        }

        // ── Cross-camp counts (camp in view + stored camp snapshots) ─────────

        static bool IsDeepCoreOrMineName(string def)
        {
            if (string.IsNullOrEmpty(def)) return false;
            string n = def.ToLowerInvariant();
            if (n.Contains("import") || n.Contains("ice") || n.Contains("aquifer")) return false;
            return n.Contains("deep-core") || n.Contains("mining laser") || n.Contains("ore extractor") || n.Contains("mine");
        }

        /// <summary>Finished Deep-Core Mining Lasers / ore extractors / regolith mines at the camp in view.</summary>
        public int FinishedMinesHere()
        {
            int n = 0;
            foreach (var b in BaseBuilding.ActiveBuildings)
            {
                if (b == null || b.Owner != Owner.Player1) continue;
                var so = b.ResolvedBuildingSO != null ? b.ResolvedBuildingSO : b.BuildingSO;
                if (so == null || !IsDeepCoreOrMineName(so.Name)) continue;
                var job = b.GetComponent<MainGameConstruction>();
                if (job != null && !job.IsFinished) continue;
                n++;
            }
            return n;
        }

        int CountTilesWhere(Func<MainGameTile, bool> pred)
        {
            int n = 0;
            foreach (var t in Board.Tiles) if (pred(t)) n++;
            return n;
        }

        public int PoweredRegolithProcessorsHere => CountTilesWhere(t =>
            t.Building == MainGameBuildingId.RegolithProcessor && !t.Broken && IsPowered(t.Index));

        bool NuclearHere => CountTilesWhere(t => !t.Broken && (t.Building == MainGameBuildingId.Kilopower
            || t.Building == MainGameBuildingId.SmallReactor || t.Building == MainGameBuildingId.ColonyReactor)) > 0;

        // Parsed stored-camp snapshots, keyed by sector and the exact JSON string they came from.
        // The HUD asks for the global next action every refresh (0.33 s), and each camp plan used to
        // re-parse every stored camp's full JSON, which cost ~13 ms per refresh (periodic frame hitch).
        // SnapshotJson is always replaced with a new string when a camp changes, so a reference match is current.
        static readonly System.Collections.Generic.Dictionary<MainGamePlanetSector, (string json, MainGameGameSnapshot snap)> parsedCampCache = new();

        static MainGameGameSnapshot ParseCamp(MainGamePlanetSector s)
        {
            if (s == null || string.IsNullOrEmpty(s.SnapshotJson)) return null;
            if (parsedCampCache.TryGetValue(s, out var hit) && ReferenceEquals(hit.json, s.SnapshotJson))
                return hit.snap;
            try
            {
                var snap = JsonUtility.FromJson<MainGameGameSnapshot>(s.SnapshotJson);
                parsedCampCache[s] = (s.SnapshotJson, snap);
                return snap;
            }
            catch { return null; }
        }

        /// <summary>Regolith production sources: finished mines + powered Regolith Processors across all founded camps.</summary>
        public void CountRegolithSources(out int mines, out int processors, out bool nuclear, out int deepCoreTier)
        {
            mines = FinishedMinesHere();
            processors = PoweredRegolithProcessorsHere;
            nuclear = NuclearHere;
            deepCoreTier = DeepCoreUpgradeTier;
            foreach (var s in planetSectors)
            {
                if (!s.Founded || s.Index == ActiveCampIndex) continue;
                var snap = ParseCamp(s);
                if (snap == null) continue;
                if (snap.buildings != null)
                    foreach (var b in snap.buildings)
                        if (b != null && b.finished && IsDeepCoreOrMineName(b.definition)) mines++;
                if (snap.colony?.tiles != null)
                    foreach (var t in snap.colony.tiles)
                    {
                        if (t == null || t.broken) continue;
                        if (t.building == (int)MainGameBuildingId.RegolithProcessor) processors++;
                        if (t.building == (int)MainGameBuildingId.Kilopower || t.building == (int)MainGameBuildingId.SmallReactor
                            || t.building == (int)MainGameBuildingId.ColonyReactor) nuclear = true;
                    }
                if (snap.colony != null) deepCoreTier = Math.Max(deepCoreTier, snap.colony.deepCoreUpgradeTier);
            }
        }

        /// <summary>Any mine pad in the camp in view, or a saved pad in a stored camp, worked down to its Secondary Deep Vein.</summary>
        public bool AnyDeepVeinTapped()
        {
            foreach (var m in UnityEngine.Object.FindObjectsByType<MainGameMineExtractor>(FindObjectsInactive.Exclude))
                if (m != null && m.OnDeepVein) return true;
            foreach (var s in planetSectors)
            {
                if (!s.Founded || s.Index == ActiveCampIndex) continue;
                var snap = ParseCamp(s);
                if (snap?.world?.deposits == null || snap.buildings == null) continue;
                bool hasMine = false;
                foreach (var b in snap.buildings) if (b != null && b.finished && IsDeepCoreOrMineName(b.definition)) { hasMine = true; break; }
                if (!hasMine) continue;
                foreach (var d in snap.world.deposits)
                    if (d != null && d.discovered && d.amount <= 0 && !string.IsNullOrEmpty(d.supply)) return true;
            }
            return false;
        }

        public bool HellasFounded => planetSectors.Count > HellasSectorIndex && planetSectors[HellasSectorIndex].Founded;

        /// <summary>Hellas ships its goods to Landing Basin (sector 0).</summary>
        public bool HellasTradeRouteToLandingBasin =>
            HellasFounded && planetSectors[HellasSectorIndex].RouteTarget == 0;

        public bool HellasRegolithMachineOnline
        {
            get
            {
                if (!HellasTradeRouteToLandingBasin) return false;
                CountRegolithSources(out int mines, out int procs, out _, out _);
                return mines + procs >= HighGearRegolithSources;
            }
        }
    }

    public enum WarmingPlanStatus { Todo, Next, Done }

    public sealed class WarmingPlanStep
    {
        public int Act;
        public string Title;
        public string Progress;
        public string NextAction;
        public bool Done;
        public WarmingPlanStatus Status;
    }

    public static class MainGameWarmingPlan
    {
        public static readonly string[] ActTitles =
        {
            "ACT 1 — CORPORATE LIFELINE → INDEPENDENCE",
            "ACT 2 — ZERO → REGOLITH PRODUCTION MACHINE (TURNING POINT)",
            MainGameRealisticPlanetData.Enabled ? "ACT 3 — PLANETARY WARMING (THAW AT −30°C)" : "ACT 3 — FULL PLANETARY WARMING PUSH (0°C BEFORE THE DEADLINE)",
        };

        static WarmingPlanStep Step(int act, string title, bool done, string progress, string next) =>
            new WarmingPlanStep { Act = act, Title = title, Done = done, Progress = progress, NextAction = next };

        public static List<WarmingPlanStep> Build(MainGameColony c)
        {
            var steps = new List<WarmingPlanStep>();
            if (c == null) return steps;
            int earth = MainGameEarthDependence.DependencePercent(c);
            bool air = c.AnyPoweredOxygen();
            int beds = c.TotalBeds();
            bool bedsOk = beds >= c.Colonists;
            bool power = c.EnergyGeneration() > 0;
            steps.Add(Step(0, "Stabilize colony power, air and beds", air && bedsOk && power,
                "power " + (power ? "online" : "none") + " · air " + (air ? "powered processor" : "no powered processor") + " · beds " + beds + "/" + c.Colonists,
                !power ? "Bring a power source online." : !air ? "Build and power the Atmosphere Processor." : "Build more Habitat beds so every colonist has a bed."));
            steps.Add(Step(0, "Reach Independence (EARTH < 50%) — corporate drops taper off", c.EarthIndependenceReached,
                "EARTH " + earth + "% · " + MainGameEarthDependence.LocalNeedCount(c) + "/" + MainGameEarthDependence.NeedCount + " needs made on Mars",
                "Make more needs on Mars (Details lists what still comes from Earth) until EARTH is under 50%."));

            bool hellas = c.HellasFounded;
            bool surveyed = c.HasSurveyedMineralsDeposit();
            c.CountRegolithSources(out int mines, out int procs, out bool nuclear, out int tier);
            bool vein = c.AnyDeepVeinTapped();
            bool route = c.HellasTradeRouteToLandingBasin;
            int sources = mines + procs;
            steps.Add(Step(1, "Found the Hellas mining camp and survey mineral pads", hellas && surveyed,
                "Hellas " + (hellas ? "founded" : "not founded") + " · mineral pads " + (surveyed ? "surveyed" : "not surveyed"),
                !hellas ? "Open the Planet Map and found Hellas." : "Send the Survey Team to uncover mineral pads."));
            steps.Add(Step(1, "Build and power Deep-Core Mining / Extractors + Regolith Processors", mines >= 1 && procs >= 1,
                "mines " + mines + " · powered Regolith Processors " + procs,
                mines < 1 ? "Build a Deep-Core Mining Laser or extractor on a surveyed pad." : "Build a Regolith Processor and connect it to power."));
            steps.Add(Step(1, "Bring nuclear power and Deep-Vein continuous output online", nuclear && (vein || tier >= 1),
                "nuclear " + (nuclear ? "online" : "none") + " · Deep-Core upgrade tier " + tier + " · deep vein " + (vein ? "tapped" : "not yet") + " · deep-vein share " + MainGameDeepVein.SharePercent(c) + "%",
                !nuclear ? "Build a Kilopower Unit (reactors stay behind their research)." : "Upgrade the Deep-Core Mining Laser so deep veins yield more."));
            steps.Add(Step(1, "Link the trade route from Hellas to Landing Basin", route,
                route ? "Hellas ships to Landing Basin" : hellas ? "Hellas is not shipping to Landing Basin" : "Hellas not founded",
                "On the Planet Map, set the Hellas trade route to Landing Basin."));
            steps.Add(Step(1, "Reach High-Gear Regolith throughput (" + MainGameColony.HighGearRegolithSources + "+ sources + Hellas trade route)", c.HellasRegolithMachineOnline,
                "sources " + sources + "/" + MainGameColony.HighGearRegolithSources + " · trade route " + (route ? "linked" : "not linked"),
                sources < MainGameColony.HighGearRegolithSources ? "Add powered Regolith Processors or Deep-Core mines." : "Link the Hellas to Landing Basin trade route."));

            float t = c.PlanetTemperature;
            int ghg = MainGameRealisticPlanetData.Enabled ? c.ActiveGhgFactoryCount : c.GhgFactoryPoweredCount;
            bool nanoResearched = c.Research != null && c.Research.IsUnlocked(MainGameResearchId.NanorodAerosols);
            int nano = c.Built(MainGamePlanetProject.NanorodLoft);
            int polar = c.Built(MainGamePlanetProject.PolarRelease);
            int mirrors = c.Built(MainGamePlanetProject.OrbitalMirror);
            if (!MainGameRealisticPlanetData.Enabled)
            steps.Add(Step(2, "Kickstart warming to -50°C with Landing Basin GHG Factories", t + 0.0001f >= MainGameAgeOneMission.WarmGoal,
                "now " + t.ToString("0.0") + "°C · powered GHG Factories " + ghg,
                "Build and power GHG Factories at Landing Basin."));
            steps.Add(Step(2, MainGameRealisticPlanetData.Enabled ? "Research and run the Graphene Disk Loft (+30°C)" : "Research and run the Graphene Disk Loft (+30°C), made from CO2 in Martian air", nano > 0,
                "research " + (nanoResearched ? "done" : "not yet") + " · Graphene Disk Loft " + (nano > 0 ? "running" : "not built"),
                !nanoResearched ? "Research Graphene Aerosols at the Science Lab." : "Start the Graphene Disk Loft from the Planet Map projects."));
            if (MainGameRealisticPlanetData.Enabled)
            steps.Add(Step(2, MainGameRealisticPlanetData.Enabled ? "Thaw Mars to meltwater in Age I" : "Cross 0°C (liquid water) before Year " + MainGameColony.WarmingDeadlineYear, c.WarmingGoalReached,
                MainGameRealisticPlanetData.Enabled ? "now " + t.ToString("0.0") + "°C · Year " + c.Year.ToString("N0") : "now " + t.ToString("0.0") + "°C · Year " + c.Year + " · " + c.WarmingYearsLeft + " years left",
                "Keep every warming project running. The Graphene Disk Loft makes its disks from CO2 in the air."));
            if (MainGameRealisticPlanetData.Enabled)
                steps.Add(Step(2, "Warm Mars about 30°C in Age I", t + 0.0001f >= MainGameAgeOneMission.WarmGoal,
                    "now " + t.ToString("0.0") + "°C · heading for " + c.TemperatureTarget.ToString("0") + "°C",
                    "Keep the Graphene Disk Loft running. It uses CO2 from the air and releases a little oxygen."));
            if (MainGameRealisticPlanetData.Enabled)
                steps.Add(Step(2, "Expand aerosol capacity as the air thickens", t + 0.0001f >= MainGameRealisticPlanetData.WinTemperature,
                    "expansions " + c.Built(MainGamePlanetProject.AerosolExpansion) + "/" + MainGameRealisticPlanetData.AerosolExpansionMax + " · air allows " + c.RealisticPlanet.Ceiling.ToString("0.0") + "°C",
                    "Start Expand aerosol capacity from the Planet Map projects when the air allows more warmth."));
            steps.Add(Step(2, MainGameRealisticPlanetData.Enabled ? "Run Polar CO2 Release" : "Run Polar CO2 Release / Orbital Mirrors (once above -55°C)", polar > 0 || mirrors > 0,
                "now " + t.ToString("0.0") + "°C · polar release " + polar + " · orbital mirrors " + mirrors + (t < MainGameWorksData.PolarReleaseMinTemperature ? " · needs above -55°C" : ""),
                "Start Polar CO2 Release or an Orbital Mirror from the Planet Map projects."));
            if (!MainGameRealisticPlanetData.Enabled)
            steps.Add(Step(2, MainGameRealisticPlanetData.Enabled ? "Thaw Mars to -30°C with meltwater in Age I" : "Cross 0°C (liquid water) before Year " + MainGameColony.WarmingDeadlineYear, c.WarmingGoalReached,
                MainGameRealisticPlanetData.Enabled ? "now " + t.ToString("0.0") + "°C · Year " + c.Year.ToString("N0") : "now " + t.ToString("0.0") + "°C · Year " + c.Year + " · " + c.WarmingYearsLeft + " years left",
                "Keep every warming project running and fed with regolith."));

            bool nextSet = false;
            foreach (var s in steps)
            {
                if (s.Done) s.Status = WarmingPlanStatus.Done;
                else if (!nextSet) { s.Status = WarmingPlanStatus.Next; nextSet = true; }
                else s.Status = WarmingPlanStatus.Todo;
            }
            return steps;
        }

        public static string NextActionLine(List<WarmingPlanStep> steps)
        {
            foreach (var s in steps)
                if (s.Status == WarmingPlanStatus.Next) return "NEXT: " + s.Title + " — " + s.NextAction;
            return "All plan steps done: Mars is warm. Keep the colony thriving.";
        }
    }
}
