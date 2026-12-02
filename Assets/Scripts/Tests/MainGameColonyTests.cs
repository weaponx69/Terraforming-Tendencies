using System.Collections.Generic;
using NUnit.Framework;
using GameDevTV.RTS.MainGame;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    public class MainGameColonyTests
    {
        [Test]
        public void BuildingInfo_HabitatHasTenBedsAndOneBuildWeek()
        {
            var info = MainGameData.Get(MainGameBuildingId.Habitat);
            Assert.AreEqual(10, info.Beds);
            Assert.AreEqual(1, info.BuildWeeks);
        }

        [Test]
        public void LandingOxygen_IsFifty()
        {
            Assert.AreEqual(50, MainGameData.LandingOxygen);
        }

        [Test]
        public void O2Need_StartColonists_IsSix()
        {
            var c = MainGameColony.CreateLanding();
            Assert.AreEqual(6, c.O2Need());
        }

        [Test]
        public void Energy_CampFillsPool_OrbitalSpends()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            Assert.GreaterOrEqual(c.Energy, MainGameData.OrbitalScanEnergyCost);
            Assert.IsTrue(c.TrySpendEnergy(MainGameData.OrbitalScanEnergyCost));
            int after = c.Energy;
            Assert.IsFalse(c.TrySpendEnergy(c.Energy + 1));
            Assert.AreEqual(after, c.Energy);
        }

        [Test]
        public void Energy_RefillsFromCampOnEndWeek_StormCutsCamp()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            while (c.TrySpendEnergy(1)) { }
            Assert.AreEqual(0, c.Energy);
            c.EndWeek();
            Assert.AreEqual(MainGameData.CampEnergyGeneration, c.Energy);
            c.DebugForceStorm(true);
            while (c.TrySpendEnergy(1)) { }
            c.EndWeek();
            Assert.AreEqual(0, c.Energy); // camp dark, no generators
        }

        [Test]
        public void EndWeek_PoweredOxygen_AddsNetOxygen()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugPlaceComplete(2, MainGameBuildingId.Aquifer);
            c.DebugPlaceComplete(3, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(4, MainGameBuildingId.Solar);
            c.SetDistanceFn((a, b) =>
            {
                if ((a == 2 && b == 1) || (a == 1 && b == 2)) return 1;
                if ((a == 3 && b == 4) || (a == 4 && b == 3)) return 1;
                return 99;
            });
            c.Board.At(1).Feature = MainGameFeature.Ice;
            c.Board.At(1).DepositLeft = 100;
            c.Board.At(1).Revealed = true;
            int before = c.Oxygen;
            c.EndWeek();
            Assert.Greater(c.Oxygen, before - 6);
        }

        [Test]
        public void TotalBeds_TwoHabitats_IsTwenty()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugPlaceComplete(5, MainGameBuildingId.Habitat);
            c.DebugPlaceComplete(6, MainGameBuildingId.Habitat);
            Assert.AreEqual(20, c.TotalBeds());
        }

        [Test]
        public void Preview_Aquifer_OnIceDepositHex_Refuses()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.Unlocked.Add(MainGameBuildingId.Aquifer);
            c.Board.At(2).Feature = MainGameFeature.Ice;
            c.Board.At(2).DepositLeft = 50;
            c.Board.At(2).Revealed = true;
            c.SetDistanceFn((a, b) => a == b ? 0 : 1);
            Assert.IsFalse(c.Preview(2, MainGameBuildingId.Aquifer, out string reason));
            StringAssert.Contains("beside", reason);
        }

        [Test]
        public void Preview_AquiferTooFarFromIce_Refuses()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.Unlocked.Add(MainGameBuildingId.Aquifer);
            c.Board.At(1).Feature = MainGameFeature.Ice;
            c.Board.At(1).DepositLeft = 50;
            c.Board.At(1).Revealed = true;
            c.SetDistanceFn((a, b) =>
            {
                if (a == b) return 0;
                if ((a == 10 && b == 1) || (a == 1 && b == 10)) return 4;
                return 99;
            });
            Assert.IsFalse(c.Preview(10, MainGameBuildingId.Aquifer, out string reason));
            StringAssert.Contains("3", reason);
        }

        [Test]
        public void Preview_OxygenUnlocked_AllowsPlace()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.Unlocked.Add(MainGameBuildingId.Oxygen);
            Assert.IsTrue(c.Preview(3, MainGameBuildingId.Oxygen, out _));
        }

        [Test]
        public void Preview_Aquifer_RefusesWhenShortOnMinerals()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.Unlocked.Add(MainGameBuildingId.Aquifer);
            c.Board.At(2).Feature = MainGameFeature.Ice;
            c.Board.At(2).DepositLeft = 40;
            c.Board.At(2).Revealed = true;
            c.SetDistanceFn((a, b) => a == b ? 0 : 1);
            while (c.GetStock(MainGameResourceId.Minerals) > 0)
                c.TrySpendStock(MainGameResourceId.Minerals, 1);
            Assert.IsFalse(c.Preview(3, MainGameBuildingId.Aquifer, out string reason));
            StringAssert.Contains("materials", reason);
        }

        [Test]
        public void StoryCheck_AfterIceRevealed_AdvancesToStep1AndUnlocksAquifer()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            Assert.AreEqual(0, c.MainGameStep);
            c.Board.At(2).Feature = MainGameFeature.Ice;
            c.Board.At(2).DepositLeft = 40;
            c.Board.At(2).Revealed = true;
            c.Board.FirstIceTiles.Add(2);
            c.StoryCheck(new System.Collections.Generic.List<string>());
            Assert.AreEqual(1, c.MainGameStep);
            Assert.IsTrue(c.Unlocked.Contains(MainGameBuildingId.Aquifer));
        }

        [Test]
        public void RevealTiles_MarksIceAndAdvancesStory()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.Board.At(3).Feature = MainGameFeature.Ice;
            c.Board.At(3).DepositLeft = 30;
            c.RevealTiles(new[] { 1, 2, 3 });
            Assert.IsTrue(c.Board.At(3).Revealed);
            Assert.AreEqual(1, c.MainGameStep);
        }

        [Test]
        public void SecondIceDrill_TwoAquifersOnFirstPadOnly_IsFalse()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.DebugSetProgress(4, 8);
            c.Board.At(2).Feature = MainGameFeature.Ice;
            c.Board.At(2).DepositLeft = 40;
            c.Board.At(2).Revealed = true;
            c.Board.FirstIceTiles.Add(2);
            c.Board.At(20).Feature = MainGameFeature.Ice;
            c.Board.At(20).DepositLeft = 40;
            c.Board.At(20).Revealed = true;
            c.DebugPlaceComplete(3, MainGameBuildingId.Aquifer);
            c.DebugPlaceComplete(4, MainGameBuildingId.Aquifer);
            c.SetDistanceFn((a, b) =>
            {
                if (a == b) return 0;
                if ((a == 3 && b == 2) || (a == 2 && b == 3)) return 1;
                if ((a == 4 && b == 2) || (a == 2 && b == 4)) return 1;
                return 99;
            });
            Assert.IsFalse(c.SecondIceDrill());
        }

        [Test]
        public void SecondIceDrill_AquiferBesideSecondaryIce_IsTrue()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.DebugSetProgress(4, 8);
            c.Board.At(2).Feature = MainGameFeature.Ice;
            c.Board.At(2).DepositLeft = 40;
            c.Board.At(2).Revealed = true;
            c.Board.FirstIceTiles.Add(2);
            c.Board.At(20).Feature = MainGameFeature.Ice;
            c.Board.At(20).DepositLeft = 40;
            c.Board.At(20).Revealed = true;
            c.DebugPlaceComplete(21, MainGameBuildingId.Aquifer);
            c.SetDistanceFn((a, b) =>
            {
                if (a == b) return 0;
                if ((a == 21 && b == 20) || (a == 20 && b == 21)) return 1;
                return 99;
            });
            Assert.IsTrue(c.SecondIceDrill());
        }

        [Test]
        public void DustStorm_DarkensSolar_WindKeepsOxygenPowered()
        {
            // During storm solar arrays stop conducting; wind within reach keeps oxygen up.
            var c = MainGameColony.CreateLanding();
            c.DebugPlaceComplete(3, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(9, MainGameBuildingId.Solar);
            c.DebugPlaceComplete(2, MainGameBuildingId.WindTurbine);
            c.SetDistanceFn((a, b) =>
            {
                if (a == b) return 0;
                if ((a == 3 && b == 2) || (a == 2 && b == 3)) return 1;
                return 99;
            });
            Assert.IsTrue(c.IsPowered(3));
            c.DebugForceStorm(true);
            Assert.IsTrue(c.IsPowered(3));
            c.Board.At(2).Building = MainGameBuildingId.None;
            Assert.IsFalse(c.IsPowered(3));
        }

        [Test]
        public void IsPowered_CampPowersOxygen_UntilStorm_ThenNeedsAdjacentGenerator()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugPlaceComplete(3, MainGameBuildingId.Oxygen);
            Assert.IsTrue(c.IsPowered(3)); // camp
            c.DebugForceStorm(true);
            Assert.IsFalse(c.IsPowered(3));
            c.DebugPlaceComplete(2, MainGameBuildingId.WindTurbine);
            c.SetDistanceFn((a, b) =>
            {
                if (a == b) return 0;
                if ((a == 3 && b == 2) || (a == 2 && b == 3)) return 1;
                return 99;
            });
            Assert.IsTrue(c.IsPowered(3));
        }

        [Test]
        public void IsPowered_GeneratorTwoHops_ViaConductor()
        {
            // Tile 1 Geo — 2 Habitat — 3 Oxygen; Dist ortho 1 between pairs.
            var c = MainGameColony.CreateLanding();
            c.DebugForceStorm(true);
            c.DebugPlaceComplete(1, MainGameBuildingId.WindTurbine);
            c.DebugPlaceComplete(2, MainGameBuildingId.Habitat);
            c.DebugPlaceComplete(3, MainGameBuildingId.Oxygen);
            c.SetDistanceFn((a, b) =>
            {
                if (a == b) return 0;
                int d = System.Math.Abs(a - b);
                return d == 1 ? 1 : 99;
            });
            Assert.IsTrue(c.IsPowered(3)); // path Geo-Habitat-Oxygen
        }

        [Test]
        public void TryPlaceImmediate_AquiferAdvancesToStep2Unlocks()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.Board.At(2).Feature = MainGameFeature.Ice;
            c.Board.At(2).DepositLeft = 40;
            c.Board.At(2).Revealed = true;
            c.StoryCheck(new System.Collections.Generic.List<string>());
            Assert.AreEqual(1, c.MainGameStep);
            c.SetDistanceFn((a, b) =>
            {
                if (a == b) return 0;
                if ((a == 3 && b == 2) || (a == 2 && b == 3)) return 1;
                return 99;
            });
            Assert.IsTrue(c.TryPlaceImmediate(3, MainGameBuildingId.Aquifer, out _));
            Assert.AreEqual(2, c.MainGameStep);
            Assert.IsTrue(c.Unlocked.Contains(MainGameBuildingId.Oxygen));
            Assert.IsFalse(c.Unlocked.Contains(MainGameBuildingId.Solar));
        }

        [Test]
        public void EndWeek_MineSource_CreditsMineralsAndDepletesDeposit()
        {
            var c = MainGameColony.CreateLanding();
            int deposit = 100;
            c.RegisterMineSource(MainGameResourceId.Minerals, want =>
            {
                int g = System.Math.Min(want, deposit);
                deposit -= g;
                return g;
            });
            c.EndWeek();
            Assert.AreEqual(MainGameData.MineHarvestPerWeek, c.GetStock(MainGameResourceId.Minerals));
            Assert.AreEqual(100 - MainGameData.MineHarvestPerWeek, deposit);
        }

        [Test]
        public void MarkResourceKnown_TracksTypedDeposits()
        {
            var c = MainGameColony.CreateLanding();
            Assert.IsFalse(c.KnowsResource(MainGameResourceId.Iron));
            c.MarkResourceKnown(MainGameResourceId.Iron);
            Assert.IsTrue(c.KnowsResource(MainGameResourceId.Iron));
            Assert.IsTrue(c.KnownResources.Contains(MainGameResourceId.Iron));
        }

        [Test]
        public void MainGameCardMap_AquiferUnlock_IsWaterIce_NotIronMine()
        {
            var aquifer = Resources.Load<GameDevTV.RTS.Player.UnlockBuildingCardSO>("Cards/WaterIceAquiferCard");
            var iron = Resources.Load<GameDevTV.RTS.Player.UnlockBuildingCardSO>("Cards/IronOreExtractorCard");
            Assume.That(aquifer != null && iron != null);

            Assert.IsTrue(MainGameCardMap.TryGetMainGameId(aquifer, out var id) && id == MainGameBuildingId.Aquifer);
            Assert.IsFalse(MainGameCardMap.TryGetMainGameId(iron, out var bad) && bad == MainGameBuildingId.Aquifer);
            StringAssert.Contains("Aquifer", aquifer.buildingToUnlock.Name);
            StringAssert.Contains("Iron", iron.buildingToUnlock.Name);
        }

        [Test]
        public void HaulWeeks_GrowsWithDistance_CloserBuildingShortensTheJob()
        {
            Assert.AreEqual(0, MainGameData.HaulWeeks(1));
            Assert.AreEqual(0, MainGameData.HaulWeeks(2));
            Assert.AreEqual(1, MainGameData.HaulWeeks(4));
            Assert.AreEqual(3, MainGameData.HaulWeeks(8));

            var far = MainGameColony.CreateLanding();
            far.Unlocked.Add(MainGameBuildingId.Habitat);
            far.SetDistanceFn((a, b) =>
            {
                if (a == b) return 0;
                if ((a == 5 && b == 0) || (a == 0 && b == 5)) return 8;
                if ((a == 5 && b == 4) || (a == 4 && b == 5)) return 2;
                return 6;
            });
            Assert.IsTrue(far.TryPlace(5, MainGameBuildingId.Habitat, out _));
            Assert.AreEqual(1 + MainGameData.HaulWeeks(8), far.Board.Sites[0].WeeksTotal);
            far.EndWeek();
            Assert.AreEqual(1, far.Board.Sites[0].WeeksDone);
            Assert.AreEqual(4, far.Board.Sites[0].WeeksTotal);

            far.DebugPlaceComplete(4, MainGameBuildingId.WindTurbine);
            far.EndWeek();
            Assert.AreEqual(0, far.Board.Sites.Count);
            Assert.AreEqual(MainGameBuildingId.Habitat, far.Board.At(5).Building);

            var near = MainGameColony.CreateLanding();
            near.Unlocked.Add(MainGameBuildingId.Habitat);
            near.DebugPlaceComplete(4, MainGameBuildingId.WindTurbine);
            near.SetDistanceFn((a, b) =>
            {
                if (a == b) return 0;
                if ((a == 5 && b == 4) || (a == 4 && b == 5)) return 2;
                if ((a == 5 && b == 0) || (a == 0 && b == 5)) return 8;
                return 6;
            });
            Assert.IsTrue(near.TryPlace(5, MainGameBuildingId.Habitat, out _));
            Assert.AreEqual(1, near.Board.Sites[0].WeeksTotal);
        }

        [Test]
        public void ResourceIdUtil_ParsesDepositTypeNames()
        {
            Assert.IsTrue(MainGameResourceIdUtil.TryParse("Minerals", out var m));
            Assert.AreEqual(MainGameResourceId.Minerals, m);
            Assert.IsTrue(MainGameResourceIdUtil.TryParse("Materials", out var mat));
            Assert.AreEqual(MainGameResourceId.Minerals, mat);
            Assert.AreEqual("Materials", MainGameResourceIdUtil.ToTypeName(MainGameResourceId.Minerals));
            Assert.IsTrue(MainGameResourceIdUtil.TryParse("gas", out var g));
            Assert.AreEqual(MainGameResourceId.Gas, g);
            Assert.IsFalse(MainGameResourceIdUtil.TryParse("Ice", out _));
        }

        static MainGameColony CrewJobColony(int satisfaction)
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetCrew(satisfaction, MainGameData.FaithStart);
            c.SetSupplyDistanceFn(_ => 0);
            c.DebugPlaceComplete(3, MainGameBuildingId.Oxygen);
            c.DebugSetIce(20);
            c.Board.Sites.Add(new MainGameSite
            {
                Tile = 5,
                Id = MainGameBuildingId.Habitat,
                WeeksDone = 0,
                WeeksTotal = 2
            });
            return c;
        }

        [Test]
        public void EndWeek_SatisfactionBelowThreshold_CrewDoesNotWork()
        {
            var c = CrewJobColony(39);
            int air = c.Oxygen;
            c.EndWeek();
            Assert.AreEqual(0, c.Board.Sites[0].WeeksDone);
            Assert.AreEqual(MainGameBuildingId.None, c.Board.At(5).Building);
            Assert.AreEqual(air - c.O2Need(), c.Oxygen);
            Assert.AreEqual(20, c.IceStock);
        }

        [Test]
        public void EndWeek_SatisfactionAtThreshold_CrewWorks()
        {
            var c = CrewJobColony(40);
            int air = c.Oxygen;
            c.EndWeek();
            Assert.AreEqual(0, c.Board.Sites.Count);
            Assert.AreEqual(MainGameBuildingId.Habitat, c.Board.At(5).Building);
            Assert.AreEqual(air + MainGameData.Get(MainGameBuildingId.Oxygen).OxygenProducedPerWeek - c.O2Need(), c.Oxygen);
        }

        [Test]
        public void EndWeek_CriticalAir_ThenCoveredNeeds_MovesSatisfaction()
        {
            var starved = MainGameColony.CreateLanding();
            starved.DebugSetOxygen(0);
            starved.EndWeek();
            Assert.AreEqual(MainGameData.SatisfactionStart - MainGameData.AirCriticalSatisfactionLoss
                + MainGameData.DayOffMoraleGain, starved.Satisfaction);

            var covered = MainGameColony.CreateLanding();
            covered.DebugSetCrew(starved.Satisfaction, MainGameData.FaithStart);
            covered.DebugLandShuttle();
            covered.DebugPlaceComplete(5, MainGameBuildingId.Habitat);
            covered.DebugPlaceComplete(6, MainGameBuildingId.Habitat);
            covered.EndWeek();
            Assert.AreEqual(starved.Satisfaction + MainGameData.NeedsMetSatisfactionGain
                + MainGameData.DayOffMoraleGain, covered.Satisfaction);
        }

        [Test]
        public void EndWeek_QuietWeekLosesFaith_FinishedStepGainsFaith()
        {
            var quiet = MainGameColony.CreateLanding();
            quiet.EndWeek();
            Assert.AreEqual(0, quiet.MainGameStep);
            Assert.AreEqual(MainGameData.FaithStart - MainGameData.QuietWeekFaithLoss, quiet.Faith);

            var found = MainGameColony.CreateLanding();
            found.Board.At(1).Feature = MainGameFeature.Ice;
            found.Board.At(1).DepositLeft = 10;
            found.Board.At(1).Revealed = true;
            found.EndWeek();
            Assert.AreEqual(1, found.MainGameStep);
            Assert.AreEqual(MainGameData.FaithStart + MainGameData.StepAdvancedFaithGain, found.Faith);
        }

        [Test]
        public void EndWeek_SatisfactionZero_CancelsBeforeWin()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetProgress(5, MainGameData.MainGameStormWeeks);
            c.DebugScheduleStorm(0);
            c.DebugSetOxygen(80);
            c.DebugSetCrew(10, MainGameData.FaithStart);
            c.DebugLandShuttle();
            c.EndWeek();
            Assert.IsTrue(c.ContractCancelled);
            StringAssert.Contains("satisfaction", c.ContractMessage);
            Assert.AreEqual(5, c.MainGameStep);
        }

        [Test]
        public void EndWeek_FaithZero_CancelsAndStaysOnStep()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetCrew(MainGameData.SatisfactionStart, 5);
            c.DebugSetOxygen(0);
            c.EndWeek();
            Assert.IsTrue(c.ContractCancelled);
            StringAssert.Contains("faith", c.ContractMessage);
            Assert.AreEqual(0, c.MainGameStep);
        }

        [Test]
        public void EndWeek_FaithZero_WithAirReserves_ExtendsInsteadOfCancel()
        {
            var c = MainGameColony.CreateLanding();
            int need = c.O2Need();
            c.DebugSetCrew(MainGameData.SatisfactionStart, 6);
            c.DebugSetOxygen(MainGameData.AirReserveFaithExtensionThreshold(need) + 10);
            c.EndWeek();
            Assert.IsFalse(c.ContractCancelled);
            Assert.AreEqual(MainGameData.FaithRecoveryFloor, c.Faith);
        }

        [Test]
        public void EndWeek_SteadyWeek_RaisesFaithWhenAirStocked()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetProgress(5, 0);
            c.DebugSetCrew(MainGameData.SatisfactionStart, 40);
            c.DebugPlaceComplete(1, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(2, MainGameBuildingId.WindTurbine);
            c.DebugSetOxygen(80);
            c.DebugSetIce(20);
            c.SetDistanceFn((a, b) => a == b ? 0 : 1);
            int before = c.Faith;
            c.EndWeek();
            Assert.Greater(c.Faith, before - MainGameData.QuietWeekFaithLoss);
        }

        [Test]
        public void EndWeek_StormWithNoAir_CancelsContract()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugForceStorm(true);
            c.DebugSetOxygen(0);
            c.EndWeek();
            Assert.IsTrue(c.ContractCancelled);
            StringAssert.Contains("ran out of air", c.ContractMessage);
            Assert.AreNotEqual(MainGameData.MainGameSteps, c.MainGameStep);
        }

        [Test]
        public void EndWeek_StormHoldWithAirAndFaith_ReachesStepSix()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetProgress(5, MainGameData.MainGameStormWeeks);
            c.DebugScheduleStorm(0);
            c.DebugSetOxygen(80);
            c.DebugPlaceComplete(3, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(4, MainGameBuildingId.WindTurbine);
            c.SetDistanceFn((a, b) => a == b ? 0 : 1);
            c.EndWeek();
            Assert.IsFalse(c.ContractCancelled);
            Assert.Greater(c.Satisfaction, 0);
            Assert.Greater(c.Faith, 0);
            Assert.AreEqual(MainGameData.MainGameSteps, c.MainGameStep);
        }

        [Test]
        public void Stats_Landing_ShowsTheCrewAndTheFirstGoal()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            string stats = c.StatsText();
            StringAssert.Contains("12 people · working", stats);
            StringAssert.Contains("→ Find ice", stats);
            StringAssert.Contains("Beds 0/20", stats);
            StringAssert.Contains("Air 50 · need 6/shift", stats);
            StringAssert.Contains("No build on the board.", stats);
        }

        [Test]
        public void Stats_StoppedCrew_NamesTheWaitingJob()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetCrew(10, 70);
            c.Board.Sites.Add(new MainGameSite
            {
                Tile = 2,
                Id = MainGameBuildingId.Aquifer,
                WeeksDone = 1,
                WeeksTotal = 3
            });
            string stats = c.StatsText();
            StringAssert.Contains("stopped", stats);
            StringAssert.Contains("Waiting on Ice Aquifer · week 1 of 3 done", stats);
        }

        [Test]
        public void Stats_BedsGoal_ShowsHowManyAreReady()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetProgress(3, 4);
            c.DebugPlaceComplete(1, MainGameBuildingId.Habitat);
            c.DebugPlaceComplete(2, MainGameBuildingId.Habitat);
            string stats = c.StatsText();
            StringAssert.Contains("→ Beds 20/20", stats);
            StringAssert.Contains("20 are ready", stats);
            StringAssert.Contains("✓ Find ice", stats);
        }

        [Test]
        public void WeekBriefing_Opening_IsMaraAndNamesTheFirstJob()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            var briefing = MainGameWeekBriefing.Opening(c);
            Assert.AreEqual("Mara Voss", briefing.Speaker);
            Assert.AreEqual(MainGameBriefingTone.Progress, briefing.Tone);
            StringAssert.Contains("lander is down", briefing.Speech);
            StringAssert.Contains("Survey Team", briefing.Speech);
        }

        [Test]
        public void WeekBriefing_AirGain_ForemanSaysWhatMovedAndWhatIsNext()
        {
            var c = MainGameColony.CreateLanding();
            var log = new List<string> { "+12 air. Colonists ran the Atmosphere Processor." };
            var before = new MainGameWeekMemory { Satisfaction = 80, Faith = 80, Oxygen = 40, Step = 0, Storm = false };
            var briefing = MainGameWeekBriefing.Compose(c, log, before);
            Assert.AreEqual(MainGameBriefingTone.Progress, briefing.Tone);
            StringAssert.Contains("Mara Voss", briefing.Speaker);
            StringAssert.Contains("Atmosphere Processor", briefing.Speech);
            StringAssert.Contains("Next:", briefing.Speech);
        }

        [Test]
        public void WeekBriefing_AirCritical_ColonistComesOn()
        {
            var c = MainGameColony.CreateLanding();
            var log = new List<string> { "AIR CRITICAL: not enough oxygen" };
            var before = new MainGameWeekMemory { Satisfaction = 80, Faith = 80, Oxygen = 50, Step = 0, Storm = false };
            var briefing = MainGameWeekBriefing.Compose(c, log, before);
            Assert.AreEqual(MainGameBriefingTone.Concern, briefing.Tone);
            StringAssert.Contains("Ivo Pell", briefing.Speaker);
            StringAssert.Contains("air ran short", briefing.Speech);
        }

        [Test]
        public void WeekBriefing_ContractCancel_IsACrisis()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugForceStorm(true);
            c.DebugSetOxygen(0);
            var log = c.EndWeek();
            var before = new MainGameWeekMemory { Satisfaction = 80, Faith = 80, Oxygen = 50, Step = 0, Storm = false };
            var briefing = MainGameWeekBriefing.Compose(c, log, before);
            Assert.AreEqual(MainGameBriefingTone.Crisis, briefing.Tone);
            StringAssert.Contains("Auditor Kline", briefing.Speaker);
            StringAssert.Contains("cancelled the contract", briefing.Speech);
            StringAssert.Contains("mission is over", briefing.Speech);
        }

        [Test]
        public void WeekBriefing_StormArrivesWithWindmill_AcknowledgesCoverage_NotCampDark()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugPlaceComplete(3, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(2, MainGameBuildingId.WindTurbine);
            c.SetDistanceFn((a, b) =>
            {
                if (a == b) return 0;
                if ((a == 3 && b == 2) || (a == 2 && b == 3)) return 1;
                return 99;
            });
            c.DebugForceStorm(true);
            var log = new List<string> { "+12 air. Colonists ran the Atmosphere Processor." };
            var before = new MainGameWeekMemory { Satisfaction = 80, Faith = 80, Oxygen = 40, Step = 5, Storm = false };
            var briefing = MainGameWeekBriefing.Compose(c, log, before);
            Assert.AreNotEqual(MainGameBriefingTone.Crisis, briefing.Tone);
            StringAssert.DoesNotContain("Camp power is dark", briefing.Speech);
            StringAssert.DoesNotContain("Auditor Kline", briefing.Speaker);
            StringAssert.Contains("Windmill", briefing.Speech);
            StringAssert.Contains("Atmosphere Processor", briefing.Speech);
        }

        [Test]
        public void WeekBriefing_StormArrivesWithoutPower_CorporateCampDark()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugPlaceComplete(3, MainGameBuildingId.Oxygen);
            c.DebugForceStorm(true);
            var before = new MainGameWeekMemory { Satisfaction = 80, Faith = 80, Oxygen = 40, Step = 5, Storm = false };
            var briefing = MainGameWeekBriefing.Compose(c, new List<string>(), before);
            Assert.AreEqual(MainGameBriefingTone.Crisis, briefing.Tone);
            StringAssert.Contains("Auditor Kline", briefing.Speaker);
            StringAssert.Contains("Camp power is dark", briefing.Speech);
        }

        [Test]
        public void CancelledContract_StopsTheClock()
        {
            var go = new GameObject("MainGameTimeLapseTest");
            var previousScale = Time.timeScale;
            try
            {
                var clock = go.AddComponent<MainGameTimeLapse>();
                clock.SetSpeed(MainGameTimeLapse.Speed.Fast);
                clock.EndRun();
                clock.SetSpeed(MainGameTimeLapse.Speed.Normal);
                clock.HoldForBriefing(false);
                clock.TogglePause();
                Assert.IsTrue(clock.RunEnded);
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
                Assert.LessOrEqual(Time.timeScale, 0.01f);
                StringAssert.Contains("CANCELLED", clock.SpeedLabel());
            }
            finally
            {
                Object.DestroyImmediate(go);
                Time.timeScale = previousScale;
            }
        }

        [Test]
        public void PlayBudget_SpendsThree_ThenRefills()
        {
            var b = new MainGamePlayBudget();
            Assert.AreEqual(3, b.Left);
            Assert.IsFalse(b.Spend());
            Assert.IsFalse(b.Spend());
            Assert.AreEqual(1, b.Left);
            Assert.IsTrue(b.Spend());
            Assert.AreEqual(0, b.Left);
            b.Refill();
            Assert.AreEqual(3, b.Left);
        }

        [Test]
        public void PlayBudget_ThirdPlayAdvancesOneDay_ThenPausesAndRefills()
        {
            var go = new GameObject("MainGamePlayBudgetTest");
            var previousScale = Time.timeScale;
            try
            {
                var clock = go.AddComponent<MainGameTimeLapse>();
                clock.SetSpeed(MainGameTimeLapse.Speed.Pause);
                Assert.AreEqual(3, clock.PlaysLeft);
                clock.NotePlay();
                clock.NotePlay();
                Assert.AreEqual(1, clock.PlaysLeft);
                Assert.IsFalse(clock.DayStepPending);
                clock.NotePlay();
                Assert.AreEqual(0, clock.PlaysLeft);
                Assert.IsTrue(clock.DayStepPending);
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);

                clock.TickPendingDayStep();
                Assert.IsTrue(clock.DayStepActive);
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);
                clock.NotePlay(); // free while the day runs
                Assert.AreEqual(0, clock.PlaysLeft);

                float day = MainGameTimeLapse.SecondsPerColonyDay;
                clock.AdvancePlayClock(day * 0.5f);
                Assert.IsTrue(clock.DayStepActive);
                clock.AdvancePlayClock(day * 0.6f);
                Assert.IsFalse(clock.DayStepActive);
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
                Assert.LessOrEqual(Time.timeScale, 0.01f);
                Assert.AreEqual(3, clock.PlaysLeft);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Time.timeScale = previousScale;
            }
        }

        [Test]
        public void PlayBudget_FreeWhileRunning_AndRefillsAfterADay()
        {
            var go = new GameObject("MainGamePlayBudgetTest");
            var previousScale = Time.timeScale;
            try
            {
                var clock = go.AddComponent<MainGameTimeLapse>();
                clock.SetSpeed(MainGameTimeLapse.Speed.Pause);
                clock.NotePlay();
                Assert.AreEqual(2, clock.PlaysLeft);
                clock.SetSpeed(MainGameTimeLapse.Speed.Normal);
                clock.NotePlay();
                clock.NotePlay();
                clock.NotePlay();
                Assert.AreEqual(2, clock.PlaysLeft, "plays while running are free");
                Assert.IsFalse(clock.DayStepPending);
                clock.AdvancePlayClock(MainGameTimeLapse.SecondsPerColonyDay * 1.01f);
                Assert.AreEqual(3, clock.PlaysLeft, "a full running day refills");
            }
            finally
            {
                Object.DestroyImmediate(go);
                Time.timeScale = previousScale;
            }
        }

        [Test]
        public void SaveSlots_NewContinueOverwriteAndProgress()
        {
            string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tt-slots-" + System.Guid.NewGuid().ToString("N"));
            var oldRoot = MainGameSaveSlots.RootOverride;
            int oldActive = MainGameSaveSlots.ActiveSlot;
            MainGameSaveSlots.RootOverride = tmp;
            try
            {
                Assert.IsFalse(MainGameSaveSlots.AnyUsed());
                Assert.IsNull(MainGameSaveSlots.Read(1));
                MainGameSaveSlots.StartNew(1);
                Assert.IsTrue(MainGameSaveSlots.IsUsed(1));
                Assert.IsFalse(MainGameSaveSlots.IsUsed(0));
                Assert.AreEqual(1, MainGameSaveSlots.ActiveSlot);
                MainGameSaveSlots.RecordProgress(3, 7, false, false);
                var info = MainGameSaveSlots.Read(1);
                Assert.AreEqual(3, info.step);
                Assert.AreEqual(7, info.shift);
                Assert.AreEqual("Prologue", info.status);
                MainGameSaveSlots.RecordProgress(MainGameData.MainGameSteps, 19, false, false);
                Assert.AreEqual("Prologue complete", MainGameSaveSlots.Read(1).status);
                MainGameSaveSlots.RecordProgress(MainGameData.MainGameSteps, 20, true, false);
                Assert.AreEqual("Terraforming", MainGameSaveSlots.Read(1).status);
                // overwrite resets the record
                MainGameSaveSlots.StartNew(1);
                Assert.AreEqual(1, MainGameSaveSlots.Read(1).shift);
                // continue picks the slot and leaves a plain notice instead of pretending to restore state
                Assert.IsTrue(MainGameSaveSlots.BeginContinue(1));
                Assert.IsFalse(string.IsNullOrEmpty(MainGameSaveSlots.PendingNotice));
                Assert.IsFalse(MainGameSaveSlots.BeginContinue(2));
                // no active slot = nothing is written
                MainGameSaveSlots.ActiveSlot = -1;
                MainGameSaveSlots.RecordProgress(1, 1, false, false);
                Assert.IsFalse(MainGameSaveSlots.IsUsed(0));
                MainGameSaveSlots.Delete(1);
                Assert.IsFalse(MainGameSaveSlots.AnyUsed());
            }
            finally
            {
                MainGameSaveSlots.PendingNotice = null;
                MainGameSaveSlots.PendingLoad = null;
                MainGameSaveSlots.ActiveSlot = oldActive;
                MainGameSaveSlots.RootOverride = oldRoot;
                try { if (System.IO.Directory.Exists(tmp)) System.IO.Directory.Delete(tmp, true); } catch { }
            }
        }

        [Test]
        public void SaveLoad_GameSnapshotKeepsSurveyDayCountUpgradeQueueAndTerraformMeters()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetProgress(MainGameData.MainGameSteps, 3);
            c.DebugBeginTerraformChapter();
            c.DebugSetClimate(0.21f, -31f, 14f);
            var game = new MainGameGameSnapshot { colony = c.CaptureSnapshot(i => new Vector2Int(i, 0)), depositSeed = 4242 };
            game.world.survey.searching = true;
            game.world.survey.daysRequired = 3f;
            game.world.survey.dayAccum = 7.5f;
            game.world.survey.revealedThrough = 2;
            game.colony.pendingUpgradeJunctures.Add("prologue");

            var back = JsonUtility.FromJson<MainGameGameSnapshot>(JsonUtility.ToJson(game));
            Assert.AreEqual(4242, back.depositSeed);
            Assert.AreEqual(7.5f, back.world.survey.dayAccum, 1e-4f);
            Assert.AreEqual(2, back.world.survey.revealedThrough);

            var d = MainGameColony.CreateLanding();
            d.ApplySnapshot(back.colony, t => t.index);
            Assert.IsTrue(d.TerraformChapterActive);
            Assert.AreEqual(0.21f, d.PlanetAtmosphere, 1e-4f);
            Assert.AreEqual(-31f, d.PlanetTemperature, 1e-4f);
            Assert.AreEqual(14f, d.PlanetWater, 1e-4f);
            Assert.IsTrue(d.HasPendingUpgradeJuncture);
        }

        [Test]
        public void SaveLoad_DepositSeedRepeatsPlacementAndKeepsOuterRandom()
        {
            Random.InitState(1234);
            float outerExpected = Random.value;
            Random.InitState(1234);

            var a = MainGameDepositSeed.Push(77);
            float first1 = Random.value, first2 = Random.Range(0f, 100f);
            MainGameDepositSeed.Pop(a);
            Assert.AreEqual(outerExpected, Random.value, 1e-6f, "the outer random stream is untouched");

            var b = MainGameDepositSeed.Push(77);
            Assert.AreEqual(first1, Random.value, 1e-6f);
            Assert.AreEqual(first2, Random.Range(0f, 100f), 1e-4f);
            MainGameDepositSeed.Pop(b);
            Assert.AreNotEqual(0, MainGameDepositSeed.Current);
        }

        [Test]
        public void SaveLoad_ColonySnapshotRoundTripsThroughJson()
        {
            var c = MainGameColony.CreateLanding();
            c.Roster[0].Morale = 42;
            c.Roster[0].Endurance = 5;
            c.Roster[1].Experience = 9;
            Assert.IsTrue(c.Roster[1].TrySetState(ColonistState.Building, c.Week, 4));
            c.Board.At(3).Revealed = true;
            c.Board.At(4).UpgradeTier = 2;
            c.Board.Sites.Add(new MainGameSite
            {
                Tile = 4, Id = MainGameBuildingId.Habitat, WeeksDone = 1, WeeksTotal = 3, Order = 7
            });
            c.Board.FirstIceTiles.Add(5);
            c.MarkResourceKnown(MainGameResourceId.Iron);
            c.NoteSurveyTrail(new List<int> { 3 });

            var snap = c.CaptureSnapshot(i => new Vector2Int(i, -i));
            string json = JsonUtility.ToJson(snap);
            var back = JsonUtility.FromJson<MainGameColonySnapshot>(json);

            // Same board order.
            var d = MainGameColony.CreateLanding();
            d.ApplySnapshot(back, t => t.index);
            Assert.AreEqual(c.Week, d.Week);
            Assert.AreEqual(c.Rations, d.Rations);
            Assert.AreEqual(c.GetStock(MainGameResourceId.Minerals), d.GetStock(MainGameResourceId.Minerals));
            Assert.AreEqual(c.Roster.Count, d.Roster.Count);
            Assert.AreEqual(42, d.Roster[0].Morale);
            Assert.AreEqual(5, d.Roster[0].Endurance);
            Assert.AreEqual(9, d.Roster[1].Experience);
            Assert.AreEqual(ColonistState.Building, d.Roster[1].State);
            Assert.AreEqual(4, d.Roster[1].JobTile);
            Assert.IsTrue(d.Board.At(3).Revealed);
            Assert.AreEqual(2, d.Board.At(4).UpgradeTier);
            Assert.AreEqual(1, d.Board.Sites.Count);
            Assert.AreEqual(MainGameBuildingId.Habitat, d.Board.Sites[0].Id);
            Assert.AreEqual(7, d.Board.Sites[0].Order);
            Assert.IsTrue(d.Board.FirstIceTiles.Contains(5));
            Assert.IsTrue(d.KnowsResource(MainGameResourceId.Iron));
            Assert.AreEqual(MainGameBuildingId.CommandPost, d.Board.At(0).Building);
            Assert.IsTrue(new List<int>(d.SurveyTrailTiles).Contains(3), "survey trail tile survives the save");
            Assert.AreEqual(1, d.SurveyTrailTiles.Count);

            // A different board order: tiles, sites and jobs follow the map.
            var e = MainGameColony.CreateLanding();
            e.ApplySnapshot(back, t => t.index + 1);
            Assert.AreEqual(MainGameBuildingId.CommandPost, e.Board.At(1).Building);
            Assert.AreEqual(5, e.Board.Sites[0].Tile);
            Assert.AreEqual(5, e.Roster[1].JobTile);
            Assert.IsTrue(e.Board.FirstIceTiles.Contains(6));
            Assert.IsTrue(e.Board.At(4).Revealed);
        }

        [Test]
        public void PlayBudget_SurveyConfirm_IsAPlay_AndNeverStartsTheClock()
        {
            var go = new GameObject("MainGamePlayBudgetTest");
            var previousScale = Time.timeScale;
            try
            {
                var clock = go.AddComponent<MainGameTimeLapse>();
                clock.SetSpeed(MainGameTimeLapse.Speed.Pause);
                clock.NotePlay();
                Assert.AreEqual(2, clock.PlaysLeft);
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
                clock.NotePlay();
                clock.NotePlay(); // the survey confirm as the third play: one day, then paused again
                Assert.IsTrue(clock.DayStepPending);
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
                clock.TickPendingDayStep();
                clock.AdvancePlayClock(MainGameTimeLapse.SecondsPerColonyDay * 1.01f);
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
                Assert.AreEqual(3, clock.PlaysLeft);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Time.timeScale = previousScale;
            }
        }

        [Test]
        public void PlayBudget_ShiftEnd_RefillsPlays_AndKeepsPaused()
        {
            var go = new GameObject("MainGameShiftEndRefillTest");
            var previousScale = Time.timeScale;
            try
            {
                var clock = go.AddComponent<MainGameTimeLapse>();
                clock.SetSpeed(MainGameTimeLapse.Speed.Pause);
                clock.NotePlay();
                Assert.AreEqual(2, clock.PlaysLeft);
                clock.NotifyManualEndWeek();
                Assert.AreEqual(3, clock.PlaysLeft);
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Time.timeScale = previousScale;
            }
        }

        [Test]
        public void PlayBudget_AutomaticWeekReport_StillResumes()
        {
            var go = new GameObject("MainGameAutoWeekResumeTest");
            var previousScale = Time.timeScale;
            try
            {
                var clock = go.AddComponent<MainGameTimeLapse>();
                clock.SetSpeed(MainGameTimeLapse.Speed.Normal);
                clock.NotifyManualEndWeek();
                clock.HoldForBriefing(true);
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
                clock.ReleaseBriefingHold();
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Time.timeScale = previousScale;
            }
        }

        [Test]
        public void Research_CostsWeeks_ThenUnlocksTier()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            Assert.IsTrue(c.Research.IsTierUnlocked(MainGameResearchTier.Tier1));
            Assert.IsFalse(c.Research.IsUnlocked(MainGameResearchId.FasterBuild));
            Assert.IsFalse(c.Research.IsUnlocked(MainGameResearchId.ExtendedSurvey));
            Assert.IsTrue(c.Research.TryBegin(MainGameResearchId.FasterBuild, out _));
            Assert.AreEqual(MainGameData.ResearchWeeks(MainGameResearchId.FasterBuild), c.Research.WeeksRemaining);
            int need = c.Research.WeeksRemaining;
            for (int i = 0; i < need; i++) c.EndWeek();
            Assert.IsTrue(c.Research.IsUnlocked(MainGameResearchId.FasterBuild));
            Assert.AreEqual(0, c.Research.WeeksRemaining);
        }

        [Test]
        public void LandingPick_PrimaryIceWithinFirstObjectiveRange()
        {
            var center = new Vector2Int(64, 48);
            var picked = LandingSiteResourceLayout.PickLandingCell(center, searchRadius: 5);
            var layout = LandingSiteResourceLayout.Create(picked);
            Assert.LessOrEqual(
                layout.PrimaryIceHexDist(),
                LandingSiteResourceLayout.FirstObjectiveIceMaxHex,
                "First ice must be reachable on opening survey without burning the contract.");
        }

        [Test]
        public void LandingLayout_ForHomeCell_MatchesActiveLanding()
        {
            var center = new Vector2Int(32, 32);
            LandingSiteResourceLayout.PickLandingCell(center, 3);
            var fromActive = LandingSiteResourceLayout.ForHomeCell(center);
            Assert.AreEqual(
                LandingSiteResourceLayout.ActiveLandingCell,
                fromActive.CommandCell);
        }

        [Test]
        public void RevealIceTilesForSurvey_Step4_RevealsHiddenIce()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetProgress(4, 10);
            int ice = -1;
            for (int i = 0; i < c.Board.Tiles.Count; i++)
            {
                var t = c.Board.At(i);
                if (t.Feature != MainGameFeature.Ice || t.DepositLeft <= 0 || t.Revealed)
                    continue;
                if (c.Board.FirstIceTiles.Contains(i)) continue;
                ice = i;
                break;
            }
            if (ice < 0) Assert.Inconclusive("No hidden secondary ice on board.");
            c.RevealIceTilesForSurvey(new List<int> { ice });
            Assert.IsTrue(c.Board.At(ice).Revealed, "Survey ice reveal must work at step 4.");
        }

        static void SeedFirstAndSecondIce(MainGameColony c, int first = 2, int second = 10)
        {
            c.Board.At(first).Feature = MainGameFeature.Ice;
            c.Board.At(first).DepositLeft = 40;
            c.Board.At(first).Revealed = true;
            c.Board.FirstIceTiles.Clear();
            c.Board.FirstIceTiles.Add(first);
            c.Board.At(second).Feature = MainGameFeature.Ice;
            c.Board.At(second).DepositLeft = 40;
            c.Board.At(second).Revealed = false;
            c.RefreshSecondIceTiles();
        }

        [Test]
        public void RevealIceTilesForSurvey_BeforeStep4_HoldsSecondIce()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.DebugSetProgress(2, 5);
            SeedFirstAndSecondIce(c);
            Assert.IsTrue(c.ShouldHoldSecondaryIce(10));
            c.RevealIceTilesForSurvey(new List<int> { 2, 10 });
            Assert.IsFalse(c.Board.At(10).Revealed, "Survey must not uncover second ice before step 4.");
            Assert.IsFalse(c.Board.At(10).Lit, "Held second ice must stay unlit so fog can keep the mark.");
            Assert.IsTrue(c.Board.At(2).Revealed);
            Assert.IsFalse(c.SecondIceObjectiveFound);
            Assert.IsFalse(c.ShouldShowAquiferGhost(10));
            Assert.IsTrue(c.ShouldShowAquiferGhost(2));
            Assert.IsFalse(c.HasUnrevealedIce(), "Held second ice must not count as a scan target yet.");
        }

        [Test]
        public void RevealIceTilesForSurvey_Step4_FindsSecondIceAndAsksBuild()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.Unlocked.Add(MainGameBuildingId.Aquifer);
            c.DebugSetProgress(4, 12);
            SeedFirstAndSecondIce(c);
            Assert.IsFalse(c.ShouldHoldSecondaryIce(10));

            string before = c.ObjectiveText(out var suggestBefore, out bool wantSurvey);
            Assert.IsTrue(wantSurvey, before);
            Assert.AreEqual(MainGameBuildingId.None, suggestBefore);
            StringAssert.Contains("Survey Team", before);
            Assert.IsFalse(c.ShouldShowAquiferGhost(10));

            c.RevealIceTilesForSurvey(new List<int> { 10 });
            Assert.IsTrue(c.Board.At(10).Revealed);
            Assert.IsTrue(c.SecondIceObjectiveFound);
            Assert.IsTrue(c.ShouldShowAquiferGhost(10));

            string after = c.ObjectiveText(out var suggestAfter, out bool wantSurveyAfter);
            Assert.IsFalse(wantSurveyAfter, after);
            Assert.AreEqual(MainGameBuildingId.Aquifer, suggestAfter);
            StringAssert.Contains("second Ice Aquifer", after);
        }

        [Test]
        public void Step4_EarlyRevealedSecondIce_StillAsksSurveyAndHidesGhost()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.DebugSetProgress(4, 12);
            SeedFirstAndSecondIce(c);
            c.Board.At(10).Revealed = true; // leaked before the step-4 survey
            Assert.IsTrue(c.AnyRevealedNonFirstIce());
            Assert.IsFalse(c.SecondIceObjectiveFound);
            Assert.IsFalse(c.ShouldShowAquiferGhost(10), "No aquifer ghost until the step-4 survey finds it.");
            string text = c.ObjectiveText(out var suggest, out bool wantSurvey);
            Assert.IsTrue(wantSurvey, text);
            Assert.AreEqual(MainGameBuildingId.None, suggest);
            StringAssert.Contains("Survey Team", text);

            c.RevealIceTilesForSurvey(new List<int> { 10 });
            Assert.IsTrue(c.SecondIceObjectiveFound);
            Assert.IsTrue(c.ShouldShowAquiferGhost(10));
            string after = c.ObjectiveText(out var suggestAfter, out bool wantSurveyAfter);
            Assert.IsFalse(wantSurveyAfter, after);
            Assert.AreEqual(MainGameBuildingId.Aquifer, suggestAfter);
        }

        [Test]
        public void Step4_HiddenSecondIce_AsksSurveyNotBuild()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.DebugSetProgress(4, 12);
            SeedFirstAndSecondIce(c);
            Assert.GreaterOrEqual(c.NewIceTile(), 0);
            string text = c.ObjectiveText(out var suggest, out bool wantSurvey);
            Assert.IsTrue(wantSurvey, "NewIceTile >= 0 must not skip to BUILD.");
            Assert.AreEqual(MainGameBuildingId.None, suggest);
            StringAssert.Contains("Survey Team", text);
        }

        [Test]
        public void SecondIceDrill_StillCountsAquiferAlreadyBesideSecondIce()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.DebugSetProgress(4, 12);
            SeedFirstAndSecondIce(c);
            c.Board.At(10).Revealed = true;
            c.RevealIceTilesForSurvey(new List<int> { 10 });
            c.DebugPlaceComplete(11, MainGameBuildingId.Aquifer);
            c.SetDistanceFn((a, b) =>
            {
                if (a == b) return 0;
                if ((a == 11 && b == 10) || (a == 10 && b == 11)) return 1;
                return 99;
            });
            Assert.IsTrue(c.SecondIceDrill());
        }

        [Test]
        public void PrepareSecondIceForSurvey_RehidesLeakedPadWhenInReach()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.DebugSetProgress(4, 12);
            SeedFirstAndSecondIce(c);
            c.Board.At(10).Revealed = true;
            c.Board.At(10).Lit = true;
            c.SetDistanceFn((a, b) =>
            {
                if (a == b) return 0;
                return 5;
            });
            Assert.IsFalse(c.PrepareSecondIceForSurvey(), "Hidden pad in reach must not request a new seed.");
            Assert.IsFalse(c.Board.At(10).Revealed, "Leaked second ice must hide again so a ? can spawn.");
            Assert.IsFalse(c.Board.At(10).Lit);
            Assert.AreEqual(10, c.NewIceTile());
            Assert.IsFalse(c.SecondIceObjectiveFound);
            Assert.IsFalse(c.ShouldShowAquiferGhost(10));
        }

        [Test]
        public void PrepareSecondIceForSurvey_ReportsSeedNeededWhenNoSecondPad()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.DebugSetProgress(4, 12);
            c.Board.At(2).Feature = MainGameFeature.Ice;
            c.Board.At(2).DepositLeft = 40;
            c.Board.At(2).Revealed = true;
            c.Board.FirstIceTiles.Clear();
            c.Board.FirstIceTiles.Add(2);
            c.RefreshSecondIceTiles();
            c.SetDistanceFn((a, b) => a == b ? 0 : 5);
            Assert.IsTrue(c.PrepareSecondIceForSurvey(), "No hidden non-first ice must request a reachable seed.");
            Assert.IsTrue(c.NewIceTile() < 0);
        }

        [Test]
        public void PrepareSecondIceForSurvey_ReportsSeedNeededWhenOnlyPadIsTooFar()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.DebugSetProgress(4, 12);
            SeedFirstAndSecondIce(c);
            c.SetDistanceFn((a, b) =>
            {
                if (a == b) return 0;
                if (a == 10 || b == 10) return MainGameColony.SecondIceSurveyReachHex + 2;
                return 5;
            });
            Assert.IsTrue(c.PrepareSecondIceForSurvey(), "A pad beyond survey reach from camp must request a closer seed.");
            Assert.AreEqual(10, c.NewIceTile());
        }

        [Test]
        public void RevealTiles_BeforeStep4_StillRevealsFirstIce()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.Board.At(3).Feature = MainGameFeature.Ice;
            c.Board.At(3).DepositLeft = 30;
            c.RevealTiles(new[] { 1, 2, 3 });
            Assert.IsTrue(c.Board.At(3).Revealed);
            Assert.AreEqual(1, c.MainGameStep);
        }

        [Test]
        public void RevealTiles_BeforeStep4_DoesNotLitHeldSecondIce()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.DebugSetProgress(2, 5);
            SeedFirstAndSecondIce(c);
            c.RevealTiles(new[] { 2, 9, 10 });
            Assert.IsFalse(c.Board.At(10).Revealed);
            Assert.IsFalse(c.Board.At(10).Lit);
            Assert.IsTrue(c.Board.At(9).Revealed);
            Assert.IsTrue(c.Board.At(9).Lit);
        }

        // ── Colonist autonomy (docs/specs/2026-11-30-autonomous-colonists-design.md) ──

        [Test]
        public void Roster_Landing_IsTwelveNamedIdleColonists()
        {
            var c = MainGameColony.CreateLanding();
            Assert.AreEqual(MainGameData.StartColonists, c.Roster.Count);
            Assert.AreEqual(MainGameData.StartColonists, c.Colonists);
            Assert.AreEqual("Mara Voss", c.Roster[0].Name);
            foreach (var p in c.Roster)
            {
                Assert.AreEqual(ColonistState.Idle, p.State);
                Assert.AreNotEqual(ColonistTrait.None, p.Traits);
            }
        }

        [Test]
        public void Shuttle_AddsSixNamedColonists()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugScheduleShuttle(0);
            c.EndWeek();
            Assert.AreEqual(MainGameData.StartColonists + MainGameData.MainGameShuttleSize, c.Colonists);
            Assert.AreEqual("Iris Moreau", c.Roster[MainGameData.StartColonists].Name);
        }

        [Test]
        public void SurveyTeam_SurveyorsVolunteerFirst_AndPackRations()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            Assert.IsTrue(c.TryReserveSurveyTeam(3, out string why), why);
            var team = c.SurveyTeam();
            Assert.AreEqual(MainGameData.SurveyTeamSize, team.Count);
            Assert.IsTrue(team.Exists(p => p.Name == "Ava Reyes"));
            Assert.IsTrue(team.Exists(p => p.Name == "Malik Haddad"));
            Assert.AreEqual(6, c.ReservedRations);
            foreach (var p in team) Assert.AreEqual(ColonistState.SuitingUp, p.State);

            c.ReleaseSurveyTeam();
            Assert.AreEqual(0, c.ReservedRations);
            Assert.AreEqual(0, c.SurveyTeam().Count);
            Assert.IsFalse(c.HasSurveyReservation);
        }

        [Test]
        public void SurveyTeam_StartSpendsRations_CompleteFreesTheTeam()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            int before = c.Rations;
            Assert.IsTrue(c.TryReserveSurveyTeam(3, out _));
            c.BeginReservedSurvey(3);
            Assert.AreEqual(before - 6, c.Rations);
            Assert.AreEqual(2, c.CountState(ColonistState.Surveying));
            c.ReleaseSurveyTeam();
            Assert.AreEqual(0, c.CountState(ColonistState.Surveying));
        }

        [Test]
        public void SurveyTeam_ShortOnRations_RefusesWithReason()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRations(4);
            Assert.IsFalse(c.TryReserveSurveyTeam(3, out string why));
            StringAssert.Contains("needs 6 rations", why);
            Assert.AreEqual(0, c.SurveyTeam().Count);
        }

        [Test]
        public void SurveyTeam_HungryCannotVolunteer()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRoster(new[] { ("Ava Reyes", ColonistTrait.Surveyor), ("Malik Haddad", ColonistTrait.Surveyor) });
            foreach (var p in c.Roster) p.Hungry = true;
            Assert.IsFalse(c.TryReserveSurveyTeam(3, out string why));
            StringAssert.Contains("hungry", why);
        }

        [Test]
        public void SurveyTeam_OnlyOneFree_SaysWho()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRoster(new[] { ("Ava Reyes", ColonistTrait.Surveyor) });
            Assert.IsFalse(c.TryReserveSurveyTeam(3, out string why));
            StringAssert.Contains("only Ava is free", why);
        }

        [Test]
        public void Preview_ProcessorWithNoEngineerInColony_Refuses()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRoster(new[] { ("Tomas Okafor", ColonistTrait.Builder), ("Lena Petrova", ColonistTrait.Builder) });
            c.Unlocked.Add(MainGameBuildingId.Oxygen);
            Assert.IsFalse(c.Preview(3, MainGameBuildingId.Oxygen, out string reason));
            StringAssert.Contains("needs an Engineer", reason);
        }

        [Test]
        public void Build_NoFreeBuilders_SecondPadWaitsThenStarts()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRoster(new[] { ("Tomas Okafor", ColonistTrait.Builder), ("Lena Petrova", ColonistTrait.Builder) });
            c.Unlocked.Add(MainGameBuildingId.Habitat);
            c.SetSupplyDistanceFn(_ => 0);
            c.DebugSetOxygen(100);
            Assert.IsTrue(c.TryPlace(5, MainGameBuildingId.Habitat, out _));
            StringAssert.Contains("started the Habitat Domes", c.LastPlacementNote);
            Assert.IsTrue(c.TryPlace(6, MainGameBuildingId.Habitat, out _));
            StringAssert.Contains("waiting for 2 free builders", c.LastPlacementNote);

            var log = c.EndWeek();
            Assert.AreEqual(MainGameBuildingId.Habitat, c.Board.At(5).Building);
            Assert.AreEqual(MainGameBuildingId.None, c.Board.At(6).Building);
            Assert.IsTrue(log.Exists(l => l.Contains("Habitat Domes waited")));

            c.EndWeek();
            Assert.AreEqual(MainGameBuildingId.Habitat, c.Board.At(6).Building);
        }

        [Test]
        public void Hunger_LowersMorale_SatisfactionIsAverageMorale()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRations(0);
            c.EndWeek();
            int expected = MainGameData.SatisfactionStart
                - MainGameData.HungryMoraleLossPerDay * 7
                + MainGameData.NeedsMetSatisfactionGain
                + MainGameData.DayOffMoraleGain;
            Assert.AreEqual(expected, c.Satisfaction);
            foreach (var p in c.Roster) Assert.IsTrue(p.Hungry);
        }

        [Test]
        public void DayOff_NoCommons_GivesBasicLiftAndNoSkip()
        {
            var c = MainGameColony.CreateLanding();
            var people = new List<(string, ColonistTrait)>();
            for (int i = 0; i < 14; i++) people.Add(("Crew " + i, ColonistTrait.Generalist));
            c.DebugSetRoster(people);
            foreach (var p in c.Roster) p.Fatigue = 20;
            var log = c.EndWeek();
            Assert.IsFalse(log.Exists(l => l.Contains("skipped their day off") || l.Contains("No rest space")));
            foreach (var p in c.Roster)
            {
                Assert.IsFalse(p.MissedRest);
                Assert.IsTrue(p.HadDayOff);
                Assert.IsFalse(p.CommonsDayOff);
                Assert.AreEqual(20 - MainGameData.DayOffFatigueRecovery, p.Fatigue);
            }
            Assert.AreEqual(MainGameData.SatisfactionStart
                + MainGameData.NeedsMetSatisfactionGain
                + MainGameData.DayOffMoraleGain, c.Satisfaction);
        }

        static void NeutralDayOffMoods(MainGameColony c, int fatigue = 0)
        {
            foreach (var p in c.Roster)
            {
                p.Sociability = MainGameData.AttributeNeutral;
                p.Temperament = MainGameData.AttributeNeutral;
                p.Fatigue = fatigue;
            }
        }

        [Test]
        public void DayOff_Commons_BiggerLiftDoubleFatigueAndCappedFaith()
        {
            var plain = MainGameColony.CreateLanding();
            var lush = MainGameColony.CreateLanding();
            NeutralDayOffMoods(plain, 40);
            NeutralDayOffMoods(lush, 40);
            lush.DebugPlaceComplete(5, MainGameBuildingId.Commons);
            lush.DebugPlaceComplete(6, MainGameBuildingId.Commons);
            var log = lush.EndWeek();
            plain.EndWeek();
            Assert.IsTrue(log.Exists(l => l.Contains("The Commons filled this shift — Faith +1.")));
            Assert.AreEqual(1, log.FindAll(l => l.Contains("Faith +1")).Count, "Faith gain is capped at +1 even with two Commons");
            Assert.AreEqual(plain.Faith + MainGameData.CommonsFaithGain, lush.Faith);
            Assert.AreEqual(plain.Satisfaction + (MainGameData.CommonsDayOffMoraleGain - MainGameData.DayOffMoraleGain),
                lush.Satisfaction);
            foreach (var p in lush.Roster)
            {
                Assert.IsTrue(p.CommonsDayOff);
                Assert.AreEqual(40 - MainGameData.DayOffFatigueRecovery * 2, p.Fatigue);
            }
            foreach (var p in plain.Roster)
                Assert.AreEqual(40 - MainGameData.DayOffFatigueRecovery, p.Fatigue);
        }

        [Test]
        public void DayOff_SociabilityScalesCommonsDay()
        {
            var c = MainGameColony.CreateLanding();
            var people = new List<(string, ColonistTrait)>
            {
                ("High Soc", ColonistTrait.Generalist),
                ("Low Soc", ColonistTrait.Generalist),
                ("Mid Soc", ColonistTrait.Generalist)
            };
            c.DebugSetRoster(people);
            c.DebugPlaceComplete(5, MainGameBuildingId.Commons);
            NeutralDayOffMoods(c);
            c.Roster[0].Sociability = 5;
            c.Roster[1].Sociability = 1;
            c.Roster[2].Sociability = 3;
            c.EndWeek();
            int mid = MainGameData.SatisfactionStart + MainGameData.NeedsMetSatisfactionGain
                + MainGameData.CommonsDayOffMoraleGain;
            Assert.AreEqual(mid + 2, c.Roster[0].Morale);
            Assert.AreEqual(mid - 2, c.Roster[1].Morale);
            Assert.AreEqual(mid, c.Roster[2].Morale);
        }

        [Test]
        public void Waste_OverStorage_LowersMorale_ThenSomeoneFallsSick()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetWasteBacklog(100);
            var log = c.EndWeek();
            Assert.IsTrue(log.Exists(l => l.Contains("Waste backlog")));
            Assert.AreEqual(MainGameData.SatisfactionStart - MainGameData.WasteMoraleLossPerDay * 7
                + MainGameData.NeedsMetSatisfactionGain
                + MainGameData.DayOffMoraleGain, c.Satisfaction);
            c.EndWeek();
            Assert.AreEqual(1, c.CountState(ColonistState.Sick));
        }

        [Test]
        public void Stats_ShowsNeedsAndCrewLines()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            string stats = c.StatsText();
            StringAssert.Contains("NEEDS · Food", stats);
            StringAssert.Contains("· Water 20", stats);
            StringAssert.Contains("CREW · 12 idle", stats);
        }

        static MainGameColony ThirstyCrowd(int people)
        {
            var c = MainGameColony.CreateLanding();
            var crew = new List<(string, ColonistTrait)>();
            for (int i = 0; i < people; i++) crew.Add(("Crew " + i, ColonistTrait.Generalist));
            c.DebugSetRoster(crew);
            c.DebugSetWater(0);
            return c;
        }

        static void AddPoweredProcessor(MainGameColony c)
        {
            c.DebugPlaceComplete(2, MainGameBuildingId.Aquifer);
            c.DebugPlaceComplete(3, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(4, MainGameBuildingId.Solar);
            c.SetDistanceFn((a, b) =>
            {
                if ((a == 2 && b == 1) || (a == 1 && b == 2)) return 1;
                if ((a == 3 && b == 4) || (a == 4 && b == 3)) return 1;
                return 99;
            });
            c.Board.At(1).Feature = MainGameFeature.Ice;
            c.Board.At(1).DepositLeft = 100;
            c.Board.At(1).Revealed = true;
        }

        [Test]
        public void Water_LandingCrew_CoveredByCommandPost_NoIceUsed()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetIce(20);
            c.EndWeek();
            Assert.AreEqual(0, c.IceToWaterLastWeek);
            Assert.AreEqual(20, c.IceStock);
            Assert.GreaterOrEqual(c.Water, MainGameData.LandingWater);
            foreach (var p in c.Roster) Assert.IsFalse(p.Thirsty);
        }

        [Test]
        public void Water_Short_RefinesOnlyIceAboveProcessorReserve()
        {
            var c = ThirstyCrowd(30);
            c.DebugSetIce(6);
            var log = c.EndWeek();
            int reserve = MainGameData.Get(MainGameBuildingId.Oxygen).IceConsumedPerWeek;
            Assert.AreEqual(reserve, c.IceStock);
            Assert.AreEqual(6 - reserve, c.IceToWaterLastWeek);
            Assert.IsTrue(log.Exists(l => l.Contains("leftover ice")));
            Assert.IsTrue(log.Exists(l => l.Contains("Water short — 10 colonists went thirsty")));
            int thirsty = 0;
            foreach (var p in c.Roster) if (p.Thirsty) thirsty++;
            Assert.AreEqual(10, thirsty);
        }

        [Test]
        public void Water_ProcessorTakesItsIceFirst_AirUnchanged()
        {
            var info = MainGameData.Get(MainGameBuildingId.Oxygen);

            var dry = ThirstyCrowd(30);
            AddPoweredProcessor(dry);
            var dryLog = dry.EndWeek();
            Assert.IsTrue(dryLog.Exists(l => l.Contains($"+{info.OxygenProducedPerWeek} air")));
            Assert.AreEqual(0, dry.IceToWaterLastWeek);
            Assert.GreaterOrEqual(dry.IceStock, info.IceConsumedPerWeek);

            var wet = ThirstyCrowd(30);
            AddPoweredProcessor(wet);
            wet.DebugSetIce(10);
            int air = wet.Oxygen;
            var wetLog = wet.EndWeek();
            Assert.IsTrue(wetLog.Exists(l => l.Contains($"+{info.OxygenProducedPerWeek} air")));
            Assert.Greater(wet.IceToWaterLastWeek, 0);
            Assert.GreaterOrEqual(wet.IceStock, info.IceConsumedPerWeek);
            Assert.AreEqual(air + info.OxygenProducedPerWeek - wet.O2Need(), wet.Oxygen);
        }

        static MainGameColony Crowd(int people)
        {
            var c = MainGameColony.CreateLanding();
            var crew = new List<(string, ColonistTrait)>();
            for (int i = 0; i < people; i++) crew.Add(("Crew " + i, ColonistTrait.Generalist));
            c.DebugSetRoster(crew);
            return c;
        }

        static bool HasAlert(MainGameColony c, string text) =>
            c.ForecastAlerts().Exists(a => a.Text.Contains(text));

        [Test]
        public void Alerts_Landing_IsQuiet()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            Assert.IsTrue(HasAlert(c, "A Commons would make our days off count."));
            Assert.AreEqual(1, c.ForecastAlerts().Count);
        }

        [Test]
        public void Alerts_RestSeatsShort_WarnsBeforeTheWeek()
        {
            var c = Crowd(14);
            Assert.IsTrue(HasAlert(c, "A Commons would make our days off count."));
            Assert.IsFalse(HasAlert(c, "will skip their day off"));
        }

        [Test]
        public void Alerts_FoodRunsOutThisWeek_SaysHowManyMealsShort()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRations(80);
            Assert.IsTrue(HasAlert(c, "Food runs out this shift — 4 meals short."));
            c.DebugSetRations(200);
            Assert.IsTrue(HasAlert(c, "Rations run out in about 2.4 shifts"));
        }

        [Test]
        public void Alerts_WasteAndShuttle_WarnAhead()
        {
            var c = Crowd(20);
            Assert.IsTrue(HasAlert(c, "Waste passes 40 this shift"));
            var s = MainGameColony.CreateLanding();
            s.DebugScheduleShuttle(s.Week + 1);
            Assert.IsTrue(HasAlert(s, "Shuttle lands in 1 shift with 6 more — waste 12/18 a day"));
        }

        static MainGameColony.ColonistComplaint Complaint(MainGameColony c, string key) =>
            c.ForecastComplaints().Find(x => x.Key == key);

        [Test]
        public void Complaints_Landing_IsQuiet()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            var rest = Complaint(c, "rest");
            Assert.IsNotNull(rest);
            StringAssert.Contains("A Commons would make our days off count", rest.Text);
            Assert.AreEqual(1, c.ForecastComplaints().Count);
        }

        [Test]
        public void Complaints_FoodLow_NamedColonistGivesRealNumbers()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRations(200);
            var food = Complaint(c, "food");
            Assert.IsNotNull(food);
            Assert.AreEqual(1, food.Level);
            StringAssert.Contains("about 2.4 shifts of food left (200 rations, we eat 84 a shift)", food.Text);
            Assert.IsFalse(string.IsNullOrEmpty(food.Speaker));
            StringAssert.StartsWith(food.Speaker + " (", food.Line);
        }

        [Test]
        public void Complaints_FoodOut_SaysMealsShort()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRations(80);
            var food = Complaint(c, "food");
            Assert.IsNotNull(food);
            Assert.AreEqual(2, food.Level);
            StringAssert.Contains("we're 4 meals short", food.Text);
        }

        [Test]
        public void Complaints_ShuttleComing_NotEnoughBeds()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugScheduleShuttle(c.Week + 2);
            var beds = Complaint(c, "beds");
            Assert.IsNotNull(beds);
            Assert.AreEqual(1, beds.Level);
            StringAssert.Contains("The shuttle lands in 2 shifts with 6 more people. We only have 0 beds for 18.", beds.Text);
        }

        [Test]
        public void Complaints_ShuttleLanded_PeopleWithoutBeds()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugLandShuttle();
            var beds = Complaint(c, "beds");
            Assert.IsNotNull(beds);
            Assert.AreEqual(2, beds.Level);
            StringAssert.Contains("12 of us have no bed. There are 0 beds for 12 people.", beds.Text);
        }

        static MainGameColonist PutOnShift(MainGameColony c, MainGameBuildingId id, ColonistTrait trait, int fatigue)
        {
            int tile = -1;
            for (int i = 0; i < c.Board.Tiles.Count; i++)
            {
                if (c.Board.At(i).Building == MainGameBuildingId.None) { tile = i; break; }
            }
            Assert.GreaterOrEqual(tile, 0);
            c.DebugPlaceComplete(tile, id);
            var worker = c.Roster.Find(x => x.Has(trait));
            Assert.IsNotNull(worker);
            worker.TrySetState(ColonistState.Operating, c.Week, tile);
            worker.Fatigue = fatigue;
            return worker;
        }

        [Test]
        public void Complaints_Overtime_NoReliefForShift_NamesJobAndTrait()
        {
            var c = MainGameColony.CreateLanding();
            var w = PutOnShift(c, MainGameBuildingId.Oxygen, ColonistTrait.Engineer, 70);
            foreach (var o in c.Roster)
                if (o != w && o.Has(ColonistTrait.Engineer)) o.Fatigue = 90; // no fresh Engineer free
            var ot = Complaint(c, "overtime");
            Assert.IsNotNull(ot);
            Assert.AreEqual(1, ot.Level);
            Assert.AreEqual(w.Name, ot.Speaker);
            StringAssert.Contains("After this shift I'll be into overtime on the Atmosphere Processor shift (fatigue 70, we rest at 80), and there's no free Engineer to take over my shift.", ot.Text);
        }

        [Test]
        public void Complaints_Overtime_ReliefAvailable_IsQuiet()
        {
            var c = MainGameColony.CreateLanding();
            var w = PutOnShift(c, MainGameBuildingId.Oxygen, ColonistTrait.Engineer, 70);
            bool other = c.Roster.Exists(o => o != w && o.Has(ColonistTrait.Engineer));
            if (!other) Assert.Inconclusive("Landing crew has a single Engineer.");
            Assert.IsNull(Complaint(c, "overtime"));
        }

        [Test]
        public void Complaints_Overtime_PastRestLine_SaysOvertimeWithNumbers()
        {
            var c = MainGameColony.CreateLanding();
            var w = PutOnShift(c, MainGameBuildingId.Oxygen, ColonistTrait.Engineer, 85);
            int n = 0;
            foreach (var o in c.Roster)
            {
                if (o == w || n >= MainGameData.CommandPostRestBunks) continue;
                if (o.TrySetState(ColonistState.Resting, c.Week)) n++; // every bunk taken
            }
            var ot = Complaint(c, "overtime");
            Assert.IsNotNull(ot);
            Assert.AreEqual(2, ot.Level);
            Assert.AreEqual(w.Name, ot.Speaker);
            StringAssert.Contains("I'm working overtime on the Atmosphere Processor shift: fatigue 85, we rest at 80, but there's nowhere to rest: 4 of us fill all 4 beds and bunks.", ot.Text);
            w.Fatigue = 20; // rested
            Assert.IsNull(Complaint(c, "overtime"));
        }

        static void GiveTwoHabitats(MainGameColony c)
        {
            int n = 0;
            for (int i = 0; i < c.Board.Tiles.Count && n < 2; i++)
            {
                if (c.Board.At(i).Building != MainGameBuildingId.None) continue;
                c.DebugPlaceComplete(i, MainGameBuildingId.Habitat);
                n++;
            }
            Assert.AreEqual(2, n);
        }

        [Test]
        public void Rotation_TiredEngineerHandsOffToFresherHigherSkill()
        {
            var c = MainGameColony.CreateLanding();
            var w = PutOnShift(c, MainGameBuildingId.Oxygen, ColonistTrait.Engineer, 70);
            var relief = c.Roster.Find(o => o != w && o.Has(ColonistTrait.Engineer) && o.State == ColonistState.Idle);
            Assert.IsNotNull(relief);
            relief.Skill = MainGameData.ColonistSkillVeteran;
            relief.Fatigue = 0;
            c.EndWeek();
            Assert.AreEqual(ColonistState.Operating, relief.State);
            Assert.AreNotEqual(ColonistState.Operating, w.State);
            StringAssert.Contains("took over the Atmosphere Processor shift", c.LastRotationNote);
            StringAssert.Contains("Veteran Engineer, skill 3", c.LastRotationNote);
            StringAssert.Contains("tire more slowly (10 fatigue a shift)", c.LastRotationNote);
        }

        [Test]
        public void Rotation_NoFreshRelief_StaysOnShift_OvertimeSpeaks()
        {
            var c = MainGameColony.CreateLanding();
            var w = PutOnShift(c, MainGameBuildingId.Oxygen, ColonistTrait.Engineer, 70);
            foreach (var o in c.Roster)
                if (o != w && o.Has(ColonistTrait.Engineer)) o.Fatigue = 90;
            Assert.IsNotNull(Complaint(c, "overtime"));
            int tile = w.JobTile;
            c.EndWeek();
            // No hand-off: the other Engineers were too tired. After this week's fatigue they may rest (existing rule at 80).
            Assert.IsTrue(string.IsNullOrEmpty(c.LastRotationNote));
            Assert.IsFalse(c.Roster.Exists(o => o != w && o.Has(ColonistTrait.Engineer) && o.State == ColonistState.Operating && o.JobTile == tile));
        }

        [Test]
        public void Rotation_GeneralistCoversGreenhouseAtHalfYield()
        {
            var c = MainGameColony.CreateLanding();
            var w = PutOnShift(c, MainGameBuildingId.Greenhouse, ColonistTrait.Grower, 70);
            foreach (var o in c.Roster)
            {
                if (o == w) continue;
                if (o.Has(ColonistTrait.Grower)) o.Fatigue = 90;
            }
            var cover = c.Roster.Find(o => !o.Has(ColonistTrait.Grower) && o.Has(ColonistTrait.Generalist) && o.State == ColonistState.Idle && o.Fatigue < 50);
            Assert.IsNotNull(cover);
            c.EndWeek();
            Assert.AreEqual(ColonistState.Operating, cover.State);
            StringAssert.Contains("Generalist covers at half a Grower's output", c.LastRotationNote);
            StringAssert.Contains("Yield is 35 meals a shift", c.LastRotationNote);
        }

        [Test]
        public void Skill_VeteranGrowerYields105_TrainedStays70()
        {
            Assert.AreEqual(70, MainGameColony.GreenhouseYieldForTrait(ColonistTrait.Grower, 2));
            Assert.AreEqual(105, MainGameColony.GreenhouseYieldForTrait(ColonistTrait.Grower, 3));
            Assert.AreEqual(35, MainGameColony.GreenhouseYieldForTrait(ColonistTrait.Generalist, 2));
            Assert.AreEqual(52, MainGameColony.GreenhouseYieldForTrait(ColonistTrait.Generalist, 3));
            var trained = new MainGameColonist { Skill = 2 };
            trained.TrySetState(ColonistState.Operating, 0, 0);
            var veteran = new MainGameColonist { Skill = 3 };
            veteran.TrySetState(ColonistState.Operating, 0, 0);
            Assert.AreEqual(15, MainGameColony.ShiftFatigueFor(trained));
            Assert.AreEqual(10, MainGameColony.ShiftFatigueFor(veteran));
        }

        [Test]
        public void CrewRequest_BlockedUntilShuttleLands()
        {
            var c = MainGameColony.CreateLanding();
            Assert.IsFalse(c.TryRequestCrew(ColonistTrait.Engineer, out string why));
            StringAssert.Contains("Unlocks after the shuttle lands", why);
        }

        [Test]
        public void CrewRequest_BlockedWithoutBeds()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugLandShuttle();
            Assert.IsFalse(c.TryRequestCrew(ColonistTrait.Engineer, out string why));
            StringAssert.Contains("Not enough beds", why);
        }

        [Test]
        public void CrewRequest_ArrivesInTwoWeeksAsVeteran_FoodComplaintCountsThem()
        {
            var c = MainGameColony.CreateLanding();
            GiveTwoHabitats(c);
            c.DebugScheduleShuttle(c.Week);
            c.EndWeek();
            Assert.AreEqual(12 + MainGameData.MainGameShuttleSize, c.Roster.Count);
            c.DebugSetRations(400);
            Assert.IsTrue(c.TryRequestCrew(ColonistTrait.Engineer, out string booked));
            StringAssert.Contains("Veteran Engineer", booked);
            StringAssert.Contains("lands in 2 shifts", booked);
            Assert.AreEqual(c.GetStock(MainGameResourceId.Minerals), MainGameData.StartingMinerals - MainGameData.CrewRequestMaterialsCost);
            int before = c.Roster.Count;
            c.EndWeek();
            Assert.AreEqual(before, c.Roster.Count);
            c.EndWeek();
            Assert.AreEqual(before + 1, c.Roster.Count);
            var who = c.Roster[c.Roster.Count - 1];
            Assert.AreEqual(MainGameData.ColonistSkillVeteran, who.Skill);
            Assert.IsTrue(who.Has(ColonistTrait.Engineer));
            StringAssert.Contains("landed and is ready for the rotation", c.LastCrewRequestNote);
            var food = Complaint(c, "food");
            Assert.IsNotNull(food);
            StringAssert.Contains("we eat 133 a shift", food.Text);
        }

        [Test]
        public void CrewRequest_CapPerTypeAndTotal()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugLandShuttle();
            GiveTwoHabitats(c);
            Assert.IsTrue(c.TryRequestCrew(ColonistTrait.Hauler, out _));
            c.EndWeek(); c.EndWeek();
            Assert.IsTrue(c.TryRequestCrew(ColonistTrait.Hauler, out _));
            c.EndWeek(); c.EndWeek();
            Assert.IsFalse(c.TryRequestCrew(ColonistTrait.Hauler, out string cap));
            StringAssert.Contains("extra Haulers (max 2)", cap);
        }

        [Test]
        public void Complaints_SpeakOnce_ClearWhenSolved_SpeakAgainLater()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRations(200);
            Assert.IsTrue(c.TakeNewComplaints().Exists(x => x.Key == "food"));
            Assert.IsFalse(c.TakeNewComplaints().Exists(x => x.Key == "food"));
            c.DebugSetRations(80); // worse: speaks again the same week
            Assert.IsTrue(c.TakeNewComplaints().Exists(x => x.Key == "food" && x.Level == 2));
            c.DebugSetRations(1000); // solved
            Assert.AreEqual(0, c.TakeNewComplaints().Count);
            Assert.IsFalse(c.ComplaintStillActive("food"));
            c.DebugSetRations(200);
            Assert.IsTrue(c.TakeNewComplaints().Exists(x => x.Key == "food"));
        }

        [Test]
        public void Alerts_ShownOncePerWeek_ThenInTheWeekLog()
        {
            var c = Crowd(14);
            var first = c.TakeNewAlerts(5);
            Assert.IsTrue(first.Exists(t => t.Contains("A Commons would make our days off count")));
            Assert.IsFalse(c.TakeNewAlerts(5).Exists(t => t.Contains("A Commons would make our days off count")));
            var log = c.EndWeek();
            Assert.IsTrue(log.Exists(l => l.StartsWith("Heads up: A Commons would make our days off count")));
        }

        [Test]
        public void CrewWait_NamesWhoRefuses()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRoster(new[] { ("Tomas Okafor", ColonistTrait.Builder), ("Lena Petrova", ColonistTrait.Builder) });
            foreach (var p in c.Roster) p.Morale = 30;
            c.Unlocked.Add(MainGameBuildingId.Habitat);
            c.SetSupplyDistanceFn(_ => 0);
            c.DebugSetOxygen(100);
            Assert.IsTrue(c.TryPlace(5, MainGameBuildingId.Habitat, out _));
            StringAssert.Contains("Tomas and Lena refuse (morale under 40)", c.LastPlacementNote);
            Assert.IsTrue(HasAlert(c, "Tomas and Lena refuse new jobs"));
        }

        [Test]
        public void Stats_NeedsAndJobsShowAboveTheGuide()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            string stats = c.StatsText();
            Assert.Less(stats.IndexOf("NEEDS ·"), stats.IndexOf("COLONISTS"));
            StringAssert.Contains("JOBS", stats);
            StringAssert.Contains("Idle: Mara", stats);
        }

        [Test]
        public void WeekBriefing_CarriesCrewNewsAndHeadsUp()
        {
            var c = MainGameColony.CreateLanding();
            var log = new List<string>
            {
                "Tomas and Lena started the Habitat Domes.",
                "Heads up: Water runs low in about 1.5 shifts — ice above 8 can be refined into water."
            };
            var before = new MainGameWeekMemory { Satisfaction = 80, Faith = 80, Oxygen = 40, Step = 0, Storm = false };
            var briefing = MainGameWeekBriefing.Compose(c, log, before);
            StringAssert.Contains("Crew: Tomas and Lena started the Habitat Domes.", briefing.Speech);
            StringAssert.Contains("Heads up: Water runs low", briefing.Speech);
        }

        [Test]
        public void Dots_FollowEachColonistsJobTile()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRoster(new[] { ("Tomas Okafor", ColonistTrait.Builder), ("Lena Petrova", ColonistTrait.Builder),
                ("Ava Reyes", ColonistTrait.Surveyor), ("Malik Haddad", ColonistTrait.Surveyor) });
            c.Unlocked.Add(MainGameBuildingId.Habitat);
            c.SetSupplyDistanceFn(_ => 0);
            c.DebugSetOxygen(100);
            int home = c.DotHomeTile();
            Assert.AreEqual(-1, c.DotRestTile());
            foreach (var p in c.Roster) Assert.AreEqual(home, c.ColonistDotTile(p, home, -1, -1));

            Assert.IsTrue(c.TryPlace(5, MainGameBuildingId.Habitat, out _));
            Assert.AreEqual(5, c.ColonistDotTile(c.Roster[0], home, -1, -1));
            Assert.AreEqual(5, c.ColonistDotTile(c.Roster[1], home, -1, -1));

            Assert.IsTrue(c.TryReserveSurveyTeam(3, out _));
            Assert.AreEqual(home, c.ColonistDotTile(c.Roster[2], home, -1, 9)); // suiting up at camp
            c.BeginReservedSurvey(3);
            Assert.AreEqual(9, c.ColonistDotTile(c.Roster[2], home, -1, 9)); // out on the trail
            Assert.AreEqual(home, c.ColonistDotTile(c.Roster[3], home, -1, -1)); // trail unknown: camp

            c.EndWeek();
            Assert.AreEqual(5, c.DotRestTile());
        }

        [Test]
        public void SurveyTeam_ThirstyCannotVolunteer()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRoster(new[] { ("Ava Reyes", ColonistTrait.Surveyor), ("Malik Haddad", ColonistTrait.Surveyor) });
            foreach (var p in c.Roster) p.Thirsty = true;
            Assert.IsFalse(c.TryReserveSurveyTeam(3, out string why));
            StringAssert.Contains("thirsty", why);
        }

        [Test]
        public void Dots_IdleHomeIsFinishedHabitat_SpreadsAcrossDomes()
        {
            var c = MainGameColony.CreateLanding();
            c.Unlocked.Add(MainGameBuildingId.Habitat);
            c.SetSupplyDistanceFn(_ => 0);
            c.DebugSetOxygen(100);
            int camp = c.DotHomeTile();
            foreach (var p in c.Roster)
                Assert.AreEqual(camp, c.DotHomeTile(p));

            Assert.IsTrue(c.TryPlace(5, MainGameBuildingId.Habitat, out _));
            Assert.IsTrue(c.TryPlace(6, MainGameBuildingId.Habitat, out _));
            c.EndWeek();
            c.EndWeek();
            Assert.AreEqual(MainGameBuildingId.Habitat, c.Board.At(5).Building);
            Assert.AreEqual(MainGameBuildingId.Habitat, c.Board.At(6).Building);

            var used = new HashSet<int>();
            foreach (var p in c.Roster)
            {
                int home = c.DotHomeTile(p);
                Assert.IsTrue(home == 5 || home == 6, "colonist {0} home {1}", p.Name, home);
                used.Add(home);
                if (p.State == ColonistState.Idle || p.State == ColonistState.Researching
                    || p.State == ColonistState.Sick || p.State == ColonistState.SuitingUp)
                    Assert.AreEqual(home, c.ColonistDotTile(p, camp, c.DotRestTile(), -1));
            }
            Assert.AreEqual(2, used.Count);
        }

        [Test]
        public void SurveyTeam_HungryWithOneGreenhouse_ExplainsItIsNotEnough()
        {
            var c = MainGameColony.CreateLanding();
            c.Unlocked.Add(MainGameBuildingId.Greenhouse);
            c.SetSupplyDistanceFn(_ => 0);
            c.DebugSetOxygen(100);
            c.DebugSetRations(0);
            Assert.IsTrue(c.TryPlace(5, MainGameBuildingId.Greenhouse, out _));
            var log = c.EndWeek();
            Assert.IsTrue(log.Exists(l => l.Contains("+70 rations from the Greenhouse.")), string.Join(" | ", log));
            Assert.IsTrue(log.Exists(l => l.Contains("Food short")), string.Join(" | ", log));
            foreach (var p in c.Roster) Assert.IsTrue(p.Hungry);
            Assert.IsFalse(c.TryReserveSurveyTeam(3, out string why));
            StringAssert.Contains("hungry", why);
            StringAssert.Contains("grows 70 meals a shift", why);
            StringAssert.Contains("needs 84", why);
            StringAssert.Contains("Build another", why);
            Assert.IsTrue(HasAlert(c, "grows 70 meals a shift"));
        }

        [Test]
        public void MainGameCardMap_GreenhouseAndCommons_MapToNeedsBuildings()
        {
            var greenhouse = Resources.Load<GameDevTV.RTS.Player.UnlockBuildingCardSO>("Cards/SolarGreenhouseCard");
            var commons = Resources.Load<GameDevTV.RTS.Player.UnlockBuildingCardSO>("Cards/UrbanGreenCommonsCard");
            Assume.That(greenhouse != null && commons != null);
            Assert.IsTrue(MainGameCardMap.TryGetMainGameId(greenhouse, out var g) && g == MainGameBuildingId.Greenhouse);
            Assert.IsTrue(MainGameCardMap.TryGetMainGameId(commons, out var m) && m == MainGameBuildingId.Commons);
        }

        [Test]
        public void StartingMinerals_CoversIntendedPathOnceMineIsRequired()
        {
            const int aquifer = 16, processor = 14, mine = 12, twoHabitats = 24;
            const int twoGreenhouses = 20, commons = 12, secondAquifer = 16, windmill = 18;
            int gross = aquifer + processor + mine + twoHabitats + twoGreenhouses
                + commons + secondAquifer + windmill;
            Assert.AreEqual(132, gross);
            Assert.AreEqual(108, MainGameData.StartingMinerals);
            Assert.AreEqual(8, MainGameData.MineHarvestPerWeek);
            int onHandAtFoodUnlock = MainGameData.StartingMinerals - aquifer - processor - mine - twoHabitats
                + MainGameData.MineHarvestPerWeek * 2;
            Assert.AreEqual(58, onHandAtFoodUnlock);
            Assert.GreaterOrEqual(onHandAtFoodUnlock, twoGreenhouses + commons + secondAquifer);
        }

        static MainGameColony ProcessorOnlineNoMine()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.Board.At(2).Feature = MainGameFeature.Ice;
            c.Board.At(2).DepositLeft = 40;
            c.Board.At(2).Revealed = true;
            c.Board.FirstIceTiles.Add(2);
            c.StoryCheck(new System.Collections.Generic.List<string>());
            c.SetDistanceFn((a, b) =>
            {
                if (a == b) return 0;
                if ((a == 3 && b == 2) || (a == 2 && b == 3)) return 1;
                return 99;
            });
            Assert.IsTrue(c.TryPlaceImmediate(3, MainGameBuildingId.Aquifer, out _));
            Assert.AreEqual(2, c.MainGameStep);
            Assert.IsTrue(c.TryPlaceImmediate(4, MainGameBuildingId.Oxygen, out _));
            return c;
        }

        static void DrainMaterialsTo(MainGameColony c, int amount)
        {
            int have = c.GetStock(MainGameResourceId.Minerals);
            if (have > amount)
                Assert.IsTrue(c.TrySpendStock(MainGameResourceId.Minerals, have - amount));
        }

        [Test]
        public void StoryCheck_OxygenWithoutMine_StaysOnStep2AndAsksForDeepCore()
        {
            var c = ProcessorOnlineNoMine();
            Assert.AreEqual(2, c.MainGameStep);
            Assert.IsTrue(c.AsksForMaterialsMine());
            Assert.IsFalse(c.Unlocked.Contains(MainGameBuildingId.Habitat));
            string obj = c.ObjectiveText(out _, out bool wantDrone);
            StringAssert.Contains("Deep-Core Mining Laser", obj);
            StringAssert.Contains("Minerals", obj);
            Assert.IsTrue(wantDrone);
            c.MarkResourceKnown(MainGameResourceId.Minerals);
            obj = c.ObjectiveText(out _, out wantDrone);
            StringAssert.Contains("Build a Deep-Core Mining Laser", obj);
            Assert.IsFalse(wantDrone);
        }

        [Test]
        public void StoryCheck_OxygenPlusMaterialsMine_AdvancesToStep3()
        {
            var c = ProcessorOnlineNoMine();
            c.RegisterMineSource(MainGameResourceId.Minerals, want => want);
            c.StoryCheck(new System.Collections.Generic.List<string>());
            Assert.AreEqual(3, c.MainGameStep);
            Assert.IsTrue(c.Unlocked.Contains(MainGameBuildingId.Habitat));
            Assert.Greater(c.ShuttleLandWeek, 0);
            Assert.IsFalse(c.AsksForMaterialsMine());
        }

        [Test]
        public void ShouldHoldSecondaryIce_StillHoldsWhileWaitingForDeepCore()
        {
            var c = ProcessorOnlineNoMine();
            Assert.AreEqual(2, c.MainGameStep);
            c.Board.At(10).Feature = MainGameFeature.Ice;
            c.Board.At(10).DepositLeft = 40;
            c.Board.At(10).Revealed = false;
            Assert.IsTrue(c.ShouldHoldSecondaryIce(10));
            Assert.IsFalse(c.ShouldShowAquiferGhost(10));
        }

        [Test]
        public void Alerts_MaterialsForTwoBuildings_EngineersWarn()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            Assert.IsTrue(HasAlert(c, "A Commons would make our days off count."));
            Assert.AreEqual(1, c.ForecastAlerts().Count);
            DrainMaterialsTo(c, 30);
            Assert.AreEqual(2, c.AffordableNeededBuildingCount());
            Assert.IsTrue(HasAlert(c, "Engineers: we only have materials for about 2 more buildings"));
            Assert.IsTrue(HasAlert(c, "Deep-Core Mining Laser"));
        }

        [Test]
        public void Alerts_MaterialsWarn_OnlyOnDrop()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            DrainMaterialsTo(c, 30);
            var first = c.TakeNewAlerts(5);
            Assert.IsTrue(first.Exists(t => t.Contains("Engineers:")));
            Assert.IsFalse(c.TakeNewAlerts(5).Exists(t => t.Contains("Engineers:")));
            DrainMaterialsTo(c, 16);
            var second = c.TakeNewAlerts(5);
            Assert.IsTrue(second.Exists(t => t.Contains("Engineers:")));
        }

        [Test]
        public void TryPlace_SpendingLastMineReserve_FlagsEngineers()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.Unlocked.Add(MainGameBuildingId.Habitat);
            c.SetSupplyDistanceFn(_ => 0);
            DrainMaterialsTo(c, 20);
            Assert.IsTrue(c.TryPlace(5, MainGameBuildingId.Habitat, out _));
            StringAssert.Contains("Engineers: that would leave us", c.LastPlacementNote);
            StringAssert.Contains("Deep-Core Mining Laser", c.LastPlacementNote);
        }

        [Test]
        public void ResourceId_MineralsPadName_MatchesMaterialsHudName()
        {
            Assert.IsTrue(MainGameResourceIdUtil.TryParse("Minerals", out var fromPad)
                && fromPad == MainGameResourceId.Minerals);
            Assert.IsTrue(MainGameResourceIdUtil.TryParse("Materials", out var fromHud)
                && fromHud == MainGameResourceId.Minerals);
            Assert.IsTrue(MainGameResourceIdUtil.NamesMatch(MainGameResourceId.Minerals, "Minerals"));
            Assert.IsTrue(MainGameResourceIdUtil.NamesMatch(MainGameResourceId.Minerals, "Materials"));
            Assert.IsFalse(MainGameResourceIdUtil.NamesMatch(MainGameResourceId.Minerals, "Iron"));
        }

        [Test]
        public void Guidance_Step3_TellsPlayerToBuildHabitatsAndThatSecondIceIsHeld()
        {
            var c = ProcessorOnlineNoMine();
            c.RegisterMineSource(MainGameResourceId.Minerals, want => want);
            var log = new System.Collections.Generic.List<string>();
            c.StoryCheck(log);
            Assert.AreEqual(3, c.MainGameStep);
            StringAssert.Contains("Habitat", string.Join(" ", log));
            StringAssert.Contains("Second ice stays hidden", string.Join(" ", log));

            string hint = MainGameGuidance.ActionHint(c, out var suggest, out bool wantDrone);
            Assert.AreEqual(MainGameBuildingId.Habitat, suggest);
            Assert.IsFalse(wantDrone);
            StringAssert.Contains("Habitat", hint);
            StringAssert.Contains("20", hint);
            StringAssert.Contains("Second ice stays hidden", hint);

            string obj = c.ObjectiveText(out suggest, out wantDrone);
            Assert.AreEqual(MainGameBuildingId.Habitat, suggest);
            StringAssert.Contains("Habitat", obj);
            StringAssert.Contains("Second ice stays hidden", obj);

            StringAssert.Contains("Habitat Domes", MainGameGuidance.StepAdvancedNarration(3));
            StringAssert.Contains("Second ice stays hidden", MainGameGuidance.StepAdvancedNarration(3));
            StringAssert.Contains("Habitat Domes", MainGameGuidance.StepWinLine(c));
        }

        [Test]
        public void ShouldHoldSecondaryIce_StillHoldsOnStep3UntilBedsReady()
        {
            var c = ProcessorOnlineNoMine();
            c.RegisterMineSource(MainGameResourceId.Minerals, want => want);
            c.StoryCheck(new System.Collections.Generic.List<string>());
            Assert.AreEqual(3, c.MainGameStep);
            c.Board.At(10).Feature = MainGameFeature.Ice;
            c.Board.At(10).DepositLeft = 40;
            c.Board.At(10).Revealed = false;
            Assert.IsTrue(c.ShouldHoldSecondaryIce(10));
            Assert.IsFalse(c.ShouldShowAquiferGhost(10));
        }

        [Test]
        public void SurveyCompleteHint_WhileHabitatsNeeded_TellsPlayerToBuildDomes()
        {
            var c = ProcessorOnlineNoMine();
            c.RegisterMineSource(MainGameResourceId.Minerals, want => want);
            c.StoryCheck(new System.Collections.Generic.List<string>());
            Assert.AreEqual(3, c.MainGameStep);

            string msg = MainGameGuidance.SurveyCompleteHint(c, wantMoreSurvey: true);
            StringAssert.Contains("second ice stays locked", msg);
            StringAssert.Contains("Habitat", msg);
            StringAssert.Contains("20 beds", msg);
            StringAssert.DoesNotContain("play another Survey Team card to keep exploring", msg);
            StringAssert.DoesNotContain("ice found", msg);

            string warn = MainGameGuidance.SurveyTeamHoldWarning(c);
            Assert.IsFalse(string.IsNullOrEmpty(warn));
            StringAssert.Contains("Habitat", warn);
            StringAssert.Contains("will not uncover it yet", warn);
        }

        [Test]
        public void SurveyCompleteHint_WhileDeepCoreNeeded_TellsPlayerTheGate()
        {
            var c = ProcessorOnlineNoMine();
            Assert.AreEqual(2, c.MainGameStep);
            Assert.IsTrue(c.HasSurveyedIce());
            string msg = MainGameGuidance.SurveyCompleteHint(c, wantMoreSurvey: true);
            StringAssert.Contains("Deep-Core", msg);
            StringAssert.Contains("Habitat", msg);
            StringAssert.Contains("second ice stays locked", msg);
        }

        [Test]
        public void SurveyCompleteHint_AfterStep4_DoesNotClaimHold()
        {
            var c = ProcessorOnlineNoMine();
            c.RegisterMineSource(MainGameResourceId.Minerals, want => want);
            c.StoryCheck(new System.Collections.Generic.List<string>());
            c.DebugSetProgress(4, 10);
            Assert.AreEqual(4, c.MainGameStep);
            Assert.IsTrue(c.HasSurveyedIce());

            string msg = MainGameGuidance.SurveyCompleteHint(c, wantMoreSurvey: true);
            StringAssert.Contains("play another Survey Team card to keep exploring", msg);
            Assert.IsNull(MainGameGuidance.SurveyTeamHoldWarning(c));
        }

        [Test]
        public void SurveyCompleteHint_OpeningIceHunt_DoesNotClaimSecondIceHold()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            Assert.AreEqual(0, c.MainGameStep);
            Assert.IsFalse(c.HasSurveyedIce());
            string msg = MainGameGuidance.SurveyCompleteHint(c, wantMoreSurvey: true);
            StringAssert.Contains("play another Survey Team card to keep exploring", msg);
            Assert.IsNull(MainGameGuidance.SurveyTeamHoldWarning(c));
        }

        [Test]
        public void LandingLayout_NoDepositStacksOnIceOrAnotherDeposit()
        {
            int gap = LandingSiteResourceLayout.MinDepositGapHex;
            int clashes = 0;
            string first = null;
            for (int x = 300; x < 340; x++)
            for (int y = 100; y < 140; y++)
            {
                var L = LandingSiteResourceLayout.Create(new Vector2Int(x, y));
                var ice = new[] { L.IcePrimary, L.IceSecondary };
                var others = new List<Vector2Int>(L.MineralVein) { L.IronBody, L.GasFissure, L.RegolithField };
                foreach (var o in others)
                foreach (var i in ice)
                {
                    if (GameDevTV.RTS.Player.ColonyTileGrid.HexDistance(o, i) >= gap) continue;
                    clashes++;
                    first ??= $"cmd ({x},{y}) deposit {o} next to ice {i}";
                }
                var spread = new[] { L.GasFissure, L.RegolithField };
                foreach (var g in spread)
                foreach (var o in others)
                {
                    if (o == g) continue;
                    if (GameDevTV.RTS.Player.ColonyTileGrid.HexDistance(o, g) >= gap) continue;
                    clashes++;
                    first ??= $"cmd ({x},{y}) {g} next to deposit {o}";
                }
            }
            Assert.AreEqual(0, clashes, first);
        }

        [Test]
        public void Upgrade_IdleAwardsNoXp_ShiftAwardsTwo_LaborAwardsOne()
        {
            var c = MainGameColony.CreateLanding();
            var eng = PutOnShift(c, MainGameBuildingId.Oxygen, ColonistTrait.Engineer, 0);
            int tile = -1;
            for (int i = 0; i < c.Board.Tiles.Count; i++)
            {
                if (c.Board.At(i).Building == MainGameBuildingId.None) { tile = i; break; }
            }
            c.Board.Sites.Add(new MainGameSite
            {
                Tile = tile,
                Id = MainGameBuildingId.Habitat,
                WeeksDone = 0,
                WeeksTotal = 2
            });
            // A Surveyor who stays idle is more reliable than a Generalist (who may cover a shift).
            var idle = c.Roster.Find(o => o != eng && o.Has(ColonistTrait.Surveyor) && !o.Has(ColonistTrait.Builder));
            Assert.IsNotNull(idle);
            int idleXp = idle.Experience;
            int engXp = eng.Experience;
            c.EndWeek();
            Assert.AreEqual(engXp + MainGameData.ExperienceShiftWeek, eng.Experience);
            Assert.AreEqual(ColonistState.Idle, idle.State);
            Assert.AreEqual(idleXp, idle.Experience);
            Assert.IsTrue(c.Roster.Exists(o => o != eng && o.Has(ColonistTrait.Builder) && o.Experience >= MainGameData.ExperienceLaborWeek));
        }

        [Test]
        public void Upgrade_GeneralistCoverAwardsOneXp()
        {
            var c = MainGameColony.CreateLanding();
            var cover = c.Roster.Find(o => o.Has(ColonistTrait.Generalist) && !o.Has(ColonistTrait.Grower));
            Assert.IsNotNull(cover);
            int tile = -1;
            for (int i = 0; i < c.Board.Tiles.Count; i++)
            {
                if (c.Board.At(i).Building == MainGameBuildingId.None) { tile = i; break; }
            }
            c.DebugPlaceComplete(tile, MainGameBuildingId.Greenhouse);
            cover.TrySetState(ColonistState.Operating, c.Week, tile);
            int xp = cover.Experience;
            c.EndWeek();
            Assert.AreEqual(xp + MainGameData.ExperienceLaborWeek, cover.Experience);
        }

        [Test]
        public void Upgrade_TrainingSpendsPoints_XpDiscountsOne_CapIsExpert()
        {
            var c = MainGameColony.CreateLanding();
            var who = c.Roster[0];
            who.Skill = MainGameData.ColonistSkillTrained;
            who.Experience = 7;
            c.DebugSetUpgradePoints(2);
            Assert.IsFalse(c.TryUpgradeSkill(who, out string shortPts));
            StringAssert.Contains("needs 3 Upgrade Points", shortPts);
            c.DebugSetUpgradePoints(3);
            Assert.IsTrue(c.TryUpgradeSkill(who, out string note));
            Assert.AreEqual(MainGameData.ColonistSkillVeteran, who.Skill);
            Assert.AreEqual(0, c.UpgradePoints);
            Assert.AreEqual(7, who.Experience, "no discount below the old 8 XP line, so XP is kept");
            StringAssert.Contains("is now a Veteran", note);
            // Veteran -> Expert is 4 points, 3 with 14 XP on the job (that XP is used up).
            who.Experience = 14;
            c.DebugSetUpgradePoints(3);
            Assert.AreEqual(3, MainGameColony.SkillTrainPrice(who, out bool discount));
            Assert.IsTrue(discount);
            Assert.IsTrue(c.TryUpgradeSkill(who, out string expert));
            Assert.AreEqual(MainGameData.ColonistSkillExpert, who.Skill);
            Assert.AreEqual(0, who.Experience);
            StringAssert.Contains("is now an Expert", expert);
            c.DebugSetUpgradePoints(10);
            Assert.IsFalse(c.TryUpgradeSkill(who, out string cap));
            StringAssert.Contains("already an Expert", cap);
            Assert.AreEqual(10, c.UpgradePoints);
        }

        [Test]
        public void Upgrade_EachColonistCanTrainOnTheSameScreen()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetUpgradePoints(9);
            for (int i = 0; i < 3; i++)
            {
                c.Roster[i].Skill = MainGameData.ColonistSkillTrained;
                c.Roster[i].Experience = 0;
                Assert.IsTrue(c.TryUpgradeSkill(c.Roster[i], out _));
                Assert.AreEqual(MainGameData.ColonistSkillVeteran, c.Roster[i].Skill);
            }
            Assert.AreEqual(0, c.UpgradePoints);
        }

        [Test]
        public void Upgrade_PointsAwardedPerScreen_PrologueTwo_TerraformThree_Bank()
        {
            var c = MainGameColony.CreateLanding();
            Assert.AreEqual(0, c.UpgradePoints);
            c.EnqueueUpgradeJuncture("prologue:2");
            Assert.AreEqual(2, c.UpgradePoints);
            Assert.AreEqual(2, c.UpgradePointsAwardedFor("prologue:2"));
            c.AcknowledgeUpgradeJuncture();
            Assert.AreEqual(2, c.UpgradePoints, "unspent points carry over after Done");
            c.EnqueueUpgradeJuncture("prologue:2");
            Assert.AreEqual(2, c.UpgradePoints, "a screen already offered awards nothing again");
            c.EnqueueUpgradeJuncture("terraform:air");
            Assert.AreEqual(5, c.UpgradePoints);
            Assert.AreEqual(3, c.UpgradePointsAwardedFor("terraform:air"));
        }

        [Test]
        public void Attribute_RaiseCostsPoints_CapsAtFive()
        {
            var c = MainGameColony.CreateLanding();
            var who = c.Roster[0];
            who.Endurance = 3;
            c.DebugSetUpgradePoints(0);
            Assert.IsFalse(c.TryRaiseAttribute(who, ColonistAttribute.Endurance, out string none));
            StringAssert.Contains("needs 1 Upgrade Point", none);
            c.DebugSetUpgradePoints(3);
            Assert.IsTrue(c.TryRaiseAttribute(who, ColonistAttribute.Endurance, out string note));
            Assert.AreEqual(4, who.Endurance);
            StringAssert.Contains("Endurance is now 4", note);
            Assert.IsTrue(c.TryRaiseAttribute(who, ColonistAttribute.Endurance, out _));
            Assert.AreEqual(5, who.Endurance);
            Assert.AreEqual(0, c.UpgradePoints, "3 -> 4 costs 1, 4 -> 5 costs 2");
            c.DebugSetUpgradePoints(5);
            Assert.IsFalse(c.TryRaiseAttribute(who, ColonistAttribute.Endurance, out string cap));
            StringAssert.Contains("already 5", cap);
        }

        [Test]
        public void Attribute_RollsAreDeterministicAndLeanByType()
        {
            var a = MainGameColony.CreateLanding();
            var b = MainGameColony.CreateLanding();
            for (int i = 0; i < a.Roster.Count; i++)
            {
                foreach (var attr in MainGameColony.RolledAttributes)
                {
                    int v = a.Roster[i].GetAttribute(attr);
                    Assert.AreEqual(v, b.Roster[i].GetAttribute(attr));
                    Assert.That(v, Is.InRange(MainGameData.AttributeMin, MainGameData.AttributeMax));
                }
                var lean = MainGameColony.LeaningFor(a.Roster[i].Traits);
                if (lean != ColonistAttribute.Skill)
                    Assert.GreaterOrEqual(a.Roster[i].GetAttribute(lean), MainGameData.AttributeNeutral, a.Roster[i].Name);
            }
            Assert.AreEqual(ColonistAttribute.Endurance, MainGameColony.LeaningFor(ColonistTrait.Builder));
            Assert.AreEqual(ColonistAttribute.Curiosity, MainGameColony.LeaningFor(ColonistTrait.Scientist));
            Assert.AreEqual(ColonistAttribute.Temperament, MainGameColony.LeaningFor(ColonistTrait.Grower));
        }

        [Test]
        public void Attribute_EnduranceShiftsWorkFatigue_NeutralUnchanged()
        {
            var w = new MainGameColonist { Skill = MainGameData.ColonistSkillTrained };
            w.TrySetState(ColonistState.Operating, 0, 0);
            Assert.AreEqual(15, MainGameColony.ShiftFatigueFor(w));
            w.Endurance = 5;
            Assert.AreEqual(13, MainGameColony.ShiftFatigueFor(w));
            w.Endurance = 1;
            Assert.AreEqual(17, MainGameColony.ShiftFatigueFor(w));
        }

        [Test]
        public void Attribute_NextGenerationKeepsSkill_HalfwayAttributes()
        {
            var parent = new MainGameColonist
            {
                Id = 0, Name = "Mara Voss", Traits = ColonistTrait.Engineer,
                Skill = MainGameData.ColonistSkillExpert, Endurance = 5, Curiosity = 1
            };
            var child = MainGameColony.NextGenerationOf(parent, 0, "Ines Voss");
            Assert.AreEqual(MainGameData.ColonistSkillExpert, child.Skill);
            Assert.AreEqual(ColonistTrait.Engineer, child.Traits);
            var fresh = new MainGameColonist { Id = 0, Name = "Ines Voss", Traits = ColonistTrait.Engineer };
            MainGameColony.RollAttributes(fresh);
            int expectEnd = (int)System.Math.Round((fresh.Endurance + 5) / 2.0, System.MidpointRounding.AwayFromZero);
            Assert.AreEqual(expectEnd, child.Endurance);
        }

        [Test]
        public void Skill_ExpertGrowerYields140_Fatigue5()
        {
            Assert.AreEqual(140, MainGameColony.GreenhouseYieldForTrait(ColonistTrait.Grower, 4));
            Assert.AreEqual(70, MainGameColony.GreenhouseYieldForTrait(ColonistTrait.Generalist, 4));
            Assert.AreEqual(90, MainGameColony.GreenhouseYieldForTrait(ColonistTrait.Grower, 2, 1));
            var expert = new MainGameColonist { Skill = MainGameData.ColonistSkillExpert };
            expert.TrySetState(ColonistState.Operating, 0, 0);
            Assert.AreEqual(5, MainGameColony.ShiftFatigueFor(expert));
        }

        [Test]
        public void Upgrade_JunctureAfterStep1_NotAfterFindingIce()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.Board.At(2).Feature = MainGameFeature.Ice;
            c.Board.At(2).DepositLeft = 40;
            c.Board.At(2).Revealed = true;
            c.Board.FirstIceTiles.Add(2);
            c.StoryCheck(new System.Collections.Generic.List<string>());
            Assert.AreEqual(1, c.MainGameStep);
            Assert.IsFalse(c.HasPendingUpgradeJuncture);
            c.DebugPlaceComplete(2, MainGameBuildingId.Aquifer);
            c.StoryCheck(new System.Collections.Generic.List<string>());
            Assert.AreEqual(2, c.MainGameStep);
            Assert.IsTrue(c.HasPendingUpgradeJuncture);
            Assert.AreEqual("prologue:2", c.PeekPendingUpgradeJuncture());
        }

        [Test]
        public void Upgrade_BuildingBlockedBeforeStep3_ThenCostsMaterialsAndPoints()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetProgress(3, 8);
            GiveTwoHabitats(c);
            var hab = -1;
            for (int i = 0; i < c.Board.Tiles.Count; i++)
                if (c.Board.At(i).Building == MainGameBuildingId.Habitat) { hab = i; break; }
            var who = c.Roster[0];
            who.Experience = 10;
            c.DebugSetUpgradePoints(5);
            Assert.IsFalse(c.TryUpgradeBuilding(hab, out string early));
            StringAssert.Contains("unlock after 20 beds", early);
            c.DebugSetProgress(4, 8);
            c.DebugSetUpgradePoints(1);
            Assert.IsFalse(c.TryUpgradeBuilding(hab, out string fewPts));
            StringAssert.Contains("Need 2 Upgrade Points", fewPts);
            c.DebugSetUpgradePoints(5);
            int mats = c.GetStock(MainGameResourceId.Minerals);
            Assert.IsTrue(c.TryUpgradeBuilding(hab, out string note));
            Assert.AreEqual(1, c.Board.At(hab).UpgradeTier);
            Assert.AreEqual(14, c.BedsFor(c.Board.At(hab)));
            Assert.AreEqual(mats - MainGameData.BuildingUpgradeMaterialsTier1, c.GetStock(MainGameResourceId.Minerals));
            Assert.AreEqual(3, c.UpgradePoints);
            Assert.AreEqual(10, who.Experience, "no colonist pays XP for a building any more");
            StringAssert.Contains("10 beds → 14 beds", note);
        }

        [Test]
        public void Upgrade_HabitatBonusDoesNotSatisfyStep3Gate()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.DebugSetProgress(3, 6);
            int tile = -1;
            for (int i = 0; i < c.Board.Tiles.Count; i++)
            {
                if (c.Board.At(i).Building == MainGameBuildingId.None) { tile = i; break; }
            }
            c.DebugPlaceComplete(tile, MainGameBuildingId.Habitat);
            c.Board.At(tile).UpgradeTier = 2;
            Assert.AreEqual(18, c.TotalBeds());
            Assert.AreEqual(10, c.BaseBeds());
            var log = new System.Collections.Generic.List<string>();
            c.StoryCheck(log);
            Assert.AreEqual(3, c.MainGameStep);
            GiveTwoHabitats(c);
            // GiveTwoHabitats adds two more, plus the upgraded one: base 30, total 38.
            Assert.GreaterOrEqual(c.BaseBeds(), 20);
            c.StoryCheck(log);
            Assert.AreEqual(4, c.MainGameStep);
        }

        [Test]
        public void Upgrade_AtmosphereProcessorAirOnly_IceStays4()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetProgress(4, 8);
            int tile = -1;
            for (int i = 0; i < c.Board.Tiles.Count; i++)
            {
                if (c.Board.At(i).Building == MainGameBuildingId.None) { tile = i; break; }
            }
            c.DebugPlaceComplete(tile, MainGameBuildingId.Oxygen);
            var t = c.Board.At(tile);
            c.DebugSetUpgradePoints(5);
            Assert.AreEqual(4, c.IceConsumedFor(t));
            Assert.AreEqual(12, c.OxygenProducedFor(t));
            Assert.IsTrue(c.TryUpgradeBuilding(tile, out string note));
            Assert.AreEqual(4, c.IceConsumedFor(t));
            Assert.AreEqual(16, c.OxygenProducedFor(t));
            StringAssert.Contains("12 air a shift (ice use stays 4) → 16 air a shift (ice use stays 4)", note);
            StringAssert.Contains("ice use stays 4", note);
            Assert.AreEqual(4, MainGameData.Get(MainGameBuildingId.Oxygen).IceConsumedPerWeek);
        }

        [Test]
        public void Upgrade_AquiferAndCommandPostRejected()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetProgress(4, 8);
            c.DebugSetUpgradePoints(10);
            c.DebugPlaceComplete(2, MainGameBuildingId.Aquifer);
            Assert.IsFalse(c.TryUpgradeBuilding(2, out string aq));
            StringAssert.Contains("Ice Aquifer harvest is not upgraded", aq);
            Assert.IsFalse(c.TryUpgradeBuilding(0, out string cp));
            StringAssert.Contains("Command Post seats are not upgraded", cp);
        }

        [Test]
        public void Upgrade_DeepCoreCostsMaterialsAndPoints()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetProgress(4, 8);
            c.RegisterMineSource(MainGameResourceId.Minerals, want => want);
            c.DebugSetUpgradePoints(2);
            int mats = c.GetStock(MainGameResourceId.Minerals);
            Assert.AreEqual(MainGameData.MineHarvestPerWeek, c.MineHarvestFor());
            Assert.IsTrue(c.TryUpgradeDeepCore(out string note));
            Assert.AreEqual(1, c.DeepCoreUpgradeTier);
            Assert.AreEqual(12, c.MineHarvestFor());
            Assert.AreEqual(mats - 6, c.GetStock(MainGameResourceId.Minerals));
            Assert.AreEqual(0, c.UpgradePoints);
            StringAssert.Contains("8 → 12 Materials", note);
        }

        [Test]
        public void Upgrade_EnqueueHookDoesNotDuplicate()
        {
            var c = MainGameColony.CreateLanding();
            c.EnqueueUpgradeJuncture("air-pressure");
            c.EnqueueUpgradeJuncture("air-pressure");
            Assert.AreEqual("air-pressure", c.PeekPendingUpgradeJuncture());
            c.AcknowledgeUpgradeJuncture();
            Assert.IsFalse(c.HasPendingUpgradeJuncture);
            c.EnqueueUpgradeJuncture("air-pressure");
            Assert.IsFalse(c.HasPendingUpgradeJuncture);
        }

        static MainGameColony TerraformColony()
        {
            var c = MainGameColony.CreateLanding();
            c.SetDistanceFn((a, b) => a == b ? 0 : 1);
            c.DebugPlaceComplete(1, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(2, MainGameBuildingId.WindTurbine);
            c.DebugSetIce(40);
            c.DebugSetProgress(MainGameData.MainGameSteps, 20);
            c.BeginTerraformChapter();
            return c;
        }

        [Test]
        public void Terraform_DoesNotStartBeforeContract()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetProgress(5, 16);
            c.BeginTerraformChapter();
            Assert.IsFalse(c.TerraformChapterActive);
        }

        [Test]
        public void Terraform_AirRisesFromProcessor_IceUseStays4()
        {
            var c = TerraformColony();
            float air0 = c.PlanetAtmosphere;
            int ice0 = c.IceStock;
            c.EndWeek();
            Assert.Greater(c.AirProducedThisWeek, 0);
            Assert.AreEqual(air0 + c.AirProducedThisWeek * MainGameData.TerraformAtmospherePerAir, c.PlanetAtmosphere, 0.0001);
            Assert.AreEqual(4, MainGameData.Get(MainGameBuildingId.Oxygen).IceConsumedPerWeek);
            Assert.AreEqual(ice0 - 4, c.IceStock);
            Assert.AreEqual(4, c.IceConsumedFor(c.Board.At(1)));
        }

        [Test]
        public void Terraform_HeatFromProcessorAndWindmill()
        {
            var c = TerraformColony();
            float t0 = c.PlanetTemperature;
            c.EndWeek();
            Assert.AreEqual(t0 + MainGameData.TerraformHeatPerProcessor + MainGameData.TerraformHeatPerWindmill, c.PlanetTemperature, 0.0001);
        }

        [Test]
        public void Terraform_MeltOnlyAtOrAboveZero_GoalIs5Percent_HarvestUnchanged()
        {
            var c = TerraformColony();
            c.Board.At(3).Feature = MainGameFeature.Ice;
            c.Board.At(3).DepositLeft = 40;
            c.Board.At(3).Revealed = true;
            c.DebugPlaceComplete(3, MainGameBuildingId.Aquifer);
            Assert.AreEqual(8, MainGameData.Get(MainGameBuildingId.Aquifer).IceHarvestPerWeek);
            c.DebugSetClimate(c.PlanetAtmosphere, -10f, 0f);
            int ice0 = c.IceStock;
            c.EndWeek();
            Assert.AreEqual(8, c.IceHarvestedThisWeek);
            Assert.AreEqual(0f, c.PlanetWater, 0.0001);
            Assert.AreEqual(ice0 - 4 + 8, c.IceStock);
            c.DebugSetClimate(c.PlanetAtmosphere, 0f, 0f);
            c.EndWeek();
            Assert.AreEqual(8, c.IceHarvestedThisWeek);
            Assert.AreEqual(8 * MainGameData.TerraformWaterPerIce, c.PlanetWater, 0.0001);
            Assert.AreEqual(5f, MainGameData.TerraformWaterGoal);
        }

        [Test]
        public void Terraform_MilestonesCompleteInOrder_AndOpenUpgrade()
        {
            var c = TerraformColony();
            Assert.AreEqual(0, c.TerraformMilestone);
            c.DebugSetClimate(MainGameData.TerraformAtmosphereGoal, -60f, 0f);
            c.EndWeek();
            Assert.AreEqual(1, c.TerraformMilestone);
            Assert.AreEqual("terraform:air", c.PeekPendingUpgradeJuncture());
            StringAssert.Contains("0.30 atm", c.LastTerraformNote);
            c.AcknowledgeUpgradeJuncture();
            c.DebugSetClimate(c.PlanetAtmosphere, MainGameData.TerraformTemperatureGoal, 0f);
            c.EndWeek();
            Assert.AreEqual(2, c.TerraformMilestone);
            Assert.AreEqual("terraform:warmth", c.PeekPendingUpgradeJuncture());
            c.AcknowledgeUpgradeJuncture();
            // Keep temperature below the 5°C plant-safe line after this week's heat so water can complete on its own.
            c.DebugSetClimate(c.PlanetAtmosphere, -10f, MainGameData.TerraformWaterGoal);
            c.EndWeek();
            Assert.AreEqual(3, c.TerraformMilestone);
            Assert.AreEqual("terraform:water", c.PeekPendingUpgradeJuncture());
            c.AcknowledgeUpgradeJuncture();
            Assert.IsFalse(c.HasOutdoorPlants);
            c.DebugSetClimate(MainGameData.TerraformAtmosphereGoal, MainGameData.TerraformPlantTemperature, MainGameData.TerraformWaterGoal);
            c.EndWeek();
            Assert.AreEqual(4, c.TerraformMilestone);
            Assert.IsTrue(c.HasOutdoorPlants);
            Assert.AreEqual("terraform:plants", c.PeekPendingUpgradeJuncture());
        }

        [Test]
        public void Terraform_PlantsNeedAllThreeLines()
        {
            var c = TerraformColony();
            // After this week, heat is +5°C, so −1°C becomes 4°C: warmth and water can complete, plants cannot.
            c.DebugSetClimate(MainGameData.TerraformAtmosphereGoal, -1f, MainGameData.TerraformWaterGoal);
            c.EndWeek();
            Assert.AreEqual(3, c.TerraformMilestone);
            Assert.IsFalse(c.HasOutdoorPlants);
            c.EndWeek();
            Assert.IsTrue(c.HasOutdoorPlants);
            Assert.AreEqual(4, c.TerraformMilestone);
        }

        [Test]
        public void Terraform_GoalsListNamesAllFour()
        {
            var c = TerraformColony();
            string text = c.StatsText();
            StringAssert.Contains("TERRAFORMING", text);
            StringAssert.Contains("Air pressure", text);
            StringAssert.Contains("Temperature", text);
            StringAssert.Contains("Liquid water", text);
            StringAssert.Contains("First outdoor plants", text);
            StringAssert.Contains("0.30", text);
            StringAssert.Contains("5%", text);
        }
    }
}
