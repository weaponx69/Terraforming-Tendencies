using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using NUnit.Framework;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK item 32 (b) reactor tiers, Power Cable, storm power and scram (APPROVED Brian t81u).</summary>
    public class MainGameReactorTests
    {
        /// <summary>A landing colony on a straight line of 24 tiles (distance = |a − b|), Command Post on tile 0.</summary>
        static MainGameColony Line()
        {
            var c = MainGameColony.CreateLanding();
            while (c.Board.Tiles.Count < 24)
                c.Board.Tiles.Add(new MainGameTile { Index = c.Board.Tiles.Count });
            c.SetDistanceFn((a, b) => System.Math.Abs(a - b));
            c.StartMainGame();
            c.AddStock(MainGameResourceId.Minerals, 300);
            return c;
        }

        [Test]
        public void TierStats_MatchTheApprovedTable()
        {
            var k = MainGameData.Get(MainGameBuildingId.Kilopower);
            Assert.AreEqual("Kilopower Unit", k.DisplayName);
            Assert.AreEqual(2, k.PowerOutput);
            Assert.AreEqual(2, k.BuildWeeks);
            Assert.AreEqual(0, MainGameData.MineralCost(MainGameBuildingId.Kilopower));
            Assert.IsFalse(k.NeedsPower);
            var s = MainGameData.Get(MainGameBuildingId.SmallReactor);
            Assert.AreEqual("Small Nuclear Reactor", s.DisplayName, "tier 2 reuses the existing building");
            Assert.AreEqual(3, s.PowerOutput);
            Assert.AreEqual(3, s.BuildWeeks);
            Assert.AreEqual(40, MainGameData.MineralCost(MainGameBuildingId.SmallReactor));
            var r = MainGameData.Get(MainGameBuildingId.ColonyReactor);
            Assert.AreEqual(5, r.PowerOutput);
            Assert.AreEqual(4, r.BuildWeeks);
            Assert.AreEqual(60, MainGameData.MineralCost(MainGameBuildingId.ColonyReactor));
            var cable = MainGameData.Get(MainGameBuildingId.PowerCable);
            Assert.AreEqual(0, cable.PowerOutput);
            Assert.AreEqual(1, cable.BuildWeeks);
            Assert.IsFalse(cable.NeedsPower);
            Assert.AreEqual(4, MainGameData.MineralCost(MainGameBuildingId.PowerCable));

            Assert.AreEqual(new[] { 1, 2, 3 }, new[] { MainGameColony.ReactorTier(MainGameBuildingId.Kilopower), MainGameColony.ReactorTier(MainGameBuildingId.SmallReactor), MainGameColony.ReactorTier(MainGameBuildingId.ColonyReactor) });
            Assert.AreEqual(new[] { 4, 6, 8 }, new[] { MainGameColony.ReactorExclusionTiles(MainGameBuildingId.Kilopower), MainGameColony.ReactorExclusionTiles(MainGameBuildingId.SmallReactor), MainGameColony.ReactorExclusionTiles(MainGameBuildingId.ColonyReactor) });
            Assert.AreEqual(new[] { 6, 8, 10 }, new[] { MainGameColony.ReactorCautionTiles(MainGameBuildingId.Kilopower), MainGameColony.ReactorCautionTiles(MainGameBuildingId.SmallReactor), MainGameColony.ReactorCautionTiles(MainGameBuildingId.ColonyReactor) });
            Assert.AreEqual(new[] { 5, 8, 10 }, new[] { MainGameColony.ReactorCautionLoss(MainGameBuildingId.Kilopower), MainGameColony.ReactorCautionLoss(MainGameBuildingId.SmallReactor), MainGameColony.ReactorCautionLoss(MainGameBuildingId.ColonyReactor) });
            Assert.IsFalse(MainGameColony.IsReactor(MainGameBuildingId.PowerCable));
            foreach (var id in new[] { MainGameBuildingId.Kilopower, MainGameBuildingId.SmallReactor, MainGameBuildingId.ColonyReactor })
            {
                Assert.IsTrue(MainGameHazardData.BuildingIsStrong(id), id.ToString());
                StringAssert.Contains("Tier " + MainGameColony.ReactorTier(id), MainGameColony.ReactorTierLine(id));
            }
            StringAssert.Contains("0 Materials", MainGameColony.KilopowerCardText());
            StringAssert.Contains("tier 2", MainGameColony.SmallReactorCardText());
            StringAssert.Contains("60 Materials", MainGameColony.ColonyReactorCardText());
            StringAssert.Contains("2 Materials a tile", MainGameColony.PowerCableCardText());
            StringAssert.Contains("Connect Power", MainGameColony.PowerCableCardText());
        }

        [Test]
        public void NewIds_AreAppendedAfterTheSmallReactor()
        {
            Assert.AreEqual((int)MainGameBuildingId.SmallReactor + 1, (int)MainGameBuildingId.Kilopower);
            Assert.AreEqual((int)MainGameBuildingId.SmallReactor + 2, (int)MainGameBuildingId.ColonyReactor);
            Assert.AreEqual((int)MainGameBuildingId.SmallReactor + 3, (int)MainGameBuildingId.PowerCable);
            Assert.AreEqual(12, (int)MainGameResearchId.ColonyReactor);
        }

        [Test]
        public void Cards_MapToTheirBuildings()
        {
            foreach (var (path, id) in new[] { ("Cards/KilopowerCard", MainGameBuildingId.Kilopower),
                ("Cards/ColonyReactorCard", MainGameBuildingId.ColonyReactor), ("Cards/PowerCableCard", MainGameBuildingId.PowerCable),
                ("Cards/SmallReactorCard", MainGameBuildingId.SmallReactor) })
            {
                var card = Resources.Load<GameDevTV.RTS.Player.UnlockBuildingCardSO>(path);
                Assert.IsNotNull(card, path);
                Assert.IsNotNull(card.buildingToUnlock, path);
                Assert.IsTrue(MainGameCardMap.TryGetMainGameId(card, out var got) && got == id, path + " → " + got);
                Assert.IsTrue(MainGameCardMap.TryGetMainGameId(card.buildingToUnlock, out var gotB) && gotB == id, path + " building → " + gotB);
            }
        }

        [Test]
        public void Kilopower_InTheHandFromLanding_OneUnitOnly_PackedBackOnDemolish()
        {
            var c = Line();
            Assert.IsTrue(c.Unlocked.Contains(MainGameBuildingId.Kilopower), "deploy card from landing");
            Assert.IsTrue(c.Unlocked.Contains(MainGameBuildingId.PowerCable), "the cable ships with tier 1");
            Assert.IsTrue(c.KilopowerInCargo);
            int mats = c.GetStock(MainGameResourceId.Minerals);
            Assert.IsTrue(c.TryPlace(6, MainGameBuildingId.Kilopower, out string why), why);
            Assert.AreEqual(mats, c.GetStock(MainGameResourceId.Minerals), "0 Materials");
            Assert.IsFalse(c.KilopowerInCargo);
            Assert.IsFalse(c.Unlocked.Contains(MainGameBuildingId.Kilopower), "card leaves the hand");
            Assert.IsFalse(c.Preview(12, MainGameBuildingId.Kilopower, out why));
            StringAssert.Contains("already deployed", why);
            Assert.IsTrue(c.TryDemolishTile(6, MainGameBuildingId.None, true, false, out _, out why), why);
            Assert.IsTrue(c.KilopowerInCargo, "taking it down packs it back in the hold");
            Assert.IsTrue(c.Unlocked.Contains(MainGameBuildingId.Kilopower));
        }

        [Test]
        public void Rings_RefuseEachTierInsideItsExclusionFromTheShip()
        {
            var c = Line();
            c.Unlocked.Add(MainGameBuildingId.SmallReactor);
            c.Unlocked.Add(MainGameBuildingId.ColonyReactor);
            foreach (var (id, ex) in new[] { (MainGameBuildingId.Kilopower, 4), (MainGameBuildingId.SmallReactor, 6), (MainGameBuildingId.ColonyReactor, 8) })
            {
                Assert.IsFalse(c.Preview(ex - 1, id, out string why), id + " at " + (ex - 1));
                StringAssert.Contains($"at least {ex} tiles", why);
                Assert.IsTrue(c.Preview(ex, id, out why), id + " at " + ex + ": " + why);
            }
        }

        [Test]
        public void Rings_RefuseOnIceOrADeposit()
        {
            var c = Line();
            c.Board.At(9).Feature = MainGameFeature.Ice;
            Assert.IsFalse(c.Preview(9, MainGameBuildingId.Kilopower, out string why));
            StringAssert.Contains("not on ice", why);
            c.Board.At(10).Revealed = true;
            c.Board.At(10).DepositLeft = 20;
            Assert.IsFalse(c.Preview(10, MainGameBuildingId.Kilopower, out why));
        }

        [Test]
        public void Rings_HomesStayOutOfTheExclusion_ButMaySitInTheCaution()
        {
            var c = Line();
            c.DebugPlaceComplete(12, MainGameBuildingId.Kilopower);
            c.Unlocked.Add(MainGameBuildingId.Habitat);
            Assert.IsFalse(c.Preview(9, MainGameBuildingId.Habitat, out string why));
            StringAssert.Contains("exclusion ring", why);
            c.Preview(8, MainGameBuildingId.Habitat, out why);
            StringAssert.DoesNotContain("exclusion", why ?? "");
            StringAssert.Contains("caution ring", c.ReactorPlacementNote(8, MainGameBuildingId.Habitat));
            Assert.AreEqual("", c.ReactorPlacementNote(5, MainGameBuildingId.Habitat), "outside every ring");
            Assert.AreEqual(5, c.ReactorCautionLossAt(7, out var by));
            Assert.AreEqual(MainGameBuildingId.Kilopower, by);
            Assert.AreEqual(0, c.ReactorCautionLossAt(5, out _));
        }

        [Test]
        public void Caution_ArrivalsHousedInARingLoseSatisfaction_TheShipCrewDoesNot()
        {
            var c = Line();
            var people = new List<(string, ColonistTrait)>();
            for (int i = 0; i < 14; i++) people.Add(("C" + i, i == 0 ? ColonistTrait.Engineer : ColonistTrait.Builder));
            c.DebugSetRoster(people);
            c.DebugPlaceComplete(12, MainGameBuildingId.Kilopower);
            c.DebugPlaceComplete(5, MainGameBuildingId.Habitat);
            Assert.AreEqual(0, c.ReactorCautionColonists(), "the Habitat at 7 tiles is outside the 6-tile caution ring");
            c.DebugPlaceComplete(5, MainGameBuildingId.None);
            c.DebugPlaceComplete(7, MainGameBuildingId.Habitat);
            Assert.AreEqual(2, c.ReactorCautionColonists(), "only the 2 arrivals beyond the 12 landing crew live in Habitats");
            var log = new List<string>();
            c.SettleReactors(log, true);
            Assert.AreEqual(0, c.Roster[0].PendingMorale, "the crew deck is shielded");
            Assert.AreEqual(-MainGameData.KilopowerCautionLoss, c.Roster[12].PendingMorale);
            Assert.AreEqual(-MainGameData.KilopowerCautionLoss, c.Roster[13].PendingMorale);
            Assert.IsTrue(log.Exists(l => l.Contains("caution ring")), string.Join("\n", log));
        }

        [Test]
        public void Caution_AnOperatorWorkingInsideTheRingLosesSatisfaction()
        {
            var c = Line();
            c.DebugPlaceComplete(10, MainGameBuildingId.Kilopower);
            c.DebugPlaceComplete(6, MainGameBuildingId.ScienceLab);
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            snap.roster[1].state = (int)ColonistState.Operating;
            snap.roster[1].jobTile = 6;
            c.ApplySnapshot(snap, t => t.index);
            Assert.AreEqual(1, c.ReactorCautionColonists());
            c.SettleReactors(new List<string>(), true);
            Assert.AreEqual(-MainGameData.KilopowerCautionLoss, c.Roster[1].PendingMorale);
        }

        [Test]
        public void Cable_LinksAFarReactor_AndCountsAsStormPower()
        {
            var c = Line();
            c.DebugPlaceComplete(2, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(8, MainGameBuildingId.Kilopower);
            c.DebugForceStorm(true);
            Assert.IsFalse(c.PowerBesideOxygen(), "6 tiles away and nothing between: not connected");
            Assert.IsFalse(c.IsPowered(2));
            c.DebugPlaceComplete(4, MainGameBuildingId.PowerCable);
            Assert.IsFalse(c.PowerBesideOxygen(), "one cable leaves a 4-tile gap");
            c.DebugPlaceComplete(6, MainGameBuildingId.PowerCable);
            Assert.IsTrue(c.HasGeneratorPath(2));
            Assert.IsTrue(c.PowerBesideOxygen(), "a connected storm-proof source is storm power (Brian t81u)");
            Assert.IsTrue(c.IsPowered(2), "the processor runs in the storm");
            c.Unlocked.Add(MainGameBuildingId.PowerCable);
            Assert.IsTrue(c.Preview(9, MainGameBuildingId.PowerCable, out string why), why);
            Assert.IsTrue(c.Preview(1, MainGameBuildingId.PowerCable, out why), "cables may run right up to the ship: " + why);
        }

        [Test]
        public void Cable_UnderConstruction_DoesNotConduct()
        {
            var c = Line();
            c.DebugPlaceComplete(2, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(6, MainGameBuildingId.Kilopower);
            c.DebugPlaceComplete(4, MainGameBuildingId.None);
            c.DebugForceStorm(true);
            Assert.IsTrue(c.TryPlace(4, MainGameBuildingId.PowerCable, out string why), why);
            Assert.IsFalse(c.HasGeneratorPath(2), "a cable site is not laid yet");
        }

        [Test]
        public void Scram_InAStorm_OutputDrops_AnEngineerRestarts_OncePerStorm()
        {
            var c = Line();
            c.DebugPlaceComplete(2, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(4, MainGameBuildingId.Kilopower);
            c.DebugForceStorm(true);
            Assert.IsTrue(c.PowerBesideOxygen());
            int gen = c.EnergyGeneration();
            c.ScramRoll = () => 0.0;
            var log = new List<string>();
            c.SettleReactors(log, true);
            Assert.IsTrue(c.IsScrammed(4));
            Assert.IsTrue(log.Exists(l => l.Contains("SCRAM")), string.Join("\n", log));
            Assert.AreEqual(gen - MainGameData.KilopowerPowerOutput, c.EnergyGeneration());
            Assert.IsFalse(c.PowerBesideOxygen(), "a scrammed reactor is not storm power");
            Assert.IsFalse(c.IsPowered(2));
            log.Clear();
            c.SettleReactors(log, true);
            Assert.IsFalse(c.IsScrammed(4), "restarted the next week");
            Assert.IsTrue(log.Exists(l => l.Contains("restarted the Kilopower Unit")), string.Join("\n", log));
            Assert.IsTrue(c.PowerBesideOxygen());
            c.SettleReactors(null, true);
            Assert.IsFalse(c.IsScrammed(4), "at most once per storm");
            c.DebugForceStorm(false);
            c.SettleReactors(null, true);
            Assert.IsFalse(c.Board.At(4).ScrammedThisStorm, "the next storm can scram it again");
        }

        [Test]
        public void Scram_NeedsAnEngineerOrGeneralist_AndNeverOutsideAStorm()
        {
            var c = Line();
            c.DebugSetRoster(new[] { ("Ana", ColonistTrait.Builder), ("Bo", ColonistTrait.Grower) });
            c.DebugPlaceComplete(4, MainGameBuildingId.Kilopower);
            c.ScramRoll = () => 0.0;
            c.SettleReactors(null, true);
            Assert.IsFalse(c.IsScrammed(4), "no scram on a clear week");
            c.DebugForceStorm(true);
            c.ScramRoll = () => 0.5;
            c.SettleReactors(null, true);
            Assert.IsFalse(c.IsScrammed(4), "the roll is rare (8%)");
            c.ScramRoll = () => 0.0;
            c.SettleReactors(null, true);
            Assert.IsTrue(c.IsScrammed(4));
            var log = new List<string>();
            c.SettleReactors(log, true);
            Assert.IsTrue(c.IsScrammed(4), "no Engineer or Generalist: it stays down");
            Assert.IsTrue(log.Exists(l => l.Contains("still scrammed")));
        }

        [Test]
        public void Scram_ColonyReactor_IsRarerButTakesTwoShifts()
        {
            Assert.Less(MainGameData.ColonyReactorScramPercent, MainGameData.SmallReactorScramPercent);
            Assert.Less(MainGameData.SmallReactorScramPercent, MainGameData.KilopowerScramPercent);
            var c = Line();
            c.DebugPlaceComplete(12, MainGameBuildingId.ColonyReactor);
            c.DebugForceStorm(true);
            c.ScramRoll = () => 0.0;
            c.SettleReactors(null, true);
            Assert.IsTrue(c.IsScrammed(12));
            c.SettleReactors(null, true);
            Assert.IsTrue(c.IsScrammed(12), "first restart week");
            c.SettleReactors(null, true);
            Assert.IsFalse(c.IsScrammed(12), "second restart week");
        }

        [Test]
        public void ColonyReactor_Research_AfterKeepPlaying_NeedsATier2()
        {
            var c = Line();
            c.DebugSetProgress(MainGameData.MainGameSteps, 40);
            c.DebugPlaceComplete(3, MainGameBuildingId.ScienceLab);
            c.Research.Grant(MainGameResearchId.ScienceLab);
            c.Research.Grant(MainGameResearchId.SabatierFuel);
            c.Research.Grant(MainGameResearchId.SmallNuclearReactor);
            StringAssert.Contains("Keep Playing", c.Research.WhyCannotBegin(MainGameResearchId.ColonyReactor));
            c.BeginTerraformChapter();
            Assert.IsTrue(c.TerraformChapterActive);
            StringAssert.Contains("Small Nuclear Reactor", c.Research.WhyCannotBegin(MainGameResearchId.ColonyReactor));
            c.DebugPlaceComplete(14, MainGameBuildingId.SmallReactor);
            Assert.IsNull(c.Research.WhyCannotBegin(MainGameResearchId.ColonyReactor));
            Assert.AreEqual(MainGameResearchId.ColonyReactor, MainGameTechTree.NodeFor(MainGameBuildingId.ColonyReactor));
        }

        [Test]
        public void SaveLoad_KeepsDeploymentAndScram_AndOldSlotsGetTheCargoCards()
        {
            var c = Line();
            Assert.IsTrue(c.TryPlaceImmediate(6, MainGameBuildingId.Kilopower, out string why), why);
            c.DebugScram(6);
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            Assert.IsTrue(snap.reactorTiersSeen);
            Assert.IsTrue(snap.kilopowerDeployed);
            string json = JsonUtility.ToJson(snap);
            var loaded = Line();
            loaded.ApplySnapshot(JsonUtility.FromJson<MainGameColonySnapshot>(json), t => t.index);
            Assert.IsFalse(loaded.KilopowerInCargo);
            Assert.IsFalse(loaded.Unlocked.Contains(MainGameBuildingId.Kilopower));
            Assert.IsTrue(loaded.IsScrammed(6));
            Assert.IsTrue(loaded.Board.At(6).ScrammedThisStorm);

            // An old slot (before item 32 (b)) has none of the new fields.
            var old = Line();
            var oldSnap = old.CaptureSnapshot(i => new Vector2Int(i, 0));
            oldSnap.reactorTiersSeen = false;
            oldSnap.kilopowerDeployed = false;
            oldSnap.unlocked.Remove((int)MainGameBuildingId.Kilopower);
            oldSnap.unlocked.Remove((int)MainGameBuildingId.PowerCable);
            foreach (var t in oldSnap.tiles) { t.scramLeft = 0; t.scrammedThisStorm = false; }
            var fromOld = Line();
            fromOld.ApplySnapshot(JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(oldSnap)), t => t.index);
            Assert.IsTrue(fromOld.KilopowerInCargo);
            Assert.IsTrue(fromOld.Unlocked.Contains(MainGameBuildingId.Kilopower), "old slots get the Kilopower from the hold");
            Assert.IsTrue(fromOld.Unlocked.Contains(MainGameBuildingId.PowerCable));
            for (int i = 0; i < fromOld.Board.Tiles.Count; i++) Assert.IsFalse(fromOld.IsScrammed(i));
        }
    
        [Test]
        public void NoPowerMarker_ShowsOverProcessorWithoutStormPower_HidesWhenPowered()
        {
            var c = Line();
            Assert.IsFalse(MainGameNoPowerMarker.ShowsFor(c, 2), "no processor yet");
            c.DebugPlaceComplete(2, MainGameBuildingId.Oxygen);
            Assert.IsFalse(c.PowerBesideOxygen());
            Assert.IsTrue(MainGameNoPowerMarker.ShowsFor(c, 2), "processor with no storm-proof power: marker");
            c.DebugPlaceComplete(3, MainGameBuildingId.Solar);
            Assert.IsTrue(c.PowerBesideOxygen(), "solar next to the processor");
            Assert.IsFalse(MainGameNoPowerMarker.ShowsFor(c, 2), "powered: no marker");
        }

        [Test]
        public void NoPowerMarker_PulseRunsAtAboutOneAndAQuarterHz_OnRealTime()
        {
            float period = 1f / MainGameNoPowerMarker.PulseHz;
            Assert.That(MainGameNoPowerMarker.PulseHz, Is.InRange(1f, 1.5f));
            Assert.AreEqual(MainGameNoPowerMarker.PulseWave(0.3f), MainGameNoPowerMarker.PulseWave(0.3f + period), 1e-3f);
            Assert.That(MainGameNoPowerMarker.PulseWave(period * 0.25f), Is.GreaterThan(0.99f));
            Assert.That(MainGameNoPowerMarker.PulseWave(period * 0.75f), Is.LessThan(0.01f));
        }
    }
}
