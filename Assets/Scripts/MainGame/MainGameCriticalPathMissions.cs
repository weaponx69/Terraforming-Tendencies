using System;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Snapshot of the active Age's XCOM 2-style critical-path mission chain for HUD, Objective Box, and Mars Globe.
    /// </summary>
    public struct CriticalPathMissionStatus
    {
        public MarsEra Era;
        public int MissionIndex;
        public int TotalMissions;
        public string MissionId;
        public string Title;
        public string ObjectiveSummary;
        public float Progress01;
        public string NextMilestoneLabel;
        public double EstimatedDaysToMilestone;
        public bool IsAgeComplete;
    }

    /// <summary>
    /// Critical-Path Mission Chains, D&D Wandering-Monster Encounter Director,
    /// and Structural Cascade Prevention for Terraforming Tendencies (Ages I-V).
    /// Keeps scientifically realistic uncompressed planetary timelines intact.
    /// </summary>
    public sealed partial class MainGameColony
    {
        // ── Wandering-Monster Encounter Director ──────────────────────────────────────────

        /// <summary>Minimum quiet colony hours (14 days) after a wandering-monster encounter before another can roll.</summary>
        public const float WanderingMonsterPeaceHours = 336f;

        float wanderingMonsterPeaceHoursLeft;
        bool wanderingEncounterUsedThisLeg;
        int wanderingEncountersThisAge;

        public bool IsWanderingMonsterPeaceActive => wanderingMonsterPeaceHoursLeft > 0.01f;
        public float WanderingMonsterPeaceHoursLeft => Mathf.Max(0f, wanderingMonsterPeaceHoursLeft);
        public bool WanderingEncounterUsedThisLeg => wanderingEncounterUsedThisLeg;
        public int WanderingEncountersThisAge => wanderingEncountersThisAge;

        /// <summary>
        /// Single gate for all occasional wandering-monster disasters (sickness, breakdowns, camp trouble,
        /// outpost crises, non-lethal warnings). Ensures at most 1 encounter per mission-advance leg and
        /// a generous 14-day peace window between encounters.
        /// </summary>
        public bool CanTriggerWanderingMonsterEncounter()
        {
            if (ContractCancelled || LivingPlanetWon) return false;
            if (wanderingEncounterUsedThisLeg) return false;
            if (wanderingMonsterPeaceHoursLeft > 0.01f) return false;
            if (IsCrisisDirectorCoolingDown()) return false;
            if (openDecisionWindow != null) return false;
            if (IsSicknessSuppressedAt(ActiveCampIndex)) return false;
            return true;
        }

        /// <summary>Records that a wandering-monster encounter occurred, consuming this leg's budget and starting the peace window.</summary>
        public void NoteWanderingMonsterEncounter(float peaceHours = WanderingMonsterPeaceHours)
        {
            wanderingEncounterUsedThisLeg = true;
            wanderingEncountersThisAge++;
            wanderingMonsterPeaceHoursLeft = Mathf.Max(wanderingMonsterPeaceHoursLeft, peaceHours);
            NoteCrisisDirectorTriggered(Mathf.Max(GlobalCrisisDirectorGapHours, peaceHours));
        }

        /// <summary>Starts a fresh Globe mission-advance leg so at most one wandering-monster encounter can roll during the leg.</summary>
        public void BeginMissionAdvanceLeg()
        {
            wanderingEncounterUsedThisLeg = false;
        }

        void ResetWanderingMonsterAgeBudget()
        {
            wanderingEncountersThisAge = 0;
            wanderingEncounterUsedThisLeg = false;
        }

        void TickWanderingMonsterDirector(float hours)
        {
            if (hours <= 0f) return;
            if (wanderingMonsterPeaceHoursLeft > 0f)
                wanderingMonsterPeaceHoursLeft = Mathf.Max(0f, wanderingMonsterPeaceHoursLeft - hours);
        }

        void CaptureCriticalPathAndWandering(MainGameColonySnapshot s)
        {
            if (s == null) return;
            s.wanderingMonsterPeaceHours = wanderingMonsterPeaceHoursLeft;
            s.wanderingEncounterUsedThisLeg = wanderingEncounterUsedThisLeg;
            s.wanderingEncountersThisAge = wanderingEncountersThisAge;
        }

        void RestoreCriticalPathAndWandering(MainGameColonySnapshot s)
        {
            if (s == null) return;
            wanderingMonsterPeaceHoursLeft = Mathf.Max(0f, s.wanderingMonsterPeaceHours);
            wanderingEncounterUsedThisLeg = s.wanderingEncounterUsedThisLeg;
            wanderingEncountersThisAge = Mathf.Max(0, s.wanderingEncountersThisAge);
        }

        // ── Structural Cascade Prevention ─────────────────────────────────────────────────

        /// <summary>
        /// True when a generator is already under construction and the grid shortfall is modest (<= 15 kW)
        /// or Ship Battery still holds charge — prevents a brief construction dip from instantly cascading
        /// into simultaneous waste overflow, starvation, and sickness.
        /// </summary>
        public bool IsTransientPowerDipProtected()
        {
            if (Board == null || IsShipGridBlackout() || blackoutDays > 0) return false;
            var sum = GetPowerSummary();
            if (sum == null) return false;
            if (sum.ColonyShortKw <= 0) return true;
            if (PowerFixAlreadyUnderway() && (sum.ColonyShortKw <= 15 || ShipBatteryKwh > 0.5)) return true;
            return false;
        }

        /// <summary>
        /// True when the colony has healthy steady-state coverage (or active fix buildings underway with reserves)
        /// so Globe mission-time advances hold steady without spontaneous multi-system collapse.
        /// </summary>
        public bool HasColonyStabilizationBuffer()
        {
            if (Board == null || Roster.Count == 0) return true;
            if (IsShipGridBlackout() || blackoutDays > 0 || insolventDays > 0) return false;

            var sum = GetPowerSummary();
            bool powerOk = sum == null || sum.ColonyShortKw == 0 || IsTransientPowerDipProtected();
            if (!powerOk) return false;

            float foodDays = HungerFoodDays();
            bool foodOk = foodDays < 0f || foodDays >= 3f || (FoodProductionUnderway() && foodDays >= 1.5f);
            if (!foodOk) return false;

            if (AirHeadroomLow(out _)) return false;

            int wasteNeed = Roster.Count * MainGameData.WastePerColonistPerDay;
            bool wasteOk = WasteCapacityPerDay >= wasteNeed || CountSitesOf(MainGameBuildingId.WasteRecycler) > 0;
            return wasteOk;
        }

        public const float AirHeadroomDays = 21f;

        /// <summary>Air is running low when the same forecast used by Globe time advance reaches 21 days or less.</summary>
        public bool AirHeadroomLow(out float days)
        {
            days = -1f;
            if (Board == null || Roster.Count == 0) return false;
            days = GeoscapeShortageDays(GeoscapeShortageKind.Air);
            if (Oxygen <= 0 && O2Need() > 0)
            {
                days = 0f;
                return true;
            }
            if (float.IsNaN(days)) return true;
            return days >= 0f && days <= AirHeadroomDays;
        }

        /// <summary>
        /// Pre-Crisis Prevention Gate: surfaces a calm, proactive advisory BEFORE power, waste, food,
        /// or beds cross into a red crisis, putting the player in a position to prevent cascading failures.
        /// </summary>
        public bool TryGetProactivePreventionAdvisory(out string advisory)
        {
            advisory = "";
            if (ContractCancelled || LivingPlanetWon || Board == null || Roster.Count == 0) return false;

            if (AirHeadroomLow(out float airDays))
            {
                int d = float.IsNaN(airDays) ? 0 : Mathf.Max(0, Mathf.FloorToInt(airDays));
                advisory = d < 1
                    ? "Prevention: air is almost depleted — power the Atmosphere Processor and supply it with ice."
                    : $"Prevention: air running low (~{d}d left) — power the Atmosphere Processor and supply it with ice.";
                return true;
            }

            var sum = GetPowerSummary();
            if (sum != null && sum.ColonySupplyKw > 0 && sum.ColonyShortKw == 0 && !PowerFixAlreadyUnderway())
            {
                int spareKw = sum.ColonySupplyKw - sum.ColonyLoadKw;
                if (spareKw >= 0 && spareKw < 12)
                {
                    var gen = NextGeneratorToSuggest();
                    string genName = gen != MainGameBuildingId.None ? MainGameData.Get(gen).DisplayName : "a reactor";
                    advisory = $"Prevention: power margin tight (+{spareKw} kW spare) — add {genName} before next mission.";
                    return true;
                }
            }

            int wasteNeed = Roster.Count * MainGameData.WastePerColonistPerDay;
            int wasteMargin = WasteCapacityPerDay - wasteNeed;
            if (wasteMargin < MainGameData.WastePerColonistPerDay * 2
                && CountSitesOf(MainGameBuildingId.WasteRecycler) == 0
                && ActiveSickCount() == 0)
            {
                advisory = wasteMargin < 0
                    ? "Prevention: crew waste exceeds recycler capacity — build a Waste Recycler before sickness starts."
                    : "Prevention: waste capacity nearly full — plan another Waste Recycler before adding crew.";
                return true;
            }

            float foodDays = NetFoodRunwayDays();
            if (foodDays >= EarlyFoodRunwayDays && foodDays <= 21f && !FoodProductionUnderway())
            {
                advisory = $"Prevention: food reserves trending down (~{Mathf.RoundToInt(foodDays)}d left) — add a Solar Greenhouse before advancing.";
                return true;
            }

            if (ShuttleLanded)
            {
                int freeBeds = TotalBeds() - Roster.Count;
                if (freeBeds <= 1 && CountSitesOf(MainGameBuildingId.Habitat) == 0)
                {
                    advisory = freeBeds <= 0
                        ? "Prevention: bunks are full — add a Habitat or Crew Quarters before requesting more crew."
                        : "Prevention: only 1 free bunk left — plan housing before the next crew arrival.";
                    return true;
                }
            }

            return false;
        }

        // ── XCOM 2-Style Critical-Path Mission Chain ──────────────────────────────────────

        /// <summary>
        /// Returns the active Age's critical-path mission status, progress, and next milestone ETA.
        /// Synchronized directly with MainGameMissionData.Critical and the realistic planet timeline.
        /// </summary>
        public CriticalPathMissionStatus GetCriticalPathMissionStatus()
        {
            var cm = CriticalMission;
            var status = new CriticalPathMissionStatus
            {
                Era = CurrentEra,
                MissionIndex = 0,
                TotalMissions = 1,
                MissionId = "age_goal",
                Title = MainGameEraData.EraName(CurrentEra),
                ObjectiveSummary = NextEraRequirementSummary(),
                Progress01 = (float)Math.Clamp(AgeGateProgress, 0.0, 1.0),
                NextMilestoneLabel = "Next Mission Event",
                EstimatedDaysToMilestone = -1,
                IsAgeComplete = LivingPlanetWon
            };

            if (cm != null)
            {
                int totalPhases = cm.Phases != null && cm.Phases.Length > 0 ? cm.Phases.Length : Math.Max(1, cm.Steps.Length);
                var guide = CriticalNextStep();
                int doneSteps = 0;
                if (cm.Steps != null && cm.Steps.Length > 0)
                {
                    for (int i = 0; i < cm.Steps.Length; i++)
                        if (cm.Steps[i].Done != null && cm.Steps[i].Done(this)) doneSteps++;
                }

                int phaseIdx = 0;
                if (cm.Phases != null && cm.Phases.Length > 0)
                {
                    while (phaseIdx < cm.Phases.Length - 1 && CriticalPhaseDone(phaseIdx)) phaseIdx++;
                    status.TotalMissions = cm.Phases.Length;
                    status.MissionIndex = Mathf.Clamp(guide.Phase >= 0 ? guide.Phase : phaseIdx, 0, cm.Phases.Length - 1);
                    status.Title = cm.Phases[status.MissionIndex];
                }
                else
                {
                    status.TotalMissions = Math.Max(1, cm.Steps.Length);
                    status.MissionIndex = Mathf.Clamp(guide.StepIndex, 0, status.TotalMissions - 1);
                    status.Title = cm.Title;
                }

                status.MissionId = string.IsNullOrEmpty(guide.StepId) ? cm.Title : guide.StepId;
                status.ObjectiveSummary = !string.IsNullOrEmpty(guide.Text) ? guide.Text : cm.Title;
                if (cm.Steps != null && cm.Steps.Length > 0)
                    status.Progress01 = Mathf.Clamp01((float)doneSteps / cm.Steps.Length);
                status.IsAgeComplete = LivingPlanetWon || (HasNextEra && EraGateMet(NextEra));
            }

            if (TerraformChapterActive && MainGameLongStepData.Enabled)
            {
                double days = NextLongStepEventDays(out string why);
                if (days > 0 && days < double.MaxValue * 0.5 && !string.IsNullOrEmpty(why))
                {
                    status.EstimatedDaysToMilestone = days;
                    status.NextMilestoneLabel = why;
                }
            }

            return status;
        }

        /// <summary>Compact XCOM 2-style mission header for the Objective Box and Globe bar.</summary>
        public string CriticalPathMissionHeadline()
        {
            var s = GetCriticalPathMissionStatus();
            return $"MISSION {s.MissionIndex + 1}/{s.TotalMissions} · {s.Title}";
        }

        /// <summary>Shared label for both Mars Globe mission-advance controls.</summary>
        public string NextMissionAdvanceLabel()
        {
            if (!TerraformChapterActive) return "ADVANCE TO NEXT MISSION";
            var s = GetCriticalPathMissionStatus();
            string detail;
            string span = s.EstimatedDaysToMilestone > 0 ? FormatMissionSpan(s.EstimatedDaysToMilestone) : "";
            switch (s.NextMilestoneLabel)
            {
                case "research": detail = "Research completes"; break;
                case "construction": detail = "Construction completes"; break;
                case "project": detail = "Planetary project completes"; break;
                case "ghg commissioning": detail = "Greenhouse gas factory starts"; break;
                case "goal": detail = "Next planetary milestone"; break;
                default: detail = ""; break;
            }
            if (detail.Length > 0 && span.Length > 0) detail += " in ~" + span;
            else detail = s.ObjectiveSummary ?? "";

            if (TryGetProactivePreventionAdvisory(out string advisory))
            {
                string status = advisory.StartsWith("Prevention: ", StringComparison.Ordinal) ? advisory.Substring(12) : advisory;
                int cut = status.IndexOf(" — ", StringComparison.Ordinal);
                if (cut > 0) status = status.Substring(0, cut);
                detail = "Prevention: " + status;
            }

            detail = detail.Replace("<", "").Replace(">", "").Replace("\n", " ");
            detail = detail.Replace("Prevention: waste capacity nearly full", "Prevention: waste capacity low");
            return $"<size=22>ADVANCE MISSION</size>\n<size=16>{s.Title}</size>\n<size=13>{detail}</size>";
        }

        static string FormatMissionSpan(double days)
        {
            if (days >= 365.0 * 1.5) return $"{Math.Ceiling(days / 365.0):N0} yr";
            if (days >= 365.0) return "1 yr";
            if (days >= 45.0) return $"{Math.Ceiling(days / 30.0):N0} mo";
            int d = Math.Max(1, (int)Math.Ceiling(days));
            return d == 1 ? "1 day" : $"{d} days";
        }

        /// <summary>
        /// XCOM 2-style Mission-Driven Time Advance: resets the wandering-monster leg budget and advances
        /// real uncompressed planetary time smoothly until the next critical-path milestone completes
        /// (research, planetary project, warming/seeding threshold, or Age transition) or a single
        /// wandering-monster encounter interrupts.
        /// </summary>
        public bool AdvanceToNextMissionEvent(out string summary)
        {
            BeginMissionAdvanceLeg();
            return TrySkipToNextEvent(out summary);
        }
    }
}
