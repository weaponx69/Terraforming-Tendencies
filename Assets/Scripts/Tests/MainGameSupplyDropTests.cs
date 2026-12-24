using NUnit.Framework;
using UnityEngine;
using GameDevTV.RTS.MainGame;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK Phase 2 orbital supply drops (Brian t638u): schedule, contents for EARTH needs only, stock, save/load.</summary>
    public class MainGameSupplyDropTests
    {
        [Test]
        public void Landing_StartsWithTheHold_AndTheFirstDropScheduled()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            Assert.AreEqual(MainGameSupplyDropData.FirstDropWeek, c.NextSupplyDropWeek);
            Assert.AreEqual(-1, c.LastSupplyDropWeek);
            foreach (var n in MainGameEarthDependence.AllNeeds)
                Assert.AreEqual(MainGameSupplyDropData.PerDrop(n) * MainGameSupplyDropData.StartingStockDrops, c.EarthCargo(n));
            StringAssert.Contains("EARTH CARGO", c.SupplyDropDetail());
            StringAssert.Contains("Supply drop in", c.SupplyDropComingChip());
        }

        [Test]
        public void Drop_LandsOnSchedule_WithCargoOnlyForEarthNeeds()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.DebugPlaceComplete(4, MainGameBuildingId.Solar); // power gear made locally
            Assert.IsFalse(MainGameEarthDependence.StillNeedsEarth(c, EarthSupplyNeed.PowerGear));
            int before = c.EarthCargo(EarthSupplyNeed.SpareParts);
            int gear = c.EarthCargo(EarthSupplyNeed.PowerGear);
            c.DebugSetNextSupplyDropWeek(c.Week + 1);
            int landWeek = c.Week + 1;
            var log = c.EndWeek();
            Assert.AreEqual(landWeek, c.LastSupplyDropWeek);
            Assert.AreEqual(landWeek + MainGameSupplyDropData.IntervalWeeks, c.NextSupplyDropWeek);
            Assert.AreEqual(1, c.SupplyDropsLanded);
            Assert.AreEqual(before + MainGameSupplyDropData.PerDrop(EarthSupplyNeed.SpareParts), c.EarthCargo(EarthSupplyNeed.SpareParts));
            Assert.AreEqual(gear, c.EarthCargo(EarthSupplyNeed.PowerGear));
            Assert.AreEqual(0, c.LastDropCargo(EarthSupplyNeed.PowerGear));
            Assert.IsTrue(log.Exists(l => l.StartsWith("SUPPLY DROP from Earth landed")), string.Join(" | ", log));
            Assert.IsTrue(log.Exists(l => l.Contains("Power gear")), "names the need made locally");
            Assert.AreEqual("Supply drop landed", c.SupplyDropComingChip());
        }

        [Test]
        public void SaveLoad_KeepsStockAndSchedule_OldSlotsGetDefaults()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.DebugSetNextSupplyDropWeek(c.Week + 1);
            c.EndWeek();
            var snap = JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(c.CaptureSnapshot(i => new Vector2Int(i, 0))));
            var d = MainGameColony.CreateLanding();
            d.ApplySnapshot(snap, t => t.index);
            Assert.AreEqual(c.NextSupplyDropWeek, d.NextSupplyDropWeek);
            Assert.AreEqual(c.LastSupplyDropWeek, d.LastSupplyDropWeek);
            foreach (var n in MainGameEarthDependence.AllNeeds)
            {
                Assert.AreEqual(c.EarthCargo(n), d.EarthCargo(n));
                Assert.AreEqual(c.LastDropCargo(n), d.LastDropCargo(n));
            }
            var old = JsonUtility.FromJson<MainGameColonySnapshot>("{}");
            Assert.IsFalse(old.supplyDropsSaved);
            Assert.AreEqual(-1, old.lastSupplyDropWeek);
        }
    }
}
