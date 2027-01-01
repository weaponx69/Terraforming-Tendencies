using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>What a sector is good for (PK item 18). Only the polar and equator ones change the meters in phase 1.</summary>
    public enum MainGameSectorSpecialty
    {
        HomeCamp = 0,
        PolarIce,
        WarmEquator,
        MineralHighlands,
        LowlandBasin
    }

    /// <summary>Phase 1 numbers for the planet map (PK item 18, approved Brian t678s2514). All are TBD and can be retuned.</summary>
    public static class MainGamePlanetData
    {
        /// <summary>Real Mars air is about 0.16% oxygen (NASA Mars Fact Sheet). Not breathable.</summary>
        public const float OxygenStartPercent = 0.16f;
        public const int CampCrew = 3;
        public const int CampMaterialsCost = 20;
        /// <summary>Rations packed with a new camp: four shifts for three people.</summary>
        public const int CampRationsPacked = 84;
        /// <summary>Minimum starter rations guaranteed on the first visit to a newly founded outpost (2 weeks for 3 colonists) so Satisfaction stays above 40 through Steps 1-4 setup.</summary>
        public const int OutpostStarterRations = 42;
        public const int SupplyRunRations = 42;
        /// <summary>The home camp keeps at least this many people.</summary>
        public const int HomeMinimumCrew = 6;

        public sealed class SectorDef
        {
            public string Name;
            public MainGameSectorSpecialty Specialty;
            public Vector2 MapPos;
            public int[] Neighbors;
            string blurb;
            public string Blurb
            {
                get => MainGameRealisticPlanetData.Enabled && blurb != null ? blurb.Replace("floods at 30% water", "floods at 2% water").Replace("past 5°C", "past −20°C") : blurb;
                set => blurb = value;
            }
        }

        public static readonly SectorDef[] Sectors =
        {
            new SectorDef { Name = "Landing Basin", Specialty = MainGameSectorSpecialty.HomeCamp, MapPos = new Vector2(0f, 0f),
                Neighbors = new[] { 1, 2, 3, 4 }, Blurb = "Your prologue camp: a northern mid-latitude plain (about 45°N) chosen as the best place to survive. Buried water ice under the regolith." },
            new SectorDef { Name = "North Polar Cap", Specialty = MainGameSectorSpecialty.PolarIce, MapPos = new Vector2(0f, 128f),
                Neighbors = new[] { 0, 2, 3 }, Blurb = "Ice and frozen CO2. Hosts Polar CO2 release stations; melts cap water once water can stand; trades ice." },
            new SectorDef { Name = "Tharsis Highlands", Specialty = MainGameSectorSpecialty.MineralHighlands, MapPos = new Vector2(-330f, 0f),
                Neighbors = new[] { 0, 1, 4 }, Blurb = "Mineral highlands. Trades Materials for planetary projects. Volcanic and high: no surface water ice on the plains." },
            new SectorDef { Name = "Equatorial Belt", Specialty = MainGameSectorSpecialty.WarmEquator, MapPos = new Vector2(330f, 0f),
                Neighbors = new[] { 0, 1, 5 }, Blurb = "Warmest band. Grows rations; three times as much once the planet is past 5°C. No near-surface water ice here: only hydrated minerals." },
            new SectorDef { Name = "Hellas Lowland", Specialty = MainGameSectorSpecialty.LowlandBasin, MapPos = new Vector2(-170f, -128f),
                Neighbors = new[] { 0, 2, 5 }, Blurb = "Low basin. Trades Materials. Ice only on the rim glaciers and buried mid-latitude ground. Seas form here first: it floods at 30% water unless you build a levee or move the camp to higher ground." },
            new SectorDef { Name = "South Polar Cap", Specialty = MainGameSectorSpecialty.PolarIce, MapPos = new Vector2(170f, -128f),
                Neighbors = new[] { 3, 4 }, Blurb = "Ice and frozen CO2. Hosts Polar CO2 release stations; melts cap water once water can stand; trades ice." },
        };

        public static string SpecialtyName(MainGameSectorSpecialty s) => s switch
        {
            MainGameSectorSpecialty.HomeCamp => "Home camp",
            MainGameSectorSpecialty.PolarIce => "Polar ice",
            MainGameSectorSpecialty.WarmEquator => "Warm equator",
            MainGameSectorSpecialty.MineralHighlands => "Mineral highlands",
            MainGameSectorSpecialty.LowlandBasin => "Lowland basin",
            _ => "Sector"
        };
    }

    /// <summary>One sector on the planet map. A founded non-home sector is an outpost camp.</summary>
    public sealed class MainGamePlanetSector
    {
        public int Index;
        public bool Founded;
        public int FoundedWeek = -1;
        public int Rations;
        /// <summary>The colonists who moved here, kept whole so a later phase can bring them back.</summary>
        public List<MainGameColonistSave> Crew = new();
        /// <summary>True when the camp had no food last shift and did nothing.</summary>
        public bool Stalled;
        /// <summary>Deposit seed of this camp's hex map (0 until first visited or left).</summary>
        public int Seed;
        /// <summary>Full game snapshot (JSON) of this camp while the player is somewhere else. Empty for the camp in view.</summary>
        public string SnapshotJson = "";
        /// <summary>What this camp's own buildings made per shift when the player left it (background simulation).</summary>
        public float BgHeat;
        public float BgAir;
        public int BgIce;
        /// <summary>Materials this camp's Regolith Processors made in its last shift in view (PK 25 (a)); they keep working while you are away.</summary>
        public int BgMaterials;
        /// <summary>Weekly rations this camp's Solar Greenhouses and Hydroponic Racks grow while you are away.</summary>
        public int BgRations;
        /// <summary>Realistic terraforming (2026-12-19): Greenhouse-Gas Factories at this camp while inactive.</summary>
        public int BgGhgCount;
        public int BgGhgPowered;
        public int BgGhgSites;
        /// <summary>Slice 2 (2026-12-22): Landing Basin remote warming rig at this outpost. 0 none, 1 building, 2 online.</summary>
        public int RemoteRig;
        /// <summary>Slice 2: game hours of construction left on a remote warming rig that is building.</summary>
        public float RemoteRigHoursLeft;
        /// <summary>Slice 3 (2026-12-22): Per-camp AUTO mode — handles routine repairs, trade routes &amp; convoys; crises still surface.</summary>
        public bool AutoMode;
        /// <summary>Trade route (item 18 phase 7): the camp this outpost ships its goods to, or −1 to keep them.</summary>
        public int RouteTarget = -1;
        /// <summary>Goods delivered while the player is elsewhere; added to this camp's stock on the next visit.</summary>
        public int InboxMaterials;
        public int InboxIce;
        /// <summary>Shifts left of a flood stoppage (Hellas, phase 6).</summary>
        public int FloodShifts;
        /// <summary>PK 26 travel: shifts until the founding crew arrives (the camp is not founded until then).</summary>
        public int TravelShiftsLeft;
        /// <summary>HGW-341: realistic centuries-scale resident population of this Martian settlement.</summary>
        public long SettlementPopulation;
        /// <summary>HGW-341: organically grown residential & civic districts in mature settlements.</summary>
        public int CivicDistricts;
        /// <summary>HGW-359: residential & civic districts opened on this camp's perimeter.</summary>
        public int OpenedDistricts;
        /// <summary>HGW-359: opened districts were initialized/saved (false in older saves, which are grandfathered on load).</summary>
        public bool DistrictPlotsSaved;
        /// <summary>HGW-423: exact clicked plot indices opened by the player (empty on old saves -> migrated to 0..OpenedDistricts-1).</summary>
        public readonly List<int> OpenedDistrictPlots = new();

        public MainGamePlanetData.SectorDef Def => MainGamePlanetData.Sectors[Index];
        public bool IsHome => Def.Specialty == MainGameSectorSpecialty.HomeCamp;
    }

    [Serializable]
    public class MainGamePlanetSectorSave
    {
        public int index;
        public bool founded;
        public int foundedWeek = -1;
        public int rations;
        public bool stalled;
        public List<MainGameColonistSave> crew = new();
        public int seed;
        public string snapshotJson = "";
        public float bgHeat;
        public float bgAir;
        public int bgIce;
        public int bgMaterials;
        public int bgRations;
        public int bgGhgCount;
        public int bgGhgPowered;
        public int bgGhgSites;
        /// <summary>RouteTarget + 1, so 0 (the default in older saves) means "keeps its goods".</summary>
        public int route;
        public int inboxMaterials;
        public int inboxIce;
        public int floodShifts;
        public int travelShiftsLeft;
        /// <summary>Slice 2: Landing Basin remote warming rig (0 none, 1 building, 2 online). Older saves default to 0.</summary>
        public int remoteRig;
        public float remoteRigHoursLeft;
        /// <summary>Slice 3: per-camp AUTO mode. Older saves default cleanly to false.</summary>
        public bool autoMode;
        public long settlementPopulation;
        public int civicDistricts;
        public int openedDistricts;
        public bool districtPlotsSaved;
        public List<int> openedDistrictPlots = new();
    }

    /// <summary>
    /// Planet map and outpost camps, phase 1 of PK item 18 (approved Brian t678s2514). Every founded camp feeds the
    /// shared planet meters each shift. Later phases (planetary buildings, atmospheric loss, CO2 release, comets,
    /// biology and the oxygen climb, magnetic shield, visible changes, trade) are not built.
    /// </summary>
    public sealed partial class MainGameColony
    {
        readonly List<MainGamePlanetSector> planetSectors = NewPlanetSectors();

        public IReadOnlyList<MainGamePlanetSector> PlanetSectors => planetSectors;
        /// <summary>Planet oxygen, percent of the air. Rises only with the biology ladder (a later phase of item 18).</summary>
        public float PlanetOxygen { get; private set; } = MainGamePlanetData.OxygenStartPercent;
        public string LastPlanetNote { get; private set; } = "";

        public int FoundedCampCount
        {
            get
            {
                int n = 0;
                foreach (var s in planetSectors) if (s.Founded) n++;
                return n;
            }
        }

        static List<MainGamePlanetSector> NewPlanetSectors()
        {
            var list = new List<MainGamePlanetSector>();
            for (int i = 0; i < MainGamePlanetData.Sectors.Length; i++)
            {
                bool home = MainGamePlanetData.Sectors[i].Specialty == MainGameSectorSpecialty.HomeCamp;
                list.Add(new MainGamePlanetSector { Index = i, Founded = home, FoundedWeek = home ? 0 : -1 });
            }
            return list;
        }

        void ResetPlanetForNewRun()
        {
            planetSectors.Clear();
            planetSectors.AddRange(NewPlanetSectors());
            PlanetOxygen = MainGamePlanetData.OxygenStartPercent;
            ResetRealisticPlanet();
            LastPlanetNote = "";
            ActiveCampIndex = 0;
            LastCampReport = "";
            FreshCampPending = false;
            ResetWorksForNewRun();
            if (MainGameRealisticPlanetData.Enabled) MirrorRealisticPlanet();
            ResetMobilityForNewRun();
            ResetExploreForNewRun();
            ResetExpandSliceForNewRun();
            RestoreExploitSlice(null); // M83: new run starts on balanced Materials
            RestoreExterminateSlice(null); // M88-M92: fresh run starts clean
            RestoreRivalArc(null); // HGW-337: fresh run starts clean
        }

        bool IsNextToFoundedSector(int index)
        {
            foreach (int n in MainGamePlanetData.Sectors[index].Neighbors)
                if (n >= 0 && n < planetSectors.Count && planetSectors[n].Founded) return true;
            return false;
        }

        List<MainGameColonist> CampVolunteers()
        {
            var list = new List<MainGameColonist>();
            foreach (var c in Roster)
                if (c.State == ColonistState.Idle) list.Add(c);
            return list;
        }

        /// <summary>Empty when the camp can be founded; otherwise the reason, in plain words.</summary>
        public string WhyCannotFoundCamp(int index)
        {
            if (!TerraformChapterActive) return "Finish the prologue contract first.";
            if (index < 0 || index >= planetSectors.Count) return "No such sector.";
            var s = planetSectors[index];
            if (s.Founded) return s.IsHome ? "This is your home camp." : "You already have a camp here.";
            if (s.TravelShiftsLeft > 0) return $"The crew is on the way: arrives in {(s.TravelShiftsLeft) * 7} day{((s.TravelShiftsLeft) * 7 == 1 ? "" : "s")}.";
            if (IsSectorRivalClaimed(index)) return "Helios Extraction Combine claimed this sector — Contest Sector first.";
            if (!IsNextToFoundedSector(index)) return "Too far: found a camp in a neighboring sector first.";
            int crew = MainGamePlanetData.CampCrew;
            if (Roster.Count - crew < MainGamePlanetData.HomeMinimumCrew)
                return $"This camp needs to keep at least {MainGamePlanetData.HomeMinimumCrew} people (you have {Roster.Count}).";
            if (CampVolunteers().Count < crew)
                return $"Needs {crew} idle colonists (you have {CampVolunteers().Count}). Wait for crews to finish their jobs.";
            int mats = GetStock(MainGameResourceId.Minerals);
            if (mats < MainGamePlanetData.CampMaterialsCost)
                return $"Not enough Materials: a new camp needs {MainGamePlanetData.CampMaterialsCost} Materials and you have {mats}. " + MaterialsHowToLine();
            if (AvailableRations < MainGamePlanetData.CampRationsPacked)
                return $"Needs {MainGamePlanetData.CampRationsPacked} rations to pack (you have {AvailableRations}).";
            // PK 26: getting there takes the researched vehicle and Sabatier fuel.
            return WhyNoTrip(index, supplyRun: false);
        }

        public static string CampCostText =>
            $"{MainGamePlanetData.CampCrew} idle crew, {MainGamePlanetData.CampMaterialsCost} Materials, {MainGamePlanetData.CampRationsPacked} rations";

        /// <summary>Send part of the crew and supplies to found a camp in a neighboring sector.</summary>
        public bool TryFoundCamp(int index, List<string> log = null)
        {
            string why = WhyCannotFoundCamp(index);
            if (why.Length > 0)
            {
                LastPlanetNote = why;
                log?.Add(why);
                return false;
            }
            var s = planetSectors[index];
            var team = CampVolunteers();
            // Keep Engineers home when possible: they run the Atmosphere Processor.
            team.Sort((a, b) => ((a.Traits & ColonistTrait.Engineer) != 0).CompareTo((b.Traits & ColonistTrait.Engineer) != 0));
            var names = new List<string>();
            for (int i = 0; i < MainGamePlanetData.CampCrew; i++)
            {
                var c = team[i];
                s.Crew.Add(new MainGameColonistSave
                {
                    id = c.Id, name = c.Name ?? "", traits = (int)c.Traits, morale = c.Morale, fatigue = c.Fatigue,
                    skill = c.Skill, experience = c.Experience, upgradePoints = c.UpgradePoints,
                    endurance = c.Endurance, temperament = c.Temperament, sociability = c.Sociability,
                    resilience = c.Resilience, curiosity = c.Curiosity, age = c.Age,
                    roleXpBuilder = c.RoleXpBuilder, roleXpEngineer = c.RoleXpEngineer, roleXpSurveyor = c.RoleXpSurveyor,
                    roleXpScientist = c.RoleXpScientist, roleXpGrower = c.RoleXpGrower, roleXpHauler = c.RoleXpHauler
                });
                names.Add(c.Name);
                Roster.Remove(c);
            }
            TrySpendStock(MainGameResourceId.Minerals, MainGamePlanetData.CampMaterialsCost);
            Rations -= MainGamePlanetData.CampRationsPacked;
            s.Rations = MainGamePlanetData.CampRationsPacked;
            TripFuel(index, false, out int tripCh4, out int tripO2);
            BurnTripFuel(index, false);
            int travel = TravelShifts(index);
            s.TravelShiftsLeft = travel;
            s.Founded = travel <= 0;
            SyncColonistLocations(); // founding crew left home: travelling until they arrive
            s.FoundedWeek = Week;
            s.Stalled = false;
            s.RouteTarget = DefaultRouteFor(s.Def.Specialty);
            string trip = $"By {VehicleName(TripVehicle(index))}: {tripCh4} methane + {tripO2} oxygen fuel"
                + (travel > 0 ? $", arrives in {(travel) * 7} day{((travel) * 7 == 1 ? "" : "s")}." : ".");
            LastPlanetNote = $"{string.Join(", ", names)} left to found a camp at {s.Def.Name} ({MainGamePlanetData.SpecialtyName(s.Def.Specialty)}). {trip} {TradeRouteText(index)}";
            string tripHazard = RollTripRisk(index, supplyRun: false);
            if (tripHazard.Length > 0) LastPlanetNote += " " + tripHazard;
            log?.Add(LastPlanetNote);
            return true;
        }

        public string WhyCannotSendSupplies(int index)
        {
            if (index < 0 || index >= planetSectors.Count) return "No such sector.";
            var s = planetSectors[index];
            if (!s.Founded) return "No camp here.";
            if (s.Index == ActiveCampIndex) return "You are at this camp.";
            if (AvailableRations < MainGamePlanetData.SupplyRunRations)
                return $"Needs {MainGamePlanetData.SupplyRunRations} rations (you have {AvailableRations}).";
            return WhyNoTrip(index, supplyRun: true);
        }

        public bool TrySendSupplies(int index, List<string> log = null)
        {
            string why = WhyCannotSendSupplies(index);
            if (why.Length > 0) { LastPlanetNote = why; log?.Add(why); return false; }
            var s = planetSectors[index];
            bool byRail = HasRailLink(ActiveCampIndex, index);
            var v = TripVehicle(index);
            TripFuel(index, true, out int runCh4, out int runO2);
            int down = v == MainGameVehicle.Hopper ? HopperRepairShifts : RoverRepairShifts;
            bool useFlatbed = !byRail && HasFlatbed && (!HasVehicle(v) || down > 0
                || GetStock(MainGameResourceId.Methane) < runCh4 || GetStock(MainGameResourceId.Oxidizer) < runO2);
            if (!byRail && !useFlatbed)
                BurnTripFuel(index, true);
            Rations -= MainGamePlanetData.SupplyRunRations;
            s.Rations += MainGamePlanetData.SupplyRunRations;
            if (byRail)
                LastPlanetNote = $"Sent {MainGamePlanetData.SupplyRunRations} rations to {s.Def.Name} by Mars Rail / Maglev (0 fuel, electric).";
            else if (useFlatbed)
                LastPlanetNote = $"Sent {MainGamePlanetData.SupplyRunRations} rations to {s.Def.Name} by autonomous cargo flatbed rover (0 fuel, electric).";
            else
                LastPlanetNote = $"Sent {MainGamePlanetData.SupplyRunRations} rations to {s.Def.Name} by {VehicleName(v)} ({runCh4} methane + {runO2} oxygen fuel).";
            if (!byRail && !useFlatbed)
            {
                string runHazard = RollTripRisk(index, supplyRun: true);
                if (runHazard.Length > 0) LastPlanetNote += " " + runHazard;
            }
            log?.Add(LastPlanetNote);
            return true;
        }

        /// <summary>
        /// Each shift. Camps not in view eat from their food. A fed outpost ships its goods along its trade route (item 18
        /// phase 7) and its harvested ice counts toward liquid water once water can stand. A flooded camp stops work.
        /// Camp buildings no longer warm or thicken the planet; planetary projects do (item 18 phase 2).
        /// </summary>
        void TickPlanetCamps(List<string> log, List<string> parts)
        {
            TickTravel(log);
            TickSupplyConvoys(log, parts);
            TickCrewTransfersWeekly(log);
            TickRoverRecon(log);
            foreach (var s in planetSectors)
            {
                if (!s.Founded) continue;
                bool inView = s.Index == ActiveCampIndex;
                if (inView)
                {
                    if (s.FloodShifts > 0) s.FloodShifts--;
                    continue;
                }
                if (s.Crew.Count == 0) continue;
                int grown = RemoteWeeklyFoodYield(s);
                if (grown > 0) s.Rations += grown;
                int eat = s.Crew.Count * MainGameData.RationsPerColonistPerDay * (int)MainGameColonyTime.DaysPerWeek;
                if (s.Rations < eat)
                {
                    if (!s.Stalled)
                        log?.Add($"{s.Def.Name} camp is out of food and stopped work. Send supplies from the planet map.");
                    s.Stalled = true;
                    parts.Add($"{s.Def.Name} is out of food");
                    continue;
                }
                s.Rations -= eat;
                s.Stalled = false;
                if (s.FloodShifts > 0)
                {
                    s.FloodShifts--;
                    parts.Add($"{s.Def.Name} is flooded");
                    continue;
                }
                // PK 25 (a): the camp's Regolith Processors keep running; the Materials wait for the next visit.
                if (s.BgMaterials > 0) s.InboxMaterials += s.BgMaterials;
                if (s.BgIce > 0 && LiquidWaterPossible && !MainGameRealisticPlanetData.Enabled)
                    PlanetWater = Math.Min(MainGameWorksData.WaterCap, PlanetWater + s.BgIce * MainGameWorksData.WaterPerHarvestedIce);
                string trade = TickTrade(s);
                if (trade.Length > 0) parts.Add(trade);
            }
        }

        /// <summary>
        /// Weekly rations grown by an inactive camp's Solar Greenhouses and Hydroponic Racks.
        /// Falls back to reading the stored camp snapshot so older saves (before BgRations was saved) still grow food.
        /// </summary>
        int RemoteWeeklyFoodYield(MainGamePlanetSector s)
        {
            if (s == null || s.Crew.Count == 0) return 0;
            if (s.BgRations > 0) return s.BgRations;
            var snap = StoredCampSnapshot(s);
            var col = snap?.colony;
            if (col == null) return 0;
            int total = 0;
            static int RackYield(int state, int level, bool noWater)
            {
                if (state != 2 || noWater) return 0;
                return level >= 3 ? MainGameData.HydroRackRationsMk3
                    : level == 2 ? MainGameData.HydroRackRationsMk2
                    : MainGameData.HydroRackRationsPerWeek;
            }
            total += RackYield(col.hydroRackState, col.hydroRackLevel, col.hydroRackNoWater);
            total += RackYield(col.hydroRack2State, col.hydroRack2Level, col.hydroRack2NoWater);
            int ghCount = 0;
            if (col.tiles != null)
            {
                for (int i = 0; i < col.tiles.Count; i++)
                {
                    var t = col.tiles[i];
                    if (t != null && t.building == (int)MainGameBuildingId.Greenhouse && !t.broken)
                        ghCount += t.bypassed ? 0 : 1; // jury-rigged greenhouse counted at half below
                }
            }
            int staffed = Math.Min(ghCount, s.Crew.Count);
            if (staffed > 0)
            {
                bool hasGrower = false;
                for (int i = 0; i < s.Crew.Count; i++)
                {
                    if (s.Crew[i] != null && (((ColonistTrait)s.Crew[i].traits) & ColonistTrait.Grower) != 0)
                    { hasGrower = true; break; }
                }
                int perGh = hasGrower ? MainGameData.GreenhouseRationsPerWeek : Math.Max(1, MainGameData.GreenhouseRationsPerWeek / 2);
                int ghHalf = 0;
                for (int i = 0; i < col.tiles.Count; i++)
                {
                    var t = col.tiles[i];
                    if (t != null && t.building == (int)MainGameBuildingId.Greenhouse && !t.broken && t.bypassed) ghHalf++;
                }
                total += staffed * perGh + Math.Min(ghHalf, Math.Max(0, s.Crew.Count - staffed)) * (perGh / 2); // jury-rigged: half
            }
            return total;
        }

        public void AppendPlanetSummary(StringBuilder sb)
        {
            if (sb == null) return;
            sb.Append("Camps ").Append(FoundedCampCount).Append(" · O2 ").Append(PlanetOxygen.ToString("0.00")).AppendLine("%");
        }

        internal void CapturePlanet(MainGameColonySnapshot snap)
        {
            snap.planetOxygen = PlanetOxygen;
            snap.planetSaved = true;
            snap.activeCamp = ActiveCampIndex;
            snap.freshCampPending = FreshCampPending;
            snap.planetSectors.Clear();
            foreach (var s in planetSectors)
            {
                var save = new MainGamePlanetSectorSave
                {
                    index = s.Index, founded = s.Founded, foundedWeek = s.FoundedWeek, rations = s.Rations, stalled = s.Stalled,
                    seed = s.Seed, snapshotJson = s.SnapshotJson ?? "", bgHeat = s.BgHeat, bgAir = s.BgAir, bgIce = s.BgIce, bgMaterials = s.BgMaterials, bgRations = s.BgRations,
                    bgGhgCount = s.BgGhgCount, bgGhgPowered = s.BgGhgPowered, bgGhgSites = s.BgGhgSites,
                    route = s.RouteTarget + 1, inboxMaterials = s.InboxMaterials, inboxIce = s.InboxIce, floodShifts = s.FloodShifts,
                    travelShiftsLeft = s.TravelShiftsLeft,
                    remoteRig = s.RemoteRig, remoteRigHoursLeft = s.RemoteRigHoursLeft,
                    autoMode = s.AutoMode,
                    settlementPopulation = s.SettlementPopulation,
                    civicDistricts = s.CivicDistricts,
                    openedDistricts = s.OpenedDistricts,
                    districtPlotsSaved = s.DistrictPlotsSaved
                };
                save.crew.AddRange(s.Crew);
                save.openedDistrictPlots.AddRange(s.OpenedDistrictPlots);
                snap.planetSectors.Add(save);
            }
            CaptureWorks(snap);
            CaptureRealisticPlanet(snap);
            CaptureMobility(snap);
        }

        internal void RestorePlanet(MainGameColonySnapshot snap)
        {
            ResetPlanetForNewRun();
            RestoreWorks(snap);
            if (snap == null || !snap.planetSaved) { RestoreRealisticPlanet(snap); return; } // older saves: default map, home camp only
            PlanetOxygen = snap.planetOxygen;
            ActiveCampIndex = snap.activeCamp >= 0 && snap.activeCamp < planetSectors.Count ? snap.activeCamp : 0;
            FreshCampPending = snap.freshCampPending;
            foreach (var save in snap.planetSectors)
            {
                if (save == null || save.index < 0 || save.index >= planetSectors.Count) continue;
                var s = planetSectors[save.index];
                s.Founded = save.founded || s.IsHome;
                s.FoundedWeek = save.foundedWeek;
                s.Rations = save.rations;
                s.Stalled = save.stalled;
                s.Seed = save.seed;
                s.SnapshotJson = save.snapshotJson ?? "";
                s.BgHeat = save.bgHeat;
                s.BgAir = save.bgAir;
                s.BgIce = save.bgIce;
                s.BgMaterials = save.bgMaterials;
                s.BgRations = save.bgRations;
                s.BgGhgCount = save.bgGhgCount;
                s.BgGhgPowered = save.bgGhgPowered;
                s.BgGhgSites = save.bgGhgSites;
                s.RouteTarget = save.route - 1;
                s.InboxMaterials = save.inboxMaterials;
                s.InboxIce = save.inboxIce;
                s.FloodShifts = save.floodShifts;
                s.TravelShiftsLeft = save.travelShiftsLeft;
                s.RemoteRig = Math.Clamp(save.remoteRig, 0, 2);
                s.RemoteRigHoursLeft = Math.Max(0f, save.remoteRigHoursLeft);
                s.AutoMode = save.autoMode;
                s.SettlementPopulation = save.settlementPopulation;
                s.CivicDistricts = Math.Max(0, save.civicDistricts);
                s.OpenedDistricts = Math.Max(0, save.openedDistricts);
                s.DistrictPlotsSaved = save.districtPlotsSaved || s.OpenedDistricts > 0;
                s.OpenedDistrictPlots.Clear();
                if (save.openedDistrictPlots != null && save.openedDistrictPlots.Count > 0)
                {
                    foreach (int p in save.openedDistrictPlots)
                        if (p >= 0 && !s.OpenedDistrictPlots.Contains(p)) s.OpenedDistrictPlots.Add(p);
                    s.OpenedDistricts = Math.Max(s.OpenedDistricts, s.OpenedDistrictPlots.Count);
                }
                else
                {
                    for (int pi = 0; pi < s.OpenedDistricts; pi++) s.OpenedDistrictPlots.Add(pi);
                }
                s.Crew.Clear();
                if (save.crew != null) s.Crew.AddRange(save.crew);
            }
            RestoreMobility(snap);
            RestoreRealisticPlanet(snap);
            MergeFmvBriefingsPlayedAtOtherCamps(); // HGW-236: briefings play once per playthrough, not once per camp
        }
    }
}
