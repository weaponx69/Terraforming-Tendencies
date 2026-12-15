using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using GameDevTV.RTS.MainGame;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK t607u: expanded research tree (starting values 2026-12-15).</summary>
    public class MainGameResearchTreeTests
    {
        static readonly int Thaw = MainGameWorksData.GoalIndex("thaw");

        static MainGameColony ChapterColonyBeforeThaw()
        {
            var c = MainGameColony.CreateLanding();
            c.SetDistanceFn((a, b) => a == b ? 0 : 1);
            c.DebugPlaceComplete(1, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(2, MainGameBuildingId.Aquifer);
            c.DebugPlaceComplete(3, MainGameBuildingId.Solar);
            c.DebugSetIce(40);
            c.DebugSetProgress(MainGameData.MainGameSteps, 20);
            c.BeginTerraformChapter();
            c.DebugSetTerraformMilestone(Thaw);
            c.AddStock(MainGameResourceId.Minerals, 100);
            return c;
        }

        [Test]
        public void Tree_HasEveryApprovedBranchNode_WithValidPointsAndPrereqs()
        {
            var names = MainGameTechTree.Nodes.Select(n => n.Name).ToList();
            foreach (var want in new[]
            {
                "Water Recycling", "Algae Food", "Iron from Regolith", "Steel and Glass", "Local Solar Panels",
                "3D-Printed Parts", "Machine Shop", "Electronics", "Medicine",
                "Ground Survey", "Piled Foundations", "Tracked Vehicles", "Levees", "Habitat Relocation",
                "Greenhouse Gas Factories", "8.8 m Atmospheric Processor", "Microbe Seeding", "Outdoor Crops",
                "Mars-Born Training", "Medical Bay", "Self-Sustaining Population",
            })
                Assert.Contains(want, names, want);
            var ids = new HashSet<MainGameResearchId>();
            foreach (var n in MainGameTechTree.Nodes)
            {
                Assert.IsTrue(ids.Add(n.Id), "duplicate " + n.Id);
                Assert.Greater(n.Points, 0, n.Name);
                foreach (var p in n.AnyOf) Assert.IsNotNull(MainGameTechTree.Get(p), n.Name + " prereq " + p);
            }
        }

        [Test]
        public void PlannedNodes_NeverStart_EvenWithPrereqsDone()
        {
            var r = new MainGameResearch();
            foreach (var n in MainGameTechTree.Nodes) foreach (var p in n.AnyOf) r.Grant(p);
            foreach (var n in MainGameTechTree.Nodes.Where(n => n.IsPlanned))
            {
                if (r.IsUnlocked(n.Id)) continue;
                Assert.IsNotNull(r.WhyCannotBegin(n.Id), n.Name);
                Assert.IsFalse(r.TryBegin(n.Id, out _), n.Name);
                StringAssert.StartsWith("PLANNED", r.NodeLine(n.Id, out int state));
                Assert.AreEqual(4, state);
            }
        }

        [Test]
        public void GroundSurvey_WarnsBeforeTheThaw_PiledFoundations_LetsYouPileEarly()
        {
            var c = ChapterColonyBeforeThaw();
            Assert.IsFalse(c.GroundThawed);
            Assert.AreEqual("", c.ThawMenuInfo(3));
            c.Research.Grant(MainGameResearchId.GroundSurvey);
            StringAssert.Contains("Ground survey", c.ThawMenuInfo(3));
            StringAssert.Contains("UNSAFE", c.ThawMenuInfo(2)); // drill
            Assert.IsFalse(c.CanPileFoundation(3, out string why));
            StringAssert.Contains("Piled Foundations", why);
            c.Research.Grant(MainGameResearchId.PiledFoundations);
            Assert.IsTrue(c.TryPileFoundation(3, out _));
            Assert.IsTrue(c.Board.At(3).Piled);
            StringAssert.Contains("stay put", c.ThawMenuInfo(3));
        }

        [Test]
        public void PrintedParts_ClearsSpareParts_OnlyWithARegolithProcessor()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.Research.Grant(MainGameResearchId.PrintedParts);
            Assert.IsTrue(MainGameEarthDependence.StillNeedsEarth(c, EarthSupplyNeed.SpareParts));
            c.DebugPlaceComplete(7, MainGameBuildingId.RegolithProcessor);
            Assert.IsFalse(MainGameEarthDependence.StillNeedsEarth(c, EarthSupplyNeed.SpareParts));
        }

        [Test]
        public void SpareParts_StillEarth_WithoutPrintedParts()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.DebugPlaceComplete(7, MainGameBuildingId.RegolithProcessor);
            c.DebugPlaceComplete(8, MainGameBuildingId.ScienceLab);
            Assert.IsTrue(MainGameEarthDependence.StillNeedsEarth(c, EarthSupplyNeed.SpareParts));
        }
    }
}
