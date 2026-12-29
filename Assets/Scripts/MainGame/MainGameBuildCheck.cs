using System;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>Where a building stands right now at the current camp.</summary>
    public enum MainGameBuildPresence { Missing = 0, UnderConstruction = 1, Built = 2 }

    /// <summary>
    /// HGW-407 (Brian 2026-12-29): one shared "already built" check. Every build suggestion (Prologue objectives and their
    /// POWER line, guide spotlight callouts, Objective Box, decision / situation windows, colonist comments, Planet Map
    /// prompts) asks this before telling the player to build something.
    /// Built = standing on this camp's board (broken ones included: they need repair, not a new build), including
    /// buildings carried over from the Prologue. UnderConstruction = a pad / site is being built.
    /// Ship-interior equivalents count only where the design treats them as interchangeable (food: Hydroponics Racks and
    /// the Solar Greenhouse; beds: Crew Quarters and the Modular Habitat Dome).
    /// </summary>
    public sealed partial class MainGameColony
    {
        public int CountStanding(MainGameBuildingId id)
        {
            int n = 0;
            if (Board == null) return 0;
            foreach (var t in Board.Tiles)
                if (t.Building == id) n++;
            return n;
        }

        public int CountSitesOf(MainGameBuildingId id)
        {
            int n = 0;
            if (Board == null) return 0;
            foreach (var s in Board.Sites)
                if (s != null && s.Id == id) n++;
            return n;
        }

        public int FittedCrewQuartersCount()
        {
            int n = 0;
            for (int q = 0; q < CrewQuartersCount; q++)
                if (CrewQuartersStateOf(q) == MainGameHydroRackState.Complete) n++;
            return n;
        }

        public MainGameBuildPresence BuildPresence(MainGameBuildingId id, bool includeShipEquivalent = false)
        {
            bool built = CountStanding(id) > 0;
            bool queued = CountSitesOf(id) > 0;
            // The Deep-Core Mining Laser is a mine building outside the board tiles.
            if (!built && HasFinishedMaterialsMine() && IsMaterialsMineBuilding(id)) built = true;
            if (!queued && MaterialsMineUnderConstruction && IsMaterialsMineBuilding(id)) queued = true;

            if (includeShipEquivalent && ActiveCampIndex == 0)
            {
                if (id == MainGameBuildingId.Greenhouse)
                {
                    if (AnyHydroRackComplete) built = true;
                    if (HydroJobActive) queued = true;
                }
                else if (id == MainGameBuildingId.Habitat)
                {
                    if (FittedCrewQuartersCount() > 0) built = true;
                    if (CrewQuartersJobActive) queued = true;
                }
            }
            if (built) return MainGameBuildPresence.Built;
            if (queued) return MainGameBuildPresence.UnderConstruction;
            return MainGameBuildPresence.Missing;
        }

        public bool IsBuiltOrBuilding(MainGameBuildingId id, bool includeShipEquivalent = false) =>
            BuildPresence(id, includeShipEquivalent) != MainGameBuildPresence.Missing;

        public bool IsUnderConstruction(MainGameBuildingId id, bool includeShipEquivalent = false) =>
            BuildPresence(id, includeShipEquivalent) == MainGameBuildPresence.UnderConstruction;

        static bool IsMaterialsMineBuilding(MainGameBuildingId id)
        {
            var d = MainGameData.Get(id);
            return !string.IsNullOrEmpty(d.DisplayName)
                && d.DisplayName.IndexOf("Deep-Core", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Real placement cost text: "free from ship cargo" while a ship-stock prefab is left, else the Materials price.</summary>
        public string BuildCostNote(MainGameBuildingId id)
        {
            int cost = PlacementCost(id);
            if (cost <= 0) return "free from ship cargo";
            return cost + " materials";
        }
    }
}
