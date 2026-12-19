using GameDevTV.RTS.MainGame;
using NUnit.Framework;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK item 33 Connect Power: cable crews lay the line over shifts (APPROVED Brian t108u, t109u).</summary>
    public class MainGameConnectPowerTests
    {
        /// <summary>
        /// Line of 24 tiles (distance = |a − b|), Command Post on 0, Atmosphere Processor on 2, Kilopower on 12.
        /// Updated 2026-12-16: since the kW grid (PK item 43) the Starship battery is a power source, so the processor on 2
        /// is cabled to the ship (1 tile, tile 1) instead of to the Kilopower on 12 (7 tiles). Tests that need a long run
        /// cable the Starship (0) to the Kilopower (9 tiles, tiles 2..10).
        /// </summary>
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
            // Updated 2026-12-16 (PK item 43 kW grid): the nearest source for the processor on 2 is the Starship (0),
            // one cable tile, 2 Materials. The Kilopower on 12 is farther away.
            var c = Setup();
            Assert.IsTrue(c.NeedsPowerConnection(2));
            Assert.IsTrue(c.PlanConnectPower(2, out var plan, out string why), why);
            Assert.AreEqual(0, plan.Source, "nearest source: the Starship battery");
            Assert.AreEqual(1, plan.Route.Count);
            Assert.AreEqual(1, plan.Route[0]);
            Assert.AreEqual(1 * MainGameColony.ConnectPowerCostPerTile, plan.Cost);
            Assert.AreEqual(2, MainGameColony.ConnectPowerCostPerTile);
            Assert.AreEqual(1 * MainGameWalk.HexMeters / 0.7f + 60f, plan.Seconds, 0.5f, "1 hex at 0.7 m/s plus 30 s at each end");

            // The long run: Starship to the Kilopower, 9 tiles, crew starts at the source end.
            c.Board.At(2).Building = MainGameBuildingId.None; // the processor would sit on the line
            Assert.IsTrue(c.PlanConnectPower(0, out var ship, out why), why);
            Assert.AreEqual(12, ship.Source);
            Assert.AreEqual(10, ship.Route[0], "the crew starts at the source end");
            Assert.AreEqual(2, ship.Route[ship.Route.Count - 1], "and ends within reach of the ship");
            Assert.AreEqual(9, ship.Route.Count);
            Assert.AreEqual(9 * MainGameColony.ConnectPowerCostPerTile, ship.Cost);
            Assert.AreEqual(9 * MainGameWalk.HexMeters / 0.7f + 60f, ship.Seconds, 0.5f, "9 hexes at 0.7 m/s plus 30 s at each end");
        }

        [Test]
        public void Start_TakesTwoBuilders_AndSpendsMaterials()
        {
            var c = Setup();
            int mats = c.GetStock(MainGameResourceId.Minerals);
            Assert.IsTrue(c.TryStartConnectPower(2, out string msg), msg);
            // Updated 2026-12-16 (PK item 43): 1 tile to the Starship = 2 Materials (was 7 tiles to the Kilopower = 14).
            Assert.AreEqual(mats - 2, c.GetStock(MainGameResourceId.Minerals));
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
            // Updated 2026-12-16 (PK item 43): 1 tile to the Starship = 75 s of work (was 7 tiles, about 3 min).
            StringAssert.Contains("75 s", msg);
            StringAssert.DoesNotContain("week", msg);
        }

        [Test]
        public void RealTime_HookupRollOutHookup_ThenPowerComesOn_WithoutEndWeek()
        {
            // Updated 2026-12-16 (PK item 43 kW grid): runs the long Starship -> Kilopower line (9 tiles, tiles 2..10)
            // so the roll-out still crosses several tiles; "powered" is IsPowered / ShipOnGeneratorPower, because
            // HasGeneratorPath only counts generators other than the start tile.
            var c = Setup();
            c.Board.At(2).Building = MainGameBuildingId.None; // keep the line clear
            Assert.IsTrue(c.TryStartConnectPower(0, out string msg), msg);
            int week = c.Week;
            float spool = MainGameColony.CableUnspoolSeconds(9);
            Assert.IsFalse(c.ShipOnGeneratorPower());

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
            StringAssert.Contains("Rolling out cable", c.CableProgressTextFor(0));
            StringAssert.Contains("/9", c.CableProgressTextFor(0));

            // Spool done: the last tile and the power wait for the hookup at the building.
            Assert.IsFalse(c.AdvanceCableJob(spool * 0.5f + 1.5f));
            Assert.IsTrue(c.TryGetCableLay(out phase, out u));
            Assert.AreEqual(MainGameColony.CableLayPhase.TargetHookup, phase);
            Assert.AreEqual(MainGameBuildingId.None, c.Board.At(2).Building);
            Assert.IsFalse(c.ShipOnGeneratorPower(), "not powered until the crew plugs it in");
            Assert.IsFalse(c.AdvanceCableJob(28f));
            Assert.IsTrue(c.CableJobActive);

            // Final seconds of the 30 s hookup: the building is on the grid, the crew is free.
            Assert.IsTrue(c.AdvanceCableJob(5f));
            Assert.IsFalse(c.CableJobActive);
            Assert.AreEqual(MainGameBuildingId.PowerCable, c.Board.At(2).Building);
            Assert.IsTrue(c.ShipOnGeneratorPower(), "the ship runs on the Kilopower now");
            Assert.IsFalse(c.NeedsPowerConnection(0));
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
            // Updated 2026-12-16 (PK item 43): the processor is cabled to the Starship battery, so it is powered,
            // but HasGeneratorPath (generators only) stays false.
            Assert.IsTrue(c.IsPowered(2));
            Assert.IsFalse(c.NeedsPowerConnection(2));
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
            // Updated 2026-12-16 (PK item 43): the refusal now names the source, "Running on Kilopower Unit (5 kW)."
            StringAssert.Contains("Running on", why);
        }

        [Test]
        public void RouteTiles_AreReserved_AgainstOtherBuilds()
        {
            var c = Setup();
            Assert.IsTrue(c.TryStartConnectPower(2, out string msg), msg);
            // Updated 2026-12-16: at step 0 Solar is still locked, which refused first with "finish the objective".
            // Unlock it so the check is about the cable route.
            c.Unlocked.Add(MainGameBuildingId.Solar);
            Assert.IsFalse(c.Preview(1, MainGameBuildingId.Solar, out string why));
            StringAssert.Contains("cable crew", why);
        }

        [Test]
        public void Save_KeepsTheJobInProgress_AndOldSlotsHaveNone()
        {
            // Updated 2026-12-16 (PK item 43): uses the long Starship -> Kilopower line (9 tiles) so a mid-roll save exists.
            var c = Setup();
            c.Board.At(2).Building = MainGameBuildingId.None;
            Assert.IsTrue(c.TryStartConnectPower(0, out string msg), msg);
            c.AdvanceCableJob(30f + MainGameColony.CableUnspoolSeconds(9) * 3.5f / 9f);
            string text = c.CableProgressTextFor(0);
            StringAssert.Contains("3/9", text);
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            var again = Setup();
            again.ApplySnapshot(JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(snap)), t => t.index);
            Assert.IsTrue(again.CableJobActive);
            Assert.AreEqual(text, again.CableProgressTextFor(0));
            Assert.AreEqual(MainGameBuildingId.PowerCable, again.Board.At(10).Building, "laid cable stays");
            Assert.IsTrue(again.TryGetCableLay(out _, out float u));
            Assert.AreEqual(3.5f / 9f, u, 0.02f, "the roll-out resumes where it was");
            Assert.IsTrue(again.AdvanceCableJob(MainGameColony.CableLaySeconds(9)));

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
            // Updated 2026-12-16 (PK item 43): uses the long Starship -> Kilopower line (9 tiles).
            var c = Setup();
            c.Board.At(2).Building = MainGameBuildingId.None;
            Assert.IsTrue(c.TryStartConnectPower(0, out string msg), msg);
            c.AdvanceCableJob(30f + MainGameColony.CableUnspoolSeconds(9) * 3.2f / 9f);
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            snap.cableJobElapsed = -1f; // a slot saved by the old weekly model has no such field
            var again = Setup();
            again.ApplySnapshot(JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(snap)), t => t.index);
            Assert.IsTrue(again.CableJobActive);
            Assert.IsTrue(again.TryGetCableLay(out var phase, out float u));
            Assert.AreEqual(MainGameColony.CableLayPhase.Unspooling, phase);
            Assert.AreEqual(3f / 9f, u, 0.02f);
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
            // Updated 2026-12-16 (PK item 43): the hint now names the source, "Running on Kilopower Unit (5 kW)."
            StringAssert.Contains("Running on", c.ConnectPowerMenuHint(11));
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
            // Updated 2026-12-16: the Atmosphere Processor is locked at step 0 ("finish the objective at the top first").
            c.Unlocked.Add(MainGameBuildingId.Oxygen);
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
            c.DebugSetShipBattery(100);
            // Updated 2026-12-16 (PK item 43 kW grid): the load is in kW (a Hydroponics Rack is 2 kW), not building-weeks,
            // and the time left is shown in days/hours, not weeks.
            Assert.AreEqual(2, c.ShipBatteryLoad(), "the ship rooms run on the battery until the ship is cabled");
            Assert.AreEqual(2, c.ShipBatteryDrainPerWeek());
            StringAssert.Contains("2 kW draw", c.ShipBatteryStatus());
            StringAssert.Contains("left", c.ShipBatteryStatus());

            Assert.IsTrue(c.TryStartConnectPower(0, out string msg), msg);
            FinishCableJob(c);
            Assert.IsTrue(c.ShipOnGeneratorPower());
            Assert.AreEqual(0, c.ShipBatteryLoad());
            Assert.AreEqual(0, c.ShipBatteryDrainPerWeek());
            c.EndWeek();
            Assert.GreaterOrEqual(c.ShipBattery, 100, "the ship no longer drains the battery");
        }

        [Test]
        public void Starship_SparePower_RechargesOneWeekPerSpareUnit_CappedAtSixteen()
        {
            // Updated 2026-12-16 (PK item 43 kW grid): a generator beside the Starship no longer links by itself (only a
            // generator beside a power-needing building does); the ship is cabled to it. Charge is kW x hours into the
            // 1,200 kWh battery, not building-weeks into 16. Name kept for history.
            var c = ShipSetup();
            c.DebugPlaceComplete(4, MainGameBuildingId.WindTurbine);
            Assert.IsFalse(c.ShipOnGeneratorPower(), "not linked until cabled");
            Assert.IsTrue(c.TryStartConnectPower(0, out string msg), msg);
            FinishCableJob(c);
            Assert.IsTrue(c.ShipOnGeneratorPower());
            Assert.AreEqual(5, c.ShipSparePower(), "Windmill 5 kW, nothing else on the grid");
            c.DebugSetShipBattery(100);
            StringAssert.Contains("recharging +5 kW", c.ShipBatteryStatus());
            c.AdvancePowerHours(10);
            Assert.AreEqual(150, c.ShipBatteryKwh, 0.01, "5 kW for 10 h = +50 kWh");

            // Full: no more charging, and the status says it is full.
            c.DebugSetShipBattery(MainGameData.ShipBatteryCapacityKwh - 10);
            c.AdvancePowerHours(10);
            Assert.AreEqual(MainGameData.ShipBatteryCapacityKwh, c.ShipBatteryKwh, 0.01);
            StringAssert.Contains("full", c.ShipBatteryStatus());
            Assert.AreEqual(0, c.ShipRechargePerWeek());
        }

        [Test]
        public void Starship_EmptyBattery_ComesBackOnlineOnGeneratorPower()
        {
            var c = ShipSetup();
            // Updated 2026-12-16 (PK item 43): the Windmill must be cabled to the ship; charge arrives over game hours.
            c.DebugPlaceComplete(4, MainGameBuildingId.WindTurbine);
            Assert.IsTrue(c.TryStartConnectPower(0, out string msg), msg);
            FinishCableJob(c);
            c.DebugSetShipBattery(0);
            c.AdvancePowerHours(1);
            Assert.Greater(c.ShipBatteryKwh, 0);
            Assert.IsTrue(c.ShipOnGeneratorPower(), "the ship runs on the Windmill");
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
            // Updated 2026-12-16 (PK item 43): the Windmill is cabled to the ship (adjacency alone no longer links it).
            c.DebugPlaceComplete(4, MainGameBuildingId.WindTurbine); // keeps its power through the dust storm
            Assert.IsTrue(c.TryStartConnectPower(0, out string msg), msg);
            FinishCableJob(c);
            c.DebugForceStorm(true);
            c.DebugSetShipBattery(5);
            StringAssert.Contains("recharging", c.ShipBatteryStatus());
            StringAssert.DoesNotContain("offline", c.ShipBatteryStatus());
            c.AdvancePowerHours(1);
            Assert.Greater(c.ShipBatteryKwh, 5, "the cabled ship charges even while the camp is dark");
        }

    }
}
