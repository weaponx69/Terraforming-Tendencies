using System;
using System.Text;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Player-facing contract guide: what to do now, how to win the step, and what meters can fail the run.
    /// </summary>
    public static class MainGameGuidance
    {
        public static void AppendGuideBlock(StringBuilder sb, MainGameColony colony)
        {
            if (colony == null || sb == null) return;
            if (colony.ContractCancelled) return;
            if (colony.MainGameStep >= MainGameData.MainGameSteps)
            {
                if (!colony.TerraformChapterActive) return;
                sb.AppendLine("GUIDE");
                sb.Append("To finish this step: ").AppendLine(colony.TerraformObjectiveText());
                sb.AppendLine(colony.TerraformMetersLine());
                sb.AppendLine("Loop: keep the Atmosphere Processor and Windmills running, and let time pass (Space or 1x).");
                sb.AppendLine();
                return;
            }

            sb.AppendLine("GUIDE");
            sb.Append("To finish this step: ").AppendLine(StepWinLine(colony));
            string watch = WatchLine(colony);
            if (!string.IsNullOrEmpty(watch))
                sb.AppendLine(watch);
            sb.AppendLine("Loop: play a card → place on ground → let time run (Space or 1x) so builds & life-support tick.");
            sb.AppendLine();
        }

        public static string ActionHint(MainGameColony colony, out MainGameBuildingId suggest, out bool wantDrone)
        {
            suggest = MainGameBuildingId.None;
            wantDrone = false;
            if (colony == null) return "Play a card from the hand, click the ground, then let time run (Space or 1x).";

            string objective = colony.ObjectiveText(out suggest, out wantDrone);
            if (wantDrone)
            {
                return "DO THIS: Play Survey Team → paint toward yellow ? → green [OK]. "
                    + "Stuck? Orbital Scan (camp energy) pings the nearest target.";
            }

            if (colony.MainGameStep == 5 && !colony.PowerBesideOxygen())
            {
                string storm = colony.ObjectiveText(out suggest, out wantDrone);
                if (storm.StartsWith("Need ", StringComparison.Ordinal)
                    || storm.StartsWith("No open tile", StringComparison.Ordinal)
                    || storm.StartsWith("Second drill", StringComparison.Ordinal))
                    return "DO THIS: " + storm;
                return "DO THIS: Windmill or Solar within 2 tiles of Atmosphere Processor (wind works in storm).";
            }

            if (colony.MainGameStep == 4
                && colony.IsSecondAquiferUnderConstruction()
                && colony.TryGetSecondAquiferBuildWeeks(out int aquiferDone, out int aquiferTotal))
            {
                float frac = MainGameTimeLapse.Instance != null ? MainGameTimeLapse.Instance.WeekProgress01 : 0f;
                string left = MainGameColonyTime.FormatSiteProgress(aquiferDone, aquiferTotal, frac);
                return $"DO THIS: Second aquifer {left} — run 2x/4x so colony days tick (pause freezes progress).";
            }

            return colony.MainGameStep switch
            {
                0 => objective,
                1 => "DO THIS: Play Water Ice Aquifer → place within 3 tiles of ice → let time run until built.",
                2 => colony.AsksForMaterialsMine()
                    ? (colony.HasSurveyedMineralsDeposit()
                        ? "DO THIS: Play Deep-Core Mining Laser → place on the surveyed Minerals pad → let time run. It adds 8 materials a shift."
                        : "DO THIS: Survey Team toward the Minerals yellow ? — then place a Deep-Core Mining Laser on that pad.")
                    : "DO THIS: Place Atmosphere Processor → let time run. Camp power runs it until you add Solar later.",
                3 => "DO THIS: Play Modular Habitat Dome and place until beds reach 20 (HUD beds line). Second ice stays hidden until those beds are ready.",
                4 => objective.Contains("Survey", StringComparison.OrdinalIgnoreCase)
                    ? "DO THIS: Survey Team toward new ice, then Aquifer beside that deposit."
                    : "DO THIS: Second Ice Aquifer within 3 tiles of the new ice — then run time while it builds.",
                5 => "DO THIS: Keep time running — the processor makes AIR each shift; keep Faith & Satisfaction up through the storm.",
                _ => objective
            };
        }

        public static string StepWinLine(MainGameColony colony)
        {
            if (colony == null) return "";
            return colony.MainGameStep switch
            {
                0 => "Reveal ice on the map (Survey paint + OK).",
                1 => "Finish an Ice Aquifer that can reach ice.",
                2 => colony.AsksForMaterialsMine()
                    ? "Deep-Core Mining Laser finished on a surveyed Minerals pad."
                    : "Atmosphere Processor finished and powered.",
                3 => "20 beds (two Habitat Domes) ready before the shuttle — second ice stays hidden until then.",
                4 => colony.SecondIceDrill()
                    ? "Windmill or Solar beside the Atmosphere Processor, then let time run (need materials saved during the run)."
                    : "Second aquifer finished on new ice.",
                5 => "Storm: keep AIR > 0 for 2 shifts; stockpile helps Faith recover (+6 steady shifts).",
                _ => "Hold the corporation contract."
            };
        }

        public static string WatchLine(MainGameColony colony)
        {
            if (colony == null || colony.ContractCancelled) return "";

            var sb = new StringBuilder();
            int need = colony.O2Need();
            int reserve = MainGameData.AirReserveFaithExtensionThreshold(need);
            double runway = colony.O2Runway();

            if (colony.Faith < 35)
                sb.Append("Faith low — steady life-support shifts restore it; at 0, ")
                    .Append(reserve).Append("+ AIR may extend the contract. ");
            else if (colony.Faith < 55)
                sb.Append("Faith falling on quiet shifts — run the processor and avoid deadline penalties. ");

            if (colony.Satisfaction < MainGameData.WorkThreshold)
                sb.Append("Crew STOPPED — Satisfaction under ").Append(MainGameData.WorkThreshold)
                    .Append(" (builds & air production pause). ");
            else if (colony.Satisfaction < MainGameData.WorkThreshold + 15)
                sb.Append("Keep Satisfaction above ").Append(MainGameData.WorkThreshold)
                    .Append(" so the crew keeps working. ");

            if (colony.MainGameStep >= 4 && runway < 2.0 && runway < 1000)
                sb.Append($"AIR runway under 2 shifts ({runway:0.0} shifts) — power processor & ice. ");

            if (colony.IsSecondAquiferUnderConstruction()
                && colony.TryGetSecondAquiferBuildWeeks(out int aqDone, out int aqTotal))
            {
                float frac = MainGameTimeLapse.Instance != null ? MainGameTimeLapse.Instance.WeekProgress01 : 0f;
                sb.Append("Second aquifer ")
                    .Append(MainGameColonyTime.FormatSiteProgress(aqDone, aqTotal, frac))
                    .Append(" — clock runs colony days (2x/4x). ");
                if (colony.Research != null
                    && !colony.Research.IsUnlocked(MainGameResearchId.FasterBuild)
                    && colony.Research.Active != MainGameResearchId.FasterBuild)
                    sb.Append("Research Faster Build (−1 shift) if you have a research slot. ");
            }
            else if (colony.MainGameStep == 4 && !colony.SecondIceDrill() && colony.Faith < 50)
                sb.Append("Faith falling — finish the second aquifer before the auditor pulls out. ");

            if (colony.DustStormActive)
                sb.Append("STORM: Solar off — Windmill must power the processor. ");

            if (colony.StormLandWeek >= 0 && !colony.DustStormActive
                && colony.StormLandWeek - colony.Week <= MainGameData.DeadlinePressureWeeks
                && !colony.PowerBesideOxygen())
                sb.Append("Storm soon — place Wind/Solar beside processor or Faith drops. ");

            return sb.Length > 0 ? "WATCH: " + sb.ToString().Trim() : "";
        }

        public static string OpeningSpeech(MainGameColony colony)
        {
            string next = colony?.ObjectiveText(out _, out _) ?? "find ice.";
            return
                "The lander is down. I'm Mara Voss, colony foreman. The corporation scores this contract on "
                + "Faith (trust), colonist Satisfaction (work stops below " + MainGameData.WorkThreshold + "), "
                + "and AIR stored each shift — not just whether you survive one crisis.\n\n"
                + "Play cards to place buildings, then let time run (Space or 1x) so construction and life-support advance. "
                + "Yellow hints under the hand tell you the one job that matters.\n\n"
                + "First objective: " + next;
        }

        public static string FaithRecoveryHint(MainGameColony colony)
        {
            if (colony == null) return "";
            int reserve = MainGameData.AirReserveFaithExtensionThreshold(colony.O2Need());
            return "Steady shifts (+AIR, crew working) raise Faith again. With "
                + reserve + "+ AIR in reserve, the auditor may extend the contract instead of pulling it.";
        }

        public static string StepAdvancedNarration(int newStep)
        {
            return newStep switch
            {
                1 => "Ice found. The corporation unlocked Ice Aquifer cards.",
                2 => "First drill online. Build and power the Atmosphere Processor, then a Deep-Core Mining Laser.",
                3 => "Deep-Core is online. Place Habitat Domes until you have 20 beds for the shuttle crew. Second ice stays hidden until those beds are ready.",
                4 => "Shuttle window handled. Survey and drill the second ice field.",
                5 => "Second drill done. Storm incoming: storm power, stock AIR, protect Faith.",
                6 => "Storm survived. Contract complete.",
                _ => "Objective updated."
            };
        }

        /// <summary>
        /// After a Survey Team finishes: if second ice is still held, say what to build first
        /// instead of a silent "keep exploring" or a false "ice found".
        /// </summary>
        public static string SurveyCompleteHint(MainGameColony colony, bool wantMoreSurvey)
        {
            if (TrySecondIceHoldMessage(colony, finishedSearch: true, out string hold))
                return hold;
            if (!wantMoreSurvey)
                return "Search complete — ice found! Play Water Ice Aquifer and place it within 3 tiles of the ice.";
            return "Search complete — play another Survey Team card to keep exploring.";
        }

        /// <summary>
        /// Shown when a Survey Team is played or starts walking while second ice is still held.
        /// Null when the hold does not apply (opening ice hunt, or step 4+).
        /// </summary>
        public static string SurveyTeamHoldWarning(MainGameColony colony)
        {
            if (!TrySecondIceHoldMessage(colony, finishedSearch: false, out string hold))
                return null;
            return hold;
        }

        public static bool TrySecondIceHoldMessage(MainGameColony colony, bool finishedSearch, out string message)
        {
            message = null;
            if (colony == null || colony.MainGameStep >= 4) return false;
            if (!colony.HasSurveyedIce()) return false;
            if (colony.MainGameStep <= 1) return false;

            int beds = colony.TotalBeds();
            bool needMine = colony.MainGameStep == 2 && !colony.HasFinishedMaterialsMine();
            if (finishedSearch)
            {
                if (needMine)
                {
                    message = "Search complete — second ice stays locked until you finish a Deep-Core Mining Laser, then Habitat Domes (20 beds). If you're still looking for Minerals, survey another yellow ?.";
                    return true;
                }
                message = "Search complete — second ice stays locked until you build Habitat Domes (need 20 beds, have "
                    + beds + "). Play Modular Habitat Dome from the hand — more surveys will not uncover it yet.";
                return true;
            }

            if (needMine)
            {
                message = "This survey can still find Minerals, but second ice stays hidden until a Deep-Core Mining Laser and Habitat Domes (20 beds) are finished.";
                return true;
            }
            message = "Second ice stays hidden until Habitat Domes give you 20 beds. This survey will not uncover it yet.";
            return true;
        }

        static bool HasSolarBesideOxygen(MainGameColony colony)
        {
            foreach (var t in colony.Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.Solar || t.Broken) continue;
                foreach (var o in colony.Board.Tiles)
                {
                    if (o.Building != MainGameBuildingId.Oxygen || o.Broken) continue;
                    if (colony.Dist(t.Index, o.Index) <= 2) return true;
                }
            }
            return false;
        }

        public static string TerraformMilestoneNarration(string id) => id switch
        {
            "air" => "Air pressure has reached 0.30 atm. Next: warm the planet to 0°C.",
            "warmth" => "The ground is at 0°C. Ice can melt. Next: raise liquid water to 5%.",
            "water" => "Liquid water has reached 5%. Next: grow the first outdoor plants (need 0.30 atm, 5°C, and 5% water).",
            "plants" => "The first outdoor plants are growing. The terraforming chapter is complete.",
            _ => "A terraforming milestone is complete."
        };
    }
}