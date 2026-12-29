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

        // ── HGW-407 pass 1: guidance helpers (display only; no kW, cost or timeline changes) ──

        /// <summary>The cord crew is laying, or has queued, a cable for this tile.</summary>
        public bool CableWorkPending(int tile)
        {
            if (tile < 0) return false;
            if (cableJob != null && cableJob.Target == tile) return true;
            if (autoCableQueue.Contains(tile)) return true;
            foreach (var q in bestRouteQueue) if (q.tile == tile) return true;
            return false;
        }

        public bool CableWorkPendingFor(MainGameBuildingId id)
        {
            foreach (var t in Board.Tiles)
                if (t.Building == id && !t.Broken && CableWorkPending(t.Index)) return true;
            return false;
        }

        static int GeneratorOutputKw(MainGameBuildingId id) =>
            id == MainGameBuildingId.CommandPost || id == MainGameBuildingId.PowerCable || id == MainGameBuildingId.None
                ? 0 : MainGameData.Get(id).PowerOutput;

        /// <summary>kW of generators still being built.</summary>
        public int GeneratorKwUnderConstruction()
        {
            int kw = 0;
            foreach (var s in Board.Sites)
            {
                if (s == null) continue;
                if (s.Id == MainGameBuildingId.Solar && SolarDarkened) continue;
                kw += GeneratorOutputKw(s.Id);
            }
            return kw;
        }

        /// <summary>kW of finished generators the cord crew is cabling now.</summary>
        public int GeneratorKwBeingCabled()
        {
            int kw = 0;
            foreach (var t in Board.Tiles)
                if (IsGeneratorTile(t) && !t.Broken && GeneratorOffShipGrid(t.Index) && CableWorkPending(t.Index))
                    kw += PowerFor(t);
            return kw;
        }

        int ShipRoomsKwPending()
        {
            int kw = 0;
            if (CrewQuartersJobActive) kw += MainGameData.CrewQuartersPowerKw;
            int r = HydroJobRack();
            if (r >= 0 && HydroRackStateOf(r) == MainGameHydroRackState.Building) kw += MainGameData.HydroRackPowerKw;
            return kw;
        }

        /// <summary>kW the camp will draw once everything now being built or fitted is finished.</summary>
        public int ProjectedLoadKw()
        {
            int kw = 0;
            foreach (var t in Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || t.Broken || SiteOnTile(t.Index)) continue;
                kw += LoadKwFor(t.Building);
            }
            foreach (var s in Board.Sites)
                if (s != null) kw += LoadKwFor(s.Id);
            if (ShipTile() >= 0) kw += ShipRoomsKw() + ShipRoomsKwPending();
            return kw;
        }

        /// <summary>kW of generation standing or being built.</summary>
        public int ProjectedSupplyKw()
        {
            int kw = GeneratorKwUnderConstruction();
            foreach (var t in Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || t.Broken || SiteOnTile(t.Index)) continue;
                if (t.Building == MainGameBuildingId.Solar && SolarDarkened) continue;
                if (t.Building == MainGameBuildingId.CommandPost) { kw += Math.Max(0, PowerFor(t)); continue; }
                if (GeneratorOutputKw(t.Building) > 0) kw += PowerFor(t);
            }
            return kw;
        }

        /// <summary>Load of the guided Prologue builds that are not placed yet.</summary>
        public int UpcomingGuidedLoadKw()
        {
            if (MainGameStep < 1 || MainGameStep >= MainGameData.MainGameSteps) return 0;
            int kw = 0;
            if (!IsBuiltOrBuilding(MainGameBuildingId.Aquifer)) kw += LoadKwFor(MainGameBuildingId.Aquifer);
            if (!IsBuiltOrBuilding(MainGameBuildingId.Oxygen)) kw += LoadKwFor(MainGameBuildingId.Oxygen);
            if (MainGameStep <= 3)
            {
                int missing = MainGameData.BedsGoal - BedsReadyOrComing();
                if (missing > 0)
                {
                    int bays = (missing + MainGameData.CrewQuartersBunksPerBay - 1) / MainGameData.CrewQuartersBunksPerBay;
                    kw += bays * MainGameData.CrewQuartersPowerKw;
                }
            }
            if (MainGameStep <= 4 && CountStanding(MainGameBuildingId.Aquifer) + CountSitesOf(MainGameBuildingId.Aquifer) < 2
                && !SecondIceDrill())
                kw += LoadKwFor(MainGameBuildingId.Aquifer);
            return kw;
        }

        /// <summary>Beds ready now plus beds being fitted or built.</summary>
        public int BedsReadyOrComing()
        {
            int beds = TotalBeds();
            if (CrewQuartersJobActive) beds += MainGameData.CrewQuartersBunksPerBay;
            beds += CountSitesOf(MainGameBuildingId.Habitat) * MainGameData.Get(MainGameBuildingId.Habitat).Beds;
            return beds;
        }

        public bool HasCrewQuartersBayToFit() => !ShipJobActive && CanFitMoreCrewQuarters();

        public bool PowerFixAlreadyUnderway()
        {
            var sum = GetPowerSummary();
            if (sum.ScrammedReactors.Count > 0 || UnpoweredScienceLabTile() >= 0) return false;
            int coming = GeneratorKwUnderConstruction() + GeneratorKwBeingCabled();
            if (coming <= 0) return false;
            int shortKw = Math.Max(sum.ColonyShortKw, sum.SplitGridShortKw);
            int cabled = GeneratorKwBeingCabled();
            // Generators being cabled are already inside ColonySupplyKw.
            if (sum.ColonyShortKw > coming - cabled) return false;
            if (sum.SplitGridShortKw > coming) return false;
            foreach (int u in sum.UnconnectedConsumers)
                if (!CableWorkPending(u)) return false;
            return shortKw >= 0;
        }

        public bool BedsBeingAdded() => CrewQuartersJobActive || CountSitesOf(MainGameBuildingId.Habitat) > 0;

        /// <summary>The generator the player can add next from hand, or None. Never bypasses a research lock.</summary>
        public MainGameBuildingId NextGeneratorToSuggest()
        {
            if (KilopowerInCargo && Unlocked.Contains(MainGameBuildingId.Kilopower)) return MainGameBuildingId.Kilopower;
            if (Unlocked.Contains(MainGameBuildingId.WindTurbine)) return MainGameBuildingId.WindTurbine;
            return MainGameBuildingId.None;
        }

        /// <summary>Advance warning when the Prologue builds ahead need more kW than the generators make.</summary>
        public string PowerAheadLine()
        {
            if (ContractCancelled || MainGameStep < 1 || MainGameStep >= MainGameData.MainGameSteps) return "";
            int supply = ProjectedSupplyKw();
            if (supply <= 0) return ""; // the day-1 Kilopower line covers the first generator
            int now = ProjectedLoadKw();
            int ahead = now + UpcomingGuidedLoadKw();
            if (ahead <= supply) return "";
            var gen = NextGeneratorToSuggest();
            if (gen == MainGameBuildingId.None) return "";
            string add = gen == MainGameBuildingId.Kilopower ? "Deploy another Kilopower Unit" : "Build a Windmill";
            int need = ahead - supply;
            if (gen == MainGameBuildingId.Kilopower && need > MainGameData.KilopowerPowerOutput)
            {
                int n = Math.Min(KilopowerCargoLeft, (need + MainGameData.KilopowerPowerOutput - 1) / MainGameData.KilopowerPowerOutput);
                if (n > 1) add = $"Deploy {n} more Kilopower Units";
            }
            string what = now > supply
                ? $"The camp needs {now} kW once current builds finish, but generators make {supply} kW."
                : $"The next builds will need about {ahead} kW, but generators make {supply} kW.";
            return $"{what} {add} now so the battery doesn't drain.";
        }
    }
}
