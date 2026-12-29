using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-407 pass 6: camp timers that only ran on the colony clock now also run on Globe time, at their usual rates.
    /// Globe time and colony-clock time are separate spans, so each span is settled once.
    /// </summary>
    public sealed partial class MainGameColony
    {
        float geoscapeCampDayFrac;
        float geoscapeCampWeekFrac;
        float geoscapeWorkHourFrac;

        void AdvanceGeoscapeCamp(float days, List<string> log)
        {
            if (!RealtimeClock || ContractCancelled || Board == null || days <= 0f) return;
            float hours = days * 24f;

            // Event-card cooldowns and the processing retarget timer count every hour.
            if (siteEventCooldownHours.Count > 0)
            {
                foreach (long k in new List<long>(siteEventCooldownHours.Keys))
                {
                    float left = siteEventCooldownHours[k] - hours;
                    if (left <= 0f) siteEventCooldownHours.Remove(k);
                    else siteEventCooldownHours[k] = left;
                }
            }
            if (ProcessingRetargeting)
            {
                processingRetargetHoursLeft -= hours;
                if (processingRetargetHoursLeft <= 0.0001f)
                {
                    processingMode = processingPendingMode;
                    processingPendingMode = -1;
                    processingRetargetHoursLeft = 0f;
                    processingTradeoffLine = "Processing retargeted to " + MainGameExploitSlice.ModeName(ProcessingMode) + ".";
                    GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(processingTradeoffLine);
                }
            }

            // Crew work runs in work hours, 8 a day.
            float workHours = hours * (WorkHoursPerBuildWeek / HoursPerOldWeek);
            geoscapeWorkHourFrac += workHours;
            int wholeHours = (int)Math.Floor(geoscapeWorkHourFrac);
            geoscapeWorkHourFrac -= wholeHours;
            for (int i = 0; i < wholeHours; i++)
            {
                bool finished = false;
                if (ShipJobActive && (ColonistsWorking || HydroJobActive) && !OutdoorWorkPaused)
                {
                    if (!HydroFitCrewed()) AssignJobs(null);
                    if (TickShipFitsHour(log)) finished = true;
                }
                if (ColonistsWorking && AnyApprovedRepair())
                {
                    CrewRepairs();
                    int before = log.Count;
                    TickRepairsHour(log);
                    if (log.Count > before) finished = true;
                }
                if (finished) { MarkPowerDirty(); AssignJobs(null); }
            }

            AdvanceGeoscapeCable(workHours * 3600f);
            if (SupplyPodActive) AdvanceSupplyPod(workHours * 3600f);

            // Once a day, as SettleDay does at midnight.
            geoscapeCampDayFrac += days;
            while (geoscapeCampDayFrac >= 1f)
            {
                geoscapeCampDayFrac -= 1f;
                SettleScale = 1f / DaysPerOldWeek;
                try
                {
                    foreach (var c in Roster)
                    {
                        if (c.State != ColonistState.Resting) continue;
                        c.Fatigue = Math.Max(0, c.Fatigue - Slice("fat:" + c.Id, MainGameData.RestFatigueRecovery));
                        c.RestWeeksLeft--;
                        if (c.RestWeeksLeft <= 0) c.TrySetState(ColonistState.Idle, Week);
                    }
                    AssignJobs(null);
                    TickCableJob(log, false);
                    bool scrammed = AnyReactorScrammed();
                    SettleReactors(log, ColonistsWorking, restartsOnly: true);
                    if (scrammed) MarkPowerDirty();
                }
                finally { SettleScale = 1f; }
                if (cableJob == null)
                {
                    autoCableRecoverPolls = 5;
                    RetryQueuedAutoCables();
                }
            }

            // Once a week, as EndWeekRealtime does.
            geoscapeCampWeekFrac += days / DaysPerOldWeek;
            while (geoscapeCampWeekFrac >= 1f)
            {
                geoscapeCampWeekFrac -= 1f;
                if (CrewRequestPending && Week >= crewRequestArriveWeek) ArriveRequestedCrew(log);
                if (HazardPauseShifts > 0) HazardPauseShifts--;
                DecayStrain(cardStrain);
                DecayStrain(tripStrain);
                if (RoverRepairShifts > 0 && --RoverRepairShifts == 0) log.Add("The pressurized rover is repaired and back in service.");
                if (HopperRepairShifts > 0 && --HopperRepairShifts == 0) log.Add("The hopper is repaired and cleared to fly.");
                TickTravel(log);
                TickRoverRecon(log);
                foreach (var s in planetSectors)
                    if (s.Founded && s.FloodShifts > 0) s.FloodShifts--;
                ApplyCampFlood(log);
            }
        }

        bool AnyApprovedRepair()
        {
            foreach (var t in Board.Tiles)
                if (RepairableDamage(t) && t.RepairLeft > 0 && t.RepairApproved) return true;
            return false;
        }

        /// <summary>Walks the cord crew out and lays cable for <paramref name="seconds"/> of work time, then moves to the next queued line.</summary>
        void AdvanceGeoscapeCable(float seconds)
        {
            int guard = 0;
            while (seconds > 0f && guard++ < 16)
            {
                if (cableJob == null)
                {
                    if (autoCableQueue.Count == 0 && bestRouteQueue.Count == 0) return;
                    RetryQueuedAutoCables();
                    if (cableJob == null) return;
                }
                if (!ColonistsWorking || HazardPauseShifts > 0) return;
                if (CableCrewCount() < EffectiveCableCrewSize)
                {
                    TryCrewCableJob(null);
                    if (CableCrewCount() < EffectiveCableCrewSize) return;
                }
                float walk = 0f;
                foreach (var c in Roster) if (IsCableCrew(c)) walk = Math.Max(walk, c.WalkSecondsLeft);
                if (walk > 0f)
                {
                    float step = Math.Min(walk, seconds);
                    foreach (var c in Roster)
                        if (c.State == ColonistState.Building && c.WalkSecondsLeft > 0f)
                            c.WalkSecondsLeft = Math.Max(0f, c.WalkSecondsLeft - step);
                    seconds -= step;
                    if (seconds <= 0f) return;
                }
                float total = CableLaySeconds(cableJob.Route.Count);
                float speed = Math.Max(0.01f, CableCrewSpeed());
                float need = Math.Max(0.01f, (total - cableJob.Elapsed) / speed);
                if (seconds < need) { AdvanceCableJob(seconds); return; }
                if (!AdvanceCableJob(need + 0.01f)) return;
                seconds -= need;
                if (UnityEngine.Application.isPlaying && MainGameController.Instance != null)
                    MainGamePowerCableVisuals.Refresh(MainGameController.Instance);
            }
        }

        /// <summary>HGW-407 pass 6: a finished Science Lab with no power, when no other lab has power; else -1.</summary>
        public int UnpoweredLab()
        {
            int dark = -1;
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.ScienceLab || t.Broken || SiteOnTile(t.Index)) continue;
                if (IsPowered(t.Index)) return -1;
                if (dark < 0) dark = t.Index;
            }
            return dark;
        }

        /// <summary>True when the player can send the cord crew to the unpowered lab.</summary>
        public bool LabNeedsCable()
        {
            int lab = UnpoweredLab();
            return lab >= 0 && NeedsPowerConnection(lab) && !CableWorkPending(lab) && !IsUnplugged(lab) && !PowerSwitchedOff(lab);
        }

        /// <summary>Why research is slow or stopped, or "" when the lab is powered and staffed.</summary>
        public string ResearchStallLine()
        {
            int lab = UnpoweredLab();
            if (lab >= 0)
            {
                if (CableWorkPending(lab))
                    return cableJob != null && cableJob.Target == lab && CableCrewCount() < EffectiveCableCrewSize
                        ? "The Science Lab cable is waiting for free crew."
                        : "The cord crew is cabling the Science Lab.";
                if (IsUnplugged(lab) || PowerSwitchedOff(lab)) return "The Science Lab is switched off. Right-click it to turn it on.";
                if (NeedsPowerConnection(lab)) return "The Science Lab has no power. Cable it first.";
                return "The Science Lab has no power. Build more power.";
            }
            if (Research != null && Research.Active != MainGameResearchId.None && StaffedResearchRate() <= 0f)
                return AnyIdleSubstitute() ? "" : "No one is free to research.";
            return "";
        }

        public string CableLab()
        {
            int lab = UnpoweredLab();
            if (lab < 0) return "";
            if (cableJob != null || !CableCrewAvailableForAuto())
            {
                QueueBestRouteCable(lab, -1, false);
                return "The cord crew will cable the Science Lab next.";
            }
            TryStartConnectPower(lab, out string msg);
            return msg;
        }
    }
}
