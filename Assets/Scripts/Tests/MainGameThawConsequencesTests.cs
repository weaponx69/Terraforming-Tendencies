using System.Linq;
using NUnit.Framework;
using UnityEngine;
using GameDevTV.RTS.MainGame;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK t606u line 1153: thaw consequences (soft ground, piled foundations, the Hellas flood in the camp view).</summary>
    public class MainGameThawConsequencesTests
    {
        static readonly int Thaw = MainGameWorksData.GoalIndex("thaw");

        static MainGameColony ChapterColony(bool thawed)
        {
            var c = MainGameColony.CreateLanding();
            c.SetDistanceFn((a, b) => a == b ? 0 : 1);
            c.DebugPlaceComplete(1, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(2, MainGameBuildingId.Aquifer);
            c.DebugPlaceComplete(3, MainGameBuildingId.Solar);
            c.DebugSetIce(40);
            c.DebugSetProgress(MainGameData.MainGameSteps, 20);
            c.BeginTerraformChapter();
            c.DebugSetTerraformMilestone(thawed ? Thaw + 1 : Thaw);
            c.AddStock(MainGameResourceId.Minerals, 100);
            return c;
        }

        static int GroundBreaks(MainGameColony c) => c.Board.Tiles.Count(t => t.Broken && t.BrokenBy == (int)MainGameHazard.GroundThaw);

        [Test]
        public void BeforeTheThaw_NoWear_NoPileOffer()
        {
            var c = ChapterColony(thawed: false);
            c.DebugSetHazardRoll(() => 0.0);
            Assert.IsFalse(c.GroundThawed);
            c.EndWeek();
            Assert.AreEqual(0, GroundBreaks(c));
            Assert.AreEqual("", c.ThawMenuInfo(2));
            Assert.IsFalse(c.CanPileFoundation(2, out _));
        }

        [Test]
        public void AfterTheThaw_UnpiledBuildingShifts_ReasonShows_PilingStopsIt()
        {
            var c = ChapterColony(thawed: true);
            Assert.IsTrue(c.GroundThawed);
            c.DebugSetHazardRoll(() => 0.0);
            c.EndWeek();
            Assert.AreEqual(1, GroundBreaks(c), "one building a week at most");
            var hit = c.Board.Tiles.First(t => t.Broken && t.BrokenBy == (int)MainGameHazard.GroundThaw);
            Assert.AreNotEqual(MainGameBuildingId.CommandPost, hit.Building);
            Assert.Greater(hit.RepairLeft, 0, "existing repair mechanics fix it");
            StringAssert.Contains(MainGameThawData.Reason, c.StatsText());
            StringAssert.Contains(MainGameThawData.Reason, c.ThawMenuInfo(hit.Index));

            // Pile every building: no more wear.
            int mats = c.GetStock(MainGameResourceId.Minerals);
            int piled = 0;
            foreach (var t in c.Board.Tiles)
                if (c.CanPileFoundation(t.Index, out _) && c.TryPileFoundation(t.Index, out _)) piled++;
            Assert.Greater(piled, 0);
            Assert.AreEqual(mats - piled * MainGameThawData.PileMaterials, c.GetStock(MainGameResourceId.Minerals));
            hit.Broken = false; hit.BrokenBy = 0; hit.RepairLeft = 0;
            for (int i = 0; i < 4; i++) c.EndWeek();
            Assert.AreEqual(0, GroundBreaks(c), "piled foundations are safe on thawed ground");
            StringAssert.Contains("Piled foundation", c.ThawMenuInfo(hit.Index));
        }

        [Test]
        public void AfterTheThaw_RollAboveTheChance_NoWear()
        {
            var c = ChapterColony(thawed: true);
            c.DebugSetHazardRoll(() => MainGameThawData.WearChancePerWeek + 0.01);
            for (int i = 0; i < 3; i++) c.EndWeek();
            Assert.AreEqual(0, GroundBreaks(c));
        }

        [Test]
        public void DrillsAndPads_FlaggedUnsafe_CommandPostNeverBreaks()
        {
            var c = ChapterColony(thawed: true);
            StringAssert.Contains("UNSAFE", c.ThawMenuInfo(2));
            var cp = c.Board.Tiles.First(t => t.Building == MainGameBuildingId.CommandPost);
            StringAssert.Contains("UNSAFE", c.ThawMenuInfo(cp.Index));
            StringAssert.DoesNotContain("UNSAFE", c.ThawMenuInfo(3));
            c.DebugSetHazardRoll(() => 0.0);
            for (int i = 0; i < 6; i++) c.EndWeek();
            Assert.IsFalse(cp.Broken);
        }

        [Test]
        public void PiledFoundation_SurvivesSave_AndDemolishClearsIt()
        {
            var c = ChapterColony(thawed: true);
            Assert.IsTrue(c.TryPileFoundation(3, out _));
            var json = JsonUtility.ToJson(c.CaptureSnapshot(i => new Vector2Int(i, 0)));
            var d = MainGameColony.CreateLanding();
            d.ApplySnapshot(JsonUtility.FromJson<MainGameColonySnapshot>(json), t => t.index);
            Assert.IsTrue(d.Board.At(3).Piled);
            Assert.IsFalse(d.Board.At(2).Piled);
        }

        [Test]
        public void FloodedCampInView_BuildingsOffline_WorkStops_DrainsBack()
        {
            var c = ChapterColony(thawed: false);
            c.DebugSetActiveCampFlood(MainGameWorksData.FloodShifts);
            Assert.IsTrue(c.CampFlooded);
            Assert.IsTrue(c.OutdoorWorkPaused);
            Assert.IsTrue(c.Board.At(1).Broken);
            Assert.AreEqual((int)MainGameHazard.Flood, c.Board.At(1).BrokenBy);
            Assert.AreEqual(0, c.Board.At(1).RepairLeft, "nothing to repair: it is under water");
            var cp = c.Board.Tiles.First(t => t.Building == MainGameBuildingId.CommandPost);
            Assert.IsFalse(cp.Broken, "the Command Post keeps the crew alive");
            StringAssert.Contains("FLOODED", c.StatsText());
            for (int i = 0; i < MainGameWorksData.FloodShifts; i++) c.EndWeek();
            Assert.IsFalse(c.CampFlooded);
            Assert.IsFalse(c.Board.At(1).Broken, "back online when the water drains");
            Assert.IsFalse(c.OutdoorWorkPaused);
        }
    }
}
