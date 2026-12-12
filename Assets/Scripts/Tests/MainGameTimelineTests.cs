using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using NUnit.Framework;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>Card-populated forward-only timeline marks and chunked jump helpers.</summary>
    public class MainGameTimelineTests
    {
        [Test]
        public void ProjectWorkHours_SkipsNightAndBreak()
        {
            // Friday 17:00 (end of workday). Next work block is Saturday 08:00; one work hour lands at 09:00.
            // (Every calendar day has 08-12 / 13-17 work blocks — there is no weekend off.)
            double fri1700 = 4 * 24 * MainGameTimeLapse.SecondsPerHour + 17 * MainGameTimeLapse.SecondsPerHour;
            double eta = MainGameTimeline.ProjectWorkHours(fri1700, 1f);
            double sat0900 = 5 * 24 * MainGameTimeLapse.SecondsPerHour + 9 * MainGameTimeLapse.SecondsPerHour;
            Assert.AreEqual(sat0900, eta, 1.0);

            // 11:30 during work: 0.5 h until break, then 0.5 h after 13:00 — lands at 13:30.
            double at1130 = 11.5 * MainGameTimeLapse.SecondsPerHour;
            double afterBreak = MainGameTimeline.ProjectWorkHours(at1130, 1f);
            Assert.AreEqual(13.5 * MainGameTimeLapse.SecondsPerHour, afterBreak, 1.0);
        }

        [Test]
        public void ProjectWorkHours_NoonOneHourLandsAt13()
        {
            // Day 0, 11:00 — one work hour finishes at 12:00 (break), so 1 work hour from 11 lands at 12.
            double at11 = 11 * MainGameTimeLapse.SecondsPerHour;
            double eta = MainGameTimeline.ProjectWorkHours(at11, 1f);
            Assert.AreEqual(12 * MainGameTimeLapse.SecondsPerHour, eta, 1.0);
        }

        [Test]
        public void Collect_IncludesSiteFinishMark()
        {
            var colony = MainGameColony.CreateLanding();
            colony.Board.Sites.Add(new MainGameSite
            {
                Tile = 3,
                Id = MainGameBuildingId.Aquifer,
                WeeksDone = 0,
                WeeksTotal = 2,
                WorkHours = 0f
            });
            // Fake clock via a temp component.
            var go = new GameObject("TLTestClock");
            var clock = go.AddComponent<MainGameTimeLapse>();
            var marks = new List<MainGameTimeline.Mark>();
            MainGameTimeline.Collect(colony, clock, marks);
            bool found = false;
            for (int i = 0; i < marks.Count; i++)
            {
                if (marks[i].Id.StartsWith("site-3-") && marks[i].Clickable)
                {
                    found = true;
                    Assert.Greater(marks[i].AbsoluteSeconds, MainGameTimeline.AbsoluteNow(colony, clock));
                    Assert.AreEqual(MainGameTimeline.MarkKind.CardJob, marks[i].Kind);
                }
            }
            Object.DestroyImmediate(go);
            Assert.IsTrue(found, "open aquifer site should schedule a finish mark");
        }

        [Test]
        public void Jump_RefusesBackward()
        {
            var go = new GameObject("TLJumpClock");
            var clock = go.AddComponent<MainGameTimeLapse>();
            // Not in MainGame: TryBeginJumpTo should refuse.
            Assert.IsFalse(clock.TryBeginJumpTo(clock.AbsoluteGameSeconds + 99999));
            Object.DestroyImmediate(go);
        }

        [Test]
        public void RecordComms_AppearsOnCollect_AndIsReplayable()
        {
            MainGameTimeline.ClearCommsForTests();
            var colony = MainGameColony.CreateLanding();
            var go = new GameObject("TLCommsClock");
            var clock = go.AddComponent<MainGameTimeLapse>();
            double now = MainGameTimeline.AbsoluteNow(colony, clock);
            MainGameTimeline.RecordComms("mara-week-1", "Mara · wk 1", "Mara Voss", "Foreman",
                "Crew held the camp. Survey the ice.", now);
            var marks = new List<MainGameTimeline.Mark>();
            MainGameTimeline.Collect(colony, clock, marks);
            bool found = false;
            for (int i = 0; i < marks.Count; i++)
            {
                if (marks[i].Id != "mara-week-1") continue;
                found = true;
                Assert.AreEqual(MainGameTimeline.MarkKind.Comms, marks[i].Kind);
                Assert.IsTrue(marks[i].Clickable);
            }
            Assert.IsTrue(found);
            Assert.IsTrue(MainGameTimeline.TryGetComms("mara-week-1", out var sp, out var role, out var speech));
            Assert.AreEqual("Mara Voss", sp);
            Assert.AreEqual("Foreman", role);
            StringAssert.Contains("Survey the ice", speech);
            MainGameTimeline.ClearCommsForTests();
            Object.DestroyImmediate(go);
        }

        [Test]
        public void HoldSpeeds_MatchRealTimeTargets()
        {
            Assert.AreEqual(10000f, MainGameTimeLapse.MultiplierFor(MainGameTimeLapse.Speed.Warp));
            Assert.AreEqual(100000f, MainGameTimeLapse.MultiplierFor(MainGameTimeLapse.Speed.Hyper));
            // 10,000x: one game day (24 h) in about 8.6 real s; 100,000x: one game week (7 days) in about 6 real s.
            Assert.AreEqual(8.64f, MainGameTimeLapse.SecondsPerDay / 10000f, 0.01f);
            Assert.AreEqual(6.05f, MainGameTimeLapse.SecondsPerWeekNormal / 100000f, 0.05f);
            Assert.AreEqual("10,000x", GameDevTV.RTS.UI.MainGameTimelineUI.SpeedText(MainGameTimeLapse.Speed.Warp));
            Assert.AreEqual("100,000x", GameDevTV.RTS.UI.MainGameTimelineUI.SpeedText(MainGameTimeLapse.Speed.Hyper));
        }

        public void HoldRun_NeverRunsBackward()
        {
            var go = new GameObject("TLHoldClock");
            var clock = go.AddComponent<MainGameTimeLapse>();
            Assert.IsFalse(clock.BeginJogTo(MainGameTimeLapse.Speed.Fastest, clock.AbsoluteGameSeconds - 3600));
            Assert.IsFalse(clock.JogActive);
            Assert.Less(clock.JogStopAbsolute, 0);
            Object.DestroyImmediate(go);
        }

        [Test]
        public void Jump_ChunkConstantsAreSafe()
        {
            Assert.LessOrEqual(MainGameTimeLapse.JumpMaxHoursPerFrame, 12);
            Assert.LessOrEqual(MainGameTimeLapse.JumpMaxMsPerFrame, 4.0);
            Assert.Greater(MainGameTimeLapse.JumpMaxHoursPerFrame, 0);
        }

        [Test]
        public void HoldSpeed_DefaultsToTenTimes_SoTheSurveyWalkCanBeWatched()
        {
            Assert.AreEqual(MainGameTimeLapse.Speed.Fast, GameDevTV.RTS.UI.MainGameTimelineUI.DefaultRunSpeed);
            Assert.AreEqual(10f, MainGameTimeLapse.MultiplierFor(GameDevTV.RTS.UI.MainGameTimelineUI.DefaultRunSpeed));
            CollectionAssert.Contains(GameDevTV.RTS.UI.MainGameTimelineUI.RunSpeeds, MainGameTimeLapse.Speed.Fastest, "1000x is still one click away");
            CollectionAssert.Contains(GameDevTV.RTS.UI.MainGameTimelineUI.RunSpeeds, MainGameTimeLapse.Speed.Hyper);
        }

    }
}
