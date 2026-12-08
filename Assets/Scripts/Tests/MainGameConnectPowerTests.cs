using GameDevTV.RTS.MainGame;
using NUnit.Framework;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK item 33 Connect Power: cable crews lay the line over shifts (APPROVED Brian t108u, t109u).</summary>
    public class MainGameConnectPowerTests
    {
        /// <summary>Line of 24 tiles (distance = |a − b|), Command Post on 0, Atmosphere Processor on 2, Kilopower on 12.</summary>
        static MainGameColony Setup()
        {
            var c = MainGameColony.CreateLanding();
            while (c.Board.Tiles.Count < 24)
                c.Board.Tiles.Add(new MainGameTile { Index = c.Board.Tiles.Count });
            c.SetDistanceFn((a, b) => System.Math.Abs(a - b));
            c.StartMainGame();
            c.AddStock(MainGameResourceId.Minerals, 300);
            c.DebugPlaceComplete(2, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(12, MainGameBuildingId.Kilopower);
            return c;
        }

        [Test]
        public void Plan_RoutesFromTheReactor_AndCostsTwoMaterialsATile()
        {
            var c = Setup();
            Assert.IsTrue(c.NeedsPowerConnection(2));
            Assert.IsTrue(c.PlanConnectPower(2, out var plan, out string why), why);
            Assert.AreEqual(12, plan.Source);
            Assert.AreEqual(10, plan.Route[0], "the crew starts at the source end");
            Assert.AreEqual(4, plan.Route[plan.Route.Count - 1], "and ends within reach of the building");
            Assert.AreEqual(7, plan.Route.Count);
            Assert.AreEqual(7 * MainGameColony.ConnectPowerCostPerTile, plan.Cost);
            Assert.AreEqual(2, MainGameColony.ConnectPowerCostPerTile);
            Assert.AreEqual(3, plan.Shifts);
        }

        [Test]
        public void Start_TakesTwoBuilders_AndSpendsMaterials()
        {
            var c = Setup();
            int mats = c.GetStock(MainGameResourceId.Minerals);
            Assert.IsTrue(c.TryStartConnectPower(2, out string msg), msg);
            Assert.AreEqual(mats - 14, c.GetStock(MainGameResourceId.Minerals));
            Assert.IsTrue(c.CableJobActive);
            int crew = 0;
            foreach (var w in c.Roster) if (c.IsCableCrew(w)) crew++;
            Assert.AreEqual(MainGameColony.ConnectPowerCrewSize, crew);
            Assert.IsFalse(c.TryStartConnectPower(2, out msg), "one line at a time");
        }

        [Test]
        public void Shifts_LayThreeTilesEach_ThenTheBuildingIsConnected_AndTheCrewIsFree()
        {
            var c = Setup();
            Assert.IsTrue(c.TryStartConnectPower(2, out string msg), msg);
            Assert.IsFalse(c.HasGeneratorPath(2));
            var log = c.EndWeek();
            Assert.AreEqual("Laying cable 3/7 tiles", c.CableProgressTextFor(2));
            Assert.AreEqual(MainGameBuildingId.PowerCable, c.Board.At(10).Building);
            Assert.AreEqual(MainGameBuildingId.PowerCable, c.Board.At(8).Building);
            Assert.AreEqual(MainGameBuildingId.None, c.Board.At(7).Building);
            Assert.IsTrue(log.Exists(l => l.Contains("Laying cable 3/7 tiles")), "the week report shows progress");
            c.EndWeek();
            Assert.AreEqual("Laying cable 6/7 tiles", c.CableProgressTextFor(2));
            c.EndWeek();
            Assert.IsFalse(c.CableJobActive);
            Assert.IsTrue(c.HasGeneratorPath(2), "storm-proof now");
            Assert.IsFalse(c.NeedsPowerConnection(2));
            foreach (var w in c.Roster) Assert.IsFalse(c.IsCableCrew(w));
        }

        [Test]
        public void Start_IsRefused_WhenNoBuildersAreFree()
        {
            var c = Setup();
            foreach (var w in c.Roster) w.TrySetState(ColonistState.Operating, 0, 5);
            int mats = c.GetStock(MainGameResourceId.Minerals);
            Assert.IsFalse(c.TryStartConnectPower(2, out string msg));
            StringAssert.Contains("No cable crew free", msg);
            Assert.AreEqual(mats, c.GetStock(MainGameResourceId.Minerals));
            Assert.IsFalse(c.CableJobActive);
        }

        [Test]
        public void Plan_IsRefused_WhenAlreadyWithinReachOfPower()
        {
            var c = Setup();
            c.DebugPlaceComplete(11, MainGameBuildingId.Oxygen);
            Assert.IsFalse(c.NeedsPowerConnection(11));
            Assert.IsFalse(c.PlanConnectPower(11, out _, out string why));
            StringAssert.Contains("Already connected", why);
        }

        [Test]
        public void RouteTiles_AreReserved_AgainstOtherBuilds()
        {
            var c = Setup();
            Assert.IsTrue(c.TryStartConnectPower(2, out string msg), msg);
            Assert.IsFalse(c.Preview(7, MainGameBuildingId.Solar, out string why));
            StringAssert.Contains("cable crew", why);
        }

        [Test]
        public void Save_KeepsTheJobInProgress_AndOldSlotsHaveNone()
        {
            var c = Setup();
            Assert.IsTrue(c.TryStartConnectPower(2, out string msg), msg);
            c.EndWeek();
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            var again = Setup();
            again.ApplySnapshot(JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(snap)), t => t.index);
            Assert.IsTrue(again.CableJobActive);
            Assert.AreEqual("Laying cable 3/7 tiles", again.CableProgressTextFor(2));
            Assert.AreEqual(MainGameBuildingId.PowerCable, again.Board.At(10).Building, "laid cable stays");

            var old = Setup();
            var oldSnap = old.CaptureSnapshot(i => new Vector2Int(i, 0));
            oldSnap.cableJobActive = false;
            oldSnap.cableJobRoute = null;
            var fromOld = Setup();
            fromOld.ApplySnapshot(JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(oldSnap)), t => t.index);
            Assert.IsFalse(fromOld.CableJobActive);
        }

        [Test]
        public void HandPlacedCables_StillConduct()
        {
            var c = Setup();
            c.DebugPlaceComplete(10, MainGameBuildingId.PowerCable);
            c.DebugPlaceComplete(8, MainGameBuildingId.PowerCable);
            c.DebugPlaceComplete(6, MainGameBuildingId.PowerCable);
            c.DebugPlaceComplete(4, MainGameBuildingId.PowerCable);
            Assert.IsTrue(c.HasGeneratorPath(2));
            Assert.IsFalse(c.NeedsPowerConnection(2));
        }

        [Test]
        public void MenuHint_SaysAlreadyConnected_WhenWithinReach_AndEmptyForGenerators()
        {
            var c = Setup();
            Assert.AreEqual("", c.ConnectPowerMenuHint(12), "Kilopower does not need a line");
            c.DebugPlaceComplete(11, MainGameBuildingId.Oxygen);
            Assert.IsFalse(c.NeedsPowerConnection(11));
            StringAssert.Contains("Already connected", c.ConnectPowerMenuHint(11));
            Assert.IsTrue(c.NeedsPowerConnection(2));
            Assert.AreEqual("", c.ConnectPowerMenuHint(2), "offer the button instead of a hint");
        }

        [Test]
        public void MenuHint_TellsPlayerToFinishConstructionFirst()
        {
            var c = Setup();
            c.Board.At(2).Building = MainGameBuildingId.None;
            Assert.IsTrue(c.TryPlace(2, MainGameBuildingId.Oxygen, out string why), why);
            StringAssert.Contains("Finish construction", c.ConnectPowerMenuHint(2));
            Assert.IsFalse(c.NeedsPowerConnection(2));
        }
    }
}
