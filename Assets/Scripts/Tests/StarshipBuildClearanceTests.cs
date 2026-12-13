using System.Collections.Generic;
using NUnit.Framework;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>Brian t549u: new buildings (and their construction scaffolding) may not be placed where they would clip the Starship.</summary>
    public class StarshipBuildClearanceTests
    {
        GameObject root;
        const float m = StarshipCommandPostMesh.WorldPerMeter;

        [TearDown]
        public void Cleanup()
        {
            if (root != null) Object.DestroyImmediate(root);
        }

        // Same rig as StarshipCommandPostTests: root scale 1.42, ship mesh on "Site Mesh", no yaw.
        // The mesh is turned 180 degrees, so ship +X (nose) points to world -X and ship +Z to world -Z.
        Transform MakeShip()
        {
            root = new GameObject("CP");
            root.transform.localScale = Vector3.one * 1.42f;
            var site = new GameObject("Site Mesh");
            site.transform.SetParent(root.transform, false);
            site.AddComponent<MeshFilter>().sharedMesh = StarshipCommandPostMesh.Mesh;
            return root.transform;
        }

        static Vector3 At(float shipX, float shipZ) => new Vector3(-shipX * m, 0f, -shipZ * m);

        [Test]
        public void ClearanceSquare_CoversScaffoldAndWidestBuilding_PlusMargin()
        {
            Assert.GreaterOrEqual(StarshipCommandPostMesh.BuildHalfExtentWorld,
                Mathf.Max(StarshipCommandPostMesh.ScaffoldHalfExtentWorld, StarshipCommandPostMesh.WidestBuildingHalfExtentWorld)
                + StarshipCommandPostMesh.BuildClearanceMarginWorld - 1e-4f);
            Assert.Greater(StarshipCommandPostMesh.BuildClearanceMarginWorld, 0f);
        }

        [Test]
        public void Placement_Blocked_BesideMidHull()
        {
            var cp = MakeShip();
            // Neighbour hex beside the barrel: centre 9.4 m off the axis, outside the hull tiles, scaffold reached the airbags.
            Assert.IsFalse(StarshipCommandPostMesh.InsideHull(cp, At(-5.5f, -9.4f), StarshipCommandPostMesh.HullBlockMarginWorld));
            Assert.IsTrue(StarshipCommandPostMesh.BuildSquareOverlapsShip(cp, At(-5.5f, -9.4f)));
            Assert.IsTrue(StarshipCommandPostMesh.BuildSquareOverlapsShip(cp, At(5.3f, 9.4f)));
        }

        [Test]
        public void Placement_Blocked_OnLiftSide()
        {
            var cp = MakeShip();
            // Crew lift tower is on the -Z side by the airlock (x ~ 0).
            Assert.IsTrue(StarshipCommandPostMesh.BuildSquareOverlapsShip(cp, At(0f, -9.4f)) ||
                          StarshipCommandPostMesh.BuildSquareOverlapsShip(cp, At(-0.1f, -9.4f)));
            Assert.IsTrue(StarshipCommandPostMesh.BuildSquareOverlapsShip(cp, At(0f, -11f)));
        }

        [Test]
        public void Placement_Blocked_NearNose()
        {
            var cp = MakeShip();
            Assert.IsTrue(StarshipCommandPostMesh.BuildSquareOverlapsShip(cp, At(26.8f, -9.4f)), "hex beside the nosecone");
            Assert.IsTrue(StarshipCommandPostMesh.BuildSquareOverlapsShip(cp, At(26.5f, 0f)), "just past the nose tip, on the axis");
        }

        [Test]
        public void Placement_Blocked_NearAft()
        {
            var cp = MakeShip();
            Assert.IsTrue(StarshipCommandPostMesh.BuildSquareOverlapsShip(cp, At(-32.4f, 0f)), "just behind the engines");
            Assert.IsTrue(StarshipCommandPostMesh.BuildSquareOverlapsShip(cp, At(-27f, -9.4f)), "beside the aft flaps / airbags");
        }

        [Test]
        public void Placement_Allowed_OutsideClearanceZone()
        {
            var cp = MakeShip();
            Assert.IsFalse(StarshipCommandPostMesh.BuildSquareOverlapsShip(cp, At(-0.1f, -18.8f)), "two hex rows off the crew side");
            Assert.IsFalse(StarshipCommandPostMesh.BuildSquareOverlapsShip(cp, At(-5.5f, 18.7f)), "two hex rows off the far side");
            Assert.IsFalse(StarshipCommandPostMesh.BuildSquareOverlapsShip(cp, At(32.2f, 0f)), "well past the nose");
            Assert.IsFalse(StarshipCommandPostMesh.BuildSquareOverlapsShip(cp, At(-40f, 0f)), "well behind the engines");
            Assert.IsFalse(StarshipCommandPostMesh.BuildSquareOverlapsShip(cp, At(60f, 40f)), "far away");
        }

        [Test]
        public void Placement_OutsideZone_KeepsScaffoldClearOfShip()
        {
            var cp = MakeShip();
            // Every allowed spot: the scaffold square (plus margin) corners stay outside the visual footprint.
            float h = StarshipCommandPostMesh.ScaffoldHalfExtentWorld + StarshipCommandPostMesh.BuildClearanceMarginWorld;
            for (float x = -45f; x <= 40f; x += 1.3f)
                for (float z = -30f; z <= 30f; z += 1.1f)
                {
                    var w = At(x, z);
                    if (StarshipCommandPostMesh.BuildSquareOverlapsShip(cp, w)) continue;
                    foreach (float sx in new[] { -h, h })
                        foreach (float sz in new[] { -h, h })
                            Assert.IsFalse(StarshipCommandPostMesh.InsideVisualFootprint(cp, w + new Vector3(sx, 0f, sz), 0f),
                                $"allowed spot ({x},{z}) has a scaffold corner on the ship");
                }
        }

        [Test]
        public void Colony_Preview_RefusesClearanceTile_WithReason_AndLeavesExistingSitesAlone()
        {
            var colony = MainGameColony.CreateLanding();
            int tile = colony.Board.Tiles.Count - 1;
            int other = colony.Board.Tiles.Count - 2;
            colony.StarshipClearanceBlocked = i => i == tile;
            bool ok = colony.Preview(tile, MainGameBuildingId.Habitat, out string reason);
            Assert.IsFalse(ok);
            Assert.AreEqual(MainGameColony.StarshipClearanceReason, reason);
            Assert.IsFalse(colony.TryPlace(tile, MainGameBuildingId.Habitat, out _));
            colony.Preview(other, MainGameBuildingId.Habitat, out reason);
            Assert.AreNotEqual(MainGameColony.StarshipClearanceReason, reason, "other tiles are not clearance-blocked");

            // A building already standing on a clearance tile (old save) is not removed or altered.
            colony.Board.At(tile).Building = MainGameBuildingId.Habitat;
            colony.Preview(other, MainGameBuildingId.Habitat, out _);
            Assert.AreEqual(MainGameBuildingId.Habitat, colony.Board.At(tile).Building);
            colony.StarshipClearanceBlocked = null;
        }
    }
}
