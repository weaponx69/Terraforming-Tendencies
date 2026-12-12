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
            Assert.AreEqual(7 * MainGameWalk.HexMeters / 0.7f + 60f, plan.Seconds, 0.5f, "7 hexes at 0.7 m/s plus 30 s at each end");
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
        public void CableTime_IsSpoolSpeedPlusThirtySecondsAtEachEnd()
        {
            Assert.AreEqual(0.7f, MainGameColony.CableSpoolMetersPerSecond, 1e-5f);
            Assert.AreEqual(30f, MainGameColony.CableHookupSeconds, 1e-5f);
            Assert.AreEqual(0.7f / MainGameWalk.MetersPerUnit, MainGameColony.CableSpoolUnitsPerSecond, 1e-5f);
            foreach (int tiles in new[] { 2, 7, 12, 20 })
            {
                float expect = tiles * MainGameWalk.HexMeters / 0.7f + 60f;
                Assert.AreEqual(expect, MainGameColony.CableLaySeconds(tiles), 0.5f, tiles + " tiles");
            }
            Assert.AreEqual("about 2 min", MainGameWalk.DurationText(MainGameColony.CableLaySeconds(2)));
            Assert.AreEqual("about 3 min", MainGameWalk.DurationText(MainGameColony.CableLaySeconds(7)));
            Assert.AreEqual("about 4 min", MainGameWalk.DurationText(MainGameColony.CableLaySeconds(12)));
            Assert.AreEqual("about 6 min", MainGameWalk.DurationText(MainGameColony.CableLaySeconds(20)));
        }

        [Test]
        public void StartMessage_GivesTheTimeInMinutes_NotWeeks()
        {
            var c = Setup();
            Assert.IsTrue(c.TryStartConnectPower(2, out string msg), msg);
            StringAssert.Contains("about 3 min", msg);
            StringAssert.DoesNotContain("week", msg);
        }

        [Test]
        public void RealTime_HookupRollOutHookup_ThenPowerComesOn_WithoutEndWeek()
        {
            var c = Setup();
            Assert.IsTrue(c.TryStartConnectPower(2, out string msg), msg);
            int week = c.Week;
            float spool = MainGameColony.CableUnspoolSeconds(7);
            Assert.IsFalse(c.HasGeneratorPath(2));

            // 30 s of hookup at the source: nothing is on the ground yet.
            Assert.IsFalse(c.AdvanceCableJob(29f));
            Assert.IsTrue(c.TryGetCableLay(out var phase, out float u));
            Assert.AreEqual(MainGameColony.CableLayPhase.SourceHookup, phase);
            Assert.AreEqual(MainGameBuildingId.None, c.Board.At(10).Building);
            Assert.IsFalse(c.AdvanceCableJob(1.5f));
            Assert.IsTrue(c.TryGetCableLay(out phase, out u));
            Assert.AreEqual(MainGameColony.CableLayPhase.Unspooling, phase);

            // Half the spool: about half the tiles, smoothly in colony time.
            Assert.IsFalse(c.AdvanceCableJob(spool * 0.5f - 1.5f));
            Assert.AreEqual(MainGameBuildingId.PowerCable, c.Board.At(10).Building, "first tile is down");
            Assert.AreEqual(MainGameBuildingId.PowerCable, c.Board.At(8).Building);
            Assert.AreEqual(MainGameBuildingId.None, c.Board.At(5).Building, "later tiles are not");
            StringAssert.Contains("Rolling out cable 3/7", c.CableProgressTextFor(2));

            // Spool done: the last tile and the power wait for the hookup at the building.
            Assert.IsFalse(c.AdvanceCableJob(spool * 0.5f + 1.5f));
            Assert.IsTrue(c.TryGetCableLay(out phase, out u));
            Assert.AreEqual(MainGameColony.CableLayPhase.TargetHookup, phase);
            Assert.AreEqual(MainGameBuildingId.None, c.Board.At(4).Building);
            Assert.IsFalse(c.HasGeneratorPath(2), "not powered until the crew plugs it in");
            Assert.IsFalse(c.AdvanceCableJob(28f));
            Assert.IsTrue(c.CableJobActive);

            // Final seconds of the 30 s hookup: the building is on the grid, the crew is free.
            Assert.IsTrue(c.AdvanceCableJob(5f));
            Assert.IsFalse(c.CableJobActive);
            Assert.AreEqual(MainGameBuildingId.PowerCable, c.Board.At(4).Building);
            Assert.IsTrue(c.HasGeneratorPath(2), "storm-proof now");
            Assert.IsFalse(c.NeedsPowerConnection(2));
            foreach (var w in c.Roster) Assert.IsFalse(c.IsCableCrew(w));
            Assert.AreEqual(week, c.Week, "no week ended on the way");
        }

        [Test]
        public void EndWeek_NoLongerLaysCable()
        {
            var c = Setup();
            Assert.IsTrue(c.TryStartConnectPower(2, out string msg), msg);
            c.AdvanceCableJob(60f);
            string before = c.CableProgressTextFor(2);
            int laid = 0;
            for (int i = 0; i < 24; i++) if (c.Board.At(i).Building == MainGameBuildingId.PowerCable) laid++;
            c.EndWeek();
            int after = 0;
            for (int i = 0; i < 24; i++) if (c.Board.At(i).Building == MainGameBuildingId.PowerCable) after++;
            Assert.AreEqual(laid, after, "a week passing lays nothing by itself");
            Assert.AreEqual(before, c.CableProgressTextFor(2));
            Assert.IsTrue(c.CableJobActive);
        }

        [Test]
        public void AdvanceCableJob_DoesNothingWithoutAJob()
        {
            var c = Setup();
            Assert.IsFalse(c.AdvanceCableJob(1000f));
            Assert.IsFalse(c.CableJobActive);
        }

        [Test]
        public void BigSteps_FastForward_FinishInOneGo()
        {
            var c = Setup();
            Assert.IsTrue(c.TryStartConnectPower(2, out string msg), msg);
            Assert.IsTrue(c.AdvanceCableJob(MainGameColony.CableLaySeconds(7) + 5f));
            Assert.IsFalse(c.CableJobActive);
            Assert.IsTrue(c.HasGeneratorPath(2));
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
            c.AdvanceCableJob(30f + MainGameColony.CableUnspoolSeconds(7) * 3.5f / 7f);
            string text = c.CableProgressTextFor(2);
            StringAssert.Contains("3/7", text);
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            var again = Setup();
            again.ApplySnapshot(JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(snap)), t => t.index);
            Assert.IsTrue(again.CableJobActive);
            Assert.AreEqual(text, again.CableProgressTextFor(2));
            Assert.AreEqual(MainGameBuildingId.PowerCable, again.Board.At(10).Building, "laid cable stays");
            Assert.IsTrue(again.TryGetCableLay(out _, out float u));
            Assert.AreEqual(0.5f, u, 0.02f, "the roll-out resumes where it was");
            Assert.IsTrue(again.AdvanceCableJob(MainGameColony.CableLaySeconds(7)));

            var old = Setup();
            var oldSnap = old.CaptureSnapshot(i => new Vector2Int(i, 0));
            oldSnap.cableJobActive = false;
            oldSnap.cableJobRoute = null;
            var fromOld = Setup();
            fromOld.ApplySnapshot(JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(oldSnap)), t => t.index);
            Assert.IsFalse(fromOld.CableJobActive);
        }

        [Test]
        public void Save_OlderSlotWithoutElapsed_ResumesFromTheLaidTiles()
        {
            var c = Setup();
            Assert.IsTrue(c.TryStartConnectPower(2, out string msg), msg);
            c.AdvanceCableJob(30f + MainGameColony.CableUnspoolSeconds(7) * 3.2f / 7f);
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            snap.cableJobElapsed = -1f; // a slot saved by the old weekly model has no such field
            var again = Setup();
            again.ApplySnapshot(JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(snap)), t => t.index);
            Assert.IsTrue(again.CableJobActive);
            Assert.IsTrue(again.TryGetCableLay(out var phase, out float u));
            Assert.AreEqual(MainGameColony.CableLayPhase.Unspooling, phase);
            Assert.AreEqual(3f / 7f, u, 0.02f);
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
        public void CableCrew_WalksOutToTheSourceFirst_NoCableUntilTheyArrive()
        {
            // Brian t476u/t477u: the crew used to "arrive" instantly (no walk stamped), so the line was laid while the
            // dots were still walking out of the ship and nobody was ever seen laying it.
            var c = Setup();
            c.BuilderTravelEnabled = true;
            Assert.IsTrue(c.TryStartConnectPower(2, out string msg), msg);
            float walk = 0f;
            foreach (var w in c.Roster) if (c.IsCableCrew(w)) walk = System.Math.Max(walk, w.WalkSecondsLeft);
            Assert.Greater(walk, 0f, "the crew has a real walk out to the source end");
            Assert.IsFalse(c.AdvanceCableJob(MainGameColony.CableLaySeconds(7) + 100f), "no work before they get there");
            Assert.IsTrue(c.TryGetCableLay(out var phase, out _));
            Assert.AreEqual(MainGameColony.CableLayPhase.Walking, phase);
            Assert.IsTrue(c.TryGetCableProgress(2, out int laid, out _));
            Assert.AreEqual(0, laid, "no cable while they walk");
            StringAssert.Contains("walking out", c.CableStatusText());
            c.AdvanceBuilderWalk(walk + 1f);
            Assert.IsTrue(c.TryGetCableLay(out phase, out _));
            Assert.AreEqual(MainGameColony.CableLayPhase.SourceHookup, phase, "on site: hook up at the source");
            Assert.IsTrue(c.AdvanceCableJob(MainGameColony.CableLaySeconds(7) + 1f), "then the normal hookup, roll-out, hookup");
            Assert.IsFalse(c.NeedsPowerConnection(2));
            Assert.IsFalse(c.CableJobActive);
        }

        [Test]
        public void ConfirmedJob_HidesConnectPower_AndASecondStartIsRefusedWithAReason()
        {
            var c = Setup();
            Assert.IsTrue(c.TryStartConnectPower(2, out string msg), msg);
            Assert.IsFalse(c.NeedsPowerConnection(2), "no Connect Power button while the crew is on it");
            Assert.IsFalse(c.TryStartConnectPower(2, out msg));
            StringAssert.Contains("already laying cable", msg);
            Assert.IsNotEmpty(c.ConnectPowerMenuHint(2), "the menu shows the job status instead");
        }

        [Test]
        public void Refusal_NoMaterials_LeavesNoJob_AndSaysWhy()
        {
            var c = Setup();
            Assert.IsTrue(c.TrySpendStock(MainGameResourceId.Minerals, c.GetStock(MainGameResourceId.Minerals)));
            Assert.IsFalse(c.TryStartConnectPower(2, out string msg));
            StringAssert.Contains("Materials", msg);
            Assert.IsFalse(c.CableJobActive);
            Assert.IsTrue(c.NeedsPowerConnection(2), "Connect Power stays offered after a refusal");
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

        // ---------------- Starship Kilopower hookup + backup battery recharge (Brian 2026-12-11) ----------------

        /// <summary>Line of 24 tiles, Command Post on 0, and nothing else: add the generator in each test.</summary>
        static MainGameColony ShipSetup()
        {
            var c = MainGameColony.CreateLanding();
            while (c.Board.Tiles.Count < 24)
                c.Board.Tiles.Add(new MainGameTile { Index = c.Board.Tiles.Count });
            c.SetDistanceFn((a, b) => System.Math.Abs(a - b));
            c.StartMainGame();
            c.AddStock(MainGameResourceId.Minerals, 300);
            c.ScramRoll = () => 1.0;
            return c;
        }

        static void FinishCableJob(MainGameColony c)
        {
            for (int i = 0; i < 200 && c.CableJobActive; i++) c.AdvanceCableJob(30f);
            Assert.IsFalse(c.CableJobActive, "the cable job should have finished");
        }

        [Test]
        public void Starship_OffersConnectPower_OnlyWithAGenerator_AndNotOnceConnected()
        {
            var c = ShipSetup();
            Assert.AreEqual(MainGameBuildingId.CommandPost, c.Board.At(0).Building);
            Assert.IsFalse(c.NeedsPowerConnection(0), "no generator yet: the ship is not its own source");
            Assert.IsFalse(c.PlanConnectPower(0, out _, out string why));
            StringAssert.Contains("own battery", why);
            StringAssert.Contains("Kilopower", c.ConnectPowerMenuHint(0));

            c.DebugPlaceComplete(12, MainGameBuildingId.Kilopower);
            Assert.IsFalse(c.HasGeneratorPath(0));
            Assert.IsTrue(c.NeedsPowerConnection(0));
            StringAssert.Contains("Connect Power", c.ConnectPowerMenuHint(0));
            Assert.IsTrue(c.PlanConnectPower(0, out var plan, out why), why);
            Assert.AreEqual(12, plan.Source);
            Assert.AreEqual(10, plan.Route[0]);
            Assert.AreEqual(2, plan.Route[plan.Route.Count - 1], "ends within reach of the ship");
            Assert.IsTrue(c.TryStartConnectPower(0, out string msg), msg);
            StringAssert.Contains("Starship", msg);
            Assert.IsFalse(c.NeedsPowerConnection(0), "no second confirm while the crew is out");
            FinishCableJob(c);

            Assert.IsTrue(c.HasGeneratorPath(0));
            Assert.IsFalse(c.NeedsPowerConnection(0), "connected: Connect Power is gone");
            Assert.IsFalse(c.PlanConnectPower(0, out _, out why));
            StringAssert.Contains("generator power", c.ConnectPowerMenuHint(0));
            Assert.AreEqual(MainGameBuildingId.PowerCable, c.Board.At(2).Building, "the cable reaches the ship");
        }

        [Test]
        public void Starship_CableToKilopower_DropsTheShipRoomDrainToZero()
        {
            var c = ShipSetup();
            c.DebugPlaceComplete(12, MainGameBuildingId.Kilopower);
            Assert.IsTrue(c.TryStartHydroRackFit(out _));
            c.EndWeek();
            c.EndWeek();
            Assert.IsTrue(c.AnyHydroRackComplete);
            c.DebugSetShipBattery(10);
            Assert.AreEqual(1, c.ShipBatteryLoad(), "the ship rooms run on the battery until the ship is cabled");
            Assert.AreEqual(1, c.ShipBatteryDrainPerWeek());
            StringAssert.Contains("wk left", c.ShipBatteryStatus());

            Assert.IsTrue(c.TryStartConnectPower(0, out string msg), msg);
            FinishCableJob(c);
            Assert.IsTrue(c.ShipOnGeneratorPower());
            Assert.AreEqual(0, c.ShipBatteryLoad());
            Assert.AreEqual(0, c.ShipBatteryDrainPerWeek());
            c.EndWeek();
            Assert.GreaterOrEqual(c.ShipBattery, 10, "the ship no longer drains the battery");
        }

        [Test]
        public void Starship_SparePower_RechargesOneWeekPerSpareUnit_CappedAtSixteen()
        {
            var c = ShipSetup();
            c.DebugPlaceComplete(1, MainGameBuildingId.WindTurbine); // 2 power, right next to the ship
            Assert.IsTrue(c.ShipOnGeneratorPower());
            Assert.AreEqual(2, c.ShipSparePower());
            c.DebugSetShipBattery(5);
            StringAssert.Contains("recharging +2", c.ShipBatteryStatus());
            c.EndWeek();
            Assert.AreEqual(7, c.ShipBattery, "2 spare power = +2 building-weeks");

            // A powered processor on the same grid uses one unit: +1 a week.
            c.DebugPlaceComplete(2, MainGameBuildingId.Oxygen);
            Assert.AreEqual(1, c.ShipSparePower());
            c.EndWeek();
            Assert.AreEqual(8, c.ShipBattery);

            // Capped at ShipBatteryStart, and the status says it is full.
            c.DebugSetShipBattery(MainGameData.ShipBatteryStart - 1);
            c.DebugPlaceComplete(2, MainGameBuildingId.None);
            var log = c.EndWeek();
            Assert.AreEqual(MainGameData.ShipBatteryStart, c.ShipBattery);
            Assert.Contains(MainGameData.ShipBatteryFullNote, log);
            StringAssert.Contains("full", c.ShipBatteryStatus());
            Assert.AreEqual(0, c.ShipRechargePerWeek());
            c.EndWeek();
            Assert.AreEqual(MainGameData.ShipBatteryStart, c.ShipBattery);
        }

        [Test]
        public void Starship_EmptyBattery_ComesBackOnlineOnGeneratorPower()
        {
            var c = ShipSetup();
            c.DebugPlaceComplete(1, MainGameBuildingId.WindTurbine);
            c.DebugSetShipBattery(0);
            Assert.IsFalse(c.ShipBatteryOnline);
            c.EndWeek();
            Assert.Greater(c.ShipBattery, 0);
            Assert.IsTrue(c.ShipBatteryOnline);
        }

        [Test]
        public void Starship_NotOnAGenerator_DoesNotRecharge()
        {
            var c = ShipSetup();
            c.DebugPlaceComplete(12, MainGameBuildingId.Kilopower); // out of reach and not cabled
            Assert.IsFalse(c.ShipOnGeneratorPower());
            Assert.AreEqual(0, c.ShipSparePower());
            c.DebugSetShipBattery(6);
            c.EndWeek();
            Assert.AreEqual(6, c.ShipBattery);
            StringAssert.Contains("no draw", c.ShipBatteryStatus());
        }


        [Test]
        public void Starship_OnGeneratorPower_InAStorm_StillSaysSoAndCharges()
        {
            var c = ShipSetup();
            c.DebugPlaceComplete(1, MainGameBuildingId.WindTurbine); // keeps its power through the dust storm
            c.DebugForceStorm(true);
            c.DebugSetShipBattery(5);
            StringAssert.Contains("recharging", c.ShipBatteryStatus());
            StringAssert.DoesNotContain("offline", c.ShipBatteryStatus());
            c.EndWeek();
            Assert.Greater(c.ShipBattery, 5, "the cabled ship charges even while the camp is dark");
        }

    }
}
