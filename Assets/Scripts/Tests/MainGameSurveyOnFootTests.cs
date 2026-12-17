using System.Collections.Generic;
using NUnit.Framework;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Player;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>
    /// PK item 31 option A + Brian t465u (2026-12-11): the Survey Team walks straight out at 1 m/s, scans at the
    /// destination for 1 work hour, walks straight home, and goes aboard for breaks instead of standing frozen outside.
    /// </summary>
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
        public void ScanIsOneWorkHour_AtTheDestinationOnly()
        {
            Assert.AreEqual(1f, MainGameSurveyMission.ScanHours, 1e-5f);
            Assert.AreEqual(3600f, MainGameSurveyMission.ScanSeconds, 1e-4f, "one work hour is 3600 s at 1x");
            var p = StraightPlan(5);
            for (int i = 0; i < 4; i++)
                Assert.AreEqual(p.ArriveAt[i], p.ScanEndAt[i], 1e-4f, "tile " + (i + 1) + " is walked straight through");
            Assert.AreEqual(p.ArriveAt[4] + 3600f, p.ScanEndAt[4], 1e-3f, "the destination is scanned for an hour");
        }

        [Test]
        public void Reveal_WalkingPastRevealsTheTile_TheScanFinishesAtTheDestination()
        {
            var p = StraightPlan(5);
            Assert.AreEqual(0, MainGameSurveyMission.ScansDoneAt(p, 0f), "nothing is revealed on [OK]");
            Assert.AreEqual(0, MainGameSurveyMission.ScansDoneAt(p, p.ArriveAt[0] - 0.01f), "still walking to tile 1");
            Assert.AreEqual(1, MainGameSurveyMission.ScansDoneAt(p, p.ArriveAt[0]), "passing tile 1 uncovers it without stopping");
            Assert.AreEqual(4, MainGameSurveyMission.ScansDoneAt(p, p.ArriveAt[4] - 0.01f), "the destination is not done on arrival");
            Assert.AreEqual(4, MainGameSurveyMission.ScansDoneAt(p, p.ArriveAt[4] + 3599f), "still mid-scan at the destination");
            Assert.AreEqual(5, MainGameSurveyMission.ScansDoneAt(p, p.ScanEndAt[4]), "found when the hour is up");
            Assert.AreEqual(Hex / MainGameSurveyMission.WalkSpeed, p.ArriveAt[0], 1e-3f, "first leg at the walk speed");
            Assert.AreEqual(1f, MainGameSurveyMission.WalkSpeed * MainGameWalk.MetersPerUnit, 1e-3f, "1 m/s");
        }

        [Test]
        public void Mission_IsWalkOutPlusOneHourScanPlusWalkHome()
        {
            var p = StraightPlan(5);
            float walk = 5f * Hex / MainGameSurveyMission.WalkSpeed;
            Assert.AreEqual(walk + 3600f + walk, p.HomeAt, 1e-2f);
            Assert.AreEqual(MainGameSurveyMission.EstimateWalkSeconds(5), 2f * walk, 1e-2f);
            Assert.AreEqual(108f, 2f * walk, 1f, "5 hexes out and back is ~108 m at 1 m/s = ~108 s");
            // Only the one scan is work: 1 h of an 8 h shift. The walk costs no colony days.
            float days = MainGameSurveyMission.ScanSecondsTotal(p) / MainGameSurveyMission.SecondsPerColonyDay;
            Assert.AreEqual(MainGameSurveyMission.EstimateTripDays(), days, 1e-4f);
            Assert.AreEqual(0.125f, days, 1e-4f);
            Assert.AreEqual(0f, MainGameSurveyMission.ScanSecondsDoneAt(p, p.ArriveAt[4]), 1e-4f, "walking out earns no scan time");
            Assert.AreEqual(1800f, MainGameSurveyMission.ScanSecondsDoneAt(p, p.ArriveAt[4] + 1800f), 1e-2f);
            Assert.AreEqual(MainGameSurveyMission.ScanSecondsTotal(p), MainGameSurveyMission.ScanSecondsDoneAt(p, p.HomeAt), 1e-3f);
        }

        [Test]
        public void Pose_WalksStraightThroughTheTiles_ScansOnlyAtTheEnd_AndIsHomeAtTheEnd()
        {
            var p = StraightPlan(3);
            var ph = MainGameSurveyMission.PoseAt(p, p.ArriveAt[0] * 0.5f, out Vector3 mid, out _, out int k, out _);
            Assert.AreEqual(MainGameSurveyMission.FootPhase.WalkingOut, ph);
            Assert.AreEqual(0, k);
            Assert.AreEqual(Hex * 0.5f, mid.x, 1e-3f, "halfway to tile 1 at half the walk time");
            ph = MainGameSurveyMission.PoseAt(p, p.ArriveAt[1] + 1f, out Vector3 past, out _, out k, out _);
            Assert.AreEqual(MainGameSurveyMission.FootPhase.WalkingOut, ph, "no stop at tile 2");
            Assert.AreEqual(2, k);
            Assert.AreEqual(2f * Hex + 1f * MainGameSurveyMission.WalkSpeed, past.x, 1e-3f, "already on the way to tile 3");
            ph = MainGameSurveyMission.PoseAt(p, p.ArriveAt[2] + 1f, out Vector3 at, out _, out k, out float scanT);
            Assert.AreEqual(MainGameSurveyMission.FootPhase.Scanning, ph);
            Assert.AreEqual(2, k);
            Assert.AreEqual(3f * Hex, at.x, 1e-3f);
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
            string len = MainGameSurveyMission.TripSummary(MainGameSurveyMission.DefaultTileBudget);
            StringAssert.Contains("on foot there and back, plus 1 work hour of scanning at the destination", len);
            StringAssert.Contains("about 2 min", len);
            StringAssert.DoesNotContain("weeks", len);
            StringAssert.DoesNotContain("days", len);
            StringAssert.Contains(len, text);
            StringAssert.DoesNotContain("(3 days)", text);
        }

        static (GameObject go, MainGameSurveyMission m, MainGameSurveyMission.FootPlan p) Team(int tiles)
        {
            var go = new GameObject("SurveyBreakTest");
            var m = go.AddComponent<MainGameSurveyMission>();
            var p = StraightPlan(tiles);
            m.DebugBeginOnPlan(p);
            return (go, m, p);
        }

        [Test]
        public void OffDuty_MidScan_TeamWalksBackAboard_AndTheMissionClockWaits()
        {
            var (go, m, p) = Team(3);
            try
            {
                m.TickTeam(p.ArriveAt[2] + 600f, false); // 10 minutes into the scan at the destination
                Assert.AreEqual(MainGameSurveyMission.FootPhase.Scanning, m.CurrentPhase(out _));
                float doneBefore = m.DaysElapsed;
                Assert.IsTrue(m.TryGetSurveyorPose(0, out Vector3 spot, out bool scanning, out _));
                Assert.IsTrue(scanning);

                m.TickTeam(5f, true); // the break starts: they head for the door
                Assert.IsTrue(m.TeamOnBreak);
                Assert.IsFalse(m.TeamAboard);
                Assert.IsTrue(m.TryGetSurveyorPose(0, out Vector3 walking, out scanning, out _));
                Assert.IsFalse(scanning, "not standing and scanning on the dirt");
                Assert.Less(walking.x, 3f * Hex, "already heading back toward the ship");
                Assert.Greater(walking.x, 0f);

                m.TickTeam(3f * Hex / MainGameSurveyMission.WalkSpeed + 5f, true); // long enough to reach the door
                Assert.IsTrue(m.TeamAboard, "aboard for the rest of the break");
                Assert.IsTrue(m.TryGetSurveyorPose(1, out Vector3 aboard, out scanning, out _));
                Assert.AreEqual(0f, aboard.x, 0.4f, "at the ship door");
                m.TickTeam(3600f, true); // the whole break passes
                Assert.IsTrue(m.TeamAboard);
                Assert.AreEqual(MainGameSurveyMission.FootPhase.Scanning, m.CurrentPhase(out _), "the scan did not run off duty");
                Assert.AreEqual(doneBefore, m.DaysElapsed, 1e-6f);
                Assert.IsTrue(m.IsSearching);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void BackOnDuty_TeamWalksBackOut_ThenTheScanResumesWhereItStopped()
        {
            var (go, m, p) = Team(3);
            try
            {
                m.TickTeam(p.ArriveAt[2] + 600f, false);
                m.TickTeam(1f, true);
                m.TickTeam(200f, true);
                Assert.IsTrue(m.TeamAboard);

                m.TickTeam(1f, false); // work starts again: out the door
                Assert.IsTrue(m.TeamOnBreak);
                Assert.IsFalse(m.TeamAboard);
                float before = m.DaysElapsed;
                m.TickTeam(10f, false);
                Assert.AreEqual(before, m.DaysElapsed, 1e-6f, "the walk back out is not scan time");
                m.TickTeam(MainGameSurveyMission.SurveyLiftExitSeconds + 3f * Hex / MainGameSurveyMission.WalkSpeed + 5f, false); // PK 42A follow-up: plus the lift ride down
                Assert.IsFalse(m.TeamOnBreak, "back at the survey spot");
                Assert.IsTrue(m.TryGetSurveyorPose(0, out Vector3 spot, out bool scanning, out _));
                Assert.IsTrue(scanning);
                Assert.AreEqual(3f * Hex, spot.x, 0.4f);

                m.TickTeam(1800f, false); // another half hour on the scan
                Assert.AreEqual(MainGameSurveyMission.FootPhase.Scanning, m.CurrentPhase(out _));
                m.TickTeam(1195f, false);
                Assert.AreEqual(MainGameSurveyMission.FootPhase.Scanning, m.CurrentPhase(out _), "600 + 1800 + 1195 s: not an hour yet");
                m.TickTeam(10f, false);
                Assert.AreEqual(MainGameSurveyMission.FootPhase.WalkingHome, m.CurrentPhase(out _), "1 h in total, split over the break");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void OffDuty_WhileWalkingOut_TurnsBack_AndOnTheWayHomeFinishesTheWalk()
        {
            var (go, m, p) = Team(3);
            try
            {
                m.TickTeam(p.ArriveAt[1] * 0.9f, false);
                Assert.AreEqual(MainGameSurveyMission.FootPhase.WalkingOut, m.CurrentPhase(out _));
                Assert.IsTrue(m.TryGetSurveyorPose(0, out Vector3 out1, out _, out _));
                m.TickTeam(2f, true);
                Assert.IsTrue(m.TeamOnBreak);
                Assert.IsTrue(m.TryGetSurveyorPose(0, out Vector3 turned, out _, out _));
                Assert.Less(turned.x, out1.x, "turned round for the ship");
                m.TickTeam(1f, false); // work starts while still walking in: straight back out to where they were
                Assert.IsTrue(m.TeamOnBreak);
                m.TickTeam(120f, false);
                Assert.IsFalse(m.TeamOnBreak);
            }
            finally { Object.DestroyImmediate(go); }

            var (go2, m2, p2) = Team(3);
            try
            {
                m2.TickTeam(p2.ScanEndAt[2] + 5f, false);
                Assert.AreEqual(MainGameSurveyMission.FootPhase.WalkingHome, m2.CurrentPhase(out _));
                m2.TickTeam(5f, true); // the break starts on the way home: they keep walking, no turning round
                Assert.IsFalse(m2.TeamOnBreak);
                m2.TickTeam(p2.HomeAt - p2.ScanEndAt[2], true);
                Assert.IsFalse(m2.IsSearching, "home and done, even off duty");
            }
            finally { Object.DestroyImmediate(go2); }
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

        // ── Brian t495u (2026-12-12): airlock exit, walk round the hull (never under it), autonomous surveyors ──

        static GameObject MakeShip(out Transform cp)
        {
            var go = new GameObject("CP");
            go.transform.localScale = Vector3.one * 1.42f;
            var site = new GameObject("Site Mesh");
            site.transform.SetParent(go.transform, false);
            site.AddComponent<MeshFilter>().sharedMesh = GameDevTV.RTS.Units.StarshipCommandPostMesh.Mesh;
            cp = go.transform;
            return go;
        }

        static bool Hull(Transform cp, Vector3 p, float margin) =>
            GameDevTV.RTS.Units.StarshipCommandPostMesh.InsideHull(cp, p, margin);

        static bool StraightHitsHull(Transform cp, Vector3 a, Vector3 b)
        {
            for (int i = 0; i <= 200; i++)
                if (Hull(cp, Vector3.Lerp(a, b, i / 200f), 0.12f)) return true;
            return false;
        }

        static MainGameSurveyMission.RouteFn ShipRouter(Transform cp) =>
            (a, b, via) => GameDevTV.RTS.Units.StarshipCommandPostMesh.RouteAroundHull(cp, a, b, via);

        [Test]
        public void HullClearance_WalkFromTheAirlock_NeverEntersTheHull_InAnyDirection()
        {
            var go = MakeShip(out Transform cp);
            try
            {
                Vector3 door = GameDevTV.RTS.Units.StarshipCommandPostMesh.DoorSpot(cp, 0);
                door.y = 0f;
                Assert.IsFalse(Hull(cp, door, 0.12f), "the airlock door spot is outside the hull");
                var dests = new List<Vector3>();
                for (int deg = 0; deg < 360; deg += 15)
                    dests.Add(door + new Vector3(Mathf.Cos(deg * Mathf.Deg2Rad), 0f, Mathf.Sin(deg * Mathf.Deg2Rad)) * (5f * Hex));
                // straight behind the hull: the far side of the ship from the door
                dests.Add(new Vector3(door.x, 0f, -door.z + Mathf.Sign(-door.z) * 1.5f));
                dests.Add(new Vector3(door.x - 8f, 0f, -door.z * 3f));
                int tested = 0, detours = 0;
                foreach (var dest in dests)
                {
                    if (Hull(cp, dest, 0.5f)) continue;
                    tested++;
                    bool straightHits = StraightHitsHull(cp, door, dest);
                    var plan = MainGameSurveyMission.BuildFootPlan(door, new List<Vector3> { dest },
                        MainGameSurveyMission.WalkSpeed, MainGameSurveyMission.ScanSeconds, ShipRouter(cp));
                    if (straightHits)
                    {
                        detours++;
                        Assert.Greater(plan.Legs[0].Length, 2, "a walk across the ship gets clearance waypoints round the hull");
                        Assert.Greater(plan.HomeLeg.Length, 2, "and so does the walk home");
                    }
                    for (float t = 0f; t <= plan.HomeAt; t += 1f)
                    {
                        MainGameSurveyMission.PoseAt(plan, t, out Vector3 pos, out _, out _, out _);
                        Assert.IsFalse(Hull(cp, pos, 0.12f), "walker at t=" + t + " toward " + dest + " is under the hull");
                    }
                }
                Assert.Greater(tested, 12);
                Assert.Greater(detours, 3, "several compass directions need the detour (incl. straight behind the hull)");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void HullClearance_BreakWalks_AndBothSurveyors_StayVisibleOutsideTheHull()
        {
            var go = MakeShip(out Transform cp);
            var mgo = new GameObject("SurveyHullBreakTest");
            try
            {
                Vector3 door = GameDevTV.RTS.Units.StarshipCommandPostMesh.DoorSpot(cp, 0);
                door.y = 0f;
                var dest = new Vector3(door.x, 0f, -door.z + Mathf.Sign(-door.z) * 3f * Hex); // the far side of the ship
                Assert.IsTrue(StraightHitsHull(cp, door, dest), "worst case: the straight line runs under the ship");
                var m = mgo.AddComponent<MainGameSurveyMission>();
                var plan = MainGameSurveyMission.BuildFootPlan(door, new List<Vector3> { dest },
                    MainGameSurveyMission.WalkSpeed, MainGameSurveyMission.ScanSeconds, ShipRouter(cp));
                m.DebugBeginOnPlan(plan);
                int visibleSamples = 0;
                void Sample(string when)
                {
                    for (int lane = 0; lane < 2; lane++)
                    {
                        Assert.IsTrue(m.TryGetSurveyorPose(lane, out Vector3 p, out _, out _, out bool hidden));
                        if (hidden || m.TeamAboard) continue;
                        visibleSamples++;
                        Assert.IsFalse(Hull(cp, p, 0.12f), when + ": lane " + lane + " is under the hull at " + p);
                    }
                }
                float walk = plan.ArriveAt[0];
                for (float t = 0f; t < walk + 5f; t += 1f) { m.TickTeam(1f, false); Sample("out t=" + t); }
                m.TickTeam(900f, false);
                for (int i = 0; i < 100; i++) { m.TickTeam(1f, true); Sample("break back"); } // off duty: walk round to the door
                Assert.IsTrue(m.TeamAboard);
                for (int i = 0; i < 100; i++) { m.TickTeam(1f, false); Sample("break out"); }
                Assert.Greater(visibleSamples, 100);
            }
            finally { Object.DestroyImmediate(mgo); Object.DestroyImmediate(go); }
        }

        [Test]
        public void Surveyors_AreAutonomous_SecondStepsOutLater_AndAreNotMirroredTwins()
        {
            var (go, m, p) = Team(5);
            try
            {
                Assert.IsTrue(m.TryGetSurveyorPose(0, out _, out _, out _, out bool h0));
                Assert.IsTrue(m.TryGetSurveyorPose(1, out _, out _, out _, out bool h1));
                Assert.IsFalse(h0, "the first surveyor is out at once");
                Assert.IsTrue(h1, "the second is still inside the airlock");
                m.TickTeam(MainGameSurveyMission.SurveyorExitStagger + 0.3f, false);
                Assert.IsTrue(m.TryGetSurveyorPose(1, out _, out _, out _, out h1));
                Assert.IsFalse(h1, "then steps out behind the first");

                float latMin = 99f, latMax = -99f;
                for (float t = 5f; t < p.ArriveAt[4] - 2f; t += 3f)
                {
                    m.TickTeam(3f, false);
                    m.TryGetSurveyorPose(0, out Vector3 a, out _, out _, out _);
                    m.TryGetSurveyorPose(1, out Vector3 b, out _, out _, out _);
                    Assert.Greater(a.x - b.x, 0.3f, "the second surveyor trails the first along the route");
                    Assert.Less(a.z * b.z, 0f, "they walk either side of the route");
                    latMin = Mathf.Min(latMin, b.z - a.z);
                    latMax = Mathf.Max(latMax, b.z - a.z);
                }
                Assert.Greater(latMax - latMin, 0.05f, "the gap between them sways, it is not a rigid pair");

                m.TickTeam(p.ArriveAt[4] + 10f - m.DaysElapsed, false); // into the scan
                Assert.IsTrue(m.TryGetSurveyorPose(0, out Vector3 s0, out bool sc0, out float t0, out _));
                Assert.IsTrue(m.TryGetSurveyorPose(1, out Vector3 s1, out bool sc1, out float t1, out _));
                Assert.IsTrue(sc0 && sc1);
                Assert.Greater(t0 - t1, 0.5f, "each scan clock is its own");
                m.TickTeam(600f, false);
                m.TryGetSurveyorPose(0, out s0, out _, out _, out _);
                m.TryGetSurveyorPose(1, out s1, out _, out _, out _);
                Vector3 spot = p.Trail[4];
                float d0 = Vector3.Distance(s0, spot), d1 = Vector3.Distance(s1, spot);
                Assert.Greater(Vector3.Distance(s0, s1), 0.2f, "two scan spots round the tile");
                Assert.Greater(Mathf.Abs(d0 - d1), 0.02f, "not mirror images of each other");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void Gait_IsUniquePerColonist_AndPerSurveyLane()
        {
            for (int id = 1; id <= 40; id++)
            {
                var g = MainGameColonistDots.GaitFor(id, -1);
                Assert.That(Mathf.Abs(g.Cadence - 1f), Is.InRange(0.0599f, 0.1001f), "cadence is off by 6-10 percent");
                Assert.AreEqual(g.Cadence, MainGameColonistDots.GaitFor(id, -1).Cadence, "deterministic per ColonistId");
            }
            var a = MainGameColonistDots.GaitFor(7, 0);
            var b = MainGameColonistDots.GaitFor(8, 1);
            Assert.Less((a.Cadence - 1f) * (b.Cadence - 1f), 0f, "one surveyor quicker, one slower");
            Assert.AreNotEqual(a.SeedA, b.SeedA);
            Assert.AreNotEqual(a.Phase, b.Phase);
            Assert.Greater(Mathf.Abs(a.ScanOffset - b.ScanOffset), 3f, "scanner sweeps start at different points of the cycle");
        }

    
        // -- PK 42A follow-up (Brian t517u, 2026-12-12): the mission clock waits for the crew lift ride down --

        [Test]
        public void LiftRideDown_SurveyClockWaits_TilesDoNotRevealEarly_ThenRevealAsTheyArrive()
        {
            var (go, m, p) = Team(5);
            try
            {
                m.DebugRideLiftDown();
                float lift = MainGameSurveyMission.SurveyLiftExitSeconds;
                Assert.Greater(lift, 10f, "hatch, bridge, ride down and step off take well over 10 s");
                Assert.IsTrue(m.TeamOnLift);
                for (float t = 0f; t < lift - 0.5f; t += 0.5f) m.TickTeam(0.5f, false);
                Assert.IsTrue(m.TeamOnLift, "still riding down");
                Assert.AreEqual(0, m.ScansDone, "nothing revealed while the surveyors ride the lift");
                m.TryGetSurveyorPose(0, out Vector3 atDoor, out _, out _, out bool hidden);
                Assert.IsTrue(hidden, "still inside on the way down the lift");
                Assert.AreEqual(0f, atDoor.x, 1e-3f, "the walk has not started");

                float left = m.LiftExitLeft;
                m.TickTeam(left, false); // exactly the rest of the ride: step off onto the ground
                Assert.IsFalse(m.TeamOnLift);
                m.TickTeam(p.ArriveAt[0] - 0.1f, false);
                Assert.AreEqual(0, m.ScansDone, "walking to tile 1");
                m.TickTeam(0.2f, false);
                Assert.AreEqual(1, m.ScansDone, "tile 1 revealed as they reach it, timed from stepping off");
                m.TryGetSurveyorPose(0, out Vector3 at1, out _, out _, out hidden);
                Assert.IsFalse(hidden);
                Assert.AreEqual(Hex, at1.x, 0.3f, "the surveyor is on tile 1 when it reveals");
                m.TickTeam(p.ArriveAt[3] - p.ArriveAt[0], false);
                Assert.AreEqual(4, m.ScansDone, "tiles 2-4 reveal as they are walked past");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void LiftRideDown_BreakReturnLeg_WaitsForTheLift_ThenWalksBackToTheSpot()
        {
            var (go, m, p) = Team(3);
            try
            {
                m.DebugRideLiftDown();
                float lift = MainGameSurveyMission.SurveyLiftExitSeconds;
                m.TickTeam(lift + p.ArriveAt[2] + 600f, false);
                Assert.AreEqual(MainGameSurveyMission.FootPhase.Scanning, m.CurrentPhase(out _));
                float done = m.DaysElapsed;
                m.TickTeam(1f, true);
                m.TickTeam(300f, true);
                Assert.IsTrue(m.TeamAboard);

                m.TickTeam(1f, false); // work starts: back out through the lift
                Assert.IsTrue(m.TeamComingBack);
                m.TickTeam(lift - 2f, false);
                Assert.IsTrue(m.TeamOnLift, "riding the lift down");
                m.TryGetSurveyorPose(0, out Vector3 onLift, out _, out _, out bool hidden);
                Assert.IsTrue(hidden);
                Assert.AreEqual(0f, onLift.x, 0.4f, "still at the ship");
                m.TickTeam(2f, false);
                Assert.IsFalse(m.TeamOnLift);
                m.TickTeam(5f, false);
                m.TryGetSurveyorPose(0, out Vector3 walking, out _, out _, out hidden);
                Assert.Greater(walking.x, 0.5f, "walking back out after stepping off");
                Assert.Less(walking.x, 3f * Hex);
                m.TickTeam(3f * Hex / MainGameSurveyMission.WalkSpeed + 5f, false);
                Assert.IsFalse(m.TeamOnBreak, "back at the survey spot");
                Assert.AreEqual(done, m.DaysElapsed, 1e-5f, "the ride and walk back are not scan time");
                m.TickTeam(10f, false);
                Assert.Greater(m.DaysElapsed, done, "the scan resumes");
            }
            finally { Object.DestroyImmediate(go); }
        }

        // ── Brian t522u (2026-12-12): "They go all the way around the ship when they can go straight to the survey target." ──

        static float ViaLength(Vector3 a, Vector3 b, List<Vector3> via)
        {
            float len = 0f;
            Vector3 prev = a;
            foreach (var v in via) { len += Vector3.Distance(prev, v); prev = v; }
            return len + Vector3.Distance(prev, b);
        }

        /// <summary>Independent shortest walk round the hull: dense ring + brute-force visibility graph.</summary>
        static float BruteShortest(Transform cp, Vector3 a, Vector3 b)
        {
            Vector3 centre = cp.position; centre.y = a.y;
            var nodes = new List<Vector3> { a, b };
            const int N = 120;
            for (int i = 0; i < N; i++)
            {
                float ang = i * Mathf.PI * 2f / N;
                var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                float lo = 0f, hi = 80f;
                for (int k = 0; k < 22; k++) { float mid = (lo + hi) * 0.5f; if (Hull(cp, centre + dir * mid, 0.5f)) lo = mid; else hi = mid; }
                nodes.Add(centre + dir * (hi + 0.05f));
            }
            bool Clear(Vector3 p, Vector3 q)
            {
                int n = (int)(Vector3.Distance(p, q) / 0.4f) + 2;
                for (int i = 0; i <= n; i++) if (Hull(cp, Vector3.Lerp(p, q, i / (float)n), 0.14f)) return false;
                return true;
            }
            int cnt = nodes.Count;
            var dist = new float[cnt]; var done = new bool[cnt];
            for (int i = 0; i < cnt; i++) dist[i] = float.PositiveInfinity;
            dist[0] = 0f;
            for (int it = 0; it < cnt; it++)
            {
                int u = -1;
                for (int i = 0; i < cnt; i++) if (!done[i] && (u < 0 || dist[i] < dist[u])) u = i;
                if (u < 0 || float.IsPositiveInfinity(dist[u])) break;
                done[u] = true;
                if (u == 1) break;
                for (int v = 0; v < cnt; v++)
                {
                    if (done[v]) continue;
                    float w = Vector3.Distance(nodes[u], nodes[v]);
                    if (dist[u] + w >= dist[v] || !Clear(nodes[u], nodes[v])) continue;
                    dist[v] = dist[u] + w;
                }
            }
            return dist[1];
        }

        [Test]
        public void Route_FromTheLiftStepOffSpot_ToATargetOnTheLiftSide_IsOneStraightLeg()
        {
            var go = MakeShip(out Transform cp);
            try
            {
                Vector3 exit = GameDevTV.RTS.Units.StarshipCommandPostMesh.GroundExitSpot(cp);
                exit.y = 0f;
                Vector3 outward = exit - cp.position; outward.y = 0f; outward.Normalize();
                Vector3 side = Vector3.Cross(Vector3.up, outward);
                int tested = 0;
                foreach (float ahead in new[] { 2f, 4f, 7f })
                    foreach (float lateral in new[] { -4f, -2f, 0f, 2f, 4f })
                    {
                        Vector3 target = exit + outward * ahead + side * lateral;
                        if (StraightHitsHull(cp, exit, target)) continue; // only targets whose straight line clears the hull
                        tested++;
                        var via = new List<Vector3>();
                        GameDevTV.RTS.Units.StarshipCommandPostMesh.RouteAroundHull(cp, exit, target, via);
                        Assert.AreEqual(0, via.Count, "straight to the target, no detour: ahead " + ahead + " lateral " + lateral);
                        var plan = MainGameSurveyMission.BuildFootPlan(exit, new List<Vector3> { target },
                            MainGameSurveyMission.WalkSpeed, MainGameSurveyMission.ScanSeconds, ShipRouter(cp));
                        Assert.AreEqual(2, plan.Legs[0].Length, "a 2-point leg");
                        Assert.AreEqual(Vector3.Distance(exit, target), plan.LegLen[0], 0.01f);
                    }
                Assert.GreaterOrEqual(tested, 8);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void Route_WhenTheHullBlocks_TakesTheStrictlyShorterWayRound_NeverTheLongWay()
        {
            var go = MakeShip(out Transform cp);
            try
            {
                Vector3 exit = GameDevTV.RTS.Units.StarshipCommandPostMesh.GroundExitSpot(cp);
                exit.y = 0f;
                Vector3 centre = cp.position; centre.y = 0f;
                int blocked = 0, clear = 0;
                var rnd = new System.Random(7);
                for (int t = 0; t < 40; t++)
                {
                    float ang = (float)rnd.NextDouble() * Mathf.PI * 2f, rr = 6f + (float)rnd.NextDouble() * 20f;
                    Vector3 target = centre + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * rr;
                    if (Hull(cp, target, 0.2f)) continue;
                    var via = new List<Vector3>();
                    GameDevTV.RTS.Units.StarshipCommandPostMesh.RouteAroundHull(cp, exit, target, via);
                    float len = ViaLength(exit, target, via);
                    if (!StraightHitsHull(cp, exit, target))
                    {
                        clear++;
                        Assert.AreEqual(0, via.Count, "the straight line clears the hull, so walk it: target " + target);
                        continue;
                    }
                    blocked++;
                    Assert.Greater(via.Count, 0, "the hull blocks, so there is a detour");
                    float best = BruteShortest(cp, exit, target);
                    Assert.LessOrEqual(len, best * 1.08f + 0.3f, "detour " + len.ToString("F1") + " vs shortest " + best.ToString("F1") + " to " + target + " (ang " + (ang * Mathf.Rad2Deg).ToString("F0") + ")");
                    foreach (var v in via) Assert.IsFalse(Hull(cp, v, 0.12f), "waypoint stands clear of the hull");
                }
                Assert.GreaterOrEqual(blocked, 8);
                Assert.GreaterOrEqual(clear, 5);
            }
            finally { Object.DestroyImmediate(go); }
        }

        // ── 2026-12-16 (Brian t734u): the first survey trail starts on tiles under the Starship toward the nose / engines ──

        static MainGameSurveyMission.RouteFn SurveyRouter(Transform cp) =>
            (a, b, via) => GameDevTV.RTS.Units.StarshipCommandPostMesh.RouteAroundHullAndLift(cp, a, b, via,
                GameDevTV.RTS.Units.StarshipCommandPostMesh.RouteClearWorld + 0.4f, 0.6f);

        static MainGameSurveyMission.ClearFn SurveyClear(Transform cp) =>
            (p, toward) => GameDevTV.RTS.Units.StarshipCommandPostMesh.PushOutForSurvey(cp, p, toward,
                GameDevTV.RTS.Units.StarshipCommandPostMesh.RouteClearWorld + 0.4f);

        static bool InShipFootprint(Transform cp, Vector3 p) =>
            GameDevTV.RTS.Units.StarshipCommandPostMesh.InsideSurveyFootprint(cp, p, 0.1f);

        static void AssertRouteOutsideShip(Transform cp, Vector3[] route, string what)
        {
            for (int i = 0; i + 1 < route.Length; i++)
            {
                int n = Mathf.Max(2, Mathf.CeilToInt(Vector3.Distance(route[i], route[i + 1]) / 0.1f));
                for (int k = 0; k <= n; k++)
                {
                    Vector3 q = Vector3.Lerp(route[i], route[i + 1], k / (float)n);
                    Assert.IsFalse(InShipFootprint(cp, q), what + ": the walk clips the hull / flaps / lift at " + q + " (segment " + i + ")");
                }
            }
        }

        static float Len(Vector3[] route)
        {
            float len = 0f;
            for (int i = 0; i + 1 < route.Length; i++) { Vector3 d = route[i + 1] - route[i]; d.y = 0f; len += d.magnitude; }
            return len;
        }

        [Test]
        public void TrailUnderTheShip_TowardNoseOrEngines_WalksBesideTheShip_ByTheShorterEnd()
        {
            var go = MakeShip(out Transform cp);
            try
            {
                float tipX = GameDevTV.RTS.Units.StarshipCommandPostMesh.TipX;
                float aftX = GameDevTV.RTS.Units.StarshipCommandPostMesh.AftX;
                Vector3 exit = GameDevTV.RTS.Units.StarshipCommandPostMesh.GroundExitSpot(cp);
                exit.y = 0f;
                Vector3 P(float x, float z) => GameDevTV.RTS.Units.StarshipCommandPostMesh.SurveyTestShipPoint(cp, x, z);
                int cases = 0;
                // Trail tiles under the hull toward the nose (+x) and toward the engines (-x); targets past that end on the
                // lift side (-z), straight ahead, and on the far side (+z).
                foreach (float dir in new[] { 1f, -1f })
                    foreach (float tz in new[] { -6f, 0f, 6f })
                    {
                        float end = dir > 0f ? tipX : aftX;
                        var trail = new List<Vector3>();
                        for (int k = 1; k <= 3; k++) trail.Add(P(dir * (3f + 4.3f * k) * (dir > 0f ? 1f : 1.3f), 0f));
                        Vector3 target = P(end + dir * 8f, tz);
                        trail.Add(target);
                        string what = (dir > 0f ? "nose" : "engines") + " target z " + tz;
                        int under = 0;
                        for (int k = 0; k < 3; k++) if (InShipFootprint(cp, trail[k])) under++;
                        Assert.GreaterOrEqual(under, 2, what + ": the first trail tiles sit under the ship");
                        Assert.IsFalse(InShipFootprint(cp, target), what + ": the target is outside the ship");

                        var plan = MainGameSurveyMission.BuildFootPlan(exit, trail, MainGameSurveyMission.WalkSpeed,
                            MainGameSurveyMission.ScanSeconds, SurveyRouter(cp), SurveyClear(cp));
                        Assert.AreEqual(trail.Count, plan.Trail.Count, what + ": every trail tile is still visited / revealed");
                        for (int k = 0; k < trail.Count; k++)
                            Assert.Less(Vector3.Distance(plan.Trail[k], trail[k]), 1e-4f, what + ": trail tile centres are unchanged");

                        float walked = 0f;
                        for (int i = 0; i < plan.Legs.Count; i++)
                        {
                            AssertRouteOutsideShip(cp, plan.Legs[i], what + " leg " + i);
                            walked += Len(plan.Legs[i]);
                        }
                        AssertRouteOutsideShip(cp, plan.HomeLeg, what + " home");

                        // Shorter end: the walk out is close to the shortest way from the exit to the target round the ship,
                        // and clearly shorter than rounding the other end.
                        float shortest = BruteShortest(cp, exit, target);
                        Assert.LessOrEqual(walked, shortest * 1.2f + 1.5f, what + ": walked " + walked.ToString("F1") + " vs shortest " + shortest.ToString("F1"));
                        cases++;
                    }
                Assert.AreEqual(6, cases);
            }
            finally { Object.DestroyImmediate(go); }
        }
}
}
