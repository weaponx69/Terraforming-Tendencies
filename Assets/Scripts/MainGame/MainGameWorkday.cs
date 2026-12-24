using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK item 37 (Brian t119u-t122u): the colony runs on a real 24 h clock (1x = real time). A workday is
    /// 08:00-12:00 work block 1, a 12:00-13:00 break, 13:00-17:00 work block 2; evenings and nights are off duty.
    /// Crew work (scanning, construction, walking out to a job) only happens in work hours; life support never stops.
    /// </summary>
    public static class MainGameWorkday
    {
        public const float StartHour = 8f;
        public const float WorkHoursPerBlock = 4f;
        public const float WorkHoursPerShift = 2f * WorkHoursPerBlock;
        public const float BreakHours = 1f;
        public const float EndHour = StartHour + WorkHoursPerShift + BreakHours; // 17:00

        /// <summary>Game seconds in one work hour.</summary>
        public const float SecondsPerWorkHour = MainGameTimeLapse.SecondsPerHour;

        public static bool IsWorkHour(float hourOfDay) =>
            (hourOfDay >= StartHour && hourOfDay < StartHour + WorkHoursPerBlock)
            || (hourOfDay >= StartHour + WorkHoursPerBlock + BreakHours && hourOfDay < EndHour);

        /// <summary>Crew is off duty (break, evening, night): scanning, building and crew walks wait.</summary>
        public static bool OffDuty => MainGameTimeLapse.Instance != null && !MainGameTimeLapse.Instance.IsWorkTime;

        public static string BlockName(float hourOfDay)
        {
            if (hourOfDay >= StartHour && hourOfDay < StartHour + WorkHoursPerBlock) return "Work block 1";
            if (hourOfDay >= 12f && hourOfDay < 13f) return "Break";
            if (hourOfDay >= 13f && hourOfDay < EndHour) return "Work block 2";
            return hourOfDay >= EndHour && hourOfDay < 21f ? "Evening" : "Night";
        }

        public static string ClockText(float hour)
        {
            hour = Mathf.Repeat(hour, 24f);
            int h = Mathf.FloorToInt(hour);
            int m = Mathf.Clamp(Mathf.FloorToInt((hour - h) * 60f + 1e-3f), 0, 59);
            return $"{h:00}:{m:00}";
        }

        /// <summary>"Day 9 · 13:54 · Work block 2" (PK item 44: a running day count, no weeks).</summary>
        public static string HudText(int week, int dayIndex, float hourOfDay) =>
            $"Day {System.Math.Max(0, week) * 7 + dayIndex + 1} · {ClockText(hourOfDay)} · {BlockName(hourOfDay)}";

        public static string HoursText(float hours) =>
            Mathf.Abs(hours - Mathf.Round(hours)) < 0.05f ? $"{Mathf.RoundToInt(hours)} work hours" : $"{hours:0.#} work hours";

        /// <summary>Work time left as workdays and hours: "13 workdays 4 h" / "6 h".</summary>
        public static string WorkLeftText(float workHours)
        {
            int total = Mathf.Max(0, Mathf.CeilToInt(workHours - 0.01f));
            int days = total / (int)WorkHoursPerShift;
            int hours = total % (int)WorkHoursPerShift;
            if (days == 0) return $"{hours} h";
            string d = days == 1 ? "1 workday" : $"{days} workdays";
            return hours == 0 ? d : $"{d} {hours} h";
        }
    }
}
