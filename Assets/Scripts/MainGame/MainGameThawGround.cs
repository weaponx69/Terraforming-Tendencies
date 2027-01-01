using System;
using System.Collections.Generic;
using System.Text;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK t606u line 1153 (approved 2026-12-13): thaw consequences — soft ground after the thaw goal, piled foundations as the
    /// fix, and the Hellas flood shown in the camp view. STARTING VALUES (2026-12-15), awaiting Brian's review. Tune them here;
    /// nothing else hard-codes them.
    /// </summary>
    public static class MainGameThawData
    {
        /// <summary>Chance each end-of-week check that thawed ground shifts one unpiled building in the camp in view (it breaks; crews repair it).</summary>
        public const float WearChancePerWeek = 0.10f;

        /// <summary>Drills (Ice Aquifer) sit on the softest ground: they are picked this many times as often as other buildings.</summary>
        public const int DrillWearWeight = 2;

        /// <summary>Materials to pile one building's foundation (done at once from the building's menu; safe from then on).</summary>
        public const int PileMaterials = 6;

        /// <summary>The on-screen reason, used in the HAZARDS list and the building menu.</summary>
        public const string Reason = "Ground thawed: foundation shifting";
    }

    public sealed partial class MainGameColony
    {
        /// <summary>The thaw goal (0°C with standing water) has been reached: camp ground is soft from now on.</summary>
        public bool GroundThawed => TerraformChapterActive && TerraformMilestone > MainGameWorksData.GoalIndex("thaw");

        /// <summary>The camp in view is under flood water (Hellas, no levee, flood weeks left).</summary>
        public bool CampFlooded => TerraformChapterActive && planetSectors.Count > 0
            && ActiveCampIndex >= 0 && ActiveCampIndex < planetSectors.Count && planetSectors[ActiveCampIndex].FloodShifts > 0;

        /// <summary>Weeks the camp in view stays flooded (0 = dry).</summary>
        public int CampFloodWeeks => CampFlooded ? planetSectors[ActiveCampIndex].FloodShifts : 0;

        /// <summary>Construction, fits and repairs stop: a radiation storm keeps crews indoors, or the camp is under water.</summary>
        public bool OutdoorWorkPaused => HazardPauseShifts > 0 || CampFlooded;

        /// <summary>Drills and pads are flagged unsafe on thawed ground until piled.</summary>
        public static bool IsDrillOrPad(MainGameBuildingId id) => id == MainGameBuildingId.Aquifer || id == MainGameBuildingId.CommandPost;

        /// <summary>A finished building that thawed ground can shift (the Command Post is flagged but never breaks).</summary>
        bool ThawAtRisk(MainGameTile t) => GroundThawed && SoftGroundCandidate(t);

        /// <summary>An unpiled building on camp ground (what thaw can shift, and what a Ground Survey flags before the thaw).</summary>
        static bool SoftGroundCandidate(MainGameTile t) => !t.Piled && t.Building != MainGameBuildingId.None
            && t.Building != MainGameBuildingId.PowerCable;

        /// <summary>t607u: Ground Survey researched and the ground not thawed yet: the survey warns which buildings will shift.</summary>
        public bool GroundSurveyWarns => !GroundThawed && Research != null && Research.IsUnlocked(MainGameResearchId.GroundSurvey);

        /// <summary>t607u: Piled Foundations lets the player pile before the thaw. After the thaw piling needs no research (as before).</summary>
        bool CanPileBeforeThaw => Research != null && Research.IsUnlocked(MainGameResearchId.PiledFoundations);

        public bool CanPileFoundation(int tile, out string why)
        {
            why = "";
            if (tile < 0 || tile >= Board.Tiles.Count) { why = "No building here."; return false; }
            var t = Board.At(tile);
            if (!GroundThawed && !CanPileBeforeThaw) { why = "research Piled Foundations to pile before the thaw."; return false; }
            if (t.Building == MainGameBuildingId.None || t.Building == MainGameBuildingId.PowerCable) { why = "No building here."; return false; }
            if (t.Piled) { why = "Foundation already piled."; return false; }
            if (t.PileOrdered || FindActiveCivilJobForTile(tile, QrfCivilJobKind.PiledFoundation) != null) { why = "Piled foundation already underway."; return false; }
            if (GetStock(MainGameResourceId.Minerals) < MainGameThawData.PileMaterials)
            { why = $"Needs {MainGameThawData.PileMaterials} Materials."; return false; }
            return true;
        }

        public bool TryPileFoundation(int tile, out string message)
        {
            if (!CanPileFoundation(tile, out message)) return false;
            var t = Board.At(tile);
            if (!TryOrderPiledFoundationCivil(tile, out message)) return false;
            message = $"Ordered piled foundation under {MainGameData.Get(t.Building).DisplayName} (-{MainGameThawData.PileMaterials} Materials, real installation time).";
            return true;
        }

        /// <summary>Building menu line for a tile on thawed ground ("" before the thaw).</summary>
        public string ThawMenuInfo(int tile)
        {
            if (tile < 0 || tile >= Board.Tiles.Count) return "";
            var t = Board.At(tile);
            if (t.Building == MainGameBuildingId.None || t.Building == MainGameBuildingId.PowerCable) return "";
            if (!GroundThawed)
            {
                // t607u Ground Survey: before the thaw, say which ground will soften (nothing shows without the survey).
                if (t.Piled) return "Piled foundation: it will stay put when the ground thaws.";
                if (!GroundSurveyWarns) return "";
                return (IsDrillOrPad(t.Building)
                        ? "Ground survey: this drill/pad goes UNSAFE when the permafrost thaws."
                        : "Ground survey: the permafrost here softens after the thaw.")
                    + (CanPileBeforeThaw ? " Pile it now to keep it safe." : " Research Piled Foundations to pile it early.");
            }
            if (t.Piled) return "Piled foundation: safe on thawed ground.";
            if (t.Broken && t.BrokenBy == (int)MainGameHazard.GroundThaw)
                return MainGameThawData.Reason + ". Needs repair; pile it so it stays put.";
            return IsDrillOrPad(t.Building)
                ? "UNSAFE on thawed ground. " + MainGameThawData.Reason + " risk."
                : MainGameThawData.Reason + " risk. Pile it to make it safe.";
        }

        int UnpiledCount(out int unsafeCount)
        {
            int n = 0;
            unsafeCount = 0;
            foreach (var t in Board.Tiles)
            {
                if (!ThawAtRisk(t)) continue;
                n++;
                if (IsDrillOrPad(t.Building)) unsafeCount++;
            }
            return n;
        }

        /// <summary>Lines for the HAZARDS block: thawed ground and the flood.</summary>
        void AppendGroundLines(StringBuilder sb)
        {
            if (CampFlooded)
                sb.AppendLine($"Camp FLOODED: buildings offline and work stopped for {(CampFloodWeeks) * 7} more days. Build the Lowland levee (Planet Map).");
            if (!GroundThawed)
            {
                if (!GroundSurveyWarns) return;
                int s = SurveyCount(out int sBad);
                if (s == 0) return;
                sb.AppendLine($"Ground survey: {s} building{(s == 1 ? "" : "s")} on permafrost that softens after the thaw"
                    + (sBad > 0 ? $", {sBad} drill/pad will go UNSAFE" : "")
                    + (CanPileBeforeThaw ? ". Pile foundations from a building's menu." : ". Research Piled Foundations to pile early."));
                return;
            }
            int n = UnpiledCount(out int bad);
            if (n == 0) return;
            sb.AppendLine($"{MainGameThawData.Reason}: {n} building{(n == 1 ? "" : "s")} not piled"
                + (bad > 0 ? $", {bad} drill/pad UNSAFE" : "") + (AgeEventsOn ? $" (strain {Math.Round(ThawStrain * 100)}%)" : "") + ". Pile foundations from a building's menu.");
        }

        bool HasGroundLines() => CampFlooded || (GroundThawed && UnpiledCount(out _) > 0) || (GroundSurveyWarns && SurveyCount(out _) > 0);

        /// <summary>t607u: unpiled buildings a Ground Survey flags before the thaw.</summary>
        int SurveyCount(out int unsafeCount)
        {
            int n = 0;
            unsafeCount = 0;
            foreach (var t in Board.Tiles)
            {
                if (!SoftGroundCandidate(t)) continue;
                n++;
                if (IsDrillOrPad(t.Building)) unsafeCount++;
            }
            return n;
        }

        /// <summary>End of each terraform-chapter week, camp in view: flood state, then soft-ground wear.</summary>
        void TickCampGround(List<string> log)
        {
            ApplyCampFlood(log);
            if (!GroundThawed || CampFlooded) return;
            if (AgeEventsOn) return; // HGW-409 stage 9: thaw wear builds up quietly on Globe time
            if (HazardRoll() >= MainGameThawData.WearChancePerWeek) return;
            var pool = new List<MainGameTile>();
            foreach (var t in Board.Tiles)
            {
                if (!ThawAtRisk(t) || t.Broken || t.Building == MainGameBuildingId.CommandPost) continue;
                pool.Add(t);
                if (t.Building == MainGameBuildingId.Aquifer)
                    for (int k = 1; k < MainGameThawData.DrillWearWeight; k++) pool.Add(t);
            }
            if (pool.Count == 0) return;
            int pick = Math.Clamp((int)Math.Floor(HazardRoll() * pool.Count), 0, pool.Count - 1);
            var hit = pool[pick];
            BreakTile(hit, MainGameHazard.GroundThaw);
            Count(MainGameHazard.GroundThaw);
            log?.Add($"{MainGameThawData.Reason}: the {MainGameData.Get(hit.Building).DisplayName} needs repairs. Pile its foundation to stop it happening again.");
        }

        /// <summary>
        /// The Hellas flood in the camp view: while flood weeks are left every building except the Command Post is offline
        /// (under water, nothing to repair), and they come back when it drains. Idempotent; also runs after a camp loads.
        /// </summary>
        void ApplyCampFlood(List<string> log)
        {
            bool flooded = CampFlooded;
            int back = 0;
            foreach (var t in Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || t.Building == MainGameBuildingId.CommandPost
                    || t.Building == MainGameBuildingId.PowerCable) continue;
                if (flooded)
                {
                    if (t.Broken) continue; // already offline for its own reason; repairs wait for the water
                    t.Broken = true;
                    t.BrokenBy = (int)MainGameHazard.Flood;
                    t.RepairLeft = 0;
                }
                else if (t.Broken && t.BrokenBy == (int)MainGameHazard.Flood)
                {
                    t.Broken = false;
                    t.BrokenBy = 0;
                    t.RepairLeft = 0;
                    back++;
                }
            }
            if (back > 0) log?.Add($"The flood water drained. {back} building{(back == 1 ? " is" : "s are")} back online.");
        }

        internal void ApplyCampFloodAfterLoad() => ApplyCampFlood(null);

        public void DebugSetActiveCampFlood(int weeks)
        {
            if (planetSectors.Count == 0) return;
            planetSectors[ActiveCampIndex].FloodShifts = Math.Max(0, weeks);
            ApplyCampFlood(null);
        }
    }
}
