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
        // HGW-399: timed camp trouble. pending = scheduled but not yet popped on the globe (spawnInDays counts down
        // with Geoscape time). Active (popped, unresolved) trouble counts remainingDays down to its contract deadline.
        public bool pending;
        public float spawnInDays;
        public float remainingDays;
        public float totalDays;
        /// <summary>False on older saves: an active problem without a saved deadline gets a fresh full deadline.</summary>
        public bool deadlineSet;
        public bool criticalWarned;
        /// <summary>Recurrence index at this site (0 = the Age's first problem).</summary>
        public int wave;
        // Camp trouble situation card. Older saves default to false, so an active trouble gets one card.
        public bool troubleCardDeferred;
        /// <summary>After deferring, the card returns when this many days are left. 0 = no further reminder.</summary>
        public float troubleCardReminderDays;
        /// <summary>HGW-409: the deadline passed and the emergency repair cost was paid.</summary>
        public bool missed;
    }

    /// <summary>HGW-399: a camp trouble clock event raised while Geoscape / skipped time advances.</summary>
    public struct MainGameSiteTroubleEvent
    {
        /// <summary>0 none, 1 trouble popped up, 2 crossed the critical threshold, 3 deadline expired (supplies spent on emergency repairs).</summary>
        public int Kind;
        public int Site;
        public int ProblemId;
        public int Age;
        public float DaysLeft;
        public int Count;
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
            if (g == 0 && a == 0 && Application.isPlaying && MainGameController.IsActive && MainGameController.Instance.Colony != null)
                return MainGameController.Instance.Colony.HomePowerTrouble();
            return SiteAgeProblemCatalog[g, a];
        }

        /// <summary>HGW-407 pass 4: the home camp's Age I trouble names a generator that camp actually has.</summary>
        SiteAgeProblemDef HomePowerTrouble()
        {
            bool Has(MainGameBuildingId id)
            {
                if (ActiveCampIndex == 0) return CountFinished(id) > 0;
                if (planetSectors == null || planetSectors.Count == 0) return false;
                var tiles = ParseCamp(planetSectors[0])?.colony?.tiles;
                if (tiles == null) return false;
                foreach (var t in tiles) if (t != null && t.building == (int)id) return true;
                return false;
            }
            if (Has(MainGameBuildingId.Solar)) return SiteAgeProblemCatalog[0, 0];
            if (Has(MainGameBuildingId.WindTurbine))
                return new SiteAgeProblemDef("Dust-Jammed Windmill", "Wind-blown dust has jammed the home camp's Windmill; power output is falling.", "Send the crew out to clear the Windmill's hub and blades.");
            if (Has(MainGameBuildingId.Kilopower) || Has(MainGameBuildingId.SmallReactor) || Has(MainGameBuildingId.ColonyReactor))
                return new SiteAgeProblemDef("Dust-Caked Reactor Radiator", "Wind-blown dust has caked the home camp's reactor radiator; power output is falling.", "Send the crew out to brush and clear the radiator fins.");
            return new SiteAgeProblemDef("Dust-Choked Power Feed", "Wind-blown dust has buried the home camp's power feed; power output is falling.", "Send the crew out to dig out and clear the power feed.");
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
            if (AgeEventsOn) { EnsureSiteTroubleSchedule(); return; }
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
                    // HGW-399: new Age problems are scheduled and pop up at a random Geoscape time with a deadline.
                    int wave = SiteTroubleWaveCount(i);
                    float delay = wave == 0 ? TroubleRand(i, a, 15f, 70f) : TroubleRand(i, a + 3, 20f, 90f);
                    siteAgeProblems.Add(new MainGameSiteAgeProblemSave
                    {
                        siteIndex = i,
                        age = a,
                        problemId = SiteAgeProblemGroup(i) * 5 + a,
                        resolved = false,
                        raisedYear = Year,
                        pending = true,
                        spawnInDays = delay,
                        wave = wave
                    });
                }
            }
            EnsureSiteTroubleSchedule();
        }

        /// <summary>Oldest unresolved Age problem at a founded site, or null.</summary>
        public MainGameSiteAgeProblemSave ActiveSiteAgeProblem(int site)
        {
            if (site < 0 || site >= PlanetSectors.Count || !PlanetSectors[site].Founded) return null;
            MainGameSiteAgeProblemSave best = null;
            for (int k = 0; k < siteAgeProblems.Count; k++)
            {
                var p = siteAgeProblems[k];
                if (p.siteIndex != site || p.resolved || p.pending) continue;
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
            ApplySiteAgeProblemResolution(p, out message);
            return true;
        }

        void ApplySiteAgeProblemResolution(MainGameSiteAgeProblemSave p, out string message)
        {
            p.resolved = true;
            p.resolvedYear = Year;
            p.remainingDays = 0f; // HGW-399: resolving clears the contract deadline timer.
            message = $"[{SiteDisplayName(p.siteIndex)}] {SiteAgeProblemTitle(p.problemId)} resolved (Age {AgeRoman(p.age)}).";
            Note(message);
            EndCampTroubleMission();
            EnsureSiteTroubleSchedule(); // HGW-399: schedule the next random trouble at this camp after a cooldown.
        }

        // ── Camp trouble situation card (approved by Brian 2026-12-28) ──
        public const float SiteTroubleFinalReminderDays = 3f;

        bool CampTroubleIsActive(MainGameSiteAgeProblemSave p) =>
            p != null && !p.resolved && !p.pending && p.remainingDays > 0f
            && PlanetSectors != null && p.siteIndex >= 0 && p.siteIndex < PlanetSectors.Count && PlanetSectors[p.siteIndex].Founded;

        bool CampTroubleCardDue(MainGameSiteAgeProblemSave p)
        {
            if (p != null && !p.resolved && !p.pending && !p.deadlineSet) ArmSiteTroubleDeadline(p);
            if (!CampTroubleIsActive(p)) return false;
            if (p.troubleCardDeferred && p.troubleCardReminderDays > 0f && p.remainingDays <= p.troubleCardReminderDays)
            {
                p.troubleCardDeferred = false;
                p.troubleCardReminderDays = 0f;
            }
            return !p.troubleCardDeferred;
        }

        public MainGameSiteAgeProblemSave MostUrgentDueCampTrouble()
        {
            if (!TerraformChapterActive || ContractCancelled) return null;
            MainGameSiteAgeProblemSave best = null;
            for (int i = 0; i < siteAgeProblems.Count; i++)
            {
                var p = siteAgeProblems[i];
                if (!CampTroubleCardDue(p)) continue;
                if (best == null || p.remainingDays < best.remainingDays) best = p;
            }
            return best;
        }

        public bool HasDueCampTroubleCard => MostUrgentDueCampTrouble() != null;

        public MainGameSiteAgeProblemSave CampTroubleForCard(MainGameDecisionWindowEntry e)
        {
            if (e == null || e.Kind != MainGameEventCardKind.CampTrouble) return null;
            for (int i = 0; i < siteAgeProblems.Count; i++)
            {
                var p = siteAgeProblems[i];
                if (p.siteIndex == e.siteIndex && p.age == e.troubleAge && p.wave == e.troubleWave && p.problemId == e.troubleProblemId
                    && !p.resolved && !p.pending)
                    return p;
            }
            return null;
        }

        public MainGameDecisionWindowEntry PrepareCampTroubleCard(bool preemptOther)
        {
            if (!TerraformChapterActive || ContractCancelled) return null;
            if (openDecisionWindow != null && openDecisionWindow.Kind == MainGameEventCardKind.CampTrouble)
            {
                if (IsConditionStillValid(openDecisionWindow)) return openDecisionWindow;
                openDecisionWindow = null;
            }
            var p = MostUrgentDueCampTrouble();
            if (p == null) return null;
            if (openDecisionWindow != null)
            {
                bool valid = IsConditionStillValid(openDecisionWindow);
                if (valid && !preemptOther) return null;
                if (valid) EnqueueEventWindow(openDecisionWindow);
                openDecisionWindow = null;
            }
            openDecisionWindow = new MainGameDecisionWindowEntry
            {
                kind = (int)MainGameEventCardKind.CampTrouble,
                siteIndex = p.siteIndex,
                siteName = SiteDisplayName(p.siteIndex),
                hasDeadline = false,
                deadlineHoursLeft = -1f,
                priority = -1,
                createdWeek = Week,
                troubleAge = p.age,
                troubleWave = p.wave,
                troubleProblemId = p.problemId
            };
            return openDecisionWindow;
        }

        public static float NextCampTroubleReminderDays(MainGameSiteAgeProblemSave p)
        {
            if (p == null) return 0f;
            if (AgeEventsOn) return 0f; // one stop when it opens; the pin and Objective Box carry the rest
            if (p.remainingDays > SiteTroubleCriticalDays) return SiteTroubleCriticalDays;
            return 0f; // HGW-409: one reminder is enough for a side mission
        }

        /// <summary>RESOLVE ON SITE has no resource cost. Returns what prevents resolving this trouble, or null.</summary>
        public string CampTroubleResolveBlocker(MainGameDecisionWindowEntry e)
        {
            if (ContractCancelled) return "The contract has already been cancelled.";
            var p = CampTroubleForCard(e);
            if (!CampTroubleIsActive(p)) return "This camp trouble is no longer active.";
            return null;
        }

        public bool ResolveCampTroubleCard(MainGameDecisionWindowEntry e, out string message)
        {
            message = CampTroubleResolveBlocker(e) ?? "";
            if (message.Length > 0) return false;
            var p = CampTroubleForCard(e);
            if (p.siteIndex == ActiveCampIndex && ActiveSiteAgeProblem(p.siteIndex) == p)
            {
                if (!TryResolveSiteAgeProblem(p.siteIndex, out message)) return false;
            }
            else
                ApplySiteAgeProblemResolution(p, out message);
            CloseCampTroubleCard(e);
            return true;
        }

        public void DeferCampTroubleCard(MainGameDecisionWindowEntry e)
        {
            var p = CampTroubleForCard(e);
            if (p != null)
            {
                p.troubleCardDeferred = true;
                p.troubleCardReminderDays = NextCampTroubleReminderDays(p);
            }
            CloseCampTroubleCard(e);
        }

        void CloseCampTroubleCard(MainGameDecisionWindowEntry e)
        {
            if (e != null && openDecisionWindow == e)
            {
                openDecisionWindow = null;
                NoteLoadPacingClosed();
            }
        }

        /// <summary>Days until the next camp trouble card becomes due, or MaxValue if none is scheduled.</summary>
        float DaysUntilNextCampTroubleCard()
        {
            float best = float.MaxValue;
            if (PlanetSectors == null) return best;
            for (int i = 0; i < siteAgeProblems.Count; i++)
            {
                var p = siteAgeProblems[i];
                if (p.resolved || p.siteIndex < 0 || p.siteIndex >= PlanetSectors.Count || !PlanetSectors[p.siteIndex].Founded) continue;
                float d;
                if (p.pending) d = Mathf.Max(Mathf.Max(0f, p.spawnInDays), CampTroubleHoldDays());
                else if (!p.troubleCardDeferred) d = 0f;
                else if (p.troubleCardReminderDays > 0f) d = Mathf.Max(0f, p.remainingDays - p.troubleCardReminderDays);
                else continue;
                if (d < best) best = d;
            }
            return best;
        }

        public MainGameGeoscapeEvent CampTroublePauseEvent()
        {
            var p = MostUrgentDueCampTrouble();
            if (p == null) return default;
            return new MainGameGeoscapeEvent
            {
                Kind = MainGameGeoscapeEventKind.SiteAgeProblem,
                Header = "CAMP TROUBLE",
                Title = $"{SiteDisplayName(p.siteIndex)}: {SiteAgeProblemTitle(p.problemId)}",
                Detail = $"{MainGameAgeEventData.Span(p.remainingDays)} left. If it is not fixed by then, {SiteTroubleMissCostText(p.age)}." + CampTroubleHelpsSuffix(),
                SectorIndex = p.siteIndex,
                ActionLabel = $"Drop into {SiteDisplayName(p.siteIndex)}"
            };
        }

        // HGW-409: Camp Trouble is a non-fatal side mission in every Age. Missing it costs Materials for emergency repairs.
        public static int SiteTroubleMissCost(int age) => 15 + 5 * Mathf.Clamp(age, 0, 4);
        public static string SiteTroubleMissCostText(int age) => $"emergency repairs cost {SiteTroubleMissCost(age)} Materials";
        string CampTroubleHelpsSuffix()
        {
            string h = SideMissionHelpsLine("camp_trouble");
            return h.Length > 0 ? " " + h + "." : "";
        }

        float CampTroubleHoldDays()
        {
            if (CampTroubleMayOpen()) return 0f;
            if (CriticalYearsLeft <= SideMissionCutoff) return 365f;
            var ct = FindSideMission("camp_trouble");
            float wait = sideMissionQuietDays;
            if (ct != null) wait = Mathf.Max(wait, ct.daysLeft);
            if (ActiveSideMissionCount >= MainGameMissionData.MaxActiveSideMissions)
            {
                float soonest = float.MaxValue;
                foreach (var s in sideMissions) if (!s.queued) soonest = Mathf.Min(soonest, s.daysLeft);
                if (soonest < float.MaxValue) wait = Mathf.Max(wait, soonest);
            }
            return Mathf.Max(1f, wait);
        }

        void MissSiteTrouble(MainGameSiteAgeProblemSave p)
        {
            int cost = Mathf.Min(SiteTroubleMissCost(p.age), Mathf.Max(0, GetStock(MainGameResourceId.Minerals)));
            if (cost > 0) TrySpendStock(MainGameResourceId.Minerals, cost);
            string paid = $"{cost} Materials";
            if (cost <= 0)
            {
                int food = Mathf.Min(Mathf.Max(0, AvailableRations) / 10, 40);
                Rations -= food;
                paid = $"{food} meals";
            }
            p.resolved = true;
            p.missed = true;
            p.resolvedYear = Year;
            p.remainingDays = 0f;
            LastSiteTroubleMiss = $"[{SiteDisplayName(p.siteIndex)}] {SiteAgeProblemTitle(p.problemId)} was left too long. Emergency repairs cost {paid}.";
            Note(LastSiteTroubleMiss);
            EndCampTroubleMission();
        }
        public string LastSiteTroubleMiss { get; private set; } = "";

        // ── HGW-399: random multi-camp trouble with contract-cancellation deadlines ──
        // Brian 2026-12-28: "trouble markers pop up at every camp at random times on the map so you can see everything
        // at once and give it a time limit to take care of it before the contract is cancelled."
        // Deadlines are fair real-day windows (no scope compression): 90 Mars days in Age I down to 50 in Age V.
        public const float SiteTroubleCriticalDays = 14f;

        public static float SiteTroubleDeadlineDays(int age) => Mathf.Clamp(age, 0, 4) switch
        {
            0 => 90f,
            1 => 80f,
            2 => 70f,
            3 => 60f,
            _ => 50f
        };

        MainGameSiteTroubleEvent siteTroubleEvent;
        int siteTroubleScheduleSerial;
        /// <summary>Last camp trouble clock event (popup / critical / expired) raised by the latest time advance.</summary>
        public MainGameSiteTroubleEvent LastSiteTroubleEvent => siteTroubleEvent;
        public void ClearSiteTroubleEvent() => siteTroubleEvent = default;

        static float TroubleRand(int site, int salt, float min, float max)
        {
            // Stable per (site, salt) spread plus runtime jitter so camps pop at different, unpredictable times.
            float h = Mathf.Abs(Mathf.Sin((site + 1) * 12.9898f + (salt + 1) * 78.233f) * 43758.5453f) % 1f;
            float j = UnityEngine.Random.value;
            return Mathf.Lerp(min, max, Mathf.Clamp01(0.55f * h + 0.45f * j));
        }

        bool SiteHasPendingTrouble(int site)
        {
            for (int k = 0; k < siteAgeProblems.Count; k++)
                if (siteAgeProblems[k].siteIndex == site && siteAgeProblems[k].pending && !siteAgeProblems[k].resolved) return true;
            return false;
        }

        int SiteTroubleWaveCount(int site)
        {
            int n = 0;
            for (int k = 0; k < siteAgeProblems.Count; k++)
                if (siteAgeProblems[k].siteIndex == site) n++;
            return n;
        }

        void ArmSiteTroubleDeadline(MainGameSiteAgeProblemSave p)
        {
            p.totalDays = AgeEventExpiryDays(SiteTroubleDeadlineDays(p.age));
            p.remainingDays = p.totalDays;
            p.deadlineSet = true;
            p.criticalWarned = false;
        }

        void ScheduleSiteTrouble(int site, int age, float delayDays)
        {
            int wave = SiteTroubleWaveCount(site);
            int group = SiteAgeProblemGroup(site);
            // Recurrences rotate through the site's biome catalog so the same camp doesn't always repeat one fault.
            int problemId = group * 5 + ((Mathf.Clamp(age, 0, 4) + wave) % 5);
            siteAgeProblems.Add(new MainGameSiteAgeProblemSave
            {
                siteIndex = site,
                age = age,
                problemId = problemId,
                resolved = false,
                raisedYear = Year,
                pending = true,
                spawnInDays = Mathf.Max(1f, delayDays),
                wave = wave
            });
            siteTroubleScheduleSerial++;
        }

        /// <summary>
        /// HGW-399: every founded camp keeps a scheduled (pending) trouble whenever it has no active one, so trouble
        /// pops up at random Geoscape times at every camp, and recurs after a cooldown once resolved.
        /// Older saves' already-active problems stay active and get a fresh full deadline.
        /// </summary>
        public void EnsureSiteTroubleSchedule()
        {
            if (!TerraformChapterActive || ContractCancelled || PlanetSectors == null) return;
            int era = Mathf.Clamp((int)CurrentEra, 0, 4);
            for (int k = 0; k < siteAgeProblems.Count; k++)
            {
                var p = siteAgeProblems[k];
                if (p.resolved || p.pending) continue;
                if (!p.deadlineSet || p.totalDays <= 0f) ArmSiteTroubleDeadline(p);
            }
            if (AgeEventsOn) return;
            for (int i = 0; i < PlanetSectors.Count && i < MainGamePlanetData.Sectors.Length; i++)
            {
                if (!PlanetSectors[i].Founded) continue;
                if (ActiveSiteAgeProblem(i) != null || SiteHasPendingTrouble(i)) continue;
                int wave = SiteTroubleWaveCount(i);
                // First trouble at a camp: random within the next ~15-70 Mars days. After a fix: cooldown + random gap.
                float delay = wave == 0
                    ? TroubleRand(i, era, 15f, 70f)
                    : (120f + TroubleRand(i, wave * 7 + era, 30f, 150f)) * (era == 0 ? 1f : 3f * (1 << (era - 1))); // HGW-409: fewer repeats in long later Ages
                ScheduleSiteTrouble(i, era, delay);
            }
        }

        void PopSiteTrouble(MainGameSiteAgeProblemSave p)
        {
            p.pending = false;
            p.spawnInDays = 0f;
            p.raisedYear = Year;
            p.troubleCardDeferred = false;
            p.troubleCardReminderDays = 0f;
            ArmSiteTroubleDeadline(p);
            BeginCampTroubleMission(p);
            Note($"[{SiteDisplayName(p.siteIndex)}] Camp trouble: {SiteAgeProblemTitle(p.problemId)}. Fix it within {MainGameAgeEventData.Span(p.totalDays)} or {SiteTroubleMissCostText(p.age)}.");
        }

        void RaiseSiteTroubleEvent(int kind, MainGameSiteAgeProblemSave p)
        {
            if (kind < siteTroubleEvent.Kind) { siteTroubleEvent.Count++; return; }
            int count = siteTroubleEvent.Kind == kind ? siteTroubleEvent.Count + 1 : 1;
            siteTroubleEvent = new MainGameSiteTroubleEvent
            {
                Kind = kind, Site = p.siteIndex, ProblemId = p.problemId, Age = p.age,
                DaysLeft = Mathf.Max(0f, p.remainingDays), Count = count
            };
        }

        /// <summary>
        /// Advance camp trouble clocks by real days (Geoscape scanning or a Time Skip). Pops scheduled trouble,
        /// counts active deadlines down, flags the critical threshold once, and cancels the contract if any
        /// camp's deadline expires unresolved. Processed in small slices so ordering stays correct on long steps.
        /// </summary>
        public void AdvanceSiteTroubleDays(float days)
        {
            if (days <= 0f || !TerraformChapterActive || ContractCancelled) return;
            if (AgeEventsOn) { if (!HasDueCampTroubleCard) AdvanceAgeEvents(days); return; }
            EnsureSiteAgeProblems();
            EnsureSiteTroubleSchedule();
            float left = days;
            int guard = 0;
            while (left > 1e-4f && !ContractCancelled && guard++ < 200000)
            {
                // Never run a trouble countdown while its situation card is waiting for the player.
                if (HasDueCampTroubleCard) break;
                float step = Mathf.Min(1f, left);
                left -= step;
                for (int k = 0; k < siteAgeProblems.Count; k++)
                {
                    var p = siteAgeProblems[k];
                    if (p.resolved) continue;
                    if (p.siteIndex < 0 || p.siteIndex >= PlanetSectors.Count || !PlanetSectors[p.siteIndex].Founded) continue;
                    if (p.pending)
                    {
                        p.spawnInDays -= step;
                        if (p.spawnInDays <= 0f)
                        {
                            if (!CampTroubleMayOpen()) { p.spawnInDays = 0f; continue; }
                            PopSiteTrouble(p);
                            RaiseSiteTroubleEvent(1, p);
                        }
                        continue;
                    }
                    if (!p.deadlineSet) ArmSiteTroubleDeadline(p);
                    float before = p.remainingDays;
                    p.remainingDays = Mathf.Max(0f, p.remainingDays - step);
                    if (p.remainingDays <= 0f)
                    {
                        RaiseSiteTroubleEvent(3, p);
                        MissSiteTrouble(p);
                        continue;
                    }
                    bool critical = !p.criticalWarned && before > SiteTroubleCriticalDays && p.remainingDays <= SiteTroubleCriticalDays;
                    if (critical) p.criticalWarned = true;
                    bool reminder = p.troubleCardDeferred && p.troubleCardReminderDays > 0f && p.remainingDays <= p.troubleCardReminderDays;
                    if (reminder)
                    {
                        p.troubleCardDeferred = false;
                        p.troubleCardReminderDays = 0f;
                    }
                    if (critical || reminder) RaiseSiteTroubleEvent(2, p);
                }
            }
        }

        /// <summary>Whole days left before this active trouble cancels the contract.</summary>
        public int SiteTroubleDaysLeft(MainGameSiteAgeProblemSave p) => p == null ? 0 : Mathf.Max(0, Mathf.CeilToInt(p.remainingDays));

        public bool SiteTroubleIsCritical(MainGameSiteAgeProblemSave p) => p != null && !p.pending && !p.resolved && p.remainingDays < (AgeEventsOn ? Math.Max(15f, p.totalDays * 0.15f) : 15f);

        /// <summary>Debug/verification: pop a scheduled trouble at a site right now (or schedule and pop one).</summary>
        public bool DebugPopSiteTrouble(int site)
        {
            if (site < 0 || site >= PlanetSectors.Count || !PlanetSectors[site].Founded) return false;
            if (ActiveSiteAgeProblem(site) != null) return true;
            if (AgeEventsOn)
            {
                int era = Mathf.Clamp((int)CurrentEra, 0, 4);
                var dbg = new MainGameSiteAgeProblemSave { siteIndex = site, age = era, problemId = SiteAgeProblemGroup(site) * 5 + era, wave = SiteTroubleWaveCount(site), pending = true };
                siteAgeProblems.Add(dbg);
                PopSiteTrouble(dbg);
                return true;
            }
            EnsureSiteTroubleSchedule();
            for (int k = 0; k < siteAgeProblems.Count; k++)
            {
                var p = siteAgeProblems[k];
                if (p.siteIndex == site && p.pending && !p.resolved) { PopSiteTrouble(p); return true; }
            }
            return false;
        }

        /// <summary>Debug/verification: set an active trouble's remaining days.</summary>
        public bool DebugSetSiteTroubleDaysLeft(int site, float days)
        {
            var p = ActiveSiteAgeProblem(site);
            if (p == null) return false;
            if (!p.deadlineSet) ArmSiteTroubleDeadline(p);
            p.remainingDays = Mathf.Clamp(days, 0f, p.totalDays);
            p.criticalWarned = p.remainingDays <= SiteTroubleCriticalDays;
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
                    resolved = p.resolved, raisedYear = p.raisedYear, resolvedYear = p.resolvedYear,
                    pending = p.pending, spawnInDays = p.spawnInDays, remainingDays = p.remainingDays,
                    totalDays = p.totalDays, deadlineSet = p.deadlineSet, criticalWarned = p.criticalWarned, wave = p.wave,
                troubleCardDeferred = p.troubleCardDeferred, troubleCardReminderDays = p.troubleCardReminderDays, missed = p.missed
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
