using System;
using System.Collections.Generic;
using System.Text;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK 26 steps (c)-(d), Mobility tier (APPROVED 2026-12-04, Brian t9u; started on "Build the rovers, hopper and
    /// fuel-based camp travel next"). Starting values, TBD after Brian's Play.
    /// </summary>
    public static class MainGameMobilityData
    {
        // PR B (Item 74) Tier 1: unmanned Autonomous Cargo Flatbed Rover (starting values).
        public const int FlatbedIronCost = 4;
        public const int FlatbedMaterialsCost = 10;
        public const int FlatbedTravelShifts = 1;
        public const int FlatbedPolarTravelShifts = 2;
        // Tier 2: Pressurized Rover.
        public const int RoverIronCost = 10;
        public const int RoverMaterialsCost = 20;
        // Tier 3: Hopper.
        public const int HopperIronCost = 20;
        public const int HopperMaterialsCost = 30;
        // PR B (Item 74) Tier 4: Mars Rail / Maglev Line link between two founded camps (starting values).
        public const int RailIronCost = 30;
        public const int RailMaterialsCost = 50;
        /// <summary>Methane : oxygen is 1 : 2, the same ratio the Sabatier plant makes (CH4 + 2 O2).</summary>
        public const int RoverTripMethane = 4;
        public const int RoverTripOxygen = 8;
        public const int HopperTripMethane = 10;
        public const int HopperTripOxygen = 20;
        public const int RoverSupplyMethane = 2;
        public const int RoverSupplyOxygen = 4;
        public const int HopperSupplyMethane = 4;
        public const int HopperSupplyOxygen = 8;
        /// <summary>Shifts a founding crew is on the way (PK 26: about 1 for a rover trip, 2 for a hopper to a pole).</summary>
        public const int RoverTravelShifts = 1;
        public const int HopperTravelShifts = 2;
    }

    public enum MainGameVehicle { None = 0, PressurizedRover = 1, Hopper = 2, AutonomousFlatbed = 3 }

    public sealed partial class MainGameColony
    {
        /// <summary>PR B Tier 1: an unmanned electric Autonomous Cargo Flatbed Rover is ready for inter-camp supply convoys.</summary>
        public bool HasFlatbed { get; private set; }
        /// <summary>A pressurized rover is in the garage (built from iron + Materials after the Pressurized Rover node).</summary>
        public bool HasRover { get; private set; }
        /// <summary>A hopper is on its pad (built after the Hopper node). Needed for the polar caps.</summary>
        public bool HasHopper { get; private set; }
        /// <summary>Methane and oxygen fuel burned on trips so far (stats and tests).</summary>
        public int FuelMethaneBurned { get; private set; }
        public int FuelOxygenBurned { get; private set; }

        public static string VehicleName(MainGameVehicle v) => v switch
        {
            MainGameVehicle.AutonomousFlatbed => "autonomous cargo flatbed rover",
            MainGameVehicle.PressurizedRover => "pressurized rover",
            MainGameVehicle.Hopper => "hopper",
            _ => "vehicle"
        };

        /// <summary>
        /// Brian 2026-12-30: a polar sector normally wants the Hopper, but a colony that has a Pressurized Rover and no Hopper
        /// can still send the rover there (slower). Never hard-block with "Needs a hopper" when the rover is available.
        /// </summary>
        public MainGameVehicle TripVehicle(int index)
        {
            var v = VehicleFor(index);
            if (v == MainGameVehicle.Hopper && !HasHopper) return MainGameVehicle.PressurizedRover;
            return v;
        }

        /// <summary>Polar trip driven overland by the Pressurized Rover because no Hopper is built.</summary>
        public bool RoverPolarTrip(int index) => VehicleFor(index) == MainGameVehicle.Hopper && TripVehicle(index) == MainGameVehicle.PressurizedRover;

        /// <summary>PK 26: the hopper reaches the polar caps; a pressurized rover reaches every other neighboring sector.</summary>
        public static MainGameVehicle VehicleFor(int index)
        {
            if (index < 0 || index >= MainGamePlanetData.Sectors.Length) return MainGameVehicle.None;
            return MainGamePlanetData.Sectors[index].Specialty == MainGameSectorSpecialty.PolarIce
                ? MainGameVehicle.Hopper
                : MainGameVehicle.PressurizedRover;
        }

        static MainGameResearchId NodeForVehicle(MainGameVehicle v) => v switch
        {
            MainGameVehicle.AutonomousFlatbed => MainGameResearchId.AutonomousFlatbed,
            MainGameVehicle.Hopper => MainGameResearchId.Hopper,
            _ => MainGameResearchId.PressurizedRover
        };

        public bool HasVehicle(MainGameVehicle v) => v switch
        {
            MainGameVehicle.AutonomousFlatbed => HasFlatbed,
            MainGameVehicle.Hopper => HasHopper,
            MainGameVehicle.PressurizedRover => HasRover,
            _ => false
        };

        bool HasRoads => Research != null && Research.IsUnlocked(MainGameResearchId.SinteredRoads);

        static int Halve(int n) => (n + 1) / 2;

        /// <summary>Fuel for one trip to <paramref name="index"/>: a founding trip, or a supply run.</summary>
        public void TripFuel(int index, bool supplyRun, out int methane, out int oxygen)
        {
            // Tier 4 Mars Rail / Maglev Line: zero-methane electric convoys between linked camps.
            if (supplyRun && HasRailLink(ActiveCampIndex, index))
            {
                methane = 0; oxygen = 0; return;
            }
            bool hop = TripVehicle(index) == MainGameVehicle.Hopper;
            methane = supplyRun ? (hop ? MainGameMobilityData.HopperSupplyMethane : MainGameMobilityData.RoverSupplyMethane)
                                : (hop ? MainGameMobilityData.HopperTripMethane : MainGameMobilityData.RoverTripMethane);
            oxygen = supplyRun ? (hop ? MainGameMobilityData.HopperSupplyOxygen : MainGameMobilityData.RoverSupplyOxygen)
                               : (hop ? MainGameMobilityData.HopperTripOxygen : MainGameMobilityData.RoverTripOxygen);
            if (HasRoads) { methane = Halve(methane); oxygen = Halve(oxygen); }
        }

        /// <summary>Shifts a founding crew spends on the way. Roads and pads take one off.</summary>
        public int TravelShifts(int index)
        {
            int n = TripVehicle(index) == MainGameVehicle.Hopper ? MainGameMobilityData.HopperTravelShifts : MainGameMobilityData.RoverTravelShifts;
            if (RoverPolarTrip(index)) n += MainGameMobilityData.RoverTravelShifts + 1; // overland polar drive is slower than a hop
            if (HasRoads) n--;
            return Math.Max(0, n);
        }

        /// <summary>Empty when the vehicle and fuel for a trip to <paramref name="index"/> are ready; otherwise the reason.</summary>
        public string WhyNoTrip(int index, bool supplyRun)
        {
            // PR B Tier 4 Mars Rail: zero-fuel electric supply runs between rail-linked camps.
            if (supplyRun && HasRailLink(ActiveCampIndex, index)) return "";
            var v = TripVehicle(index);
            if (!HasVehicle(v))
            {
                // PR B Tier 1: unmanned electric Flatbed Rover can still run supply convoys without a crewed Rover/Hopper.
                if (supplyRun && HasFlatbed) return "";
                bool researched = Research != null && Research.IsUnlocked(NodeForVehicle(v));
                return researched
                    ? $"Needs a {VehicleName(v)}: build one on the Planet Map (Build {VehicleName(v)}, top left)."
                    : $"Needs a {VehicleName(v)}. " + VehicleResearchHowTo(v);
            }
            int down = v == MainGameVehicle.Hopper ? HopperRepairShifts : RoverRepairShifts;
            if (down > 0)
            {
                if (supplyRun && HasFlatbed) return "";
                return $"The {VehicleName(v)} is under repair ({WeeksLeftSpan(down)} more).";
            }
            TripFuel(index, supplyRun, out int ch4, out int o2);
            int haveCh4 = GetStock(MainGameResourceId.Methane), haveO2 = GetStock(MainGameResourceId.Oxidizer);
            if (haveCh4 < ch4 || haveO2 < o2)
            {
                if (supplyRun && HasFlatbed) return "";
                return $"Needs {ch4} methane + {o2} oxygen fuel for the {VehicleName(v)} (you have {haveCh4} + {haveO2}).";
            }
            return "";
        }

        void BurnTripFuel(int index, bool supplyRun)
        {
            TripFuel(index, supplyRun, out int ch4, out int o2);
            TrySpendStock(MainGameResourceId.Methane, ch4);
            TrySpendStock(MainGameResourceId.Oxidizer, o2);
            FuelMethaneBurned += ch4;
            FuelOxygenBurned += o2;
        }

        public static void VehicleCost(MainGameVehicle v, out int iron, out int materials)
        {
            if (v == MainGameVehicle.AutonomousFlatbed)
            {
                iron = MainGameMobilityData.FlatbedIronCost;
                materials = MainGameMobilityData.FlatbedMaterialsCost;
                return;
            }
            bool hop = v == MainGameVehicle.Hopper;
            iron = hop ? MainGameMobilityData.HopperIronCost : MainGameMobilityData.RoverIronCost;
            materials = hop ? MainGameMobilityData.HopperMaterialsCost : MainGameMobilityData.RoverMaterialsCost;
        }

        public string WhyCannotBuildVehicle(MainGameVehicle v)
        {
            if (v == MainGameVehicle.None) return "No vehicle.";
            if (HasVehicle(v)) return $"You already have a {VehicleName(v)}.";
            if (HasPendingVehiclePrint(v)) return $"{VehicleName(v)} is already printing at your Workshop/Foundry.";
            var node = NodeForVehicle(v);
            if (Research == null || !Research.IsUnlocked(node)) return VehicleResearchHowTo(v);
            VehicleCost(v, out int iron, out int mats);
            int haveIron = GetStock(MainGameResourceId.Iron), haveMats = GetStock(MainGameResourceId.Minerals);
            if (haveIron < iron || haveMats < mats)
                return $"A {VehicleName(v)} needs {iron} iron + {mats} Materials (you have {haveIron} + {haveMats}).";
            return "";
        }

        public bool TryBuildVehicle(MainGameVehicle v, List<string> log = null)
        {
            string why = WhyCannotBuildVehicle(v);
            if (why.Length > 0) { LastPlanetNote = why; log?.Add(why); return false; }
            VehicleCost(v, out int iron, out int mats);
            TrySpendStock(MainGameResourceId.Iron, iron);
            TrySpendStock(MainGameResourceId.Minerals, mats);
            if (LocalPrintingMandatory)
            {
                var ord = EnqueueVehiclePrintOrder(v, mats, iron);
                int days = (int)Math.Ceiling(ord.hoursTotal / 24f);
                LastPlanetNote = $"Queued {VehicleName(v)} for local 3D printing ({days} days, {FabricationTierName(ord.Tier)}).";
                log?.Add(LastPlanetNote);
                return true;
            }
            if (v == MainGameVehicle.AutonomousFlatbed) HasFlatbed = true;
            else if (v == MainGameVehicle.Hopper) HasHopper = true;
            else HasRover = true;
            LastPlanetNote = v switch
            {
                MainGameVehicle.AutonomousFlatbed => $"Autonomous cargo flatbed rover built ({iron} iron, {mats} Materials). Unmanned electric hauler: runs zero-fuel supply convoys between camps.",
                MainGameVehicle.Hopper => $"Hopper built ({iron} iron, {mats} Materials). It burns methane and oxygen to reach the polar caps.",
                _ => $"Pressurized rover built ({iron} iron, {mats} Materials). It burns methane and oxygen to carry a crew to a neighboring sector."
            };
            log?.Add(LastPlanetNote);
            MainGameHopperCampVisual.Refresh();
            if (v == MainGameVehicle.AutonomousFlatbed || v == MainGameVehicle.PressurizedRover)
                MainGameCargoRoverParkedVisual.Refresh();
            return true;
        }

        /// <summary>The vehicle the Planet Map's build button offers next (None when both are built or none is researched).</summary>
        public MainGameVehicle NextVehicleToBuild()
        {
            if (!HasFlatbed && Research != null && Research.IsUnlocked(MainGameResearchId.AutonomousFlatbed)) return MainGameVehicle.AutonomousFlatbed;
            if (!HasRover && Research != null && Research.IsUnlocked(MainGameResearchId.PressurizedRover)) return MainGameVehicle.PressurizedRover;
            if (!HasHopper && Research != null && Research.IsUnlocked(MainGameResearchId.Hopper)) return MainGameVehicle.Hopper;
            return MainGameVehicle.None;
        }

        public string GarageLine()
        {
            var sb = new StringBuilder("Transport: ");
            sb.Append(HasFlatbed ? "flatbed ready (electric)" : "no flatbed");
            sb.Append(" · ").Append(HasRover ? (RoverRepairShifts > 0 ? $"rover under repair ({RoverRepairShifts})" : "pressurized rover ready") : "no rover");
            sb.Append(" · ").Append(HasHopper ? (HopperRepairShifts > 0 ? $"hopper under repair ({HopperRepairShifts})" : "hopper ready") : "no hopper");
            if (RailLinkCount > 0) sb.Append($" · {RailLinkCount} maglev link{(RailLinkCount == 1 ? "" : "s")}");
            sb.Append(" · fuel ").Append(GetStock(MainGameResourceId.Methane)).Append(" methane + ")
              .Append(GetStock(MainGameResourceId.Oxidizer)).Append(" oxygen");
            if (HasRoads) sb.Append(" · roads and pads: half fuel, 7 days faster");
            return sb.ToString();
        }

        /// <summary>Crews on the way arrive at the end of the shift their trip runs out.</summary>
        void TickTravel(List<string> log)
        {
            foreach (var s in planetSectors)
            {
                if (s.Founded || s.TravelShiftsLeft <= 0) continue;
                s.TravelShiftsLeft--;
                if (s.TravelShiftsLeft > 0) continue;
                s.Founded = true;
                s.FoundedWeek = Week;
                if (s.Index != ActiveCampIndex && !s.AutoMode)
                {
                    s.AutoMode = true; // HGW-342: trade routes stay a player decision
                }
                log?.Add($"The {VehicleName(TripVehicle(s.Index))} arrived: the {s.Def.Name} camp is founded.");
                SyncColonistLocations(); // founding crew arrived: now on that camp's roster
                QueueOutpostFoundedCutscene(s.Def.Name, FormatSpecialtyLabel(s.Def.Specialty));
            }
        }

        void ResetMobilityForNewRun()
        {
            HasFlatbed = false;
            HasRover = false;
            HasHopper = false;
            FuelMethaneBurned = 0;
            FuelOxygenBurned = 0;
            ResetTransportForNewRun();
            ResetCrewTransfers();
            ResetSharedHazardsForNewRun();
        }

        void CaptureMobility(MainGameColonySnapshot snap)
        {
            snap.mobilitySaved = true;
            snap.transportSaved = true;
            snap.hasFlatbed = HasFlatbed;
            snap.hasRover = HasRover;
            snap.hasHopper = HasHopper;
            snap.fuelMethaneBurned = FuelMethaneBurned;
            snap.fuelOxygenBurned = FuelOxygenBurned;
            CaptureTransport(snap);
            CaptureCrewTransfers(snap);
            CaptureSharedHazards(snap);
        }

        /// <summary>Older saves made before vehicles: a camp they already founded keeps its way there.</summary>
        void RestoreMobility(MainGameColonySnapshot snap)
        {
            ResetMobilityForNewRun();
            RestoreSharedHazards(snap);
            if (snap == null) return;
            if (snap.mobilitySaved)
            {
                HasRover = snap.hasRover;
                HasHopper = snap.hasHopper;
                FuelMethaneBurned = snap.fuelMethaneBurned;
                FuelOxygenBurned = snap.fuelOxygenBurned;
            }
            else
            {
                foreach (var s in planetSectors)
                {
                    if (!s.Founded || s.IsHome) continue;
                    if (VehicleFor(s.Index) == MainGameVehicle.Hopper) HasHopper = true;
                    else HasRover = true;
                }
            }
            if (snap.transportSaved)
            {
                HasFlatbed = snap.hasFlatbed;
                RestoreTransport(snap);
            }
            else
            {
                // Pre-PR B save migration: auto-unlock & grant Tier 1 Autonomous Flatbed Rover for saves that already reached
                // Pressurized Rover / Hopper or founded a second camp, so players (and stranded outposts) can use it immediately.
                bool reachedLater = HasRover || HasHopper || FoundedCampCount > 1
                    || (Research != null && (Research.IsUnlocked(MainGameResearchId.PressurizedRover) || Research.IsUnlocked(MainGameResearchId.Hopper)));
                if (reachedLater)
                {
                    Research?.Grant(MainGameResearchId.AutonomousFlatbed);
                    HasFlatbed = true;
                }
            }
            RestoreCrewTransfers(snap);
        }

        /// <summary>Test hook.</summary>
        public void DebugGiveVehicles(bool rover, bool hopper)
        {
            HasRover = rover;
            HasHopper = hopper;
        }

        public void DebugGiveVehicles(bool flatbed, bool rover, bool hopper)
        {
            HasFlatbed = flatbed;
            HasRover = rover;
            HasHopper = hopper;
        }
    }
}
