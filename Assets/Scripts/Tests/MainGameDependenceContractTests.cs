using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using GameDevTV.RTS.MainGame;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK t603u: Earth Dependence deadline, CONTRACT AT RISK warning with grace, then cancel (starting values).</summary>
    public class MainGameDependenceContractTests
    {
        static MainGameColony ChapterColony()
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetProgress(MainGameData.MainGameSteps, 10);
            c.DebugBeginTerraformChapter();
            return c;
        }

        static void MakeMostlyLocal(MainGameColony c)
        {
            c.DebugPlaceComplete(5, MainGameBuildingId.SabatierPlant);
            c.DebugPlaceComplete(6, MainGameBuildingId.Greenhouse);
            c.DebugPlaceComplete(7, MainGameBuildingId.RegolithProcessor);
            c.DebugPlaceComplete(8, MainGameBuildingId.ScienceLab);
            c.DebugPlaceComplete(9, MainGameBuildingId.Kilopower);
            c.Research.Grant(MainGameResearchId.LocalElectronics);
            c.Research.Grant(MainGameResearchId.LocalMedicine);
            c.Research.Grant(MainGameResearchId.PrintedParts); // t607u: spare parts need 3D-Printed Parts
        }

        [Test]
        public void ChapterStart_SetsTheDeadline_AndTheBannerShowsIt()
        {
            var c = ChapterColony();
            Assert.AreEqual(c.Week + MainGameDependenceContractData.DeadlineWeeksAfterTerraformStart, c.DependenceDeadlineWeek);
            Assert.IsFalse(c.DependenceContractAtRisk);
            StringAssert.Contains("Contract: EARTH under " + MainGameDependenceContractData.DeadlineMaxPercent + "%", c.DependenceTermChip());
        }

        [Test]
        public void MissedDeadline_Warns_ThenCancelsWhenGraceRunsOut()
        {
            var c = ChapterColony();
            c.DebugSetDependenceDeadline(c.Week + 1);
            var log = c.EndWeek();
            Assert.IsFalse(c.ContractCancelled, c.ContractMessage);
            Assert.AreEqual(MainGameDependenceContractData.GraceWeeks, c.DependenceGraceLeft);
            Assert.IsTrue(c.DependenceContractAtRisk);
            Assert.IsTrue(log.Exists(l => l.StartsWith("CONTRACT AT RISK")), string.Join("\n", log));
            for (int i = 1; i < MainGameDependenceContractData.GraceWeeks; i++)
            {
                c.EndWeek();
                Assert.IsFalse(c.ContractCancelled, "still in grace after " + i + " checks");
            }
            c.EndWeek();
            Assert.IsTrue(c.ContractCancelled);
            StringAssert.Contains("relied on Earth too much", c.ContractMessage);
        }

        [Test]
        public void DroppingUnderTheTargetDuringGrace_ClearsTheWarningForGood()
        {
            var c = ChapterColony();
            c.DebugSetDependenceDeadline(c.Week + 1);
            c.EndWeek();
            Assert.IsTrue(c.DependenceContractAtRisk);
            MakeMostlyLocal(c);
            var log = c.EndWeek();
            Assert.IsFalse(c.ContractCancelled, c.ContractMessage);
            Assert.IsFalse(c.DependenceContractAtRisk);
            Assert.IsTrue(c.DependenceTermMet);
            Assert.IsTrue(log.Exists(l => l.StartsWith("Contract back on track")), string.Join("\n", log));
            Assert.AreEqual("", c.DependenceTermChip());
        }

        [Test]
        public void SaveLoad_KeepsTheWarning_AndOldSlotsGetDefaults()
        {
            var c = ChapterColony();
            c.DebugSetDependenceDeadline(c.Week + 1);
            c.EndWeek();
            var snap = JsonUtility.FromJson<MainGameColonySnapshot>(JsonUtility.ToJson(c.CaptureSnapshot(i => new Vector2Int(i, 0))));
            var d = MainGameColony.CreateLanding();
            d.ApplySnapshot(snap, t => t.index);
            Assert.AreEqual(c.DependenceDeadlineWeek, d.DependenceDeadlineWeek);
            Assert.AreEqual(c.DependenceGraceLeft, d.DependenceGraceLeft);

            var old = JsonUtility.FromJson<MainGameColonySnapshot>("{}");
            Assert.AreEqual(-1, old.dependenceDeadlineWeek);
            Assert.AreEqual(-1, old.dependenceGraceLeft);
            Assert.IsFalse(old.dependenceTermMet);
        }

        [Test]
        public void BigPlanetStructures_LockedUntilTheMeterIsLow_SmallProjectsStayOpen()
        {
            var c = ChapterColony();
            c.AddStock(MainGameResourceId.Minerals, 500);
            c.DebugSetTerraformMilestone(MainGameWorksData.GoalIndex("polar") + 1);
            Assert.AreEqual(100, MainGameEarthDependence.DependencePercent(c));
            foreach (var p in new[] { MainGamePlanetProject.OrbitalMirror, MainGamePlanetProject.CometImport, MainGamePlanetProject.MagneticShield })
                StringAssert.StartsWith("LOCKED: needs EARTH under " + MainGameDependenceContractData.BigStructureMaxPercent + "%", c.WhyCannotStartProject(p));
            Assert.AreEqual("", c.WhyCannotStartProject(MainGamePlanetProject.GreenhouseFactory));
            Assert.AreEqual("", c.WhyCannotStartProject(MainGamePlanetProject.NanorodLoft));
            Assert.IsFalse(c.TryStartProject(MainGamePlanetProject.MagneticShield));

            MakeMostlyLocal(c);
            Assert.AreEqual("", c.WhyCannotStartProject(MainGamePlanetProject.MagneticShield));
            Assert.AreEqual("", c.WhyCannotStartProject(MainGamePlanetProject.CometImport));
            Assert.IsTrue(c.TryStartProject(MainGamePlanetProject.MagneticShield));
        }
    }
}
