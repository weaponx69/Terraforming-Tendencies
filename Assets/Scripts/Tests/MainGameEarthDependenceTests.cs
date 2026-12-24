using NUnit.Framework;
using GameDevTV.RTS.MainGame;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK t601u: Earth Dependence meter shrinks as local production recipes come online.</summary>
    public class MainGameEarthDependenceTests
    {
        [Test]
        public void Landing_IsFullyDependentOnEarth()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            Assert.AreEqual(100, MainGameEarthDependence.DependencePercent(c));
            Assert.AreEqual(MainGameEarthDependence.NeedCount, MainGameEarthDependence.EarthNeedCount(c));
            StringAssert.Contains("EARTH 100%", MainGameEarthDependence.MeterChip(c));
            StringAssert.Contains("[EARTH] Air", MainGameEarthDependence.DetailBlock(c));
        }

        [Test]
        public void PoweredOxygen_ClearsAirNeed()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.DebugPlaceComplete(3, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(4, MainGameBuildingId.Solar);
            c.SetDistanceFn((a, b) =>
            {
                if ((a == 3 && b == 4) || (a == 4 && b == 3)) return 1;
                return 99;
            });
            Assert.IsTrue(c.AnyPoweredOxygen());
            Assert.IsFalse(MainGameEarthDependence.StillNeedsEarth(c, EarthSupplyNeed.Air));
            Assert.IsFalse(MainGameEarthDependence.StillNeedsEarth(c, EarthSupplyNeed.PowerGear));
            Assert.AreEqual(78, MainGameEarthDependence.DependencePercent(c)); // 7/9 — solar clears power too
        }

        [Test]
        public void AquiferReachingIce_ClearsWaterNeed()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.Board.At(1).Feature = MainGameFeature.Ice;
            c.Board.At(1).DepositLeft = 100;
            c.Board.At(1).Revealed = true;
            c.DebugPlaceComplete(2, MainGameBuildingId.Aquifer);
            c.SetDistanceFn((a, b) =>
            {
                if ((a == 2 && b == 1) || (a == 1 && b == 2)) return 1;
                return 99;
            });
            Assert.IsTrue(c.AnyCompleteAquiferReachingIce());
            Assert.IsFalse(MainGameEarthDependence.StillNeedsEarth(c, EarthSupplyNeed.Water));
        }

        [Test]
        public void LocalBuildings_AndLateResearch_CanClearEveryNeed()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();

            // Air
            c.DebugPlaceComplete(3, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(4, MainGameBuildingId.Solar);
            // Water
            c.Board.At(1).Feature = MainGameFeature.Ice;
            c.Board.At(1).DepositLeft = 100;
            c.Board.At(1).Revealed = true;
            c.DebugPlaceComplete(2, MainGameBuildingId.Aquifer);
            // Fuel, food, materials, spare parts (lab + regolith), power
            c.DebugPlaceComplete(5, MainGameBuildingId.SabatierPlant);
            c.DebugPlaceComplete(6, MainGameBuildingId.Greenhouse);
            c.DebugPlaceComplete(7, MainGameBuildingId.RegolithProcessor);
            c.DebugPlaceComplete(8, MainGameBuildingId.ScienceLab);
            c.DebugPlaceComplete(9, MainGameBuildingId.Kilopower);
            c.Research.Grant(MainGameResearchId.PrintedParts); // t607u: spare parts need 3D-Printed Parts + a Regolith Processor

            c.SetDistanceFn((a, b) =>
            {
                if ((a == 3 && b == 4) || (a == 4 && b == 3)) return 1;
                if ((a == 2 && b == 1) || (a == 1 && b == 2)) return 1;
                return 99;
            });

            Assert.AreEqual(2, MainGameEarthDependence.EarthNeedCount(c), "electronics + medicine still Earth");
            Assert.AreEqual(22, MainGameEarthDependence.DependencePercent(c)); // 2/9 → 22%

            c.Research.Grant(MainGameResearchId.LocalElectronics);
            c.Research.Grant(MainGameResearchId.LocalMedicine);

            Assert.AreEqual(0, MainGameEarthDependence.DependencePercent(c));
            Assert.AreEqual("EARTH local", MainGameEarthDependence.MeterChip(c));
            StringAssert.Contains("[local] Electronics", MainGameEarthDependence.DetailBlock(c));
            StringAssert.Contains("[local] Medicine", MainGameEarthDependence.DetailBlock(c));
        }

        [Test]
        public void ResearchTree_ListsPrintedElectronicsAndMedicalBay()
        {
            Assert.IsNotNull(MainGameTechTree.Get(MainGameResearchId.LocalElectronics));
            Assert.IsNotNull(MainGameTechTree.Get(MainGameResearchId.LocalMedicine));
            Assert.AreEqual(13, (int)MainGameResearchId.LocalElectronics);
            Assert.AreEqual(14, (int)MainGameResearchId.LocalMedicine);
        }

        [Test]
        public void HudChip_AppearsInStatsAndBannerHelpers()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            StringAssert.Contains("EARTH DEPENDENCE 100%", c.StatsText());
            StringAssert.Contains("[EARTH] Power gear", c.StatsText());
        }
    }
}
