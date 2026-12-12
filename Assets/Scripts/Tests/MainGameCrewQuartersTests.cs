using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.UI;
using NUnit.Framework;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK item 30 (d), Brian t84u: the Starship has 12 bunks that count as beds, and cargo bays can be fitted with more.</summary>
    public class MainGameCrewQuartersTests
    {
        static MainGameColony NewColony()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            return c;
        }

        [Test]
        public void Landing_ShipHasTwelveBunks_ThatCountAsBeds()
        {
            var c = NewColony();
            Assert.AreEqual(12, MainGameData.ShipStartBunks);
            Assert.AreEqual(12, c.ShipBunks());
            Assert.AreEqual(12, c.TotalBeds(), "no Habitat yet, the ship's bunks are the beds");
            Assert.AreEqual(12, c.BaseBeds());
            Assert.AreEqual(0, c.FreeBeds, "12 colonists, 12 bunks");
            Assert.AreEqual(0, MainGameData.CommandPostRestBunks, "the old 4 non-bed rest bunks are superseded");
            Assert.AreEqual(12, MainGameData.CommandPostRestSeats, "Command Post seating is unchanged");
        }

        [Test]
        public void FittingABay_SpendsMaterials_TakesTwoShifts_AndAddsSixBunks()
        {
            var c = NewColony();
            int before = c.GetStock(MainGameResourceId.Minerals);
            Assert.IsTrue(c.TryStartCrewQuartersFit(0, out string why), why);
            Assert.AreEqual(before - 8, c.GetStock(MainGameResourceId.Minerals));
            Assert.AreEqual(MainGameHydroRackState.Building, c.CrewQuartersStateOf(0));
            Assert.AreEqual(12, c.ShipBunks(), "no bunks until the work finishes");
            c.EndWeek();
            Assert.AreEqual(12, c.TotalBeds());
            c.EndWeek();
            Assert.AreEqual(MainGameHydroRackState.Complete, c.CrewQuartersStateOf(0));
            Assert.AreEqual(18, c.ShipBunks());
            Assert.AreEqual(18, c.TotalBeds());
            Assert.AreEqual(6, c.FreeBeds);
        }

        [Test]
        public void TwoFittedBays_ReachTwentyFour_AndOneShipJobRunsAtATime()
        {
            var c = NewColony();
            Assert.IsTrue(c.TryStartCrewQuartersFit(0, out _));
            Assert.IsFalse(c.TryStartCrewQuartersFit(1, out string busy), "one ship job at a time");
            StringAssert.Contains("busy", busy);
            Assert.IsFalse(c.TryStartHydroRackFit(out string busy2), "a rack can't start during a quarters fit");
            StringAssert.Contains("busy", busy2);
            for (int i = 0; i < 6 && c.ShipJobActive; i++) c.EndWeek();
            Assert.IsFalse(c.ShipJobActive);
            Assert.IsTrue(c.TryStartCrewQuartersFit(1, out string why), why);
            for (int i = 0; i < 6 && c.ShipJobActive; i++) c.EndWeek();
            Assert.AreEqual(24, c.ShipBunks());
            Assert.IsFalse(c.TryStartCrewQuartersFit(1, out _), "already fitted");
        }

        [Test]
        public void FitNeedsMaterials_AndOnlyTheFourMarkedBaysCanBeFitted()
        {
            var c = NewColony();
            c.TrySpendStock(MainGameResourceId.Minerals, c.GetStock(MainGameResourceId.Minerals));
            Assert.IsFalse(c.TryStartCrewQuartersFit(0, out string why));
            StringAssert.Contains("Need 8 Materials", why);
            Assert.IsFalse(c.TryStartCrewQuartersFit(4, out _), "only four bays");
            Assert.IsFalse(c.TryStartCrewQuartersFit(-1, out _));
            Assert.AreEqual(-1, MainGameColony.CrewQuartersForBay(MainGameColony.HydroponicsKitBayIndex), "the hydro bays stay racks");
            Assert.AreEqual(-1, MainGameColony.CrewQuartersForBay(MainGameColony.HydroponicsKitBayIndex2));
            foreach (int bay in MainGameColony.CrewQuartersBayIndices)
                Assert.AreEqual(StarshipBayKind.PackedCargo, StarshipInteriorLayout.Bays[bay].Kind, "they start as packed cargo");
            Assert.AreEqual(4, StarshipInteriorLayout.CountEffective(StarshipBayKind.PackedCargo, c), "the rest of the colony kit stays packed");
        }

        [Test]
        public void Cutaway_ShowsKitThenFittingThenQuarters()
        {
            var c = NewColony();
            int bay = MainGameColony.CrewQuartersBayIndices[0];
            var kit = StarshipInteriorLayout.Effective(bay, c);
            Assert.AreEqual(StarshipBayKind.CrewQuartersKit, kit.Kind);
            StringAssert.Contains("Fit 6 bunks", kit.Sub);
            StringAssert.Contains("8 Materials", kit.Description);
            Assert.IsFalse(kit.Locked);
            c.TryStartCrewQuartersFit(0, out _);
            var fitting = StarshipInteriorLayout.Effective(bay, c);
            StringAssert.Contains("Fitting", fitting.Sub);
            for (int i = 0; i < 4 && c.ShipJobActive; i++) c.EndWeek();
            var done = StarshipInteriorLayout.Effective(bay, c);
            Assert.AreEqual(StarshipBayKind.CrewQuarters, done.Kind);
            StringAssert.Contains("+6 bunks", done.Sub);
            StringAssert.Contains("18", done.Description);
        }

        [Test]
        public void BedsGoal_CountsShipBunks_TwoBaysReachTwenty()
        {
            var c = NewColony();
            Assert.Less(c.BaseBeds(), MainGameData.BedsGoal);
            c.TryStartCrewQuartersFit(0, out _);
            for (int i = 0; i < 4 && c.ShipJobActive; i++) c.EndWeek();
            Assert.AreEqual(18, c.BaseBeds());
            Assert.Less(c.BaseBeds(), MainGameData.BedsGoal, "12 + one bay is still short of the goal");
            c.TryStartCrewQuartersFit(1, out _);
            for (int i = 0; i < 4 && c.ShipJobActive; i++) c.EndWeek();
            Assert.AreEqual(24, c.BaseBeds());
            Assert.GreaterOrEqual(c.BaseBeds(), MainGameData.BedsGoal, "12 + two bays = 24 clears the 20-bed goal");
            c.TryStartCrewQuartersFit(2, out _);
            for (int i = 0; i < 4 && c.ShipJobActive; i++) c.EndWeek();
            Assert.GreaterOrEqual(c.BaseBeds(), MainGameData.BedsGoal, "12 + three bays = 30 also clears it");
            // Two Habitat Domes (20) on top of the ship's 12 also clear it; one Dome (22) does not.
            var d = NewColony();
            d.DebugPlaceComplete(5, MainGameBuildingId.Habitat);
            Assert.AreEqual(22, d.BaseBeds());
            Assert.GreaterOrEqual(d.BaseBeds(), MainGameData.BedsGoal, "one Dome (22) clears the 20-bed goal");
            d.DebugPlaceComplete(6, MainGameBuildingId.Habitat);
            Assert.AreEqual(32, d.BaseBeds());
            Assert.GreaterOrEqual(d.BaseBeds(), MainGameData.BedsGoal);
        }

        [Test]
        public void ShipBunks_HouseTheCrew_NoUnhousedPenalty_AndNoCrampedPenalty()
        {
            var c = NewColony();
            Assert.GreaterOrEqual(c.TotalBeds(), c.Roster.Count);
            c.DebugAddSettlers(3);
            Assert.AreEqual(0, c.FreeBeds, "15 people, 12 beds: none free");
            c.TryStartCrewQuartersFit(0, out _);
            for (int i = 0; i < 4 && c.ShipJobActive; i++) c.EndWeek();
            Assert.AreEqual(3, c.FreeBeds, "a fitted bay houses the newcomers like Habitat beds would");
            Assert.AreEqual(18, c.TotalBeds());
        }

        [Test]
        public void SaveLoad_Roundtrip_KeepsFittedBays_AndOldSlotsDefaultToTwelveBunks()
        {
            var c = NewColony();
            c.TryStartCrewQuartersFit(0, out _);
            for (int i = 0; i < 4 && c.ShipJobActive; i++) c.EndWeek();
            c.TryStartCrewQuartersFit(1, out _);
            c.EndWeek();
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            Assert.AreEqual((int)MainGameHydroRackState.Complete, snap.crewQuartersState[0]);
            Assert.AreEqual((int)MainGameHydroRackState.Building, snap.crewQuartersState[1]);

            var loaded = NewColony();
            loaded.ApplySnapshot(JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(snap)), t => t.index);
            Assert.AreEqual(MainGameHydroRackState.Complete, loaded.CrewQuartersStateOf(0));
            Assert.AreEqual(MainGameHydroRackState.Building, loaded.CrewQuartersStateOf(1));
            Assert.AreEqual(MainGameColony.CrewQuartersCrewHours / 2, loaded.CrewQuartersWeeksDoneOf(1));
            Assert.AreEqual(18, loaded.ShipBunks());
            Assert.IsTrue(loaded.CrewQuartersJobActive);

            // Old slot: no quarters fields at all.
            var old = JsonUtility.FromJson<MainGameColonySnapshot>("{\"week\":3,\"rations\":900}");
            var d = NewColony();
            d.TryStartCrewQuartersFit(2, out _);
            d.ApplySnapshot(old, t => t.index);
            Assert.AreEqual(12, d.ShipBunks(), "old slots load with the 12 ship bunks");
            Assert.AreEqual(12, d.TotalBeds());
            for (int q = 0; q < MainGameColony.CrewQuartersCount; q++)
                Assert.AreEqual(MainGameHydroRackState.ReadyToFit, d.CrewQuartersStateOf(q));
        }

        [Test]
        public void Restore_NeverKeepsTwoShipJobs()
        {
            var c = NewColony();
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            snap.crewQuartersState = new[] { 1, 1, 0, 0 };
            snap.crewQuartersWeeksDone = new[] { 0, 0, 0, 0 };
            snap.crewQuartersWeeksTotal = new[] { 2, 2, 0, 0 };
            var d = NewColony();
            d.ApplySnapshot(snap, t => t.index);
            Assert.AreEqual(MainGameHydroRackState.Building, d.CrewQuartersStateOf(0));
            Assert.AreEqual(MainGameHydroRackState.ReadyToFit, d.CrewQuartersStateOf(1));
        }

        [Test]
        public void FitNeedsABuilderInsideTheShip_AndWaitsOtherwise()
        {
            var c = NewColony();
            c.TryStartCrewQuartersFit(0, out _);
            foreach (var col in c.Roster) col.TrySetState(ColonistState.Resting, c.Week);
            var log = new List<string>();
            c.TickCrewQuarters(log, advance: true);
            Assert.AreEqual(0, c.CrewQuartersWeeksDoneOf(0), "no builder aboard, no progress");
            Assert.IsTrue(log.Exists(l => l.Contains("needs a Builder or Generalist inside the ship")));
        }
    }
}
