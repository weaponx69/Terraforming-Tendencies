using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-387: one per-site, per-Age problem record, keyed by (siteIndex, age).
    /// Saved in MainGameColonySnapshot.siteAgeProblems; older saves have no list and start clean.
    /// </summary>
    [Serializable]
    public class MainGameSiteAgeProblemSave
    {
        public int siteIndex;
        /// <summary>0 = Age I ... 4 = Age V.</summary>
        public int age;
        /// <summary>Index into the biome/role-matched problem catalog.</summary>
        public int problemId;
        public bool resolved;
        public int raisedYear;
        public int resolvedYear;
    }

    /// <summary>
    /// HGW-387 — Per-Site Age Problems (Brian: "All sites in every age should get a problem too so the player
    /// doesnt just sit at the command post the whole age.").
    /// Every founded colony site (home Command Post and every outpost) gets one biome/role-matched problem in every
    /// Age (I-V). The problem stays active until the player is AT that site and resolves it there.
    /// Presentation (Planet Map badges, HUD banner, guide callout, on-site panel) lives in MainGameSiteAgeProblemUI.
    /// Never touches research locks, rates, or timelines.
    /// </summary>
    public sealed partial class MainGameColony
    {
        readonly List<MainGameSiteAgeProblemSave> siteAgeProblems = new();

        struct SiteAgeProblemDef
        {
            public string Title;
            public string Detail;
            public string Fix;
            public SiteAgeProblemDef(string t, string d, string f) { Title = t; Detail = d; Fix = f; }
        }

        // [specialty group][age]: 0 home (Landing Basin), 1 polar caps, 2 mineral highlands (Tharsis), 3 warm equator, 4 lowland basin (Hellas).
        static readonly SiteAgeProblemDef[,] SiteAgeProblemCatalog =
        {
            {
                new SiteAgeProblemDef("Dust-Choked Solar Array", "Wind-blown dust has buried the home camp's solar array; power output is falling.", "Send the crew out to brush and clear the array panels."),
                new SiteAgeProblemDef("Regolith Berm Slump", "The radiation berm around the starter camp has slumped after freeze-thaw cycles.", "Rebuild and compact the slumped berm section."),
                new SiteAgeProblemDef("Command Center Airlock Fault", "The command center airlock seals are leaking atmosphere.", "Replace the airlock seals and pressure-test the lock."),
                new SiteAgeProblemDef("District Drainage Backup", "Thaw mud has backed up the civic district drains around the command center.", "Clear and re-lay the blocked district drains."),
                new SiteAgeProblemDef("Capital Grid Overload", "The living-world capital grid is overloaded at the old command center feeders.", "Rebalance the capital feeders and bring the backup loop online."),
            },
            {
                new SiteAgeProblemDef("Polar Freeze-Up", "Extreme polar cold has frozen the outpost's exposed lines and jammed its equipment.", "Thaw and re-insulate the frozen lines and free the jammed gear."),
                new SiteAgeProblemDef("CO2 Ice Buildup on Collectors", "Dry-ice frost is caking the polar collector field.", "Clear the CO2 frost off the collectors and fit frost shields."),
                new SiteAgeProblemDef("Polar Cap Crevasse", "A crevasse has opened across the polar outpost's supply track.", "Bridge and mark the crevasse so crews and convoys can cross."),
                new SiteAgeProblemDef("Meltwater Undercutting", "Seasonal meltwater is undercutting the polar outpost's foundations.", "Shore up the foundations and cut a meltwater diversion channel."),
                new SiteAgeProblemDef("Polar Reservoir Freeze", "The polar reservoir feeding the settlement has frozen solid.", "Restart the reservoir heaters and break up the ice."),
            },
            {
                new SiteAgeProblemDef("Highland Cave-In", "Loose highland rock has caved into a dug-in shelter and blocked access.", "Shore up the roof and dig out the blocked shelter."),
                new SiteAgeProblemDef("Canyon Power Fault", "A power fault in the canyon run has cut part of the mining outpost off the grid.", "Trace the fault, splice the canyon cable and restore the grid."),
                new SiteAgeProblemDef("Mine Shaft Collapse", "A mine shaft at the highland outpost has partly collapsed.", "Reinforce the shaft with supports and clear the collapse."),
                new SiteAgeProblemDef("Highland Slope Slide", "A slope slide has buried a highland district road.", "Clear the slide and anchor the slope."),
                new SiteAgeProblemDef("Highland Transit Tunnel Crack", "Cracks have appeared in the highland transit tunnel lining.", "Patch and re-line the cracked tunnel section."),
            },
            {
                new SiteAgeProblemDef("Dust-Choked Collector Array", "Dust has choked the equatorial collector array.", "Clean the collectors and fit dust covers."),
                new SiteAgeProblemDef("Greenhouse Seal Failure", "Equatorial greenhouse seals have cracked in the day-night temperature swing.", "Replace the cracked seals and re-pressurize the greenhouses."),
                new SiteAgeProblemDef("Equatorial Water-Line Leak", "A buried water line at the equatorial settlement is leaking.", "Excavate the line, patch the leak and pressure-test it."),
                new SiteAgeProblemDef("Farm Soil Salinity Spike", "Salts are building up in the equatorial farm soil.", "Flush and treat the affected farm plots."),
                new SiteAgeProblemDef("Equatorial Canal Silt-Up", "Silt has choked the equatorial canals.", "Dredge the canals and repair the silt traps."),
            },
            {
                new SiteAgeProblemDef("Basin Water-Line Leak", "A water line in the lowland basin is leaking into the regolith.", "Dig down to the line, patch the leak and pressure-test it."),
                new SiteAgeProblemDef("Basin Regolith Instability", "Soft basin regolith is settling under the outpost pads.", "Re-level and compact the settling pads."),
                new SiteAgeProblemDef("Lowland Dust Drift Burial", "Drifting dust has half-buried the lowland outpost's lower modules.", "Dig out the buried modules and raise dust fences."),
                new SiteAgeProblemDef("Basin Seepage Flooding", "Thaw seepage is flooding the low basin around the camp.", "Pump out the seepage and raise a low berm."),
                new SiteAgeProblemDef("Basin Shoreline Erosion", "The new basin shoreline is eroding toward the settlement.", "Build up the shoreline defenses."),
            },
        };

        static int SiteAgeProblemGroup(int site)
        {
            if (site < 0 || site >= MainGamePlanetData.Sectors.Length) return 0;
            return MainGamePlanetData.Sectors[site].Specialty switch
            {
                MainGameSectorSpecialty.PolarIce => 1,
                MainGameSectorSpecialty.MineralHighlands => 2,
                MainGameSectorSpecialty.WarmEquator => 3,
                MainGameSectorSpecialty.LowlandBasin => 4,
                _ => 0
            };
        }

        static SiteAgeProblemDef SiteAgeProblemDefFor(int problemId)
        {
            int g = Mathf.Clamp(problemId / 5, 0, 4);
            int a = Mathf.Clamp(problemId % 5, 0, 4);
            return SiteAgeProblemCatalog[g, a];
        }

        public static string SiteAgeProblemTitle(int problemId) => SiteAgeProblemDefFor(problemId).Title;
        public static string AgeRoman(int age) => age switch { 0 => "I", 1 => "II", 2 => "III", 3 => "IV", 4 => "V", _ => (age + 1).ToString() };

        public IReadOnlyList<MainGameSiteAgeProblemSave> SiteAgeProblems => siteAgeProblems;

        /// <summary>
        /// Make sure every founded site has its record for the current Age (and for any Age it skipped past while
        /// unvisited). Cheap; safe to call every frame or tick.
        /// </summary>
        public void EnsureSiteAgeProblems()
        {
            if (!TerraformChapterActive || ContractCancelled) return;
            int era = Mathf.Clamp((int)CurrentEra, 0, 4);
            for (int i = 0; i < PlanetSectors.Count && i < MainGamePlanetData.Sectors.Length; i++)
            {
                var s = PlanetSectors[i];
                if (!s.Founded) continue;
                bool any = false;
                int lastAge = -1;
                for (int k = 0; k < siteAgeProblems.Count; k++)
                {
                    var p = siteAgeProblems[k];
                    if (p.siteIndex != i) continue;
                    any = true;
                    if (p.age > lastAge) lastAge = p.age;
                }
                // A newly founded site starts with the current Age; a site that lived through earlier Ages gets each one.
                int from = any ? lastAge + 1 : era;
                for (int a = from; a <= era; a++)
                {
                    siteAgeProblems.Add(new MainGameSiteAgeProblemSave
                    {
                        siteIndex = i,
                        age = a,
                        problemId = SiteAgeProblemGroup(i) * 5 + a,
                        resolved = false,
                        raisedYear = Year
                    });
                    Note($"[{SiteDisplayName(i)}] Age {AgeRoman(a)} site problem: {SiteAgeProblemTitle(SiteAgeProblemGroup(i) * 5 + a)}. Go to {SiteDisplayName(i)} to resolve it.");
                }
            }
        }

        /// <summary>Oldest unresolved Age problem at a founded site, or null.</summary>
        public MainGameSiteAgeProblemSave ActiveSiteAgeProblem(int site)
        {
            if (site < 0 || site >= PlanetSectors.Count || !PlanetSectors[site].Founded) return null;
            MainGameSiteAgeProblemSave best = null;
            for (int k = 0; k < siteAgeProblems.Count; k++)
            {
                var p = siteAgeProblems[k];
                if (p.siteIndex != site || p.resolved) continue;
                if (best == null || p.age < best.age) best = p;
            }
            return best;
        }

        public bool SiteAgeProblemResolved(int site, int age)
        {
            for (int k = 0; k < siteAgeProblems.Count; k++)
                if (siteAgeProblems[k].siteIndex == site && siteAgeProblems[k].age == age) return siteAgeProblems[k].resolved;
            return false;
        }

        /// <summary>Most urgent unresolved Age problem at a founded site other than the one in view.</summary>
        public bool TryGetRemoteSiteAgeProblem(out int site, out MainGameSiteAgeProblemSave problem)
        {
            site = -1;
            problem = null;
            for (int i = 0; i < PlanetSectors.Count; i++)
            {
                if (i == ActiveCampIndex) continue;
                var p = ActiveSiteAgeProblem(i);
                if (p == null) continue;
                if (problem == null || p.age < problem.age) { problem = p; site = i; }
            }
            return problem != null;
        }

        public string SiteAgeProblemDetail(MainGameSiteAgeProblemSave p) => p == null ? "" : SiteAgeProblemDefFor(p.problemId).Detail;
        public string SiteAgeProblemFix(MainGameSiteAgeProblemSave p) => p == null ? "" : SiteAgeProblemDefFor(p.problemId).Fix;

        /// <summary>On-site resolution: only works while the player is at that site.</summary>
        public bool TryResolveSiteAgeProblem(int site, out string message)
        {
            message = "";
            var p = ActiveSiteAgeProblem(site);
            if (p == null) { message = "No active Age problem at this site."; return false; }
            if (site != ActiveCampIndex)
            {
                message = $"Go to {SiteDisplayName(site)} to resolve this on site.";
                return false;
            }
            p.resolved = true;
            p.resolvedYear = Year;
            message = $"[{SiteDisplayName(site)}] {SiteAgeProblemTitle(p.problemId)} resolved (Age {AgeRoman(p.age)}).";
            Note(message);
            return true;
        }

        // ── Save / Load (older saves: missing list = clean start; records are created on the next tick) ──

        internal void CaptureSiteAgeProblems(MainGameColonySnapshot s)
        {
            if (s == null) return;
            s.siteAgeProblems = new List<MainGameSiteAgeProblemSave>();
            foreach (var p in siteAgeProblems)
                s.siteAgeProblems.Add(new MainGameSiteAgeProblemSave
                {
                    siteIndex = p.siteIndex, age = p.age, problemId = p.problemId,
                    resolved = p.resolved, raisedYear = p.raisedYear, resolvedYear = p.resolvedYear
                });
        }

        internal void RestoreSiteAgeProblems(MainGameColonySnapshot s)
        {
            siteAgeProblems.Clear();
            if (s?.siteAgeProblems == null) return;
            foreach (var p in s.siteAgeProblems)
                if (p != null) siteAgeProblems.Add(p);
        }

        internal static void ShareSiteAgeProblemsAcrossCamps(MainGameColonySnapshot from, MainGameColonySnapshot to)
        {
            if (from == null || to == null) return;
            to.siteAgeProblems = new List<MainGameSiteAgeProblemSave>();
            if (from.siteAgeProblems != null)
                foreach (var p in from.siteAgeProblems)
                    if (p != null) to.siteAgeProblems.Add(p);
        }
    }
}
