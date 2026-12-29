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
                colony.AppendExpansionGuide(sb); // Brian t718u-t720u
                sb.AppendLine("Loop: keep the Atmosphere Processor and Windmills running, and hold Space or the timeline to run time.");
                sb.AppendLine();
                return;
            }

            sb.AppendLine("GUIDE");
            sb.Append("To finish this step: ").AppendLine(StepWinLine(colony));
            string cableNote = colony.CableNoticeGuideLine(); // t732u
            if (!string.IsNullOrEmpty(cableNote))
                sb.AppendLine(cableNote);
            string kilo = KilopowerDayOneLine(colony);
            if (!string.IsNullOrEmpty(kilo))
                sb.AppendLine(kilo);
            string fitWait = ShipFitWaitLine(colony);
            if (!string.IsNullOrEmpty(fitWait))
                sb.AppendLine(fitWait);
            string watch = WatchLine(colony);
            if (!string.IsNullOrEmpty(watch))
                sb.AppendLine(watch);
            sb.AppendLine("Loop: play a card → place on ground → open the Globe (M) and press ADVANCE TIME.");
            sb.AppendLine();
        }

        /// <summary>HGW-407 pass 3: one wording for running and fast-forwarding time.</summary>
        public const string RunTimeHint = "Open the Globe (M) and press ADVANCE TIME.";
        public const string FastForwardHint = "Open the Globe (M) and press ADVANCE TIME.";

        public static string ActionHint(MainGameColony colony, out MainGameBuildingId suggest, out bool wantDrone)
        {
            suggest = MainGameBuildingId.None;
            wantDrone = false;
            if (colony == null) return "Play a card from the hand, click the ground, then open the Globe (M) to advance time.";

            // Always lead with the single next prologue step, in the same words as the objective.
            string objective = colony.ObjectiveText(out suggest, out wantDrone);
            if (string.IsNullOrEmpty(objective)) return "";
            // HGW-407: early Age I says the same next step as the Objective Box.
            string ageOne = AgeOneLead(colony);
            if (string.IsNullOrEmpty(ageOne) && colony.ActiveCampIndex == 0) ageOne = AgeOneResearchLead(colony);
            if (!string.IsNullOrEmpty(ageOne)) objective = ageOne;
            string lead = objective.StartsWith("DO THIS:", StringComparison.Ordinal)
                ? objective
                : "DO THIS: " + objective;

            // Keep extra how-to after the lead; never replace the current step.
            string extra = "";
            // Brian t713u: one power instruction for the current prologue step, advancing as each hookup is done.
            string power = colony.PowerGuideLine();
            if (!string.IsNullOrEmpty(power))
                extra = " POWER: " + power;
            else if (colony.ReactorNeedsCablesToColony())
                extra = colony.CableWorkPendingFor(MainGameBuildingId.Oxygen)
                    ? " The cord crew is cabling the Atmosphere Processor."
                    : " Right-click the Atmosphere Processor and choose Connect Power: a crew lays the cable from the reactor.";

            // Brian 2026-12-16 (t731u): day-1 Kilopower deploy + Starship hookup, in the top hint too.
            // Skip appending if power guidance already includes a Connect Power instruction so we never duplicate it.
            string ahead = colony.PowerAheadLine();
            if (!string.IsNullOrEmpty(ahead))
            {
                // HGW-407 pass 3: the advance warning replaces the passive "cables itself" notes.
                if (extra.Contains("cord crew lays its cable on its own") || extra.Contains("the cord crew cables it"))
                    extra = "";
                extra += (extra.Contains("POWER: ") ? " " : " POWER: ") + ahead;
            }

            string kilo = KilopowerDayOneLine(colony);
            if (!string.IsNullOrEmpty(ahead) && kilo.Contains("is being set up")) kilo = "";
            if (!string.IsNullOrEmpty(kilo) && !extra.Contains("Connect Power"))
            {
                // HGW-195: the POWER: lead is printed once, not again in front of the Kilopower day-1 line.
                if (extra.Contains("POWER: "))
                    kilo = kilo.Replace("POWER: ", "");
                extra += " " + kilo;
            }

            // t732u: a refused or stalled cable stays in the top hint too.
            string cableNote = colony.CableNoticeGuideLine();
            if (!string.IsNullOrEmpty(cableNote))
                extra += " " + cableNote;

            // Food below consumption once the Greenhouse is unlocked: say plainly to play that card first.
            if (colony.NeedsGreenhouseForFood())
                return "DO THIS: " + MainGameColony.StarvingGreenhouseLine + " (Then: " + objective + ")" + extra;

            // If the current step needs a Survey Team (or similar) and hunger/rations/fatigue
            // would refuse the card, surface that blocker as the DO THIS line.
            if (NeedsSurveyNow(objective)
                && colony.TryExplainSurveyTeamBlock(MainGameSurveyMission.DefaultDays, out string block)
                && !string.IsNullOrEmpty(block))
                return "DO THIS: " + block + " (Then: " + objective + ")" + extra;

            if (wantDrone && colony.MainGameStep == 0 && !lead.Contains("Orbital Scan") && colony.WantsOrbitalScanCard())
                return lead + extra;

            if (colony.MainGameStep == 4
                && suggest != MainGameBuildingId.WasteRecycler
                && colony.IsSecondAquiferUnderConstruction()
                && colony.TryGetSecondAquiferBuildWeeks(out int aquiferDone, out int aquiferTotal))
            {
                string left = colony.SecondAquiferProgressText() ?? "";
                if (!lead.Contains(left))
                    return lead + $" ({left})" + extra;
            }

            return lead + extra;
        }

        /// <summary>
        /// Brian 2026-12-16 (t731u): the Kilopower comes on the ship, so it is deployed on day 1. Shown from the start
        /// until the Kilopower is on the Starship's grid. The Kilopower card is in the hand from landing (kept even
        /// while the hand is ice-search only), and nothing unlocks it later.
        /// </summary>
        public static string KilopowerDayOneLine(MainGameColony colony)
        {
            if (colony == null || colony.ContractCancelled) return "";
            if (colony.MainGameStep >= MainGameData.MainGameSteps) return "";
            if (colony.KilopowerOnShipGrid()) return "";
            if (colony.CountFinished(MainGameBuildingId.Kilopower) > 0)
            {
                if (colony.CableWorkPendingFor(MainGameBuildingId.Kilopower) || colony.CableWorkPending(colony.ShipTile()))
                    return "POWER: The cord crew is cabling the Kilopower to the Starship.";
                return "POWER: Right-click the Starship and choose Connect Power to cable it to the Kilopower.";
            }
            foreach (var s in colony.Board.Sites)
                if (s.Id == MainGameBuildingId.Kilopower)
                    return "POWER: Kilopower Unit being set up (" + MainGameData.BuildTimeText(MainGameBuildingId.Kilopower)
                        + "); the cord crew cables it after.";
            if (!colony.KilopowerInCargo) return "";
            return "POWER: Day 1, deploy the Kilopower Unit from the cargo hold near the ship (at least 4 tiles from the ship and homes). "
                + "Once it is online, the cord crew cables it to the Starship.";
        }

        /// <summary>HGW-407: the early Age I next step, matching the Objective Box order. "" once the lab is finished.</summary>
        public static string AgeOneLead(MainGameColony colony)
        {
            if (colony == null || !colony.TerraformChapterActive || colony.ContractCancelled) return "";
            if (colony.CurrentEra != MarsEra.FrontierLanding || colony.ActiveCampIndex != 0) return "";
            if (!colony.IsBuiltOrBuilding(MainGameBuildingId.WasteRecycler))
                return $"Build a Waste Recycler ({colony.BuildCostNote(MainGameBuildingId.WasteRecycler)}) to stabilize the camp.";
            if (colony.ScienceLabCount > 0) return "";
            if (colony.CountSitesOf(MainGameBuildingId.ScienceLab) > 0)
                return "The Science Lab is being built. Advance time on the Globe (M) so the crew finishes it.";
            if (colony.CountStanding(MainGameBuildingId.ScienceLab) > 0) return "";
            return $"Build a Science Lab ({colony.BuildCostNote(MainGameBuildingId.ScienceLab)}) to start research.";
        }

        /// <summary>HGW-407 pass 3: the research step the Objective Box shows in Age I, or None.</summary>
        public static MainGameResearchId AgeOneResearchStep(MainGameColony c)
        {
            if (c == null || !c.TerraformChapterActive || c.ContractCancelled || c.Research == null) return MainGameResearchId.None;
            if (c.CurrentEra != MarsEra.FrontierLanding && c.CriticalMission == null) return MainGameResearchId.None;
            if (c.CriticalMission != null)
            {
                var step = c.CriticalNextStep();
                return step.Act == MainGameMissionAct.Research ? step.Research : MainGameResearchId.None;
            }
            if (!c.IsBuiltOrBuilding(MainGameBuildingId.WasteRecycler)) return MainGameResearchId.None;
            if (c.ScienceLabCount <= 0 && c.CountStanding(MainGameBuildingId.ScienceLab) <= 0) return MainGameResearchId.None;
            bool ghgBuilt = c.ActiveGhgFactoryCount > 0 || c.GhgFactoryBuiltCount > 0 || c.GhgFactorySitesCount > 0;
            if (!ghgBuilt && !c.Research.IsUnlocked(MainGameResearchId.SabatierFuel) && !c.Research.IsUnlocked(MainGameResearchId.GreenhouseGasFactories))
                return MainGameResearchId.SabatierFuel;
            if (!c.IsBuiltOrBuilding(MainGameBuildingId.RegolithProcessor))
                return c.Research.IsUnlocked(MainGameResearchId.RegolithProcessing) ? MainGameResearchId.None : MainGameResearchId.RegolithProcessing;
            if (c.Research.IsUnlocked(MainGameResearchId.PressurizedRover) && !c.HasRover && c.FoundedCampCount < 2) return MainGameResearchId.None;
            bool ghg = c.ActiveGhgFactoryCount > 0 || c.GhgFactoryBuiltCount > 0 || c.GhgFactorySitesCount > 0;
            if (!ghg && !c.Research.IsUnlocked(MainGameResearchId.GreenhouseGasFactories)) return MainGameResearchId.GreenhouseGasFactories;
            return MainGameResearchId.None;
        }

        public static string AgeOneResearchLead(MainGameColony c)
        {
            var id = AgeOneResearchStep(c);
            if (id == MainGameResearchId.None) return "";
            string name = MainGameResearch.DisplayName(id);
            string stall = c.ResearchStallLine();
            if (stall.Length > 0) return stall;
            return c.Research.Active == id
                ? $"Researching {name}. The Science Lab is working; advance time on the Globe (M)."
                : $"Research {name} in the Science Lab (Open Research).";
        }

        /// <summary>Ship fit-out with nobody on it: say why in the GUIDE box.</summary>
        public static string ShipFitWaitLine(MainGameColony colony)
        {
            if (colony == null || !colony.ShipJobActive) return "";
            string why = colony.ShipFitWaitText();
            if (string.IsNullOrEmpty(why)) return "";
            string job = colony.HydroJobActive ? $"Hydroponics Rack {colony.HydroJobRack() + 1}" : $"Crew Quarters {colony.CrewQuartersJob() + 1}";
            return $"{job} {why}.";
        }

        static bool NeedsSurveyNow(string objective) =>
            !string.IsNullOrEmpty(objective)
            && (objective.IndexOf("Survey Team", StringComparison.OrdinalIgnoreCase) >= 0
                || objective.IndexOf("yellow ?", StringComparison.OrdinalIgnoreCase) >= 0
                || objective.IndexOf("? pin", StringComparison.OrdinalIgnoreCase) >= 0);

        public static string StepWinLine(MainGameColony colony)
        {
            if (colony == null) return "";
            return colony.MainGameStep switch
            {
                0 => "FIND ICE FIRST — open the Globe (M), click Landing Basin, pick a ? pin and press SCAN.",
                1 => "Finish an Ice Aquifer that can reach ice.",
                2 => colony.AsksForMaterialsMine()
                    ? "Deep-Core Mining Laser finished on a surveyed Minerals pad."
                    : "Atmosphere Processor finished and powered.",
                3 => $"{MainGameData.BedsGoal} beds (ship bunks plus Habitat Domes or Crew Quarters) ready before the shuttle.",
                4 => colony.SecondIceDrill()
                    ? "Storm power for the Atmosphere Processor: keep it on the Kilopower or a Windmill (the cord crew cables generators built nearby)."
                    : "Second aquifer finished on new ice.",
                5 => "Storm: keep AIR > 0 for 14 days; a stockpile helps Faith recover while life support stays steady.",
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
                sb.Append("Faith low — steady life support restores it day by day; at 0, ")
                    .Append(reserve).Append("+ AIR may extend the contract. ");
            else if (colony.Faith < 55)
                sb.Append("Faith falling while things are quiet — run the processor and avoid deadline penalties. ");

            if (colony.Satisfaction < MainGameData.WorkThreshold)
                sb.Append("Crew STOPPED — Satisfaction under ").Append(MainGameData.WorkThreshold)
                    .Append(" (builds & air production pause). ");
            else if (colony.Satisfaction < MainGameData.WorkThreshold + 15)
                sb.Append("Keep Satisfaction above ").Append(MainGameData.WorkThreshold)
                    .Append(" so the crew keeps working. ");

            if (colony.MainGameStep >= 4 && runway < 2.0 && runway < 1000)
                sb.Append($"AIR runway under 14 days ({runway * 7:0.#} days) — power processor & ice. ");

            if (colony.IsSecondAquiferUnderConstruction()
                && colony.TryGetSecondAquiferBuildWeeks(out int aqDone, out int aqTotal))
            {
                sb.Append("Second aquifer ")
                    .Append(colony.SecondAquiferProgressText() ?? "")
                    .Append(" — crews build 08:00-17:00. " + FastForwardHint + " ");
                if (colony.Research != null
                    && !colony.Research.IsUnlocked(MainGameResearchId.FasterBuild)
                    && colony.Research.Active != MainGameResearchId.FasterBuild)
                    sb.Append("Research Faster Build (builds take 25% fewer crew-hours) if you have a research slot. ");
            }
            else if (colony.MainGameStep == 4 && !colony.SecondIceDrill() && colony.Faith < 50)
                sb.Append("Faith falling — finish the second aquifer before the auditor pulls out. ");

            if (colony.MainGameStep == 4 && colony.StormPowerGraceLeft >= 0 && colony.SecondIceDrill() && !colony.PowerBesideOxygen())
                sb.Append($"CONTRACT AT RISK: no storm power for the processor, {colony.WeeksLeftSpan(colony.StormPowerGraceLeft)} left. ");

            if (colony.DependenceContractAtRisk)
                sb.Append($"CONTRACT AT RISK: Earth Dependence must get under {MainGameDependenceContractData.DeadlineMaxPercent}%, {colony.WeeksLeftSpan(colony.DependenceGraceLeft)} left. ");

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
            // HGW-32 (t95u): the landing briefing is a find-ice card. The existing opening still shows once per
            // new run (MainGameController.openingBriefingShown); it is not reshown on load when step > 0.
            // HGW-195: the card header already reads "Mara Voss / FIRST: FIND ICE"; don't repeat it in the body.
            return
                "No ice means no water and no air. The Atmosphere Processor and Ice Aquifer cards stay locked until you find ice.\n\n"
                + "Open the Globe (M), click Landing Basin, pick a ? pin and press SCAN to send out a Survey Team. "
                + "For food: Click the Starship to open it, then click a glowing Hydroponics bay. Extra bunks are fitted the same way, not from these cards.";
        }

        public static string FaithRecoveryHint(MainGameColony colony)
        {
            if (colony == null) return "";
            int reserve = MainGameData.AirReserveFaithExtensionThreshold(colony.O2Need());
            return "Steady life support (+AIR, crew working) raises Faith again. With "
                + reserve + "+ AIR in reserve, the auditor may extend the contract instead of pulling it.";
        }

        public static string StepAdvancedNarration(int newStep)
        {
            return newStep switch
            {
                1 => "Ice found. The corporation unlocked Ice Aquifer and Atmosphere Processor cards.",
                2 => "First drill online. Build and power the Atmosphere Processor, then a Deep-Core Mining Laser.",
                3 => $"Deep-Core is online. Fit more bunks in the ship or place Habitat Domes until you have {MainGameData.BedsGoal} beds for the shuttle crew.",
                4 => "Shuttle window handled. Survey and drill the second ice field.",
                5 => "Second drill done. Storm incoming: storm power, stock AIR, protect Faith.",
                6 => "Storm survived. Contract complete.",
                _ => "Objective updated."
            };
        }

        /// <summary>
        /// One-time materials tip (Brian 2026-12-09): the player should build a building that makes
        /// Materials as soon as one can be built. The Deep-Core Mining Laser card joins the hand when a
        /// Minerals deposit is uncovered (held back on step 1 until the first Ice Aquifer, like the hand);
        /// the Regolith Processor card comes from research. Returns the tip text, or null when no
        /// producer is available yet, one is already built or being built, or it is not affordable.
        /// </summary>
        public static string MaterialsProducerTip(MainGameColony colony)
        {
            if (colony == null || colony.ContractCancelled) return null;

            bool deepCoreDeferred = colony.MainGameStep == 1 && colony.FinishedAquiferCount() < 1;
            bool deepCoreCard = colony.KnowsResource(MainGameResourceId.Minerals) && !deepCoreDeferred;
            if (colony.HasFinishedMaterialsMine() || colony.MaterialsMineUnderConstruction) return null;

            int regolith = colony.RegolithProcessorCount;
            foreach (var site in colony.Board.Sites)
                if (site.Id == MainGameBuildingId.RegolithProcessor) regolith++;
            if (regolith > 0) return null;

            int stock = colony.GetStock(MainGameResourceId.Minerals);
            if (deepCoreCard && stock >= MainGameData.MineMineralCost)
                return $"Tip: Build a Deep-Core Mining Laser on the Minerals pad now ({MainGameData.MineMineralCost} materials) so materials keep coming in (about +{MainGameColony.PerDay(MainGameData.MineHarvestPerWeek)} a day).";
            if (colony.Unlocked.Contains(MainGameBuildingId.RegolithProcessor)
                && stock >= MainGameData.RegolithProcessorMineralCost)
                return $"Tip: Build a Regolith Processor now ({MainGameData.RegolithProcessorMineralCost} materials) so materials keep coming in (about +{MainGameColony.PerDay(MainGameData.RegolithProcessorMaterialsPerWeek)} a day).";
            return null;
        }

        /// <summary>
        /// After a Survey Team finishes: if second ice is still held, say what to build first
        /// instead of a silent "keep exploring" or a false "ice found".
        /// </summary>
        public static string SurveyCompleteHint(MainGameColony colony, bool wantMoreSurvey)
        {
            if (TrySecondIceHoldMessage(colony, finishedSearch: true, out string hold))
                return hold;
            // Step 4 find: do not reuse the opening "ice found" line — that hid that this is the second deposit.
            if (colony != null
                && colony.MainGameStep >= 4
                && colony.SecondIceObjectiveFound
                && !colony.SecondIceDrill())
                return "Search complete — second ice found! Play Water Ice Aquifer and place it on a lit pad by the new ice (not the first deposit).";
            if (!wantMoreSurvey)
                return "Search complete — ice found! Play Water Ice Aquifer and place it on a lit pad by the ice.";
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
            if (colony == null || colony.SecondIceSurveyOpen) return false;
            if (!colony.HasSurveyedIce()) return false;
            if (colony.MainGameStep <= 1) return false;

            int beds = colony.TotalBeds();
            bool needMine = colony.MainGameStep == 2 && !colony.HasFinishedMaterialsMine();
            if (finishedSearch)
            {
                if (needMine)
                {
                    message = "Search complete — second ice stays locked until you finish a Deep-Core Mining Laser, then reach " + MainGameData.BedsGoal + " beds (Habitat Domes or Crew Quarters). If you're still looking for Minerals, scan another ? pin in Landing Basin on the Globe.";
                    return true;
                }
                message = "Search complete — second ice stays locked until you have " + MainGameData.BedsGoal + " beds (Habitat Domes or Crew Quarters; have "
                    + beds + "). Play Modular Habitat Dome from the hand — more surveys will not uncover it yet.";
                return true;
            }

            if (needMine)
            {
                message = "This survey can still find Minerals, but second ice stays hidden until a Deep-Core Mining Laser and " + MainGameData.BedsGoal + " beds (Habitat Domes or Crew Quarters) are finished.";
                return true;
            }
            message = "Second ice stays hidden until you have " + MainGameData.BedsGoal + " beds (Habitat Domes or Crew Quarters). This survey will not uncover it yet.";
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