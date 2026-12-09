using NUnit.Framework;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Player;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK item 28 step (a): ride-along cycling, speed keys and exit.</summary>
    public class MainGameSpectateTests
    {
        [TearDown]
        public void LeaveMode() => MainGameSpectate.Exit(false);

        [Test]
        public void Cycle_TabWalksTheRosterAndWraps()
        {
            var roster = MainGameColony.CreateLanding().Roster;
            Assert.Greater(roster.Count, 2);
            int first = roster[0].Id, second = roster[1].Id, last = roster[roster.Count - 1].Id;
            Assert.AreEqual(second, MainGameSpectate.NextColonistId(roster, first, 1));
            Assert.AreEqual(first, MainGameSpectate.NextColonistId(roster, last, 1), "Tab after the last person wraps to the first");
            Assert.AreEqual(last, MainGameSpectate.NextColonistId(roster, first, -1), "Shift+Tab before the first wraps to the last");
            int id = first;
            for (int i = 0; i < roster.Count; i++) id = MainGameSpectate.NextColonistId(roster, id, 1);
            Assert.AreEqual(first, id, "a full lap of Tab comes back to the start");
        }

        [Test]
        public void PlacementFraming_RaisesTheCameraToAtLeastTheTacticalZoom_AndHandsItBackOnlyIfNotScrolled()
        {
            Assert.AreEqual(MainGameSpectate.PlacementMinZoom, MainGameSpectate.PlacementZoomFor(9f), 1e-4f, "eye level is raised to the minimum placement zoom");
            Assert.AreEqual(180f, MainGameSpectate.PlacementZoomFor(180f), 1e-4f, "a wider tactical zoom is kept");
            Assert.IsTrue(MainGameSpectate.ShouldRestoreZoom(127f, 127.4f), "not scrolled: give the follow zoom back");
            Assert.IsFalse(MainGameSpectate.ShouldRestoreZoom(60f, 127f), "the player scrolled while placing: keep their zoom");
            Assert.Greater(MainGameSpectate.PlacementMinZoom, MainGameSpectate.FollowZoom * 5f);
        }

        [Test]
        public void DoorCam_RaisesTheCameraFarEnoughToSeeTheCrewLift_AndHandsItBackOnlyIfNotScrolled()
        {
            Assert.AreEqual(MainGameSpectate.DoorCamMinZoom, MainGameSpectate.DoorCamZoomFor(9f), 1e-4f, "eye level at the door is raised so the hull does not fill the view");
            Assert.AreEqual(90f, MainGameSpectate.DoorCamZoomFor(90f), 1e-4f, "a wider zoom is kept");
            Assert.IsTrue(MainGameSpectate.ShouldRestoreZoom(55f, 55.4f), "not scrolled: give the follow zoom back");
            Assert.IsFalse(MainGameSpectate.ShouldRestoreZoom(35f, 55f), "the player scrolled: keep their zoom");
            Assert.Greater(MainGameSpectate.DoorCamMinZoom, MainGameSpectate.FollowZoom * 4f);
            Assert.Less(MainGameSpectate.DoorCamMinZoom, MainGameSpectate.PlacementMinZoom);
        }

        [Test]
        public void Nameplate_WhilePlacing_SaysHowToPlaceAndCancel()
        {
            var colony = MainGameColony.CreateLanding();
            var c = colony.Roster[0];
            string t = MainGameSpectate.NameplateText(colony, c, false, "", placing: true);
            StringAssert.Contains("right-click or Esc cancels", t);
            StringAssert.DoesNotContain("F take control", t);
            StringAssert.Contains("F take control", MainGameSpectate.NameplateText(colony, c, false, ""));
        }

        [Test]
        public void Cycle_SomeoneWhoLeftTheRoster_StartsAtTheEnds_AndEmptyRosterIsNone()
        {
            var roster = MainGameColony.CreateLanding().Roster;
            Assert.AreEqual(roster[0].Id, MainGameSpectate.NextColonistId(roster, 9999, 1));
            Assert.AreEqual(roster[roster.Count - 1].Id, MainGameSpectate.NextColonistId(roster, 9999, -1));
            Assert.AreEqual(-1, MainGameSpectate.NextColonistId(new System.Collections.Generic.List<MainGameColonist>(), 0, 1));
        }

        [Test]
        public void SpeedKeys_OneToFour_MapToHalfOneTwoFourX()
        {
            Assert.AreEqual(MainGameTimeLapse.Speed.Normal, MainGameSpectate.SpeedForDigit(1));
            Assert.AreEqual(MainGameTimeLapse.Speed.Fast, MainGameSpectate.SpeedForDigit(2));
            Assert.AreEqual(MainGameTimeLapse.Speed.Faster, MainGameSpectate.SpeedForDigit(3));
            Assert.AreEqual(MainGameTimeLapse.Speed.Fastest, MainGameSpectate.SpeedForDigit(4));
            Assert.IsNull(MainGameSpectate.SpeedForDigit(0));
            Assert.IsNull(MainGameSpectate.SpeedForDigit(5));
        }

        [Test]
        public void SpeedKeys_SetTheClockLikeTheHudButtons_AndNotAfterTheRunEnds()
        {
            var go = new GameObject("SpectateClockTest");
            var previousScale = Time.timeScale;
            try
            {
                var clock = go.AddComponent<MainGameTimeLapse>();
                Assert.IsTrue(MainGameSpectate.TryApplySpeedDigit(clock, 4));
                Assert.AreEqual(MainGameTimeLapse.Speed.Fastest, clock.CurrentSpeed);
                Assert.AreEqual(MainGameTimeLapse.VisualTimeScaleCap, Time.timeScale, 1e-4f, "1000x sim, visuals capped");
                Assert.IsTrue(MainGameSpectate.TryApplySpeedDigit(clock, 1));
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);
                Assert.IsFalse(MainGameSpectate.TryApplySpeedDigit(clock, 7));
                Assert.AreEqual(MainGameTimeLapse.Speed.Normal, clock.CurrentSpeed);
                clock.EndRun();
                Assert.IsFalse(MainGameSpectate.TryApplySpeedDigit(clock, 3), "a cancelled contract keeps the clock stopped");
                Assert.AreEqual(MainGameTimeLapse.Speed.Pause, clock.CurrentSpeed);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Time.timeScale = previousScale;
            }
        }

        [Test]
        public void Exit_EscLeavesTheMode_OnceOnly_AndEnterTracksTheColonist()
        {
            Assert.IsFalse(MainGameSpectate.IsActive);
            Assert.IsFalse(MainGameSpectate.ConsumeEscape(), "Esc on the map still opens the pause menu");
            MainGameSpectate.Enter(3);
            Assert.IsTrue(MainGameSpectate.IsActive);
            Assert.AreEqual(3, MainGameSpectate.ColonistId);
            MainGameSpectate.Enter(5);
            Assert.AreEqual(5, MainGameSpectate.ColonistId, "cycling switches the colonist without leaving");
            Assert.IsTrue(MainGameSpectate.ConsumeEscape());
            Assert.IsFalse(MainGameSpectate.IsActive);
            Assert.AreEqual(-1, MainGameSpectate.ColonistId);
            Assert.IsFalse(MainGameSpectate.ConsumeEscape(), "the next Esc goes to the pause menu again");
            MainGameSpectate.Enter(-1);
            Assert.IsFalse(MainGameSpectate.IsActive, "no colonist, no ride-along");
        }

        [Test]
        public void Mouselook_PitchStaysAboveGroundAndShortOfTheZenith_AndOrbitKeepsItsRadius()
        {
            Assert.AreEqual(MainGameSpectate.PitchMinDeg, MainGameSpectate.ClampPitch(-30f));
            Assert.AreEqual(MainGameSpectate.PitchMaxDeg, MainGameSpectate.ClampPitch(120f));
            Assert.AreEqual(30f, MainGameSpectate.ClampPitch(30f));
            foreach (float yaw in new[] { 0f, 90f, 200f, 359f })
                Assert.AreEqual(9f, MainGameSpectate.OrbitOffset(yaw, 25f, 9f).magnitude, 0.001f);
            Assert.Greater(MainGameSpectate.OrbitOffset(77f, MainGameSpectate.PitchMinDeg, 9f).y, 0f, "camera above the pivot");
        }

        [Test]
        public void TakeControl_ClockRunsOnlyWhileMoving_AndTheChosenSpeedComesBack()
        {
            var P = MainGameTimeLapse.Speed.Pause;
            // Started paused: standing still holds 0, moving runs 1x, stopping holds again, release leaves it paused.
            var g = new MainGameSpectate.ClockGate();
            g.Begin(P);
            Assert.AreEqual(P, g.Tick(P, false));
            Assert.AreEqual(MainGameTimeLapse.Speed.Normal, g.Tick(P, true));
            Assert.AreEqual(P, g.Tick(MainGameTimeLapse.Speed.Normal, false));
            Assert.AreEqual(P, g.ReleaseSpeed(), "untouched clock goes back to how it was");
            // Started at 2x, then the player pressed 4: moving runs 4x, release keeps 4x.
            g.Begin(MainGameTimeLapse.Speed.Fast);
            Assert.AreEqual(MainGameTimeLapse.Speed.Fast, g.Tick(MainGameTimeLapse.Speed.Fast, true));
            Assert.AreEqual(P, g.Tick(MainGameTimeLapse.Speed.Faster, false), "an external speed change is remembered but still held while idle");
            Assert.AreEqual(MainGameTimeLapse.Speed.Faster, g.Tick(P, true));
            Assert.AreEqual(MainGameTimeLapse.Speed.Faster, g.ReleaseSpeed());
        }

        [Test]
        public void TakeControl_SpaceStillWins_UntilTheClockIsResumed()
        {
            var P = MainGameTimeLapse.Speed.Pause;
            var g = new MainGameSpectate.ClockGate();
            g.Begin(MainGameTimeLapse.Speed.Normal);
            Assert.AreEqual(MainGameTimeLapse.Speed.Normal, g.Tick(MainGameTimeLapse.Speed.Normal, true));
            Assert.AreEqual(P, g.Tick(P, true), "Space while walking: time stays held even though moving");
            Assert.AreEqual(P, g.Tick(P, true));
            Assert.AreEqual(P, g.ReleaseSpeed(), "letting go keeps the player's pause");
            Assert.AreEqual(MainGameTimeLapse.Speed.Normal, g.Tick(MainGameTimeLapse.Speed.Normal, true), "Space again lets moving run time");
        }

        [Test]
        public void PlaceWhileRiding_BuildingCardsStay_SurveyTeamStillLeaves()
        {
            Assert.IsFalse(MainGameSpectate.ShouldLeaveFor(false, false), "a building card does not end ride-along");
            Assert.IsTrue(MainGameSpectate.ShouldLeaveFor(true, false), "the main menu still leaves");
            Assert.IsTrue(MainGameSpectate.ShouldLeaveFor(false, true), "Survey Team still needs the map");
            Assert.IsFalse(MainGameSpectate.IsLookDrag(0f));
            Assert.IsFalse(MainGameSpectate.IsLookDrag(4.9f));
            Assert.IsTrue(MainGameSpectate.IsLookDrag(5f));
            Assert.IsTrue(MainGameSpectate.IsLookDrag(20f));
        }

        [Test]
        public void RightMouseLook_QuickRightClickStaysAClick_DragPastSixPxLooks()
        {
            // 96 dpi: threshold is 6 px from the right-press point.
            Assert.AreEqual(6f, PlayerInput.RightLookThresholdPx(96f), 0.001f);
            Assert.IsFalse(PlayerInput.IsRightLookDrag(0f, 96f));
            Assert.IsFalse(PlayerInput.IsRightLookDrag(5.9f, 96f));
            Assert.IsTrue(PlayerInput.IsRightLookDrag(6f, 96f));
            Assert.IsTrue(PlayerInput.IsRightLookDrag(40f, 96f));
        }

        [Test]
        public void RightMouseLook_ThresholdScalesWithDpiWithinLimits()
        {
            Assert.AreEqual(6f, PlayerInput.RightLookThresholdPx(0f), 0.001f, "unknown dpi uses 96");
            Assert.AreEqual(12f, PlayerInput.RightLookThresholdPx(192f), 0.001f);
            Assert.AreEqual(15f, PlayerInput.RightLookThresholdPx(480f), 0.001f, "capped at 2.5x");
            Assert.AreEqual(4.5f, PlayerInput.RightLookThresholdPx(48f), 0.001f, "floored at 0.75x");
        }

        [Test]
        public void RightMouseLook_PitchStaysInsideSpectateElevationLimits()
        {
            Assert.AreEqual(40f, PlayerInput.RightLookElevationDeg(30f, 10f), 0.001f);
            Assert.AreEqual(MainGameSpectate.PitchMinDeg, PlayerInput.RightLookElevationDeg(30f, -80f), 0.001f);
            Assert.AreEqual(MainGameSpectate.PitchMaxDeg, PlayerInput.RightLookElevationDeg(30f, 90f), 0.001f);
            // A base pose already below the floor is not lifted unless the player looks up.
            Assert.AreEqual(2f, PlayerInput.RightLookElevationDeg(2f, -5f), 0.001f);
            Assert.AreEqual(3f, PlayerInput.RightLookElevationDeg(2f, 1f), 0.001f);
        }


        [Test]
        public void TakeControl_NameplateSaysYouControl()
        {
            var colony = MainGameColony.CreateLanding();
            var c = colony.Roster[0];
            string t = MainGameSpectate.NameplateText(colony, c, false, "", controlling: true);
            StringAssert.Contains("You control " + c.Name, t);
            StringAssert.Contains("time runs only while you move", t);
            Assert.IsFalse(MainGameSpectate.IsControlling);
        }

        [Test]
        public void Nameplate_NamesThePerson_TheirJob_AndTheBuildingWhenInside()
        {
            var colony = MainGameColony.CreateLanding();
            var c = colony.Roster[0];
            Assert.AreEqual("Idle", MainGameSpectate.JobLabel(colony, c));
            string outside = MainGameSpectate.NameplateText(colony, c, false, "");
            StringAssert.Contains("Riding with " + c.Name, outside);
            StringAssert.Contains("Idle", outside);
            StringAssert.Contains("Esc back to map", outside);
            string inside = MainGameSpectate.NameplateText(colony, c, true, "Command Post");
            StringAssert.Contains(c.FirstName + " is inside the Starship", inside); // t284u follow-up: the Command Post is the Starship
        }

        [Test]
        public void ShipInterior_IdleAtCamp_MapsToCrewDeckBay()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            var person = c.Roster[0];
            Assert.IsTrue(c.IsShipInteriorColonist(person), "landing crew idle at the Command Post are inside the ship");
            Assert.IsTrue(c.TryShipInteriorBayFor(person, out int bay));
            Assert.IsTrue(bay == 5 || bay == 6, "fallback bunk bay is a Crew Deck tile");
        }

        [Test]
        public void ShipInterior_HydroFitter_MapsToHydroBay_AndOutdoorBuilderDoesNot()
        {
            var c = MainGameColony.CreateLanding();
            c.StartMainGame();
            c.BuilderTravelEnabled = true;
            Assert.IsTrue(c.TryStartHydroRackFit(out string reason), reason);
            c.TryCrewHydroFit(null);
            MainGameColonist fitter = null;
            foreach (var p in c.Roster)
                if (c.IsHydroRackBuilder(p)) { fitter = p; break; }
            Assert.IsNotNull(fitter);
            Assert.IsTrue(c.IsShipInteriorColonist(fitter));
            Assert.IsTrue(c.TryShipInteriorBayFor(fitter, out int bay));
            Assert.AreEqual(MainGameColony.HydroBayIndexFor(0), bay);

            c.Unlocked.Add(MainGameBuildingId.Habitat);
            c.SetSupplyDistanceFn(_ => 0);
            c.DebugSetOxygen(100);
            // Outdoor pad builders must not open the ship cutaway.
            Assert.IsTrue(c.TryPlace(5, MainGameBuildingId.Habitat, out _));
            MainGameColonist outdoor = null;
            foreach (var p in c.Roster)
                if (p.State == ColonistState.Building && !c.IsHydroRackBuilder(p)) { outdoor = p; break; }
            Assert.IsNotNull(outdoor, "habitat pad should have outdoor builders");
            Assert.IsFalse(c.IsShipInteriorColonist(outdoor));
            Assert.IsFalse(c.TryShipInteriorBayFor(outdoor, out _));
        }
    }
}
