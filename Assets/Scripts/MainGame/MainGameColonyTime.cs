using System;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// One colony week = 7 colony days on the time-lapse clock. Survey overage and build progress
    /// use days; shuttle/storm milestones and End Week use whole weeks.
    /// </summary>
    public static class MainGameColonyTime
    {
        public const float DaysPerWeek = 7f;

        public static float WeekProgressToDays(float weekProgress01) =>
            Mathf.Clamp(weekProgress01, 0f, 1f) * DaysPerWeek;

        /// <summary>1–7 day index within the current colony week (for HUD).</summary>
        public static int DayOfWeekDisplay(float weekProgress01)
        {
            float d = WeekProgressToDays(weekProgress01);
            return Mathf.Clamp(Mathf.FloorToInt(d) + 1, 1, 7);
        }

        /// <summary>Build duration from data (stored as colony-weeks).</summary>
        public static string FormatBuildWeeks(int buildWeeks)
        {
            if (buildWeeks <= 0) return "0 days";
            int days = buildWeeks * (int)DaysPerWeek;
            return FormatColonyDays(days);
        }

        public static string FormatColonyDays(float days)
        {
            if (days < 0.05f) return "0 days";
            if (days < 1.05f) return Mathf.Approximately(days, 1f) ? "1 colony day" : $"{days:0.#} colony days";
            if (days < DaysPerWeek - 0.05f) return $"{days:0.#} colony days";
            if (Mathf.Abs(days - DaysPerWeek) < 0.05f) return "1 colony shift";
            float weeks = days / DaysPerWeek;
            if (Mathf.Abs(weeks - Mathf.Round(weeks)) < 0.05f)
                return weeks == 1 ? "1 colony shift" : $"{(int)Mathf.Round(weeks)} colony shifts";
            return $"{days:0.#} colony days";
        }

        /// <summary>Remaining build time including partial progress through the current week.</summary>
        public static float SiteRemainingColonyDays(int weeksDone, int weeksTotal, float weekProgress01)
        {
            weeksTotal = Mathf.Max(1, weeksTotal);
            float done = weeksDone + Mathf.Clamp01(weekProgress01);
            return Mathf.Max(0f, (weeksTotal - done) * DaysPerWeek);
        }

        public static string FormatSiteProgress(int weeksDone, int weeksTotal, float weekProgress01)
        {
            float left = SiteRemainingColonyDays(weeksDone, weeksTotal, weekProgress01);
            if (left <= 0.05f) return "finishing";
            return $"{FormatColonyDays(left)} left";
        }
    }
}