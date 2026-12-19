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
        public const int RoverIronCost = 10;
        public const int RoverMaterialsCost = 20;
        public const int HopperIronCost = 20;
        public const int HopperMaterialsCost = 30;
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

    public enum MainGameVehicle { None = 0, PressurizedRover = 1, Hopper = 2 }

    public sealed partial class MainGameColony
    {
        /// <summary>A pressurized rover is in the garage (built from iron + Materials after the Pressurized Rover node).</summary>
        public bool HasRover { get; private set; }
        /// <summary>A hopper is on its pad (built after the Hopper node). Needed for the polar caps.</summary>
        public bool HasHopper { get; private set; }
        /// <summary>Methane and oxygen fuel burned on trips so far (stats and tests).</summary>
        public int FuelMethaneBurned { get; private set; }
        public int FuelOxygenBurned { get; private set; }

        public static string VehicleName(MainGameVehicle v) => v switch
        {
            MainGameVehicle.PressurizedRover => "pressurized rover",
            MainGameVehicle.Hopper => "hopper",
            _ => "vehicle"
        };

        /// <summary>PK 26: the hopper reaches the polar caps; a pressurized rover reaches every other neighboring sector.</summary>
        public static MainGameVehicle VehicleFor(int index)
        {
            if (index < 0 || index >= MainGamePlanetData.Sectors.Length) return MainGameVehicle.None;
            return MainGamePlanetData.Sectors[index].Specialty == MainGameSectorSpecialty.PolarIce
                ? MainGameVehicle.Hopper
                : MainGameVehicle.PressurizedRover;
        }

        static MainGameResearchId NodeForVehicle(MainGameVehicle v) =>
            v == MainGameVehicle.Hopper ? MainGameResearchId.Hopper : MainGameResearchId.PressurizedRover;

        public bool HasVehicle(MainGameVehicle v) => v == MainGameVehicle.Hopper ? HasHopper : v == MainGameVehicle.PressurizedRover && HasRover;

        bool HasRoads => Research != null && Research.IsUnlocked(MainGameResearchId.SinteredRoads);

        static int Halve(int n) => (n + 1) / 2;

        /// <summary>Fuel for one trip to <paramref name="index"/>: a founding trip, or a supply run.</summary>
        public void TripFuel(int index, bool supplyRun, out int methane, out int oxygen)
        {
            bool hop = VehicleFor(index) == MainGameVehicle.Hopper;
            methane = supplyRun ? (hop ? MainGameMobilityData.HopperSupplyMethane : MainGameMobilityData.RoverSupplyMethane)
                                : (hop ? MainGameMobilityData.HopperTripMethane : MainGameMobilityData.RoverTripMethane);
            oxygen = supplyRun ? (hop ? MainGameMobilityData.HopperSupplyOxygen : MainGameMobilityData.RoverSupplyOxygen)
                               : (hop ? MainGameMobilityData.HopperTripOxygen : MainGameMobilityData.RoverTripOxygen);
            if (HasRoads) { methane = Halve(methane); oxygen = Halve(oxygen); }
        }

        /// <summary>Shifts a founding crew spends on the way. Roads and pads take one off.</summary>
        public int TravelShifts(int index)
        {
            int n = VehicleFor(index) == MainGameVehicle.Hopper ? MainGameMobilityData.HopperTravelShifts : MainGameMobilityData.RoverTravelShifts;
            if (HasRoads) n--;
            return Math.Max(0, n);
        }

        /// <summary>Empty when the vehicle and fuel for a trip to <paramref name="index"/> are ready; otherwise the reason.</summary>
        public string WhyNoTrip(int index, bool supplyRun)
        {
            var v = VehicleFor(index);
            if (!HasVehicle(v))
            {
                bool researched = Research != null && Research.IsUnlocked(NodeForVehicle(v));
                return researched
                    ? $"Needs a {VehicleName(v)}: build one on the Planet Map (Build {VehicleName(v)}, top left)."
                    : $"Needs a {VehicleName(v)}. " + VehicleResearchHowTo(v);
            }
            int down = v == MainGameVehicle.Hopper ? HopperRepairShifts : RoverRepairShifts;
            if (down > 0)
                return $"The {VehicleName(v)} is under repair ({WeeksLeftSpan(down)} more).";
            TripFuel(index, supplyRun, out int ch4, out int o2);
            int haveCh4 = GetStock(MainGameResourceId.Methane), haveO2 = GetStock(MainGameResourceId.Oxidizer);
            if (haveCh4 < ch4 || haveO2 < o2)
                return $"Needs {ch4} methane + {o2} oxygen fuel for the {VehicleName(v)} (you have {haveCh4} + {haveO2}).";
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
            bool hop = v == MainGameVehicle.Hopper;
            iron = hop ? MainGameMobilityData.HopperIronCost : MainGameMobilityData.RoverIronCost;
            materials = hop ? MainGameMobilityData.HopperMaterialsCost : MainGameMobilityData.RoverMaterialsCost;
        }

        public string WhyCannotBuildVehicle(MainGameVehicle v)
        {
            if (v == MainGameVehicle.None) return "No vehicle.";
            if (HasVehicle(v)) return $"You already have a {VehicleName(v)}.";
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
            if (v == MainGameVehicle.Hopper) HasHopper = true; else HasRover = true;
            LastPlanetNote = v == MainGameVehicle.Hopper
                ? $"Hopper built ({iron} iron, {mats} Materials). It burns methane and oxygen to reach the polar caps."
                : $"Pressurized rover built ({iron} iron, {mats} Materials). It burns methane and oxygen to carry a crew to a neighboring sector.";
            log?.Add(LastPlanetNote);
<<<<<<< HEAD
            if (v == MainGameVehicle.PressurizedRover)
                MainGameCargoRoverParkedVisual.Refresh();
=======
            MainGameHopperCampVisual.Refresh();
>>>>>>> origin/cursor/individual-resources-mines-a406
            return true;
        }

        /// <summary>The vehicle the Planet Map's build button offers next (None when both are built or none is researched).</summary>
        public MainGameVehicle NextVehicleToBuild()
        {
            if (!HasRover && Research != null && Research.IsUnlocked(MainGameResearchId.PressurizedRover)) return MainGameVehicle.PressurizedRover;
            if (!HasHopper && Research != null && Research.IsUnlocked(MainGameResearchId.Hopper)) return MainGameVehicle.Hopper;
            return MainGameVehicle.None;
        }

        public string GarageLine()
        {
            var sb = new StringBuilder("Vehicles: ");
            sb.Append(HasRover ? (RoverRepairShifts > 0 ? $"rover under repair ({RoverRepairShifts})" : "pressurized rover ready") : "no rover");
            sb.Append(" · ").Append(HasHopper ? (HopperRepairShifts > 0 ? $"hopper under repair ({HopperRepairShifts})" : "hopper ready") : "no hopper");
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
                log?.Add($"The {VehicleName(VehicleFor(s.Index))} arrived: the {s.Def.Name} camp is founded.");
            }
        }

        void ResetMobilityForNewRun()
        {
            HasRover = false;
            HasHopper = false;
            FuelMethaneBurned = 0;
            FuelOxygenBurned = 0;
            ResetSharedHazardsForNewRun();
        }

        void CaptureMobility(MainGameColonySnapshot snap)
        {
            snap.mobilitySaved = true;
            snap.hasRover = HasRover;
            snap.hasHopper = HasHopper;
            snap.fuelMethaneBurned = FuelMethaneBurned;
            snap.fuelOxygenBurned = FuelOxygenBurned;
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
                return;
            }
            foreach (var s in planetSectors)
            {
                if (!s.Founded || s.IsHome) continue;
                if (VehicleFor(s.Index) == MainGameVehicle.Hopper) HasHopper = true;
                else HasRover = true;
            }
        }

        /// <summary>Test hook.</summary>
        public void DebugGiveVehicles(bool rover, bool hopper)
        {
            HasRover = rover;
            HasHopper = hopper;
        }
    }
}
