using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    public enum BuilderSiteStatus { WaitingForCrew = 0, CrewEnRoute = 1, Working = 2 }

    /// <summary>
    /// HGW-39 (PK item 35) + HGW-41 (PK item 36): builders have to physically reach a construction site before its
    /// timer ticks. Opt-in per colony (<see cref="BuilderTravelEnabled"/>, switched on by the controller) so unit-test
    /// colonies keep their instant-crew behaviour. The walk is real time at about 1 m/s (<see cref="MainGameWalk"/>),
    /// counted down per frame by <see cref="AdvanceBuilderWalk"/>; the colony clock holds while builders are the only
    /// ones walking, so the walk never costs shifts. Ship-interior builds (hydro racks, quarters fitting) are not
    /// sites, and a site on the Command Post tile is zero distance, so both start immediately.
    /// </summary>
    public sealed partial class MainGameColony
    {
        public bool BuilderTravelEnabled;

        /// <summary>Real seconds (at 1x) the builder needs to walk from home to <paramref name="tile"/>.</summary>
        public float BuilderWalkSeconds(MainGameColonist c, int tile)
        {
            if (!BuilderTravelEnabled || c == null) return 0f;
            int home = DotHomeTile(c);
            if (home < 0 || home == tile) return 0f;
            return CampPathAdjustedWalkSeconds(home, tile, MainGameWalk.SecondsForTiles(Dist(home, tile))); // HGW-358: faster along built camp paths
        }

        void StampBuilderArrival(MainGameColonist c, int tile)
        {
            c.WalkSecondsLeft = BuilderWalkSeconds(c, tile);
            // PK 42A follow-up (Brian t517u): builders are idle (aboard the Starship) when they take the job, so the trip
            // starts with the crew lift ride down from the upper airlock. Same ride length the lift visuals use.
            if (c.WalkSecondsLeft > 0f) c.WalkSecondsLeft += BuilderLiftExitSeconds;
        }

        /// <summary>Colony seconds for one builder to leave by the upper airlock and step off the crew lift (0 without the Starship).</summary>
        public static float BuilderLiftExitSeconds => GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship
            ? StarshipCrewLift.Defaults.ExitDownSeconds(1) : 0f;

        bool buildersWereOffDuty;

        /// <summary>
        /// Back on duty after a break: builders still on their way walked back aboard for the break, so they come down the
        /// crew lift again before the rest of their walk.
        /// </summary>
        void AddLiftRideAfterBreak()
        {
            bool off = MainGameWorkday.OffDuty;
            bool resumed = buildersWereOffDuty && !off;
            buildersWereOffDuty = off;
            if (!resumed || BuilderLiftExitSeconds <= 0f) return;
            if (MainGameTimeLapse.Instance != null && MainGameTimeLapse.Instance.SimOutpacesVisuals) return;
            foreach (var c in Roster)
                if (c.State == ColonistState.Building && c.WalkSecondsLeft > 0f && !IsHydroRackBuilder(c))
                    c.WalkSecondsLeft += BuilderLiftExitSeconds;
        }

        /// <summary>Walk the crews on their way: <paramref name="scaledSeconds"/> is frame time with the game speed applied.</summary>
        public void AdvanceBuilderWalk(float scaledSeconds)
        {
            if (!BuilderTravelEnabled || scaledSeconds <= 0f) return;
            AddLiftRideAfterBreak();
            if (MainGameWorkday.OffDuty) return;
            foreach (var c in Roster)
                if (c.WalkSecondsLeft > 0f)
                    c.WalkSecondsLeft = c.State == ColonistState.Building ? Math.Max(0f, c.WalkSecondsLeft - scaledSeconds) : 0f;
        }

        bool CrewArrived(int tile)
        {
            foreach (var c in Roster)
                if (c.State == ColonistState.Building && c.JobTile == tile && c.WalkSecondsLeft > 0f)
                    return false;
            return true;
        }

        /// <summary>A pad advances this shift: full crew assigned, and everyone has reached it.</summary>
        public bool SiteCrewed(MainGameSite site)
        {
            if (!SiteCrewAssigned(site)) return false;
            return !BuilderTravelEnabled || CrewArrived(site.Tile);
        }

        /// <summary>Full crew assigned and standing on the pad right now (drives visuals and the status label).</summary>
        public bool SiteCrewOnSiteNow(MainGameSite site) => SiteCrewed(site);

        public BuilderSiteStatus SiteStatus(MainGameSite site)
        {
            if (!SiteCrewAssigned(site)) return BuilderSiteStatus.WaitingForCrew;
            return SiteCrewOnSiteNow(site) ? BuilderSiteStatus.Working : BuilderSiteStatus.CrewEnRoute;
        }

        public bool IsBuilderEnRoute(MainGameColonist c) =>
            BuilderTravelEnabled && c != null && c.State == ColonistState.Building && c.WalkSecondsLeft > 0f;

        public bool AnyBuilderEnRoute()
        {
            foreach (var c in Roster)
                if (IsBuilderEnRoute(c)) return true;
            return false;
        }

        /// <summary>A crewed site with its crew on the pad: the colony clock is running for real work.</summary>
        public bool AnySiteBeingBuilt()
        {
            foreach (var site in Board.Sites)
                if (SiteCrewOnSiteNow(site)) return true;
            return false;
        }

        public string SiteCrewNames(int tile) => NameList(CrewAt(tile, ColonistState.Building));

        public List<MainGameColonist> SiteCrew(int tile) => CrewAt(tile, ColonistState.Building);

        /// <summary>Old saves (and unit-test colonies) carry no walk time: their crews count as already on site.</summary>
        internal void MarkAllBuildersArrived()
        {
            foreach (var c in Roster) c.WalkSecondsLeft = 0f;
        }
    }
}
