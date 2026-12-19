using System.Collections.Generic;
using NUnit.Framework;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.MainGame;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    public class MainGameColonyTests
    {
        [Test]
        public void BuildingInfo_HabitatHasTenBedsAndTwoBuildWeeks()
        {
            var info = MainGameData.Get(MainGameBuildingId.Habitat);
            Assert.AreEqual(10, info.Beds);
            Assert.AreEqual(2, info.BuildWeeks);
            Assert.AreEqual(2, MainGameData.Get(MainGameBuildingId.Oxygen).BuildWeeks);
            Assert.AreEqual(2, MainGameData.Get(MainGameBuildingId.WindTurbine).BuildWeeks);
            Assert.AreEqual(2, MainGameData.Get(MainGameBuildingId.Aquifer).BuildWeeks);
            Assert.AreEqual(1, MainGameData.Get(MainGameBuildingId.Solar).BuildWeeks);
            Assert.AreEqual(1, MainGameData.Get(MainGameBuildingId.Greenhouse).BuildWeeks);
            Assert.AreEqual(1, MainGameData.Get(MainGameBuildingId.Commons).BuildWeeks);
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
            Assert.AreEqual(20 + MainGameData.ShipStartBunks, c.TotalBeds(), "two Habitats plus the ship's 12 bunks (Brian t84u)");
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
        public void Preview_UnsurveyedDeposit_RefusesWithSurveyThisSpotFirst()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.Unlocked.Add(MainGameBuildingId.Habitat);
            c.Board.At(4).Feature = MainGameFeature.Ice;
            c.Board.At(4).DepositLeft = 40;
            c.Board.At(4).Revealed = false;
            Assert.IsFalse(c.Preview(4, MainGameBuildingId.Habitat, out string reason));
            StringAssert.Contains("Survey this spot first", reason);
            c.Board.At(5).Revealed = false;
            c.Board.At(5).Feature = MainGameFeature.None;
            c.Board.At(5).DepositLeft = 0;
            Assert.IsTrue(c.Preview(5, MainGameBuildingId.Habitat, out reason), reason);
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
            // Brian 2026-12-08: the Atmosphere Processor unlocks together with the Ice Aquifer when ice is found.
            Assert.IsTrue(c.Unlocked.Contains(MainGameBuildingId.Oxygen));
        }

        [Test]
        public void RevealIceTilesForSurvey_Step0_IceBesideTrail_AdvancesStoryAndUnlocksAquiferAndProcessor()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.Board.At(4).Feature = MainGameFeature.Ice;
            c.Board.At(4).DepositLeft = 300;
            Assert.IsFalse(c.Unlocked.Contains(MainGameBuildingId.Aquifer));
            c.RevealIceTilesForSurvey(new[] { 4 });
            Assert.IsTrue(c.Board.At(4).Revealed);
            Assert.AreEqual(1, c.MainGameStep);
            Assert.IsTrue(c.Unlocked.Contains(MainGameBuildingId.Aquifer));
            Assert.IsTrue(c.Unlocked.Contains(MainGameBuildingId.Oxygen));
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
        public void NoHaulPenalty_SiteCrewHoursDoNotGrowWithDistance()
        {
            // Part C (2026-12-11): HaulWeeks is gone; builders walk out in real time.
            var far = MainGameColony.CreateLanding();
            far.Unlocked.Add(MainGameBuildingId.Habitat);
            far.SetSupplyDistanceFn(_ => 8);
            Assert.IsTrue(far.TryPlace(5, MainGameBuildingId.Habitat, out _));
            Assert.AreEqual(MainGameData.CrewHoursFor(MainGameBuildingId.Habitat), far.Board.Sites[0].CrewHoursTotal, 1e-3f);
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
            int o2 = MainGameData.Get(MainGameBuildingId.Oxygen).OxygenProducedPerWeek - c.O2Need();
            c.EndWeek();
            Assert.AreEqual(1, c.Board.Sites[0].WeeksDone);
            Assert.AreEqual(MainGameBuildingId.None, c.Board.At(5).Building);
            Assert.AreEqual(air + o2, c.Oxygen);
            c.EndWeek();
            Assert.AreEqual(0, c.Board.Sites.Count);
            Assert.AreEqual(MainGameBuildingId.Habitat, c.Board.At(5).Building);
            Assert.AreEqual(air + 2 * o2, c.Oxygen);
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
            c.DebugAddSettlers(6); // 18 people on 12 ship bunks: unhoused, so Satisfaction keeps falling (Brian t84u)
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
            StringAssert.Contains("Beds " + MainGameData.ShipStartBunks + "/" + MainGameData.BedsGoal, stats);
            StringAssert.Contains("Air 50 · need 0.9 a day", stats);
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
            StringAssert.Contains("Waiting on Ice Aquifer · ", stats);
            StringAssert.Contains("of work left", stats);
        }

        [Test]
        public void Stats_BedsGoal_ShowsHowManyAreReady()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetProgress(3, 4);
            c.DebugPlaceComplete(1, MainGameBuildingId.Habitat);
            c.DebugPlaceComplete(2, MainGameBuildingId.Habitat);
            string stats = c.StatsText();
            // Two Habitats (20) plus the ship's 12 bunks = 32, which meets the 20-bed goal (back to 20, Brian t136u).
            StringAssert.Contains("→ Beds 32/" + MainGameData.BedsGoal, stats);
            StringAssert.Contains("32 are ready", stats);
            StringAssert.Contains("✓ Find ice", stats);
        }

        [Test]
        public void WeekBriefing_Opening_IsMaraAndNamesTheFirstJob()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            var briefing = MainGameWeekBriefing.Opening(c);
            Assert.AreEqual("Mara Voss", briefing.Speaker);
            Assert.AreEqual("FIRST: FIND ICE", briefing.Role);
            Assert.AreEqual(MainGameBriefingTone.Progress, briefing.Tone);
            StringAssert.Contains("FIND ICE", briefing.Speech);
            StringAssert.Contains("Survey Team", briefing.Speech);
            // Brian 2026-12-16 (t690u): Orbital Scan must be researched first, so the opening briefing no longer offers it.
            StringAssert.DoesNotContain("Orbital Scan", briefing.Speech);
            StringAssert.Contains("Click the Starship to go inside and build a Hydroponics Rack", briefing.Speech);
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
                Assert.AreEqual(MainGameTimeLapse.Speed.Fastest, clock.CurrentSpeed, "PK item 37: the step runs one hour at 1000x");
                clock.NotePlay(); // free while the step runs
                Assert.AreEqual(0, clock.PlaysLeft);

                float day = MainGameTimeLapse.PlayStepSeconds;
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

        // ---------------- Continuous 1x (Brian t481u, 2026-12-11) ----------------

        [Test]
        public void ContinuousOneX_DefaultsToNormal_NotPaused()
        {
            var go = new GameObject("ContinuousOneXDefaultTest");
            var previousScale = Time.timeScale;
            try
            {
                var clock = go.AddComponent<MainGameTimeLapse>();
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, MainGameTimeLapse.DefaultSpeed);
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);
                Assert.IsFalse(clock.IsPaused);
                Assert.IsFalse(clock.ManuallyPaused);
                Assert.AreEqual(1f, Time.timeScale);
                Assert.AreEqual("1x", clock.SpeedLabel());
            }
            finally
            {
                Object.DestroyImmediate(go);
                Time.timeScale = previousScale;
            }
        }

        [Test]
        public void ContinuousOneX_SpaceTogglesPauseAndOneX()
        {
            var go = new GameObject("ContinuousOneXSpaceTest");
            var previousScale = Time.timeScale;
            try
            {
                var clock = go.AddComponent<MainGameTimeLapse>();
                clock.TogglePause();
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
                Assert.IsTrue(clock.ManuallyPaused);
                Assert.AreEqual(0f, Time.timeScale);
                clock.TogglePause();
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);
                Assert.IsFalse(clock.ManuallyPaused);
                Assert.AreEqual(1f, Time.timeScale);
                clock.ManualPause(); // the II button
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
                clock.SetSpeed(MainGameTimeLapse.Speed.Normal); // the 1x button
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Time.timeScale = previousScale;
            }
        }

        [Test]
        public void ContinuousOneX_BriefingsAndMenusHoldThenResumeAtOneX_ManualPauseSticks()
        {
            var go = new GameObject("ContinuousOneXHoldTest");
            var previousScale = Time.timeScale;
            try
            {
                var clock = go.AddComponent<MainGameTimeLapse>();
                // Opening briefing on a fresh run: held while open, 1x after Continue.
                clock.HoldForBriefing(true);
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
                Assert.AreEqual(0f, Time.timeScale);
                clock.ReleaseBriefingHold();
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);
                Assert.AreEqual(1f, Time.timeScale);

                // Esc pause menu: holds, then back to 1x.
                clock.PauseForOverlay();
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
                Assert.IsFalse(clock.ManuallyPaused, "a menu is not a manual pause");
                clock.ResumeAfterOverlay();
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);

                // A manual pause survives a report and a menu.
                clock.TogglePause();
                clock.HoldForBriefing(true);
                clock.ReleaseBriefingHold();
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
                clock.ResumeAfterOverlay();
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
                clock.TogglePause();
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);

                // The shift report's Pause still pauses; Next shift runs.
                clock.HoldForBriefing(true);
                clock.ReleaseBriefingHoldPaused();
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
                clock.HoldForBriefing(true);
                clock.ReleaseBriefingHoldAndRun();
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Time.timeScale = previousScale;
            }
        }

        [Test]
        public void ContinuousOneX_FastHolds_ReturnToOneX_OrToTheManualPause()
        {
            var go = new GameObject("ContinuousOneXJogTest");
            var previousScale = Time.timeScale;
            try
            {
                var clock = go.AddComponent<MainGameTimeLapse>();
                clock.BeginJog(MainGameTimeLapse.Speed.Faster, fromPointer: true);
                Assert.AreEqual(MainGameTimeLapse.Speed.Faster, clock.CurrentSpeed);
                clock.EndJog();
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed, "letting go of 100x goes back to 1x, not to pause");

                clock.ManualPause();
                clock.BeginJog(MainGameTimeLapse.Speed.Fast, fromPointer: true);
                Assert.AreEqual(MainGameTimeLapse.Speed.Fast, clock.CurrentSpeed);
                clock.EndJog();
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed, "a hold from a manual pause returns to the pause");

                clock.BeginJog(MainGameTimeLapse.Speed.Normal, fromPointer: true); // the 1x button resumes
                clock.EndJog();
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Time.timeScale = previousScale;
            }
        }

        // ---------------- Pause-choice (t691u): report Pause vs Next shift ----------------

        [Test]
        public void PauseChoice_NewRunAndLoad_StartAtOneX()
        {
            var go = new GameObject("PauseChoiceStartTest");
            var previousScale = Time.timeScale;
            try
            {
                var clock = go.AddComponent<MainGameTimeLapse>();
                clock.SetSpeed(MainGameTimeLapse.Speed.Fast);
                // Brian t481u: a new run (and a load) runs at 1x; nothing starts paused.
                clock.ResetForNewRun();
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);
                Assert.AreEqual(1f, Time.timeScale);
                clock.SetSpeed(MainGameTimeLapse.Speed.Fast);
                clock.ResetForNewRun();
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);
                clock.SetSpeed(MainGameTimeLapse.Speed.Pause);
                clock.ResetForNewRun(); // a manual pause does not carry into the next run
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);
                Assert.IsFalse(clock.ManuallyPaused);
                Assert.AreEqual(1f, Time.timeScale);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Time.timeScale = previousScale;
            }
        }

        [Test]
        public void PauseChoice_ShiftReport_PauseStaysPaused_NextShiftRuns()
        {
            var go = new GameObject("PauseChoiceReportTest");
            var previousScale = Time.timeScale;
            try
            {
                var clock = go.AddComponent<MainGameTimeLapse>();
                clock.SetSpeed(MainGameTimeLapse.Speed.Fast);
                clock.NotifyManualEndWeek();
                clock.HoldForBriefing(true);
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
                clock.ReleaseBriefingHoldPaused();
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
                Assert.AreEqual(0f, Time.timeScale);

                clock.SetSpeed(MainGameTimeLapse.Speed.Fast);
                clock.HoldForBriefing(true);
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
                clock.ReleaseBriefingHoldAndRun();
                Assert.AreEqual(MainGameTimeLapse.Speed.Fast, clock.CurrentSpeed);
                Assert.Greater(Time.timeScale, 1f);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Time.timeScale = previousScale;
            }
        }

        [Test]
        public void PauseChoice_NextShift_RunsEvenAfterADayStepReport()
        {
            var go = new GameObject("PauseChoiceDayStepReportTest");
            var previousScale = Time.timeScale;
            try
            {
                var clock = go.AddComponent<MainGameTimeLapse>();
                clock.SetSpeed(MainGameTimeLapse.Speed.Pause);
                clock.HoldForBriefing(true);
                // A day-step that crossed a shift end used to stay paused after Continue.
                clock.ReleaseBriefingHoldAndRun();
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Time.timeScale = previousScale;
            }
        }

        [Test]
        public void PauseChoice_UpgradeDone_HonorsNextShift()
        {
            var go = new GameObject("PauseChoiceUpgradeTest");
            var previousScale = Time.timeScale;
            try
            {
                var clock = go.AddComponent<MainGameTimeLapse>();
                clock.SetSpeed(MainGameTimeLapse.Speed.Normal);
                clock.HoldForBriefing(true);
                clock.ArmRunWhenHoldReleases();
                clock.ReleaseBriefingHoldHonoringChoice();
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);

                // No Next shift armed: the Upgrade screen hands the clock back at 1x (Brian t481u) ...
                clock.HoldForBriefing(true);
                clock.ReleaseBriefingHoldHonoringChoice();
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);

                // ... unless the report's Pause was chosen.
                clock.HoldForBriefing(true);
                clock.MarkPauseChoice();
                clock.ReleaseBriefingHoldHonoringChoice();
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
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
            Assert.IsFalse(c.Research.TryBegin(MainGameResearchId.FasterBuild, out _), "t690u: no research before a Science Lab");
            c.DebugPlaceComplete(8, MainGameBuildingId.ScienceLab);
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

        static MainGameColony Step4BoardWithFoundSecondIce()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.Unlocked.Add(MainGameBuildingId.Aquifer);
            c.DebugSetProgress(4, 12);
            c.SetDistanceFn((a, b) => System.Math.Abs(a - b));
            while (c.Board.Tiles.Count < 24)
                c.Board.Tiles.Add(new MainGameTile { Index = c.Board.Tiles.Count });
            SeedFirstAndSecondIce(c, first: 2, second: 10);
            return c;
        }

        [Test]
        public void Step4_SecondAquifer_BesideFoundIce_PlacesAndFarFromItIsRefused()
        {
            var c = Step4BoardWithFoundSecondIce();
            c.RevealIceTilesForSurvey(new List<int> { 10 });
            Assert.IsTrue(c.SecondIceObjectiveFound);
            Assert.IsTrue(c.Board.At(10).Revealed);
            Assert.IsTrue(c.CanPlaceAquiferPad(11), "A hex beside the newly found ice takes the second aquifer.");
            Assert.IsTrue(c.Preview(11, MainGameBuildingId.Aquifer, out string reason), reason);
            Assert.IsFalse(c.Preview(4, MainGameBuildingId.Aquifer, out _), "Beside the first ice does not count as the new ice.");
        }

        [Test]
        public void Step4_FoundButStillHiddenSecondIce_IsUncoveredSoTheGhostHexBuilds()
        {
            // Brian t466u: the find flag was set but the ice pad itself stayed hidden, so every hex beside the ghost said
            // "must be within 3 tiles of revealed ice".
            var c = Step4BoardWithFoundSecondIce();
            c.RevealIceTilesForSurvey(new List<int> { 10 });
            c.Board.At(10).Revealed = false;
            Assert.IsTrue(c.SecondIceObjectiveFound);
            Assert.IsFalse(c.Preview(11, MainGameBuildingId.Aquifer, out string before));
            StringAssert.Contains("within 3 tiles", before);

            Assert.AreEqual(10, c.HealFoundSecondIce());
            Assert.IsTrue(c.Board.At(10).Revealed);
            Assert.IsTrue(c.ShouldShowAquiferGhost(10));
            Assert.IsTrue(c.Preview(11, MainGameBuildingId.Aquifer, out string after), after);
            Assert.AreEqual(-1, c.HealFoundSecondIce(), "Nothing left to uncover the second time.");
        }

        [Test]
        public void OpeningIcePad_UncoveredByTheSurvey_IsNeverReseededOrRehidden()
        {
            // Brian t466u: the Orbital Scan card rebuild re-ran the opening-ice setup and hid the found second ice again.
            var hidden = new MainGameTile { Index = 1, Feature = MainGameFeature.Ice, DepositLeft = 300, Revealed = false };
            var found = new MainGameTile { Index = 2, Feature = MainGameFeature.Ice, DepositLeft = 238, Revealed = true };
            Assert.IsTrue(MainGameController.OpeningIcePadMayBeSeeded(hidden));
            Assert.IsFalse(MainGameController.OpeningIcePadMayBeSeeded(found), "A pad the survey uncovered must stay uncovered.");
            Assert.IsFalse(MainGameController.OpeningIcePadMayBeSeeded(null));
        }

        [Test]
        public void GhostSnapTick_PlaysOnlyWhenTheFinalCellChanges()
        {
            // Brian t467u/t468u: the tick compared the raw snap cell, which left the ghost pad every frame while the pointer
            // sat near a ghost, so it played every frame. It now compares final cell to final cell.
            var pad = new Vector2Int(335, 125);
            var other = new Vector2Int(334, 124);
            Assert.IsFalse(GameDevTV.RTS.Player.PlayerInput.SnapTickDue(pad, pad), "Same final cell: silent.");
            Assert.IsTrue(GameDevTV.RTS.Player.PlayerInput.SnapTickDue(pad, other), "A real move ticks once.");
            Assert.IsTrue(GameDevTV.RTS.Player.PlayerInput.SnapTickDue(null, pad), "First cell ticks.");
            Assert.IsFalse(GameDevTV.RTS.Player.PlayerInput.SnapTickDue(pad, null), "No cell: silent.");
        }

        [Test]
        public void Step4_HealFoundSecondIce_LeavesAnUnfoundSecondIceHidden()
        {
            var c = Step4BoardWithFoundSecondIce();
            Assert.IsFalse(c.SecondIceObjectiveFound);
            Assert.AreEqual(-1, c.HealFoundSecondIce());
            Assert.IsFalse(c.Board.At(10).Revealed, "Only a found second ice may be uncovered.");
        }

        [Test]
        public void AquiferGhostHex_SkipsAHexThatStillHidesADeposit()
        {
            // Brian t466u: the ghost sat on a hex hiding another deposit; building there said "Survey this spot first".
            var c = Step4BoardWithFoundSecondIce();
            c.RevealIceTilesForSurvey(new List<int> { 10 });
            c.Board.At(11).Feature = MainGameFeature.Minerals;
            c.Board.At(11).DepositLeft = 50;
            c.Board.At(11).Revealed = false;
            Assert.IsFalse(c.CanSuggestAquiferPad(11, 10), "A hex hiding an unsurveyed deposit is not a ghost spot.");
            Assert.IsFalse(c.CanPlaceAquiferPad(11));
            Assert.IsTrue(c.CanSuggestAquiferPad(9, 10));
            Assert.IsTrue(c.Preview(9, MainGameBuildingId.Aquifer, out string reason), reason);
            Assert.IsFalse(c.CanSuggestAquiferPad(10, 10), "Never on the ice itself.");
            Assert.IsFalse(c.CanSuggestAquiferPad(20, 10), "Never farther than the harvest range.");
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
        public void TryExplainSurveyTeamBlock_DoesNotChangeState()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRoster(new[] { ("Ava Reyes", ColonistTrait.Surveyor), ("Malik Haddad", ColonistTrait.Surveyor) });
            foreach (var p in c.Roster) p.Hungry = true;
            Assert.IsTrue(c.TryExplainSurveyTeamBlock(3, out string why));
            StringAssert.Contains("hungry", why);
            Assert.AreEqual(0, c.SurveyTeam().Count);
            Assert.IsTrue(c.TryExplainSurveyTeamBlock(3, out _));
        }

        [Test]
        public void Guidance_SurveyBlockedByHunger_HintLeadsWithBlocker()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRoster(new[] { ("Ava Reyes", ColonistTrait.Surveyor), ("Malik Haddad", ColonistTrait.Surveyor) });
            foreach (var p in c.Roster) p.Hungry = true;
            string hint = MainGameGuidance.ActionHint(c, out _, out _);
            StringAssert.StartsWith("DO THIS: No volunteers", hint);
            StringAssert.Contains("hungry", hint);
            StringAssert.DoesNotContain("DO THIS: FIND ICE FIRST", hint);
            StringAssert.Contains("Then:", hint);
        }

        [Test]
        public void Guidance_SurveyBlockedByRations_HintLeadsWithBlocker()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRations(0);
            string hint = MainGameGuidance.ActionHint(c, out _, out _);
            StringAssert.Contains("DO THIS: Survey Team needs 6 rations", hint);
            StringAssert.Contains("you have 0", hint);
            StringAssert.Contains("Then:", hint);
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
            Assert.AreEqual(MainGameBuildingId.None, c.Board.At(5).Building);
            Assert.AreEqual(MainGameBuildingId.None, c.Board.At(6).Building);
            Assert.AreEqual(1, c.Board.Sites[0].WeeksDone);
            Assert.IsTrue(log.Exists(l => l.Contains("Habitat Domes waited")));

            c.EndWeek();
            Assert.AreEqual(MainGameBuildingId.Habitat, c.Board.At(5).Building);
            Assert.AreEqual(MainGameBuildingId.None, c.Board.At(6).Building);

            c.EndWeek();
            Assert.AreEqual(1, c.Board.Sites[0].WeeksDone);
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
            Assert.IsTrue(log.Exists(l => l.Contains("The Commons filled this week — Faith +1.")));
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
            Assert.IsFalse(HasAlert(c, "A Commons would make our days off count."));
            Assert.AreEqual(0, c.ForecastAlerts().Count);
        }

        [Test]
        public void Alerts_RestSeatsShort_WarnsBeforeTheWeek()
        {
            var c = Crowd(14);
            Assert.IsFalse(HasAlert(c, "A Commons would make our days off count."));
            c.Unlocked.Add(MainGameBuildingId.Commons);
            Assert.IsTrue(HasAlert(c, "A Commons would make our days off count."));
            Assert.IsFalse(HasAlert(c, "will skip their day off"));
        }

        [Test]
        public void Alerts_FoodRunsOutThisWeek_SaysHowManyMealsShort()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRations(80);
            Assert.IsTrue(HasAlert(c, "Food runs out within 7 days — 4 meals short."));
            c.DebugSetRations(200);
            Assert.IsTrue(HasAlert(c, "Rations run out in about 16.7 days"));
        }

        [Test]
        public void Alerts_WasteAndShuttle_WarnAhead()
        {
            var c = Crowd(20);
            Assert.IsTrue(HasAlert(c, "Waste passes 40 within 7 days"));
            var s = MainGameColony.CreateLanding();
            s.DebugScheduleShuttle(s.Week + 1);
            Assert.IsTrue(HasAlert(s, "Shuttle lands in 7 days with 6 more — waste 12/18 a day"));
        }

        static MainGameColony.ColonistComplaint Complaint(MainGameColony c, string key) =>
            c.ForecastComplaints().Find(x => x.Key == key);

        [Test]
        public void Complaints_Landing_IsQuiet()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            var rest = Complaint(c, "rest");
            Assert.IsNull(rest);
            Assert.AreEqual(0, c.ForecastComplaints().Count);
        }

        [Test]
        public void Complaints_FoodLow_NamedColonistGivesRealNumbers()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRations(200);
            var food = Complaint(c, "food");
            Assert.IsNotNull(food);
            Assert.AreEqual(1, food.Level);
            StringAssert.Contains("about 16.7 days of food left (200 rations, we eat 12 a day)", food.Text);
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
            StringAssert.Contains("The shuttle lands in 14 days with 6 more people. We only have 12 beds for 18.", beds.Text);
        }

        [Test]
        public void Complaints_ShuttleLanded_PeopleWithoutBeds()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugLandShuttle();
            c.DebugAddSettlers(3); // the ship's 12 bunks house the landing crew now (Brian t84u), so it takes newcomers to run short
            var beds = Complaint(c, "beds");
            Assert.IsNotNull(beds);
            Assert.AreEqual(2, beds.Level);
            StringAssert.Contains("3 of us have no bed. There are 12 beds for 15 people.", beds.Text);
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
            StringAssert.Contains("Soon I'll be into overtime on the Atmosphere Processor shift (fatigue 70, we rest at 80), and there's no free Engineer to take over my shift.", ot.Text);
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
            c.DebugAddSettlers(2); // the ship's 12 bunks count as beds now (Brian t84u), so it takes 12 resting colonists to fill them
            int bunks = c.TotalBeds();
            foreach (var o in c.Roster)
            {
                if (o == w || n >= bunks) continue;
                if (o.TrySetState(ColonistState.Resting, c.Week)) n++; // every bunk taken
            }
            var ot = Complaint(c, "overtime");
            Assert.IsNotNull(ot);
            Assert.AreEqual(2, ot.Level);
            Assert.AreEqual(w.Name, ot.Speaker);
            StringAssert.Contains("I'm working overtime on the Atmosphere Processor shift: fatigue 85, we rest at 80, but there's nowhere to rest: 12 of us fill all 12 beds and bunks.", ot.Text);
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
            StringAssert.Contains("tire more slowly (1.4 fatigue a day)", c.LastRotationNote);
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
            StringAssert.Contains("Yield is 5 meals a day", c.LastRotationNote);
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
            StringAssert.Contains("lands in about 14 days", booked);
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
            StringAssert.Contains("we eat 19 a day", food.Text);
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
            c.Unlocked.Add(MainGameBuildingId.Commons);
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
                "Heads up: Water runs low in about 1.5 weeks — ice above 8 can be refined into water."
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
        public void Dots_Item27_IdleRestingAndHomeAreIndoors_EvaStatesAreOutdoors()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRoster(new[] { ("Tomas Okafor", ColonistTrait.Builder), ("Lena Petrova", ColonistTrait.Builder),
                ("Ava Reyes", ColonistTrait.Surveyor), ("Malik Haddad", ColonistTrait.Surveyor) });
            c.Unlocked.Add(MainGameBuildingId.Habitat);
            c.SetSupplyDistanceFn(_ => 0);
            c.DebugSetOxygen(100);
            foreach (var p in c.Roster) Assert.IsFalse(c.DotIsOutdoors(p), "idle at the Command Post is inside: " + p.Name);

            // A build pad is EVA for its crew; the people who stay idle stay inside.
            Assert.IsTrue(c.TryPlace(5, MainGameBuildingId.Habitat, out _));
            Assert.AreEqual(ColonistState.Building, c.Roster[0].State);
            Assert.IsTrue(c.DotIsOutdoors(c.Roster[0]));
            Assert.IsTrue(c.DotIsOutdoors(c.Roster[1]));
            Assert.IsFalse(c.DotIsOutdoors(c.Roster[2]));

            // Suiting up and the trail are EVA.
            Assert.IsTrue(c.TryReserveSurveyTeam(3, out _));
            Assert.AreEqual(ColonistState.SuitingUp, c.Roster[2].State);
            Assert.IsTrue(c.DotIsOutdoors(c.Roster[2]));
            c.BeginReservedSurvey(3);
            Assert.AreEqual(ColonistState.Surveying, c.Roster[2].State);
            Assert.IsTrue(c.DotIsOutdoors(c.Roster[2]));

            // The dome finishes: its builders go home and are indoors again; resting is indoors too.
            c.EndWeek();
            c.EndWeek();
            Assert.AreEqual(MainGameBuildingId.Habitat, c.Board.At(5).Building);
            foreach (var p in c.Roster)
            {
                if (p.State == ColonistState.Surveying || p.State == ColonistState.SuitingUp) continue;
                if (p.State == ColonistState.Building || p.State == ColonistState.Operating) continue;
                Assert.IsFalse(c.DotIsOutdoors(p), p.Name + " in state " + p.State + " is inside");
            }
        }

        [Test]
        public void Dots_IdleAndOffShiftCrewGoAboardTheShip()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRoster(new[] { ("Tomas Okafor", ColonistTrait.Builder), ("Lena Petrova", ColonistTrait.Builder),
                ("Ava Reyes", ColonistTrait.Surveyor), ("Malik Haddad", ColonistTrait.Surveyor) });
            c.Unlocked.Add(MainGameBuildingId.Habitat);
            c.SetSupplyDistanceFn(_ => 0);
            c.DebugSetOxygen(100);
            foreach (var p in c.Roster) Assert.IsTrue(c.DotGoesAboard(p, false), "no job: aboard " + p.Name);

            Assert.IsTrue(c.TryPlace(5, MainGameBuildingId.Habitat, out _));
            Assert.AreEqual(ColonistState.Building, c.Roster[0].State);
            Assert.IsFalse(c.DotGoesAboard(c.Roster[0], false), "on a pad during work hours: outside");
            Assert.IsTrue(c.DotGoesAboard(c.Roster[0], true), "off shift: back aboard");
            Assert.IsTrue(c.DotGoesAboard(c.Roster[2], false), "still no job: aboard");

            // The Survey Team keeps its own on-foot timeline.
            Assert.IsTrue(c.TryReserveSurveyTeam(3, out _));
            Assert.IsFalse(c.DotGoesAboard(c.Roster[2], true));
            Assert.AreEqual(4, c.Roster.Count, "aboard colonists still count");
        }

        [Test]
        public void Dots_Item27_OperatorsAreOutdoorsOnlyAtOutdoorPlants()
        {
            Assert.IsTrue(MainGameColony.IsOutdoorOperatorBuilding(MainGameBuildingId.Oxygen));
            Assert.IsTrue(MainGameColony.IsOutdoorOperatorBuilding(MainGameBuildingId.RegolithProcessor));
            Assert.IsTrue(MainGameColony.IsOutdoorOperatorBuilding(MainGameBuildingId.Co2Collector));
            Assert.IsTrue(MainGameColony.IsOutdoorOperatorBuilding(MainGameBuildingId.SabatierPlant));
            foreach (var id in new[] { MainGameBuildingId.Greenhouse, MainGameBuildingId.ScienceLab, MainGameBuildingId.Habitat,
                MainGameBuildingId.Commons, MainGameBuildingId.CommandPost, MainGameBuildingId.Solar, MainGameBuildingId.WindTurbine })
                Assert.IsFalse(MainGameColony.IsOutdoorOperatorBuilding(id), id.ToString());

            var c = MainGameColony.CreateLanding();
            c.DebugSetRoster(new[] { ("Kenji Sato", ColonistTrait.Engineer), ("Jonah Becker", ColonistTrait.Grower),
                ("Tomas Okafor", ColonistTrait.Builder) });
            c.SetSupplyDistanceFn(_ => 0);
            c.DebugSetOxygen(100);
            c.DebugPlaceComplete(3, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(5, MainGameBuildingId.Greenhouse);
            c.AssignJobs(null);
            MainGameColonist atPlant = null, atGreenhouse = null;
            foreach (var p in c.Roster)
            {
                if (p.State != ColonistState.Operating) continue;
                if (p.JobTile == 3) atPlant = p;
                if (p.JobTile == 5) atGreenhouse = p;
            }
            Assert.IsNotNull(atPlant, "an Engineer runs the Atmosphere Processor");
            Assert.IsNotNull(atGreenhouse, "a Grower runs the Greenhouse");
            Assert.IsTrue(c.DotIsOutdoors(atPlant), "Atmosphere Processor week is EVA");
            Assert.IsFalse(c.DotIsOutdoors(atGreenhouse), "Greenhouse week is indoors");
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
            StringAssert.Contains("grows 10 meals a day", why);
            StringAssert.Contains("needs 84", why);
            StringAssert.Contains("Build another", why);
            Assert.IsTrue(HasAlert(c, "grows 10 meals a day"));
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
        public void MaterialsProducerTip_WhenMineralsFoundAndNoneBuilt_ShowsOnce()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            Assert.IsNull(MainGameGuidance.MaterialsProducerTip(c), "no Minerals found yet, so no Deep-Core card");
            c.MarkResourceKnown(MainGameResourceId.Minerals);
            string tip = c.TakeMaterialsProducerTip();
            StringAssert.Contains("Tip: Build a Deep-Core Mining Laser", tip);
            StringAssert.Contains("materials keep coming in", tip);
            Assert.IsNull(c.TakeMaterialsProducerTip(), "one-time tip must not repeat");
        }

        [Test]
        public void MaterialsProducerTip_NotWhenDeepCoreBuiltOrBuildingOrUnaffordable()
        {
            var building = MainGameColony.CreateLanding();
            building.StartMainGame();
            building.MarkResourceKnown(MainGameResourceId.Minerals);
            building.NotifyMineConstructionStarted(MainGameResourceId.Minerals);
            Assert.IsNull(building.TakeMaterialsProducerTip(), "Deep-Core already being built");

            var built = MainGameColony.CreateLanding();
            built.StartMainGame();
            built.MarkResourceKnown(MainGameResourceId.Minerals);
            built.RegisterMineSource(MainGameResourceId.Minerals, want => want);
            Assert.IsNull(built.TakeMaterialsProducerTip(), "Deep-Core already finished");

            var poor = MainGameColony.CreateLanding();
            poor.StartMainGame();
            poor.MarkResourceKnown(MainGameResourceId.Minerals);
            DrainMaterialsTo(poor, MainGameData.MineMineralCost - 1);
            Assert.IsNull(poor.TakeMaterialsProducerTip(), "cannot afford the Deep-Core yet");
        }

        [Test]
        public void Alerts_MaterialsForTwoBuildings_EngineersWarn()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            Assert.IsFalse(HasAlert(c, "A Commons would make our days off count."));
            Assert.AreEqual(0, c.ForecastAlerts().Count);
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
            StringAssert.Contains(MainGameData.BedsGoal.ToString(), hint);
            StringAssert.Contains("Second ice stays hidden", hint);
            StringAssert.Contains("Enter Ship", hint);

            string obj = c.ObjectiveText(out suggest, out wantDrone);
            Assert.AreEqual(MainGameBuildingId.Habitat, suggest);
            StringAssert.Contains("Habitat", obj);
            StringAssert.Contains(MainGameData.BedsGoal.ToString(), obj);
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
            StringAssert.Contains(MainGameData.BedsGoal + " beds", msg);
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
        public void SurveyCompleteHint_Step4SecondIceFound_NamesTheNewDepositNotTheFirst()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.DebugSetProgress(4, 12);
            SeedFirstAndSecondIce(c);
            c.RevealIceTilesForSurvey(new List<int> { 10 });
            Assert.IsTrue(c.SecondIceObjectiveFound);
            Assert.IsTrue(c.ShouldShowAquiferGhost(10));

            string msg = MainGameGuidance.SurveyCompleteHint(c, wantMoreSurvey: false);
            StringAssert.Contains("second ice found", msg);
            StringAssert.Contains("new ice", msg);
            StringAssert.DoesNotContain("second ice stays locked", msg);
        }

        // Brian t471u/t472u/t473u: one Ice Aquifer per deposit. Locks the deposit that was built on, never the other one.
        [Test]
        public void AquiferDeposit_BuiltOrBuildingLocksThatDepositOnly_OtherDepositStaysOpen()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.SetDistanceFn((a, b) => System.Math.Abs(a - b));
            while (c.Board.Tiles.Count < 30)
                c.Board.Tiles.Add(new MainGameTile { Index = c.Board.Tiles.Count });
            c.DebugSetProgress(4, 12);
            c.Unlocked.Add(MainGameBuildingId.Aquifer);
            SeedFirstAndSecondIce(c, first: 2, second: 20);
            c.RevealIceTilesForSurvey(new List<int> { 20 });
            Assert.IsTrue(c.Board.At(20).Revealed);

            Assert.AreEqual("", c.AquiferDepositTakenReason(3), "Nothing built yet: both deposits are open.");
            Assert.AreEqual("", c.AquiferDepositTakenReason(19));

            c.DebugPlaceComplete(4, MainGameBuildingId.Aquifer); // beside the first deposit
            Assert.IsTrue(c.IceDepositHasAquifer(2));
            Assert.IsFalse(c.IceDepositHasAquifer(20), "The aquifer beside the first deposit must not lock the second.");
            StringAssert.Contains("already has an Ice Aquifer", c.AquiferDepositTakenReason(3));
            Assert.IsFalse(c.CanPlaceAquiferPad(3), "A second aquifer on the same deposit is refused.");
            Assert.IsFalse(c.Preview(3, MainGameBuildingId.Aquifer, out string why));
            StringAssert.Contains("already has an Ice Aquifer", why, "reason was: " + why);
            Assert.AreEqual("", c.AquiferDepositTakenReason(19), "The other deposit stays open.");
            Assert.IsTrue(c.CanPlaceAquiferPad(19), "A hex beside the other revealed deposit stays buildable.");
            Assert.IsTrue(MainGameRevealGhosts.AquiferCoversBoardIce(c, 2));
            Assert.IsFalse(MainGameRevealGhosts.AquiferCoversBoardIce(c, 20));

            // A site still under construction locks its deposit the same way.
            c.Board.Sites.Add(new MainGameSite { Tile = 21, Id = MainGameBuildingId.Aquifer, WeeksDone = 0, WeeksTotal = 2 });
            Assert.IsTrue(c.IceDepositHasAquifer(20));
            StringAssert.Contains("already has an Ice Aquifer", c.AquiferDepositTakenReason(19));
        }


        [Test]
        public void AquiferCoversBoardIce_OnlyWhenAquiferIsWithinHarvestOfThatPad()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.SetDistanceFn((a, b) => System.Math.Abs(a - b));
            while (c.Board.Tiles.Count < 24)
                c.Board.Tiles.Add(new MainGameTile { Index = c.Board.Tiles.Count });
            SeedFirstAndSecondIce(c, first: 2, second: 10);
            c.DebugPlaceComplete(4, MainGameBuildingId.Aquifer); // reaches first ice (dist 2), not second (dist 6)
            Assert.IsTrue(MainGameRevealGhosts.AquiferCoversBoardIce(c, 2));
            Assert.IsFalse(MainGameRevealGhosts.AquiferCoversBoardIce(c, 10),
                "first aquifer must not suppress the second-ice ghost when it is out of harvest range");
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
            c.DebugSetColonistPoints(who, 2);
            Assert.IsFalse(c.TryUpgradeSkill(who, out string shortPts));
            StringAssert.Contains("needs 3 Upgrade Points", shortPts);
            c.DebugSetColonistPoints(who, 3);
            Assert.IsTrue(c.TryUpgradeSkill(who, out string note));
            Assert.AreEqual(MainGameData.ColonistSkillVeteran, who.Skill);
            Assert.AreEqual(0, who.UpgradePoints);
            Assert.AreEqual(7, who.Experience, "no discount below the old 8 XP line, so XP is kept");
            StringAssert.Contains("is now a Veteran", note);
            // Veteran -> Expert is 4 points, 3 with 14 XP on the job (that XP is used up).
            who.Experience = 14;
            c.DebugSetColonistPoints(who, 3);
            Assert.AreEqual(3, MainGameColony.SkillTrainPrice(who, out bool discount));
            Assert.IsTrue(discount);
            Assert.IsTrue(c.TryUpgradeSkill(who, out string expert));
            Assert.AreEqual(MainGameData.ColonistSkillExpert, who.Skill);
            Assert.AreEqual(0, who.Experience);
            StringAssert.Contains("is now an Expert", expert);
            c.DebugSetColonistPoints(who, 10);
            Assert.IsFalse(c.TryUpgradeSkill(who, out string cap));
            StringAssert.Contains("already an Expert", cap);
            Assert.AreEqual(10, who.UpgradePoints);
        }

        [Test]
        public void Upgrade_EachColonistCanTrainOnTheSameScreen()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetCrewUpgradePoints(3);
            for (int i = 0; i < 3; i++)
            {
                c.Roster[i].Skill = MainGameData.ColonistSkillTrained;
                c.Roster[i].Experience = 0;
                Assert.IsTrue(c.TryUpgradeSkill(c.Roster[i], out _));
                Assert.AreEqual(MainGameData.ColonistSkillVeteran, c.Roster[i].Skill);
                Assert.AreEqual(0, c.Roster[i].UpgradePoints);
            }
            Assert.AreEqual(3, c.Roster[3].UpgradePoints, "the others keep their own points");
        }

        [Test]
        public void Upgrade_PointsAwardedPerScreen_PrologueTwo_TerraformThree_Bank()
        {
            var c = MainGameColony.CreateLanding();
            Assert.AreEqual(0, c.UpgradePoints);
            c.EnqueueUpgradeJuncture("prologue:2");
            Assert.AreEqual(2, c.UpgradePoints, "colony building pool");
            foreach (var m in c.Roster) Assert.AreEqual(2, m.UpgradePoints, "every colonist earns the award");
            Assert.AreEqual(2, c.UpgradePointsAwardedFor("prologue:2"));
            c.AcknowledgeUpgradeJuncture();
            Assert.AreEqual(2, c.UpgradePoints, "unspent points carry over after Done");
            c.EnqueueUpgradeJuncture("prologue:2");
            Assert.AreEqual(2, c.UpgradePoints, "a screen already offered awards nothing again");
            Assert.AreEqual(2, c.Roster[0].UpgradePoints);
            c.EnqueueUpgradeJuncture("terraform:air");
            Assert.AreEqual(5, c.UpgradePoints);
            foreach (var m in c.Roster) Assert.AreEqual(5, m.UpgradePoints);
            Assert.AreEqual(3, c.UpgradePointsAwardedFor("terraform:air"));
        }

        // ---------------- Per-colonist Upgrade Points (item 19, Brian t695u) ----------------

        [Test]
        public void PerColonist_PointsAreOnlySpendableByThatColonist_AndNeverTouchThePool()
        {
            var c = MainGameColony.CreateLanding();
            var a = c.Roster[0];
            var b = c.Roster[1];
            a.Skill = MainGameData.ColonistSkillTrained; a.Experience = 0;
            b.Skill = MainGameData.ColonistSkillTrained; b.Experience = 0;
            c.DebugSetUpgradePoints(9); // colony building pool
            c.DebugSetCrewUpgradePoints(0);
            c.DebugSetColonistPoints(a, 3);
            Assert.IsFalse(c.TryUpgradeSkill(b, out string noPts), "b has none, even though a has 3 and the pool has 9");
            StringAssert.Contains("needs 3 Upgrade Points", noPts);
            Assert.IsTrue(c.TryUpgradeSkill(a, out _));
            Assert.AreEqual(0, a.UpgradePoints);
            Assert.AreEqual(9, c.UpgradePoints, "colonist spending leaves the building pool alone");
            c.DebugSetColonistPoints(b, 3);
            Assert.IsTrue(c.TryUpgradeSkill(b, out _), "two different colonists each spend their own");
            b.Endurance = 3;
            c.DebugSetColonistPoints(b, 1);
            Assert.IsTrue(c.TryRaiseAttribute(b, ColonistAttribute.Endurance, out _));
            Assert.AreEqual(0, b.UpgradePoints);
            Assert.AreEqual(9, c.UpgradePoints);
        }

        [Test]
        public void PerColonist_BuildingUpgradesUseOnlyTheColonyPool()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetCrewUpgradePoints(10);
            c.DebugSetUpgradePoints(0);
            Assert.IsFalse(c.TryUpgradeDeepCore(out _), "building upgrades are not paid from colonist points");
            Assert.AreEqual(10, c.Roster[0].UpgradePoints);
        }

        [Test]
        public void PerColonist_PointsSurviveSaveAndLoad_AndOldSavesMigrateToThePool()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetUpgradePoints(4);
            c.Roster[0].UpgradePoints = 5;
            c.Roster[1].UpgradePoints = 2;
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            var json = JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(snap));
            var loaded = MainGameColony.CreateLanding();
            loaded.ApplySnapshot(json, t => t.index);
            Assert.AreEqual(4, loaded.UpgradePoints, "building pool");
            Assert.AreEqual(5, loaded.Roster[0].UpgradePoints);
            Assert.AreEqual(2, loaded.Roster[1].UpgradePoints);
            // An older save has no per-colonist field (0 in JSON): its shared pool stays as the building pool and nobody loses points.
            foreach (var cs in json.roster) cs.upgradePoints = 0;
            var old = MainGameColony.CreateLanding();
            old.ApplySnapshot(json, t => t.index);
            Assert.AreEqual(4, old.UpgradePoints, "old shared pool becomes the colony building pool");
            Assert.AreEqual(0, old.Roster[0].UpgradePoints);
        }

        [Test]
        public void PerColonist_NewcomersStartAtZero_AndTheNextGenerationDoesNotInheritPoints()
        {
            var parent = new MainGameColonist { Id = 5, Name = "Ana Reyes", Traits = ColonistTrait.Engineer, UpgradePoints = 9 };
            var child = MainGameColony.NextGenerationOf(parent, 5, "Kai Reyes");
            Assert.AreEqual(0, child.UpgradePoints);
            var c = MainGameColony.CreateLanding();
            c.EnqueueUpgradeJuncture("prologue:2");
            Assert.AreEqual(2, c.Roster[0].UpgradePoints);
            var fresh = new MainGameColonist();
            Assert.AreEqual(0, fresh.UpgradePoints, "a colonist who arrives after a goal got no points for it");
        }

        [Test]
        public void PerColonist_PointsTravelWithTheColonistBetweenCamps_AndOutpostCrewEarnTooWhenAway()
        {
            var home = PlanetReadyColony();
            int eq = SectorIndex(MainGameSectorSpecialty.WarmEquator);
            Assert.IsTrue(home.TryFoundCamp(eq));
            // The crew who left keep what they held; everyone earns a new goal's award, here and away.
            home.DebugSetCrewUpgradePoints(1);
            int away = 0;
            foreach (var cs in home.PlanetSectors[eq].Crew) { cs.upgradePoints = 4; away++; }
            Assert.Greater(away, 0);
            home.EnqueueUpgradeJuncture("terraform:air");
            foreach (var m in home.Roster) Assert.AreEqual(4, m.UpgradePoints, "home crew: 1 + 3");
            foreach (var cs in home.PlanetSectors[eq].Crew) Assert.AreEqual(7, cs.upgradePoints, "outpost crew: 4 + 3");
            var o = Load(home.PrepareCampSwitch(eq, GameOf(home, 4242), out _, out string why));
            Assert.AreEqual(eq, o.ActiveCampIndex, why);
            foreach (var m in o.Roster) Assert.AreEqual(7, m.UpgradePoints, "points travel with the colonist");
            o.Roster[0].UpgradePoints = 1;
            var back = Load(o.PrepareCampSwitch(0, GameOf(o, o.PlanetSectors[eq].Seed != 0 ? o.PlanetSectors[eq].Seed : 77), out _, out _));
            Assert.AreEqual(0, back.ActiveCampIndex);
            foreach (var m in back.Roster) Assert.AreEqual(4, m.UpgradePoints);
            int ones = 0;
            foreach (var cs in back.PlanetSectors[eq].Crew) if (cs.upgradePoints == 1) ones++;
            Assert.AreEqual(1, ones, "what was spent at the outpost stays spent");
        }

        [Test]
        public void Attribute_RaiseCostsPoints_CapsAtFive()
        {
            var c = MainGameColony.CreateLanding();
            var who = c.Roster[0];
            who.Endurance = 3;
            c.DebugSetColonistPoints(who, 0);
            Assert.IsFalse(c.TryRaiseAttribute(who, ColonistAttribute.Endurance, out string none));
            StringAssert.Contains("needs 1 Upgrade Point", none);
            c.DebugSetColonistPoints(who, 3);
            Assert.IsTrue(c.TryRaiseAttribute(who, ColonistAttribute.Endurance, out string note));
            Assert.AreEqual(4, who.Endurance);
            StringAssert.Contains("Endurance is now 4", note);
            Assert.IsTrue(c.TryRaiseAttribute(who, ColonistAttribute.Endurance, out _));
            Assert.AreEqual(5, who.Endurance);
            Assert.AreEqual(0, who.UpgradePoints, "3 -> 4 costs 1, 4 -> 5 costs 2");
            c.DebugSetColonistPoints(who, 5);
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
            StringAssert.Contains("unlock after " + MainGameData.BedsGoal + " beds", early);
            c.DebugSetProgress(4, 8);
            c.DebugSetUpgradePoints(1);
            c.DebugSetCrewUpgradePoints(9); // colonist points cannot pay for buildings (item 19)
            Assert.IsFalse(c.TryUpgradeBuilding(hab, out string fewPts));
            StringAssert.Contains("Need 2 Upgrade Points", fewPts);
            c.DebugSetUpgradePoints(5);
            int mats = c.GetStock(MainGameResourceId.Minerals);
            Assert.IsTrue(c.TryUpgradeBuilding(hab, out string note));
            Assert.AreEqual(1, c.Board.At(hab).UpgradeTier);
            Assert.AreEqual(14, c.BedsFor(c.Board.At(hab)));
            Assert.AreEqual(mats - MainGameData.BuildingUpgradeMaterialsTier1, c.GetStock(MainGameResourceId.Minerals));
            Assert.AreEqual(3, c.UpgradePoints);
            Assert.AreEqual(9, who.UpgradePoints, "a building upgrade spends the colony pool, not the colonists' points");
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
            var log = new System.Collections.Generic.List<string>();
            // Ship's 12 bunks alone are short of the 20-bed goal (Brian t136u).
            Assert.Less(c.BaseBeds(), MainGameData.BedsGoal);
            c.StoryCheck(log);
            Assert.AreEqual(3, c.MainGameStep);
            c.DebugPlaceComplete(tile, MainGameBuildingId.Habitat);
            c.Board.At(tile).UpgradeTier = 2;
            Assert.AreEqual(18 + MainGameData.ShipStartBunks, c.TotalBeds());
            Assert.AreEqual(10 + MainGameData.ShipStartBunks, c.BaseBeds());
            Assert.AreEqual(8, c.TotalBeds() - c.BaseBeds(), "the upgrade bonus is in TotalBeds but not in BaseBeds");
            // The gate reads BaseBeds: 12 + one Habitat = 22 clears 20.
            Assert.GreaterOrEqual(c.BaseBeds(), MainGameData.BedsGoal);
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
            StringAssert.Contains("1.7 air a day (ice use stays 0.6 a day) → 2.3 air a day (ice use stays 0.6 a day)", note);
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
            StringAssert.Contains("1.1 → 1.7 Materials", note);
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

        // ---- PK item 18 phases 2–7: the real-life terraform chapter (Brian t680s2531) ----

        [Test]
        public void Terraform_ProcessorAndWindmillNoLongerMovePlanet_IceUseStays4()
        {
            var c = TerraformColony();
            float air0 = c.PlanetAtmosphere, t0 = c.PlanetTemperature;
            int ice0 = c.IceStock;
            c.EndWeek();
            Assert.Greater(c.AirProducedThisWeek, 0);
            Assert.AreEqual(air0, c.PlanetAtmosphere, 1e-4f, "item 18: the Processor no longer thickens planet air");
            Assert.AreEqual(t0, c.PlanetTemperature, 0.2f, "item 18: Processor and Windmill heat no longer warm the planet");
            Assert.AreEqual(4, MainGameData.Get(MainGameBuildingId.Oxygen).IceConsumedPerWeek);
            Assert.AreEqual(ice0 - 4, c.IceStock);
            Assert.AreEqual(4, c.IceConsumedFor(c.Board.At(1)));
        }

        [Test]
        public void Terraform_StartsAtRealMars_Year2184()
        {
            var c = TerraformColony();
            Assert.AreEqual(0.006f, c.PlanetAtmosphere, 1e-4f);
            Assert.AreEqual(-60f, c.PlanetTemperature, 1e-4f);
            Assert.AreEqual(0.16f, c.PlanetOxygen, 1e-4f);
            Assert.AreEqual(MainGameWorksData.LandingYear, c.Year);
            StringAssert.Contains("−50°C", c.TerraformObjectiveText());
            StringAssert.Contains("Year 2184", c.TerraformMetersLine());
        }

        [Test]
        public void Water_StandsOnlyAtZeroAndPastArmstrong_HarvestUnchanged()
        {
            var c = TerraformColony();
            c.Board.At(3).Feature = MainGameFeature.Ice;
            c.Board.At(3).DepositLeft = 40;
            c.Board.At(3).Revealed = true;
            c.DebugPlaceComplete(3, MainGameBuildingId.Aquifer);
            Assert.AreEqual(8, MainGameData.Get(MainGameBuildingId.Aquifer).IceHarvestPerWeek);
            c.DebugSetClimate(0.05f, 20f, 0f); // warm but below the Armstrong limit: water flashes off
            c.EndWeek();
            Assert.AreEqual(8, c.IceHarvestedThisWeek);
            Assert.AreEqual(0f, c.PlanetWater, 1e-4f);
            c.DebugSetClimate(0.2f, -10f, 0f); // thick enough but frozen
            c.EndWeek();
            Assert.AreEqual(0f, c.PlanetWater, 1e-4f);
            c.DebugSetClimate(0.2f, 10f, 0f); // ends the shift a little above 0°C
            c.EndWeek();
            Assert.Greater(c.PlanetWater, 0f);
            Assert.AreEqual(8, c.IceHarvestedThisWeek);
        }

        static MainGameColony WorksColony(int materials = 500)
        {
            var c = PlanetReadyColony();
            c.AddStock(MainGameResourceId.Minerals, materials);
            c.DebugWaiveBigStructureGate(); // planet physics only; the PK t606u gate is covered by MainGameDependenceContractTests
            return c;
        }

        static void Finish(MainGameColony c, int shifts, System.Action hold = null)
        {
            for (int i = 0; i < shifts; i++)
            {
                hold?.Invoke();
                c.EndWeek();
                while (c.HasPendingUpgradeJuncture) c.AcknowledgeUpgradeJuncture();
            }
        }

        [Test]
        public void Project_GreenhouseFactoryAndNanorods_RaiseWarmingTarget_TemperatureFollows()
        {
            var c = WorksColony();
            float target0 = c.TemperatureTarget;
            int mats = c.GetStock(MainGameResourceId.Minerals);
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.GreenhouseFactory));
            Assert.AreEqual(mats - 30, c.GetStock(MainGameResourceId.Minerals));
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.NanorodLoft));
            Assert.IsFalse(c.TryStartProject(MainGamePlanetProject.NanorodLoft), "one loft");
            Finish(c, 4);
            Assert.AreEqual(1, c.Built(MainGamePlanetProject.GreenhouseFactory));
            Assert.AreEqual(1, c.Built(MainGamePlanetProject.NanorodLoft));
            Assert.AreEqual(target0 + 36f, c.TemperatureTarget, 0.05f);
            Assert.Greater(c.PlanetTemperature, -60f);
            Assert.Less(c.PlanetTemperature, c.TemperatureTarget, "temperature climbs toward the target, not past it");
        }

        [Test]
        public void Polar_ReleaseNeedsPolarCamp_AndStopsAtTheCo2Ceiling()
        {
            var c = WorksColony();
            StringAssert.Contains("polar", c.WhyCannotStartProject(MainGamePlanetProject.PolarRelease));
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.NanorodLoft)); // the caps only sublime once warmed past −55°C
            Assert.IsTrue(c.TryFoundCamp(SectorIndex(MainGameSectorSpecialty.PolarIce, "North Polar Cap")));
            c.EndWeek(); // PK 26: the hopper crew lands after a shift
            while (c.HasPendingUpgradeJuncture) c.AcknowledgeUpgradeJuncture();
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.PolarRelease));
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.PolarRelease));
            StringAssert.Contains("2 release stations", c.WhyCannotStartProject(MainGamePlanetProject.PolarRelease));
            for (int i = 0; i < 60; i++)
            {
                foreach (var s in c.PlanetSectors) if (!s.IsHome && s.Founded) s.Rations = 200;
                c.EndWeek();
                while (c.HasPendingUpgradeJuncture) c.AcknowledgeUpgradeJuncture();
            }
            Assert.AreEqual(0f, c.PolarCo2Left, 1e-5f);
            Assert.LessOrEqual(c.PlanetAtmosphere, MainGameWorksData.StartAtmosphere + MainGameWorksData.PolarCo2Reservoir + 1e-4f, "the caps alone cannot thicken the air past their ceiling");
            Assert.Greater(c.PlanetAtmosphere, 0.0105f, "about doubled (a little is lost to space)");
            StringAssert.Contains("used up", c.WhyCannotStartProject(MainGamePlanetProject.PolarRelease));
        }

        [Test]
        public void Comet_NeedsPolarGoal_AddsPressureAndFrozenWater()
        {
            var c = WorksColony();
            StringAssert.Contains("polar CO2 first", c.WhyCannotStartProject(MainGamePlanetProject.CometImport));
            System.Action hold = () => c.DebugSetClimate(0.0125f, -48f, 0f);
            FinishGoals(c, 2, hold); // first warming, then the polar goal (paced: 4 shifts apart)
            Assert.AreEqual(2, c.TerraformMilestone);
            float p0 = c.PlanetAtmosphere;
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.CometImport));
            StringAssert.Contains("on its way", c.WhyCannotStartProject(MainGamePlanetProject.CometImport));
            Finish(c, 3);
            Assert.AreEqual(1, c.Built(MainGamePlanetProject.CometImport));
            Assert.Greater(c.PlanetAtmosphere, p0 + MainGameWorksData.CometAtmosphere * 0.85f);
        }

        [Test]
        public void Loss_MagneticShieldCutsLossTenfold()
        {
            var a = WorksColony();
            var b = WorksColony();
            a.DebugSetClimate(0.5f, -40f, 0f);
            b.DebugSetClimate(0.5f, -40f, 0f);
            float open = a.AtmosphericLossPerShift;
            Assert.AreEqual(0.5f * MainGameWorksData.LossPerShift, open, 1e-6f);
            FinishGoals(b, 2, () => b.DebugSetClimate(0.0125f, -48f, 0f));
            Assert.IsTrue(b.TryStartProject(MainGamePlanetProject.MagneticShield), b.WhyCannotStartProject(MainGamePlanetProject.MagneticShield));
            Finish(b, 6);
            Assert.IsTrue(b.MagneticShieldOnline);
            b.DebugSetClimate(0.5f, -40f, 0f);
            Assert.AreEqual(open * MainGameWorksData.ShieldLossFactor, b.AtmosphericLossPerShift, 1e-6f);
        }

        [Test]
        public void Biology_MicrobesThenLichenThenPlants_RaiseOxygen()
        {
            var c = WorksColony();
            StringAssert.Contains("1% standing water", c.WhyCannotStartProject(MainGamePlanetProject.SeedMicrobes));
            StringAssert.Contains("microbes first", c.WhyCannotStartProject(MainGamePlanetProject.SeedLichen));
            c.DebugSetClimate(0.2f, 6f, 6f);
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.SeedMicrobes));
            StringAssert.Contains("microbes first", c.WhyCannotStartProject(MainGamePlanetProject.SeedLichen));
            Finish(c, 2);
            Assert.IsTrue(c.MicrobesSeeded);
            Assert.Greater(c.PlanetOxygen, 0.16f);
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.SeedLichen));
            Finish(c, 2);
            StringAssert.DoesNotContain("lichen first", c.WhyCannotStartProject(MainGamePlanetProject.SeedPlants));
            c.DebugSetClimate(0.2f, 6f, 6f);
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.SeedPlants));
            Finish(c, 3);
            Assert.IsTrue(c.PlantsSeeded);
            Assert.IsTrue(c.HasOutdoorPlants);
            float cover = c.PlantCover, o2 = c.PlanetOxygen;
            Finish(c, 1);
            Assert.Greater(c.PlantCover, cover);
            Assert.Greater(c.PlanetOxygen, o2);
        }

        [Test]
        public void Goals_PacedFourShiftsApart_QueueUpgradeAndSkip12Years_SkipNeverCompletesAGoal()
        {
            var c = WorksColony();
            System.Action hold = () => c.DebugSetClimate(0.07f, -48f, 0f); // meets warming, polar and Armstrong at once
            hold();
            c.EndWeek();
            Assert.AreEqual(1, c.TerraformMilestone, "one goal per week");
            Assert.AreEqual("terraform:warming", c.PeekPendingUpgradeJuncture());
            Assert.AreEqual(MainGameWorksData.LandingYear + 12, c.Year);
            StringAssert.Contains("Year 2196", c.JunctureHeading("terraform:warming"));
            StringAssert.Contains("First warming", MainGameColony.JunctureTitle("terraform:warming"));
            c.AcknowledgeUpgradeJuncture();
            for (int i = 1; i < MainGameWorksData.MinShiftsPerGoal; i++)
            {
                hold();
                c.EndWeek();
                Assert.AreEqual(1, c.TerraformMilestone, "pacing: the next goal waits " + MainGameWorksData.MinShiftsPerGoal + " weeks");
                StringAssert.Contains("counts in", c.LastTerraformNote);
            }
            hold();
            c.EndWeek();
            Assert.AreEqual(2, c.TerraformMilestone);
            Assert.AreEqual(MainGameWorksData.LandingYear + 24, c.Year);
            c.AcknowledgeUpgradeJuncture();
            FinishGoals(c, 3, hold);
            Assert.AreEqual(3, c.TerraformMilestone);
            Assert.AreEqual(3, c.SkipsTaken);
        }

        [Test]
        public void Goals_TimeSkipFinishesRunningProjects()
        {
            var c = WorksColony();
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.NanorodLoft));
            c.DebugSetClimate(0.006f, -45f, 0f);
            c.EndWeek(); // warming goal → 12 years → the loft is finished
            Assert.AreEqual(1, c.Built(MainGamePlanetProject.NanorodLoft));
            Assert.AreEqual(0, c.WorksJobs.Count);
        }

        [Test]
        public void Goals_PlantsGoalNeedsSeededPlantsAnd5C()
        {
            var c = WorksColony();
            System.Action hold = () => c.DebugSetClimate(0.3f, 15f, 6f); // held each shift; this test is about the goal rule
            FinishGoals(c, 4, hold);
            Assert.AreEqual(4, c.TerraformMilestone, "warming, polar, Armstrong, thaw");
            Finish(c, 2, hold);
            Assert.AreEqual(4, c.TerraformMilestone, "no plants yet");
            hold();
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.SeedMicrobes), c.WhyCannotStartProject(MainGamePlanetProject.SeedMicrobes));
            Finish(c, 2, hold);
            hold();
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.SeedLichen));
            Finish(c, 2, hold);
            hold();
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.SeedPlants), c.WhyCannotStartProject(MainGamePlanetProject.SeedPlants));
            FinishGoals(c, 5, hold, 12);
            Assert.GreaterOrEqual(c.TerraformMilestone, 5);
        }

        [Test]
        public void Goals_ListShowsYearProgressAndWinLine()
        {
            var c = TerraformColony();
            string text = c.StatsText();
            StringAssert.Contains("TERRAFORMING · Year 2184", text);
            StringAssert.Contains("First warming", text);
            StringAssert.Contains("Polar CO2 released", text);
            StringAssert.Contains("WIN: A living planet", text);
            StringAssert.Contains("breathable 16% O2", text);
        }

        [Test]
        public void Win_NeedsBreathableOxygen()
        {
            var c = WorksColony();
            int living = MainGameWorksData.GoalIndex("living");
            c.DebugSetClimate(1.05f, 16f, 45f);
            c.DebugSetPlanetLife(75f, 16f);
            Assert.IsFalse(c.GoalMet(living), "a living planet needs 48 people (gaps pass)");
            c.DebugAddSettlers(MainGameWorksData.WinPopulation - c.PopulationTotal);
            Assert.AreEqual(MainGameWorksData.WinPopulation, c.PopulationTotal);
            c.DebugSetPlanetLife(75f, 15f);
            Assert.IsFalse(c.GoalMet(living), "1 atm, 15°C, seas and plants are not enough without breathable oxygen");
            c.DebugSetPlanetLife(75f, 16f);
            Assert.IsTrue(c.GoalMet(living));
            c.DebugSetClimate(0.9f, 16f, 45f);
            Assert.IsFalse(c.GoalMet(living), "16% of thin air is not breathable");
        }

        [Test]
        public void Flood_HellasFloodsAt30PercentWithoutLevee_LeveeHolds()
        {
            int hellas = SectorIndex(MainGameSectorSpecialty.LowlandBasin);
            var c = WorksColony();
            Assert.IsTrue(c.TryFoundCamp(hellas));
            c.PlanetSectors[hellas].Rations = 100;
            c.DebugSetClimate(0.3f, 5f, 20.5f);
            Finish(c, 1);
            Assert.IsTrue(c.FloodWarned);
            Assert.IsFalse(c.Flooded);
            c.DebugSetClimate(0.3f, 5f, 30.5f);
            c.PlanetSectors[hellas].Rations = 100;
            Finish(c, 1);
            Assert.IsTrue(c.Flooded);
            Assert.Greater(c.PlanetSectors[hellas].FloodShifts, 0);
            Assert.Less(c.PlanetSectors[hellas].Rations, 100 - 21);

            var d = WorksColony();
            Assert.IsTrue(d.TryFoundCamp(hellas));
            Assert.IsTrue(d.TryStartProject(MainGamePlanetProject.LowlandLevee));
            Finish(d, 2);
            d.DebugSetClimate(0.3f, 5f, 30.5f);
            d.PlanetSectors[hellas].Rations = 100;
            Finish(d, 1);
            Assert.IsTrue(d.Flooded);
            Assert.AreEqual(0, d.PlanetSectors[hellas].FloodShifts, "the levee held");
        }

        [Test]
        public void Flood_MoveToHigherGround_StaysDry_BlocksLevee_FarmsAtFiveDegrees()
        {
            int hellas = SectorIndex(MainGameSectorSpecialty.LowlandBasin);
            var c = WorksColony();
            Assert.AreEqual("Found the Hellas Lowland camp first.", c.WhyCannotStartProject(MainGamePlanetProject.HigherGround));
            Assert.IsTrue(c.TryFoundCamp(hellas));
            int mats = c.GetStock(MainGameResourceId.Minerals);
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.HigherGround));
            Assert.AreEqual(mats - MainGameWorksData.Def(MainGamePlanetProject.HigherGround).Cost, c.GetStock(MainGameResourceId.Minerals));
            StringAssert.StartsWith("Not needed", c.WhyCannotStartProject(MainGamePlanetProject.LowlandLevee));
            c.DebugSetClimate(0.3f, 0f, 10f);
            Finish(c, 1);
            StringAssert.Contains("moving to higher ground", c.LastCampReport);
            Finish(c, MainGameWorksData.Def(MainGamePlanetProject.HigherGround).Shifts - 1);
            Assert.AreEqual(1, c.Built(MainGamePlanetProject.HigherGround));
            Assert.IsFalse(c.HellasFarmland, "farmland waits for 5°C");
            c.DebugSetClimate(0.3f, 5f, 30.5f);
            c.PlanetSectors[hellas].Rations = 100;
            Finish(c, 1);
            Assert.IsTrue(c.Flooded);
            Assert.AreEqual(0, c.PlanetSectors[hellas].FloodShifts, "the camp on higher ground stayed dry");
            c.DebugSetClimate(0.3f, 6f, 30.5f);
            Assert.IsTrue(c.HellasFarmland);
            StringAssert.Contains("rations (farmland)", c.TradeGoodsText(hellas));

            var d = WorksColony();
            Assert.IsTrue(d.TryFoundCamp(hellas));
            Assert.IsTrue(d.TryStartProject(MainGamePlanetProject.LowlandLevee));
            Assert.AreEqual("Not needed: you chose the levee.", d.WhyCannotStartProject(MainGamePlanetProject.HigherGround));

            var e = WorksColony();
            Assert.IsTrue(e.TryFoundCamp(hellas));
            e.DebugSetClimate(0.3f, 5f, 30.5f);
            Finish(e, 1);
            Assert.IsTrue(e.Flooded);
            Assert.AreEqual("Too late: the sea already reached Hellas.", e.WhyCannotStartProject(MainGamePlanetProject.HigherGround));
        }

        [Test]
        public void Trade_HighlandsShipsMaterialsHome_RouteCanBeChanged()
        {
            int high = SectorIndex(MainGameSectorSpecialty.MineralHighlands);
            int eq = SectorIndex(MainGameSectorSpecialty.WarmEquator);
            var c = WorksColony(0);
            Assert.IsTrue(c.TryFoundCamp(high));
            Assert.AreEqual(0, c.PlanetSectors[high].RouteTarget, "highlands ship home by default");
            int mats = c.GetStock(MainGameResourceId.Minerals);
            c.EndWeek();
            Assert.AreEqual(mats + MainGameWorksData.HighlandsMaterials, c.GetStock(MainGameResourceId.Minerals));
            StringAssert.Contains("Tharsis Highlands shipped", c.LastCampReport);

            Assert.IsTrue(c.TryFoundCamp(eq));
            Assert.AreEqual(-1, c.PlanetSectors[eq].RouteTarget, "the equator keeps its food by default");
            Assert.IsTrue(c.CycleTradeRoute(high)); // home → equator
            Assert.AreEqual(eq, c.PlanetSectors[high].RouteTarget);
            mats = c.GetStock(MainGameResourceId.Minerals);
            c.EndWeek();
            Assert.AreEqual(mats, c.GetStock(MainGameResourceId.Minerals));
            Assert.AreEqual(MainGameWorksData.HighlandsMaterials, c.PlanetSectors[eq].InboxMaterials);
            Assert.IsTrue(c.CycleTradeRoute(high)); // equator → keep
            Assert.AreEqual(-1, c.PlanetSectors[high].RouteTarget);
            Assert.IsTrue(c.CycleTradeRoute(high)); // keep → home
            Assert.AreEqual(0, c.PlanetSectors[high].RouteTarget);
        }

        [Test]
        public void Trade_GoodsWaitingAtACampArriveOnTheVisit()
        {
            int high = SectorIndex(MainGameSectorSpecialty.MineralHighlands);
            int eq = SectorIndex(MainGameSectorSpecialty.WarmEquator);
            var c = WorksColony(0);
            Assert.IsTrue(c.TryFoundCamp(high));
            Assert.IsTrue(c.TryFoundCamp(eq));
            c.CycleTradeRoute(high);
            Assert.AreEqual(eq, c.PlanetSectors[high].RouteTarget);
            c.EndWeek();
            c.EndWeek();
            Assert.AreEqual(2 * MainGameWorksData.HighlandsMaterials, c.PlanetSectors[eq].InboxMaterials);
            var o = Load(c.PrepareCampSwitch(eq, GameOf(c, 4242), out _, out string why));
            Assert.AreEqual(MainGamePlanetData.CampMaterialsCost + 2 * MainGameWorksData.HighlandsMaterials, o.GetStock(MainGameResourceId.Minerals), why);
            Assert.AreEqual(0, o.PlanetSectors[eq].InboxMaterials);
        }

        [Test]
        public void SaveLoad_WorksStateRoundTrips()
        {
            var c = WorksColony();
            Assert.IsTrue(c.TryFoundCamp(SectorIndex(MainGameSectorSpecialty.MineralHighlands)));
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.GreenhouseFactory));
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.NanorodLoft));
            c.DebugSetClimate(0.006f, -45f, 0f);
            c.EndWeek(); // warming → skip finishes both
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.GreenhouseFactory));
            c.DebugSetPlanetLife(12f, 3.5f);
            c.CycleTradeRoute(SectorIndex(MainGameSectorSpecialty.MineralHighlands));
            var d = Load(GameOf(c, 7));
            Assert.AreEqual(c.Year, d.Year);
            Assert.AreEqual(c.TerraformMilestone, d.TerraformMilestone);
            Assert.AreEqual(1, d.Built(MainGamePlanetProject.GreenhouseFactory));
            Assert.AreEqual(1, d.Built(MainGamePlanetProject.NanorodLoft));
            Assert.AreEqual(1, d.Queued(MainGamePlanetProject.GreenhouseFactory));
            Assert.AreEqual(c.WorksJobs[0].ShiftsLeft, d.WorksJobs[0].ShiftsLeft);
            Assert.AreEqual(12f, d.PlantCover, 1e-4f);
            Assert.AreEqual(3.5f, d.PlanetOxygen, 1e-4f);
            Assert.AreEqual(c.PolarCo2Left, d.PolarCo2Left, 1e-6f);
            Assert.AreEqual(-1, d.PlanetSectors[SectorIndex(MainGameSectorSpecialty.MineralHighlands)].RouteTarget);
            StringAssert.Contains("Year 2196", d.JunctureHeading("terraform:warming"));
            Assert.AreEqual(c.LivingPlanetWon, d.LivingPlanetWon);
        }

        [Test]
        public void SaveLoad_OlderTerraformSave_RestartsTheNewLadder()
        {
            var c = WorksColony();
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            snap.worksSaved = false;
            snap.terraformMilestone = 4; // item 11 "all four done"
            var d = MainGameColony.CreateLanding();
            d.ApplySnapshot(snap, t => t.index);
            Assert.AreEqual(0, d.TerraformMilestone);
            Assert.AreEqual(MainGameWorksData.LandingYear, d.Year);
        }

        static void StartWanted(MainGameColony c)
        {
            bool Want(MainGamePlanetProject p)
            {
                int have = c.Built(p) + c.Queued(p);
                return p switch
                {
                    MainGamePlanetProject.GreenhouseFactory => have < (c.Built(MainGamePlanetProject.NanorodLoft) > 0 ? 3 : 1),
                    MainGamePlanetProject.PolarRelease => have < 2,
                    MainGamePlanetProject.NanorodLoft => have < 1,
                    MainGamePlanetProject.SeedMicrobes or MainGamePlanetProject.SeedLichen or MainGamePlanetProject.SeedPlants => have < 1,
                    MainGamePlanetProject.CometImport => c.PlanetAtmosphere < 1.08f,
                    MainGamePlanetProject.MagneticShield => have < 1,
                    MainGamePlanetProject.OrbitalMirror => have < 2 && c.Built(MainGamePlanetProject.MagneticShield) > 0,
                    _ => false
                };
            }
            var order = new[]
            {
                MainGamePlanetProject.GreenhouseFactory, MainGamePlanetProject.PolarRelease, MainGamePlanetProject.NanorodLoft,
                MainGamePlanetProject.SeedMicrobes, MainGamePlanetProject.SeedLichen, MainGamePlanetProject.SeedPlants,
                MainGamePlanetProject.CometImport, MainGamePlanetProject.MagneticShield, MainGamePlanetProject.OrbitalMirror
            };
            foreach (var p in order)
            {
                if (!Want(p)) continue;
                string why = c.WhyCannotStartProject(p);
                if (why.Length == 0) { c.TryStartProject(p); continue; }
                if (why.Contains("Materials")) return; // save up for it
            }
        }

        /// <summary>
        /// Reachability (Brian t680s2531): a whole chapter reaches the living-planet win with the approved 12-year skips.
        /// Income is the Tharsis Highlands trade route (6 Materials a shift) plus 4 a shift standing in for the home camp's
        /// mine. Food, air and crew mood are topped up each shift so this test measures only the planet systems; Habitat
        /// Domes are added as the colony ships need beds. The unassisted run (no top-ups) is Unassisted_FullChapter below.
        /// </summary>
        [Test]
        public void FullChapter_ReachesLivingPlanet_WithTwelveYearSkips()
        {
            var c = PlanetReadyColony();
            c.DebugWaiveDependenceTerm(); // planet systems only; PK t603u's deadline is covered by MainGameDependenceContractTests
            c.DebugWaiveBigStructureGate(); // PK t606u gate is covered by MainGameDependenceContractTests
            Assert.IsTrue(c.TryFoundCamp(SectorIndex(MainGameSectorSpecialty.MineralHighlands)));
            Assert.IsTrue(c.TryFoundCamp(SectorIndex(MainGameSectorSpecialty.PolarIce, "North Polar Cap")));
            c.TrySpendStock(MainGameResourceId.Minerals, c.GetStock(MainGameResourceId.Minerals));
            c.AddStock(MainGameResourceId.Minerals, 60);
            int shifts = 0;
            var log = new System.Text.StringBuilder();
            while (!c.LivingPlanetWon && shifts < 260)
            {
                if (c.FreeBeds < MainGamePopulationData.ShipSettlers && c.PopulationTotal < MainGameWorksData.WinPopulation + 3) AddHabitats(c, 1); // beds for the colony ships (population goals)
                c.DebugSetRations(System.Math.Max(500, c.Roster.Count * 7 * 6)); // enough runway for the colony ships
                c.DebugSetIce(60);
                c.DebugSetWater(300);
                c.DebugSetOxygen(300);
                c.DebugSetCrew(80, 80);
                foreach (var s in c.PlanetSectors) if (!s.IsHome && s.Founded) s.Rations = 200;
                c.AddStock(MainGameResourceId.Minerals, 4);
                StartWanted(c);
                int g = c.TerraformMilestone;
                c.EndWeek();
                shifts++;
                if (c.TerraformMilestone > g)
                    log.AppendLine($"week {shifts}: {MainGameWorksData.Goals[g].Title} — {c.TerraformMetersLine()}");
                while (c.HasPendingUpgradeJuncture) c.AcknowledgeUpgradeJuncture();
                Assert.IsFalse(c.ContractCancelled, c.ContractMessage);
            }
            UnityEngine.Debug.Log("[FullChapter] " + shifts + " weeks\n" + log);
            Assert.IsTrue(c.LivingPlanetWon, $"no win after {shifts} weeks at goal {c.TerraformMilestone}: {c.TerraformMetersLine()}\n{log}");
            Assert.AreEqual(MainGameWorksData.Goals.Length, c.TerraformMilestone);
            Assert.AreEqual(MainGameWorksData.LandingYear + 12 * MainGameWorksData.Goals.Length, c.Year);
            Assert.IsTrue(c.Breathable);
            Assert.That(shifts, Is.InRange(60, 220), log.ToString());
            Assert.GreaterOrEqual(c.PopulationTotal, MainGameWorksData.WinPopulation);
            StringAssert.Contains("living planet", c.LivingPlanetSummary());
        }

        // ---- PK item 18 phase 1: planet map and outpost camps (Brian t678s2514) ----

        static MainGameColony PlanetReadyColony()
        {
            var c = NoVehicleColony();
            // PK 26 travel: these planet tests are about camps, not the trip, so the colony has both vehicles,
            // fuel, and roads (rover trips arrive at once; a hopper trip still takes a shift).
            c.DebugGiveVehicles(true, true);
            c.Research.Grant(MainGameResearchId.SinteredRoads);
            c.AddStock(MainGameResourceId.Methane, 200);
            c.AddStock(MainGameResourceId.Oxidizer, 400);
            return c;
        }

        static MainGameColony NoVehicleColony()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetProgress(MainGameData.MainGameSteps, 3);
            c.DebugBeginTerraformChapter();
            c.AddStock(MainGameResourceId.Minerals, 50);
            return c;
        }

        // PK 26 steps (c)-(d): rovers, the hopper and fuel-based travel.
        [Test]
        public void Mobility_FoundingNeedsResearchedRoverAndFuel_BurnsItAndTakesAShift()
        {
            var c = NoVehicleColony();
            int high = SectorIndex(MainGameSectorSpecialty.MineralHighlands);
            StringAssert.Contains("research Pressurized Rover", c.WhyCannotFoundCamp(high));
            Assert.IsFalse(c.TryFoundCamp(high));
            StringAssert.Contains("Sabatier Fuel", c.Research.WhyCannotBegin(MainGameResearchId.PressurizedRover));
            c.Research.Grant(MainGameResearchId.PressurizedRover);
            StringAssert.Contains("build one", c.WhyCannotFoundCamp(high));
            Assert.AreEqual(MainGameVehicle.PressurizedRover, c.NextVehicleToBuild());
            StringAssert.Contains("iron", c.WhyCannotBuildVehicle(MainGameVehicle.PressurizedRover));
            c.AddStock(MainGameResourceId.Iron, MainGameMobilityData.RoverIronCost);
            int mats = c.GetStock(MainGameResourceId.Minerals);
            Assert.IsTrue(c.TryBuildVehicle(MainGameVehicle.PressurizedRover));
            Assert.IsTrue(c.HasRover);
            Assert.AreEqual(0, c.GetStock(MainGameResourceId.Iron));
            Assert.AreEqual(mats - MainGameMobilityData.RoverMaterialsCost, c.GetStock(MainGameResourceId.Minerals));
            c.AddStock(MainGameResourceId.Minerals, 30);
            StringAssert.Contains("methane", c.WhyCannotFoundCamp(high), "no fuel, no trip");
            c.AddStock(MainGameResourceId.Methane, MainGameMobilityData.RoverTripMethane);
            c.AddStock(MainGameResourceId.Oxidizer, MainGameMobilityData.RoverTripOxygen);
            int people = c.PopulationTotal;
            float air = c.PlanetAtmosphere;
            Assert.AreEqual("", c.WhyCannotFoundCamp(high));
            Assert.IsTrue(c.TryFoundCamp(high));
            Assert.AreEqual(0, c.GetStock(MainGameResourceId.Methane));
            Assert.AreEqual(0, c.GetStock(MainGameResourceId.Oxidizer));
            Assert.AreEqual(MainGameMobilityData.RoverTripOxygen, c.FuelOxygenBurned);
            var s = c.PlanetSectors[high];
            Assert.IsFalse(s.Founded, "the crew is on the way");
            Assert.AreEqual(MainGameMobilityData.RoverTravelShifts, s.TravelShiftsLeft);
            Assert.AreEqual(people, c.PopulationTotal, "crews on the way still count");
            StringAssert.Contains("on the way", c.WhyCannotFoundCamp(high));
            c.EndWeek();
            Assert.IsTrue(s.Founded);
            Assert.AreEqual(0, s.TravelShiftsLeft);
            Assert.AreEqual(air, c.PlanetAtmosphere, 0.05f, "burned fuel oxygen is not added to the air");
        }

        [Test]
        public void CargoRoverMesh_IsProceduralFlatbedScale()
        {
            var mesh = GameDevTV.RTS.Units.CargoRoverVehicleMesh.SharedMesh;
            Assert.IsNotNull(mesh);
            Assert.Greater(mesh.vertexCount, 400);
            Assert.AreEqual(9, mesh.subMeshCount);
            Assert.Greater(mesh.bounds.size.x, 2.1f);
            Assert.Less(mesh.bounds.size.x, 2.8f);
            Assert.Greater(mesh.bounds.size.z, 4.5f);
            Assert.Less(mesh.bounds.size.z, 5.6f);
            var mats = GameDevTV.RTS.Units.CargoRoverVehicleMesh.SharedMaterials;
            Assert.IsNotNull(mats);
            Assert.AreEqual(9, mats.Length);
        }

        [Test]
        public void Mobility_PolarCapsNeedTheHopper_TwoShiftsAndMoreFuel()
        {
            var c = NoVehicleColony();
            int north = SectorIndex(MainGameSectorSpecialty.PolarIce, "North Polar Cap");
            Assert.AreEqual(MainGameVehicle.Hopper, MainGameColony.VehicleFor(north));
            Assert.AreEqual(MainGameVehicle.PressurizedRover, MainGameColony.VehicleFor(SectorIndex(MainGameSectorSpecialty.LowlandBasin)));
            c.DebugGiveVehicles(true, false);
            c.AddStock(MainGameResourceId.Methane, 100);
            c.AddStock(MainGameResourceId.Oxidizer, 200);
            StringAssert.Contains("hopper", c.WhyCannotFoundCamp(north));
            StringAssert.Contains("Pressurized Rover", c.Research.WhyCannotBegin(MainGameResearchId.Hopper));
            c.DebugGiveVehicles(true, true);
            Assert.IsTrue(c.TryFoundCamp(north));
            Assert.AreEqual(100 - MainGameMobilityData.HopperTripMethane, c.GetStock(MainGameResourceId.Methane));
            Assert.AreEqual(200 - MainGameMobilityData.HopperTripOxygen, c.GetStock(MainGameResourceId.Oxidizer));
            Assert.AreEqual(MainGameMobilityData.HopperTravelShifts, c.PlanetSectors[north].TravelShiftsLeft);
            c.EndWeek();
            Assert.IsFalse(c.PlanetSectors[north].Founded);
            c.EndWeek();
            Assert.IsTrue(c.PlanetSectors[north].Founded);
        }

        [Test]
        public void Mobility_RoadsHalveFuel_AndCutAShift_SupplyRunsBurnFuel()
        {
            var c = NoVehicleColony();
            int eq = SectorIndex(MainGameSectorSpecialty.WarmEquator);
            int north = SectorIndex(MainGameSectorSpecialty.PolarIce, "North Polar Cap");
            c.TripFuel(north, false, out int m0, out int o0);
            Assert.AreEqual(1, c.TravelShifts(eq));
            c.Research.Grant(MainGameResearchId.SinteredRoads);
            c.TripFuel(north, false, out int m1, out int o1);
            Assert.AreEqual((m0 + 1) / 2, m1);
            Assert.AreEqual((o0 + 1) / 2, o1);
            Assert.AreEqual(0, c.TravelShifts(eq));
            Assert.AreEqual(MainGameMobilityData.HopperTravelShifts - 1, c.TravelShifts(north));

            var d = PlanetReadyColony();
            Assert.IsTrue(d.TryFoundCamp(eq));
            int ch4 = d.GetStock(MainGameResourceId.Methane);
            d.TripFuel(eq, true, out int sm, out _);
            Assert.IsTrue(d.TrySendSupplies(eq));
            Assert.AreEqual(ch4 - sm, d.GetStock(MainGameResourceId.Methane));
            d.TrySpendStock(MainGameResourceId.Methane, d.GetStock(MainGameResourceId.Methane));
            StringAssert.Contains("methane", d.WhyCannotSendSupplies(eq));
        }

        [Test]
        public void Mobility_SaveLoad_KeepsVehiclesAndCrewsOnTheWay_OldSavesKeepTheirWay()
        {
            var c = PlanetReadyColony();
            int north = SectorIndex(MainGameSectorSpecialty.PolarIce, "North Polar Cap");
            Assert.IsTrue(c.TryFoundCamp(north));
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            var back = JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(snap));
            var d = MainGameColony.CreateLanding();
            d.ApplySnapshot(back, t => t.index);
            Assert.IsTrue(d.HasRover && d.HasHopper);
            Assert.AreEqual(c.PlanetSectors[north].TravelShiftsLeft, d.PlanetSectors[north].TravelShiftsLeft);
            Assert.AreEqual(c.FuelMethaneBurned, d.FuelMethaneBurned);

            // A save from before vehicles, with a polar camp already founded, keeps a hopper to reach it.
            back.mobilitySaved = false;
            back.hasRover = back.hasHopper = false;
            back.planetSectors[north].founded = true;
            back.planetSectors[north].travelShiftsLeft = 0;
            var old = MainGameColony.CreateLanding();
            old.ApplySnapshot(back, t => t.index);
            Assert.IsTrue(old.HasHopper);
            Assert.IsFalse(old.HasRover);
        }

        [Test]
        public void Mobility_TreeNodes_AppendedAfterTheReactor()
        {
            Assert.AreEqual(9, (int)MainGameResearchId.PressurizedRover);
            Assert.AreEqual(10, (int)MainGameResearchId.Hopper);
            Assert.AreEqual(11, (int)MainGameResearchId.SinteredRoads);
            foreach (var id in new[] { MainGameResearchId.PressurizedRover, MainGameResearchId.Hopper, MainGameResearchId.SinteredRoads })
                Assert.AreEqual(MainGameTechTier.Mobility, MainGameTechTree.Get(id).Tier);
        }

        static int SectorIndex(MainGameSectorSpecialty specialty, string name = null)
        {
            for (int i = 0; i < MainGamePlanetData.Sectors.Length; i++)
                if (MainGamePlanetData.Sectors[i].Specialty == specialty && (name == null || MainGamePlanetData.Sectors[i].Name == name))
                    return i;
            return -1;
        }

        [Test]
        public void Planet_NewRun_HomeCampOnlyAndOxygenAtRealMarsLevel()
        {
            var c = MainGameColony.CreateLanding();
            Assert.AreEqual(MainGamePlanetData.Sectors.Length, c.PlanetSectors.Count);
            Assert.AreEqual(1, c.FoundedCampCount);
            Assert.IsTrue(c.PlanetSectors[0].IsHome && c.PlanetSectors[0].Founded);
            Assert.AreEqual(0.16f, c.PlanetOxygen, 1e-4f);
            StringAssert.Contains("O2 0.16%", c.TerraformMetersLine());
        }

        [Test]
        public void Planet_FoundCamp_BeforePrologueEnds_IsRefused()
        {
            var c = MainGameColony.CreateLanding();
            c.AddStock(MainGameResourceId.Minerals, 50);
            int eq = SectorIndex(MainGameSectorSpecialty.WarmEquator);
            Assert.IsFalse(c.TryFoundCamp(eq));
            StringAssert.Contains("prologue", c.WhyCannotFoundCamp(eq));
            Assert.AreEqual(1, c.FoundedCampCount);
        }

        [Test]
        public void Planet_FoundCamp_MovesThreeCrewAndSpendsMaterialsAndRations()
        {
            var c = PlanetReadyColony();
            int crewBefore = c.Roster.Count, matsBefore = c.GetStock(MainGameResourceId.Minerals), foodBefore = c.Rations;
            int eq = SectorIndex(MainGameSectorSpecialty.WarmEquator);
            Assert.AreEqual("", c.WhyCannotFoundCamp(eq));
            Assert.IsTrue(c.TryFoundCamp(eq));
            var s = c.PlanetSectors[eq];
            Assert.IsTrue(s.Founded);
            Assert.AreEqual(MainGamePlanetData.CampCrew, s.Crew.Count);
            Assert.AreEqual(crewBefore - MainGamePlanetData.CampCrew, c.Roster.Count);
            Assert.AreEqual(matsBefore - MainGamePlanetData.CampMaterialsCost, c.GetStock(MainGameResourceId.Minerals));
            Assert.AreEqual(foodBefore - MainGamePlanetData.CampRationsPacked, c.Rations);
            Assert.AreEqual(MainGamePlanetData.CampRationsPacked, s.Rations);
            foreach (var cr in s.Crew)
                foreach (var home in c.Roster)
                    Assert.AreNotEqual(cr.id, home.Id, "a camp colonist must leave the home roster");
            Assert.AreEqual(2, c.FoundedCampCount);
        }

        [Test]
        public void Planet_FoundCamp_FarSectorOrNoMaterials_IsRefused()
        {
            var c = PlanetReadyColony();
            int south = SectorIndex(MainGameSectorSpecialty.PolarIce, "South Polar Cap");
            StringAssert.Contains("Too far", c.WhyCannotFoundCamp(south));
            Assert.IsFalse(c.TryFoundCamp(south));

            var poor = MainGameColony.CreateLanding();
            poor.DebugSetProgress(MainGameData.MainGameSteps, 3);
            poor.DebugBeginTerraformChapter();
            poor.TrySpendStock(MainGameResourceId.Minerals, poor.GetStock(MainGameResourceId.Minerals));
            int eq = SectorIndex(MainGameSectorSpecialty.WarmEquator);
            StringAssert.Contains("Materials", poor.WhyCannotFoundCamp(eq));
            Assert.IsFalse(poor.TryFoundCamp(eq));
            Assert.AreEqual(12, poor.Roster.Count);
        }

        [Test]
        public void Planet_EquatorCamp_GrowsSomeOfItsOwnFood()
        {
            var b = PlanetReadyColony();
            int eq = SectorIndex(MainGameSectorSpecialty.WarmEquator);
            Assert.IsTrue(b.TryFoundCamp(eq));
            b.EndWeek();
            Assert.AreEqual(MainGamePlanetData.CampRationsPacked - 21 + MainGameWorksData.EquatorRations, b.PlanetSectors[eq].Rations);
        }

        [Test]
        public void Planet_PolarCamp_MeltsWaterOnlyAtZeroDegrees()
        {
            int north = SectorIndex(MainGameSectorSpecialty.PolarIce, "North Polar Cap");
            var cold = PlanetReadyColony();
            Assert.IsTrue(cold.TryFoundCamp(north));
            float w0 = cold.PlanetWater;
            cold.EndWeek();
            Assert.AreEqual(w0, cold.PlanetWater, 1e-4f, "no meltwater below 0°C");

            var bare = PlanetReadyColony();
            bare.DebugSetClimate(0.2f, 10f, 0f);
            bare.EndWeek();
            var warm = PlanetReadyColony();
            warm.DebugSetClimate(0.2f, 10f, 0f);
            Assert.IsTrue(warm.TryFoundCamp(north));
            warm.EndWeek();
            Assert.Greater(bare.PlanetWater, 0f, "permafrost melts once water can stand");
            Assert.Greater(warm.PlanetWater, bare.PlanetWater + MainGameWorksData.MeltPerPolarCamp * 0.99f, "a polar camp melts cap water");
        }

        [Test]
        public void Planet_CampOutOfFood_StopsUntilSupplied()
        {
            var c = PlanetReadyColony();
            int eq = SectorIndex(MainGameSectorSpecialty.MineralHighlands); // grows no food of its own
            Assert.IsTrue(c.TryFoundCamp(eq));
            int shifts = MainGamePlanetData.CampRationsPacked / (MainGamePlanetData.CampCrew * 7);
            for (int i = 0; i < shifts; i++) c.EndWeek();
            Assert.IsFalse(c.PlanetSectors[eq].Stalled);
            float t = c.PlanetTemperature;
            c.EndWeek();
            Assert.IsTrue(c.PlanetSectors[eq].Stalled);
            Assert.IsTrue(c.TrySendSupplies(eq));
            Assert.AreEqual(MainGamePlanetData.SupplyRunRations, c.PlanetSectors[eq].Rations);
            c.EndWeek();
            Assert.IsFalse(c.PlanetSectors[eq].Stalled);
        }

        [Test]
        public void SaveLoad_PlanetMapKeepsSecondCampCrewFoodAndOxygen()
        {
            var c = PlanetReadyColony();
            int eq = SectorIndex(MainGameSectorSpecialty.WarmEquator);
            Assert.IsTrue(c.TryFoundCamp(eq));
            var game = new MainGameGameSnapshot { colony = c.CaptureSnapshot(i => new Vector2Int(i, 0)), depositSeed = 7 };
            var back = JsonUtility.FromJson<MainGameGameSnapshot>(JsonUtility.ToJson(game));

            var d = MainGameColony.CreateLanding();
            d.ApplySnapshot(back.colony, t => t.index);
            Assert.AreEqual(2, d.FoundedCampCount);
            var s = d.PlanetSectors[eq];
            Assert.IsTrue(s.Founded);
            Assert.AreEqual(MainGamePlanetData.CampCrew, s.Crew.Count);
            Assert.AreEqual(c.PlanetSectors[eq].Crew[0].name, s.Crew[0].name);
            Assert.AreEqual(MainGamePlanetData.CampRationsPacked, s.Rations);
            Assert.AreEqual(c.Roster.Count, d.Roster.Count);
            Assert.AreEqual(0.16f, d.PlanetOxygen, 1e-4f);
        }

        [Test]
        public void SaveLoad_OlderSaveWithoutPlanet_GetsDefaultMap()
        {
            var c = PlanetReadyColony();
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            snap.planetSaved = false;
            snap.planetSectors.Clear();
            var d = PlanetReadyColony();
            d.TryFoundCamp(SectorIndex(MainGameSectorSpecialty.WarmEquator));
            d.ApplySnapshot(snap, t => t.index);
            Assert.AreEqual(1, d.FoundedCampCount);
            Assert.AreEqual(MainGamePlanetData.OxygenStartPercent, d.PlanetOxygen, 1e-4f);
        }

        // ---- PK item 18 phase 1: playable outposts and camp switching (Brian t678s2521) ----

        static MainGameGameSnapshot GameOf(MainGameColony c, int seed) =>
            new MainGameGameSnapshot { colony = c.CaptureSnapshot(i => new Vector2Int(i, 0)), depositSeed = seed, playsLeft = 2, weekAccum = 1.5f };

        static MainGameColony Load(MainGameGameSnapshot snap)
        {
            var back = JsonUtility.FromJson<MainGameGameSnapshot>(JsonUtility.ToJson(snap));
            var d = MainGameColony.CreateLanding();
            d.ApplySnapshot(back.colony, t => t.index);
            return d;
        }

        [Test]
        public void Outpost_FirstVisit_LoadsCrewOnFreshMapWithPrologueDone()
        {
            var home = PlanetReadyColony();
            int eq = SectorIndex(MainGameSectorSpecialty.WarmEquator);
            Assert.IsTrue(home.TryFoundCamp(eq));
            var crewNames = new List<string>();
            foreach (var cs in home.PlanetSectors[eq].Crew) crewNames.Add(cs.name);

            var next = home.PrepareCampSwitch(eq, GameOf(home, 4242), out int seed, out string why);
            Assert.IsNotNull(next, why);
            Assert.AreNotEqual(0, seed);
            Assert.AreNotEqual(4242, seed);
            Assert.AreEqual(0, next.colony.tiles.Count, "a fresh outpost keeps the scene's own board");
            Assert.IsTrue(next.prologueVictoryCelebrated);
            Assert.IsTrue(next.colony.freshCampPending);
            Assert.IsTrue(next.colony.secondIceObjectiveFound, "the step-4 ice wait must not block an outpost's first Ice Aquifer");

            var o = Load(next);
            Assert.AreEqual(eq, o.ActiveCampIndex);
            Assert.AreEqual(MainGameData.MainGameSteps, o.MainGameStep, "the prologue story must not re-run at an outpost");
            Assert.IsTrue(o.TerraformChapterActive);
            Assert.AreEqual(MainGamePlanetData.CampCrew, o.Roster.Count);
            foreach (var c in o.Roster) Assert.Contains(c.Name, crewNames);
            Assert.AreEqual(MainGamePlanetData.CampRationsPacked, o.Rations);
            Assert.AreEqual(MainGamePlanetData.CampMaterialsCost, o.GetStock(MainGameResourceId.Minerals));
            Assert.AreEqual(home.Week, o.Week);
            Assert.IsFalse(string.IsNullOrEmpty(o.PlanetSectors[0].SnapshotJson), "the home camp is stored");
            Assert.AreEqual(4242, o.PlanetSectors[0].Seed);
            Assert.IsTrue(o.TakeFreshCampPending());
            Assert.IsFalse(o.TakeFreshCampPending());
        }

        [Test]
        public void Outpost_SwitchBackHome_RestoresHomeCrewStockAndMeters()
        {
            var home = PlanetReadyColony();
            int eq = SectorIndex(MainGameSectorSpecialty.WarmEquator);
            Assert.IsTrue(home.TryFoundCamp(eq));
            int homeCrew = home.Roster.Count, homeMats = home.GetStock(MainGameResourceId.Minerals);
            var o = Load(home.PrepareCampSwitch(eq, GameOf(home, 4242), out _, out _));

            o.DebugSetClimate(0.05f, -40f, 0f);
            o.EndWeek();
            float tempAtOutpost = o.PlanetTemperature;

            var back = o.PrepareCampSwitch(0, GameOf(o, o.PlanetSectors[eq].Seed != 0 ? o.PlanetSectors[eq].Seed : 77), out int seed, out string why);
            Assert.IsNotNull(back, why);
            Assert.AreEqual(4242, seed);
            var h = Load(back);
            Assert.AreEqual(0, h.ActiveCampIndex);
            Assert.AreEqual(homeCrew, h.Roster.Count);
            Assert.AreEqual(homeMats, h.GetStock(MainGameResourceId.Minerals));
            Assert.AreEqual(tempAtOutpost, h.PlanetTemperature, 1e-4f, "planet meters travel with the player");
            Assert.AreEqual(o.Week, h.Week);
            Assert.AreEqual(MainGamePlanetData.CampCrew, h.PlanetSectors[eq].Crew.Count);
            Assert.IsFalse(string.IsNullOrEmpty(h.PlanetSectors[eq].SnapshotJson), "the outpost is stored");
            Assert.IsTrue(string.IsNullOrEmpty(h.PlanetSectors[0].SnapshotJson), "the camp in view is not stored twice");
            Assert.IsFalse(h.TakeFreshCampPending());
        }

        [Test]
        public void Outpost_InView_HomeRunsInBackgroundAndEats()
        {
            var home = PlanetReadyColony();
            int eq = SectorIndex(MainGameSectorSpecialty.WarmEquator);
            Assert.IsTrue(home.TryFoundCamp(eq));
            int homeCrew = home.Roster.Count, homeFood = home.Rations;
            var o = Load(home.PrepareCampSwitch(eq, GameOf(home, 4242), out _, out _));
            Assert.AreEqual(homeCrew, o.PlanetSectors[0].Crew.Count);
            float t0 = o.PlanetTemperature;
            o.EndWeek();
            Assert.AreEqual(homeFood - homeCrew * 7, o.PlanetSectors[0].Rations, "the home camp eats while you're away");
            Assert.AreEqual(t0, o.PlanetTemperature, 0.5f, "item 18: outposts no longer carry landing-kit heat; projects warm the planet");
        }

        [Test]
        public void Outpost_RecallColonist_FromBackgroundOutpostAndFromOutpostInView()
        {
            var home = PlanetReadyColony();
            int eq = SectorIndex(MainGameSectorSpecialty.WarmEquator);
            Assert.IsTrue(home.TryFoundCamp(eq));
            int homeCrew = home.Roster.Count;
            Assert.IsTrue(home.TryRecallColonist(eq));
            Assert.AreEqual(homeCrew + 1, home.Roster.Count);
            Assert.AreEqual(MainGamePlanetData.CampCrew - 1, home.PlanetSectors[eq].Crew.Count);
            StringAssert.Contains("heading home", home.LastPlanetNote);
            Assert.IsFalse(home.TryRecallColonist(0), "the home camp is not an outpost");

            var o = Load(home.PrepareCampSwitch(eq, GameOf(home, 4242), out _, out _));
            int outCrew = o.Roster.Count, homeStored = o.PlanetSectors[0].Crew.Count;
            Assert.IsTrue(o.TryRecallColonist(eq));
            Assert.AreEqual(outCrew - 1, o.Roster.Count);
            Assert.AreEqual(homeStored + 1, o.PlanetSectors[0].Crew.Count);
        }

        [Test]
        public void Outpost_SaveAtOutpost_KeepsEveryCampAndWhichOneIsInView()
        {
            var home = PlanetReadyColony();
            int eq = SectorIndex(MainGameSectorSpecialty.WarmEquator);
            Assert.IsTrue(home.TryFoundCamp(eq));
            var o = Load(home.PrepareCampSwitch(eq, GameOf(home, 4242), out _, out _));
            var slot = GameOf(o, 999);
            Assert.AreEqual(MainGameSectorSpecialty.WarmEquator, MainGameCampFlavor.FromSnapshot(slot));
            var d = Load(slot);
            Assert.AreEqual(eq, d.ActiveCampIndex);
            Assert.AreEqual(2, d.FoundedCampCount);
            Assert.IsFalse(string.IsNullOrEmpty(d.PlanetSectors[0].SnapshotJson));
            Assert.AreEqual(home.Roster.Count, d.PlanetSectors[0].Crew.Count);
            Assert.AreEqual(MainGameSectorSpecialty.HomeCamp, MainGameCampFlavor.FromSnapshot(GameOf(home, 4242)));
        }

        [Test]
        public void Outpost_SwitchRefusals()
        {
            var home = PlanetReadyColony();
            int eq = SectorIndex(MainGameSectorSpecialty.WarmEquator);
            Assert.IsNull(home.PrepareCampSwitch(eq, GameOf(home, 1), out _, out string why));
            StringAssert.Contains("Found a camp", why);
            Assert.AreEqual("You are here.", home.WhyCannotSwitchTo(0));
            var early = MainGameColony.CreateLanding();
            StringAssert.Contains("prologue", early.WhyCannotSwitchTo(eq));
        }

        [Test]
        public void Outpost_MapFlavor_HomeLayoutUnchanged()
        {
            var was = MainGameCampFlavor.Current;
            try
            {
                MainGameCampFlavor.Current = MainGameSectorSpecialty.HomeCamp;
                Assert.AreEqual(6, MainGameCampFlavor.NearCampTarget(6));
                Assert.AreEqual(12, MainGameCampFlavor.GuardCap(12));
                Assert.AreEqual(GameDevTV.RTS.Environment.SectorNode.NodeType.Gas,
                    MainGameCampFlavor.PickExtraType(1, GameDevTV.RTS.Environment.SectorNode.NodeType.Gas));
                MainGameCampFlavor.Current = MainGameSectorSpecialty.MineralHighlands;
                Assert.Greater(MainGameCampFlavor.NearCampTarget(6), 6);
                Assert.AreEqual(GameDevTV.RTS.Environment.SectorNode.NodeType.Iron,
                    MainGameCampFlavor.PickExtraType(1, GameDevTV.RTS.Environment.SectorNode.NodeType.Gas));
                Assert.AreEqual(4, MainGameCampFlavor.ExtraIcePads(MainGameSectorSpecialty.PolarIce));
                Assert.AreEqual(0, MainGameCampFlavor.ExtraIcePads(MainGameSectorSpecialty.HomeCamp));
                Assert.AreNotEqual(MainGameColony.SeedForSector(4242, 1), MainGameColony.SeedForSector(4242, 3));
            }
            finally { MainGameCampFlavor.Current = was; }
        }
        // ---- PK item 18 gaps pass (Brian t682u) ----

        static void FinishGoals(MainGameColony c, int goal, System.Action hold = null, int max = 60)
        {
            for (int i = 0; i < max && c.TerraformMilestone < goal; i++)
            {
                hold?.Invoke();
                c.EndWeek();
                while (c.HasPendingUpgradeJuncture) c.AcknowledgeUpgradeJuncture();
            }
        }

        static void AddHabitats(MainGameColony c, int domes)
        {
            for (int i = 0; i < domes; i++)
            {
                int t = c.Board.Tiles.Count;
                c.Board.Tiles.Add(new MainGameTile { Index = t, Lit = false, Revealed = true });
                c.DebugPlaceComplete(t, MainGameBuildingId.Habitat);
            }
        }

        static MainGameColony RoomyColony()
        {
            var c = WorksColony();
            AddHabitats(c, 4);
            c.DebugSetRations(3000);
            return c;
        }

        [Test]
        public void Population_ColonyShip_LandsSettlersWhenThereAreBedsAndFood()
        {
            var c = RoomyColony();
            int before = c.Roster.Count;
            c.DebugScheduleColonyShip(0);
            c.EndWeek();
            Assert.AreEqual(before + MainGamePopulationData.ShipSettlers, c.Roster.Count, c.LastPopulationNote);
            Assert.AreEqual(MainGamePopulationData.ShipSettlers, c.SettlersLanded);
            StringAssert.Contains("colony ship landed", c.LastPopulationNote);
            Assert.AreEqual(c.Week + MainGamePopulationData.ShipEveryShifts, c.NextShipWeek);
            var newest = c.Roster[c.Roster.Count - 1];
            Assert.AreEqual(MainGameData.ColonistSkillTrained, newest.Skill);
            Assert.Greater(newest.Age, 0);
            StringAssert.Contains("People " + c.PopulationTotal, c.TerraformMetersLine());
        }

        [Test]
        public void Population_ColonyShip_TurnedAwayWithoutBedsOrFood()
        {
            var c = WorksColony();
            if (c.FreeBeds > 0) c.DebugAddSettlers(c.FreeBeds);
            int before = c.Roster.Count;
            c.DebugSetRations(3000);
            c.DebugScheduleColonyShip(0);
            c.EndWeek();
            Assert.AreEqual(before, c.Roster.Count);
            StringAssert.Contains("no free beds", c.LastPopulationNote);

            var d = WorksColony();
            AddHabitats(d, 2);
            d.DebugSetRations(0);
            int dBefore = d.Roster.Count;
            d.DebugScheduleColonyShip(0);
            d.EndWeek();
            Assert.AreEqual(dBefore, d.Roster.Count, "no food runway, no settlers");
            StringAssert.Contains("food", d.LastPopulationNote);
        }

        [Test]
        public void Population_SkipAgesEveryoneAndChildrenJoinAsRookies()
        {
            var c = RoomyColony();
            var ages = new Dictionary<int, int>();
            foreach (var p in c.Roster) ages[p.Id] = p.Age > 0 ? p.Age : MainGamePopulationData.DefaultAge(p.Id);
            int before = c.Roster.Count;
            c.DebugSetClimate(0.006f, -45f, 0f);
            c.EndWeek(); // warming goal → 12 years
            Assert.AreEqual(1, c.TerraformMilestone);
            foreach (var p in c.Roster)
                if (ages.TryGetValue(p.Id, out int a)) Assert.AreEqual(a + MainGameWorksData.SkipYears, p.Age, p.Name);
            Assert.GreaterOrEqual(c.BornOnMars, 1);
            Assert.AreEqual(before + c.BornOnMars, c.Roster.Count);
            var child = c.Roster[c.Roster.Count - 1];
            Assert.AreEqual(MainGameData.ColonistSkillRookie, child.Skill);
            Assert.AreEqual(MainGamePopulationData.ComeOfAge, child.Age);
            StringAssert.Contains("born and raised on Mars", c.LastSkipNote);
        }

        [Test]
        public void Generation_RetireeHandsTheJobToTheNextGeneration_AndAgeSaves()
        {
            var c = RoomyColony();
            var old = c.Roster[0];
            old.Age = 60;
            int id = old.Id;
            var traits = old.Traits;
            string name = old.Name;
            c.Roster[1].Age = 33;
            c.DebugSetClimate(0.006f, -45f, 0f);
            c.EndWeek();
            var heir = c.Roster.Find(p => p.Id == id);
            Assert.IsNotNull(heir);
            Assert.AreEqual(traits, heir.Traits, "same job");
            Assert.AreNotEqual(name, heir.Name);
            Assert.That(heir.Age, Is.InRange(20, 28));
            Assert.AreEqual(0, heir.Experience);
            Assert.AreEqual(1, c.Retirements);
            StringAssert.Contains("retired", c.LastSkipNote);
            Assert.AreEqual(45, c.Roster[1].Age);
            var d = Load(GameOf(c, 4242));
            Assert.AreEqual(45, d.Roster.Find(p => p.Id == c.Roster[1].Id).Age, "age is saved");
            Assert.AreEqual(c.Retirements, d.Retirements);
            Assert.AreEqual(c.BornOnMars, d.BornOnMars);
            Assert.AreEqual(c.NextShipWeek, d.NextShipWeek);
        }

        [Test]
        public void Population_GoalsInTheLadder_SkipBirthsNeverCompleteOne()
        {
            int p24 = MainGameWorksData.GoalIndex("pop24"), p36 = MainGameWorksData.GoalIndex("pop36"), p48 = MainGameWorksData.GoalIndex("pop48");
            Assert.Greater(p24, MainGameWorksData.GoalIndex("water10"));
            Assert.Greater(p36, MainGameWorksData.GoalIndex("water20"));
            Assert.Greater(p48, MainGameWorksData.GoalIndex("plants50"));
            Assert.Less(p48, MainGameWorksData.GoalIndex("living"));
            Assert.AreEqual(25, MainGameWorksData.Goals.Length);
            var c = RoomyColony();
            AddHabitats(c, 2);
            Assert.IsFalse(c.GoalMet(p24));
            c.DebugAddSettlers(23 - c.PopulationTotal);
            Assert.IsFalse(c.GoalMet(p24));
            c.DebugSetClimate(0.006f, -45f, 0f);
            c.EndWeek(); // a skip: children would make 24+, but a skip never completes a goal
            Assert.AreEqual(23, c.PopulationTotal);
            c.DebugAddSettlers(1);
            Assert.IsTrue(c.GoalMet(p24));
            StringAssert.Contains("population 24", c.GoalProgress(p24).ToLowerInvariant());
        }

        [Test]
        public void SkipCap_StopsShortOfTheNextGoal()
        {
            var c = WorksColony();
            Assert.AreEqual(0, c.TerraformMilestone);
            float capped = c.SkipCap('T', -60f, -30f);
            Assert.Less(capped, -50f, "a skip cannot warm past the warming goal");
            Assert.Greater(capped, -60f);
            Assert.AreEqual(-56f, c.SkipCap('T', -55f, -56f), 1e-4f, "falling is never capped");
            Assert.LessOrEqual(c.SkipCap('N', 20f, 30f), 24f);
        }

        [Test]
        public void Camps_UpgradePointsAndResearch_AreSharedAcrossCamps()
        {
            var home = PlanetReadyColony();
            int eq = SectorIndex(MainGameSectorSpecialty.WarmEquator);
            Assert.IsTrue(home.TryFoundCamp(eq));
            home.DebugSetUpgradePoints(5);
            var snap = GameOf(home, 4242);
            snap.colony.researchUnlocked.Add((int)MainGameResearchId.FasterBuild);
            home.ApplySnapshot(JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(snap.colony)), t => t.index);
            Assert.IsTrue(home.Research.IsUnlocked(MainGameResearchId.FasterBuild));
            var o = Load(home.PrepareCampSwitch(eq, GameOf(home, 4242), out _, out string why));
            Assert.AreEqual(eq, o.ActiveCampIndex, why);
            Assert.AreEqual(5, o.UpgradePoints, "points travel");
            Assert.IsTrue(o.Research.IsUnlocked(MainGameResearchId.FasterBuild), "finished research travels");
            Assert.AreEqual(home.LedgerRunId ?? "", o.LedgerRunId ?? "");
            o.DebugSetUpgradePoints(7);
            var back = Load(o.PrepareCampSwitch(0, GameOf(o, o.PlanetSectors[eq].Seed != 0 ? o.PlanetSectors[eq].Seed : 77), out _, out _));
            Assert.AreEqual(0, back.ActiveCampIndex);
            Assert.AreEqual(7, back.UpgradePoints, "points spent or earned at an outpost come home");
        }

        [Test]
        public void SaveLoad_Item11Save_MapsOntoTheNewLadder()
        {
            var c = WorksColony();
            c.DebugSetClimate(0.2f, 5f, 6f);
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            snap.worksSaved = false;
            snap.terraformMilestone = 4;
            var d = MainGameColony.CreateLanding();
            d.ApplySnapshot(snap, t => t.index);
            int m = d.TerraformMilestone;
            Assert.GreaterOrEqual(m, 4, "warming, polar, Armstrong and thaw are already met");
            for (int i = 0; i < m; i++) Assert.IsTrue(d.GoalMet(i), MainGameWorksData.Goals[i].Key);
            Assert.IsFalse(d.GoalMet(m));
            Assert.AreEqual(MainGameWorksData.LandingYear + 12 * m, d.Year);
            Assert.Greater(d.Built(MainGamePlanetProject.GreenhouseFactory) + d.Built(MainGamePlanetProject.NanorodLoft), 0, "warming works credited so the planet does not refreeze");
            Assert.GreaterOrEqual(d.TemperatureTarget, 0f);
            Assert.Less(d.PolarCo2Left, MainGameWorksData.PolarCo2Reservoir);
        }

        [Test]
        public void SaveLoad_Phase2To7Save_KeepsItsGoalByKey()
        {
            var c = WorksColony();
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            int old = System.Array.IndexOf(MainGameWorksData.LadderV1Keys, "water20");
            Assert.Greater(old, 0);
            snap.ladderVersion = 0;
            snap.terraformGoalKey = "";
            snap.terraformMilestone = old;
            var d = MainGameColony.CreateLanding();
            d.ApplySnapshot(snap, t => t.index);
            Assert.AreEqual(MainGameWorksData.GoalIndex("water20"), d.TerraformMilestone);

            var e = WorksColony();
            FinishGoals(e, 2, () => e.DebugSetClimate(0.0125f, -48f, 0f));
            var f = Load(GameOf(e, 1));
            Assert.AreEqual(e.TerraformMilestone, f.TerraformMilestone);
            Assert.AreEqual(e.ShiftsSinceGoal, f.ShiftsSinceGoal);
        }

        [Test]
        public void Ledger_AwardsOncePerRun_PerksSpendPoints()
        {
            string was = MainGameSaveSlots.RootOverride;
            string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tt-ledger-test-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                MainGameSaveSlots.RootOverride = tmp;
                MainGameLedger.ResetCache();
                Assert.AreEqual(0, MainGameLedger.Points);
                Assert.AreEqual(1, MainGameLedger.Award("r1", "goal:warming", MainGameLedger.GoalPoints));
                Assert.AreEqual(0, MainGameLedger.Award("r1", "goal:warming", MainGameLedger.GoalPoints), "once per run");
                Assert.AreEqual(1, MainGameLedger.Award("r2", "goal:warming", MainGameLedger.GoalPoints), "another run earns again");
                Assert.AreEqual(5, MainGameLedger.Award("r1", "win", MainGameLedger.WinPoints));
                Assert.AreEqual(7, MainGameLedger.Points);
                MainGameLedger.ResetCache();
                Assert.AreEqual(7, MainGameLedger.Points, "saved to disk");

                Assert.IsFalse(MainGameLedger.TryChoose(MainGameLedgerPerk.VeteranCrew, true, out _) && MainGameLedger.Points < 7);
                Assert.IsTrue(MainGameLedger.TryChoose(MainGameLedgerPerk.ExtraMaterials, true, out string why), why);
                var c = MainGameColony.CreateLanding();
                c.StartMainGame();
                int mats = c.GetStock(MainGameResourceId.Minerals);
                StringAssert.Contains("Materials", c.ApplyPendingLedgerPerks());
                Assert.AreEqual(mats + MainGameLedger.ExtraMaterialsAmount, c.GetStock(MainGameResourceId.Minerals));
                Assert.AreEqual(MainGameData.CrewRequestMaxTotal + MainGameLedger.CrewCapBonus, c.CrewRequestCap);
                Assert.AreEqual(1, MainGameLedger.Points);
                Assert.AreEqual("", c.ApplyPendingLedgerPerks(), "applied once");
                Assert.IsFalse(MainGameLedger.TryChoose(MainGameLedgerPerk.LongerFood, false, out _), "1 point cannot buy a 2-point perk");

                var g = WorksColony();
                g.DebugSetClimate(0.006f, -45f, 0f);
                g.EndWeek();
                Assert.AreEqual(1 + MainGameLedger.ContractPoints + MainGameLedger.GoalPoints, MainGameLedger.Points, "the terraform contract adds 2, a goal adds 1");
                StringAssert.Contains("Colony Ledger", g.LastLedgerNote);
            }
            finally
            {
                MainGameSaveSlots.RootOverride = was;
                MainGameLedger.ResetCache();
                MainGameLedger.PendingPerk = MainGameLedgerPerk.None;
                MainGameLedger.PendingCrewCap = false;
                try { if (System.IO.Directory.Exists(tmp)) System.IO.Directory.Delete(tmp, true); } catch { }
            }
        }

        [Test]
        public void Ledger_EditModeRunsNeverWriteThePlayersLedger()
        {
            string was = MainGameSaveSlots.RootOverride;
            MainGameSaveSlots.RootOverride = null;
            try { Assert.IsFalse(MainGameLedger.CanWrite); Assert.AreEqual(0, MainGameLedger.Award("x", "goal:x", 1)); }
            finally { MainGameSaveSlots.RootOverride = was; MainGameLedger.ResetCache(); }
        }

        // ---------------- Clarity pass (t690u): effect tags, shift-report why lines, win meters ----------------

        static void PassFirstWarmingGoal(MainGameColony c)
        {
            c.DebugSetClimate(c.PlanetAtmosphere, -40f, c.PlanetWater);
            c.EndWeek();
            Assert.GreaterOrEqual(c.TerraformMilestone, 1);
        }

        [Test]
        public void Clarity_ProjectTagsMatchTheRealEffects()
        {
            foreach (MainGamePlanetProject p in System.Enum.GetValues(typeof(MainGamePlanetProject)))
                Assert.IsFalse(string.IsNullOrEmpty(MainGameWorksData.Def(p).Tag), p + " needs a plain effect label");
            // heat: every project tagged +heat must raise the warming target, and none other may
            foreach (MainGamePlanetProject p in System.Enum.GetValues(typeof(MainGamePlanetProject)))
            {
                var c = WorksColony(2000);
                PassFirstWarmingGoal(c);
                float t0 = c.TemperatureTarget;
                bool heatTag = MainGameWorksData.Def(p).Tag.Contains("heat");
                bool started = c.TryStartProject(p);
                if (heatTag) Assert.IsTrue(started, p + ": " + c.WhyCannotStartProject(p));
                if (!started) continue;
                Finish(c, 5);
                bool raises = c.TemperatureTarget > t0 + 0.01f;
                if (c.Built(p) > 0)
                    Assert.AreEqual(MainGameWorksData.Def(p).Tag.Contains("heat"), raises, p + " tag '" + MainGameWorksData.Def(p).Tag + "' vs target " + t0 + " -> " + c.TemperatureTarget);
            }
            StringAssert.Contains(MainGameWorksData.CometAtmosphere.ToString("0.00"), MainGameWorksData.Def(MainGamePlanetProject.CometImport).Effect);
            StringAssert.Contains(MainGameWorksData.CometWater.ToString("0.#"), MainGameWorksData.Def(MainGamePlanetProject.CometImport).Effect);
            StringAssert.Contains("+air", MainGameWorksData.Def(MainGamePlanetProject.CometImport).Tag);
            StringAssert.Contains("+water", MainGameWorksData.Def(MainGamePlanetProject.CometImport).Tag);
            StringAssert.Contains("O2", MainGameWorksData.Def(MainGamePlanetProject.SeedMicrobes).Tag);
            Assert.IsFalse(MainGameWorksData.Def(MainGamePlanetProject.SeedMicrobes).Tag.Contains("plants"), "microbes make only oxygen");
        }

        [Test]
        public void Clarity_ShiftReportNamesTheSourcesOfWarming()
        {
            var c = WorksColony(2000);
            PassFirstWarmingGoal(c);
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.GreenhouseFactory));
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.GreenhouseFactory));
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.OrbitalMirror), c.WhyCannotStartProject(MainGamePlanetProject.OrbitalMirror));
            Finish(c, 8);
            c.EndWeek();
            string all = string.Join(" ", c.LastPlanetWhy);
            StringAssert.Contains("Temperature +", all);
            StringAssert.Contains("2 greenhouse-gas factories", all);
            StringAssert.Contains("orbital mirror", all);
            StringAssert.Contains("What moved the planet", c.LastCampReport);
            StringAssert.Contains("Temperature +", c.LastCampReport);
            // a shift with no warming project says so instead of staying silent
            var bare = WorksColony();
            bare.EndWeek();
            StringAssert.Contains("no warming project", string.Join(" ", bare.LastPlanetWhy));
        }

        [Test]
        public void Clarity_WinMetersShowProgressAndPushers()
        {
            var c = WorksColony();
            var m = c.WinMeters();
            Assert.AreEqual(6, m.Count);
            foreach (var r in m) { Assert.IsFalse(r.Met, r.Name); Assert.That(r.Pushers.Length, Is.GreaterThan(10), r.Name); }
            Assert.AreEqual(0f, m[1].Progress, 0.001f, "temperature starts at −60°C = 0 progress");
            c.DebugSetClimate(0.5f, -22.5f, 20f);
            c.DebugSetPlanetLife(35f, 8f);
            m = c.WinMeters();
            Assert.AreEqual(0.5f, m[0].Progress, 0.001f);
            Assert.AreEqual(0.5f, m[1].Progress, 0.001f);
            Assert.AreEqual(0.5f, m[2].Progress, 0.001f);
            Assert.AreEqual(0.5f, m[3].Progress, 0.001f);
            Assert.AreEqual(0.5f, m[4].Progress, 0.001f);
            StringAssert.Contains("Greenhouse", m[1].Pushers);
            StringAssert.Contains("Comet", m[0].Pushers);
            c.DebugSetClimate(1.05f, 16f, 45f);
            c.DebugSetPlanetLife(75f, 16f);
            c.DebugAddSettlers(MainGameWorksData.WinPopulation - c.PopulationTotal);
            foreach (var r in c.WinMeters()) Assert.IsTrue(r.Met, r.Name + " " + r.Now);
        }

        [Test]
        public void ProjectCards_SuggestedForTheNextGoal()
        {
            var c = WorksColony();
            var s = c.SuggestedProjects(MainGameColony.ProjectCardsInHand);
            Assert.That(s.Count, Is.InRange(1, MainGameColony.ProjectCardsInHand));
            Assert.AreEqual(MainGamePlanetProject.GreenhouseFactory, s[0], "warming goal: warming works first");
            foreach (var p in s)
            {
                string why = c.WhyCannotStartProject(p);
                Assert.IsTrue(why.Length == 0 || why.Contains("Materials"), p + ": " + why);
            }
            Assert.IsFalse(s.Contains(MainGamePlanetProject.SeedPlants));
            Assert.AreEqual(0, MainGameColony.CreateLanding().SuggestedProjects(3).Count, "no project cards in the prologue");
        }

        [Test]
        public void Ground_TintGoesDampThenGreen()
        {
            var c = WorksColony();
            Color dry = c.GroundTint();
            Assert.AreEqual(Color.white, dry);
            c.DebugSetClimate(0.3f, 10f, 12f);
            Color damp = c.GroundTint();
            Assert.Less(damp.r, dry.r);
            c.DebugSetClimate(0.3f, 10f, 12f);
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.SeedMicrobes), c.WhyCannotStartProject(MainGamePlanetProject.SeedMicrobes));
            Finish(c, 2, () => c.DebugSetClimate(0.3f, 10f, 12f));
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.SeedLichen));
            Finish(c, 2, () => c.DebugSetClimate(0.3f, 10f, 12f));
            c.DebugSetClimate(0.3f, 10f, 12f);
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.SeedPlants), c.WhyCannotStartProject(MainGamePlanetProject.SeedPlants));
            Finish(c, 3, () => c.DebugSetClimate(0.3f, 10f, 12f));
            c.DebugSetPlanetLife(60f, 5f);
            Color green = c.GroundTint();
            Assert.Greater(green.g / green.r, damp.g / damp.r * 1.3f);
        }
        [Test]
        public void Sky_GoesFromDustyRoseAndPaleBlueToClearBlue()
        {
            // Prologue / barren: warm dusty tan, more red than blue. Win: a clear blue, more blue than red.
            float barren = ClimateVisualStages.SkyProgress(0f, 0f, 0f);
            float mid = ClimateVisualStages.SkyProgress(0.5f, 0.5f, 0.5f);
            float win = ClimateVisualStages.SkyProgress(1f, 1f, 1f);
            Assert.AreEqual(0f, barren, 0.001f);
            Assert.Greater(mid, barren);
            Assert.Less(mid, win);
            Assert.Greater(win, 0.95f);
            Color z0 = ClimateVisualStages.SkyZenith(0f);
            Color zMid = ClimateVisualStages.SkyZenith(0.5f);
            Color z1 = ClimateVisualStages.SkyZenith(1f);
            // Brian's Mars reference (2026-12-11): pale dusty blue overhead, dusty rose at the horizon.
            Color h0 = ClimateVisualStages.SkyHorizon(0f);
            Assert.Greater(z0.b, z0.r, "barren zenith is a pale dusty blue (reference photo)");
            Assert.Greater(z0.r, 0.5f, "barren zenith stays pale and dusty, not a deep blue");
            Assert.Greater(h0.r, h0.b, "barren horizon is a warm dusty rose");
            Assert.Greater(h0.r, z0.r, "horizon is warmer than the zenith (pink to pale blue)");
            Assert.Greater(z1.b, z1.r, "living zenith is a clear blue");
            Assert.Greater(z1.b, 0.7f);
            Assert.Greater(zMid.b, z0.b, "sky moves toward blue as the planet lives");
            Assert.Greater(ClimateVisualStages.SkySunset(0f).b, ClimateVisualStages.SkySunset(0f).r, "barren sunsets are faintly blue");
            Assert.Greater(ClimateVisualStages.SkySunset(1f).r, ClimateVisualStages.SkySunset(1f).b, "living sunsets are warm");
        }

        [Test]
        public void GreenEnd_FloraAndGroundScaleWithGrowth()
        {
            // Outdoor growth: a handful at the start, about 260 pieces at the win cover; ponds follow the water.
            int prev = 0;
            for (float f = 0f; f <= 1.001f; f += 0.1f)
            {
                int n = MainGameFlora.TargetPieces(f);
                Assert.GreaterOrEqual(n, prev, "never fewer pieces as cover grows");
                prev = n;
            }
            Assert.AreEqual(5, MainGameFlora.TargetPieces(0f));
            Assert.AreEqual(MainGameFlora.MaxPieces, MainGameFlora.TargetPieces(1f));
            Assert.Greater(MainGameFlora.TargetPieces(0.5f), 100);
            Assert.AreEqual(0, MainGameFlora.TargetPonds(0f));
            Assert.AreEqual(MainGameFlora.MaxPonds, MainGameFlora.TargetPonds(1f));
            // Ground: nothing before plants, most of the way to grass at the win.
            var c = WorksColony();
            Assert.AreEqual(0f, c.GroundGreen(), 0.001f);
            c.DebugSetClimate(0.3f, 10f, 12f);
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.SeedMicrobes), c.WhyCannotStartProject(MainGamePlanetProject.SeedMicrobes));
            Finish(c, 2, () => c.DebugSetClimate(0.3f, 10f, 12f));
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.SeedLichen));
            Finish(c, 2, () => c.DebugSetClimate(0.3f, 10f, 12f));
            c.DebugSetClimate(0.3f, 10f, 12f);
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.SeedPlants), c.WhyCannotStartProject(MainGamePlanetProject.SeedPlants));
            Finish(c, 3, () => c.DebugSetClimate(0.3f, 10f, 12f));
            c.DebugSetPlanetLife(10f, 5f);
            float low = c.GroundGreen();
            c.DebugSetPlanetLife(MainGameWorksData.WinPlantCover, 16f);
            float win = c.GroundGreen();
            Assert.Greater(win, low);
            Assert.Greater(win, 0.7f, "the ground is mostly green at the win");
        }

        // ---- Gaps pass item 10: unassisted balance (no top-ups) ----

        /// <summary>Policy knobs for the unassisted run (one competent player).</summary>
        public static int UnassistedGhgTarget = 5;
        public static int UnassistedIcePads = 8;
        public static int UnassistedMineDeposit = 1200;

        static int FreeTile(MainGameColony c)
        {
            foreach (var t in c.Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.None || t.Feature != MainGameFeature.None) continue;
                bool site = false;
                foreach (var st in c.Board.Sites) if (st.Tile == t.Index) { site = true; break; }
                if (!site) return t.Index;
            }
            int i = c.Board.Tiles.Count;
            c.Board.Tiles.Add(new MainGameTile { Index = i, Revealed = true, Lit = true });
            return i;
        }

        static int Building(MainGameColony c, MainGameBuildingId id)
        {
            int n = c.CountFinished(id);
            foreach (var st in c.Board.Sites) if (st.Id == id) n++;
            return n;
        }

        /// <summary>
        /// The base a finished prologue leaves (MainGameData.StartingMinerals note): Command Post, 2 Ice Aquifers on a
        /// 300-ice pad each, an Atmosphere Processor with a Windmill, the Deep-Core Mining Laser (+8 Materials a shift),
        /// 2 Habitat Domes, 2 Solar Greenhouses and a Commons; 18 crew (the landing 12 and the shuttle 6).
        /// </summary>
        static MainGameColony EarnedPrologueBase(out int[] mineLeft)
        {
            var c = PlanetReadyColony();
            c.SetDistanceFn((a, b) => a == b ? 0 : 1);
            foreach (var id in new[] { MainGameBuildingId.Aquifer, MainGameBuildingId.Oxygen, MainGameBuildingId.Habitat, MainGameBuildingId.WindTurbine,
                         MainGameBuildingId.Greenhouse, MainGameBuildingId.Commons, MainGameBuildingId.Solar })
                c.Unlocked.Add(id);
            while (c.Board.Tiles.Count < 40) c.Board.Tiles.Add(new MainGameTile { Index = c.Board.Tiles.Count, Revealed = true, Lit = true });
            foreach (var t in c.Board.Tiles) { t.Revealed = true; t.Lit = true; }
            for (int k = 0; k < UnassistedIcePads; k++)
            {
                var t = c.Board.At(39 - k);
                t.Feature = MainGameFeature.Ice;
                t.DepositLeft = k < 2 ? 200 : 300; // the first two pads were drawn on in the prologue
            }
            c.DebugPlaceComplete(1, MainGameBuildingId.Aquifer);
            c.DebugPlaceComplete(2, MainGameBuildingId.Aquifer);
            c.DebugPlaceComplete(3, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(4, MainGameBuildingId.WindTurbine);
            c.DebugPlaceComplete(5, MainGameBuildingId.Habitat);
            c.DebugPlaceComplete(6, MainGameBuildingId.Habitat);
            c.DebugPlaceComplete(7, MainGameBuildingId.Greenhouse);
            c.DebugPlaceComplete(8, MainGameBuildingId.Greenhouse);
            c.DebugPlaceComplete(9, MainGameBuildingId.Commons);
            c.DebugAddSettlers(6);
            var left = new[] { UnassistedMineDeposit };
            mineLeft = left;
            c.RegisterMineSource(MainGameResourceId.Minerals, want => { int take = System.Math.Min(want, left[0]); left[0] -= take; return take; });
            c.TrySpendStock(MainGameResourceId.Minerals, c.GetStock(MainGameResourceId.Minerals));
            c.AddStock(MainGameResourceId.Minerals, 40);
            return c;
        }

        static bool Place(MainGameColony c, MainGameBuildingId id)
        {
            if (c.GetStock(MainGameResourceId.Minerals) < MainGameData.MineralCost(id)) return false;
            return c.TryPlace(FreeTile(c), id, out _);
        }

        /// <summary>One shift of the unassisted player: life support first, then camps, then planetary projects.</summary>
        static void UnassistedShift(MainGameColony c, int highlands, int polar, System.Text.StringBuilder notes, int shift)
        {
            int people = c.Roster.Count;
            int mats() => c.GetStock(MainGameResourceId.Minerals);
            // Food: greenhouses for everyone here plus the next ship, and the outposts' supply runs.
            int outpostEat = 0;
            foreach (var s in c.PlanetSectors) if (s.Founded && !s.IsHome) outpostEat += s.Crew.Count * 7;
            int foodWant = (people + 3) * 7 + outpostEat;
            if (Building(c, MainGameBuildingId.Greenhouse) * MainGameData.GreenhouseRationsPerWeek * 9 / 10 < foodWant && Place(c, MainGameBuildingId.Greenhouse))
                notes.AppendLine($"week {shift}: Greenhouse #{Building(c, MainGameBuildingId.Greenhouse)} (people {people})");
            // Air: one processor (and its Windmill) per 24 breathers; ice for them.
            int procs = Building(c, MainGameBuildingId.Oxygen);
            if (procs * 12 < (people + 3) * MainGameData.O2PerColonist + 2 && mats() >= 14 + 18)
            {
                if (Place(c, MainGameBuildingId.Oxygen)) { Place(c, MainGameBuildingId.WindTurbine); notes.AppendLine($"week {shift}: Processor #{procs + 1}"); }
            }
            int iceNeed = Building(c, MainGameBuildingId.Oxygen) * 4 + System.Math.Max(0, people - 12 - people * 7 / 20) / 2 + 1;
            int iceLeft = 0;
            foreach (var t in c.Board.Tiles) if (t.Feature == MainGameFeature.Ice) iceLeft += t.DepositLeft;
            if (Building(c, MainGameBuildingId.Aquifer) * 8 < iceNeed && iceLeft > 0 && Place(c, MainGameBuildingId.Aquifer))
                notes.AppendLine($"week {shift}: Aquifer #{Building(c, MainGameBuildingId.Aquifer)} (ice left on the map {iceLeft})");
            // Beds and waste: domes for the next ship, until the win population has room.
            bool wasteShort = c.WasteCapacityPerDay < people + 2;
            if ((c.FreeBeds < 3 && c.PopulationTotal < MainGameWorksData.WinPopulation + 3 || wasteShort) && Place(c, MainGameBuildingId.Habitat))
                notes.AppendLine($"week {shift}: Habitat #{Building(c, MainGameBuildingId.Habitat)} (beds {c.TotalBeds()}, people {people})");
            if (Building(c, MainGameBuildingId.Commons) * MainGameData.CommonsRestSeats < people - 6 && c.Satisfaction < 70 && Place(c, MainGameBuildingId.Commons))
                notes.AppendLine($"week {shift}: Commons #{Building(c, MainGameBuildingId.Commons)}");
            // Camps: the Highlands trade route for Materials; a polar camp for the release stations.
            if (!c.PlanetSectors[highlands].Founded && c.WhyCannotFoundCamp(highlands).Length == 0 && c.TryFoundCamp(highlands))
                notes.AppendLine($"week {shift}: founded Tharsis Highlands");
            else if (c.PlanetSectors[highlands].Founded && !c.PlanetSectors[polar].Founded && c.Built(MainGamePlanetProject.NanorodLoft) + c.Queued(MainGamePlanetProject.NanorodLoft) > 0
                && c.WhyCannotFoundCamp(polar).Length == 0 && c.TryFoundCamp(polar))
                notes.AppendLine($"week {shift}: founded the polar camp");
            foreach (var s in c.PlanetSectors)
                if (s.Founded && !s.IsHome && s.Crew.Count > 0 && s.Rations < s.Crew.Count * 7 * 2 && c.AvailableRations > foodWant)
                    c.TrySendSupplies(s.Index);
            // Planetary projects, keeping 14 Materials for life support.
            if (mats() < 14) return;
            bool Want(MainGamePlanetProject p)
            {
                int have = c.Built(p) + c.Queued(p);
                return p switch
                {
                    MainGamePlanetProject.GreenhouseFactory => have < (c.Built(MainGamePlanetProject.NanorodLoft) > 0 ? UnassistedGhgTarget : 1),
                    MainGamePlanetProject.PolarRelease => have < 2,
                    MainGamePlanetProject.NanorodLoft => have < 1,
                    MainGamePlanetProject.SeedMicrobes or MainGamePlanetProject.SeedLichen or MainGamePlanetProject.SeedPlants => have < 1,
                    MainGamePlanetProject.CometImport => c.PlanetAtmosphere < 1.08f,
                    MainGamePlanetProject.MagneticShield => have < 1,
                    MainGamePlanetProject.OrbitalMirror => have < 2 && c.Built(MainGamePlanetProject.MagneticShield) > 0,
                    MainGamePlanetProject.LowlandLevee => false,
                    _ => false
                };
            }
            var order = new[]
            {
                MainGamePlanetProject.GreenhouseFactory, MainGamePlanetProject.NanorodLoft, MainGamePlanetProject.PolarRelease,
                MainGamePlanetProject.SeedMicrobes, MainGamePlanetProject.SeedLichen, MainGamePlanetProject.SeedPlants,
                MainGamePlanetProject.CometImport, MainGamePlanetProject.MagneticShield, MainGamePlanetProject.OrbitalMirror
            };
            foreach (var pr in order)
            {
                if (!Want(pr)) continue;
                if (mats() - MainGameWorksData.Def(pr).Cost < 0) return;
                string why = c.WhyCannotStartProject(pr);
                if (why.Length == 0) { c.TryStartProject(pr); notes.AppendLine($"week {shift}: started {MainGameWorksData.Def(pr).Name}"); continue; }
                if (why.Contains("Materials")) return;
            }
        }

        public static string LastUnassistedReport = "";

        /// <summary>
        /// Gaps pass item 10 (t682u): the whole chapter with no top-ups. No added food, air, water, mood or Materials:
        /// Materials come from the Deep-Core mine (finite) and the Highlands trade route; everything else from buildings.
        /// </summary>
        [Test]
        public void Unassisted_FullChapter_WinsWithoutTopUps()
        {
            var c = EarnedPrologueBase(out int[] mineLeft);
            int highlands = SectorIndex(MainGameSectorSpecialty.MineralHighlands);
            int polar = SectorIndex(MainGameSectorSpecialty.PolarIce, "North Polar Cap");
            var notes = new System.Text.StringBuilder();
            var goals = new System.Text.StringBuilder();
            var fails = new Dictionary<string, List<int>>();
            void Fail(string k, int shift) { if (!fails.TryGetValue(k, out var l)) fails[k] = l = new List<int>(); l.Add(shift); }
            int shifts = 0, minSat = 100, minRations = int.MaxValue, minAir = int.MaxValue;
            while (!c.LivingPlanetWon && shifts < 320 && !c.ContractCancelled)
            {
                UnassistedShift(c, highlands, polar, notes, shifts + 1);
                int g = c.TerraformMilestone;
                var log = c.EndWeek();
                shifts++;
                foreach (var line in log)
                {
                    if (line.StartsWith("AIR CRITICAL")) Fail("air critical", shifts);
                    else if (line.StartsWith("Food short")) Fail("food short", shifts);
                    else if (line.Contains("thirsty") || line.Contains("Water short")) Fail("water short", shifts);
                    else if (line.StartsWith("Colonists stopped")) Fail("crew stopped (mood)", shifts);
                    else if (line.Contains("starved for ice")) Fail("processor starved for ice", shifts);
                    else if (line.Contains("out of food and stopped")) Fail("outpost out of food", shifts);
                    else if (line.Contains("colony ship came")) Fail("colony ship turned away", shifts);
                }
                minSat = System.Math.Min(minSat, c.Satisfaction);
                minRations = System.Math.Min(minRations, c.Rations);
                minAir = System.Math.Min(minAir, c.Oxygen);
                if (c.TerraformMilestone > g)
                    goals.AppendLine($"week {shifts}: {MainGameWorksData.Goals[g].Title} — {c.TerraformMetersLine()} · Materials {c.GetStock(MainGameResourceId.Minerals)}");
                while (c.HasPendingUpgradeJuncture) c.AcknowledgeUpgradeJuncture();
            }
            int iceLeft = 0;
            foreach (var t in c.Board.Tiles) if (t.Feature == MainGameFeature.Ice) iceLeft += t.DepositLeft;
            var report = new System.Text.StringBuilder();
            report.AppendLine($"{(c.LivingPlanetWon ? "WON" : "NOT WON")} after {shifts} weeks at goal {c.TerraformMilestone}/{MainGameWorksData.Goals.Length}: {c.TerraformMetersLine()}");
            report.AppendLine($"People {c.PopulationTotal} (settlers {c.SettlersLanded}, born {c.BornOnMars}, retired {c.Retirements}); min satisfaction {minSat}; min rations {minRations}; min air {minAir}; Materials {c.GetStock(MainGameResourceId.Minerals)}; mine left {mineLeft[0]}; ice left {iceLeft}");
            report.AppendLine($"Buildings: GH {c.CountFinished(MainGameBuildingId.Greenhouse)}, Hab {c.CountFinished(MainGameBuildingId.Habitat)}, Proc {c.CountFinished(MainGameBuildingId.Oxygen)}, Aq {c.CountFinished(MainGameBuildingId.Aquifer)}, Commons {c.CountFinished(MainGameBuildingId.Commons)}");
            foreach (var kv in fails) report.AppendLine($"FAIL POINT {kv.Key}: {kv.Value.Count} weeks, first at {kv.Value[0]}" + (kv.Value.Count > 1 ? $", last at {kv.Value[kv.Value.Count - 1]}" : ""));
            report.AppendLine("GOALS\n" + goals);
            report.AppendLine("BUILDS\n" + notes);
            LastUnassistedReport = report.ToString();
            UnityEngine.Debug.Log("[Unassisted] " + LastUnassistedReport);
            Assert.IsFalse(c.ContractCancelled, c.ContractMessage);
            Assert.IsTrue(c.LivingPlanetWon, LastUnassistedReport);
            Assert.That(shifts, Is.InRange(90, 240), LastUnassistedReport);
        }

        // ── PK item 25 step (a): Regolith Processor (APPROVED 2026-12-04, Brian t9u) ──

        [Test]
        public void RegolithProcessor_Data_CostsFourteenNeedsPowerTwoShifts()
        {
            var info = MainGameData.Get(MainGameBuildingId.RegolithProcessor);
            Assert.AreEqual("Regolith Processor", info.DisplayName);
            Assert.AreEqual(2, info.BuildWeeks);
            Assert.IsTrue(info.NeedsPower);
            Assert.AreEqual(14, MainGameData.MineralCost(MainGameBuildingId.RegolithProcessor));
            Assert.AreEqual(3, MainGameData.RegolithProcessorMaterialsPerWeek);
            Assert.AreEqual(1, MainGameData.RegolithProcessorIronPerWeek);
        }

        [Test]
        public void RegolithProcessor_StaffedAndPowered_YieldsMaterialsAndIronEachShift()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugPlaceComplete(5, MainGameBuildingId.RegolithProcessor);
            int mats = c.GetStock(MainGameResourceId.Minerals);
            int iron = c.GetStock(MainGameResourceId.Iron);
            c.EndWeek();
            Assert.AreEqual(mats + MainGameData.RegolithProcessorMaterialsPerWeek, c.GetStock(MainGameResourceId.Minerals));
            Assert.AreEqual(iron + MainGameData.RegolithProcessorIronPerWeek, c.GetStock(MainGameResourceId.Iron));
            Assert.AreEqual(MainGameData.RegolithProcessorMaterialsPerWeek, c.RegolithMaterialsThisWeek);
            Assert.IsTrue(c.Roster.Exists(o => o.State == ColonistState.Operating && o.JobTile == 5
                && (o.Has(ColonistTrait.Hauler) || o.Has(ColonistTrait.Generalist))));
            c.EndWeek();
            Assert.AreEqual(mats + 2 * MainGameData.RegolithProcessorMaterialsPerWeek, c.GetStock(MainGameResourceId.Minerals));
        }

        [Test]
        public void RegolithProcessor_NoHaulerOrGeneralist_MakesNothing()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRoster(new[] { ("Builder A", ColonistTrait.Builder), ("Builder B", ColonistTrait.Builder) });
            c.DebugPlaceComplete(5, MainGameBuildingId.RegolithProcessor);
            int mats = c.GetStock(MainGameResourceId.Minerals);
            c.EndWeek();
            Assert.AreEqual(mats, c.GetStock(MainGameResourceId.Minerals));
            Assert.AreEqual(0, c.RegolithMaterialsThisWeek);
        }

        [Test]
        public void RegolithProcessor_DarkInDustStormWithoutWindmill()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugForceStorm(true);
            c.DebugPlaceComplete(5, MainGameBuildingId.RegolithProcessor);
            int mats = c.GetStock(MainGameResourceId.Minerals);
            c.EndWeek();
            Assert.AreEqual(mats, c.GetStock(MainGameResourceId.Minerals));
        }

        [Test]
        public void RegolithProcessor_ComesFromResearch_NotStepThree_OldSavesWithItKeepIt()
        {
            // PK 26: no more step-3 grant.
            var c = MainGameColony.CreateLanding();
            Assert.IsFalse(c.Unlocked.Contains(MainGameBuildingId.RegolithProcessor));
            var snap = c.CaptureSnapshot(null);
            snap.unlocked.Add((int)MainGameBuildingId.Greenhouse);
            var loaded = MainGameColony.CreateLanding();
            loaded.ApplySnapshot(snap, t => t.index);
            Assert.IsFalse(loaded.Unlocked.Contains(MainGameBuildingId.RegolithProcessor), "step-3 saves research it now");
            // A PK 25 (a) save that already had the card gets the node (and the Science Lab node before it).
            var snap2 = MainGameColony.CreateLanding().CaptureSnapshot(null);
            snap2.unlocked.Add((int)MainGameBuildingId.RegolithProcessor);
            var old = MainGameColony.CreateLanding();
            old.ApplySnapshot(snap2, t => t.index);
            Assert.IsTrue(old.Unlocked.Contains(MainGameBuildingId.RegolithProcessor));
            Assert.IsTrue(old.Research.IsUnlocked(MainGameResearchId.RegolithProcessing));
            Assert.IsTrue(old.Research.IsUnlocked(MainGameResearchId.ScienceLab));
        }

        [Test]
        public void RegolithProcessor_CardMapsToBuilding_NotAMine()
        {
            var card = Resources.Load<GameDevTV.RTS.Player.UnlockBuildingCardSO>("Cards/RegolithProcessorCard");
            Assert.IsNotNull(card);
            Assert.IsTrue(MainGameCardMap.TryGetMainGameId(card, out var id) && id == MainGameBuildingId.RegolithProcessor);
            Assert.IsFalse(GameDevTV.RTS.Environment.BuildingSiteRegistry.IsMineBuilding(card.buildingToUnlock));
            Assert.AreEqual(14, MainGameCardMap.MineralCost(card));
        }

        // ── PK 25 step (b): no gas on Mars, CO2 Collector ──

        [Test]
        public void MarsResources_NoGasDepositTypes_AnyCampFlavorOrExtraIndex()
        {
            var was = MainGameCampFlavor.Current;
            try
            {
                var extra = typeof(MainGameSectorDepositBootstrap).GetMethod("ExtraNodeType",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                Assert.IsNotNull(extra);
                foreach (MainGameSectorSpecialty sp in System.Enum.GetValues(typeof(MainGameSectorSpecialty)))
                {
                    MainGameCampFlavor.Current = sp;
                    for (int i = 0; i < 12; i++)
                    {
                        var home = (GameDevTV.RTS.Environment.SectorNode.NodeType)extra.Invoke(null, new object[] { i });
                        Assert.AreNotEqual(GameDevTV.RTS.Environment.SectorNode.NodeType.Gas, MainGameCampFlavor.PickExtraType(i, home), $"{sp} #{i}");
                    }
                }
                Assert.AreEqual(GameDevTV.RTS.Environment.SectorNode.NodeType.Regolith,
                    MainGameMarsResources.RealType(GameDevTV.RTS.Environment.SectorNode.NodeType.Gas));
            }
            finally { MainGameCampFlavor.Current = was; }
        }

        [Test]
        public void MarsResources_GasNeverBecomesKnown_SoNoGasWellCard()
        {
            var c = MainGameColony.CreateLanding();
            c.MarkResourceKnown(MainGameResourceId.Gas);
            c.MarkResourceKnown(MainGameResourceId.Iron);
            Assert.IsFalse(c.KnowsResource(MainGameResourceId.Gas));
            Assert.IsTrue(c.KnowsResource(MainGameResourceId.Iron));
        }

        [Test]
        public void Co2Collector_Data_CostsTwelveNeedsPowerTwoShifts_NotFromStepThree()
        {
            var info = MainGameData.Get(MainGameBuildingId.Co2Collector);
            Assert.AreEqual("CO2 Collector", info.DisplayName);
            Assert.AreEqual(2, info.BuildWeeks);
            Assert.IsTrue(info.NeedsPower);
            Assert.AreEqual(12, MainGameData.MineralCost(MainGameBuildingId.Co2Collector));
            // Brian t14u: no CO2 building until the Sabatier Plant that needs it.
            var snap = MainGameColony.CreateLanding().CaptureSnapshot(null);
            snap.unlocked.Add((int)MainGameBuildingId.Greenhouse);
            var loaded = MainGameColony.CreateLanding();
            loaded.ApplySnapshot(snap, t => t.index);
            Assert.IsFalse(loaded.Unlocked.Contains(MainGameBuildingId.Co2Collector));
        }

        [Test]
        public void Co2Collector_StaffedAndPowered_GathersCo2_MoreAtPolarCamp()
        {
            var was = MainGameCampFlavor.Current;
            try
            {
                MainGameCampFlavor.Current = MainGameSectorSpecialty.HomeCamp;
                var c = MainGameColony.CreateLanding();
                c.DebugSetRoster(new[] { ("Eng", ColonistTrait.Engineer), ("Gen", ColonistTrait.Generalist), ("Bld", ColonistTrait.Builder) });
                c.DebugPlaceComplete(5, MainGameBuildingId.Co2Collector);
                int mats = c.GetStock(MainGameResourceId.Minerals);
                c.EndWeek();
                Assert.AreEqual(MainGameData.Co2CollectorPerWeek, c.GetStock(MainGameResourceId.Co2));
                Assert.AreEqual(MainGameData.Co2CollectorPerWeek, c.Co2CollectedThisWeek);
                Assert.AreEqual(mats, c.GetStock(MainGameResourceId.Minerals), "CO2 is its own stock, not Materials");
                MainGameCampFlavor.Current = MainGameSectorSpecialty.PolarIce;
                c.EndWeek();
                Assert.AreEqual(2 * MainGameData.Co2CollectorPerWeek + MainGameData.Co2CollectorPolarBonus, c.GetStock(MainGameResourceId.Co2));
            }
            finally { MainGameCampFlavor.Current = was; }
        }

        // PK 26 ice pass: ice only where Mars really has it.
        [Test]
        public void IcePolicy_EquatorAndTharsisHaveNoIce_OthersDo()
        {
            Assert.IsFalse(MainGameCampFlavor.HasNearSurfaceIce(MainGameSectorSpecialty.WarmEquator));
            Assert.IsFalse(MainGameCampFlavor.HasNearSurfaceIce(MainGameSectorSpecialty.MineralHighlands));
            Assert.IsTrue(MainGameCampFlavor.HasNearSurfaceIce(MainGameSectorSpecialty.HomeCamp), "the landing site keeps buried ice");
            Assert.IsTrue(MainGameCampFlavor.HasNearSurfaceIce(MainGameSectorSpecialty.PolarIce));
            Assert.IsTrue(MainGameCampFlavor.HasNearSurfaceIce(MainGameSectorSpecialty.LowlandBasin));
            Assert.AreEqual(0, MainGameCampFlavor.LocalIceFeatureBudget(MainGameSectorSpecialty.WarmEquator, 3));
            Assert.AreEqual(0, MainGameCampFlavor.LocalIceFeatureBudget(MainGameSectorSpecialty.MineralHighlands, 4));
            Assert.AreEqual(3, MainGameCampFlavor.LocalIceFeatureBudget(MainGameSectorSpecialty.HomeCamp, 3));
            Assert.AreEqual(4, MainGameCampFlavor.LocalIceFeatureBudget(MainGameSectorSpecialty.PolarIce, 4));
            Assert.AreEqual(2, MainGameCampFlavor.LocalIceFeatureBudget(MainGameSectorSpecialty.LowlandBasin, 4));
        }

        [Test]
        public void IcePolicy_LocalGeologyFeatures_FollowCampLatitude()
        {
            var was = MainGameCampFlavor.Current;
            try
            {
                var pending = new System.Collections.Generic.List<(Vector2Int coord, Vector3 center, bool isFirst)>();
                for (int i = 0; i < 16; i++)
                    pending.Add((new Vector2Int(i % 4, i / 4), new Vector3((i % 4) * 10f, 0f, (i / 4) * 10f), i == 0));
                int Ice(System.Collections.Generic.List<GameDevTV.RTS.Environment.SectorManager.SectorFeature> f)
                {
                    int n = 0;
                    foreach (var x in f)
                        if (x == GameDevTV.RTS.Environment.SectorManager.SectorFeature.Glacier
                            || x == GameDevTV.RTS.Environment.SectorManager.SectorFeature.WaterDeposit) n++;
                    return n;
                }
                foreach (var dry in new[] { MainGameSectorSpecialty.WarmEquator, MainGameSectorSpecialty.MineralHighlands })
                {
                    MainGameCampFlavor.Current = dry;
                    Assert.AreEqual(0, Ice(GameDevTV.RTS.Environment.SectorManager.BuildPolarBiasedSectorFeatures(pending)), $"{dry} has no ice features");
                }
                MainGameCampFlavor.Current = MainGameSectorSpecialty.HomeCamp;
                int home = Ice(GameDevTV.RTS.Environment.SectorManager.BuildPolarBiasedSectorFeatures(pending));
                Assert.GreaterOrEqual(home, 2, "landing site keeps its ice");
                MainGameCampFlavor.Current = MainGameSectorSpecialty.PolarIce;
                Assert.AreEqual(home, Ice(GameDevTV.RTS.Environment.SectorManager.BuildPolarBiasedSectorFeatures(pending)), "poles stay ice-rich");
                MainGameCampFlavor.Current = MainGameSectorSpecialty.LowlandBasin;
                Assert.AreEqual(2, Ice(GameDevTV.RTS.Environment.SectorManager.BuildPolarBiasedSectorFeatures(pending)), "Hellas: rim glacier plus buried ice");
            }
            finally { MainGameCampFlavor.Current = was; }
        }

        [Test]
        public void IcePolicy_DryCamp_HidesAquiferFromHandPolicy()
        {
            var c = PlanetReadyColony();
            c.Unlocked.Add(MainGameBuildingId.Aquifer);
            int eq = SectorIndex(MainGameSectorSpecialty.WarmEquator);
            int high = SectorIndex(MainGameSectorSpecialty.MineralHighlands);
            Assert.IsTrue(c.TryFoundCamp(eq));
            Assert.IsTrue(c.TryFoundCamp(high));
            var atEq = Load(c.PrepareCampSwitch(eq, GameOf(c, 512), out _, out _));
            Assert.AreEqual(eq, atEq.ActiveCampIndex);
            Assert.IsFalse(MainGameExplore.CampAllowsIceAquifer(atEq));
            var atHigh = Load(c.PrepareCampSwitch(high, GameOf(c, 513), out _, out _));
            Assert.AreEqual(high, atHigh.ActiveCampIndex);
            Assert.IsFalse(MainGameExplore.CampAllowsIceAquifer(atHigh));
            var home = Load(atHigh.PrepareCampSwitch(0, GameOf(atHigh, 514), out _, out _));
            Assert.AreEqual(0, home.ActiveCampIndex);
            Assert.IsTrue(MainGameExplore.CampAllowsIceAquifer(home));
        }

        [Test]
        public void RoverRecon_RequiresRoverAndFuel_ThenFinishesInTwoShifts()
        {
            var c = NoVehicleColony();
            StringAssert.Contains("rover", c.WhyCannotStartRoverRecon().ToLower());
            c.DebugGiveVehicles(true, false);
            StringAssert.Contains("fuel", c.WhyCannotStartRoverRecon().ToLower());
            c.AddStock(MainGameResourceId.Methane, 20);
            c.AddStock(MainGameResourceId.Oxidizer, 20);
            Assert.IsTrue(c.TryStartRoverRecon());
            Assert.IsTrue(c.RoverReconActive);
            Assert.AreEqual(MainGameExploreData.ReconShifts, c.RoverReconShiftsLeft);
            for (int i = 0; i < MainGameExploreData.ReconShifts; i++) c.EndWeek();
            Assert.IsFalse(c.RoverReconActive);

            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            snap.exploreSaved = true;
            snap.reconShiftsLeft = 1;
            var back = MainGameColony.CreateLanding();
            back.ApplySnapshot(snap, t => t.index);
            Assert.AreEqual(1, back.RoverReconShiftsLeft);
        }

        [Test]
        public void ExploreAnomaly_MeteoriteAndBrineChoices_ChangeStocks()
        {
            var c = PlanetReadyColony();
            int iron0 = c.GetStock(MainGameResourceId.Iron);
            c.DebugForceExploreDilemma(MainGameExploreAnomalyKind.Meteorite);
            c.ResolveExploreDilemma(0);
            Assert.AreEqual(iron0 + 3, c.GetStock(MainGameResourceId.Iron));

            float w0 = c.Water;
            c.DebugForceExploreDilemma(MainGameExploreAnomalyKind.Brine);
            c.ResolveExploreDilemma(0);
            Assert.AreEqual(w0 + 2, c.Water, 1e-4f);

            var pending = MainGameColony.CreateLanding();
            pending.DebugForceExploreDilemma(MainGameExploreAnomalyKind.Meteorite);
            var snap = pending.CaptureSnapshot(i => new Vector2Int(i, 0));
            var back = MainGameColony.CreateLanding();
            back.ApplySnapshot(snap, t => t.index);
            Assert.IsTrue(back.HasPendingExploreDilemma);
            var dile = back.PeekExploreDilemma();
            Assert.AreEqual(MainGameExploreAnomalyKind.Meteorite, dile.Kind);
            Assert.IsFalse(string.IsNullOrEmpty(dile.Speech));
            Assert.IsFalse(string.IsNullOrEmpty(dile.OptionA));
        }

        [Test]
        public void Co2Collector_NoEngineerOrGeneralist_OrDarkInStorm_GathersNothing()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRoster(new[] { ("Builder A", ColonistTrait.Builder), ("Builder B", ColonistTrait.Builder) });
            c.DebugPlaceComplete(5, MainGameBuildingId.Co2Collector);
            c.EndWeek();
            Assert.AreEqual(0, c.GetStock(MainGameResourceId.Co2));
            var d = MainGameColony.CreateLanding();
            d.DebugForceStorm(true);
            d.DebugPlaceComplete(5, MainGameBuildingId.Co2Collector);
            d.EndWeek();
            Assert.AreEqual(0, d.GetStock(MainGameResourceId.Co2));
        }

        [Test]
        public void MarsResources_OldSave_GasStockToMaterials_GasWellsRefunded()
        {
            var c = MainGameColony.CreateLanding();
            var snap = c.CaptureSnapshot(null);
            int mats = c.GetStock(MainGameResourceId.Minerals);
            snap.stocks.RemoveAll(kv => kv.key == (int)MainGameResourceId.Gas);
            snap.stocks.Add(new MainGameIntPair { key = (int)MainGameResourceId.Gas, value = 16 });
            snap.knownResources.Add((int)MainGameResourceId.Gas);
            var loaded = MainGameColony.CreateLanding();
            loaded.ApplySnapshot(snap, t => t.index);
            Assert.AreEqual(0, loaded.GetStock(MainGameResourceId.Gas));
            Assert.AreEqual(mats + 16, loaded.GetStock(MainGameResourceId.Minerals));
            Assert.IsFalse(loaded.KnowsResource(MainGameResourceId.Gas));

            var list = new System.Collections.Generic.List<MainGameWorldBuildingSave>
            {
                new MainGameWorldBuildingSave { definition = "Gas Well", finished = true },
                new MainGameWorldBuildingSave { definition = "Gas Well", finished = false },
                new MainGameWorldBuildingSave { definition = "Solar Array", finished = true },
            };
            int refund = MainGameMarsResources.RemoveGasWells(list, out int removed);
            Assert.AreEqual(2, removed);
            Assert.AreEqual(6 + 9, refund);
            Assert.AreEqual(1, list.Count);
            Assert.AreEqual("Solar Array", list[0].definition);
        }

        [Test]
        public void Co2Collector_CardMapsToBuilding_NotAMine()
        {
            var card = Resources.Load<GameDevTV.RTS.Player.UnlockBuildingCardSO>("Cards/Co2CollectorCard");
            Assert.IsNotNull(card);
            Assert.IsTrue(MainGameCardMap.TryGetMainGameId(card, out var id) && id == MainGameBuildingId.Co2Collector);
            Assert.IsFalse(GameDevTV.RTS.Environment.BuildingSiteRegistry.IsMineBuilding(card.buildingToUnlock));
            Assert.AreEqual(12, MainGameCardMap.MineralCost(card));
        }


        // ── PK item 26: research tree (APPROVED 2026-12-04, Brian t9u/t13u/t14u) ──

        static MainGameColony PastPrologue()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetProgress(4, 30);
            c.SetDistanceFn((a, b) => System.Math.Abs(a - b));
            return c;
        }

        [Test]
        public void ResearchTree_ScienceLab_IsBuiltNotResearched_AndOpensResearch()
        {
            // Brian 2026-12-16 (t690u): the lab card opens after the beds goal with no research; research waits for a finished lab.
            var c = MainGameColony.CreateLanding();
            Assert.IsFalse(c.Unlocked.Contains(MainGameBuildingId.ScienceLab), "landing kit comes first");
            Assert.IsFalse(c.Research.TryBegin(MainGameResearchId.ScienceLab, out _));
            Assert.IsFalse(c.Research.HasLockedProject(), "no Research card before a lab");
            var d = PastPrologue();
            d.EndWeek(); // a tick syncs the step-4 lab card (saves/debug jumps that skipped the step-3 grant)
            Assert.GreaterOrEqual(d.MainGameStep, 4);
            Assert.IsTrue(d.Unlocked.Contains(MainGameBuildingId.ScienceLab), "lab card free after the beds goal");
            Assert.IsFalse(d.Research.TryBegin(MainGameResearchId.ScienceLab, out _), "never researched");
            Assert.IsFalse(d.Research.TryBegin(MainGameResearchId.FasterBuild, out _), "no research before a lab");
            Assert.IsFalse(d.Research.HasLockedProject());
            d.DebugPlaceComplete(8, MainGameBuildingId.ScienceLab);
            Assert.IsTrue(d.Research.HasLockedProject(), "Research card after a finished lab");
            Assert.IsNull(d.Research.WhyCannotBegin(MainGameResearchId.RegolithProcessing), "AnyOf ScienceLab met by a built lab");
            Assert.IsNull(d.Research.WhyCannotBegin(MainGameResearchId.OrbitalScan));
            d.EndWeek();
            Assert.IsTrue(d.Research.IsUnlocked(MainGameResearchId.ScienceLab), "built lab marks the node done");
            Assert.IsFalse(d.Unlocked.Contains(MainGameBuildingId.RegolithProcessor));
        }

        [Test]
        public void OrbitalScanCard_HiddenUntilResearched()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            Assert.IsFalse(c.WantsOrbitalScanCard(), "t690u: no satellite in the opening");
            Assert.AreEqual(2, MainGameResearch.PointsFor(MainGameResearchId.OrbitalScan), "starting value awaiting Brian's review");
            c.Research.Grant(MainGameResearchId.OrbitalScan);
            Assert.AreEqual(c.HasUnrevealedTargets(), c.WantsOrbitalScanCard(), "researched: seats whenever hidden targets are left");
        }

        [Test]
        public void ResearchTree_IsruAndIndustry_NeedPrerequisiteAndAFinishedLab()
        {
            var c = PastPrologue();
            Assert.IsNotNull(c.Research.WhyCannotBegin(MainGameResearchId.RegolithProcessing), "needs Science Lab node");
            Assert.IsNotNull(c.Research.WhyCannotBegin(MainGameResearchId.SmallNuclearReactor), "needs an ISRU node");
            c.Research.Grant(MainGameResearchId.ScienceLab);
            StringAssert.Contains("Science Lab", c.Research.WhyCannotBegin(MainGameResearchId.RegolithProcessing));
            c.DebugPlaceComplete(3, MainGameBuildingId.ScienceLab);
            Assert.IsNull(c.Research.WhyCannotBegin(MainGameResearchId.RegolithProcessing));
            Assert.IsNull(c.Research.WhyCannotBegin(MainGameResearchId.SabatierFuel));
            Assert.IsNotNull(c.Research.WhyCannotBegin(MainGameResearchId.SmallNuclearReactor));
            c.Research.Grant(MainGameResearchId.SabatierFuel);
            Assert.IsNull(c.Research.WhyCannotBegin(MainGameResearchId.SmallNuclearReactor));
        }

        [Test]
        public void ScienceLab_ScientistOnShift_AddsThreeResearchPoints()
        {
            var c = PastPrologue();
            c.DebugSetRoster(new[] { ("Sci", ColonistTrait.Scientist), ("Eng", ColonistTrait.Engineer), ("Gen", ColonistTrait.Generalist) });
            Assert.AreEqual((int)(c.StaffedScientists() * 56f / MainGameData.LabHoursPerResearchPoint), c.ResearchPointsPerShift());
            c.Research.Grant(MainGameResearchId.ScienceLab);
            c.DebugPlaceComplete(3, MainGameBuildingId.ScienceLab);
            Assert.AreEqual(0, c.StaffedScientists(), "Part C: an empty lab makes no research");
            Assert.IsTrue(c.Research.TryBegin(MainGameResearchId.RegolithProcessing, out var why), why);
            c.EndWeek(); // first shift: field bench + empty lab; a Scientist takes the lab for the next shift
            Assert.IsTrue(c.Roster.Exists(o => o.State == ColonistState.Operating && o.JobTile == 3 && o.Has(ColonistTrait.Scientist)));
            Assert.AreEqual((int)(c.StaffedScientists() * 56f / MainGameData.LabHoursPerResearchPoint), c.ResearchPointsPerShift());
            c.EndWeek(); // 2 + 4 = 6 points = done
            Assert.IsTrue(c.Research.IsUnlocked(MainGameResearchId.RegolithProcessing));
            Assert.IsTrue(c.Unlocked.Contains(MainGameBuildingId.RegolithProcessor));
            Assert.Greater(c.ResearchPointsLastShift, 0);
        }

        [Test]
        public void SabatierFuel_UnlocksTheSabatierPlantAndCo2CollectorTogether()
        {
            Assert.AreEqual(MainGameResearchId.SabatierFuel, MainGameTechTree.NodeFor(MainGameBuildingId.SabatierPlant));
            Assert.AreEqual(MainGameResearchId.SabatierFuel, MainGameTechTree.NodeFor(MainGameBuildingId.Co2Collector));
            var c = PastPrologue();
            c.Research.Grant(MainGameResearchId.ScienceLab);
            c.DebugPlaceComplete(3, MainGameBuildingId.ScienceLab);
            Assert.IsTrue(c.Research.TryBegin(MainGameResearchId.SabatierFuel, out var why), why);
            Assert.IsFalse(c.Unlocked.Contains(MainGameBuildingId.Co2Collector));
            for (int i = 0; i < 8 && !c.Research.IsUnlocked(MainGameResearchId.SabatierFuel); i++) c.EndWeek();
            Assert.IsTrue(c.Unlocked.Contains(MainGameBuildingId.SabatierPlant));
            Assert.IsTrue(c.Unlocked.Contains(MainGameBuildingId.Co2Collector));
        }

        [Test]
        public void OldSave_WithBuiltCo2Collector_KeepsItWorking_ButNoNewCard()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetRoster(new[] { ("Eng", ColonistTrait.Engineer), ("Gen", ColonistTrait.Generalist) });
            c.DebugPlaceComplete(5, MainGameBuildingId.Co2Collector);
            var snap = c.CaptureSnapshot(null);
            snap.unlocked.Add((int)MainGameBuildingId.Co2Collector);
            var loaded = MainGameColony.CreateLanding();
            loaded.ApplySnapshot(snap, t => t.index);
            Assert.IsFalse(loaded.Unlocked.Contains(MainGameBuildingId.Co2Collector), "no new collectors before Sabatier Fuel");
            Assert.IsFalse(loaded.Research.IsUnlocked(MainGameResearchId.SabatierFuel));
            Assert.AreEqual(MainGameBuildingId.Co2Collector, loaded.Board.At(5).Building);
            loaded.EndWeek();
            Assert.Greater(loaded.GetStock(MainGameResourceId.Co2), 0, "the built collector still runs");
        }

        [Test]
        public void SabatierPlant_TurnsCo2AndSpareIceIntoMethaneAndOxygenFuel_LeavesAirIce()
        {
            var c = PastPrologue();
            c.DebugSetRoster(new[] { ("Eng", ColonistTrait.Engineer), ("Gen", ColonistTrait.Generalist), ("Bld", ColonistTrait.Builder) });
            c.DebugPlaceComplete(5, MainGameBuildingId.SabatierPlant);
            c.AddStock(MainGameResourceId.Co2, 10);
            c.DebugSetWater(200);
            c.DebugSetIce(20);
            int air = c.Oxygen;
            c.EndWeek();
            Assert.AreEqual(10 - MainGameData.SabatierCo2PerWeek, c.GetStock(MainGameResourceId.Co2));
            Assert.AreEqual(MainGameData.SabatierMethanePerWeek, c.GetStock(MainGameResourceId.Methane));
            Assert.AreEqual(MainGameData.SabatierOxidizerPerWeek, c.GetStock(MainGameResourceId.Oxidizer));
            Assert.AreEqual(MainGameData.SabatierMethanePerWeek, c.MethaneMadeThisWeek);
            Assert.AreEqual(20 - MainGameData.SabatierIcePerWeek, c.IceStock);
            // No spare ice: it waits instead of taking the air's ice.
            var d = PastPrologue();
            d.DebugSetRoster(new[] { ("Eng", ColonistTrait.Engineer), ("Gen", ColonistTrait.Generalist), ("Eng2", ColonistTrait.Engineer) });
            d.DebugPlaceComplete(4, MainGameBuildingId.Oxygen);
            d.DebugPlaceComplete(5, MainGameBuildingId.SabatierPlant);
            d.AddStock(MainGameResourceId.Co2, 10);
            d.DebugSetWater(200);
            d.DebugSetIce(9);
            d.EndWeek();
            Assert.AreEqual(0, d.GetStock(MainGameResourceId.Methane), "4 ice to the processor this week, 4 kept for its next");
            Assert.AreEqual(10, d.GetStock(MainGameResourceId.Co2));
        }

        [Test]
        public void SmallNuclearReactor_KeepsAProcessorRunningInADustStorm()
        {
            var info = MainGameData.Get(MainGameBuildingId.SmallReactor);
            Assert.Greater(info.PowerOutput, 0);
            Assert.IsFalse(info.NeedsPower);
            var c = PastPrologue();
            c.DebugForceStorm(true);
            c.DebugPlaceComplete(6, MainGameBuildingId.SmallReactor);
            c.DebugPlaceComplete(5, MainGameBuildingId.RegolithProcessor);
            Assert.IsTrue(c.IsPowered(5));
            int mats = c.GetStock(MainGameResourceId.Minerals);
            c.EndWeek();
            Assert.AreEqual(mats + MainGameData.RegolithProcessorMaterialsPerWeek, c.GetStock(MainGameResourceId.Minerals));
        }

        [Test]
        public void ResearchTree_NewBuildingCards_MapToTheirBuildings()
        {
            foreach (var (path, id) in new[] { ("Cards/ScienceLabCard", MainGameBuildingId.ScienceLab),
                ("Cards/SabatierPlantCard", MainGameBuildingId.SabatierPlant), ("Cards/SmallReactorCard", MainGameBuildingId.SmallReactor) })
            {
                var card = Resources.Load<GameDevTV.RTS.Player.UnlockBuildingCardSO>(path);
                Assert.IsNotNull(card, path);
                Assert.IsTrue(MainGameCardMap.TryGetMainGameId(card, out var got) && got == id, path);
                Assert.AreEqual(MainGameData.MineralCost(id), MainGameCardMap.MineralCost(card), path);
            }
        }

        [Test]
        public void ResearchTree_OldSave_KeepsSurveyCostAndLegacyProjects()
        {
            var r = new MainGameResearch();
            float before = r.SurveyOverageDaysPerHex();
            r.Grant(MainGameResearchId.ScienceLab);
            r.Grant(MainGameResearchId.RegolithProcessing);
            Assert.AreEqual(before, r.SurveyOverageDaysPerHex(), 1e-5, "new nodes do not change survey costs");
            Assert.IsNull(r.WhyCannotBegin(MainGameResearchId.FasterBuild), "the four original projects still start anytime");
        }

        // ── PK Card disasters: per-card hazards (Brian t19u/t20u, built on t21u "Go") ──────────────

        static System.Func<double> Rolls(params double[] values)
        {
            int i = 0;
            return () => i < values.Length ? values[i++] : 0.99;
        }

        static MainGameColony HazardColony()
        {
            var c = NoVehicleColony();
            c.HazardsEnabled = true;
            return c;
        }

        [Test]
        public void Hazards_Table_MapsEachCardTypeToItsHazard()
        {
            var regolith = MainGameHazardData.RiskForBuilding(MainGameBuildingId.RegolithProcessor, 0);
            Assert.AreEqual(MainGameRiskCategory.Mining, regolith.Category);
            Assert.AreEqual(MainGameHazard.CaveIn, regolith.Hazard);
            Assert.AreEqual(0.06f, regolith.Chance, 1e-5f);
            Assert.IsFalse(regolith.Strong);
            Assert.AreEqual(MainGameHazard.CaveIn, MainGameHazardData.RiskForMine(0).Hazard);
            Assert.AreEqual(MainGameHazard.MethaneFire, MainGameHazardData.RiskForBuilding(MainGameBuildingId.SabatierPlant, 0).Hazard);
            Assert.AreEqual(MainGameHazard.PressureBlowout, MainGameHazardData.RiskForBuilding(MainGameBuildingId.Co2Collector, 0).Hazard);
            Assert.AreEqual(MainGameHazard.PressureLeak, MainGameHazardData.RiskForBuilding(MainGameBuildingId.Habitat, 0).Hazard);
            Assert.AreEqual(MainGameHazard.CropWilt, MainGameHazardData.RiskForBuilding(MainGameBuildingId.Greenhouse, 0).Hazard);
            Assert.AreEqual(MainGameHazard.PowerOutage, MainGameHazardData.RiskForBuilding(MainGameBuildingId.Solar, 0).Hazard);
            Assert.AreEqual(MainGameHazard.EquipmentBreakdown, MainGameHazardData.RiskForBuilding(MainGameBuildingId.ScienceLab, 0).Hazard);
            var reactor = MainGameHazardData.RiskForBuilding(MainGameBuildingId.SmallReactor, 0);
            Assert.AreEqual(MainGameHazard.CoolantFault, reactor.Hazard);
            Assert.IsTrue(reactor.Strong, "the reactor is a strong card: its fault is announced ahead");
            var comet = MainGameHazardData.RiskForProject(MainGamePlanetProject.CometImport);
            Assert.AreEqual(MainGameHazard.MeteoriteImpact, comet.Hazard);
            Assert.IsTrue(comet.Strong);
            // Everyday cards stay small.
            foreach (MainGameBuildingId id in System.Enum.GetValues(typeof(MainGameBuildingId)))
                if (!MainGameHazardData.BuildingIsStrong(id))
                    Assert.LessOrEqual(MainGameHazardData.BaseChance(id), 0.06f, id.ToString());
        }

        [Test]
        public void Hazards_Rarity_ScalesTheChance_AndRareCardsAreStrong()
        {
            Assert.AreEqual(0.06f, MainGameHazardData.RiskForBuilding(MainGameBuildingId.RegolithProcessor, 0).Chance, 1e-5f);
            Assert.AreEqual(0.072f, MainGameHazardData.RiskForBuilding(MainGameBuildingId.RegolithProcessor, 1).Chance, 1e-5f);
            var rare = MainGameHazardData.RiskForBuilding(MainGameBuildingId.RegolithProcessor, 2);
            Assert.AreEqual(0.09f, rare.Chance, 1e-5f);
            Assert.IsTrue(rare.Strong);
            Assert.AreEqual(0.105f, MainGameHazardData.RiskForBuilding(MainGameBuildingId.RegolithProcessor, 3).Chance, 1e-5f);
            Assert.LessOrEqual(MainGameHazardData.RiskForBuilding(MainGameBuildingId.SmallReactor, 3).Chance, MainGameHazardData.MaxChance);
        }

        [Test]
        public void Hazards_NoneBeforeThePrologueIsComplete_NorWhenDisabled()
        {
            var early = MainGameColony.CreateLanding();
            early.HazardsEnabled = true;
            early.DebugSetHazardRoll(() => 0.0);
            Assert.AreEqual("", early.RollCardRisk(MainGameBuildingId.RegolithProcessor, 0, "Regolith Processor"));
            Assert.AreEqual("", early.CardRiskText(MainGameBuildingId.RegolithProcessor));
            var off = NoVehicleColony(); // EditMode default: hazards off so older tests stay deterministic
            off.DebugSetHazardRoll(() => 0.0);
            Assert.AreEqual("", off.RollCardRisk(MainGameBuildingId.RegolithProcessor, 0, "Regolith Processor"));
            Assert.AreEqual(0, off.HazardTotal);
        }

        [Test]
        public void Hazards_RiskTextShownBeforePlay()
        {
            var c = HazardColony();
            StringAssert.Contains("6% cave-in", c.CardRiskText(MainGameBuildingId.RegolithProcessor));
            StringAssert.Contains("natural hazards", c.CardRiskText(MainGameBuildingId.RegolithProcessor));
            StringAssert.Contains("announced 21 days ahead", c.ProjectRiskText(MainGamePlanetProject.CometImport));
            int high = SectorIndex(MainGameSectorSpecialty.MineralHighlands);
            StringAssert.Contains("stranded crew", c.TripRiskText(high, false));
        }

        [Test]
        public void Hazards_CaveIn_BreaksTheMine_AndAnEngineerOrBuilderRepairsItOverShifts()
        {
            var c = HazardColony();
            int tile = FreeTile(c);
            c.DebugPlaceComplete(tile, MainGameBuildingId.RegolithProcessor);
            c.DebugSetHazardRoll(Rolls(0.0, 0.0, 0.99)); // card hits, first target, no natural hazard
            string note = c.RollCardRisk(MainGameBuildingId.RegolithProcessor, 0, "Regolith Processor");
            StringAssert.Contains("Cave-in", note);
            var t = c.Board.At(tile);
            Assert.IsTrue(t.Broken);
            Assert.AreEqual(MainGameHazardData.CaveInRepair, t.RepairLeft);
            Assert.AreEqual(0, c.CountFinished(MainGameBuildingId.RegolithProcessor), "offline until repaired");
            Assert.AreEqual(1, c.HazardCount(MainGameHazard.CaveIn));
            var crew = c.CrewAt(tile, ColonistState.Building);
            Assert.That(crew.Count, Is.InRange(1, MainGameData.MaxRepairCrew), "1-2 free Engineers or Builders take the repair");
            Assert.IsTrue((crew[0].Traits & (ColonistTrait.Engineer | ColonistTrait.Builder)) != 0);
            crew[0].Skill = MainGameData.ColonistSkillTrained;
            StringAssert.Contains("Regolith Processor offline (cave-in)", c.StatsText());
            c.DebugSetHazardRoll(() => 0.99);
            c.EndWeek();
            Assert.Less(t.RepairLeft, MainGameHazardData.CaveInRepair, "Part C: crew-hours come off each shift");
            int shifts = 1;
            while (t.Broken && shifts < 8) { c.EndWeek(); while (c.HasPendingUpgradeJuncture) c.AcknowledgeUpgradeJuncture(); shifts++; }
            Assert.IsFalse(t.Broken, "repaired");
            Assert.LessOrEqual(shifts, MainGameHazardData.CaveInRepair + 1);
            Assert.AreEqual(MainGameBuildingId.RegolithProcessor, t.Building, "nothing is lost for good");
            Assert.IsFalse(c.ContractCancelled);
        }

        [Test]
        public void Hazards_VeteranRepairCrew_FixesTwiceAsFast()
        {
            var c = HazardColony();
            int tile = FreeTile(c);
            c.DebugPlaceComplete(tile, MainGameBuildingId.Habitat);
            c.DebugSetHazardRoll(() => 0.0);
            c.DebugStrikeHazard(MainGameHazard.PressureLeak);
            var t = c.Board.At(tile);
            Assert.IsTrue(t.Broken);
            Assert.AreEqual(MainGameHazardData.DefaultRepair, t.RepairLeft);
            var crew = c.CrewAt(tile, ColonistState.Building);
            Assert.That(crew.Count, Is.InRange(1, MainGameData.MaxRepairCrew));
            crew[0].Skill = MainGameData.ColonistSkillVeteran;
            c.DebugSetHazardRoll(() => 0.99);
            c.EndWeek();
            Assert.IsFalse(t.Broken, "a Veteran repairs 2 weeks of damage in one");
        }

        [Test]
        public void Hazards_StrongCard_AnnouncesAnImpendingDisaster_ThenItStrikes()
        {
            var c = HazardColony();
            int tile = FreeTile(c);
            c.DebugPlaceComplete(tile, MainGameBuildingId.Habitat);
            c.DebugSetHazardRoll(Rolls(0.0, 0.99)); // the project's risk hits, no natural hazard
            string note = c.RollProjectRisk(MainGamePlanetProject.CometImport);
            StringAssert.Contains("Impending meteorite impact", note);
            Assert.AreEqual(1, c.ImpendingHazards.Count);
            Assert.AreEqual(MainGameHazardData.ImpendingLeadShifts, c.ImpendingHazards[0].ShiftsLeft);
            Assert.IsFalse(c.Board.At(tile).Broken, "nothing breaks yet");
            StringAssert.Contains("Impending meteorite impact in 21 days", c.StatsText());
            bool voiced = false;
            foreach (var k in c.ForecastComplaints()) if (k.Key.StartsWith("impending")) voiced = true;
            Assert.IsTrue(voiced, "a colonist voices the coming hazard");
            c.DebugSetHazardRoll(() => 0.0);
            c.DebugTickHazards(new List<string>());
            c.DebugTickHazards(new List<string>());
            Assert.AreEqual(1, c.ImpendingHazards.Count);
            var log = new List<string>();
            c.DebugTickHazards(log);
            Assert.AreEqual(0, c.ImpendingHazards.Count);
            Assert.AreEqual(1, c.HazardCount(MainGameHazard.MeteoriteImpact));
            Assert.IsTrue(c.Board.At(tile).Broken, "the meteorite hit a building");
            StringAssert.Contains("Meteorite impact", string.Join(" ", log));
        }

        [Test]
        public void Hazards_VehicleBreakdown_RoadsHalveIt_AndTheRoverIsOutOfServiceUntilRepaired()
        {
            var c = HazardColony();
            c.DebugGiveVehicles(true, false);
            int high = SectorIndex(MainGameSectorSpecialty.MineralHighlands);
            Assert.AreEqual(MainGameHazardData.RoverTripChance, c.TripRisk(high, false).Chance, 1e-5f);
            c.Research.Grant(MainGameResearchId.SinteredRoads);
            Assert.AreEqual(MainGameHazardData.RoverTripChance * 0.5f, c.TripRisk(high, false).Chance, 1e-5f, "Sintered Roads halve vehicle breakdowns");
            c.DebugSetHazardRoll(() => 0.0);
            StringAssert.Contains("Vehicle breakdown", c.RollTripRisk(high, true));
            Assert.AreEqual(MainGameHazardData.DefaultRepair / MainGameData.QuickRepairCrewHours, c.RoverRepairShifts, "vehicle repairs stay in weeks");
            c.AddStock(MainGameResourceId.Methane, 50);
            c.AddStock(MainGameResourceId.Oxidizer, 50);
            StringAssert.Contains("under repair", c.WhyNoTrip(high, false));
            c.DebugTickHazards(null);
            c.DebugTickHazards(null);
            Assert.AreEqual(0, c.RoverRepairShifts);
            Assert.AreEqual("", c.WhyNoTrip(high, false));
        }

        [Test]
        public void Hazards_RadiationStorm_PausesConstructionForAShift()
        {
            var c = HazardColony();
            var site = new MainGameSite { Tile = FreeTile(c), Id = MainGameBuildingId.Solar, WeeksDone = 0, WeeksTotal = 3, Order = 99 };
            c.Board.Sites.Add(site);
            c.DebugStrikeHazard(MainGameHazard.SolarRadiationStorm);
            Assert.AreEqual(1, c.HazardPauseShifts);
            c.DebugSetHazardRoll(() => 0.99);
            var log = c.EndWeek();
            Assert.AreEqual(0, site.WeeksDone, "no construction during the storm");
            StringAssert.Contains("sheltering", string.Join(" ", log));
            Assert.AreEqual(0, c.HazardPauseShifts, "the storm lifts after one week");
        }

        [Test]
        public void Hazards_SaveLoad_KeepsRepairsImpendingAndVehicleRepairs()
        {
            var c = HazardColony();
            c.DebugGiveVehicles(true, true);
            int tile = FreeTile(c);
            c.DebugPlaceComplete(tile, MainGameBuildingId.Greenhouse);
            c.DebugSetHazardRoll(() => 0.0);
            c.DebugStrikeHazard(MainGameHazard.CropWilt);
            c.RollProjectRisk(MainGamePlanetProject.MagneticShield);
            int high = SectorIndex(MainGameSectorSpecialty.MineralHighlands);
            c.RollTripRisk(high, true);
            var snap = JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(c.CaptureSnapshot(null)));
            var d = MainGameColony.CreateLanding();
            d.ApplySnapshot(snap, null);
            Assert.IsTrue(d.Board.At(tile).Broken);
            Assert.AreEqual(c.Board.At(tile).RepairLeft, d.Board.At(tile).RepairLeft);
            Assert.AreEqual((int)MainGameHazard.CropWilt, d.Board.At(tile).BrokenBy);
            Assert.AreEqual(c.ImpendingHazards.Count, d.ImpendingHazards.Count);
            Assert.AreEqual(MainGameHazard.EquipmentBreakdown, d.ImpendingHazards[0].Kind);
            Assert.AreEqual(c.RoverRepairShifts, d.RoverRepairShifts);
            Assert.AreEqual(c.HazardTotal, d.HazardTotal);
            Assert.AreEqual(1, d.HazardCount(MainGameHazard.CropWilt));
        }

        // ── Stacking risk (Brian t22s1) ───────────────────────────────────────────

        [Test]
        public void Hazards_Stacking_RepeatedPlaysRaiseTheChance_AndOtherCategoriesAreUnaffected()
        {
            var c = HazardColony();
            c.DebugSetHazardRoll(() => 0.99);
            Assert.AreEqual(MainGameHazardData.MiningChance, c.BuildingRisk(MainGameBuildingId.RegolithProcessor, 0).Chance, 1e-5f);
            c.RollCardRisk(MainGameBuildingId.RegolithProcessor, 0, "Regolith Processor");
            Assert.AreEqual(1, c.StrainOf(MainGameRiskCategory.Mining));
            Assert.AreEqual(MainGameHazardData.MiningChance * 1.5f, c.BuildingRisk(MainGameBuildingId.RegolithProcessor, 0).Chance, 1e-5f, "6% -> 9%");
            c.RollCardRisk(MainGameBuildingId.RegolithProcessor, 0, "Regolith Processor");
            Assert.AreEqual(MainGameHazardData.MiningChance * 2f, c.BuildingRisk(MainGameBuildingId.RegolithProcessor, 0).Chance, 1e-5f, "-> 12%");
            Assert.AreEqual(MainGameHazardData.AquiferChance * 2f, c.BuildingRisk(MainGameBuildingId.Aquifer, 0).Chance, 1e-5f, "Aquifer shares the Mining strain");
            Assert.AreEqual(MainGameHazardData.HabitatChance, c.BuildingRisk(MainGameBuildingId.Habitat, 0).Chance, 1e-5f, "Habitats keep their own strain");
            // The raised chance reaches the roll: 0.10 misses at 6% and hits at 12%.
            c.DebugSetHazardRoll(() => 0.10);
            StringAssert.Contains("Cave-in", c.RollCardRisk(MainGameBuildingId.RegolithProcessor, 0, "Regolith Processor") + c.LastHazardNote);
        }

        [Test]
        public void Hazards_Stacking_RarityStillApplies_CapsAtThreeTimesBase_AndAtMaxChance()
        {
            var c = HazardColony();
            c.DebugSetHazardRoll(() => 0.99);
            for (int i = 0; i < 9; i++) c.RollCardRisk(MainGameBuildingId.RegolithProcessor, 0, "Regolith Processor");
            Assert.AreEqual(MainGameHazardData.MaxStrain, c.StrainOf(MainGameRiskCategory.Mining), "strain is capped");
            Assert.AreEqual(MainGameHazardData.MiningChance * 3f, c.BuildingRisk(MainGameBuildingId.RegolithProcessor, 0).Chance, 1e-5f, "capped at 3x base");
            Assert.AreEqual(MainGameHazardData.MiningChance * 1.5f * 3f, c.BuildingRisk(MainGameBuildingId.RegolithProcessor, 2).Chance, 1e-5f, "a Rare card still has its 1.5x, then 3x");
            // The reactor is 15% base: strain 4 would be 45%; Epic 1.75x would pass 50%.
            for (int i = 0; i < 5; i++) c.RollCardRisk(MainGameBuildingId.SmallReactor, 0, "Small Nuclear Reactor");
            Assert.AreEqual(0.45f, c.BuildingRisk(MainGameBuildingId.SmallReactor, 0).Chance, 1e-5f);
            Assert.AreEqual(MainGameHazardData.MaxChance, c.BuildingRisk(MainGameBuildingId.SmallReactor, 3).Chance, 1e-5f, "never above 50%");
            Assert.AreEqual(0.45f, c.PeakRiskChance, 1e-5f, "peak is the highest chance a play showed");
        }

        [Test]
        public void Hazards_Stacking_StrainFadesAfterTwoQuietShifts_OneAShift()
        {
            var c = HazardColony();
            c.DebugSetHazardRoll(() => 0.99);
            c.RollCardRisk(MainGameBuildingId.Habitat, 0, "Habitat Dome");
            c.RollCardRisk(MainGameBuildingId.Habitat, 0, "Habitat Dome");
            c.RollCardRisk(MainGameBuildingId.Habitat, 0, "Habitat Dome");
            Assert.AreEqual(3, c.StrainOf(MainGameRiskCategory.Habitat));
            c.DebugTickHazards(null); // the shift of the play
            c.DebugTickHazards(null); // quiet shift 1: held
            Assert.AreEqual(3, c.StrainOf(MainGameRiskCategory.Habitat), "held through the first quiet week");
            c.DebugTickHazards(null); // quiet shift 2: the first point falls
            Assert.AreEqual(2, c.StrainOf(MainGameRiskCategory.Habitat), "after 2 quiet weeks one point a week falls");
            c.DebugTickHazards(null);
            Assert.AreEqual(1, c.StrainOf(MainGameRiskCategory.Habitat));
            // A new play resets the quiet count.
            c.RollCardRisk(MainGameBuildingId.Habitat, 0, "Habitat Dome");
            Assert.AreEqual(2, c.StrainOf(MainGameRiskCategory.Habitat));
            c.DebugTickHazards(null);
            c.DebugTickHazards(null);
            Assert.AreEqual(2, c.StrainOf(MainGameRiskCategory.Habitat), "the play reset the quiet count");
            c.DebugTickHazards(null);
            Assert.AreEqual(1, c.StrainOf(MainGameRiskCategory.Habitat));
            c.DebugTickHazards(null);
            Assert.AreEqual(0, c.StrainOf(MainGameRiskCategory.Habitat));
            Assert.AreEqual(MainGameHazardData.HabitatChance, c.BuildingRisk(MainGameBuildingId.Habitat, 0).Chance, 1e-5f);
        }

        [Test]
        public void Hazards_Stacking_TripsStackPerRouteType_AndRoadsStillHalve()
        {
            var c = HazardColony();
            c.DebugGiveVehicles(true, true);
            c.DebugSetHazardRoll(() => 0.99);
            int high = SectorIndex(MainGameSectorSpecialty.MineralHighlands);
            c.RollTripRisk(high, false);
            Assert.AreEqual(MainGameHazardData.RoverTripChance * 1.5f, c.TripRisk(high, false).Chance, 1e-5f);
            Assert.AreEqual(MainGameHazardData.RoverSupplyChance, c.TripRisk(high, true).Chance, 1e-5f, "supply runs are a separate route type");
            c.Research.Grant(MainGameResearchId.SinteredRoads);
            Assert.AreEqual(MainGameHazardData.RoverTripChance * 1.5f * 0.5f, c.TripRisk(high, false).Chance, 1e-5f, "roads halve the raised chance");
            StringAssert.Contains("↑ recent rover trips", c.TripRiskText(high, false));
        }

        [Test]
        public void Hazards_Stacking_ShownOnTheCardFace_AndInTheHazardsBlock()
        {
            var c = HazardColony();
            c.DebugSetHazardRoll(() => 0.99);
            Assert.AreEqual("risk 6% cave-in", MainGameHazardData.ShortRisk(c.BuildingRisk(MainGameBuildingId.RegolithProcessor, 0)));
            c.RollCardRisk(MainGameBuildingId.RegolithProcessor, 0, "Regolith Processor");
            Assert.AreEqual("risk 9% cave-in (↑ digging)", MainGameHazardData.ShortRisk(c.BuildingRisk(MainGameBuildingId.RegolithProcessor, 0)));
            StringAssert.Contains("up from 6% (↑ recent digging", c.CardRiskText(MainGameBuildingId.RegolithProcessor));
            StringAssert.Contains("Raised risk: cave-in x1.5", c.StatsText());
            Assert.AreEqual(1, c.RaisedRiskLines().Count);
            c.RollProjectRisk(MainGamePlanetProject.CometImport);
            StringAssert.Contains("(↑ projects)", MainGameHazardData.ShortRisk(c.ProjectRisk(MainGamePlanetProject.CometImport)));
        }

        [Test]
        public void Hazards_Stacking_NoneBeforeThePrologueIsComplete()
        {
            var c = MainGameColony.CreateLanding();
            c.HazardsEnabled = true;
            c.RollCardRisk(MainGameBuildingId.RegolithProcessor, 0, "Regolith Processor");
            Assert.AreEqual(0, c.StrainOf(MainGameRiskCategory.Mining), "no strain before the chapter starts");
        }

        [Test]
        public void Hazards_Stacking_SaveLoad_KeepsStrain_AndOlderSavesHaveNone()
        {
            var c = HazardColony();
            c.DebugGiveVehicles(true, true);
            c.DebugSetHazardRoll(() => 0.99);
            c.RollCardRisk(MainGameBuildingId.RegolithProcessor, 0, "Regolith Processor");
            c.RollCardRisk(MainGameBuildingId.RegolithProcessor, 0, "Regolith Processor");
            c.RollCardRisk(MainGameBuildingId.Greenhouse, 0, "Greenhouse");
            int high = SectorIndex(MainGameSectorSpecialty.MineralHighlands);
            c.RollTripRisk(high, true);
            c.DebugTickHazards(null);
            var snap = JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(c.CaptureSnapshot(null)));
            var d = MainGameColony.CreateLanding();
            d.ApplySnapshot(snap, null);
            Assert.AreEqual(2, d.StrainOf(MainGameRiskCategory.Mining));
            Assert.AreEqual(1, d.StrainOf(MainGameRiskCategory.Greenhouse));
            Assert.AreEqual(1, d.TripStrainOf(1));
            Assert.AreEqual(c.BuildingRisk(MainGameBuildingId.RegolithProcessor, 0).Chance, d.BuildingRisk(MainGameBuildingId.RegolithProcessor, 0).Chance, 1e-5f);
            // The quiet count is saved too: three more ticks fade one point on both.
            for (int i = 0; i < 3; i++) { c.DebugTickHazards(null); d.DebugTickHazards(null); }
            Assert.AreEqual(c.StrainOf(MainGameRiskCategory.Mining), d.StrainOf(MainGameRiskCategory.Mining));
            // An older save has no strain lists at all.
            snap.hazardStrain = null;
            snap.tripStrain = null;
            var e = MainGameColony.CreateLanding();
            e.ApplySnapshot(snap, null);
            Assert.AreEqual(0, e.StrainOf(MainGameRiskCategory.Mining));
            Assert.AreEqual(0, e.TripStrainOf(1));
        }
        // ---------------- Brian t259u: saves that didn't start where he left off; mine cards that never showed ----------------

        [Test]
        public void SaveSlots_ContinueThatReloadsTheScene_NeverOverwritesTheSlot()
        {
            string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tt-slots-" + System.Guid.NewGuid().ToString("N"));
            var oldRoot = MainGameSaveSlots.RootOverride;
            int oldActive = MainGameSaveSlots.ActiveSlot;
            bool oldOwns = MainGameSaveSlots.RunOwnsSlot, oldReload = MainGameSaveSlots.SceneReloadPending;
            MainGameSaveSlots.RootOverride = tmp;
            try
            {
                System.IO.Directory.CreateDirectory(tmp);
                var saved = new MainGameSlotInfo { colonyName = "Colony 1", step = 6, shift = 15, status = "Prologue", hasSnapshot = true, snapshot = new MainGameGameSnapshot() };
                string path = System.IO.Path.Combine(tmp, "slot_1.json");
                System.IO.File.WriteAllText(path, JsonUtility.ToJson(saved));
                string before = System.IO.File.ReadAllText(path);

                Assert.IsTrue(MainGameSaveSlots.BeginContinue(0));
                Assert.IsFalse(MainGameSaveSlots.RunOwnsSlot, "a Continue owns the slot only once its save is applied");
                Assert.IsFalse(MainGameSaveSlots.CanSaveNow(out _), "nothing saves before the load");
                Assert.IsTrue(MainGameSaveSlots.LoadMayApplyNow);

                // Continue on another seed asks for a scene reload; the old scene's last frame must leave the load alone.
                MainGameSaveSlots.SceneReloadPending = true;
                Assert.IsFalse(MainGameSaveSlots.LoadMayApplyNow, "the old scene must not take the pending load");
                Assert.IsFalse(MainGameSaveSlots.CanSaveNow(out _));
                MainGameSaveSlots.SceneReloadPending = false;
                Assert.IsTrue(MainGameSaveSlots.LoadMayApplyNow, "the reloaded scene applies it");

                // If a run still comes up without the load (the old bug), the pause-menu autosave keeps the slot as it was.
                MainGameSaveSlots.PendingLoad = null;
                Assert.IsFalse(MainGameSaveSlots.CanSaveNow(out string why));
                StringAssert.Contains("did not load", why);
                Assert.IsFalse(MainGameSaveSlots.SaveNow("pause menu"));
                Assert.AreEqual(before, System.IO.File.ReadAllText(path), "slot file untouched");

                MainGameSaveSlots.MarkLoadApplied();
                Assert.IsTrue(MainGameSaveSlots.CanSaveNow(out _), "a run that loaded its slot saves as before");
            }
            finally
            {
                MainGameSaveSlots.PendingNotice = null;
                MainGameSaveSlots.PendingLoad = null;
                MainGameSaveSlots.ActiveSlot = oldActive;
                MainGameSaveSlots.RunOwnsSlot = oldOwns;
                MainGameSaveSlots.SceneReloadPending = oldReload;
                MainGameSaveSlots.RootOverride = oldRoot;
                try { if (System.IO.Directory.Exists(tmp)) System.IO.Directory.Delete(tmp, true); } catch { }
            }
        }

        [Test]
        public void SaveSlots_NewGameAndMetadataOnlyContinue_OwnTheSlot()
        {
            string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tt-slots-" + System.Guid.NewGuid().ToString("N"));
            var oldRoot = MainGameSaveSlots.RootOverride;
            int oldActive = MainGameSaveSlots.ActiveSlot;
            bool oldOwns = MainGameSaveSlots.RunOwnsSlot, oldReload = MainGameSaveSlots.SceneReloadPending;
            MainGameSaveSlots.RootOverride = tmp;
            try
            {
                MainGameSaveSlots.SceneReloadPending = false;
                MainGameSaveSlots.RunOwnsSlot = false;
                MainGameSaveSlots.StartNew(2);
                Assert.IsTrue(MainGameSaveSlots.RunOwnsSlot);
                Assert.IsTrue(MainGameSaveSlots.CanSaveNow(out _));
                MainGameSaveSlots.RunOwnsSlot = false;
                Assert.IsTrue(MainGameSaveSlots.BeginContinue(2), "metadata-only slot");
                Assert.IsTrue(MainGameSaveSlots.RunOwnsSlot, "a slot with no snapshot starts fresh in that slot");
                MainGameSaveSlots.ActiveSlot = -1;
                Assert.IsFalse(MainGameSaveSlots.CanSaveNow(out _), "no slot, no save");
            }
            finally
            {
                MainGameSaveSlots.PendingNotice = null;
                MainGameSaveSlots.PendingLoad = null;
                MainGameSaveSlots.ActiveSlot = oldActive;
                MainGameSaveSlots.RunOwnsSlot = oldOwns;
                MainGameSaveSlots.SceneReloadPending = oldReload;
                MainGameSaveSlots.RootOverride = oldRoot;
                try { if (System.IO.Directory.Exists(tmp)) System.IO.Directory.Delete(tmp, true); } catch { }
            }
        }

        [Test]
        public void CardPlacement_WithSomethingSelected_StillGoesThroughTheColonyBoard()
        {
            Assert.IsTrue(GameDevTV.RTS.Player.PlayerInput.UseOwnerScopedPlacement(0, false, false));
            Assert.IsTrue(GameDevTV.RTS.Player.PlayerInput.UseOwnerScopedPlacement(1, true, true),
                "a MainGame card placed with the Command Post or a colonist selected must still be recorded on the board");
            Assert.IsFalse(GameDevTV.RTS.Player.PlayerInput.UseOwnerScopedPlacement(1, false, true), "unit orders stay per unit");
            Assert.IsFalse(GameDevTV.RTS.Player.PlayerInput.UseOwnerScopedPlacement(2, true, false), "outside MainGame nothing changes");
        }

        [Test]
        public void MineCards_ShowOnceTheFirstAquiferIsOnTheBoard()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.Board.At(2).Feature = MainGameFeature.Ice;
            c.Board.At(2).DepositLeft = 40;
            c.Board.At(2).Revealed = true;
            c.StoryCheck(new System.Collections.Generic.List<string>());
            Assert.AreEqual(1, c.MainGameStep);
            Assert.IsTrue(GameDevTV.RTS.Player.CardDeckController.DeferTypedMines(c), "step 1 with no aquifer keeps mine cards back");
            c.SetDistanceFn((a, b) =>
            {
                if (a == b) return 0;
                if ((a == 3 && b == 2) || (a == 2 && b == 3)) return 1;
                return 99;
            });
            Assert.IsTrue(c.TryPlaceImmediate(3, MainGameBuildingId.Aquifer, out _));
            Assert.AreEqual(1, c.FinishedAquiferCount());
            Assert.IsFalse(GameDevTV.RTS.Player.CardDeckController.DeferTypedMines(c), "after the first aquifer the mine cards come in");
            Assert.IsFalse(GameDevTV.RTS.Player.CardDeckController.DeferTypedMines(null));
        }
        // ---------------- Starship battery (Brian t261u, approved 2026-12-09) ----------------

        [Test]
        public void ShipBattery_DrainsOneAWeekPerBuildingItPowers()
        {
            var c = ProcessorOnlineNoMine();
            Assert.AreEqual(MainGameData.ShipBatteryStart, c.ShipBattery, "a new run starts full");
            Assert.IsTrue(c.IsPowered(4), "the ship powers the processor while it has charge");
            Assert.AreEqual(1, c.ShipBatteryLoad());
            Assert.AreEqual(MainGameData.ShipBatteryStart, c.ShipBatteryWeeksLeft());
            c.EndWeek();
            Assert.AreEqual(MainGameData.ShipBatteryStart - 1, c.ShipBattery);
            StringAssert.Contains("wk left", c.ShipBatteryStatus());
        }

        [Test]
        public void ShipBattery_GeneratorInReach_TakesTheBuildingOffTheBattery()
        {
            var c = ProcessorOnlineNoMine();
            c.Board.At(5).Building = MainGameBuildingId.WindTurbine;
            c.SetDistanceFn((a, b) =>
            {
                if (a == b) return 0;
                if ((a == 3 && b == 2) || (a == 2 && b == 3)) return 1;
                if ((a == 4 && b == 5) || (a == 5 && b == 4)) return 1;
                return 99;
            });
            Assert.AreEqual(0, c.ShipBatteryLoad());
            c.EndWeek();
            Assert.AreEqual(MainGameData.ShipBatteryStart, c.ShipBattery, "no drain while a Windmill powers it");
            StringAssert.Contains("no draw", c.ShipBatteryStatus());
        }

        [Test]
        public void ShipBattery_WarnsOnceWhenLow_ThenRunsOutAndStopsPowering()
        {
            var c = ProcessorOnlineNoMine();
            c.DebugSetShipBattery(MainGameData.ShipBatteryLowWeeks + 1);
            var log = c.EndWeek();
            Assert.Contains(MainGameData.ShipBatteryLowNote, log);
            var log2 = c.EndWeek();
            CollectionAssert.DoesNotContain(log2, MainGameData.ShipBatteryLowNote, "the low warning shows once");
            for (int i = 0; i < MainGameData.ShipBatteryLowWeeks + 2 && c.ShipBattery > 0; i++)
                log2 = c.EndWeek();
            Assert.AreEqual(0, c.ShipBattery);
            Assert.Contains(MainGameData.ShipBatteryEmptyNote, log2);
            Assert.IsFalse(c.ShipBatteryOnline);
            Assert.IsFalse(c.IsPowered(4), "with the battery empty and no generator the processor goes dark");
            Assert.AreEqual("Ship battery empty", c.ShipBatteryStatus());
            var log3 = c.EndWeek();
            CollectionAssert.DoesNotContain(log3, MainGameData.ShipBatteryEmptyNote, "the empty note shows once");
            Assert.AreEqual(0, c.ShipBattery);
        }

        [Test]
        public void ShipBattery_InAStorm_PowersNothingAndDoesNotDrain()
        {
            var c = ProcessorOnlineNoMine();
            c.DebugSetShipBattery(10);
            c.DebugForceStorm(true);
            Assert.IsFalse(c.ShipBatteryOnline);
            Assert.IsFalse(c.IsPowered(4), "the camp is dark in the storm, battery or not");
            Assert.AreEqual(0, c.ShipBatteryLoad());
            c.EndWeek();
            Assert.AreEqual(10, c.ShipBattery);
            StringAssert.Contains("storm", c.ShipBatteryStatus());
            c.DebugForceStorm(false);
            Assert.IsTrue(c.IsPowered(4), "after the storm the remaining charge powers it again");
        }

        [Test]
        public void ShipBattery_SaveRoundTrip_AndOlderSavesLoadFull()
        {
            var c = ProcessorOnlineNoMine();
            c.DebugSetShipBattery(MainGameData.ShipBatteryLowWeeks + 1);
            c.EndWeek(); // shows the low warning
            int left = c.ShipBattery;
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            var back = JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(snap));
            Assert.AreEqual(left, back.shipBattery);
            var d = MainGameColony.CreateLanding();
            d.StartMainGame();
            d.ApplySnapshot(back, t => t.index);
            Assert.AreEqual(left, d.ShipBattery);
            d.SetDistanceFn((a, b) => a == b ? 0 : ((a == 3 && b == 2) || (a == 2 && b == 3)) ? 1 : 99);
            var log = d.EndWeek();
            CollectionAssert.DoesNotContain(log, MainGameData.ShipBatteryLowNote, "the low warning flag is saved too");

            var old = JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(snap).Replace("\"shipBattery\":" + left, "\"shipBatteryX\":0"));
            Assert.AreEqual(-1, old.shipBattery, "older JSON has no battery field");
            var e = MainGameColony.CreateLanding();
            e.StartMainGame();
            e.DebugSetShipBattery(3);
            e.ApplySnapshot(old, t => t.index);
            Assert.AreEqual(MainGameData.ShipBatteryStart, e.ShipBattery, "a save from before the battery loads with a full charge");
        }

        // ── Step 4 storm power: grace period and every way to fix it (Brian t294u) ─────────────────────────────

        /// <summary>
        /// A step-4 colony on a straight line of 30 tiles (distance = |a - b|): Command Post 0, a finished Atmosphere Processor on 2
        /// and a finished second Ice Aquifer on 26 beside the new ice on 25, so the second drill is done and the processor has no power.
        /// </summary>
        static MainGameColony StormStep4(int week, int materials)
        {
            var c = MainGameColony.CreateLanding();
            while (c.Board.Tiles.Count < 30)
                c.Board.Tiles.Add(new MainGameTile { Index = c.Board.Tiles.Count });
            c.SetDistanceFn((a, b) => System.Math.Abs(a - b));
            c.StartMainGame();
            c.DebugSetProgress(4, week);
            c.Unlocked.Add(MainGameBuildingId.Solar);
            c.Unlocked.Add(MainGameBuildingId.WindTurbine);
            c.Board.At(20).Feature = MainGameFeature.Ice;
            c.Board.At(20).DepositLeft = 40;
            c.Board.At(20).Revealed = true;
            c.Board.FirstIceTiles.Clear();
            c.Board.FirstIceTiles.Add(20);
            c.Board.At(25).Feature = MainGameFeature.Ice;
            c.Board.At(25).DepositLeft = 40;
            c.Board.At(25).Revealed = true;
            c.RefreshSecondIceTiles();
            c.DebugPlaceComplete(2, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(26, MainGameBuildingId.Aquifer);
            int have = c.GetStock(MainGameResourceId.Minerals);
            if (have > materials) c.TrySpendStock(MainGameResourceId.Minerals, have - materials);
            Assert.IsTrue(c.SecondIceDrill(), "setup: the second drill is done");
            Assert.IsFalse(c.PowerBesideOxygen(), "setup: nothing powers the processor");
            return c;
        }

        /// <summary>No way left to power the processor: the tiles beside it are taken, so there is no pad and no legal Kilopower hex.</summary>
        static MainGameColony StormStep4NoWayOut(int week)
        {
            var c = StormStep4(week, 4);
            c.DebugPlaceComplete(1, MainGameBuildingId.Greenhouse);
            c.DebugPlaceComplete(3, MainGameBuildingId.Greenhouse);
            c.DebugPlaceComplete(4, MainGameBuildingId.Greenhouse);
            return c;
        }

        [Test]
        public void StormPower_Week11Case_FourMaterials_MineIncomeLater_FarKilopower_IsNotCancelled()
        {
            // Brian's 2026-12-09 run: 4 Materials when the second aquifer finished, +12 from the mine later that week,
            // and the Kilopower Unit 12 hexes from the processor.
            var c = StormStep4(11, 4);
            c.DebugPlaceComplete(14, MainGameBuildingId.Kilopower);
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, 0));
            snap.deepCoreUpgradeTier = 1;
            c.ApplySnapshot(snap, t => t.index);
            c.RegisterMineSource(MainGameResourceId.Minerals, want => want);
            Assert.AreEqual(12, c.MineHarvestFor());
            Assert.AreEqual(4, c.GetStock(MainGameResourceId.Minerals));
            Assert.AreEqual(12, c.PendingMineralIncome());
            Assert.AreEqual(12, System.Math.Abs(14 - 2), "the Kilopower is 12 hexes away");
            Assert.IsFalse(c.PowerBesideOxygen());

            var log = new List<string>();
            c.StoryCheck(log);

            Assert.IsFalse(c.ContractCancelled, c.ContractMessage);
            Assert.AreEqual(4, c.MainGameStep, "still on step 4 until the processor is powered");
            Assert.AreEqual(-1, c.StormPowerGraceLeft, "a fix is open, so there is nothing to warn about yet");
            Assert.IsTrue(c.ReadyForStormChapter());
            Assert.IsTrue(c.CanAffordStormPowerOption(out var cheapest));
            Assert.AreEqual(MainGameBuildingId.Solar, cheapest);
            Assert.IsTrue(c.StormPowerForecast().PlacePad);
        }

        [Test]
        public void StormPower_PendingMineIncome_CountsTowardASolarArray()
        {
            var c = StormStep4(11, 4);
            Assert.IsFalse(c.CanAffordStormPowerOption(out _), "4 Materials, no mine");
            c.RegisterMineSource(MainGameResourceId.Minerals, want => want);
            Assert.AreEqual(c.MineHarvestFor(), c.PendingMineralIncome());
            Assert.IsTrue(c.CanAffordStormPowerOption(out _), "4 + the week's mine income buys a Solar Array");
            c.DebugSetCrew(0, MainGameData.FaithStart);
            Assert.AreEqual(0, c.PendingMineralIncome(), "a stopped crew mines nothing");
        }

        [Test]
        public void StormPower_OwnedKilopower_CountsOnlyWhenALegalTileBesideTheProcessorExists()
        {
            // Pad free but unaffordable (4 Materials): the Kilopower is the only way, and only tile 4 (4 hexes from the Command Post) is far enough.
            var c = StormStep4(11, 4);
            c.DebugPlaceComplete(14, MainGameBuildingId.Kilopower);
            c.DebugPlaceComplete(1, MainGameBuildingId.Greenhouse);
            c.DebugPlaceComplete(3, MainGameBuildingId.Greenhouse);
            Assert.IsTrue(c.CanMoveKilopowerBesideProcessor(out int tile));
            Assert.AreEqual(4, tile);
            Assert.IsFalse(c.StormPowerForecast().PlacePad, "4 Materials do not buy Solar");
            Assert.IsTrue(c.ReadyForStormChapter());

            // A Habitat 3 hexes from tile 4 puts it inside the Kilopower's 4-tile exclusion ring: no legal hex, no way out.
            c.DebugPlaceComplete(7, MainGameBuildingId.Habitat);
            Assert.IsFalse(c.CanMoveKilopowerBesideProcessor(out _), "radiation rule: a Kilopower may not sit within 4 of a Habitat");
            Assert.IsFalse(c.ReadyForStormChapter());
        }

        [Test]
        public void StormPower_Kilopower_RespectsHullFogAndTakenTiles()
        {
            var c = StormStep4(11, 4);
            c.DebugPlaceComplete(14, MainGameBuildingId.Kilopower);
            c.DebugPlaceComplete(1, MainGameBuildingId.Greenhouse);
            c.DebugPlaceComplete(3, MainGameBuildingId.Greenhouse);
            Assert.IsTrue(c.CanMoveKilopowerBesideProcessor(out _));
            c.HullBlocked = i => i == 4;
            Assert.IsFalse(c.CanMoveKilopowerBesideProcessor(out _), "the Starship hull is not a legal site");
            c.HullBlocked = null;
            c.Board.At(4).Revealed = false;
            c.Board.At(4).Feature = MainGameFeature.Minerals;
            Assert.IsFalse(c.CanMoveKilopowerBesideProcessor(out _), "an unsurveyed pad is not a legal site");
        }

        [Test]
        public void StormPower_CableFromAGenerator_CountsWhenAffordable()
        {
            var c = StormStep4(11, 100);
            c.DebugPlaceComplete(14, MainGameBuildingId.Kilopower);
            Assert.IsTrue(c.PlanConnectPower(2, out var plan, out string why), why);
            Assert.IsTrue(c.StormPowerForecast().Cable, "100 Materials pay for the cable run");
            Assert.AreEqual(plan.Cost, c.StormPowerForecast().CableCost);

            var broke = StormStep4(11, 0);
            broke.DebugPlaceComplete(14, MainGameBuildingId.Kilopower);
            Assert.IsFalse(broke.StormPowerForecast().Cable, "no Materials, no cable");

            var noGenerator = StormStep4(11, 100);
            Assert.IsFalse(noGenerator.StormPowerForecast().Cable, "a cable needs a generator to start from");
        }

        [Test]
        public void StormPower_HasStormPowerPad_SkipsTheSameTilesPlacementSkips()
        {
            var c = StormStep4(11, 100);
            Assert.IsTrue(c.HasStormPowerPad());
            Assert.IsTrue(c.Preview(3, MainGameBuildingId.Solar, out _));
            c.HullBlocked = i => i == 1 || i == 3 || i == 4;
            Assert.IsFalse(c.Preview(3, MainGameBuildingId.Solar, out _), "placement refuses hull hexes");
            Assert.IsFalse(c.HasStormPowerPad(), "so the pad check does too");
            c.HullBlocked = null;
            Assert.IsTrue(c.HasStormPowerPad());
            c.Board.At(1).Revealed = false; c.Board.At(1).DepositLeft = 40;
            c.Board.At(3).Revealed = false; c.Board.At(3).DepositLeft = 40;
            c.Board.At(4).Revealed = false; c.Board.At(4).DepositLeft = 40;
            Assert.IsFalse(c.Preview(3, MainGameBuildingId.Solar, out _), "placement refuses an unsurveyed deposit");
            Assert.IsFalse(c.HasStormPowerPad());
        }

        [Test]
        public void StormPower_NoWayOut_WarnsFirst_ThenCancelsAtTheEndOfTheFollowingWeek()
        {
            var c = StormStep4NoWayOut(11);
            c.DebugSetCrew(MainGameData.SatisfactionStart, MainGameData.FaithStart);
            c.DebugSetOxygen(400);
            Assert.IsFalse(c.ReadyForStormChapter());
            Assert.IsTrue(MainGameNoPowerMarker.ShowsFor(c, 2), "the pulsing NO POWER marker is up the whole time");

            var log = c.EndWeek();
            Assert.IsFalse(c.ContractCancelled, "the second drill finishing no longer cancels on the spot: " + c.ContractMessage);
            Assert.AreEqual(1, c.StormPowerGraceLeft, "one more end-of-week check to go");
            Assert.IsTrue(log.Exists(l => l.StartsWith("WARNING") && l.Contains("days left") && l.Contains("Kilopower")), string.Join("\n", log));
            Assert.IsTrue(MainGameNoPowerMarker.ShowsFor(c, 2));

            c.DebugSetOxygen(400);
            c.EndWeek();
            Assert.IsTrue(c.ContractCancelled, "still no storm power at the end of the following week");
            StringAssert.Contains("storm power", c.ContractMessage);
            StringAssert.Contains("Kilopower", c.ContractMessage);
        }

        [Test]
        public void StormPower_FixedDuringTheGraceWeek_ClearsTheWarningAndMovesOn()
        {
            var c = StormStep4NoWayOut(11);
            var log = new List<string>();
            c.StoryCheck(log);
            Assert.AreEqual(2, c.StormPowerGraceLeft);
            Assert.IsTrue(log.Exists(l => l.StartsWith("WARNING")));
            Assert.IsFalse(c.ContractCancelled);

            c.DebugPlaceComplete(3, MainGameBuildingId.Solar);
            c.StoryCheck(new List<string>());
            Assert.IsFalse(c.ContractCancelled);
            Assert.AreEqual(5, c.MainGameStep, "powered: the storm chapter begins");
            Assert.AreEqual(-1, c.StormPowerGraceLeft);
        }

        [Test]
        public void StormPower_ObjectiveText_ListsTheOptionsAndTheCountdown()
        {
            var c = StormStep4(11, 100);
            string open = c.ObjectiveText(out var suggest, out _);
            StringAssert.Contains("Solar", open);
            StringAssert.Contains("Windmill", open);
            StringAssert.Contains("Kilopower", open);
            StringAssert.Contains("cable", open);
            Assert.AreNotEqual(MainGameBuildingId.None, suggest, "Materials in hand: suggest the cheapest power building");

            var risk = StormStep4NoWayOut(11);
            risk.StoryCheck(new List<string>());
            string warn = risk.ObjectiveText(out _, out _);
            StringAssert.Contains("CONTRACT AT RISK", warn);
            StringAssert.Contains("14 days left", warn);
            StringAssert.Contains("Kilopower", warn);
            StringAssert.Contains("take it down to pack it", warn);
            StringAssert.StartsWith("The corporation cancelled the contract", MainGameColony.StormPowerCancelMessage);
        }

        [Test]
        public void StormPower_GraceCountdown_IsSaved()
        {
            var c = StormStep4NoWayOut(11);
            c.StoryCheck(new List<string>());
            Assert.AreEqual(2, c.StormPowerGraceLeft);
            var snap = JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(c.CaptureSnapshot(i => new Vector2Int(i, 0))));
            var d = StormStep4NoWayOut(11);
            d.ApplySnapshot(snap, t => t.index);
            Assert.AreEqual(2, d.StormPowerGraceLeft);
            var old = JsonUtility.FromJson<MainGameColonySnapshot>("{}");
            Assert.AreEqual(-1, old.stormPowerGraceLeft, "older slots have no warning running");
        }
    }
}
