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

        public bool LooseGeneratorsBeingCabled()
        {
            var loose = GetPowerSummary().UnconnectedGenerators;
            if (loose.Count == 0) return false;
            foreach (int g in loose)
                if (!CableWorkPending(g)) return false;
            return true;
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
            // HGW-407 pass 2: the guided Waste Recycler is part of the Prologue load.
            if (PrologueWasteRecyclerPlanned()) kw += LoadKwFor(MainGameBuildingId.WasteRecycler);
            return kw;
        }

        /// <summary>HGW-407 pass 2: crew once the shuttle has landed.</summary>
        public int PrologueCrewAfterShuttle() => Colonists + (ShuttleLanded ? 0 : MainGameData.MainGameShuttleSize);

        /// <summary>True while the Prologue still plans one Waste Recycler for the shuttle-sized crew.</summary>
        public bool PrologueWasteRecyclerPlanned()
        {
            if (ActiveCampIndex != 0 || MainGameStep < 1 || MainGameStep >= MainGameData.MainGameSteps) return false;
            if (BuildPresence(MainGameBuildingId.WasteRecycler) != MainGameBuildPresence.Missing) return false;
            return PrologueCrewAfterShuttle() * MainGameData.WastePerColonistPerDay > WasteCapacityPerDay;
        }

        /// <summary>
        /// HGW-407 pass 2: guide the Waste Recycler during the Prologue's waiting stretches (second aquifer building,
        /// or the storm countdown), before the shuttle crew makes waste pile up. Never bypasses an unlock.
        /// </summary>
        public bool PrologueWantsWasteRecycler()
        {
            if (ContractCancelled || !PrologueWasteRecyclerPlanned()) return false;
            if (!Unlocked.Contains(MainGameBuildingId.WasteRecycler)) return false;
            if (MainGameStep == 4) { if (!SecondAquiferConstructionOnNewIce()) return false; }
            else if (MainGameStep != 5) return false;
            if (!PowerBesideOxygen()) return false;
            return GetStock(MainGameResourceId.Minerals) >= PlacementCost(MainGameBuildingId.WasteRecycler);
        }

        public string PrologueWasteRecyclerLine()
        {
            int crew = PrologueCrewAfterShuttle();
            int made = crew * MainGameData.WastePerColonistPerDay;
            string why = ShuttleLanded
                ? $"{crew} colonists make {made} waste a day and the camp handles {WasteCapacityPerDay}."
                : $"Once the shuttle lands, {crew} colonists make {made} waste a day and the camp handles {WasteCapacityPerDay}.";
            return $"Build a Waste Recycler now ({BuildCostNote(MainGameBuildingId.WasteRecycler)}, {MainGameData.WasteRecyclerPowerKw} kW). {why}";
        }

        /// <summary>Beds ready now plus beds being fitted or built.</summary>
        public int BedsReadyOrComing()
        {
            int beds = TotalBeds() + DarkDomeBeds();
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

        /// <summary>HGW-407 pass 5: beds in finished Habitat Domes that have no power yet.</summary>
        public int DarkDomeBeds()
        {
            int beds = 0;
            if (Board == null) return 0;
            foreach (var t in Board.Tiles)
                if (t.Building == MainGameBuildingId.Habitat && !t.Broken && !SiteOnTile(t.Index) && !IsPowered(t.Index))
                    beds += MainGameData.Get(MainGameBuildingId.Habitat).Beds;
            return beds;
        }

        /// <summary>HGW-407 pass 5: what to do about a finished Habitat Dome with no power.</summary>
        public string DarkDomeLine()
        {
            int beds = DarkDomeBeds();
            if (beds <= 0) return "";
            return CableWorkPendingFor(MainGameBuildingId.Habitat)
                ? $"The cord crew is cabling the Habitat Dome. Its {beds} beds open once it has power."
                : $"The Habitat Dome has no power. Right-click it and choose Connect Power to open its {beds} beds.";
        }

        /// <summary>HGW-407 pass 5: true when no Waste Recycler exists, or the ones here can't handle the crew's waste.</summary>
        public bool NeedsAnotherWasteRecycler()
        {
            if (BuildPresence(MainGameBuildingId.WasteRecycler) == MainGameBuildPresence.Missing) return true;
            int need = Roster.Count * MainGameData.WastePerColonistPerDay;
            int capacity = MainGameData.CommandPostWastePerDay + CountFinished(MainGameBuildingId.Habitat) * MainGameData.HabitatWastePerDay
                + (CountStanding(MainGameBuildingId.WasteRecycler) + CountSitesOf(MainGameBuildingId.WasteRecycler)) * MainGameData.WasteRecyclerPerDay;
            return capacity < need;
        }

        bool GeneratorAvailableToBuild(MainGameBuildingId id)
        {
            if (!Unlocked.Contains(id)) return false;
            var req = RequiredResearchForBuilding(id);
            if (req != MainGameResearchId.None && (Research == null || !Research.IsUnlocked(req))) return false;
            return true;
        }

        /// <summary>The generator the player can add next from hand, or None. Never bypasses a research lock.
        /// Prefers higher-output reactors in Age I+ instead of spamming tiny +5 kW Windmills.</summary>
        public MainGameBuildingId NextGeneratorToSuggest()
        {
            if (KilopowerInCargo && Unlocked.Contains(MainGameBuildingId.Kilopower)) return MainGameBuildingId.Kilopower;
            var sum = GetPowerSummary();
            int shortKw = sum != null ? Math.Max(sum.ColonyShortKw, sum.SplitGridShortKw) : 0;
            if (shortKw >= 25 && GeneratorAvailableToBuild(MainGameBuildingId.ColonyReactor))
                return MainGameBuildingId.ColonyReactor;
            if ((shortKw >= 10 || (TerraformChapterActive && CountFinished(MainGameBuildingId.WindTurbine) >= 2))
                && GeneratorAvailableToBuild(MainGameBuildingId.SmallReactor))
                return MainGameBuildingId.SmallReactor;
            if (GeneratorAvailableToBuild(MainGameBuildingId.SmallReactor) && TerraformChapterActive)
                return MainGameBuildingId.SmallReactor;
            if (GeneratorAvailableToBuild(MainGameBuildingId.WindTurbine)) return MainGameBuildingId.WindTurbine;
            if (GeneratorAvailableToBuild(MainGameBuildingId.Solar)) return MainGameBuildingId.Solar;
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
                ? $"Camp will need {now} kW; generators make {supply} kW."
                : $"Next builds need about {ahead} kW; generators make {supply} kW.";
            return $"{what} {add} now.";
        }

        /// <summary>HGW-407 pass 4: the generator the Prologue guide should point at now, or None.</summary>
        public MainGameBuildingId PrologueGeneratorWanted()
        {
            if (ContractCancelled || ActiveCampIndex != 0 || MainGameStep >= MainGameData.MainGameSteps) return MainGameBuildingId.None;
            if (AnyReactorScrammed()) return MainGameBuildingId.None;
            if (!string.IsNullOrEmpty(PowerAheadLine()))
            {
                var gen = NextGeneratorToSuggest();
                if (gen == MainGameBuildingId.WindTurbine)
                {
                    var req = RequiredResearchForBuilding(gen);
                    if (req != MainGameResearchId.None && (Research == null || !Research.IsUnlocked(req))) return MainGameBuildingId.None;
                    if (GetStock(MainGameResourceId.Minerals) < PlacementCost(gen)) return MainGameBuildingId.None;
                }
                return gen;
            }
            if (MainGameStep >= 1 && MainGameStep <= 2 && KilopowerInCargo && Unlocked.Contains(MainGameBuildingId.Kilopower)
                && !IsBuiltOrBuilding(MainGameBuildingId.Kilopower) && ProjectedSupplyKw() <= 0)
                return MainGameBuildingId.Kilopower;
            return MainGameBuildingId.None;
        }

        /// <summary>HGW-407 pass 3: spare kW once current and guided builds are done.</summary>
        public int SpareKwAfterBuilds() => ProjectedSupplyKw() - ProjectedLoadKw() - UpcomingGuidedLoadKw();

        bool PrepCardReady(MainGameBuildingId id)
        {
            if (!Unlocked.Contains(id) || IsBuiltOrBuilding(id)) return false;
            var req = RequiredResearchForBuilding(id);
            if (req != MainGameResearchId.None && (Research == null || !Research.IsUnlocked(req))) return false;
            return GetStock(MainGameResourceId.Minerals) >= PlacementCost(id);
        }

        /// <summary>
        /// HGW-407 pass 3: optional prep during Prologue waits, using only cards already unlocked. Display only.
        /// </summary>
        public string ProloguePrepLine()
        {
            if (ContractCancelled || ActiveCampIndex != 0 || MainGameStep >= MainGameData.MainGameSteps) return "";
            if (!string.IsNullOrEmpty(PowerAheadLine())) return "";
            // HGW-407 pass 4: only where the player can build, never in the storm, and only on power already running.
            if (MainGamePrologueGlobe.GlobeOpen || DustStormActive || AnyReactorScrammed()) return "";
            bool genComing = GeneratorKwUnderConstruction() > 0;
            if (genComing || GeneratorKwBeingCabled() > 0) return "";
            int spare = SpareKwAfterBuilds();
            if (MainGameStep <= 3)
            {
                if (KilopowerInCargo && Unlocked.Contains(MainGameBuildingId.Kilopower) && spare < 12)
                    return " Optional prep: add a spare Kilopower Unit for the builds ahead.";
                if (PrepCardReady(MainGameBuildingId.WindTurbine) && spare < 12)
                    return " Optional prep: add a Windmill for spare power.";
                return "";
            }
            foreach (var (id, why) in new[]
            {
                (MainGameBuildingId.Commons, "for the crew's days off"),
                (MainGameBuildingId.ScienceLab, "to be ready for Age I research"),
                (MainGameBuildingId.Greenhouse, "for extra food"),
            })
            {
                // One optional prep building is enough for the Prologue.
                if (IsBuiltOrBuilding(id)) return "";
                if (!PrepCardReady(id)) continue;
                int kw = LoadKwFor(id);
                string name = MainGameData.Get(id).DisplayName;
                // Leave a little headroom on the grid.
                if (spare >= kw + 4) return $" Optional prep: build {name} ({BuildCostNote(id)}, {kw} kW) {why}.";
                if (KilopowerInCargo && Unlocked.Contains(MainGameBuildingId.Kilopower))
                    return $" Optional prep: add a spare Kilopower Unit, then build {name} {why}.";
                if (PrepCardReady(MainGameBuildingId.WindTurbine))
                    return $" Optional prep: add a Windmill, then build {name} {why}.";
                return "";
            }
            return "";
        }
    }
}
