using System.Collections.Generic;
using NUnit.Framework;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Player;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK item 31 option A (Brian t75s433, 2026-12-05): on-foot Survey Team timing.</summary>
    public class MainGameSurveyOnFootTests
    {
        static float Hex => ColonyTileGrid.TileSize * Mathf.Sqrt(3f);

        static MainGameSurveyMission.FootPlan StraightPlan(int tiles)
        {
            var trail = new List<Vector3>();
            for (int i = 1; i <= tiles; i++) trail.Add(new Vector3(i * Hex, 0f, 0f));
            return MainGameSurveyMission.BuildFootPlan(Vector3.zero, trail,
                MainGameSurveyMission.WalkSpeed, MainGameSurveyMission.ScanSeconds);
        }

        [Test]
        public void Reveal_WaitsForTheSurveyorToReachAndScanEachTile()
        {
            var p = StraightPlan(5);
            Assert.AreEqual(0, MainGameSurveyMission.ScansDoneAt(p, 0f), "nothing is revealed on [OK]");
            Assert.AreEqual(0, MainGameSurveyMission.ScansDoneAt(p, p.ArriveAt[0] - 0.01f), "still walking to tile 1");
            Assert.AreEqual(0, MainGameSurveyMission.ScansDoneAt(p, p.ArriveAt[0] + MainGameSurveyMission.ScanSeconds - 0.01f), "tile 1 mid-scan");
            Assert.AreEqual(1, MainGameSurveyMission.ScansDoneAt(p, p.ScanEndAt[0]), "tile 1 found when its scan ends");
            Assert.AreEqual(1, MainGameSurveyMission.ScansDoneAt(p, p.ArriveAt[1] - 0.01f), "tile 2 not found before arrival");
            Assert.AreEqual(5, MainGameSurveyMission.ScansDoneAt(p, p.HomeAt));
            Assert.AreEqual(Hex / MainGameSurveyMission.WalkSpeed, p.ArriveAt[0], 1e-3f, "first leg at the walk speed");
        }

        [Test]
        public void Mission_IsWalkOutPlusScansPlusWalkHome()
        {
            var p = StraightPlan(5);
            float walk = 5f * Hex / MainGameSurveyMission.WalkSpeed;
            float expected = walk + 5f * MainGameSurveyMission.ScanSeconds + walk;
            Assert.AreEqual(expected, p.HomeAt, 1e-2f);
            float days = p.HomeAt / MainGameSurveyMission.SecondsPerColonyDay;
            Assert.AreEqual(MainGameSurveyMission.EstimateTripDays(5), days, 1e-2f);
            Assert.Greater(days, 50f);
            Assert.Less(days, 60f);
        }

        [Test]
        public void Pose_SurveyorIsOnTheTileWhileScanning_AndHomeAtTheEnd()
        {
            var p = StraightPlan(3);
            var ph = MainGameSurveyMission.PoseAt(p, p.ArriveAt[0] * 0.5f, out Vector3 mid, out _, out int k, out _);
            Assert.AreEqual(MainGameSurveyMission.FootPhase.WalkingOut, ph);
            Assert.AreEqual(0, k);
            Assert.AreEqual(Hex * 0.5f, mid.x, 1e-3f, "halfway to tile 1 at half the walk time");
            ph = MainGameSurveyMission.PoseAt(p, p.ArriveAt[1] + 1f, out Vector3 at, out _, out k, out float scanT);
            Assert.AreEqual(MainGameSurveyMission.FootPhase.Scanning, ph);
            Assert.AreEqual(1, k);
            Assert.AreEqual(2f * Hex, at.x, 1e-3f);
            Assert.AreEqual(1f, scanT, 1e-3f);
            ph = MainGameSurveyMission.PoseAt(p, p.ScanEndAt[2] + 1f, out _, out _, out k, out _);
            Assert.AreEqual(MainGameSurveyMission.FootPhase.WalkingHome, ph);
            Assert.AreEqual(-1, k);
            ph = MainGameSurveyMission.PoseAt(p, p.HomeAt + 1f, out Vector3 home, out _, out _, out _);
            Assert.AreEqual(MainGameSurveyMission.FootPhase.Home, ph);
            Assert.AreEqual(0f, home.x, 1e-3f);
        }

        [Test]
        public void Step0Objective_StatesTheOnFootTripLength()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            string text = c.ObjectiveText(out _, out bool wantSurvey);
            Assert.IsTrue(wantSurvey);
            string len = MainGameSurveyMission.TripLengthText(MainGameSurveyMission.EstimateTripDays(MainGameSurveyMission.DefaultTileBudget));
            Assert.AreEqual("about 8 weeks", len);
            StringAssert.Contains(len, text);
            StringAssert.DoesNotContain("(3 days)", text);
        }

        [Test]
        public void EndWeek_FinishesTheSurvey_ButTheWeekBarRollDoesNot()
        {
            var go = new GameObject("SurveyOnFootTest");
            try
            {
                var m = go.AddComponent<MainGameSurveyMission>();
                m.RestoreSearchFromSave(new List<int> { 1, 2, 3 }, 54f, 10f, -1, 5);
                Assert.IsTrue(m.IsSearching);
                MainGameSurveyMission.AutoWeekRoll = true;
                try { m.FinishOnEndWeek(); }
                finally { MainGameSurveyMission.AutoWeekRoll = false; }
                Assert.IsTrue(m.IsSearching, "an automatic week roll keeps the team walking");
                m.FinishOnEndWeek();
                Assert.IsFalse(m.IsSearching, "End Week still finishes the survey at once");
            }
            finally
            {
                MainGameSurveyMission.AutoWeekRoll = false;
                Object.DestroyImmediate(go);
            }
        }
    }
}
