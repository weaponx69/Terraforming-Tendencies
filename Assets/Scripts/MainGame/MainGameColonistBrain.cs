using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>How a colonist is feeling right now, as the brain reads it from their own stats (most pressing first).</summary>
    public enum ColonistMood { Steady = 0, Energetic, Tired, Exhausted, Hungry, Thirsty, Sick, Unhappy }

    /// <summary>Where aboard the Starship a colonist heads when they go in (PK 42C; 42D will draw the rooms).</summary>
    public enum ColonistAboardSpot { None = 0, Lounge, Bunks, RestBay, Galley }

    /// <summary>One colonist's visual behaviour, chosen by <see cref="MainGameColonistBrain"/>.</summary>
    public struct ColonistBehaviour
    {
        public ColonistMood Mood;
        /// <summary>Walk pace multiplier for their own (non-job) walks, at most 1 (1 m/s, PK item 36).</summary>
        public float Pace;
        /// <summary>0 upright .. 1 heavy slouch.</summary>
        public float Slouch;
        /// <summary>Small need/mood cue over their head, or null when they are fine.</summary>
        public string Cue;
        public ColonistAboardSpot Aboard;
        /// <summary>Seconds between idle glances (curious colonists look around more).</summary>
        public float GlanceEvery;
        /// <summary>Will stop for a short chat with a nearby crewmate.</summary>
        public bool Chatty;
        public bool Struggling => Cue != null;
    }

    /// <summary>
    /// PK 42C (Brian t496u-t507u): each colonist's own small brain. A 3 Hz decision tick, staggered by colonist id so
    /// only a few colonists think on any frame, reads their existing stats (Morale, Fatigue, Hungry, Thirsty, MissedRest,
    /// sickness, attributes) strictly read-only and picks visual behaviour: pace on their own walks, posture, glances,
    /// chats, the aboard room they head for, and a need/mood cue. It never writes a stat, a job or a timer.
    /// </summary>
    public sealed class MainGameColonistBrain
    {
        public const float DecisionHz = 3f;
        public const float DecisionPeriod = 1f / DecisionHz;
        public const int TiredFatigue = 55;
        public const int FreshFatigue = 25;
        public const int HappyMorale = 70;
        public const string ChatCue = "· · ·";

        sealed class Entry
        {
            public float Next;
            public ColonistBehaviour B;
        }

        readonly Dictionary<int, Entry> entries = new Dictionary<int, Entry>();
        readonly List<int> decided = new List<int>();
        readonly HashSet<int> seen = new HashSet<int>();
        readonly List<int> drop = new List<int>();

        /// <summary>Colonist ids that re-decided on the last <see cref="Tick"/>.</summary>
        public IReadOnlyList<int> DecidedThisTick => decided;
        public int TotalDecisions { get; private set; }

        /// <summary>Stagger offset within one decision period for colonist <paramref name="id"/> (golden-ratio spread).</summary>
        public static float Phase(int id)
        {
            float u = id * 0.6180339f;
            return (u - Mathf.Floor(u)) * DecisionPeriod;
        }

        /// <summary>Re-decide the colonists that are due at <paramref name="now"/> (unscaled seconds).</summary>
        public void Tick(IReadOnlyList<MainGameColonist> roster, float now, bool offDuty)
        {
            decided.Clear();
            if (roster == null) return;
            seen.Clear();
            for (int i = 0; i < roster.Count; i++)
            {
                var c = roster[i];
                if (c == null) continue;
                seen.Add(c.Id);
                if (!entries.TryGetValue(c.Id, out var e))
                {
                    // First sight: wait for this colonist's own phase so a new roster never thinks all at once.
                    e = new Entry { Next = Mathf.Floor(now / DecisionPeriod) * DecisionPeriod + Phase(c.Id) };
                    if (e.Next < now) e.Next += DecisionPeriod;
                    entries[c.Id] = e;
                }
                if (now < e.Next) continue;
                e.B = Evaluate(c, offDuty);
                // Stay on the colonist's own phase; after a long hitch skip ahead instead of catching up every frame.
                e.Next += DecisionPeriod;
                if (e.Next <= now) e.Next = Mathf.Floor((now - Phase(c.Id)) / DecisionPeriod + 1f) * DecisionPeriod + Phase(c.Id);
                decided.Add(c.Id);
                TotalDecisions++;
            }
            drop.Clear();
            foreach (var id in entries.Keys) if (!seen.Contains(id)) drop.Add(id);
            foreach (var id in drop) entries.Remove(id);
        }

        public bool TryGet(int id, out ColonistBehaviour b)
        {
            if (entries.TryGetValue(id, out var e)) { b = e.B; return true; }
            b = default;
            return false;
        }

        /// <summary>The behaviour this colonist's own stats call for (pure, read-only).</summary>
        public static ColonistBehaviour Evaluate(MainGameColonist c, bool offDuty)
        {
            var b = new ColonistBehaviour { Mood = ColonistMood.Steady, Pace = 1f, Slouch = 0.1f, GlanceEvery = 8f };
            if (c == null) return b;
            bool sick = c.State == ColonistState.Sick || c.SickWeeksLeft > 0;
            bool exhausted = c.Fatigue >= MainGameData.FatigueRestThreshold || c.MissedRest;
            bool tired = c.Fatigue >= TiredFatigue;
            bool unhappy = c.Morale < MainGameData.WorkThreshold;
            if (sick) b.Mood = ColonistMood.Sick;
            else if (c.Thirsty) b.Mood = ColonistMood.Thirsty;
            else if (c.Hungry) b.Mood = ColonistMood.Hungry;
            else if (exhausted) b.Mood = ColonistMood.Exhausted;
            else if (unhappy) b.Mood = ColonistMood.Unhappy;
            else if (tired) b.Mood = ColonistMood.Tired;
            else if (c.Fatigue <= FreshFatigue && c.Morale >= HappyMorale) b.Mood = ColonistMood.Energetic;

            switch (b.Mood)
            {
                case ColonistMood.Sick: b.Pace = 0.65f; b.Slouch = 0.75f; b.Cue = "SICK"; b.Aboard = ColonistAboardSpot.RestBay; break;
                case ColonistMood.Thirsty: b.Pace = 0.85f; b.Slouch = 0.35f; b.Cue = "THIRSTY"; b.Aboard = ColonistAboardSpot.Galley; break;
                case ColonistMood.Hungry: b.Pace = 0.85f; b.Slouch = 0.35f; b.Cue = "HUNGRY"; b.Aboard = ColonistAboardSpot.Galley; break;
                case ColonistMood.Exhausted: b.Pace = 0.7f; b.Slouch = 0.85f; b.Cue = "EXHAUSTED"; b.Aboard = ColonistAboardSpot.Bunks; break;
                case ColonistMood.Unhappy: b.Pace = 0.85f; b.Slouch = 0.45f; b.Cue = "LOW MORALE"; b.Aboard = ColonistAboardSpot.Lounge; break;
                case ColonistMood.Tired: b.Pace = 0.8f; b.Slouch = 0.5f; b.Aboard = ColonistAboardSpot.Bunks; break;
                case ColonistMood.Energetic: b.Pace = 1f; b.Slouch = 0f; b.Aboard = ColonistAboardSpot.Lounge; break;
                default: b.Aboard = ColonistAboardSpot.Lounge; break;
            }
            // Their own build: sturdier colonists hold their pace better; never faster than the 1 m/s walk.
            b.Pace = Mathf.Clamp(b.Pace + 0.04f * (c.Endurance - MainGameData.AttributeNeutral), 0.55f, 1f);
            // Curious colonists look around more often; a little per-id habit spread so nobody glances in step.
            float u = c.Id * 0.7548777f;
            b.GlanceEvery = Mathf.Max(2.5f, 9.5f - 1.4f * c.Curiosity + 2.5f * (u - Mathf.Floor(u)));
            b.Chatty = !b.Struggling && (c.Sociability >= 4 || (c.Sociability == MainGameData.AttributeNeutral && (c.Id & 1) == 0));
            if (offDuty && b.Aboard == ColonistAboardSpot.Lounge && c.Sociability <= 2) b.Aboard = ColonistAboardSpot.Bunks;
            return b;
        }

        /// <summary>Two standing crewmates stop for a short chat when both are chatty (pure).</summary>
        public static bool WantsChat(in ColonistBehaviour a, in ColonistBehaviour b) => a.Chatty && b.Chatty;

        /// <summary>The cue text drawn over the colonist (need cue, plus where they are heading aboard when it helps).</summary>
        public static string CueText(in ColonistBehaviour b, bool headingAboard)
        {
            if (b.Cue == null) return null;
            if (!headingAboard) return b.Cue;
            string to = b.Aboard switch
            {
                ColonistAboardSpot.Galley => "to galley",
                ColonistAboardSpot.Bunks => "to bunk",
                ColonistAboardSpot.RestBay => "to rest bay",
                ColonistAboardSpot.Lounge => "to lounge",
                _ => null
            };
            return to == null ? b.Cue : b.Cue + " · " + to;
        }
    }
}

