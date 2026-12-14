using System.Collections.Generic;
using NUnit.Framework;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>t73s409 / t74u: the Starship Command Post blocks the tiles under its hull, and the seated ship does not sit on a deposit.</summary>
    public class StarshipCommandPostTests
    {
        GameObject root;

        [TearDown]
        public void Cleanup()
        {
            StarshipCommandPostMesh.GroundSamplerOverride = null;
            if (root != null) Object.DestroyImmediate(root);
        }

        // A Command Post root at the real scale with the ship mesh on a "Site Mesh" child, no yaw / tilt:
        // the airlock pivot is the origin and the ship's +X (nose) points to world -X (the mesh is turned 180 degrees).
        Transform MakeShip()
        {
            root = new GameObject("CP");
            root.transform.localScale = Vector3.one * 1.42f;
            var site = new GameObject("Site Mesh");
            site.transform.SetParent(root.transform, false);
            site.AddComponent<MeshFilter>().sharedMesh = StarshipCommandPostMesh.Mesh;
            return root.transform;
        }

        [Test]
        public void CommandPost_BlocksHullTiles_PreviewRefusesWithAReason()
        {
            var colony = MainGameColony.CreateLanding();
            int tile = colony.Board.Tiles.Count - 1;
            Assert.AreEqual(MainGameBuildingId.None, colony.Board.At(tile).Building);
            colony.HullBlocked = i => i == tile;
            bool ok = colony.Preview(tile, MainGameBuildingId.Habitat, out string reason);
            Assert.IsFalse(ok);
            Assert.AreEqual("The Starship Command Post is here.", reason);
            colony.HullBlocked = null;
            colony.Preview(tile, MainGameBuildingId.Habitat, out reason);
            Assert.AreNotEqual("The Starship Command Post is here.", reason, "without the hook the tile is not hull-blocked");
        }

        [Test]
        public void Hull_InsideHull_MatchesTheTrueScaleFootprint()
        {
            var cp = MakeShip();
            const float m = StarshipCommandPostMesh.WorldPerMeter;
            Assert.IsTrue(StarshipCommandPostMesh.InsideHull(cp, new Vector3(-10f * m, 0f, 0f), 0f), "10 m up the ship from the airlock");
            Assert.IsTrue(StarshipCommandPostMesh.InsideHull(cp, new Vector3(0f, 0f, 3f * m), 0f), "3 m to the side of the axis");
            Assert.IsFalse(StarshipCommandPostMesh.InsideHull(cp, new Vector3(0f, 0f, 7f * m), 0f), "7 m to the side is outside a 9 m hull");
            Assert.IsFalse(StarshipCommandPostMesh.InsideHull(cp, new Vector3(+35f * m, 0f, 0f), 0f), "past the engines");
            Assert.IsFalse(StarshipCommandPostMesh.InsideHull(cp, new Vector3(-30f * m, 0f, 0f), 0f), "past the nose tip (21 m)");
            Assert.IsTrue(StarshipCommandPostMesh.InsideHull(cp, new Vector3(0f, 0f, 7f * m), 3f * m), "a margin widens the footprint");
        }

        [Test]
        public void Hull_IsFiftyMetresLongAndNineAcross()
        {
            Assert.AreEqual(50f, StarshipCommandPostMesh.Length, 0.01f);
            Assert.AreEqual(9f, StarshipCommandPostMesh.Radius * 2f, 0.01f);
            var b = StarshipCommandPostMesh.Mesh.bounds;
            Assert.GreaterOrEqual(b.size.x / StarshipCommandPostMesh.MeterToLocal, 50f);
        }

        [Test]
        public void VisualHalfWidth_IncludesFlapsLiftAndAirbags()
        {
            // Mid-barrel hull is 4.5 m; aft flaps add 4.2 m; airbags reach ~6.9 m between the flap sets.
            Assert.Greater(StarshipCommandPostMesh.VisualHalfWidth(StarshipCommandPostMesh.AftX + 6f), 8.0f);
            Assert.Greater(StarshipCommandPostMesh.VisualHalfWidth(0f), 6.5f);
            Assert.Greater(StarshipCommandPostMesh.VisualHalfWidth(0f), StarshipCommandPostMesh.RadiusAt(0f));
        }

        [Test]
        public void Hull_SeatNeverSitsOnADeposit()
        {
            var deposits = new HashSet<Vector2Int>();
            var footprint = new HashSet<Vector2Int>();
            int layouts = 0, cleared = 0, nudged = 0, unavoidable = 0;
            string firstFail = null;
            // A spread of landing cells, the same region the landing-layout tests use.
            for (int x = 300; x < 340; x += 4)
            for (int y = 100; y < 140; y += 4)
            {
                var cp = new Vector2Int(x, y);
                var outer = Random.state;
                LandingSiteResourceLayout layout;
                try { layout = LandingSiteResourceLayout.Create(cp); }
                finally { Random.state = outer; }
                deposits.Clear();
                deposits.Add(layout.IcePrimary);
                deposits.Add(layout.IceSecondary);
                if (layout.MineralVein != null)
                    foreach (var v in layout.MineralVein) deposits.Add(v);
                deposits.Add(layout.IronBody);
                deposits.Add(layout.GasFissure);
                deposits.Add(layout.RegolithField);
                deposits.Add(layout.FeatureCell);
                deposits.Remove(cp);
                Vector3 cpWorld = GameDevTV.RTS.Player.ColonyTileGrid.CellToWorld(cp, 0f);
                Assert.IsTrue(StarshipCommandPostMesh.TryPickClearSeat(cpWorld, deposits, out float yaw, out Vector3 offset, out int overlaps),
                    "picker must return a candidate at " + cp);
                layouts++;
                if (overlaps == 0)
                {
                    cleared++;
                    if (offset.sqrMagnitude > 1e-4f) nudged++;
                }
                else unavoidable++;
                foreach (var d in deposits)
                {
                    bool inside = StarshipCommandPostMesh.InsideVisualFootprint(cpWorld, yaw, offset,
                        GameDevTV.RTS.Player.ColonyTileGrid.CellToWorld(d, 0f), StarshipCommandPostMesh.DepositAvoidMarginWorld);
                    if (overlaps == 0 && inside)
                        firstFail ??= $"clear pick still covers deposit {d} at cmd {cp} yaw={yaw} off={offset}";
                }
                int under = 0;
                foreach (var d in deposits)
                    if (StarshipCommandPostMesh.InsideVisualFootprint(cpWorld, yaw, offset,
                        GameDevTV.RTS.Player.ColonyTileGrid.CellToWorld(d, 0f), StarshipCommandPostMesh.DepositAvoidMarginWorld))
                        under++;
                Assert.AreEqual(under, overlaps, "overlap count must match grazed deposit tiles at cmd " + cp);
            }
            Assert.IsNull(firstFail, firstFail);
            Assert.Greater(layouts, 50, "should sample many landing cells");
            Assert.AreEqual(0, unavoidable, "every sampled landing layout should have a clear yaw or in-cell nudge");
            Assert.Greater(cleared, 0);
            // nudged is recorded so a future tightening can see how often a nudge was required; it may be zero.
            Assert.GreaterOrEqual(nudged, 0);
        }

        // Brian t563u: "Why is the ship sitting on a grade? The ship should be horizontal."
        [TestCase(0.15f, 0f)]    // 8.5 degree hill along X
        [TestCase(0f, -0.2f)]    // 11 degree slope along Z
        [TestCase(0.1f, 0.1f)]   // diagonal
        public void Seat_OnSlopedTerrain_ShipIsDeadLevel_AndGroundedOnALevelPad(float sx, float sz)
        {
            StarshipCommandPostMesh.GroundSamplerOverride = w => 1f + sx * w.x + sz * w.z;
            var cp = MakeShip();
            var site = cp.Find("Site Mesh");
            StarshipCommandPostMesh.Seat(site);
            Assert.AreEqual(1f, Vector3.Dot(site.up, Vector3.up), 1e-5f, "up is world up: zero pitch and roll");
            Assert.AreEqual(0f, site.right.y, 1e-5f, "ship width axis is horizontal");
            Assert.AreEqual(0f, site.forward.y, 1e-5f, "ship length axis is horizontal");
            // Hull bottom (ship y = 0) is at or above every ground sample under the hull: nothing clips into a hillside.
            float bottom = site.position.y;
            for (float x = StarshipCommandPostMesh.AftX; x <= StarshipCommandPostMesh.NoseStartX; x += 4f)
                for (float z = -4f; z <= 4f; z += 2f)
                {
                    Vector3 w = site.TransformPoint(new Vector3(-x, 0f, -z) * StarshipCommandPostMesh.MeterToLocal);
                    Assert.LessOrEqual(StarshipCommandPostMesh.GroundSamplerOverride(w), bottom + 0.01f, "hull never buried at x=" + x + " z=" + z);
                }
            // The low end is not left floating: a level pad is built and its walkable height meets the hull's underside.
            var pad = site.Find(StarshipCommandPostMesh.LandingPadName);
            Assert.IsNotNull(pad, "sloped ground gets a level landing pad");
            Assert.IsNotNull(pad.GetComponent<MeshFilter>().sharedMesh);
            Assert.IsTrue(StarshipCommandPostMesh.LandingPadHeightAt(site.position, out float padY));
            Assert.AreEqual(bottom + StarshipCommandPostMesh.PadTopY * StarshipCommandPostMesh.WorldPerMeter, padY, 0.01f);
            // The crew lift docks on the pad, not under it.
            Assert.GreaterOrEqual(StarshipCommandPostMesh.CageBottomYFor(site), StarshipCommandPostMesh.PadTopY - 0.001f);
        }

        [Test]
        public void Seat_OnFlatGround_IsLevelAndNeedsNoPad()
        {
            StarshipCommandPostMesh.GroundSamplerOverride = w => 0.5f;
            var cp = MakeShip();
            var site = cp.Find("Site Mesh");
            StarshipCommandPostMesh.Seat(site);
            Assert.AreEqual(1f, Vector3.Dot(site.up, Vector3.up), 1e-5f);
            Assert.IsNull(site.Find(StarshipCommandPostMesh.LandingPadName));
            Assert.AreEqual(0.5f, site.position.y, 0.01f);
        }

        [Test]
        public void LandingPad_BermSkirt_IsWalkableAboveTerrain()
        {
            // Steep enough that Seat builds a berm; walkers must stand on the skirt, not under it.
            StarshipCommandPostMesh.GroundSamplerOverride = w => 1f + 0.2f * w.x;
            var cp = MakeShip();
            var site = cp.Find("Site Mesh");
            StarshipCommandPostMesh.Seat(site);
            Assert.IsNotNull(site.Find(StarshipCommandPostMesh.LandingPadName), "sloped ground builds a berm pad");
            bool found = false;
            for (float ang = 0f; ang < Mathf.PI * 2f; ang += 0.2f)
            {
                for (float r = 3f; r <= 14f; r += 0.4f)
                {
                    Vector3 p = site.position + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                    if (StarshipCommandPostMesh.InsideVisualFootprint(cp, p, 0f)) continue;
                    float terrain = StarshipCommandPostMesh.GroundSamplerOverride(p);
                    if (!StarshipCommandPostMesh.LandingPadHeightAt(p, out float padY)) continue;
                    if (padY <= terrain + 0.03f) continue;
                    Assert.Greater(padY, terrain + 0.03f, "berm skirt height is above buried terrain at " + p);
                    float stand = StarshipCommandPostMesh.PadGroundY(cp, p, terrain);
                    Assert.AreEqual(padY, stand, 1e-4f, "PadGroundY uses the berm, so feet are not under the mesh");
                    found = true;
                    break;
                }
                if (found) break;
            }
            Assert.IsTrue(found, "expected at least one berm-skirt sample outside the ship footprint");
        }
    }
}
