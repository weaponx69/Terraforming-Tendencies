using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.UI;
using NUnit.Framework;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK item 32 step (a): first ship Hydroponics Rack, option A (Brian t77s450).</summary>
    public class MainGameHydroRackTests
    {
        [Test]
        public void Layout_OneBayIsHydroKit_OtherCargoStaysPacked()
        {
            Assert.AreEqual(10, StarshipInteriorLayout.Count(StarshipBayKind.PackedCargo),
                "the static landing template is unchanged for item 30 tests");
            Assert.AreEqual(4, StarshipInteriorLayout.CountEffective(StarshipBayKind.PackedCargo), "two bays are Hydroponics kits (item 32 a2) and four are Crew Quarters kits (item 30 c)");
            Assert.AreEqual(2, StarshipInteriorLayout.CountEffective(StarshipBayKind.HydroponicsKit));
            var kit2 = StarshipInteriorLayout.Effective(MainGameColony.HydroponicsKitBayIndex2);
            Assert.AreEqual(StarshipBayKind.HydroponicsKit, kit2.Kind);
            Assert.AreEqual(2, kit2.Deck);
            Assert.AreEqual(1, kit2.Bay);
            StringAssert.Contains("10 Materials", kit2.Description);
            var kit = StarshipInteriorLayout.Effective(MainGameColony.HydroponicsKitBayIndex);
            Assert.AreEqual(StarshipBayKind.HydroponicsKit, kit.Kind);
            Assert.AreEqual(2, kit.Deck, "lower deck, L-1");
            Assert.AreEqual(0, kit.Bay);
            Assert.IsFalse(kit.Locked);
            Assert.IsFalse(kit.Packed);
            StringAssert.Contains("Ready to fit", kit.Sub);
            StringAssert.Contains("8 Materials", kit.Description);

            Assert.AreEqual(1, StarshipInteriorLayout.CountEffective(StarshipBayKind.Bridge));
            Assert.AreEqual(2, StarshipInteriorLayout.CountEffective(StarshipBayKind.CrewDeck));
            Assert.AreEqual(StarshipBayKind.PackedCargo,
                StarshipInteriorLayout.Effective(MainGameColony.HydroponicsKitBayIndex2 + 1).Kind);
        }

        [Test]
        public void TryStart_SpendsEightMaterials_AndStartsATwoShiftFit()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            int have = c.GetStock(MainGameResourceId.Minerals);
            Assert.AreEqual(MainGameHydroRackState.ReadyToFit, c.HydroRackState);
            Assert.IsTrue(c.TryStartHydroRackFit(out string reason), reason);
            Assert.AreEqual("", reason);
            Assert.AreEqual(MainGameHydroRackState.Building, c.HydroRackState);
            Assert.AreEqual(0, c.HydroRackWeeksDone);
            Assert.AreEqual(MainGameColony.HydroFitCrewHours(0), c.HydroRackWeeksTotal);
            Assert.AreEqual(have - MainGameData.HydroRackMineralCost, c.GetStock(MainGameResourceId.Minerals));
        }

        [Test]
        public void HydroFitBuilder_StaysIndoors_NotEvaAtThePad()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.BuilderTravelEnabled = true;
            Assert.IsTrue(c.TryStartHydroRackFit(out string reason), reason);
            c.TryCrewHydroFit(null);
            MainGameColonist builder = null;
            foreach (var p in c.Roster)
                if (c.IsHydroRackBuilder(p)) { builder = p; break; }
            Assert.IsNotNull(builder, "a Builder or Generalist should be fitting the rack inside the ship");
            Assert.AreEqual(c.DotHomeTile(), builder.JobTile);
            Assert.AreEqual(0f, builder.WalkSecondsLeft, "ship-interior fits have no walk");
            Assert.IsFalse(c.DotIsOutdoors(builder), "fitting a Hydroponics Rack is inside the hull, not EVA");
            Assert.IsFalse(c.IsBuilderEnRoute(builder));
        }

        [Test]
        public void TryStart_RefusesWithoutMaterials_AndRefusesASecondFit()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            while (c.GetStock(MainGameResourceId.Minerals) > 0)
                c.TrySpendStock(MainGameResourceId.Minerals, 1);
            Assert.IsFalse(c.TryStartHydroRackFit(out string reason));
            StringAssert.Contains("Need 8 Materials", reason);
            Assert.AreEqual(MainGameHydroRackState.ReadyToFit, c.HydroRackState);

            c.AddStock(MainGameResourceId.Minerals, MainGameData.HydroRackMineralCost);
            Assert.IsTrue(c.TryStartHydroRackFit(out _));
            Assert.IsFalse(c.TryStartHydroRackFit(out reason));
            StringAssert.Contains("already being fitted", reason);
        }

        [Test]
        public void EndWeek_WithABuilder_CompletesInTwoShifts_AndGrowerMakes35()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            int startFood = c.Rations;
            Assert.AreEqual(MainGameData.LandingRations, startFood);
            Assert.IsTrue(c.TryStartHydroRackFit(out _));

            var log1 = c.EndWeek();
            Assert.AreEqual(MainGameHydroRackState.Building, c.HydroRackState, string.Join(" | ", log1));
            Assert.AreEqual(MainGameColony.HydroFitCrewHours(0) / 2, c.HydroRackWeeksDone);
            Assert.AreEqual(startFood - 84, c.Rations, "no harvest until the rack is finished");

            var log2 = c.EndWeek();
            Assert.AreEqual(MainGameHydroRackState.Complete, c.HydroRackState, string.Join(" | ", log2));
            StringAssert.Contains("Completed Hydroponics Rack", string.Join(" | ", log2));
            // Finishes this shift and is harvested this shift with a landing Grower (Trained = 35).
            Assert.AreEqual(startFood - 168 + 40, c.Rations, string.Join(" | ", log2));
            StringAssert.Contains("+40 rations from the Hydroponics Rack", string.Join(" | ", log2));
            Assert.IsNotNull(c.HydroOperator());
            Assert.IsTrue(c.HydroOperator().Has(ColonistTrait.Grower));
        }

        [Test]
        public void Yield_GeneralistGrowsHalf_UnpoweredGrowsNothing()
        {
            Assert.AreEqual(40, MainGameColony.HydroYieldForTrait(ColonistTrait.Grower, MainGameData.ColonistSkillTrained));
            Assert.AreEqual(20, MainGameColony.HydroYieldForTrait(ColonistTrait.Generalist, MainGameData.ColonistSkillTrained));

            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            Assert.IsTrue(c.TryStartHydroRackFit(out _));
            c.EndWeek();
            c.EndWeek();
            Assert.IsTrue(c.HydroRackComplete);
            Assert.IsTrue(c.IsHydroponicsPowered(), "camp power covers the Command Post until the storm");

            c.DebugForceStorm(true);
            Assert.IsFalse(c.IsHydroponicsPowered(), "camp is dark in the storm and no generator is on the pad");
            Assert.AreEqual(0, c.ForecastHydroYield());
        }

        [Test]
        public void SaveLoad_Roundtrip_IsBackwardCompatibleWithOldSlots()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            Assert.IsTrue(c.TryStartHydroRackFit(out _));
            c.EndWeek();
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            Assert.AreEqual((int)MainGameHydroRackState.Building, snap.hydroRackState);
            Assert.AreEqual(MainGameColony.HydroFitCrewHours(0) / 2, snap.hydroRackWeeksDone);

            string json = JsonUtility.ToJson(snap);
            var loaded = MainGameColony.CreateLanding();
            loaded.StartMainGame();
            loaded.ApplySnapshot(JsonUtility.FromJson<MainGameColonySnapshot>(json), t => t.index);
            Assert.AreEqual(MainGameHydroRackState.Building, loaded.HydroRackState);
            Assert.AreEqual(MainGameColony.HydroFitCrewHours(0) / 2, loaded.HydroRackWeeksDone);
            Assert.AreEqual(MainGameColony.HydroFitCrewHours(0), loaded.HydroRackWeeksTotal);

            // Old snapshots without the new fields default to ReadyToFit.
            var old = JsonUtility.FromJson<MainGameColonySnapshot>("{\"week\":3,\"rations\":900}");
            var d = MainGameColony.CreateLanding();
            d.StartMainGame();
            d.ApplySnapshot(old, t => t.index);
            Assert.AreEqual(MainGameHydroRackState.ReadyToFit, d.HydroRackState);
            Assert.AreEqual(0, d.HydroRackWeeksDone);
        }

        [Test]
        public void FoodFix_NamesTheRackDuringThePrologue()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.DebugSetRations(200);
            var list = c.ForecastComplaints();
            var food = list.Find(x => x.Key == "food");
            Assert.IsNotNull(food, list.Count == 0 ? "no complaints" : list[0].Text);
            StringAssert.Contains("Click the Starship, then Enter Ship to build a Hydroponics Rack", food.Text);
        }

        static void Fund(MainGameColony c, int n) => c.AddStock(MainGameResourceId.Minerals, n);

        static void FinishJob(MainGameColony c)
        {
            for (int i = 0; i < 6 && c.HydroJobActive; i++) c.EndWeek();
            Assert.IsFalse(c.HydroJobActive, "the ship job should be done");
        }

        static MainGameColony WithFirstRackOnline()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            Fund(c, 200);
            Assert.IsTrue(c.TryStartHydroRackFit(0, out string r), r);
            FinishJob(c);
            Assert.IsTrue(c.HydroRackCompleteOf(0));
            return c;
        }

        [Test]
        public void YieldTable_ByLevel_GrowerGeneralistAndSkill()
        {
            int T = MainGameData.ColonistSkillTrained;
            Assert.AreEqual(40, MainGameColony.HydroYieldForTrait(ColonistTrait.Grower, T, 1));
            Assert.AreEqual(55, MainGameColony.HydroYieldForTrait(ColonistTrait.Grower, T, 2));
            Assert.AreEqual(65, MainGameColony.HydroYieldForTrait(ColonistTrait.Grower, T, 3));
            Assert.AreEqual(20, MainGameColony.HydroYieldForTrait(ColonistTrait.Generalist, T, 1));
            Assert.AreEqual(27, MainGameColony.HydroYieldForTrait(ColonistTrait.Generalist, T, 2));
            Assert.AreEqual(32, MainGameColony.HydroYieldForTrait(ColonistTrait.Generalist, T, 3));
            Assert.AreEqual(130, MainGameColony.HydroYieldForTrait(ColonistTrait.Grower, MainGameData.ColonistSkillExpert, 3));
            Assert.AreEqual(32, MainGameColony.HydroYieldForTrait(ColonistTrait.Grower, MainGameData.ColonistSkillRookie, 3));
        }

        [Test]
        public void SecondRack_NeedsTenMaterials_AndShipJobsRunOneAtATime()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            Fund(c, 200);
            int have = c.GetStock(MainGameResourceId.Minerals);
            Assert.IsTrue(c.TryStartHydroRackFit(0, out string reason), reason);
            Assert.IsFalse(c.TryStartHydroRackFit(1, out reason), "builders are busy with rack 1");
            StringAssert.Contains("builders are busy", reason);
            Assert.AreEqual(have - 8, c.GetStock(MainGameResourceId.Minerals), "a refused fit costs nothing");
            FinishJob(c);

            int before = c.GetStock(MainGameResourceId.Minerals);
            Assert.IsTrue(c.TryStartHydroRackFit(1, out reason), reason);
            Assert.AreEqual(before - MainGameData.HydroRack2MineralCost, c.GetStock(MainGameResourceId.Minerals));
            Assert.AreEqual(MainGameHydroRackState.Building, c.HydroRackStateOf(1));
            Assert.AreEqual(MainGameColony.HydroFitCrewHours(1), c.HydroRackWeeksTotalOf(1));
            Assert.IsFalse(c.TryStartHydroRackFit(1, out reason));
            StringAssert.Contains("already being fitted", reason);
            FinishJob(c);
            Assert.IsTrue(c.HydroRackCompleteOf(1));
            Assert.AreEqual(2, c.HydroCompleteCount());
            Assert.IsFalse(c.TryStartHydroRackFit(out reason), "both racks are fitted");
            StringAssert.Contains("already fitted", reason);
        }

        [Test]
        public void SecondRack_RefusedWithoutMaterials()
        {
            var c = WithFirstRackOnline();
            while (c.GetStock(MainGameResourceId.Minerals) > 9)
                c.TrySpendStock(MainGameResourceId.Minerals, 1);
            Assert.IsFalse(c.TryStartHydroRackFit(1, out string reason));
            StringAssert.Contains("Need 10 Materials", reason);
            Assert.AreEqual(MainGameHydroRackState.ReadyToFit, c.HydroRackStateOf(1));
        }

        [Test]
        public void TwoRacks_BothFeedTheColony_PerRackLevelYield()
        {
            var c = WithFirstRackOnline();
            Assert.IsTrue(c.TryStartHydroRackFit(1, out string reason), reason);
            FinishJob(c);
            Assert.AreEqual(2, c.HydroCompleteCount());
            c.StaffHydroRack();
            var op0 = c.HydroOperatorFor(0);
            var op1 = c.HydroOperatorFor(1);
            Assert.IsNotNull(op0);
            Assert.IsNotNull(op1, "a second Grower or Generalist is put on the second rack");
            Assert.AreNotSame(op0, op1);
            int expect = MainGameColony.HydroYieldFor(op0, 1) + MainGameColony.HydroYieldFor(op1, 1);
            Assert.AreEqual(expect, c.ForecastHydroYield());
            int food = c.Rations;
            var log = c.EndWeek();
            // 12 colonists eat 84; both racks harvest.
            Assert.AreEqual(food - 84 + expect, c.Rations, string.Join(" | ", log));
            StringAssert.Contains($"+{expect} rations from the Hydroponics Racks", string.Join(" | ", log));
        }

        [Test]
        public void Upgrade_NeedsAnOnlineRack_CostsMaterialsAndShifts_KeepsProducing()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            Fund(c, 200);
            Assert.IsFalse(c.TryStartHydroRackUpgrade(0, out string reason), "not fitted yet");
            StringAssert.Contains("fitted and online", reason);
            Assert.IsFalse(c.CanUpgradeHydroRack(0));
            Assert.IsTrue(c.TryStartHydroRackFit(0, out _));
            Assert.IsFalse(c.TryStartHydroRackUpgrade(0, out reason), "still being fitted");
            FinishJob(c);

            Assert.AreEqual(1, c.HydroRackLevelOf(0));
            Assert.IsTrue(c.CanUpgradeHydroRack(0));
            int have = c.GetStock(MainGameResourceId.Minerals);
            Assert.IsTrue(c.TryStartHydroRackUpgrade(0, out reason), reason);
            Assert.AreEqual(have - MainGameData.HydroRackMk2MineralCost, c.GetStock(MainGameResourceId.Minerals));
            Assert.IsTrue(c.HydroRackUpgradingOf(0));
            Assert.AreEqual(MainGameColony.HydroUpgradeCrewHours(1), c.HydroRackWeeksTotalOf(0));
            Assert.IsFalse(c.TryStartHydroRackUpgrade(0, out reason));
            StringAssert.Contains("already being upgraded", reason);

            var op = c.HydroOperatorFor(0);
            int food = c.Rations;
            c.EndWeek();
            Assert.AreEqual(1, c.HydroRackLevelOf(0), "one week in, still Mk I");
            Assert.AreEqual(food - 84 + MainGameColony.HydroYieldFor(op, 1), c.Rations, "it keeps growing at the old level while the builders work");
            var log = c.EndWeek();
            Assert.AreEqual(2, c.HydroRackLevelOf(0), string.Join(" | ", log));
            StringAssert.Contains("upgraded to Mk II", string.Join(" | ", log));
            Assert.IsFalse(c.HydroRackUpgradingOf(0));

            // Mk III: 12 Materials, 3 shifts, 65 meals at the Trained baseline.
            have = c.GetStock(MainGameResourceId.Minerals);
            Assert.IsTrue(c.TryStartHydroRackUpgrade(0, out reason), reason);
            Assert.AreEqual(have - MainGameData.HydroRackMk3MineralCost, c.GetStock(MainGameResourceId.Minerals));
            Assert.AreEqual(MainGameColony.HydroUpgradeCrewHours(2), c.HydroRackWeeksTotalOf(0));
            FinishJob(c);
            Assert.AreEqual(3, c.HydroRackLevelOf(0));
            Assert.IsFalse(c.CanUpgradeHydroRack(0));
            Assert.IsFalse(c.TryStartHydroRackUpgrade(0, out reason));
            StringAssert.Contains("top level", reason);
        }

        [Test]
        public void Upgrade_RefusedWithoutMaterials_AndWhileAnotherJobRuns()
        {
            var c = WithFirstRackOnline();
            while (c.GetStock(MainGameResourceId.Minerals) > 7)
                c.TrySpendStock(MainGameResourceId.Minerals, 1);
            Assert.IsFalse(c.TryStartHydroRackUpgrade(0, out string reason));
            StringAssert.Contains("Need 8 Materials", reason);
            Assert.AreEqual(1, c.HydroRackLevelOf(0));

            Fund(c, 100);
            Assert.IsTrue(c.TryStartHydroRackFit(1, out _));
            Assert.IsFalse(c.TryStartHydroRackUpgrade(0, out reason));
            StringAssert.Contains("builders are busy", reason);
        }

        [Test]
        public void SaveLoad_KeepsBothRacksAndLevels_AndOldSlotsDefault()
        {
            var c = WithFirstRackOnline();
            Assert.IsTrue(c.TryStartHydroRackUpgrade(0, out _));
            FinishJob(c);
            Assert.AreEqual(2, c.HydroRackLevelOf(0));
            Assert.IsTrue(c.TryStartHydroRackFit(1, out _));
            c.EndWeek();
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            Assert.AreEqual(2, snap.hydroRackLevel);
            Assert.AreEqual((int)MainGameHydroRackState.Building, snap.hydroRack2State);
            Assert.AreEqual(MainGameColony.HydroFitCrewHours(1) / 2, snap.hydroRack2WeeksDone);

            var loaded = MainGameColony.CreateLanding();
            loaded.StartMainGame();
            loaded.ApplySnapshot(JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(snap)), tl => tl.index);
            Assert.AreEqual(MainGameHydroRackState.Complete, loaded.HydroRackStateOf(0));
            Assert.AreEqual(2, loaded.HydroRackLevelOf(0));
            Assert.AreEqual(MainGameHydroRackState.Building, loaded.HydroRackStateOf(1));
            Assert.AreEqual(MainGameColony.HydroFitCrewHours(1) / 2, loaded.HydroRackWeeksDoneOf(1));
            Assert.AreEqual(MainGameColony.HydroFitCrewHours(1), loaded.HydroRackWeeksTotalOf(1));

            // A slot saved by step (a): first rack online, no level or second-rack fields.
            var old = JsonUtility.FromJson<MainGameColonySnapshot>("{\"week\":5,\"rations\":800,\"hydroRackState\":2,\"hydroRackWeeksDone\":2,\"hydroRackWeeksTotal\":2}");
            var d = MainGameColony.CreateLanding();
            d.StartMainGame();
            d.ApplySnapshot(old, tl => tl.index);
            Assert.AreEqual(MainGameHydroRackState.Complete, d.HydroRackStateOf(0));
            Assert.AreEqual(1, d.HydroRackLevelOf(0), "no level saved = Mk I");
            Assert.IsFalse(d.HydroRackUpgradingOf(0));
            Assert.AreEqual(MainGameHydroRackState.ReadyToFit, d.HydroRackStateOf(1), "second rack still a kit");
        }

        [Test]
        public void FoodFix_PointsAtTheSecondRack_ThenAtUpgrades()
        {
            var c = WithFirstRackOnline();
            c.StaffHydroRack();
            StringAssert.Contains("second Hydroponics Rack", c.HydroFoodFix());
            Assert.IsTrue(c.TryStartHydroRackFit(1, out _));
            StringAssert.Contains("still being fitted", c.HydroFoodFix());
            FinishJob(c);
            c.StaffHydroRack();
            StringAssert.Contains("upgrade a Hydroponics Rack to Mk II", c.HydroFoodFix());
        }

        [Test]
        public void Bay_DescribesLevelUpgradeAndNextStep()
        {
            var c = WithFirstRackOnline();
            var bay = StarshipInteriorLayout.Effective(MainGameColony.HydroponicsKitBayIndex, c);
            Assert.AreEqual(StarshipBayKind.HydroponicsRack, bay.Kind);
            StringAssert.Contains("Mk I", bay.Sub);
            StringAssert.Contains("Next: Mk II, 55 meals, 2 water a week, 8 Materials, 24 crew-hours", bay.Description);
            Assert.IsTrue(c.TryStartHydroRackUpgrade(0, out _));
            bay = StarshipInteriorLayout.Effective(MainGameColony.HydroponicsKitBayIndex, c);
            StringAssert.Contains("Mk I → Mk II", bay.Sub);
            FinishJob(c);
            Assert.IsTrue(c.TryStartHydroRackUpgrade(0, out _));
            FinishJob(c);
            bay = StarshipInteriorLayout.Effective(MainGameColony.HydroponicsKitBayIndex, c);
            StringAssert.Contains("Mk III", bay.Sub);
            StringAssert.Contains("Fully upgraded", bay.Description);
        }

        // ── Item 32 (a3) rack water (Brian t81u) ─────────────────────────────

        [Test]
        public void Water_PerShift_RisesModestlyWithTheUpgrade()
        {
            Assert.AreEqual(1, MainGameColony.HydroWaterFor(1));
            Assert.AreEqual(2, MainGameColony.HydroWaterFor(2));
            Assert.AreEqual(3, MainGameColony.HydroWaterFor(3));
            Assert.AreEqual(4, MainGameData.Get(MainGameBuildingId.Oxygen).IceConsumedPerWeek, "the base ice use is untouched");
        }

        [Test]
        public void Water_ARackDrawsFromTheTanksEachShiftItGrows()
        {
            var c = WithFirstRackOnline();
            c.DebugSetWater(10);
            var log = new System.Collections.Generic.List<string>();
            int made = c.HarvestHydroRack(log, true);
            Assert.Greater(made, 0, string.Join("\n", log));
            Assert.AreEqual(10 - MainGameData.HydroRackWaterMk1, c.Water);
            Assert.IsFalse(c.HydroRackNoWaterOf(0));
            c.DebugSetWater(10);
            c.HarvestHydroRack(log, false);
            Assert.AreEqual(10, c.Water, "no harvest (crew not working), no water drawn");
        }

        [Test]
        public void Water_NoWater_StallsTheRack_AndSaysSo()
        {
            var c = WithFirstRackOnline();
            c.DebugSetWater(0);
            c.DebugSetIce(0);
            var log = new System.Collections.Generic.List<string>();
            Assert.AreEqual(0, c.HarvestHydroRack(log, true));
            Assert.IsTrue(c.HydroRackNoWaterOf(0));
            Assert.IsTrue(c.AnyHydroRackNoWater);
            Assert.IsTrue(log.Exists(l => l.Contains("no water")), string.Join("\n", log));
            var bay = MainGameColony.DescribeHydroBay(c, 0);
            StringAssert.Contains("no water", bay.Sub);
            StringAssert.Contains("No water last week", bay.Description);
            StringAssert.Contains("no water", c.HydroFoodFix());
            c.DebugSetWater(5);
            Assert.Greater(c.HarvestHydroRack(log, true), 0, "back to growing once there is water");
            Assert.IsFalse(c.HydroRackNoWaterOf(0));
        }

        [Test]
        public void Water_FallsBackToSpareIce_ButNotTheAirIce()
        {
            var c = WithFirstRackOnline();
            c.DebugSetWater(0);
            c.DebugSetIce(100);
            int ice = c.IceStock;
            Assert.Greater(c.HarvestHydroRack(null, true), 0);
            Assert.AreEqual(ice - 1, c.IceStock, "1 ice melts to 2 water; 1 goes to the rack");
            Assert.AreEqual(MainGameData.WaterPerIce - MainGameData.HydroRackWaterMk1, c.Water);
            Assert.GreaterOrEqual(c.HydroWaterAvailable(), 0);
        }

        [Test]
        public void Water_SaveLoad_KeepsNoWater_OldSlotsReadFalse()
        {
            var c = WithFirstRackOnline();
            c.DebugSetWater(0);
            c.DebugSetIce(0);
            c.HarvestHydroRack(null, true);
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            Assert.IsTrue(snap.hydroRackNoWater);
            var loaded = MainGameColony.CreateLanding();
            loaded.StartMainGame();
            loaded.ApplySnapshot(JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(snap)), t => t.index);
            Assert.IsTrue(loaded.HydroRackNoWaterOf(0));
            var old = JsonUtility.FromJson<MainGameColonySnapshot>("{\"week\":5,\"rations\":800,\"hydroRackState\":2,\"hydroRackWeeksDone\":2,\"hydroRackWeeksTotal\":2}");
            var d = MainGameColony.CreateLanding();
            d.StartMainGame();
            d.ApplySnapshot(old, tl => tl.index);
            Assert.IsFalse(d.HydroRackNoWaterOf(0));
        }
    }
}
