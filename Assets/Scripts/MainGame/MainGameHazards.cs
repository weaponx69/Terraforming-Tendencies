using System;
using System.Collections.Generic;
using System.Text;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>What kind of card a play is, for its hazard (PK "Card disasters", approved Brian t19u + t20u).</summary>
    public enum MainGameRiskCategory
    {
        None = 0,
        Mining,
        Vehicles,
        Fuel,
        Habitat,
        Greenhouse,
        Power,
        Equipment,
        Project
    }

    /// <summary>Hazards that can follow a card play. Saves store the int: new values go last.</summary>
    public enum MainGameHazard
    {
        None = 0,
        CaveIn,
        VehicleBreakdown,
        StrandedCrew,
        RoughLanding,
        MethaneFire,
        PressureBlowout,
        PressureLeak,
        CropWilt,
        PowerOutage,
        CoolantFault,
        EquipmentBreakdown,
        Marsquake,
        SolarRadiationStorm,
        MeteoriteImpact,
        GroundThaw, // PK t606u: thawed ground shifts an unpiled foundation (MainGameThawGround.cs)
        Flood // PK t606u: the Hellas flood in the camp view (offline, no repair; back when it drains)
    }

    /// <summary>A hazard a strong card scheduled: it strikes when <see cref="ShiftsLeft"/> runs out.</summary>
    public sealed class MainGameImpendingHazard
    {
        public MainGameHazard Kind;
        public int ShiftsLeft;
        public string Source = "";
    }

    /// <summary>One row of the shared risk table.</summary>
    public struct MainGameCardRisk
    {
        public MainGameRiskCategory Category;
        public MainGameHazard Hazard;
        /// <summary>Chance per play after the rarity multiplier (0..MaxChance).</summary>
        public float Chance;
        /// <summary>Strong or rare cards: the hazard is announced and strikes <see cref="MainGameHazardData.ImpendingLeadShifts"/> later.</summary>
        public bool Strong;
        /// <summary>Recent plays in this category (strain, 0..MaxStrain); each point raises the chance.</summary>
        public int Strain;
        /// <summary>Chance before strain (rarity and roads applied); equals Chance when Strain is 0.</summary>
        public float BaseChance;
    }

    /// <summary>Recent plays in one risk category (or one route type) and the shifts since the last play.</summary>
    public sealed class MainGameStrain
    {
        public int Strain;
        public int Quiet;
    }

    /// <summary>
    /// The shared risk table (PK "Card disasters"). Starter odds, TBD after Brian's Play. Everyday cards stay at a few
    /// percent; strong cards carry a bigger, announced cost. Hazards start only after the prologue is complete.
    /// </summary>
    public static class MainGameHazardData
    {
        // Per-play chances for everyday building cards (Common rarity).
        public const float MiningChance = 0.06f;       // Regolith Processor, mines: cave-in
        public const float AquiferChance = 0.04f;      // Ice Aquifer drill: drill-hole cave-in
        public const float SabatierChance = 0.05f;     // methane fire
        public const float Co2CollectorChance = 0.04f; // pressure blowout
        public const float HabitatChance = 0.03f;      // pressure leak (Habitat Dome, Commons dome)
        public const float GreenhouseChance = 0.04f;   // crop wilt
        public const float SolarChance = 0.02f;        // power outage
        public const float WindChance = 0.03f;         // power outage
        public const float EquipmentChance = 0.02f;    // Atmosphere Processor, Science Lab: equipment breakdown
        /// <summary>Strong building: the Small Nuclear Reactor schedules a coolant fault.</summary>
        public const float ReactorChance = 0.15f;

        // General hazards, rolled once per building or project card play on top of the card's own risk.
        public const float MarsquakeChance = 0.010f;
        public const float RadiationStormChance = 0.010f;
        public const float MeteoriteChance = 0.004f;

        // Vehicle trips (rover: breakdown or stranded crew; hopper: rough landing). Sintered roads halve them.
        public const float RoverTripChance = 0.06f;
        public const float RoverSupplyChance = 0.04f;
        public const float HopperTripChance = 0.08f;
        public const float HopperSupplyChance = 0.05f;
        public const float RoadsVehicleMultiplier = 0.5f;

        // Planetary projects are strong cards: the hazard is announced ahead.
        public const int ImpendingLeadShifts = 3;
        public const float MaxChance = 0.50f;

        // Stacking (Brian t22s1): each recent play in a category adds strain; each point adds +50% of the base chance,
        // capped at 3x base (4 points) and at MaxChance. Strain falls by one a shift after 2 quiet shifts.
        public const float StrainStep = 0.5f;
        public const int MaxStrain = 4;
        public const float MaxStrainMultiplier = 3f;
        public const int QuietShiftsBeforeDecay = 2;

        // Repair shifts with one Engineer or Builder on it; a Veteran or Expert repairs 2 a shift.
        // Part C (2026-12-11): repairs are crew-hours (major 24 / default 16 / quick 8), worked by 1-2 crew in work hours.
        public const int CaveInRepair = MainGameData.MajorRepairCrewHours;
        public const int MeteoriteRepair = MainGameData.MajorRepairCrewHours;
        public const int RoughLandingRepair = MainGameData.MajorRepairCrewHours;
        public const int DefaultRepair = MainGameData.DefaultRepairCrewHours;
        public const int QuickRepair = MainGameData.QuickRepairCrewHours; // crop wilt (replanting), power outage
        /// <summary>Rover / hopper repairs stay in weeks: one week per 8 crew-hours of the hazard.</summary>
        public static int VehicleRepairWeeksFor(MainGameHazard h) => System.Math.Max(1, RepairShiftsFor(h) / MainGameData.QuickRepairCrewHours);
        public const int RadiationPauseShifts = 1;
        public const int CaveInRubbleMaterials = 6;
        public const int MeteoriteMaterialsLoss = 5;
        public const int LeakPatchMaterials = 4;
        public const int WiltRations = 6;
        public const int MethaneFireMinLoss = 2;

        /// <summary>Same multipliers the Colony Acts disaster roll uses (CardRarity Common/Uncommon/Rare/Epic).</summary>
        public static float RarityMultiplier(int rarity) => rarity switch
        {
            1 => 1.2f,
            2 => 1.5f,
            3 => 1.75f,
            _ => 1f
        };

        /// <summary>Rare and Epic cards are strong: their hazard is announced and lands a few shifts later.</summary>
        public static bool RarityIsStrong(int rarity) => rarity >= 2;

        public static MainGameRiskCategory CategoryFor(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Aquifer or MainGameBuildingId.RegolithProcessor => MainGameRiskCategory.Mining,
            MainGameBuildingId.SabatierPlant or MainGameBuildingId.Co2Collector => MainGameRiskCategory.Fuel,
            MainGameBuildingId.Habitat or MainGameBuildingId.Commons => MainGameRiskCategory.Habitat,
            MainGameBuildingId.Greenhouse => MainGameRiskCategory.Greenhouse,
            MainGameBuildingId.Solar or MainGameBuildingId.WindTurbine or MainGameBuildingId.SmallReactor
                or MainGameBuildingId.Kilopower or MainGameBuildingId.ColonyReactor => MainGameRiskCategory.Power,
            MainGameBuildingId.Oxygen or MainGameBuildingId.ScienceLab => MainGameRiskCategory.Equipment,
            _ => MainGameRiskCategory.None
        };

        public static MainGameHazard HazardFor(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Aquifer or MainGameBuildingId.RegolithProcessor => MainGameHazard.CaveIn,
            MainGameBuildingId.SabatierPlant => MainGameHazard.MethaneFire,
            MainGameBuildingId.Co2Collector => MainGameHazard.PressureBlowout,
            MainGameBuildingId.Habitat or MainGameBuildingId.Commons => MainGameHazard.PressureLeak,
            MainGameBuildingId.Greenhouse => MainGameHazard.CropWilt,
            MainGameBuildingId.Solar or MainGameBuildingId.WindTurbine => MainGameHazard.PowerOutage,
            MainGameBuildingId.SmallReactor or MainGameBuildingId.Kilopower or MainGameBuildingId.ColonyReactor => MainGameHazard.CoolantFault,
            MainGameBuildingId.Oxygen or MainGameBuildingId.ScienceLab => MainGameHazard.EquipmentBreakdown,
            _ => MainGameHazard.None
        };

        public static float BaseChance(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Aquifer => AquiferChance,
            MainGameBuildingId.RegolithProcessor => MiningChance,
            MainGameBuildingId.SabatierPlant => SabatierChance,
            MainGameBuildingId.Co2Collector => Co2CollectorChance,
            MainGameBuildingId.Habitat or MainGameBuildingId.Commons => HabitatChance,
            MainGameBuildingId.Greenhouse => GreenhouseChance,
            MainGameBuildingId.Solar => SolarChance,
            MainGameBuildingId.WindTurbine => WindChance,
            MainGameBuildingId.SmallReactor or MainGameBuildingId.Kilopower or MainGameBuildingId.ColonyReactor => ReactorChance,
            MainGameBuildingId.Oxygen or MainGameBuildingId.ScienceLab => EquipmentChance,
            _ => 0f
        };

        public static bool BuildingIsStrong(MainGameBuildingId id) => MainGameColony.IsReactor(id);

        /// <summary>The card's own risk row. <paramref name="rarity"/> is the CardRarity int (0 Common .. 3 Epic).</summary>
        public static MainGameCardRisk RiskForBuilding(MainGameBuildingId id, int rarity)
        {
            float chance = Math.Min(MaxChance, BaseChance(id) * RarityMultiplier(rarity));
            return new MainGameCardRisk
            {
                Category = CategoryFor(id),
                Hazard = HazardFor(id),
                Chance = chance,
                Strong = BuildingIsStrong(id) || RarityIsStrong(rarity)
            };
        }

        /// <summary>Mine cards (Deep-core, iron ore, basalt strip): a cave-in.</summary>
        public static MainGameCardRisk RiskForMine(int rarity) => new MainGameCardRisk
        {
            Category = MainGameRiskCategory.Mining,
            Hazard = MainGameHazard.CaveIn,
            Chance = Math.Min(MaxChance, MiningChance * RarityMultiplier(rarity)),
            Strong = RarityIsStrong(rarity)
        };

        public static MainGameCardRisk RiskForProject(MainGamePlanetProject p)
        {
            (MainGameHazard h, float c) = p switch
            {
                MainGamePlanetProject.CometImport => (MainGameHazard.MeteoriteImpact, 0.20f),
                MainGamePlanetProject.NanorodLoft => (MainGameHazard.EquipmentBreakdown, 0.20f),
                MainGamePlanetProject.MagneticShield => (MainGameHazard.EquipmentBreakdown, 0.20f),
                MainGamePlanetProject.EquatorialCables => (MainGameHazard.EquipmentBreakdown, 0.20f),
                MainGamePlanetProject.GreenhouseFactory => (MainGameHazard.PressureBlowout, 0.15f),
                MainGamePlanetProject.OrbitalMirror => (MainGameHazard.EquipmentBreakdown, 0.15f),
                MainGamePlanetProject.PolarRelease => (MainGameHazard.EquipmentBreakdown, 0.15f),
                MainGamePlanetProject.LowlandLevee => (MainGameHazard.CaveIn, 0.15f),
                MainGamePlanetProject.HigherGround => (MainGameHazard.EquipmentBreakdown, 0.10f),
                MainGamePlanetProject.BakeSoilCo2 => (MainGameHazard.EquipmentBreakdown, 0.15f),
                MainGamePlanetProject.PermafrostDistribution => (MainGameHazard.EquipmentBreakdown, 0.15f),
                MainGamePlanetProject.SoilTreatment => (MainGameHazard.EquipmentBreakdown, 0.10f),
                MainGamePlanetProject.OxygenWorks => (MainGameHazard.EquipmentBreakdown, 0.15f),
                MainGamePlanetProject.SolarSailFleet => (MainGameHazard.EquipmentBreakdown, 0.15f),
                MainGamePlanetProject.OxygenDome => (MainGameHazard.EquipmentBreakdown, 0.10f),
                MainGamePlanetProject.GhgExpansion => (MainGameHazard.PressureBlowout, 0.15f),
                MainGamePlanetProject.AerosolExpansion => (MainGameHazard.EquipmentBreakdown, 0.15f),
                MainGamePlanetProject.AerogelCover => (MainGameHazard.EquipmentBreakdown, 0.10f),
                _ => (MainGameHazard.CropWilt, 0.10f) // seeding microbes, lichen, plants: greenhouse contamination
            };
            return new MainGameCardRisk { Category = MainGameRiskCategory.Project, Hazard = h, Chance = c, Strong = true };
        }

        public static string HazardName(MainGameHazard h) => h switch
        {
            MainGameHazard.CaveIn => "cave-in",
            MainGameHazard.VehicleBreakdown => "vehicle breakdown",
            MainGameHazard.StrandedCrew => "stranded crew",
            MainGameHazard.RoughLanding => "rough landing",
            MainGameHazard.MethaneFire => "methane fire",
            MainGameHazard.PressureBlowout => "pressure blowout",
            MainGameHazard.PressureLeak => "pressure leak",
            MainGameHazard.CropWilt => "crop wilt",
            MainGameHazard.PowerOutage => "power outage",
            MainGameHazard.CoolantFault => "coolant fault",
            MainGameHazard.EquipmentBreakdown => "equipment breakdown",
            MainGameHazard.Marsquake => "marsquake",
            MainGameHazard.SolarRadiationStorm => "solar radiation storm",
            MainGameHazard.MeteoriteImpact => "meteorite impact",
            MainGameHazard.GroundThaw => "ground thaw",
            MainGameHazard.Flood => "flood",
            _ => "hazard"
        };

        public static int RepairShiftsFor(MainGameHazard h) => h switch
        {
            MainGameHazard.CaveIn => CaveInRepair,
            MainGameHazard.MeteoriteImpact => MeteoriteRepair,
            MainGameHazard.RoughLanding => RoughLandingRepair,
            MainGameHazard.CropWilt or MainGameHazard.PowerOutage => QuickRepair,
            _ => DefaultRepair
        };

        /// <summary>Which finished buildings a hazard damages, most likely first.</summary>
        public static MainGameBuildingId[] TargetsFor(MainGameHazard h) => h switch
        {
            MainGameHazard.CaveIn => new[] { MainGameBuildingId.RegolithProcessor, MainGameBuildingId.Aquifer },
            MainGameHazard.MethaneFire => new[] { MainGameBuildingId.SabatierPlant },
            MainGameHazard.PressureBlowout => new[] { MainGameBuildingId.Co2Collector, MainGameBuildingId.SabatierPlant },
            MainGameHazard.PressureLeak => new[] { MainGameBuildingId.Habitat, MainGameBuildingId.Commons },
            MainGameHazard.CropWilt => new[] { MainGameBuildingId.Greenhouse },
            MainGameHazard.PowerOutage => new[] { MainGameBuildingId.Solar, MainGameBuildingId.WindTurbine },
            MainGameHazard.CoolantFault => new[] { MainGameBuildingId.SmallReactor, MainGameBuildingId.Kilopower, MainGameBuildingId.ColonyReactor },
            MainGameHazard.EquipmentBreakdown => new[] { MainGameBuildingId.ScienceLab, MainGameBuildingId.Oxygen,
                MainGameBuildingId.RegolithProcessor, MainGameBuildingId.Co2Collector, MainGameBuildingId.SabatierPlant },
            _ => new MainGameBuildingId[0] // marsquake, meteorite: any finished building but the Command Post
        };

        public static float StrainMultiplier(int strain) =>
            Math.Min(MaxStrainMultiplier, 1f + StrainStep * Math.Clamp(strain, 0, MaxStrain));

        /// <summary>The risk row with recent-play strain applied (rarity is already in <paramref name="r"/>).</summary>
        public static MainGameCardRisk ApplyStrain(MainGameCardRisk r, int strain)
        {
            strain = Math.Clamp(strain, 0, MaxStrain);
            r.BaseChance = r.Chance;
            r.Strain = strain;
            if (strain > 0 && r.Hazard != MainGameHazard.None)
                r.Chance = Math.Min(MaxChance, r.Chance * StrainMultiplier(strain));
            return r;
        }

        /// <summary>Short reason shown with a raised chance, e.g. "recent digging".</summary>
        public static string StrainName(MainGameRiskCategory c) => c switch
        {
            MainGameRiskCategory.Mining => "recent digging",
            MainGameRiskCategory.Vehicles => "recent trips",
            MainGameRiskCategory.Fuel => "recent fuel plants",
            MainGameRiskCategory.Habitat => "recent domes",
            MainGameRiskCategory.Greenhouse => "recent planting",
            MainGameRiskCategory.Power => "recent power builds",
            MainGameRiskCategory.Equipment => "recent machinery",
            MainGameRiskCategory.Project => "recent projects",
            _ => "recent plays"
        };

        /// <summary>One word for the cramped card face, e.g. "digging".</summary>
        public static string StrainShort(MainGameRiskCategory c) => c switch
        {
            MainGameRiskCategory.Mining => "digging",
            MainGameRiskCategory.Vehicles => "trips",
            MainGameRiskCategory.Fuel => "fuel plants",
            MainGameRiskCategory.Habitat => "domes",
            MainGameRiskCategory.Greenhouse => "planting",
            MainGameRiskCategory.Power => "power builds",
            MainGameRiskCategory.Equipment => "machinery",
            MainGameRiskCategory.Project => "projects",
            _ => "plays"
        };

        public static string TripStrainName(int route) => route switch
        {
            0 => "recent rover trips",
            1 => "recent rover supply runs",
            2 => "recent hopper trips",
            _ => "recent hopper supply runs"
        };

        /// <summary>Which hazards a category's strain feeds, for the HAZARDS block.</summary>
        public static string CategoryHazards(MainGameRiskCategory c) => c switch
        {
            MainGameRiskCategory.Mining => "cave-in",
            MainGameRiskCategory.Vehicles => "breakdown",
            MainGameRiskCategory.Fuel => "fire and blowout",
            MainGameRiskCategory.Habitat => "pressure leak",
            MainGameRiskCategory.Greenhouse => "crop wilt",
            MainGameRiskCategory.Power => "outage and coolant fault",
            MainGameRiskCategory.Equipment => "equipment breakdown",
            MainGameRiskCategory.Project => "project disasters",
            _ => "hazard"
        };

        static string Pct(float c) => c >= 0.095f ? $"{c * 100f:0}%" : $"{c * 100f:0.#}%";

        public static string GeneralRiskText() =>
            $"natural hazards {Pct(MarsquakeChance + RadiationStormChance + MeteoriteChance)} (marsquake, radiation storm, meteorite)";

        /// <summary>Card face line, e.g. "risk 6% cave-in" or "risk 20% meteorite impact in 3 shifts".</summary>
        public static string ShortRisk(MainGameCardRisk r)
        {
            if (r.Hazard == MainGameHazard.None || r.Chance <= 0f) return "";
            string up = r.Strain > 0 ? $" (↑ {StrainShort(r.Category)})" : "";
            return r.Strong
                ? $"risk {Pct(r.Chance)} {HazardName(r.Hazard)} in {(ImpendingLeadShifts) * 7} days{up}"
                : $"risk {Pct(r.Chance)} {HazardName(r.Hazard)}{up}";
        }

        /// <summary>Card hover and aim line, e.g. "Risk: 6% cave-in (3-shift repair) · natural hazards 2.4% ...".</summary>
        public static string RiskText(MainGameCardRisk r, bool withGeneral = true)
        {
            if (r.Hazard == MainGameHazard.None || r.Chance <= 0f)
                return withGeneral ? "Risk: " + GeneralRiskText() + "." : "";
            string what = HazardName(r.Hazard);
            string s = r.Strong
                ? $"Risk (strong card): {Pct(r.Chance)} chance of a {what}, announced {(ImpendingLeadShifts) * 7} days ahead"
                : $"Risk: {Pct(r.Chance)} {what} ({RepairShiftsFor(r.Hazard)} crew-hour repair)";
            if (r.Strain > 0)
                s += $" — up from {Pct(r.BaseChance)} (↑ {StrainName(r.Category)}; eases after {QuietShiftsBeforeDecay * 7} quiet days)";
            if (withGeneral) s += " · " + GeneralRiskText();
            return s + ".";
        }
    }

    public sealed partial class MainGameColony
    {
        /// <summary>Tests turn hazards on; in Play they are always live after the prologue.</summary>
        public bool HazardsEnabled { get; set; }
        bool HazardsLive => TerraformChapterActive && !ContractCancelled
                            && (HazardsEnabled || UnityEngine.Application.isPlaying);

        readonly Random hazardRng = new Random();
        Func<double> hazardRollOverride;
        double HazardRoll() => hazardRollOverride != null ? hazardRollOverride() : hazardRng.NextDouble();

        readonly List<MainGameImpendingHazard> impendingHazards = new();
        public IReadOnlyList<MainGameImpendingHazard> ImpendingHazards => impendingHazards;
        /// <summary>Shifts outdoor work (construction and repairs) stays paused by a solar radiation storm.</summary>
        public int HazardPauseShifts { get; private set; }
        /// <summary>Vehicle out of service after a breakdown or rough landing (shifts left).</summary>
        public int RoverRepairShifts { get; private set; }
        public int HopperRepairShifts { get; private set; }
        readonly Dictionary<MainGameHazard, int> hazardCounts = new();
        public int HazardCount(MainGameHazard h) => hazardCounts.TryGetValue(h, out int n) ? n : 0;
        public int HazardTotal { get { int n = 0; foreach (var kv in hazardCounts) n += kv.Value; return n; } }
        /// <summary>Last hazard or announcement line (HUD note and playtest probe).</summary>
        public string LastHazardNote { get; private set; } = "";

        // ── Stacking strain (Brian t22s1) ─────────────────────────────────────────
        // Card categories are per camp (more digging or domes in the same area); trips are per route type, shared with the vehicles.
        readonly Dictionary<int, MainGameStrain> cardStrain = new();
        readonly Dictionary<int, MainGameStrain> tripStrain = new();
        /// <summary>Highest per-play chance any card, project or trip showed (playtest probe; not saved).</summary>
        public float PeakRiskChance { get; private set; }
        public string PeakRiskLabel { get; private set; } = "";

        public int StrainOf(MainGameRiskCategory c) =>
            cardStrain.TryGetValue((int)c, out var s) ? s.Strain : 0;
        public int TripStrainOf(int route) => tripStrain.TryGetValue(route, out var s) ? s.Strain : 0;
        static int TripRoute(bool hopper, bool supply) => (hopper ? 2 : 0) + (supply ? 1 : 0);

        bool strainDirty;
        /// <summary>True once after strain changed: the controller refreshes the hand so card faces show the new chance.</summary>
        public bool ConsumeStrainDirty() { bool d = strainDirty; strainDirty = false; return d; }

        void AddStrainTo(Dictionary<int, MainGameStrain> d, int key)
        {
            strainDirty = true;
            if (!d.TryGetValue(key, out var s)) d[key] = s = new MainGameStrain();
            s.Strain = Math.Min(MainGameHazardData.MaxStrain, s.Strain + 1);
            s.Quiet = 0;
        }

        /// <summary>End of a shift: with no play for QuietShiftsBeforeDecay shifts, strain drops by one a shift.</summary>
        void DecayStrain(Dictionary<int, MainGameStrain> d)
        {
            if (d.Count == 0) return;
            bool changed = false;
            var gone = new List<int>();
            foreach (var kv in d)
            {
                var s = kv.Value;
                s.Quiet++;
                if (s.Quiet > MainGameHazardData.QuietShiftsBeforeDecay) { s.Strain--; changed = true; }
                if (s.Strain <= 0) gone.Add(kv.Key);
            }
            if (changed) strainDirty = true;
            foreach (int k in gone) d.Remove(k);
        }

        void NoteRisk(MainGameCardRisk r, string label)
        {
            if (r.Hazard == MainGameHazard.None || r.Chance <= PeakRiskChance) return;
            PeakRiskChance = r.Chance;
            PeakRiskLabel = $"{label} {MainGameHazardData.HazardName(r.Hazard)} (strain {r.Strain})";
        }

        public MainGameCardRisk BuildingRisk(MainGameBuildingId id, int rarity)
        {
            var r = MainGameHazardData.RiskForBuilding(id, rarity);
            return MainGameHazardData.ApplyStrain(r, StrainOf(r.Category));
        }

        public MainGameCardRisk MineRisk(int rarity)
        {
            var r = MainGameHazardData.RiskForMine(rarity);
            return MainGameHazardData.ApplyStrain(r, StrainOf(r.Category));
        }

        public MainGameCardRisk ProjectRisk(MainGamePlanetProject p)
        {
            var r = MainGameHazardData.RiskForProject(p);
            return MainGameHazardData.ApplyStrain(r, StrainOf(r.Category));
        }

        /// <summary>Lines for the HAZARDS block: each category (or route type) with raised strain.</summary>
        public List<string> RaisedRiskLines()
        {
            var lines = new List<string>();
            int max = MainGameHazardData.QuietShiftsBeforeDecay;
            string Easing(MainGameStrain s) => s.Quiet >= max
                ? "easing, one point every 7 days"
                : $"starts easing in {(max + 1 - s.Quiet) * 7} day{((max + 1 - s.Quiet) * 7 == 1 ? "" : "s")}";
            foreach (MainGameRiskCategory cat in Enum.GetValues(typeof(MainGameRiskCategory)))
            {
                if (cat == MainGameRiskCategory.None || cat == MainGameRiskCategory.Vehicles) continue;
                if (!cardStrain.TryGetValue((int)cat, out var s) || s.Strain <= 0) continue;
                lines.Add($"Raised risk: {MainGameHazardData.CategoryHazards(cat)} x{MainGameHazardData.StrainMultiplier(s.Strain):0.#} ({MainGameHazardData.StrainName(cat)}, strain {s.Strain}/{MainGameHazardData.MaxStrain}, {Easing(s)}).");
            }
            for (int route = 0; route < 4; route++)
            {
                if (!tripStrain.TryGetValue(route, out var s) || s.Strain <= 0) continue;
                lines.Add($"Raised risk: {(route >= 2 ? "rough landing" : route == 1 ? "vehicle breakdown" : "stranded crew")} x{MainGameHazardData.StrainMultiplier(s.Strain):0.#} ({MainGameHazardData.TripStrainName(route)}, strain {s.Strain}/{MainGameHazardData.MaxStrain}, {Easing(s)}).");
            }
            return lines;
        }

        /// <summary>Tests: add one point of strain without rolling.</summary>
        public void DebugAddStrain(MainGameRiskCategory c) => AddStrainTo(cardStrain, (int)c);

        /// <summary>Tests: fixed rolls (0 hits everything, 0.99 misses everything).</summary>
        public void DebugSetHazardRoll(Func<double> roll) => hazardRollOverride = roll;

        // ── Risk text shown before play ───────────────────────────────────────────

        public string CardRiskText(MainGameBuildingId id, int rarity = 0)
        {
            if (!TerraformChapterActive || id == MainGameBuildingId.None || id == MainGameBuildingId.CommandPost) return "";
            return MainGameHazardData.RiskText(BuildingRisk(id, rarity));
        }

        public string MineRiskText(int rarity = 0) =>
            TerraformChapterActive ? MainGameHazardData.RiskText(MineRisk(rarity)) : "";

        public string ProjectRiskText(MainGamePlanetProject p) =>
            TerraformChapterActive ? MainGameHazardData.RiskText(ProjectRisk(p), withGeneral: true) : "";

        public MainGameCardRisk TripRisk(int index, bool supplyRun)
        {
            bool hop = VehicleFor(index) == MainGameVehicle.Hopper;
            float c = hop
                ? (supplyRun ? MainGameHazardData.HopperSupplyChance : MainGameHazardData.HopperTripChance)
                : (supplyRun ? MainGameHazardData.RoverSupplyChance : MainGameHazardData.RoverTripChance);
            if (HasRoads) c *= MainGameHazardData.RoadsVehicleMultiplier;
            var h = hop ? MainGameHazard.RoughLanding : supplyRun ? MainGameHazard.VehicleBreakdown : MainGameHazard.StrandedCrew;
            var risk = new MainGameCardRisk { Category = MainGameRiskCategory.Vehicles, Hazard = h, Chance = c };
            return MainGameHazardData.ApplyStrain(risk, TripStrainOf(TripRoute(hop, supplyRun)));
        }

        public string TripRiskText(int index, bool supplyRun)
        {
            if (!TerraformChapterActive) return "";
            var r = TripRisk(index, supplyRun);
            string roads = HasRoads ? " (roads halve it)" : " (Sintered Roads halve it)";
            string up = r.Strain > 0
                ? $" (↑ {MainGameHazardData.TripStrainName(TripRoute(VehicleFor(index) == MainGameVehicle.Hopper, supplyRun))}, up from {r.BaseChance * 100f:0.#}%)"
                : "";
            return $"Risk: {r.Chance * 100f:0.#}% {MainGameHazardData.HazardName(r.Hazard)}{up}{roads}.";
        }

        // ── Rolls at play ─────────────────────────────────────────────────────────

        /// <summary>A building or mine card was played (placed). Returns the hazard or announcement line, or "".</summary>
        public string RollCardRisk(MainGameBuildingId id, int rarity, string cardName, bool mine = false)
        {
            if (!HazardsLive) return "";
            var risk = mine ? MineRisk(rarity) : BuildingRisk(id, rarity);
            string label = string.IsNullOrEmpty(cardName) ? (mine ? "the new mine" : MainGameData.Get(id).DisplayName) : cardName;
            NoteRisk(risk, label);
            if (risk.Category != MainGameRiskCategory.None) AddStrainTo(cardStrain, (int)risk.Category);
            string note = ResolveRisk(risk, label, mine ? MainGameBuildingId.None : id);
            string general = RollGeneralHazard(label);
            return Join(note, general);
        }

        public string RollProjectRisk(MainGamePlanetProject p)
        {
            if (!HazardsLive) return "";
            var risk = ProjectRisk(p);
            string label = MainGameWorksData.Def(p).Name;
            NoteRisk(risk, label);
            AddStrainTo(cardStrain, (int)risk.Category);
            return Join(ResolveRisk(risk, label, MainGameBuildingId.None), RollGeneralHazard(label));
        }

        /// <summary>A founding trip or supply run left. Rover: breakdown or stranded crew; hopper: rough landing.</summary>
        public string RollTripRisk(int index, bool supplyRun)
        {
            if (!HazardsLive) return "";
            var r = TripRisk(index, supplyRun);
            NoteRisk(r, supplyRun ? "supply run" : "trip");
            AddStrainTo(tripStrain, TripRoute(VehicleFor(index) == MainGameVehicle.Hopper, supplyRun));
            if (HazardRoll() >= r.Chance) return "";
            int repair = MainGameHazardData.VehicleRepairWeeksFor(r.Hazard);
            bool hop = r.Hazard == MainGameHazard.RoughLanding;
            if (hop) HopperRepairShifts = Math.Max(HopperRepairShifts, repair);
            else RoverRepairShifts = Math.Max(RoverRepairShifts, repair);
            string where = index >= 0 && index < planetSectors.Count ? planetSectors[index].Def.Name : "the camp";
            string text;
            if (r.Hazard == MainGameHazard.StrandedCrew && index >= 0 && index < planetSectors.Count)
            {
                var s = planetSectors[index];
                if (s.Founded && s.TravelShiftsLeft <= 0) { s.Founded = false; s.TravelShiftsLeft = 1; }
                else s.TravelShiftsLeft++;
                text = $"Stranded crew: the rover broke down on the way to {where}. The crew waits 7 more days; the rover needs {(repair) * 7} days of repairs.";
            }
            else if (hop)
                text = $"Rough landing at {where}: the hopper's legs buckled. It is grounded for {(repair) * 7} days of repairs.";
            else
                text = $"Vehicle breakdown on the run to {where}: the rover's drive motor failed. It is out of service for {(repair) * 7} days.";
            Count(r.Hazard);
            LastHazardNote = text;
            return text;
        }

        static string Join(string a, string b) =>
            string.IsNullOrEmpty(a) ? b ?? "" : string.IsNullOrEmpty(b) ? a : a + " " + b;

        string ResolveRisk(MainGameCardRisk risk, string label, MainGameBuildingId cardBuilding)
        {
            if (risk.Hazard == MainGameHazard.None || risk.Chance <= 0f) return "";
            if (HazardRoll() >= risk.Chance) return "";
            if (risk.Strong)
            {
                int lead = MainGameHazardData.ImpendingLeadShifts;
                impendingHazards.Add(new MainGameImpendingHazard { Kind = risk.Hazard, ShiftsLeft = lead, Source = label });
                LastHazardNote = $"Impending {MainGameHazardData.HazardName(risk.Hazard)}: {label} carries a risk the crew can see coming. It strikes in {(lead) * 7} days.";
                return LastHazardNote;
            }
            return Strike(risk.Hazard, label, cardBuilding, null);
        }

        string RollGeneralHazard(string label)
        {
            double g = HazardRoll();
            float q = MainGameHazardData.MarsquakeChance;
            float rad = q + MainGameHazardData.RadiationStormChance;
            float met = rad + MainGameHazardData.MeteoriteChance;
            if (g < q) return Strike(MainGameHazard.Marsquake, label, MainGameBuildingId.None, null);
            if (g < rad) return Strike(MainGameHazard.SolarRadiationStorm, label, MainGameBuildingId.None, null);
            if (g < met) return Strike(MainGameHazard.MeteoriteImpact, label, MainGameBuildingId.None, null);
            return "";
        }

        void Count(MainGameHazard h) => hazardCounts[h] = HazardCount(h) + 1;

        MainGameTile PickHazardTarget(MainGameHazard h, MainGameBuildingId prefer)
        {
            var pool = new List<MainGameTile>();
            void Collect(MainGameBuildingId id)
            {
                foreach (var t in Board.Tiles)
                    if (t.Building == id && !t.Broken && !t.Bypassed) pool.Add(t);
            }
            var targets = MainGameHazardData.TargetsFor(h);
            if (targets.Length == 0)
            {
                foreach (var t in Board.Tiles)
                    if (t.Building != MainGameBuildingId.None && t.Building != MainGameBuildingId.CommandPost && !t.Broken && !t.Bypassed)
                        pool.Add(t);
            }
            else
            {
                if (prefer != MainGameBuildingId.None && Array.IndexOf(targets, prefer) >= 0) Collect(prefer);
                foreach (var id in targets)
                {
                    if (pool.Count > 0) break;
                    Collect(id);
                }
            }
            if (pool.Count == 0) return null;
            int pick = (int)Math.Floor(HazardRoll() * pool.Count);
            return pool[Math.Clamp(pick, 0, pool.Count - 1)];
        }

        void BreakTile(MainGameTile t, MainGameHazard h)
        {
            t.Broken = true;
            t.BrokenBy = (int)h;
            t.RepairLeft = Math.Max(t.RepairLeft, MainGameHazardData.RepairShiftsFor(h));
            t.RepairApproved = false; // repair sign-off: waits for the player
            t.Bypassed = false;
            t.BreakdownDecided = false; // breakdown decision events: a new breakdown gets its own decision window
        }

        int LoseStock(MainGameResourceId id, int amount)
        {
            int take = Math.Min(GetStock(id), Math.Max(0, amount));
            if (take > 0) TrySpendStock(id, take);
            return take;
        }

        /// <summary>The hazard happens now: a building breaks (crews repair it), a stock dips, or outdoor work pauses.</summary>
        string Strike(MainGameHazard h, string source, MainGameBuildingId prefer, List<string> log)
        {
            Count(h);
            string name = MainGameHazardData.HazardName(h);
            string cause = string.IsNullOrEmpty(source) ? "" : $" ({source})";
            string text;
            if (h == MainGameHazard.SolarRadiationStorm)
            {
                HazardPauseShifts = Math.Max(HazardPauseShifts, MainGameHazardData.RadiationPauseShifts);
                text = $"Solar radiation storm{cause}: crews shelter indoors. Construction and repairs pause for {MainGameHazardData.RadiationPauseShifts * 7} days.";
            }
            else
            {
                var t = PickHazardTarget(h, prefer);
                int repair = MainGameHazardData.RepairShiftsFor(h);
                string extra = "";
                if (h == MainGameHazard.MethaneFire)
                {
                    int lost = LoseStock(MainGameResourceId.Methane, Math.Max(MainGameHazardData.MethaneFireMinLoss, GetStock(MainGameResourceId.Methane) / 4));
                    if (lost > 0) extra = $" {lost} methane burned.";
                }
                if (h == MainGameHazard.MeteoriteImpact)
                {
                    int lost = LoseStock(MainGameResourceId.Minerals, MainGameHazardData.MeteoriteMaterialsLoss);
                    if (lost > 0) extra += $" {lost} Materials lost.";
                }
                if (t != null)
                {
                    BreakTile(t, h);
                    string bname = MainGameData.Get(t.Building).DisplayName;
                    text = h switch
                    {
                        MainGameHazard.CaveIn => $"Cave-in{cause}: the ground under the {bname} gave way. It is offline until a crew shores it up ({(repair) * 7} days).",
                        MainGameHazard.CropWilt => $"Crop wilt{cause}: the {bname}'s crop failed. Growers replant it ({repair * 7} days, no harvest meanwhile).",
                        MainGameHazard.PowerOutage => $"Power outage{cause}: the {bname} tripped offline. A crew resets it ({repair * 7} days).",
                        MainGameHazard.PressureLeak => $"Pressure leak{cause}: the {bname} lost pressure and is sealed off until patched ({(repair) * 7} days).",
                        MainGameHazard.MeteoriteImpact => $"Meteorite impact{cause}: a fragment struck the {bname}. It is out of action until repaired ({(repair) * 7} days).",
                        _ => $"{Cap(name)}{cause}: the {bname} went offline. A crew repairs it ({(repair) * 7} days)."
                    } + extra;
                }
                else
                {
                    int lost = h switch
                    {
                        MainGameHazard.CaveIn => LoseStock(MainGameResourceId.Minerals, MainGameHazardData.CaveInRubbleMaterials),
                        MainGameHazard.PressureLeak or MainGameHazard.PressureBlowout or MainGameHazard.EquipmentBreakdown
                            => LoseStock(MainGameResourceId.Minerals, MainGameHazardData.LeakPatchMaterials),
                        _ => 0
                    };
                    if (h == MainGameHazard.CropWilt)
                    {
                        int r = Math.Min(Rations, MainGameHazardData.WiltRations);
                        Rations -= r;
                        lost = r;
                        text = $"Crop wilt{cause}: {r} rations spoiled.";
                    }
                    else
                        text = $"{Cap(name)}{cause}: no building was hit" + (lost > 0 ? $", but {lost} Materials went to repairs and cleanup." : ".") + extra;
                }
            }
            LastHazardNote = text;
            log?.Add(text);
            // Broken buildings drop their operators; a free Engineer or Builder takes the repair.
            AssignJobs(null);
            return text;
        }

        // ── Repairs and impending hazards, each shift ─────────────────────────────

        /// <summary>Breakdown decision events: broken, or jury-rigged and waiting for its full repair.</summary>
        static bool RepairableDamage(MainGameTile t) =>
            (t.Broken && t.BrokenBy != (int)MainGameHazard.Flood) || (t.Bypassed && !t.Broken);

        bool RepairOnTile(int tile) =>
            tile >= 0 && tile < Board.Tiles.Count && RepairableDamage(Board.Tiles[tile]) && Board.Tiles[tile].RepairLeft > 0
            && Board.Tiles[tile].RepairApproved; // repair sign-off: crew only after the player approves

        const ColonistTrait RepairCrew = ColonistTrait.Engineer | ColonistTrait.Builder;

        /// <summary>
        /// AssignJobs: a free Engineer (else Builder) takes each broken building, before new construction. Part C: a
        /// default or major repair (16+ crew-hours) takes a second crew member when one is free (1-2 crew).
        /// </summary>
        void CrewRepairs()
        {
            foreach (var t in Board.Tiles)
            {
                if (!RepairableDamage(t) || t.RepairLeft <= 0 || !t.RepairApproved) continue;
                int want = RepairCrewWanted(t.RepairLeft);
                while (CountCrew(t.Index, ColonistState.Building) < want)
                {
                    var who = PickFor(ColonistTrait.Engineer, null) ?? PickFor(ColonistTrait.Builder, null)
                        ?? PickSubstitute(null); // Brian 2026-12-20: any idle colonist can repair, slowly
                    if (who == null || !who.TrySetState(ColonistState.Building, Week, t.Index)) break;
                }
            }
        }

        /// <summary>Part C: 1 crew on a quick repair (under 16 crew-hours left), 2 on default and major repairs.</summary>
        public static int RepairCrewWanted(int crewHoursLeft) =>
            crewHoursLeft >= MainGameData.DefaultRepairCrewHours ? MainGameData.MaxRepairCrew : 1;

        /// <summary>Crew-hours the repair crew does in one work hour: 1 each, 2 for a Veteran or Expert.</summary>
        static int RepairRate(List<MainGameColonist> crew)
        {
            int rate = 0;
            foreach (var c in crew)
                rate += c.Skill >= MainGameData.ColonistSkillVeteran ? 2 : 1;
            return rate;
        }

        /// <summary>Part C: one work hour of repairs (real-time clock).</summary>

        /// <summary>
        /// A crew repair restores storm/hazard damage. A worn-out building (AgeYears past its lifespan)
        /// comes back only if it is refurbished, which resets structural age. Ordinary repair left AgeYears
        /// past the lifespan, so the next lifespan tick broke it again and late-game GHG factories and
        /// power cables stayed offline.
        /// </summary>
        void CompleteCrewRepair(MainGameTile t, List<MainGameColonist> crew, bool wasBypassed, List<string> log)
        {
            string bname = MainGameData.Get(t.Building).DisplayName;
            bool wornOut = t.Building != MainGameBuildingId.CommandPost
                && t.AgeYears + 0.0001f >= EffectiveLifespanYears(t);
            if (wornOut)
            {
                if (TryRefurbishBuilding(t.Index, out string refurbMsg))
                {
                    t.RepairApproved = false;
                    t.BreakdownDecided = false;
                    log?.Add($"{NameList(crew)} refurbished the worn-out {bname}. {refurbMsg}");
                }
                else
                {
                    t.Broken = true;
                    t.RepairLeft = 0;
                    t.RepairApproved = false;
                    log?.Add($"The {bname} is worn out and needs refurbishment before it can stay online. {refurbMsg}");
                }
                return;
            }
            t.Broken = false;
            t.BrokenBy = 0;
            t.RepairApproved = false;
            t.Bypassed = false;
            t.BreakdownDecided = false;
            log?.Add(wasBypassed
                ? $"{NameList(crew)} fully repaired the jury-rigged {bname}. It is back to full output."
                : $"{NameList(crew)} repaired the {bname}. It is back online.");
        }

        void TickRepairsHour(List<string> log)
        {
            if (OutdoorWorkPaused) return;
            foreach (var t in Board.Tiles)
            {
                if (!RepairableDamage(t) || t.RepairLeft <= 0 || !t.RepairApproved) continue;
                var crew = CrewAt(t.Index, ColonistState.Building);
                if (crew.Count == 0) continue;
                int rate = WholeHours(repairFrac, t.Index, RepairWorkRate(crew, t.RepairLeft));
                if (rate <= 0) continue;
                t.RepairLeft = Math.Max(0, t.RepairLeft - rate);
                if (t.RepairLeft > 0) continue;
                bool wasBypassed = t.Bypassed;
                CompleteCrewRepair(t, crew, wasBypassed, log);
            }
        }

        void SettleRepairs(List<string> log, bool crewWorking)
        {
            foreach (var t in Board.Tiles)
            {
                if (!RepairableDamage(t) || t.RepairLeft <= 0) continue;
                string bname = MainGameData.Get(t.Building).DisplayName;
                if (!crewWorking) continue;
                if (!t.RepairApproved)
                {
                    log?.Add($"{bname} is broken — waiting for your approval (right-click it: Approve Repair).");
                    continue;
                }
                if (HazardPauseShifts > 0)
                {
                    log?.Add($"{bname} repair waited — crews are sheltering from the radiation storm.");
                    continue;
                }
                var crew = CrewAt(t.Index, ColonistState.Building);
                int rate = RepairRate(crew);
                if (rate <= 0)
                {
                    log?.Add($"{bname} is still broken — waiting for a free colonist.");
                    continue;
                }
                // Weekly lump model (unit-test colonies only): legacy pacing, one workday (8 crew-hours) per crew a week.
                t.RepairLeft = Math.Max(0, t.RepairLeft - rate * MainGameData.QuickRepairCrewHours);
                if (t.RepairLeft == 0)
                {
                    CompleteCrewRepair(t, crew, t.Bypassed, log);
                }
                else
                    log?.Add($"{NameList(crew)} repairing the {bname} — {t.RepairLeft} crew-hours left.");
            }
        }

        /// <summary>End of each terraform-chapter shift: storms lift, vehicles mend, announced hazards count down.</summary>
        void TickHazards(List<string> log)
        {
            if (HazardPauseShifts > 0) HazardPauseShifts--;
            DecayStrain(cardStrain);
            DecayStrain(tripStrain);
            if (RoverRepairShifts > 0 && --RoverRepairShifts == 0) log?.Add("The pressurized rover is repaired and back in service.");
            if (HopperRepairShifts > 0 && --HopperRepairShifts == 0) log?.Add("The hopper is repaired and cleared to fly.");
            for (int i = impendingHazards.Count - 1; i >= 0; i--)
            {
                var ih = impendingHazards[i];
                ih.ShiftsLeft--;
                if (ih.ShiftsLeft > 0) continue;
                impendingHazards.RemoveAt(i);
                Strike(ih.Kind, ih.Source, MainGameBuildingId.None, log);
            }
        }

        public int BrokenCount()
        {
            int n = 0;
            foreach (var t in Board.Tiles) if (t.Broken) n++;
            return n;
        }

        /// <summary>Finished buildings of a type, broken ones included (they come back after repair).</summary>
        public int CountBuiltIncludingBroken(MainGameBuildingId id)
        {
            int n = 0;
            foreach (var t in Board.Tiles) if (t.Building == id) n++;
            return n;
        }

        /// <summary>Repair line for the job list: "Repairing the Ice Aquifer".</summary>
        string RepairJobLabel(int tile) =>
            RepairOnTile(tile) ? "Repairing " + MainGameData.Get(Board.Tiles[tile].Building).DisplayName : null;

        void AppendHazardSummary(StringBuilder sb)
        {
            var raised = RaisedRiskLines();
            if (impendingHazards.Count == 0 && BrokenCount() == 0 && HazardPauseShifts <= 0
                && RoverRepairShifts <= 0 && HopperRepairShifts <= 0 && raised.Count == 0 && !HasGroundLines())
                return;
            sb.AppendLine("HAZARDS");
            AppendGroundLines(sb);
            foreach (var line in raised) sb.AppendLine(line);
            foreach (var ih in impendingHazards)
                sb.AppendLine($"Impending {MainGameHazardData.HazardName(ih.Kind)} in {(ih.ShiftsLeft) * 7} day{((ih.ShiftsLeft) * 7 == 1 ? "" : "s")} ({ih.Source}).");
            if (HazardPauseShifts > 0)
                sb.AppendLine("Radiation storm: outdoor work paused for now.");
            foreach (var t in Board.Tiles)
            {
                if (!t.Broken) continue;
                var crew = CrewAt(t.Index, ColonistState.Building);
                string bname = MainGameData.Get(t.Building).DisplayName;
                string why = MainGameHazardData.HazardName((MainGameHazard)t.BrokenBy);
                if (t.BrokenBy == (int)MainGameHazard.Flood) { sb.AppendLine($"{bname} offline (flood): under water until it drains."); continue; }
                if (t.BrokenBy == (int)MainGameHazard.GroundThaw) why = MainGameThawData.Reason;
                if (!t.RepairApproved) { sb.AppendLine($"{bname} offline ({why}): waiting for your approval — right-click it and choose Approve Repair."); continue; }
                sb.AppendLine(crew.Count > 0
                    ? $"{bname} offline ({why}): {NameList(crew)} repairing, {t.RepairLeft} crew-hours left."
                    : $"{bname} offline ({why}): waiting for a free colonist.");
            }
            if (RoverRepairShifts > 0) sb.AppendLine($"Rover under repair: {(RoverRepairShifts) * 7} day{((RoverRepairShifts) * 7 == 1 ? "" : "s")}.");
            if (HopperRepairShifts > 0) sb.AppendLine($"Hopper under repair: {(HopperRepairShifts) * 7} day{((HopperRepairShifts) * 7 == 1 ? "" : "s")}.");
            sb.AppendLine();
        }

        /// <summary>Shortage-voice rule: a named crew member speaks for each broken building and announced hazard.</summary>
        void AddHazardComplaints(List<ColonistComplaint> list)
        {
            foreach (var t in Board.Tiles)
            {
                if (!t.Broken || t.BrokenBy == (int)MainGameHazard.Flood) continue;
                string bname = MainGameData.Get(t.Building).DisplayName;
                var crew = CrewAt(t.Index, ColonistState.Building);
                if (crew.Count > 0)
                    list.Add(MakeComplaint("repair:" + t.Index, 1, crew[0],
                        $"The {bname} is down after the {MainGameHazardData.HazardName((MainGameHazard)t.BrokenBy)}. We need {t.RepairLeft} more crew-hours to fix it."));
                else
                    list.Add(MakeComplaint("repair:" + t.Index, 2, PickSpeaker(t.Index),
                        $"The {bname} is broken and nobody is fixing it. We need a free Engineer or Builder on it."));
            }
            for (int i = 0; i < impendingHazards.Count; i++)
            {
                var ih = impendingHazards[i];
                string when = ih.ShiftsLeft <= 1 ? "within 7 days" : $"in {(ih.ShiftsLeft) * 7} days";
                list.Add(MakeComplaint("impending:" + (int)ih.Kind + ":" + ih.Source, ih.ShiftsLeft <= 1 ? 2 : 1, PickSpeaker(i + 7),
                    $"A {MainGameHazardData.HazardName(ih.Kind)} is coming {when} — the price of the {ih.Source}. Keep an Engineer or Builder free to fix what it breaks."));
            }
        }

        void ResetHazardsForNewRun()
        {
            impendingHazards.Clear();
            cardStrain.Clear();
            HazardPauseShifts = 0;
            LastHazardNote = "";
        }

        void ResetSharedHazardsForNewRun()
        {
            RoverRepairShifts = 0;
            HopperRepairShifts = 0;
            tripStrain.Clear();
            hazardCounts.Clear();
        }

        // ── Save / load ───────────────────────────────────────────────────────────

        /// <summary>Per camp: announced hazards and the storm pause (repairs ride on each saved tile).</summary>
        void CaptureHazards(MainGameColonySnapshot snap)
        {
            snap.hazardsSaved = true;
            snap.repairsInCrewHours = true;
            snap.hazardPauseShifts = HazardPauseShifts;
            snap.impendingHazards.Clear();
            foreach (var ih in impendingHazards)
                snap.impendingHazards.Add(new MainGameImpendingHazardSave { kind = (int)ih.Kind, shiftsLeft = ih.ShiftsLeft, source = ih.Source ?? "" });
            snap.hazardStrain.Clear();
            foreach (var kv in cardStrain)
                snap.hazardStrain.Add(new MainGameStrainSave { key = kv.Key, strain = kv.Value.Strain, quiet = kv.Value.Quiet });
        }

        void RestoreHazards(MainGameColonySnapshot snap)
        {
            ResetHazardsForNewRun();
            if (snap == null) return;
            // Older saves: a broken tile with no repair count still gets fixed.
            foreach (var t in Board.Tiles)
            {
                if ((t.Broken || t.Bypassed) && t.RepairLeft <= 0) t.RepairLeft = MainGameHazardData.DefaultRepair; // also jury-rigged tiles saved with 0 crew-hours
                else if (t.Broken && !snap.repairsInCrewHours) t.RepairLeft *= MainGameData.QuickRepairCrewHours; // Part C: old saves stored weeks
            }
            if (!snap.hazardsSaved) return;
            HazardPauseShifts = Math.Max(0, snap.hazardPauseShifts);
            if (snap.impendingHazards != null)
                foreach (var s in snap.impendingHazards)
                    impendingHazards.Add(new MainGameImpendingHazard { Kind = (MainGameHazard)s.kind, ShiftsLeft = Math.Max(1, s.shiftsLeft), Source = s.source ?? "" });
            // Older saves have no strain list: zero strain.
            if (snap.hazardStrain != null)
                foreach (var s in snap.hazardStrain)
                    if (s.strain > 0) cardStrain[s.key] = new MainGameStrain { Strain = Math.Min(MainGameHazardData.MaxStrain, s.strain), Quiet = Math.Max(0, s.quiet) };
        }

        /// <summary>Shared across camps (with the vehicles): vehicle repairs and the hazard tally.</summary>
        void CaptureSharedHazards(MainGameColonySnapshot snap)
        {
            snap.roverRepairShifts = RoverRepairShifts;
            snap.hopperRepairShifts = HopperRepairShifts;
            snap.hazardCounts.Clear();
            foreach (var kv in hazardCounts)
                snap.hazardCounts.Add(new MainGameIntPair { key = (int)kv.Key, value = kv.Value });
            snap.tripStrain.Clear();
            foreach (var kv in tripStrain)
                snap.tripStrain.Add(new MainGameStrainSave { key = kv.Key, strain = kv.Value.Strain, quiet = kv.Value.Quiet });
        }

        void RestoreSharedHazards(MainGameColonySnapshot snap)
        {
            ResetSharedHazardsForNewRun();
            if (snap == null) return;
            RoverRepairShifts = Math.Max(0, snap.roverRepairShifts);
            HopperRepairShifts = Math.Max(0, snap.hopperRepairShifts);
            if (snap.hazardCounts != null)
                foreach (var p in snap.hazardCounts)
                    hazardCounts[(MainGameHazard)p.key] = p.value;
            if (snap.tripStrain != null)
                foreach (var s in snap.tripStrain)
                    if (s.strain > 0) tripStrain[s.key] = new MainGameStrain { Strain = Math.Min(MainGameHazardData.MaxStrain, s.strain), Quiet = Math.Max(0, s.quiet) };
        }

        // ── Tests ─────────────────────────────────────────────────────────────────

        /// <summary>Tests: make a hazard strike now (as if a card rolled it).</summary>
        public string DebugStrikeHazard(MainGameHazard h, string source = "test") =>
            Strike(h, source, MainGameBuildingId.None, null);

        public void DebugTickHazards(List<string> log) => TickHazards(log);
    }
}
