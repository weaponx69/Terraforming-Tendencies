using System.Collections.Generic;
using NUnit.Framework;
using GameDevTV.RTS.MainGame;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK 42C: each colonist's own brain picks visual behaviour from their own stats, on a throttled tick.</summary>
    public class MainGameColonistBrainTests
    {
        static MainGameColonist C(int id, int fatigue = 30, int morale = 60) =>
            new MainGameColonist { Id = id, Name = "C" + id, Fatigue = fatigue, Morale = morale };

        [Test]
        public void TiredAndEnergetic_PickDifferentPaceAndPosture()
        {
            var tired = MainGameColonistBrain.Evaluate(C(1, fatigue: 60), false);
            var fresh = MainGameColonistBrain.Evaluate(C(2, fatigue: 10, morale: 85), false);
            Assert.AreEqual(ColonistMood.Tired, tired.Mood);
            Assert.AreEqual(ColonistMood.Energetic, fresh.Mood);
            Assert.Less(tired.Pace, fresh.Pace, "a tired colonist walks slower");
            Assert.Greater(tired.Slouch, fresh.Slouch, "and slouches");
            Assert.AreEqual(1f, fresh.Pace, 1e-4f, "nobody walks faster than 1 m/s");
            Assert.IsNull(tired.Cue, "plain tiredness is shown by posture, not a cue");
        }

        [Test]
        public void Needs_HeadForTheRightPlaceAboard_WithACue()
        {
            var hungry = C(3); hungry.Hungry = true;
            var thirsty = C(4); thirsty.Thirsty = true;
            var sick = C(5); sick.SickWeeksLeft = 2;
            var spent = C(6, fatigue: 85);
            var sad = C(7, morale: 20);
            var h = MainGameColonistBrain.Evaluate(hungry, false);
            var t = MainGameColonistBrain.Evaluate(thirsty, false);
            var s = MainGameColonistBrain.Evaluate(sick, false);
            var e = MainGameColonistBrain.Evaluate(spent, false);
            var m = MainGameColonistBrain.Evaluate(sad, false);
            Assert.AreEqual(ColonistAboardSpot.Galley, h.Aboard); Assert.AreEqual("HUNGRY", h.Cue);
            Assert.AreEqual(ColonistAboardSpot.Galley, t.Aboard); Assert.AreEqual("THIRSTY", t.Cue);
            Assert.AreEqual(ColonistAboardSpot.RestBay, s.Aboard); Assert.AreEqual("SICK", s.Cue);
            Assert.AreEqual(ColonistAboardSpot.Bunks, e.Aboard); Assert.AreEqual("EXHAUSTED", e.Cue);
            Assert.AreEqual("LOW MORALE", m.Cue);
            foreach (var b in new[] { h, t, s, e, m }) Assert.IsTrue(b.Struggling, "struggling colonists show a cue");
            Assert.AreEqual("HUNGRY · to galley", MainGameColonistBrain.CueText(h, true));
            Assert.AreEqual("HUNGRY", MainGameColonistBrain.CueText(h, false));
        }

        [Test]
        public void OffDuty_SociableToLounge_ReservedToBunk()
        {
            var social = C(8); social.Sociability = 5;
            var quiet = C(9); quiet.Sociability = 1;
            Assert.AreEqual(ColonistAboardSpot.Lounge, MainGameColonistBrain.Evaluate(social, true).Aboard);
            Assert.AreEqual(ColonistAboardSpot.Bunks, MainGameColonistBrain.Evaluate(quiet, true).Aboard);
        }

        [Test]
        public void Sociable_ColonistsChat_ReservedOrStrugglingDoNot()
        {
            var a = C(10); a.Sociability = 5;
            var b = C(11); b.Sociability = 4;
            var q = C(12); q.Sociability = 1;
            var hungry = C(13); hungry.Sociability = 5; hungry.Hungry = true;
            var ba = MainGameColonistBrain.Evaluate(a, false);
            var bb = MainGameColonistBrain.Evaluate(b, false);
            Assert.IsTrue(MainGameColonistBrain.WantsChat(ba, bb));
            Assert.IsFalse(MainGameColonistBrain.WantsChat(ba, MainGameColonistBrain.Evaluate(q, false)));
            Assert.IsFalse(MainGameColonistBrain.WantsChat(ba, MainGameColonistBrain.Evaluate(hungry, false)), "a hungry colonist goes to eat, not chat");
        }

        [Test]
        public void Habits_CuriousColonistsGlanceMoreOften_AndNoTwoAlike()
        {
            var curious = C(14); curious.Curiosity = 5;
            var incurious = C(14); incurious.Curiosity = 1;
            Assert.Less(MainGameColonistBrain.Evaluate(curious, false).GlanceEvery, MainGameColonistBrain.Evaluate(incurious, false).GlanceEvery);
            var a = MainGameColonistBrain.Evaluate(C(20), false).GlanceEvery;
            var b = MainGameColonistBrain.Evaluate(C(21), false).GlanceEvery;
            Assert.AreNotEqual(a, b, "same stats, different habit clocks");
        }

        [Test]
        public void Evaluate_IsReadOnly_NoStatChanges()
        {
            var c = C(15, fatigue: 90, morale: 10);
            c.Hungry = true; c.Thirsty = true; c.MissedRest = true; c.PendingMorale = -4; c.SickWeeksLeft = 1;
            var state = c.State;
            for (int i = 0; i < 50; i++) MainGameColonistBrain.Evaluate(c, i % 2 == 0);
            Assert.AreEqual(90, c.Fatigue); Assert.AreEqual(10, c.Morale); Assert.AreEqual(-4, c.PendingMorale);
            Assert.IsTrue(c.Hungry && c.Thirsty && c.MissedRest); Assert.AreEqual(1, c.SickWeeksLeft); Assert.AreEqual(state, c.State);
        }

        [Test]
        public void DecisionTicks_AreStaggeredAndThrottledTo3Hz()
        {
            var roster = new List<MainGameColonist>();
            for (int i = 0; i < 18; i++) roster.Add(C(i));
            var brain = new MainGameColonistBrain();
            var count = new Dictionary<int, int>();
            int maxPerFrame = 0, frames = 0;
            float t = 100f;
            for (; t < 103f; t += 1f / 60f, frames++)
            {
                brain.Tick(roster, t, false);
                maxPerFrame = System.Math.Max(maxPerFrame, brain.DecidedThisTick.Count);
                foreach (var id in brain.DecidedThisTick) count[id] = (count.TryGetValue(id, out int n) ? n : 0) + 1;
            }
            Assert.AreEqual(18, count.Count, "everyone gets a brain");
            foreach (var kv in count)
                Assert.That(kv.Value, Is.InRange(8, 10), "about 3 decisions a second over 3 s for colonist " + kv.Key);
            Assert.LessOrEqual(maxPerFrame, 3, "only a few colonists think on any one frame (not all 18)");
            Assert.Less(brain.TotalDecisions, 18 * frames / 10, "far fewer decisions than one per colonist per frame");
            var phases = new HashSet<int>();
            for (int i = 0; i < 18; i++)
            {
                float p = MainGameColonistBrain.Phase(i);
                Assert.That(p, Is.InRange(0f, MainGameColonistBrain.DecisionPeriod));
                phases.Add(UnityEngine.Mathf.RoundToInt(p * 1000f));
            }
            Assert.Greater(phases.Count, 15, "ids are spread across the period");
            Assert.That(MainGameColonistBrain.DecisionHz, Is.InRange(2f, 4f));
        }
    }
}

