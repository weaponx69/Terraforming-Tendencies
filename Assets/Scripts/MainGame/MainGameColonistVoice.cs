using System;
using GameDevTV.RTS.Units;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Brian t295u: the colonists nag out loud about the unpowered Atmosphere Processor, low air and low food.
    /// This class only decides WHEN an issue is true, from thresholds the game already uses; the lines, cooldowns,
    /// pause gate and one-voice-at-a-time queue live in <see cref="MainGameRadioChatter"/>. Presentation only:
    /// nothing here changes the colony.
    /// </summary>
    public static class MainGameColonistVoice
    {
        [Flags]
        public enum Issue
        {
            None = 0,
            Processor = 1,
            ProcessorUrgent = 2,
            Air = 4,
            Food = 8
        }

        /// <summary>How often (real seconds) the HUD driver asks.</summary>
        public const float PollSeconds = 1f;
        /// <summary>Air is "low" under this many weeks of breathing (the same 2.0 the contract's steady-week rule uses).</summary>
        public const double LowAirRunwayWeeks = 2.0;
        /// <summary>Food is "low" under two weeks of meals, the same line as the weekly "Rations low" warning.</summary>
        public const int LowFoodWeeks = 2;

        static MainGameColony tracked;
        static int lastOxygen, oxygenTrend;
        static int lastRations, rationsTrend;

        public static void ResetForTests()
        {
            tracked = null;
            lastOxygen = lastRations = oxygenTrend = rationsTrend = 0;
        }

        /// <summary>A finished, unbroken Atmosphere Processor with no storm-proof power: exactly when the NO POWER marker shows.</summary>
        public static bool ProcessorUnpowered(MainGameColony c)
        {
            if (c == null) return false;
            foreach (var t in c.Board.Tiles)
                if (t.Building == MainGameBuildingId.Oxygen && MainGameNoPowerMarker.ShowsFor(c, t.Index))
                    return true;
            return false;
        }

        /// <summary>The CONTRACT AT RISK grace period is running for the unpowered processor.</summary>
        public static bool ProcessorUrgent(MainGameColony c) =>
            c != null && c.StormPowerGraceLeft >= 0 && ProcessorUnpowered(c);

        /// <summary>Under two weeks of air in reserve.</summary>
        public static bool AirLow(MainGameColony c) =>
            c != null && c.O2Need() > 0 && c.O2Runway() < LowAirRunwayWeeks;

        /// <summary>Under two weeks of rations, or anyone has gone hungry this week.</summary>
        public static bool FoodLow(MainGameColony c)
        {
            if (c == null || c.Roster.Count == 0) return false;
            foreach (var p in c.Roster)
                if (p != null && (p.Hungry || p.HungryDaysThisWeek > 0)) return true;
            int weekNeed = Math.Max(1, c.Roster.Count * MainGameData.RationsPerColonistPerDay * (int)MainGameColonyTime.DaysPerWeek);
            return c.AvailableRations < weekNeed * LowFoodWeeks;
        }

        /// <summary>Remember which way the air and ration stocks last moved (they change hourly, we look every second).</summary>
        public static void Observe(MainGameColony c)
        {
            if (c == null) return;
            if (!ReferenceEquals(c, tracked))
            {
                tracked = c;
                lastOxygen = c.Oxygen;
                lastRations = c.AvailableRations;
                oxygenTrend = rationsTrend = 0;
                return;
            }
            if (c.Oxygen != lastOxygen) { oxygenTrend = Math.Sign(c.Oxygen - lastOxygen); lastOxygen = c.Oxygen; }
            int rations = c.AvailableRations;
            if (rations != lastRations) { rationsTrend = Math.Sign(rations - lastRations); lastRations = rations; }
        }

        /// <summary>Air is low AND not recovering (falling, flat, or already out). Rising stock means a processor is catching up: stay quiet.</summary>
        public static bool AirLowAndFalling(MainGameColony c) =>
            AirLow(c) && (oxygenTrend <= 0 || c.Oxygen <= 0);

        /// <summary>Food is low and not recovering, or someone is already hungry.</summary>
        public static bool FoodLowAndFalling(MainGameColony c)
        {
            if (!FoodLow(c)) return false;
            foreach (var p in c.Roster)
                if (p != null && (p.Hungry || p.HungryDaysThisWeek > 0)) return true;
            return rationsTrend <= 0;
        }

        /// <summary>
        /// Ask the colonists to speak about whatever is wrong right now. Call about once a second of real time.
        /// Returns the issues a line was queued for (cooldowns, pause and the one-line-at-a-time queue still apply).
        /// </summary>
        public static Issue Poll(MainGameColony c)
        {
            if (c == null || c.ContractCancelled || c.Roster.Count == 0) return Issue.None;
            Observe(c);
            var spoke = Issue.None;
            if (ProcessorUnpowered(c))
            {
                bool urgent = c.StormPowerGraceLeft >= 0;
                if (MainGameRadioChatter.OnProcessorUnpowered(c, urgent))
                    spoke |= urgent ? Issue.ProcessorUrgent : Issue.Processor;
            }
            if (AirLowAndFalling(c) && MainGameRadioChatter.OnLowAir(c)) spoke |= Issue.Air;
            if (FoodLowAndFalling(c) && MainGameRadioChatter.OnLowFood(c)) spoke |= Issue.Food;
            return spoke;
        }
    }
}
