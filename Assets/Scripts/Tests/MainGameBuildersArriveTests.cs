using System.Text.RegularExpressions;
using GameDevTV.RTS.MainGame;
using NUnit.Framework;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>HGW-39 / PK item 35 + HGW-41 / item 36: builders walk to a site in real time (about 1 m/s) before its build timer ticks; the walk costs no shifts.</summary>
    public class MainGameBuildersArriveTests
    {
        const int SiteTile = 5;

        // The site is `tiles` hexes from the Command Post; ~10.8 real seconds per hex at 1 m/s (10.8 m per hex).
        static MainGameColony Colony(bool travel, int tiles, bool addSite = true)
        {
            var c = MainGameColony.CreateLanding();
            c.DebugSetCrew(80, MainGameData.FaithStart);
            c.SetSupplyDistanceFn(_ => 0);
            c.SetDistanceFn((a, b) => a == b ? 0 : (a == SiteTile || b == SiteTile) ? tiles : 1);
            c.BuilderTravelEnabled = travel;
            c.DebugPlaceComplete(3, MainGameBuildingId.Oxygen);
            c.DebugSetIce(20);
            if (addSite)
                c.Board.Sites.Add(new MainGameSite { Tile = SiteTile, Id = MainGameBuildingId.Habitat, WeeksDone = 0, WeeksTotal = 4 });
            c.AssignJobs(null);
            return c;
        }

        [Test]
        public void WalkPaceIsOneMeterPerSecond()
        {
            Assert.AreEqual(0.4f, MainGameWalk.WalkUnitsPerSecond, 1e-6f);
            float hundredMeters = 100f / MainGameWalk.MetersPerUnit / MainGameWalk.WalkUnitsPerSecond;
            Assert.AreEqual(100f, hundredMeters, 1e-3f, "100 m takes 100 s at 1x");
            Assert.AreEqual(10.83f, MainGameWalk.SecondsForTiles(1f), 0.05f, "one hex is ~11 s");
            Assert.AreEqual("about 2 min", MainGameWalk.DurationText(108f));
            Assert.AreEqual("45 s", MainGameWalk.DurationText(45f));
        }

        [Test]
        public void TimerDoesNotTickBeforeCrewArrives()
        {
            var c = Colony(true, 2); // ~22 s walk
            var site = c.Board.Sites[0];
            Assert.IsTrue(c.SiteCrewAssigned(site));
            Assert.IsFalse(c.SiteCrewed(site));
            Assert.AreEqual(BuilderSiteStatus.CrewEnRoute, c.SiteStatus(site));
            Assert.IsTrue(c.SiteCrew(SiteTile).Count > 0);
            var b = c.SiteCrew(SiteTile)[0];
            Assert.IsTrue(c.IsBuilderEnRoute(b));
            Assert.AreEqual(21.7f, b.WalkSecondsLeft, 0.2f);

            c.EndWeek();
            Assert.AreEqual(0, c.Board.Sites[0].WeeksDone, "crew still walking: no progress");
            Assert.IsTrue(c.StatsText().Contains("Crew en route"));
        }

        [Test]
        public void TimerTicksOnceCrewHasWalked()
        {
            var c = Colony(true, 2);
            c.AdvanceBuilderWalk(10f);
            Assert.AreEqual(BuilderSiteStatus.CrewEnRoute, c.SiteStatus(c.Board.Sites[0]));
            c.AdvanceBuilderWalk(12f);
            Assert.AreEqual(BuilderSiteStatus.Working, c.SiteStatus(c.Board.Sites[0]));
            c.EndWeek();
            Assert.AreEqual(1, c.Board.Sites[0].WeeksDone, "the first week after arrival ticks: no week lost to the walk");
            c.EndWeek();
            Assert.AreEqual(0, c.Board.Sites.Count, "one tick per week exactly like before (Habitat is 2 weeks)");
            Assert.AreEqual(MainGameBuildingId.Habitat, c.Board.At(SiteTile).Building);
        }

        [Test]
        public void ShortWalkArrivesInSeconds()
        {
            var c = Colony(true, 1);
            var site = c.Board.Sites[0];
            Assert.AreEqual(BuilderSiteStatus.CrewEnRoute, c.SiteStatus(site));
            c.AdvanceBuilderWalk(11f);
            Assert.AreEqual(BuilderSiteStatus.Working, c.SiteStatus(site), "~11 s for one hex");
            c.EndWeek();
            Assert.AreEqual(1, c.Board.Sites[0].WeeksDone);
        }

        [Test]
        public void RealtimeSiteGainsOneWorkHourPerWorkHour()
        {
            // PK item 37 (t122u): a 1-week site is 7 workdays = 56 work hours; nights and the break don't count.
            var c = Colony(true, 1);
            c.RealtimeClock = true;
            var site = c.Board.Sites[0];
            int total = site.WeeksTotal;
            c.AdvanceBuilderWalk(11f);
            for (int h = 0; h < 24; h++) c.TickHour(h);
            Assert.AreEqual(8f, site.WorkHours, 1e-3f, "one day = 8 work hours");
            for (int day = 1; day < 7 * total && c.Board.Sites.Contains(site); day++)
                for (int h = 0; h < 24; h++) c.TickHour(h);
            Assert.IsFalse(c.Board.Sites.Contains(site), "finished on the last workday");
        }

        [Test]
        public void NoFreeBuildersWaitsForCrew()
        {
            var c = Colony(true, 2, addSite: false);
            foreach (var p in c.Roster) p.Morale = 0; // nobody will take the job
            c.Board.Sites.Add(new MainGameSite { Tile = SiteTile, Id = MainGameBuildingId.Habitat, WeeksDone = 0, WeeksTotal = 4 });
            c.AssignJobs(null);
            var site = c.Board.Sites[0];
            Assert.AreEqual(BuilderSiteStatus.WaitingForCrew, c.SiteStatus(site));
            Assert.IsFalse(c.SiteCrewed(site));
            c.EndWeek();
            Assert.AreEqual(0, c.Board.Sites[0].WeeksDone);

            // Builders become available: they are assigned, walk out, then start.
            foreach (var p in c.Roster) p.Morale = 90;
            c.AssignJobs(null);
            Assert.AreEqual(BuilderSiteStatus.CrewEnRoute, c.SiteStatus(c.Board.Sites[0]));
            int done = c.Board.Sites[0].WeeksDone;
            c.AdvanceBuilderWalk(60f);
            c.EndWeek();
            c.EndWeek();
            Assert.Greater(c.Board.Sites.Count == 0 ? 99 : c.Board.Sites[0].WeeksDone, done, "starts once they arrive");
        }

        [Test]
        public void ShipTileCostsNoWalk()
        {
            var c = Colony(true, 2, addSite: false);
            int home = c.DotHomeTile();
            Assert.AreEqual(0f, c.BuilderWalkSeconds(c.Roster[0], home), 1e-6f);
            Assert.Greater(c.BuilderWalkSeconds(c.Roster[0], SiteTile), 0f);
        }

        [Test]
        public void TravelOffByDefaultKeepsInstantCrews()
        {
            var c = Colony(false, 8);
            Assert.IsTrue(c.SiteCrewed(c.Board.Sites[0]));
            c.EndWeek();
            Assert.AreEqual(1, c.Board.Sites[0].WeeksDone);
        }

        [Test]
        public void OldSaveWithoutWalkTimeTreatsCrewAsArrived()
        {
            var c = Colony(true, 2);
            Assert.IsFalse(c.SiteCrewed(c.Board.Sites[0]));
            var snap = c.CaptureSnapshot(i => new Vector2Int(i, -i));
            string json = JsonUtility.ToJson(snap);
            Assert.IsTrue(json.Contains("walkSecondsLeft"));

            // Round trip keeps the walk in progress.
            var kept = Colony(true, 2, addSite: false);
            kept.ApplySnapshot(JsonUtility.FromJson<MainGameColonySnapshot>(json), t => t.index);
            Assert.IsFalse(kept.SiteCrewed(kept.Board.Sites[0]));

            // An older save has no walkSecondsLeft field at all.
            string old = Regex.Replace(json, ",\"walkSecondsLeft\":[^,}]+", "");
            Assert.IsFalse(old.Contains("walkSecondsLeft"));
            var d = Colony(true, 2, addSite: false);
            d.ApplySnapshot(JsonUtility.FromJson<MainGameColonySnapshot>(old), t => t.index);
            Assert.AreEqual(1, d.Board.Sites.Count);
            Assert.IsTrue(d.SiteCrewed(d.Board.Sites[0]), "in-progress site loads with its crew already there");
            d.EndWeek();
            Assert.AreEqual(1, d.Board.Sites[0].WeeksDone);
        }

        [Test]
        public void PlayheadJumpHelper_AdvancesBuilderWalk()
        {
            var c = Colony(true, 2);
            var site = c.Board.Sites[0];
            Assert.AreEqual(BuilderSiteStatus.CrewEnRoute, c.SiteStatus(site));
            float left = c.SiteCrew(SiteTile)[0].WalkSecondsLeft;
            Assert.Greater(left, 1f);
            // Same helper TickJumpCatchUp uses for each work-hour chunk of a playhead jump.
            MainGameTimeLapse.AdvanceWorkDuringJump(left + 1f, null, c);
            Assert.AreEqual(0f, c.SiteCrew(SiteTile)[0].WalkSecondsLeft, 1e-4f);
            Assert.AreEqual(BuilderSiteStatus.Working, c.SiteStatus(site));
        }
    }
}
