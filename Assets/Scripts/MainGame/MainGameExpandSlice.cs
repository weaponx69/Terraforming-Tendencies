using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// 4X eXpand slice (M78, M80, M81).
    /// M78: founded camp count for the HUD "Camps x/6" indicator and the one-line second-camp hint.
    /// M80: sector claim state on the Planet Map (owned / frontier surveyed / frontier unclaimed / unexplored).
    /// M81: one-time Corporate Immigration Shuttle beat while the colony pushes toward Population 24.
    /// </summary>
    public enum MainGameSectorClaim
    {
        Owned = 0,
        FrontierSurveyed,
        FrontierUnclaimed,
        Unexplored
    }

    public sealed partial class MainGameColony
    {
        public const int MaxPlanetCamps = 6;
        /// <summary>M81: crew aboard the Corporate Immigration Shuttle.</summary>
        public const int ImmigrationShuttleCrew = 6;
        /// <summary>M81: the beat opens once this many people live on Mars and Population 24 is still ahead.</summary>
        public const int ImmigrationShuttleMinPopulation = 18;

        int sectorSurveyedMask;
        bool immigrationShuttleSaved;
        bool immigrationShuttleResolved;
        bool immigrationShuttleHeld;

        public int SectorSurveyedMask => sectorSurveyedMask;

        /// <summary>M80: the player scouted this sector (selected it on the Planet Map, or rover recon from a neighboring camp).</summary>
        public bool IsSectorSurveyed(int index) => index >= 0 && index < 31 && (sectorSurveyedMask & (1 << index)) != 0;

        public void MarkSectorSurveyed(int index)
        {
            if (index < 0 || index >= planetSectors.Count || index >= 31) return;
            sectorSurveyedMask |= 1 << index;
        }

        /// <summary>M80: rover recon from the camp in view surveys the neighboring sectors.</summary>
        public void MarkNeighborSectorsSurveyed(int from)
        {
            if (from < 0 || from >= MainGamePlanetData.Sectors.Length) return;
            foreach (int n in MainGamePlanetData.Sectors[from].Neighbors) MarkSectorSurveyed(n);
        }

        public bool SectorBordersFounded(int index)
        {
            if (index < 0 || index >= planetSectors.Count) return false;
            foreach (int n in MainGamePlanetData.Sectors[index].Neighbors)
                if (n >= 0 && n < planetSectors.Count && planetSectors[n].Founded) return true;
            return false;
        }

        public MainGameSectorClaim SectorClaim(int index)
        {
            if (index < 0 || index >= planetSectors.Count) return MainGameSectorClaim.Unexplored;
            if (planetSectors[index].Founded) return MainGameSectorClaim.Owned;
            if (!SectorBordersFounded(index)) return MainGameSectorClaim.Unexplored;
            return IsSectorSurveyed(index) ? MainGameSectorClaim.FrontierSurveyed : MainGameSectorClaim.FrontierUnclaimed;
        }

        // ── M81 Corporate Immigration Shuttle ───────────────────────────────

        public bool ImmigrationShuttleResolved => immigrationShuttleResolved;
        public bool ImmigrationShuttleHeld => immigrationShuttleHeld;

        /// <summary>Population 24 is still ahead on the goal ladder.</summary>
        bool Population24Ahead()
        {
            int idx = MainGameWorksData.GoalIndex("pop24");
            return idx < 0 || TerraformMilestone <= idx;
        }

        public bool ImmigrationShuttleBeatDue()
        {
            if (!TerraformChapterActive || ContractCancelled) return false;
            if (immigrationShuttleResolved) return false;
            if (!Population24Ahead()) return false;
            int pop = PopulationTotal;
            return pop >= ImmigrationShuttleMinPopulation && pop < 24;
        }

        /// <summary>Free beds across every founded camp (the shuttle lands at the camp in view).</summary>
        public int FreeBedsHere => FreeBeds;

        public bool ImmigrationShuttleReady(out int freeBeds, out bool foodOk)
        {
            freeBeds = FreeBeds;
            foodOk = FoodRunwayFor(Roster.Count + ImmigrationShuttleCrew);
            return freeBeds >= ImmigrationShuttleCrew && foodOk;
        }

        public string ImmigrationShuttleReadinessLine()
        {
            bool ready = ImmigrationShuttleReady(out int freeBeds, out bool foodOk);
            string beds = $"Free beds here: {freeBeds} of {ImmigrationShuttleCrew} needed (beds {Roster.Count}/{TotalBeds()})";
            string food = foodOk ? "Food: enough for 21 days with the new crew" : "Food: would run short within 21 days with the new crew";
            return $"{beds}  ·  {food}  ·  People {PopulationTotal} of 24" + (ready ? "" : "  ·  NOT READY");
        }

        /// <summary>Land the shuttle crew at the camp in view. tight = accepted while beds or food are short.</summary>
        public bool AcceptImmigrationShuttle(bool tight, out string message)
        {
            message = "";
            if (immigrationShuttleResolved) { message = "The immigration shuttle was already decided."; return false; }
            bool ready = ImmigrationShuttleReady(out _, out _);
            if (!ready && !tight) { message = "Not enough beds or food yet. Hold the shuttle, or accept with tight rations."; return false; }
            var names = new List<string>();
            var fams = MainGamePopulationData.FamilyNames;
            for (int k = 0; k < ImmigrationShuttleCrew; k++)
            {
                var c = AddNewcomer(NeededTrait(k), MainGameData.ColonistSkillTrained, 24 + (SettlersLanded * 5) % 13,
                    fams[(SettlersLanded + k) % fams.Length]);
                names.Add(c.Name);
                SettlersLanded++;
            }
            immigrationShuttleResolved = true;
            immigrationShuttleHeld = false;
            immigrationShuttleSaved = true;
            SyncColonistLocations();
            message = $"Corporate immigration shuttle landed: {string.Join(", ", names)} joined {SiteDisplayName(ActiveCampIndex)}. People {PopulationTotal}, beds here {Roster.Count}/{TotalBeds()}."
                + (ready ? "" : " Beds or food are tight: build Habitat Domes and grow more food.");
            LastPopulationNote = message;
            return true;
        }

        public void HoldImmigrationShuttle()
        {
            if (immigrationShuttleResolved) return;
            immigrationShuttleHeld = true;
            immigrationShuttleSaved = true;
            RememberShuttleHold();
        }

        void EvaluateImmigrationShuttleTrigger()
        {
            if (!immigrationShuttleResolved && TerraformChapterActive && (!Population24Ahead() || PopulationTotal >= 24))
            {
                // Population 24 already reached (older saves): the beat has passed, never pop it late.
                immigrationShuttleResolved = true;
                immigrationShuttleSaved = true;
            }
            if (!ImmigrationShuttleBeatDue()) return;
            int site = ActiveCampIndex;
            if (!IsSiteInhabited(site)) return;
            if (HasWindowFor(site, MainGameEventCardKind.ImmigrationShuttle)) return;
            if (IsOnCooldown(site, MainGameEventCardKind.ImmigrationShuttle)) return;
            if (!ShuttleHoldOver()) return;
            if (immigrationShuttleHeld) RememberShuttleHold(); // one ask per change
            if (immigrationShuttleHeld && Application.isPlaying && GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing)
                GeoscapeCampAlert("IMMIGRATION SHUTTLE", "The shuttle is ready to ask again", "Your camp has changed since you held the shuttle. Answer it at camp.", site);
            EnqueueEventWindow(new MainGameDecisionWindowEntry
            {
                kind = (int)MainGameEventCardKind.ImmigrationShuttle,
                siteIndex = site,
                siteName = SiteDisplayName(site),
                hasDeadline = false,
                deadlineHoursLeft = -1f,
                priority = 2,
                createdWeek = Week
            });
        }

        bool ImmigrationShuttleWindowValid(MainGameDecisionWindowEntry e) =>
            e != null && ImmigrationShuttleBeatDue() && e.siteIndex == ActiveCampIndex;

        // ── Save / Load ─────────────────────────────────────────────────────

        void ResetExpandSliceForNewRun()
        {
            sectorSurveyedMask = 0;
            immigrationShuttleSaved = false;
            immigrationShuttleResolved = false;
            immigrationShuttleHeld = false;
        }

        internal void CaptureExpandSlice(MainGameColonySnapshot snap)
        {
            if (snap == null) return;
            snap.expandSliceSaved = true;
            snap.sectorSurveyedMask = sectorSurveyedMask;
            snap.immigrationShuttleResolved = immigrationShuttleResolved;
            snap.immigrationShuttleHeld = immigrationShuttleHeld;
        }

        internal void RestoreExpandSlice(MainGameColonySnapshot snap)
        {
            ResetExpandSliceForNewRun();
            if (snap == null || !snap.expandSliceSaved) return; // older saves: nothing surveyed, shuttle not yet offered
            sectorSurveyedMask = snap.sectorSurveyedMask;
            immigrationShuttleResolved = snap.immigrationShuttleResolved;
            immigrationShuttleHeld = snap.immigrationShuttleHeld;
            immigrationShuttleSaved = true;
            MergeExpandSliceFromOtherCamps(); // surveys and the shuttle beat are per playthrough, not per camp
        }

        /// <summary>The shuttle beat and sector surveys belong to the whole playthrough, not one camp.</summary>
        internal void MergeExpandSliceFromOtherCamps()
        {
            foreach (var sector in planetSectors)
            {
                if (sector == null || string.IsNullOrEmpty(sector.SnapshotJson)) continue;
                MainGameGameSnapshot stored;
                try { stored = JsonUtility.FromJson<MainGameGameSnapshot>(sector.SnapshotJson); }
                catch (Exception) { continue; }
                var c = stored?.colony;
                if (c == null || !c.expandSliceSaved) continue;
                sectorSurveyedMask |= c.sectorSurveyedMask;
                if (c.immigrationShuttleResolved) immigrationShuttleResolved = true;
                if (c.immigrationShuttleHeld) immigrationShuttleHeld = true;
            }
        }
    }
}

