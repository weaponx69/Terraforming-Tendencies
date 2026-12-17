using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK t603u (approved 2026-12-13, Brian "I like all of them"): consequences of staying dependent on Earth.
    /// STARTING VALUES (2026-12-15), awaiting Brian's review. Tune them here; nothing else hard-codes them.
    /// </summary>
    public static class MainGameDependenceContractData
    {
        /// <summary>The deadline falls this many weeks after the terraforming chapter begins.</summary>
        public const int DeadlineWeeksAfterTerraformStart = 20;

        /// <summary>By the deadline the Earth Dependence meter must be under this percent (under 50% = at least 5 of 9 needs local).</summary>
        public const int DeadlineMaxPercent = 50;

        /// <summary>End-of-week checks of grace after the "CONTRACT AT RISK" warning before the corporation cancels.</summary>
        public const int GraceWeeks = 3;

        /// <summary>
        /// PK t606u (approved 2026-12-13), STARTING VALUE 2026-12-15 awaiting Brian's review: big planet-scale structures
        /// (Orbital mirror, Comet / ammonia import, Magnetic shield) start only while the Earth Dependence meter is under this
        /// percent. Same line as the contract deadline: with 9 equal needs the meter moves in 11% steps, so 50 means at most
        /// 4 needs still on Earth (44%).
        /// </summary>
        public const int BigStructureMaxPercent = 50;
    }

    /// <summary>
    /// Hard deadline plus warning-then-cancel, the same pattern as the storm-power rule (MainGameStormPower.cs): at the deadline the
    /// meter is checked at the end of the week; if it is not under the target the player gets a CONTRACT AT RISK warning and
    /// <see cref="MainGameDependenceContractData.GraceWeeks"/> end-of-week checks; the contract is cancelled only if the meter is still
    /// too high when grace runs out. Getting under the target at any check clears the warning and fulfils the term for good.
    /// Rising orbital-drop costs (part 1 of t603u) are NOT built: orbital drop mechanics do not exist yet (PK line 1156).
    /// </summary>
    public sealed partial class MainGameColony
    {
        /// <summary>Colony week of the dependence deadline; -1 before the terraforming chapter.</summary>
        public int DependenceDeadlineWeek { get; private set; } = -1;

        /// <summary>End-of-week checks left before cancellation; -1 when no warning is running.</summary>
        public int DependenceGraceLeft { get; private set; } = -1;

        /// <summary>The meter was under the target at or after the deadline; the term no longer applies.</summary>
        public bool DependenceTermMet { get; private set; }

        public bool DependenceTermPending => TerraformChapterActive && !DependenceTermMet && !ContractCancelled;

        public bool DependenceContractAtRisk => DependenceTermPending && DependenceGraceLeft >= 0;

        public int DependenceWeeksToDeadline => DependenceDeadlineWeek < 0 ? 0 : Math.Max(0, DependenceDeadlineWeek - Week);

        public bool DependenceUnderTarget =>
            MainGameEarthDependence.DependencePercent(this) < MainGameDependenceContractData.DeadlineMaxPercent;

        void EnsureDependenceDeadline()
        {
            // Old saves already in the chapter get the full window from the week they load.
            if (TerraformChapterActive && DependenceDeadlineWeek < 0)
                DependenceDeadlineWeek = Week + MainGameDependenceContractData.DeadlineWeeksAfterTerraformStart;
        }

        void ResetDependenceContract()
        {
            DependenceDeadlineWeek = -1;
            DependenceGraceLeft = -1;
            DependenceTermMet = false;
        }

        /// <summary>End-of-week check (called from EndWeek after Week++ while the terraforming chapter runs).</summary>
        void RunDependenceContract(List<string> log)
        {
            if (!TerraformChapterActive || ContractCancelled || DependenceTermMet) return;
            EnsureDependenceDeadline();
            int target = MainGameDependenceContractData.DeadlineMaxPercent;
            int p = MainGameEarthDependence.DependencePercent(this);
            if (Week < DependenceDeadlineWeek)
            {
                int w = DependenceDeadlineWeek - Week;
                if (w <= 3 && p >= target)
                    log?.Add($"Contract deadline in {(w) * 7} day{((w) * 7 == 1 ? "" : "s")}: Earth Dependence is {p}%, the corporation needs it under {target}% by day {DependenceDeadlineWeek * 7}.");
                return;
            }
            if (p < target)
            {
                bool wasAtRisk = DependenceGraceLeft >= 0;
                DependenceGraceLeft = -1;
                DependenceTermMet = true;
                log?.Add(wasAtRisk
                    ? $"Contract back on track: Earth Dependence is down to {p}%, under the {target}% the corporation asked for. The warning is cleared."
                    : $"Contract term met: Earth Dependence is {p}%, under the {target}% the corporation asked for by day {DependenceDeadlineWeek * 7}.");
                return;
            }
            if (DependenceGraceLeft < 0)
            {
                DependenceGraceLeft = MainGameDependenceContractData.GraceWeeks;
                log?.Add(DependenceWarning());
                return;
            }
            DependenceGraceLeft--;
            if (DependenceGraceLeft <= 0)
            {
                CancelContract($"The corporation cancelled the contract. The colony still relied on Earth too much (Earth Dependence {p}%, needed under {target}%).");
                log?.Add(ContractMessage);
                return;
            }
            log?.Add(DependenceWarning());
        }

        public string DependenceWarning()
        {
            int p = MainGameEarthDependence.DependencePercent(this);
            int left = Math.Max(1, DependenceGraceLeft);
            return $"CONTRACT AT RISK: Earth Dependence is {p}%, the contract needed it under {MainGameDependenceContractData.DeadlineMaxPercent}% by day {DependenceDeadlineWeek * 7}. "
                + $"{(left) * 7} day{((left) * 7 == 1 ? "" : "s")} left before the corporation cancels. Bring another need local (Details lists what still comes from Earth).";
        }

        /// <summary>Short pill text while the warning runs.</summary>
        public string DependenceRiskLine()
        {
            int p = MainGameEarthDependence.DependencePercent(this);
            int target = MainGameDependenceContractData.DeadlineMaxPercent;
            int left = Math.Max(1, DependenceGraceLeft);
            if (p < target)
                return $"Earth Dependence is down to {p}%, under {target}%. The warning clears at the next 7-day report.";
            return $"Earth Dependence {p}%, the contract needs under {target}%. {(left) * 7} day{((left) * 7 == 1 ? "" : "s")} left before the corporation cancels. Bring another need local (see Details).";
        }

        /// <summary>Banner chip for the terraforming meters row; empty once the term is met.</summary>
        public string DependenceTermChip()
        {
            if (!DependenceTermPending || DependenceDeadlineWeek < 0) return "";
            int target = MainGameDependenceContractData.DeadlineMaxPercent;
            if (DependenceGraceLeft >= 0)
            {
                int left = Math.Max(1, DependenceGraceLeft);
                return $"CONTRACT AT RISK: EARTH under {target}% · {(left) * 7} day{((left) * 7 == 1 ? "" : "s")} left";
            }
            int w = DependenceWeeksToDeadline;
            return $"Contract: EARTH under {target}% by day {DependenceDeadlineWeek * 7} ({(w) * 7} day{((w) * 7 == 1 ? "" : "s")})";
        }

        /// <summary>
        /// Rides right after the EARTH chip on the first banner line (the chapter's second line is cut off at smaller Game
        /// view sizes): " (need under 50% by Week 30)" or " (CONTRACT AT RISK, 3 weeks left)"; empty once met.
        /// </summary>
        public string DependenceBannerSuffix()
        {
            if (!DependenceTermPending || DependenceDeadlineWeek < 0) return "";
            if (DependenceGraceLeft >= 0)
            {
                if (DependenceUnderTarget) return " (back under target, warning clears at the next 7-day report)";
                int left = Math.Max(1, DependenceGraceLeft);
                return $" (CONTRACT AT RISK, {(left) * 7} day{((left) * 7 == 1 ? "" : "s")} left)";
            }
            return $" (need under {MainGameDependenceContractData.DeadlineMaxPercent}% by day {DependenceDeadlineWeek * 7})";
        }

        /// <summary>Details panel line under the meter.</summary>
        public string DependenceTermDetail()
        {
            if (!TerraformChapterActive || DependenceDeadlineWeek < 0 || ContractCancelled) return "";
            int target = MainGameDependenceContractData.DeadlineMaxPercent;
            if (DependenceTermMet) return $"Contract term met: under {target}% by day {DependenceDeadlineWeek * 7}.";
            if (DependenceGraceLeft >= 0)
            {
                int g = Math.Max(1, DependenceGraceLeft);
                return $"CONTRACT AT RISK: needs under {target}%, {(g) * 7} day{((g) * 7 == 1 ? "" : "s")} of grace left.";
            }
            int w = DependenceWeeksToDeadline;
            return $"Contract: under {target}% by day {DependenceDeadlineWeek * 7} ({(w) * 7} day{((w) * 7 == 1 ? "" : "s")} left).";
        }

        // ── Save ────────────────────────────────────────────────────────────

        void CaptureDependenceContract(MainGameColonySnapshot s)
        {
            s.dependenceDeadlineWeek = DependenceDeadlineWeek;
            s.dependenceGraceLeft = DependenceGraceLeft;
            s.dependenceTermMet = DependenceTermMet;
        }

        /// <summary>Call after Week and TerraformChapterActive are restored. Older slots: -1 / -1 / false.</summary>
        void ApplyDependenceContract(MainGameColonySnapshot s)
        {
            DependenceDeadlineWeek = s != null ? s.dependenceDeadlineWeek : -1;
            DependenceGraceLeft = s != null ? s.dependenceGraceLeft : -1;
            DependenceTermMet = s != null && s.dependenceTermMet;
            EnsureDependenceDeadline();
        }

        /// <summary>Tests that measure only the planet systems: the dependence term no longer applies.</summary>
        public void DebugWaiveDependenceTerm()
        {
            DependenceGraceLeft = -1;
            DependenceTermMet = true;
        }

        /// <summary>Playtest/tests only: move the deadline (e.g. to this week) without playing every shift.</summary>
        public void DebugSetDependenceDeadline(int week)
        {
            DependenceDeadlineWeek = week;
            DependenceGraceLeft = -1;
            DependenceTermMet = false;
        }
    }
}
