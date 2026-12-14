using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    public enum MainGameResearchTier { Tier1 = 1, Tier2 = 2, Tier3 = 3 }

    public enum MainGameResearchId
    {
        None = 0,
        FasterBuild = 1,
        LongerPowerReach = 2,
        ExtraScanType = 3,
        /// <summary>Survey paint overage costs 25% fewer colony days per extra hex.</summary>
        ExtendedSurvey = 4,
        // PK 26 research tree (APPROVED 2026-12-04, Brian t9u/t13u). Appended: saves store the int.
        /// <summary>Survival: unlocks the Science Lab building (after the prologue beds goal).</summary>
        ScienceLab = 5,
        /// <summary>ISRU: unlocks the Regolith Processor.</summary>
        RegolithProcessing = 6,
        /// <summary>ISRU: unlocks the Sabatier Plant and, with it, the CO2 Collector (Brian t14u: no CO2 building before the thing that needs it).</summary>
        SabatierFuel = 7,
        /// <summary>Industry: unlocks the Small Nuclear Reactor (storm-proof power). Needs an ISRU node.</summary>
        SmallNuclearReactor = 8,
        // PK 26 steps (c)-(d) Mobility tier. Appended: saves store the int.
        /// <summary>Mobility: the pressurized rover (founding trips and supply runs to neighboring non-polar sectors).</summary>
        PressurizedRover = 9,
        /// <summary>Mobility: the methane/oxygen hopper (the polar caps).</summary>
        Hopper = 10,
        /// <summary>Mobility: sintered-regolith roads and landing pads (trips burn half the fuel, 1 shift faster).</summary>
        SinteredRoads = 11,
        // PK 32 (b) reactor tiers (APPROVED 2026-12-05, Brian t81u). Appended: saves store the int.
        /// <summary>Industry: unlocks the tier 3 Colony Reactor. After Keep Playing, needs a finished Small Nuclear Reactor.</summary>
        ColonyReactor = 12,
        // PK t601u Earth Dependence — local recipes that clear late meter categories (buildings land with t607).
        /// <summary>Fabrication: local electronics / printed circuits. Clears Earth Dependence Electronics.</summary>
        LocalElectronics = 13,
        /// <summary>Colony: local medicine production. Clears Earth Dependence Medicine.</summary>
        LocalMedicine = 14,
    }

    /// <summary>PK 26 tiers, in tree order.</summary>
    public enum MainGameTechTier { Survival = 0, Isru = 1, Mobility = 2, Industry = 3, Terraforming = 4 }

    /// <summary>One researchable node in the PK 26 tree.</summary>
    public sealed class MainGameTechNode
    {
        public MainGameResearchId Id;
        public string Name;
        public MainGameTechTier Tier;
        /// <summary>Research points to finish (one point per shift from the landing kit's field bench).</summary>
        public int Points;
        /// <summary>Any one of these must be done first (empty = none).</summary>
        public MainGameResearchId[] AnyOf = System.Array.Empty<MainGameResearchId>();
        /// <summary>Needs a finished Science Lab at the camp (PK 26: a Scientist with no lab cannot run these).</summary>
        public bool NeedsLab;
        /// <summary>Buildings this node puts in the hand.</summary>
        public MainGameBuildingId[] Unlocks = System.Array.Empty<MainGameBuildingId>();
        public string What = "";
    }

    public static class MainGameTechTree
    {
        public static readonly MainGameTechNode[] Nodes =
        {
            new() { Id = MainGameResearchId.ScienceLab, Name = "Science Lab", Tier = MainGameTechTier.Survival, Points = 2,
                Unlocks = new[] { MainGameBuildingId.ScienceLab }, What = "Science Lab building: a Scientist on shift makes research points" },
            new() { Id = MainGameResearchId.FasterBuild, Name = "Faster Build", Tier = MainGameTechTier.Survival, Points = 2, What = "Builds need 25% fewer crew-hours" },
            new() { Id = MainGameResearchId.LongerPowerReach, Name = "Longer Power Reach", Tier = MainGameTechTier.Survival, Points = 3, What = "Power reaches 3 tiles" },
            new() { Id = MainGameResearchId.ExtraScanType, Name = "Extra Scan Type", Tier = MainGameTechTier.Survival, Points = 2, What = "Scans name deposit types" },
            new() { Id = MainGameResearchId.ExtendedSurvey, Name = "Extended Survey", Tier = MainGameTechTier.Survival, Points = 2, What = "EVA suits carry 25% more suit-hours for long surveys" },
            new() { Id = MainGameResearchId.RegolithProcessing, Name = "Regolith Processing", Tier = MainGameTechTier.Isru, Points = 6, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.ScienceLab },
                Unlocks = new[] { MainGameBuildingId.RegolithProcessor }, What = "Regolith Processor: Materials and iron from the soil" },
            new() { Id = MainGameResearchId.SabatierFuel, Name = "Sabatier Fuel", Tier = MainGameTechTier.Isru, Points = 8, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.ScienceLab },
                Unlocks = new[] { MainGameBuildingId.SabatierPlant, MainGameBuildingId.Co2Collector },
                What = "Sabatier Plant (CO2 + ice to methane and oxygen fuel) and the CO2 Collector that feeds it" },
            new() { Id = MainGameResearchId.SmallNuclearReactor, Name = "Small Nuclear Reactor", Tier = MainGameTechTier.Industry, Points = 10, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.RegolithProcessing, MainGameResearchId.SabatierFuel },
                Unlocks = new[] { MainGameBuildingId.SmallReactor }, What = "Storm-proof power for processors, collectors and the Sabatier Plant" },
            new() { Id = MainGameResearchId.PressurizedRover, Name = "Pressurized Rover", Tier = MainGameTechTier.Mobility, Points = 6, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.SabatierFuel },
                What = "Pressurized rover (build on the Planet Map: iron + Materials). Burns methane + oxygen to found camps next door and run supplies" },
            new() { Id = MainGameResearchId.Hopper, Name = "Hopper", Tier = MainGameTechTier.Mobility, Points = 10, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.PressurizedRover },
                What = "Hopper (build on the Planet Map: iron + Materials). A methane/oxygen hop that reaches the polar caps" },
            new() { Id = MainGameResearchId.SinteredRoads, Name = "Sintered Roads and Pads", Tier = MainGameTechTier.Mobility, Points = 6, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.PressurizedRover },
                What = "Roads and landing pads: trips and supply runs burn half the fuel and take 1 week less" },
            new() { Id = MainGameResearchId.ColonyReactor, Name = "Colony Reactor", Tier = MainGameTechTier.Industry, Points = MainGameData.ColonyReactorResearchPoints, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.SmallNuclearReactor },
                Unlocks = new[] { MainGameBuildingId.ColonyReactor }, What = "Tier 3 reactor (power 5) for the industrial base, with wider rings" },
            new() { Id = MainGameResearchId.LocalElectronics, Name = "Printed Electronics", Tier = MainGameTechTier.Industry, Points = 12, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.RegolithProcessing },
                What = "Local printed circuits and controllers — colony no longer needs Earth electronics drops (Earth Dependence)" },
            new() { Id = MainGameResearchId.LocalMedicine, Name = "Medical Bay", Tier = MainGameTechTier.Survival, Points = 10, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.ScienceLab },
                What = "Local medicine and clinic stores — colony no longer needs Earth medical drops (Earth Dependence)" },
        };

        /// <summary>Nodes PK 26 lists that are not built yet (shown as "coming later", not researchable).</summary>
        public static string ComingLater(MainGameTechTier tier) => tier switch
        {
            MainGameTechTier.Isru => "Water from hydrated minerals · Perchlorate oxygen · MOXIE air-to-oxygen",
            MainGameTechTier.Mobility => "Utility rover · Fuel depot",
            MainGameTechTier.Industry => "Foundry selector · Steel frames · Rare-metal refining",
            MainGameTechTier.Terraforming => "Gating the planet projects (until approved, project cards stay as they are)",
            _ => ""
        };

        public static string TierName(MainGameTechTier tier) => tier switch
        {
            MainGameTechTier.Survival => "SURVIVAL",
            MainGameTechTier.Isru => "ISRU (LIVING OFF MARS)",
            MainGameTechTier.Mobility => "MOBILITY",
            MainGameTechTier.Industry => "INDUSTRY",
            _ => "TERRAFORMING"
        };

        public static MainGameTechNode Get(MainGameResearchId id)
        {
            foreach (var n in Nodes) if (n.Id == id) return n;
            return null;
        }

        /// <summary>The node that unlocks <paramref name="b"/>, or None.</summary>
        public static MainGameResearchId NodeFor(MainGameBuildingId b)
        {
            foreach (var n in Nodes)
                foreach (var u in n.Unlocks) if (u == b) return n.Id;
            return MainGameResearchId.None;
        }
    }

    public class MainGameResearch
    {
        readonly HashSet<MainGameResearchId> unlocked = new();
        public MainGameResearchId Active { get; private set; }
        /// <summary>Research points still needed on <see cref="Active"/> (PK 26). Equals shifts with only the field bench.</summary>
        public int WeeksRemaining { get; private set; }
        /// <summary>Colony-side gate (lab built, prologue finished). Returns a reason, or null when the node may start.</summary>
        public System.Func<MainGameResearchId, string> Gate;
        readonly List<MainGameResearchId> justCompleted = new();

        public bool IsTierUnlocked(MainGameResearchTier tier) =>
            tier == MainGameResearchTier.Tier1 ||
            (tier == MainGameResearchTier.Tier2 && unlocked.Count > 0);

        public bool IsUnlocked(MainGameResearchId id) =>
            id == MainGameResearchId.None || unlocked.Contains(id);

        /// <summary>True when at least one Tier-2 research id is still locked (hand seating).</summary>
        public bool HasLockedProject()
        {
            foreach (var n in MainGameTechTree.Nodes)
                if (!unlocked.Contains(n.Id) && WhyCannotBegin(n.Id, ignoreActive: true) == null) return true;
            return false;
        }

        /// <summary>Why <paramref name="id"/> cannot start now, or null (PK 26 prerequisites and lab gate).</summary>
        public string WhyCannotBegin(MainGameResearchId id, bool ignoreActive = false)
        {
            var node = MainGameTechTree.Get(id);
            if (node == null) return "No project";
            if (unlocked.Contains(id)) return "Already unlocked";
            if (!ignoreActive && Active != MainGameResearchId.None) return "Research already underway";
            if (node.AnyOf.Length > 0)
            {
                bool any = false;
                foreach (var p in node.AnyOf) if (unlocked.Contains(p)) { any = true; break; }
                if (!any)
                {
                    var names = new List<string>();
                    foreach (var p in node.AnyOf) names.Add(DisplayName(p));
                    return "Needs " + string.Join(" or ", names) + " first";
                }
            }
            return Gate?.Invoke(id);
        }

        /// <summary>Mark a node done without research (old saves, PK 26 migration).</summary>
        public void Grant(MainGameResearchId id)
        {
            if (id == MainGameResearchId.None) return;
            unlocked.Add(id);
            if (Active == id) { Active = MainGameResearchId.None; WeeksRemaining = 0; }
        }

        /// <summary>Nodes finished since the last call (the colony turns them into cards).</summary>
        public List<MainGameResearchId> TakeCompleted()
        {
            var l = new List<MainGameResearchId>(justCompleted);
            justCompleted.Clear();
            return l;
        }

        /// <summary>One readable line for the research screen. state: 0 done, 1 running, 2 can start, 3 locked.</summary>
        public string NodeLine(MainGameResearchId id, out int state)
        {
            var n = MainGameTechTree.Get(id);
            string name = DisplayName(id);
            int pts = PointsFor(id);
            string unlocks = "";
            if (n != null && n.Unlocks.Length > 0)
            {
                var names = new List<string>();
                foreach (var b in n.Unlocks) names.Add(MainGameData.Get(b).DisplayName);
                unlocks = "  >  " + string.Join(" + ", names);
            }
            else if (n != null) unlocks = "  >  " + n.What;
            if (unlocked.Contains(id)) { state = 0; return $"DONE  {name}{unlocks}"; }
            if (Active == id)
            {
                state = 1;
                return $"RUNNING  {name} — {pts - WeeksRemaining}/{pts} pts{unlocks}";
            }
            string why = WhyCannotBegin(id, ignoreActive: true);
            if (why == null)
            {
                state = Active == MainGameResearchId.None ? 2 : 3;
                return $"{name} — {pts} pts{unlocks}";
            }
            state = 3;
            return $"LOCKED  {name} — {pts} pts · {why}{unlocks}";
        }

        public static int PointsFor(MainGameResearchId id) => MainGameTechTree.Get(id)?.Points ?? MainGameData.ResearchWeeks(id);

        public bool TryBegin(MainGameResearchId id, out string reason)
        {
            reason = null;
            if (id == MainGameResearchId.None) { reason = "No project"; return false; }
            reason = WhyCannotBegin(id);
            if (reason != null) return false;
            Active = id;
            WeeksRemaining = PointsFor(id);
            LabHours = 0f;
            curiosityProgress = 0;
            return true;
        }

        /// <summary>Pause / HUD label for a research id.</summary>
        public static string DisplayName(MainGameResearchId id) => MainGameTechTree.Get(id)?.Name ?? id switch
        {
            MainGameResearchId.FasterBuild => "Faster Build",
            MainGameResearchId.LongerPowerReach => "Longer Power Reach",
            MainGameResearchId.ExtraScanType => "Extra Scan Type",
            MainGameResearchId.ExtendedSurvey => "Extended Survey",
            _ => id.ToString()
        };

        int curiosityProgress;

        /// <summary>
        /// Item 13 Curiosity bonus (percent). Each 100% takes one shift off the active project,
        /// but never the last shift, so completion still happens in <see cref="TickWeek"/>.
        /// </summary>
        public void AddCuriosityProgress(int percent)
        {
            if (Active == MainGameResearchId.None || percent <= 0) return;
            curiosityProgress += percent;
            while (curiosityProgress >= 100 && WeeksRemaining > 1)
            {
                curiosityProgress -= 100;
                WeeksRemaining--;
            }
        }

        public void TickWeek(List<string> log) => TickWeek(log, 1);

        /// <summary>Part C: lab-hours worked toward the next research point.</summary>
        public float LabHours { get; private set; }

        /// <summary>
        /// Part C (2026-12-11): staffed Scientists add lab-hours (one each per work hour); every
        /// <see cref="MainGameData.LabHoursPerResearchPoint"/> (16) lab-hours is one research point.
        /// </summary>
        public void AddLabHours(float hours, List<string> log)
        {
            if (Active == MainGameResearchId.None || WeeksRemaining <= 0 || hours <= 0f) return;
            LabHours += hours;
            while (LabHours + 1e-4f >= MainGameData.LabHoursPerResearchPoint && Active != MainGameResearchId.None)
            {
                LabHours -= MainGameData.LabHoursPerResearchPoint;
                TickWeek(log, 1);
            }
            if (Active == MainGameResearchId.None) LabHours = 0f;
        }

        /// <summary>PK 26: spend this shift's research points on the active node.</summary>
        public void TickWeek(List<string> log, int points)
        {
            if (Active == MainGameResearchId.None || WeeksRemaining <= 0) return;
            WeeksRemaining = System.Math.Max(0, WeeksRemaining - System.Math.Max(1, points));
            if (WeeksRemaining > 0) return;
            unlocked.Add(Active);
            justCompleted.Add(Active);
            log?.Add($"Research complete: {DisplayName(Active)}");
            Active = MainGameResearchId.None;
        }

        /// <summary>Save (PK item 16).</summary>
        internal void CaptureInto(MainGameColonySnapshot s)
        {
            s.researchUnlocked.Clear();
            foreach (var id in unlocked) s.researchUnlocked.Add((int)id);
            s.researchActive = (int)Active;
            s.researchWeeksRemaining = WeeksRemaining;
            s.researchCuriosityProgress = curiosityProgress;
            s.researchLabHours = LabHours;
        }

        /// <summary>Load (PK item 16).</summary>
        internal void RestoreFrom(MainGameColonySnapshot s)
        {
            unlocked.Clear();
            foreach (int id in s.researchUnlocked) unlocked.Add((MainGameResearchId)id);
            Active = (MainGameResearchId)s.researchActive;
            WeeksRemaining = s.researchWeeksRemaining;
            curiosityProgress = s.researchCuriosityProgress;
            LabHours = System.Math.Max(0f, s.researchLabHours);
        }

        /// <summary>
        /// Part C (2026-12-11): the colony-day penalty for Survey Team hexes over the card budget is gone (always 0).
        /// The trail is limited by <see cref="EvaSuitHours"/> instead. Kept for the survey paint code that reads it.
        /// </summary>
        public float SurveyOverageDaysPerHex() => 0f;

        /// <summary>Part C: suit-hours the Survey Team carries per sortie (Extended Survey: +25%).</summary>
        public float EvaSuitHours() =>
            MainGameData.SurveyEvaSuitHours * (IsUnlocked(MainGameResearchId.ExtendedSurvey) ? 1.25f : 1f);
    }
}
