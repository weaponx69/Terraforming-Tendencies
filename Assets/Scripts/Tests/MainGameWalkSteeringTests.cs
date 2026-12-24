using System.Collections.Generic;
using NUnit.Framework;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK 42B: real floor, slope and obstacle sensing (MainGameWalkSteering + the footprint route).</summary>
    public class MainGameWalkSteeringTests
    {
        const float Dt = 0.05f;
        static float StepLen => MainGameWalk.WalkUnitsPerSecond * Dt;
        GameObject root;

        [TearDown]
        public void Cleanup()
        {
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

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        /// <summary>Walks a to b (through <paramref name="via"/> first); returns every frame's position.</summary>
        static List<Vector3> Walk(Vector3 a, Vector3 b, MainGameWalkSteering.GroundFn g, MainGameWalkSteering.BlockedFn hull,
            List<WalkFootprint> fps, List<Vector3> via = null, int maxSteps = 8000)
        {
            var path = new List<Vector3> { a };
            Vector3 p = a;
            int side = 1, at = 0;
            for (int i = 0; i < maxSteps; i++)
            {
                bool onVia = via != null && at < via.Count;
                Vector3 t = onVia ? via[at] : b;
                p = MainGameWalkSteering.Step(p, t, StepLen, g, hull, fps, null, ref side);
                path.Add(p);
                if (onVia && Flat(p, t) < 0.3f) at++;
                if (!onVia && Flat(p, b) < 1e-4f) break;
            }
            return path;
        }

        [Test]
        public void Walk_KeepsOneMetrePerSecond_OnOpenGround()
        {
            var path = Walk(Vector3.zero, new Vector3(4f, 0f, 0f), _ => 0f, null, null);
            Assert.Less(Flat(path[path.Count - 1], new Vector3(4f, 0f, 0f)), 1e-4f, "arrives");
            for (int i = 1; i < path.Count; i++)
                Assert.LessOrEqual(Flat(path[i], path[i - 1]), StepLen + 1e-4f, "never faster than 1 m/s");
            float seconds = (path.Count - 1) * Dt;
            Assert.AreEqual(4f / 0.4f, seconds, 0.1f, "4 units (10 m) takes 10 s at 1 m/s");
        }

        [Test]
        public void Slope_GentleGroundIsWalkedStraight()
        {
            MainGameWalkSteering.GroundFn ramp = p => p.x * 0.2f; // about 11 degrees
            var path = Walk(Vector3.zero, new Vector3(5f, 0f, 0f), ramp, null, null);
            Assert.Less(Flat(path[path.Count - 1], new Vector3(5f, 0f, 0f)), 1e-4f);
            Assert.Less((path.Count - 1) * StepLen, 5f * 1.02f, "no detour on walkable ground");
        }

        [Test]
        public void Slope_SteepMoundIsWalkedAroundNotClimbed()
        {
            var c = new Vector3(3f, 0f, 0f);
            MainGameWalkSteering.GroundFn mound = p => Mathf.Max(0f, 2f - 1.6f * Flat(p, c)); // ~58 degree sides
            var goal = new Vector3(6f, 0f, 0f);
            var path = Walk(Vector3.zero, goal, mound, null, null);
            Assert.Less(Flat(path[path.Count - 1], goal), 1e-4f, "still gets there");
            float maxH = 0f;
            foreach (var p in path) maxH = Mathf.Max(maxH, mound(p));
            Assert.Less(maxH, 0.35f, "stays on the flat round the mound instead of climbing its steep side");
            Assert.Greater(MainGameWalkSteering.Rise(mound, new Vector3(1.9f, 0f, 0f), new Vector3(2.3f, 0f, 0f)), MainGameWalkSteering.MaxRise);
        }

        [Test]
        public void Building_FinishedFootprintIsSteeredRound()
        {
            var fps = new List<WalkFootprint> { new WalkFootprint(new Vector3(3f, 0f, 0.2f), 1f, 1f) };
            var goal = new Vector3(6f, 0f, 0f);
            var path = Walk(Vector3.zero, goal, _ => 0f, null, fps);
            Assert.Less(Flat(path[path.Count - 1], goal), 1e-4f);
            foreach (var p in path) Assert.IsFalse(fps[0].Contains(p), "never walks through the building at " + p);
        }

        [Test]
        public void Building_WalkerGoingIntoItsOwnBuildingIsLetIn()
        {
            var fps = new List<WalkFootprint> { new WalkFootprint(new Vector3(3f, 0f, 0f), 1f, 1f) };
            var goal = new Vector3(3.2f, 0f, 0f);
            var path = Walk(Vector3.zero, goal, _ => 0f, null, fps);
            Assert.Less(Flat(path[path.Count - 1], goal), 1e-4f, "a colonist posted at the building still reaches their spot");
        }

        [Test]
        public void Starship_WalkerRoundsHullFlapsLiftAndAirbags()
        {
            var cp = MakeShip();
            const float m = StarshipCommandPostMesh.WorldPerMeter;
            MainGameWalkSteering.BlockedFn hull = p => StarshipCommandPostMesh.InsideVisualFootprint(cp, p, 0.1f);
            // Across the ship at the aft flaps, at the crew lift station, and up by the nose.
            float[] stations = { -(StarshipCommandPostMesh.AftX + 7f) * m, 0f, 12f * m * -1f };
            foreach (float x in stations)
            {
                var a = new Vector3(x, 0f, 11f * m);
                var b = new Vector3(x, 0f, -11f * m);
                Assert.IsFalse(hull(a)); Assert.IsFalse(hull(b));
                var via = new List<Vector3>();
                StarshipCommandPostMesh.RouteAroundHull(cp, a, b, via, StarshipCommandPostMesh.RouteClearWorld, visualFootprint: true);
                Assert.Greater(via.Count, 0, "the straight line crosses the ship, so there is a detour");
                foreach (var w in via)
                    Assert.IsFalse(StarshipCommandPostMesh.InsideVisualFootprint(cp, w, 0f), "waypoint clear of flaps / lift / airbags");
                var path = Walk(a, b, _ => 0f, hull, null, via);
                Assert.Less(Flat(path[path.Count - 1], b), 1e-4f, "gets round at station " + x);
                foreach (var p in path)
                    Assert.IsFalse(StarshipCommandPostMesh.InsideVisualFootprint(cp, p, 0f), "never under the ship at " + p);
            }
        }

        [Test]
        public void Starship_HullOnlyRouteUnchangedByDefault()
        {
            var cp = MakeShip();
            const float m = StarshipCommandPostMesh.WorldPerMeter;
            var a = new Vector3(-10f * m, 0f, 9f * m);
            var b = new Vector3(-10f * m, 0f, -9f * m);
            var via = new List<Vector3>();
            StarshipCommandPostMesh.RouteAroundHull(cp, a, b, via);
            Assert.Greater(via.Count, 0);
            foreach (var w in via) Assert.IsFalse(StarshipCommandPostMesh.InsideHull(cp, w, 0f));
        }

        [Test]
        public void Starship_DetourIsShorterThanWalkingTheLongWayAround()
        {
            var cp = MakeShip();
            const float m = StarshipCommandPostMesh.WorldPerMeter;
            // Cross just aft of the airlock: the short side should win, not a full lap of the nose.
            var a = new Vector3(0f, 0f, 10f * m);
            var b = new Vector3(0f, 0f, -10f * m);
            var via = new List<Vector3>();
            StarshipCommandPostMesh.RouteAroundHull(cp, a, b, via, StarshipCommandPostMesh.RouteClearWorld, visualFootprint: true);
            Assert.Greater(via.Count, 0, "straight line crosses the ship");
            float detour = Flat(a, via[0]);
            for (int i = 1; i < via.Count; i++) detour += Flat(via[i - 1], via[i]);
            detour += Flat(via[via.Count - 1], b);
            float longLap = 2f * (StarshipCommandPostMesh.TipX - StarshipCommandPostMesh.AftX + 12f) * m;
            Assert.Less(detour, longLap * 0.7f, "route takes the short side, not a full lap around the hull");
            Assert.Greater(detour, Flat(a, b) + 0.5f, "detour is longer than the blocked chord");
        }

        [Test]
        public void Colonists_MeetingHeadOn_SidestepWithoutClipping()
        {
            Vector3 a = Vector3.zero, b = new Vector3(6f, 0f, 0.02f);
            Vector3 pa = a, pb = b;
            int sa = 1, sb = 1;
            float minD = float.MaxValue;
            var oa = new List<Vector3>(1) { pb };
            var ob = new List<Vector3>(1) { pa };
            for (int i = 0; i < 4000; i++)
            {
                oa[0] = pb; ob[0] = pa;
                var na = MainGameWalkSteering.Step(pa, b, StepLen, _ => 0f, null, null, oa, ref sa);
                var nb = MainGameWalkSteering.Step(pb, a, StepLen, _ => 0f, null, null, ob, ref sb);
                pa = na; pb = nb;
                minD = Mathf.Min(minD, Flat(pa, pb));
                if (Flat(pa, b) < 1e-4f && Flat(pb, a) < 1e-4f) break;
            }
            Assert.Less(Flat(pa, b), 1e-4f, "A arrives");
            Assert.Less(Flat(pb, a), 1e-4f, "B arrives");
            Assert.GreaterOrEqual(minD, 2f * MainGameWalkSteering.BodyRadiusUnits, "suits never overlap while passing");
        }

        [Test]
        public void Colonists_StandingCrewmateIsWalkedAround()
        {
            var stander = new Vector3(2f, 0f, 0f);
            var others = new List<Vector3> { stander };
            Vector3 p = Vector3.zero, goal = new Vector3(4f, 0f, 0f);
            int side = 1;
            float minD = float.MaxValue;
            for (int i = 0; i < 3000 && Flat(p, goal) > 1e-4f; i++)
            {
                p = MainGameWalkSteering.Step(p, goal, StepLen, _ => 0f, null, null, others, ref side);
                minD = Mathf.Min(minD, Flat(p, stander));
            }
            Assert.Less(Flat(p, goal), 1e-4f);
            Assert.GreaterOrEqual(minD, 2f * MainGameWalkSteering.BodyRadiusUnits);
        }
    }
}

