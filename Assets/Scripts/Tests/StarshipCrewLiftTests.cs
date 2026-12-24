using NUnit.Framework;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK 42A (Brian t507u, 2026-12-12): the moving crew lift cage, the airlock anchors and the ride queue.</summary>
    public class StarshipCrewLiftTests
    {
        GameObject root;

        [TearDown]
        public void Cleanup()
        {
            StarshipCommandPostMesh.GroundSamplerOverride = null;
            if (root != null) Object.DestroyImmediate(root);
        }

        Transform MakeShip()
        {
            root = new GameObject("CP");
            root.transform.localScale = Vector3.one * 1.42f;
            var site = new GameObject("Site Mesh");
            site.transform.SetParent(root.transform, false);
            site.AddComponent<MeshFilter>().sharedMesh = StarshipCommandPostMesh.Mesh;
            return root.transform;
        }

        static StarshipCrewLift Lift() => new StarshipCrewLift
        {
            HatchWalkSeconds = 2f, GroundStepSeconds = 1f, TravelSeconds = 5f, DwellSeconds = 0.5f, JoinWindowSeconds = 3f
        };

        static float Run(StarshipCrewLift l, int id, float maxSeconds, float dt = 0.05f)
        {
            float t = 0f;
            while (t < maxSeconds && !l.IsDone(id)) { l.Tick(dt); t += dt; }
            return t;
        }

        [Test]
        public void Cage_IsItsOwnChild_AndMovesBetweenGroundAndBridge()
        {
            var cp = MakeShip();
            var cage = StarshipCommandPostMesh.EnsureCrewLiftCage(cp);
            Assert.IsNotNull(cage);
            Assert.AreEqual(StarshipCommandPostMesh.CrewLiftCageName, cage.name);
            Assert.AreSame(cage, StarshipCommandPostMesh.EnsureCrewLiftCage(cp), "created once");
            Assert.IsNotNull(cage.GetComponent<MeshFilter>().sharedMesh);
            Assert.AreEqual(4.3f, StarshipCommandPostMesh.CageTopY, 0.15f, "docks at the ~4.3 m airlock sill");
            StarshipCommandPostMesh.SetCrewLiftHeight(cp, 0f);
            float y0 = cage.position.y;
            StarshipCommandPostMesh.SetCrewLiftHeight(cp, 0.5f);
            float yh = cage.position.y;
            StarshipCommandPostMesh.SetCrewLiftHeight(cp, 1f);
            float y1 = cage.position.y;
            float span = (StarshipCommandPostMesh.CageTopY - StarshipCommandPostMesh.CageBottomYFor(cage.parent)) * StarshipCommandPostMesh.WorldPerMeter;
            Assert.AreEqual(span, y1 - y0, 0.02f, "rides the full tower height");
            Assert.AreEqual((y0 + y1) * 0.5f, yh, 0.02f, "smooth in between");
            Assert.AreEqual(StarshipCommandPostMesh.CageTopSpot(cp).y, y1, 0.02f, "cage floor meets the bridge at the top");
        }

        [Test]
        public void Anchors_AreOrderedInHeight_AndSitByTheTower()
        {
            var cp = MakeShip();
            float hatch = StarshipCommandPostMesh.AirlockHatchSpot(cp).y, bridge = StarshipCommandPostMesh.BridgeSpot(cp).y;
            float top = StarshipCommandPostMesh.CageTopSpot(cp).y, bottom = StarshipCommandPostMesh.CageBottomSpot(cp).y;
            float ground = StarshipCommandPostMesh.GroundExitSpot(cp).y;
            Assert.Greater(hatch, bottom + 1.5f);
            Assert.Greater(bridge, bottom + 1.5f);
            Assert.Greater(top, bottom + 1.5f);
            Assert.AreEqual(hatch, top, 0.01f);
            Assert.GreaterOrEqual(bottom, ground - 0.01f);
            Vector3 b = StarshipCommandPostMesh.CageBottomSpot(cp), t = StarshipCommandPostMesh.CageTopSpot(cp);
            Assert.AreEqual(0f, new Vector2(b.x - t.x, b.z - t.z).magnitude, 0.01f, "the cage moves straight up and down");
            Assert.IsFalse(StarshipCommandPostMesh.InsideHull(cp, StarshipCommandPostMesh.GroundExitSpot(cp), 0.12f), "ground exit is outside the hull");
            float d = Vector3.Distance(StarshipCommandPostMesh.GroundExitSpot(cp), StarshipCommandPostMesh.DoorSpot(cp, 0));
            Assert.Less(d, 1.5f, "ground exit joins the old door spot");
        }

        [Test]
        public void Exit_HatchToBridgeToRideDownToGround()
        {
            var l = Lift();
            l.Request(1, StarshipCrewLift.Way.Exit);
            l.TryGet(1, out _, out var leg, out _, out _);
            Assert.AreEqual(StarshipCrewLift.Leg.Waiting, leg, "inside the hatch while the cage rises");
            bool sawToCage = false, sawRide = false, sawOff = false;
            float t = 0f, lastPos = 0f;
            bool descending = true;
            while (!l.IsDone(1) && t < 60f)
            {
                l.Tick(0.05f); t += 0.05f;
                l.TryGet(1, out _, out leg, out _, out _);
                if (leg == StarshipCrewLift.Leg.ToCage) { sawToCage = true; Assert.AreEqual(1f, l.Pos, 1e-4f, "walks on only at the top"); Assert.IsFalse(sawRide); }
                if (leg == StarshipCrewLift.Leg.OnCage && l.Pos < 0.999f) { if (sawRide && l.Pos > lastPos + 1e-5f) descending = false; sawRide = true; lastPos = l.Pos; }
                if (leg == StarshipCrewLift.Leg.OffCage) { sawOff = true; Assert.AreEqual(0f, l.Pos, 1e-4f, "steps off at the ground"); }
            }
            Assert.IsTrue(l.IsDone(1));
            Assert.IsTrue(sawToCage && sawRide && sawOff);
            Assert.IsTrue(descending, "rides down smoothly");
            Assert.Less(t, 5f + 2f + 0.5f + 5f + 1f + 2f, "rise + walk on + dwell + ride + step off");
        }

        [Test]
        public void Enter_GroundToRideUpToHatch()
        {
            var l = Lift();
            l.Request(7, StarshipCrewLift.Way.Enter);
            bool rode = false;
            float t = 0f;
            while (!l.IsDone(7) && t < 60f)
            {
                l.Tick(0.05f); t += 0.05f;
                l.TryGet(7, out _, out var leg, out _, out _);
                if (leg == StarshipCrewLift.Leg.ToCage) Assert.AreEqual(0f, l.Pos, 1e-4f, "steps on at the ground");
                if (leg == StarshipCrewLift.Leg.OnCage && l.Pos > 0.01f && l.Pos < 0.99f) rode = true;
                if (leg == StarshipCrewLift.Leg.OffCage) Assert.AreEqual(1f, l.Pos, 1e-4f, "crosses the bridge at the top");
            }
            Assert.IsTrue(l.IsDone(7));
            Assert.IsTrue(rode);
            Assert.Less(t, 1f + 0.5f + 5f + 2f + 2f);
        }

        [Test]
        public void TwoRidersBehindEachOther_RideTogether_FifoAndNoDeadlock()
        {
            var l = Lift();
            l.Request(1, StarshipCrewLift.Way.Exit);
            l.Request(2, StarshipCrewLift.Way.Exit, 2.2f); // the second surveyor right behind
            l.Request(3, StarshipCrewLift.Way.Exit);       // a third waits for the next ride
            l.Request(4, StarshipCrewLift.Way.Enter);      // and someone boarding at the bottom
            float t = 0f;
            while ((!l.IsDone(1) || !l.IsDone(2) || !l.IsDone(3) || !l.IsDone(4)) && t < 120f) { l.Tick(0.05f); t += 0.05f; }
            Assert.IsTrue(l.IsDone(1) && l.IsDone(2) && l.IsDone(3) && l.IsDone(4), "everyone gets where they are going");
            Assert.AreEqual(3, l.Rides, "1+2 together, then 3, then 4 (capacity 2)");
            l.TryGet(1, out _, out _, out _, out int s1);
            l.TryGet(2, out _, out _, out _, out int s2);
            Assert.AreNotEqual(s1, s2, "side by side on the cage");
        }

        [Test]
        public void TimeJump_SnapsEveryoneDone_NobodyStrandedOnTheTower()
        {
            var l = Lift();
            l.Request(1, StarshipCrewLift.Way.Exit);
            l.Request(2, StarshipCrewLift.Way.Enter);
            for (int i = 0; i < 100; i++) l.Tick(0.05f); // mid ride
            Assert.IsTrue(l.Busy);
            l.Tick(3600f); // the player jumps an hour
            Assert.IsTrue(l.IsDone(1) && l.IsDone(2));
            Assert.AreEqual(0f, l.Pos, 1e-4f, "cage parked back at the ground");
            Assert.IsFalse(l.Busy);
            l.Remove(1); l.Remove(2);
            l.Request(3, StarshipCrewLift.Way.Exit);
            Assert.Less(Run(l, 3, 60f), 20f, "the lift still works after the jump");
        }

        [Test]
        public void ChangingYourMind_RemoveMidRide_DoesNotJamTheLift()
        {
            var l = Lift();
            l.Request(1, StarshipCrewLift.Way.Exit);
            for (int i = 0; i < 40; i++) l.Tick(0.05f);
            l.Remove(1);
            l.Request(2, StarshipCrewLift.Way.Enter);
            Assert.Less(Run(l, 2, 60f), 25f);
        }
    
        // -- PK 42A follow-up (Brian t517u): ExitDownSeconds is the simulation's single source for the ride down --

        static float MeasureExit(StarshipCrewLift l, int id)
        {
            float t = 0f;
            while (!l.IsDone(id) && t < 120f) { l.Tick(0.01f); t += 0.01f; }
            return t;
        }

        [Test]
        public void ExitDownSeconds_MatchesTheSimulatedRideDown_SoloAndSurveyPair()
        {
            var solo = new StarshipCrewLift();
            solo.Request(1, StarshipCrewLift.Way.Exit);
            Assert.AreEqual(solo.ExitDownSeconds(1), MeasureExit(solo, 1), 0.05f, "one colonist leaving the parked lift");
            Assert.AreEqual(15.6f, solo.ExitDownSeconds(1), 1e-3f, "5.2 up + 2.4 hatch/bridge + 0.6 + 5.2 down + 0.6 + 1.6 step off");

            var pair = new StarshipCrewLift();
            pair.Request(1, StarshipCrewLift.Way.Exit);
            pair.Request(2, StarshipCrewLift.Way.Exit, MainGameSurveyMission.SurveyorExitStagger);
            float t1 = 0f, t2 = 0f, t = 0f;
            while ((!pair.IsDone(1) || !pair.IsDone(2)) && t < 120f)
            {
                pair.Tick(0.01f); t += 0.01f;
                if (t1 == 0f && pair.IsDone(1)) t1 = t;
                if (t2 == 0f && pair.IsDone(2)) t2 = t;
            }
            Assert.AreEqual(1, pair.Rides, "both surveyors share one ride");
            Assert.AreEqual(pair.ExitDownSeconds(2, MainGameSurveyMission.SurveyorExitStagger), t2, 0.05f, "both on the ground");
            Assert.AreEqual(MainGameSurveyMission.SurveyLiftExitSeconds, t2, 0.05f, "the survey clock uses this same length");
            Assert.Greater(t2, t1);
        }

        // ── Brian t522u (2026-12-12): "The elevator goes underground. It doesn't stop." ──

        static float GroundUnderCage(Transform cage, out float maxG)
        {
            maxG = float.NegativeInfinity;
            float h = 0.8f * StarshipCommandPostMesh.MeterToLocal; // the cage footprint half-width (local units)
            foreach (var d in new[] { new Vector3(0, 0, 0), new Vector3(-h, 0, -h), new Vector3(h, 0, -h), new Vector3(-h, 0, h), new Vector3(h, 0, h) })
            {
                Vector3 w = cage.TransformPoint(d);
                maxG = Mathf.Max(maxG, StarshipCommandPostMesh.GroundSamplerOverride(w));
            }
            return maxG;
        }

        [Test]
        public void Cage_DockedAtTheGround_SitsOnTheRaisedSurface_AndNeverSinksUnderground()
        {
            // The ship tilts only along its axis, so the terrain across the tower can stand well above the frame's fixed y = 0.1 plane.
            StarshipCommandPostMesh.GroundSamplerOverride = w => 0.30f + 0.12f * Mathf.Sin(w.x * 1.7f) + 0.10f * Mathf.Cos(w.z * 2.3f);
            var cp = MakeShip();
            var cage = StarshipCommandPostMesh.EnsureCrewLiftCage(cp);
            var l = Lift();
            float parked = float.NaN, minClear = float.PositiveInfinity;
            void Frame()
            {
                StarshipCommandPostMesh.SetCrewLiftHeight(cp, l.Pos);
                GroundUnderCage(cage, out float g);
                minClear = Mathf.Min(minClear, cage.position.y - g);
                Assert.GreaterOrEqual(l.Pos, 0f);
                Assert.LessOrEqual(l.Pos, 1f);
            }
            Frame();
            parked = cage.position.y;
            GroundUnderCage(cage, out float gPark);
            Assert.GreaterOrEqual(parked, gPark, "parked on the surface, not under it");
            Assert.Less(parked - gPark, 0.4f, "and not floating above it either");
            // full descent, idle hold and ascent, over thousands of frames
            for (int ride = 0; ride < 3; ride++)
            {
                l.Request(10 + ride, StarshipCrewLift.Way.Exit);
                for (int i = 0; i < 2000 && !l.IsDone(10 + ride); i++) { l.Tick(0.05f); Frame(); }
                Assert.IsTrue(l.IsDone(10 + ride));
                l.Remove(10 + ride);
                l.Request(20 + ride, StarshipCrewLift.Way.Enter);
                for (int i = 0; i < 2000 && !l.IsDone(20 + ride); i++) { l.Tick(0.05f); Frame(); }
                Assert.IsTrue(l.IsDone(20 + ride));
                l.Remove(20 + ride);
            }
            for (int i = 0; i < 5000; i++) { l.Tick(0.05f); Frame(); } // idle hold: nothing creeps
            Assert.AreEqual(0f, l.Pos, 1e-4f, "parked at the ground when nobody is riding");
            Assert.AreEqual(parked, cage.position.y, 0.001f, "stops dead at the same ground dock every time");
            Assert.GreaterOrEqual(minClear, 0f, "the cage floor never went below the terrain under it");
            // rider spots at the ground are on the surface too
            Assert.GreaterOrEqual(StarshipCommandPostMesh.CageFloorSpot(cp, 0f, 0).y, gPark - 0.02f);
            Assert.GreaterOrEqual(StarshipCommandPostMesh.CageBottomSpot(cp).y, gPark - 0.02f);
            // and the top dock still meets the bridge
            StarshipCommandPostMesh.SetCrewLiftHeight(cp, 1f);
            Assert.AreEqual(StarshipCommandPostMesh.CageTopSpot(cp).y, cage.position.y, 0.02f);
        }

        [Test]
        public void Cage_OnLowGround_StillDocksOnTheSurface_NotFloatingFarAbove()
        {
            StarshipCommandPostMesh.GroundSamplerOverride = w => -0.5f;
            var cp = MakeShip();
            var cage = StarshipCommandPostMesh.EnsureCrewLiftCage(cp);
            StarshipCommandPostMesh.SetCrewLiftHeight(cp, 0f);
            GroundUnderCage(cage, out float g);
            Assert.GreaterOrEqual(cage.position.y, g);
            Assert.Less(cage.position.y - g, 0.4f);
        }
    }
}
