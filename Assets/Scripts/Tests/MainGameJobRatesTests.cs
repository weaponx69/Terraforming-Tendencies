using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using NUnit.Framework;

namespace GameDevTV.RTS.Tests
{
    /// <summary>Part C (APPROVED 2026-12-11, Brian): realistic physical work rates for the remaining week-based jobs.</summary>
    public class MainGameJobRatesTests
    {
        const int SiteTile = 5;

        static MainGameColony Colony(int tiles = 1)
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetCrew(80, MainGameData.FaithStart);
            c.SetSupplyDistanceFn(_ => 0);
            c.SetDistanceFn((a, b) => a == b ? 0 : (a == SiteTile || b == SiteTile) ? tiles : 1);
            c.DebugPlaceComplete(3, MainGameBuildingId.Oxygen);
            c.DebugSetIce(20);
            return c;
        }

        static void Day(MainGameColony c) { for (int h = 0; h < 24; h++) c.TickHour(h); }

        // ── 1. Building construction and ship fits ──
        [Test]
        public void BuildCrewHours_AreMaterialsTimesTwoPlusEight()
        {
            Assert.AreEqual(40f, MainGameData.BuildCrewHours(16));
            Assert.AreEqual(40f, MainGameData.CrewHoursFor(MainGameBuildingId.Aquifer));
            Assert.AreEqual(36f, MainGameData.CrewHoursFor(MainGameBuildingId.Oxygen));
            Assert.AreEqual(32f, MainGameData.CrewHoursFor(MainGameBuildingId.Habitat));
            Assert.AreEqual(28f, MainGameData.CrewHoursFor(MainGameBuildingId.Solar));
            Assert.AreEqual(8f, MainGameData.CrewHoursFor(MainGameBuildingId.Kilopower), "Kilopower 8 crew-hours: half a workday with 2 builders, online on day 1");
            Assert.AreEqual(0f, MainGameData.CrewHoursFor(MainGameBuildingId.CommandPost));
            Assert.AreEqual("2.5 workdays", MainGameData.WorkdaysText(40f, 2));
            Assert.AreEqual("2.25 workdays", MainGameData.WorkdaysText(36f, 2));
            Assert.AreEqual("2 workdays", MainGameData.WorkdaysText(32f, 2));
            Assert.AreEqual("1.75 workdays", MainGameData.WorkdaysText(28f, 2));
            Assert.AreEqual("0.5 workdays", MainGameData.WorkdaysText(8f, 2));
            StringAssert.Contains("8 crew-hours", MainGameData.BuildTimeText(MainGameBuildingId.Kilopower));
            StringAssert.Contains("40 crew-hours", MainGameData.BuildTimeText(MainGameBuildingId.Aquifer));
        }

        [Test]
        public void PlacedSite_HasNoHaulPenalty_FarAndNearAreTheSame()
        {
            var far = Colony(9);
            far.Unlocked.Add(MainGameBuildingId.Habitat);
            far.SetSupplyDistanceFn(_ => 9);
            Assert.IsTrue(far.TryPlace(SiteTile, MainGameBuildingId.Habitat, out _));
            var near = Colony(1);
            near.Unlocked.Add(MainGameBuildingId.Habitat);
            Assert.IsTrue(near.TryPlace(SiteTile, MainGameBuildingId.Habitat, out _));
            Assert.AreEqual(32f, far.Board.Sites[0].CrewHoursTotal, 1e-3f);
            Assert.AreEqual(near.Board.Sites[0].CrewHoursTotal, far.Board.Sites[0].CrewHoursTotal, 1e-3f);
        }

        [Test]
        public void RealtimeSite_GainsOneCrewHourPerBuilder_AndFinishesInTwoWorkdaysWithTwo()
        {
            var c = Colony();
            c.RealtimeClock = true;
            c.Board.Sites.Add(new MainGameSite { Tile = SiteTile, Id = MainGameBuildingId.Habitat, WeeksTotal = 1, CrewHoursTotal = 32f });
            c.AssignJobs(null);
            var site = c.Board.Sites[0];
            int crew = c.SiteCrew(SiteTile).Count;
            Assert.AreEqual(2, crew, "two builders on a Habitat");
            Assert.AreEqual(2, c.SiteCrewRate(site));
            for (int h = 0; h < 9; h++) c.TickHour(h); // 08:00 done
            Assert.AreEqual(2f, site.WorkHours, 1e-3f, "one work hour x 2 builders");
            for (int h = 9; h < 24; h++) c.TickHour(h);
            Assert.AreEqual(16f, site.WorkHours, 1e-3f, "one workday = 8 h x 2 builders, nights and break off");
            Assert.IsTrue(c.Board.Sites.Contains(site));
            Day(c);
            Assert.IsFalse(c.Board.Sites.Contains(site), "32 crew-hours / 2 builders = 2 workdays");
            Assert.AreEqual(MainGameBuildingId.Habitat, c.Board.At(SiteTile).Building);
        }

        [Test]
        public void ShipFits_UseCrewHours()
        {
            var c = Colony();
            Assert.IsTrue(c.TryStartHydroRackFit(0, out string why), why);
            Assert.AreEqual(24, c.HydroRackWeeksTotalOf(0), "8 Materials x 2 + 8");
            Assert.AreEqual(24, MainGameColony.CrewQuartersCrewHours);
            Assert.AreEqual(32, MainGameColony.HydroUpgradeCrewHours(2), "Mk III 12 Materials");
        }

        [Test]
        public void RealtimeShipFit_TicksHourlyNotAtWeekEnd()
        {
            var c = Colony();
            c.RealtimeClock = true;
            Assert.IsTrue(c.TryStartHydroRackFit(0, out string why), why);
            Assert.IsTrue(c.HydroFitCrewed());
            int rate = c.ShipFitCrewRate();
            Assert.GreaterOrEqual(rate, 1);
            Day(c);
            Assert.IsTrue(c.HydroRackCompleteOf(0) || c.HydroRackWeeksDoneOf(0) == 8 * rate, "one workday of fitting lands the same day, not at week end");
            for (int d = 0; d < 3 && !c.HydroRackCompleteOf(0); d++) Day(c);
            Assert.IsTrue(c.HydroRackCompleteOf(0), "24 crew-hours with one builder = 3 workdays");
        }

        // ── 3. Research ──
        [Test]
        public void Research_SixteenLabHoursPerPoint()
        {
            var r = new MainGameResearch();
            Assert.IsTrue(r.TryBegin(MainGameResearchId.FasterBuild, out string why), why);
            Assert.AreEqual(2, r.WeeksRemaining);
            r.AddLabHours(15f, null);
            Assert.AreEqual(2, r.WeeksRemaining);
            r.AddLabHours(1f, null);
            Assert.AreEqual(1, r.WeeksRemaining);
            r.AddLabHours(16f, null);
            Assert.IsTrue(r.IsUnlocked(MainGameResearchId.FasterBuild));
        }

        [Test]
        public void Research_TicksHourlyPerStaffedScientist()
        {
            var c = Colony();
            c.RealtimeClock = true;
            c.DebugPlaceComplete(8, MainGameBuildingId.ScienceLab); // t690u: research needs a finished lab
            // Updated 2026-12-16 (PK item 43 kW grid): a Science Lab now needs power, and an unpowered lab staffs no
            // Scientists, so the test colony gets a finished Kilopower to power the lab. Research rules are unchanged.
            c.DebugPlaceComplete(12, MainGameBuildingId.Kilopower);
            Assert.IsTrue(c.IsPowered(8), "the lab is powered");
            Assert.IsTrue(c.Research.TryBegin(MainGameResearchId.FasterBuild, out string why), why);
            c.AssignJobs(null);
            int sci = c.StaffedScientists();
            Assert.GreaterOrEqual(sci, 1, "a Scientist takes the field bench");
            for (int h = 0; h < 9; h++) c.TickHour(h);
            Assert.AreEqual(sci, c.Research.LabHours, 1e-3f, "one lab-hour per Scientist per work hour");
            for (int d = 0; d < 4; d++) Day(c);
            Assert.IsTrue(c.Research.IsUnlocked(MainGameResearchId.FasterBuild), "2 points = 32 lab-hours, done within 4 workdays");
        }

        [Test]
        public void FasterBuild_CutsCrewHoursByAQuarter()
        {
            var c = Colony();
            c.Research.Grant(MainGameResearchId.FasterBuild);
            Assert.AreEqual(30f, c.CrewHoursForJob(MainGameBuildingId.Aquifer), 1e-3f);
        }

        // ── 4. Hazard repairs ──
        [Test]
        public void Repairs_AreEightSixteenTwentyFourCrewHours_WithOneOrTwoCrew()
        {
            Assert.AreEqual(8, MainGameHazardData.RepairShiftsFor(MainGameHazard.CropWilt));
            Assert.AreEqual(16, MainGameHazardData.DefaultRepair);
            Assert.AreEqual(24, MainGameHazardData.RepairShiftsFor(MainGameHazard.CaveIn));
            Assert.AreEqual(1, MainGameColony.RepairCrewWanted(8));
            Assert.AreEqual(2, MainGameColony.RepairCrewWanted(16));
            Assert.AreEqual(2, MainGameColony.RepairCrewWanted(24));
        }

        [Test]
        public void RealtimeRepair_TicksHourly()
        {
            var c = Colony();
            c.RealtimeClock = true;
            var t = c.Board.At(3);
            t.Broken = true;
            t.RepairLeft = 16;
            c.AssignJobs(null);
            int crew = c.SiteCrew(3).Count;
            Assert.IsTrue(crew >= 1 && crew <= 2, "1-2 crew on the repair, got " + crew);
            for (int h = 0; h < 9; h++) c.TickHour(h);
            Assert.Less(t.RepairLeft, 16, "repair progresses within the first work hour");
            Day(c); Day(c);
            Assert.IsFalse(t.Broken, "16 crew-hours finish within 2 workdays");
        }

        // ── 5. Survey EVA limit ──
        [Test]
        public void Survey_NoColonyDayPenalty_EvaSuitHourLimitInstead()
        {
            var r = new MainGameResearch();
            Assert.AreEqual(0f, r.SurveyOverageDaysPerHex());
            Assert.AreEqual(MainGameData.SurveyEvaSuitHours, r.EvaSuitHours(), 1e-4f);
            float cap = r.EvaSuitHours();
            Assert.IsFalse(MainGameSurveyMission.ExceedsEvaLimit(MainGameSurveyMission.DefaultTileBudget, cap));
            Assert.IsFalse(MainGameSurveyMission.ExceedsEvaLimit(12, cap), "over the card budget is fine within suit-hours");
            int max = MainGameSurveyMission.MaxEvaTiles(cap);
            Assert.Greater(max, 12);
            Assert.IsTrue(MainGameSurveyMission.ExceedsEvaLimit(max + 1, cap));
            StringAssert.Contains("suit-hours", MainGameSurveyMission.EvaLimitWarning(max + 1, cap));
            Assert.AreEqual("", MainGameSurveyMission.EvaLimitWarning(5, cap));
            r.Grant(MainGameResearchId.ExtendedSurvey);
            Assert.AreEqual(cap * 1.25f, r.EvaSuitHours(), 1e-4f);
        }

        // ── 6. Scheduled events stay on weeks ──
        [Test]
        public void ScheduledEvents_StayOnWeeks()
        {
            Assert.AreEqual(3, MainGameData.MainGameShuttleWeeks);
            Assert.AreEqual(2, MainGameData.MainGameStormWeeks);
            Assert.AreEqual(2, MainGameData.CrewRequestArrivalWeeks);
        }
    }
}
