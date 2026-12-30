using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>HGW-340: Progressive outdoor spacesuit stages tied to live Martian atmosphere.</summary>
    public enum AtmosphereSuitStage
    {
        FullEvaSpacesuit = 0, // Stage 0: < 0.10 atm or < -10°C — full pressurized EVA suit, helmet, visor, life-support pack
        BreatherMaskGear = 1, // Stage 1: >= 0.10 atm & >= -10°C (O2 < 16% or < 0.65 atm) — light thermal/work gear + compact breather mask
        Shirtsleeve = 2       // Stage 2: >= 0.65 atm, >= 0°C & >= 16% O2 — normal colony workwear, no helmet or spacesuit outdoors
    }

    /// <summary>Planetary projects (PK item 18 phases 2–7, approved Brian t680s2531). Each maps to a real proposed method.</summary>
    public enum MainGamePlanetProject
    {
        GreenhouseFactory = 0,
        NanorodLoft,
        OrbitalMirror,
        PolarRelease,
        CometImport,
        MagneticShield,
        SeedMicrobes,
        SeedLichen,
        SeedPlants,
        LowlandLevee,
        /// <summary>The flood choice (PK t606u, Brian t634u 2026-12-15): move the Hellas camp to the rocky rim instead of building the levee.</summary>
        HigherGround,
        /// <summary>Realistic terraforming Stage 4 (approved Brian 2026-12-19): bake CO2 out of Martian soil and carbonates at mining camps.</summary>
        BakeSoilCo2,
        /// <summary>Realistic terraforming Stage 5 (approved Brian 2026-12-19): equatorial superconducting cables built from Equatorial Belt camp as an alternative to the L1 shield.</summary>
        EquatorialCables,
        /// <summary>Realistic terraforming Stage 6 (approved Brian 2026-12-19): melt buried permafrost and route lowland meltwater at polar/lowland camps.</summary>
        PermafrostDistribution,
        /// <summary>Realistic terraforming Stage 7 (approved Brian 2026-12-19): wash toxic perchlorates out of Martian soil around a camp (1 per founded camp).</summary>
        SoilTreatment,
        /// <summary>HGW-409: 1 TW water-electrolysis complex of the realistic planet model.</summary>
        OxygenWorks,
        /// <summary>HGW-409: DeBenedictis model projects.</summary>
        SolarSailFleet,
        SeedDiatoms,
        OxygenDome,
        /// <summary>HGW-409: adds a batch of Greenhouse-Gas Factory units to an existing factory or remote rig.</summary>
        GhgExpansion,
        /// <summary>HGW-409 stage 11: more nanorod or graphene particle capacity.</summary>
        AerosolExpansion,
        /// <summary>HGW-409 stage 11: local aerogel cover for farms (Wordsworth et al. 2019).</summary>
        AerogelCover
    }

    /// <summary>
    /// Realistic hard-sci-fi planetary rates and timelines for the terraform chapter (Brian 2026-12-25: NO scope
    /// compressions EVER). All rates are expressed per real year and applied smoothly in continuous real time
    /// (hours/days) and over player-driven multi-year Time Skips — never in compressed 7-day week chunks or
    /// post-completion skips.
    /// </summary>
    public static class MainGameWorksData
    {
        public const int LandingYear = 2184;
        public const float DaysPerYear = 365f;
        public const float HoursPerYear = 8760f;
        /// <summary>Legacy constant retained for save migration & EditMode test compatibility; no longer used for automatic completion skips.</summary>
        public const int SkipYears = 12;

        /// <summary>Formats a duration in years cleanly without weeks/shifts (e.g. "6 yrs", "2.5 yrs", "8 mos", "14 days").</summary>
        public static string FormatYears(float years)
        {
            if (years <= 0f) return "done";
            if (years >= 1.95f)
            {
                if (years >= 1000f) return $"{Mathf.Round(years):N0} yrs";
                float rounded = Mathf.Round(years * 10f) * 0.1f;
                return Math.Abs(rounded - Mathf.Round(rounded)) < 0.05f
                    ? $"{Mathf.Round(rounded):0} yrs"
                    : $"{rounded:0.0} yrs";
            }
            if (years >= 0.95f)
            {
                float rounded = Mathf.Round(years * 10f) * 0.1f;
                return Math.Abs(rounded - 1f) < 0.05f ? "1 yr" : $"{rounded:0.0} yrs";
            }
            float months = years * 12f;
            if (months >= 1.5f) return $"{Mathf.RoundToInt(months)} mos";
            float days = Math.Max(1f, years * DaysPerYear);
            return $"{Mathf.RoundToInt(days)} day{(Mathf.RoundToInt(days) == 1 ? "" : "s")}";
        }

        /// <summary>Real Mars: about 6.36 mbar (0.006 atm) and −59°C mean (NASA Mars Fact Sheet).</summary>
        public const float StartAtmosphere = 0.006f;
        public const float BaseTemperature = -60f;

        // Warming: exponential approach toward target over decades (e-folding ~22 years at baseline).
        public const float GreenhouseFactoryHeat = 6f;
        public static int GreenhouseFactoryMax => MainGameRealisticPlanetData.Enabled ? MainGameRealisticPlanetData.GhgFactoryMax : 5;
        /// <summary>Each extra camp running powered GHG factories speeds up global warming mixing (+35% per extra camp).</summary>
        public const float GhgMultiCampWarmSpeedBonus = 0.35f;
        /// <summary>Ansari et al. 2024: engineered nanorods could warm Mars by ≳30 K.</summary>
        public const float NanorodHeat = 30f;
        public const float MirrorHeat = 5f;
        public const int MirrorMax = 2;
        /// <summary>A thicker CO2/N2 atmosphere holds heat too (°C per atm, capped).</summary>
        public const float AirGreenhousePerAtm = 22f;
        public const float AirGreenhouseCapAtm = 1.2f;
        /// <summary>Realistic annual thermal approach rate (1/year): ~4.5%/yr toward warming target (~50 yrs to close 90%).</summary>
        public const float TempApproachPerYear = 0.045f;
        public const float TempApproachPerShift = TempApproachPerYear / 52f;
        public const float TempApproachPerSkip = 0.42f;

        /// <summary>NASA 2018: releasing all reachable polar CO2 only about doubles the pressure, to roughly 0.012 atm (takes ~15–30 years).</summary>
        public const float PolarCo2Reservoir = 0.0068f;
        public const float PolarCo2Ceiling = 0.012f;
        public const float PolarReleasePerStationPerYear = 0.00022f;
        public const float PolarReleasePerStation = PolarReleasePerStationPerYear / 52f;
        public const float PolarReleaseSkipPerStation = PolarReleasePerStationPerYear * 10f;
        public static float PolarReleaseMinTemperature => MainGameRealisticPlanetData.Enabled ? (float)MainGameRealisticPlanetData.PolarMinC : -55f;
        /// <summary>Planet temperature at which outdoor crops grow.</summary>
        public static float PlantSafeC => MainGameRealisticPlanetData.Enabled ? (float)MainGameRealisticPlanetData.CropC : 5f;
        public const int PolarStationsPerCamp = 2;
        public const float MirrorPolarBoost = 0.5f;

        /// <summary>Imported volatiles: multi-year outer-system comet / ammonia redirection campaign.</summary>
        public const float CometAtmosphere = 0.07f;
        public const float CometWater = 1.5f;
        /// <summary>CO2 baked out of regolith and carbonate rock at mining camps (2 plants per mining camp).</summary>
        public const float CarbonateBakeAtmosphere = 0.035f;
        public const int CarbonateBakePerMiningCamp = 2;

        /// <summary>The Armstrong limit: water boils at body heat below about 0.062 atm.</summary>
        public const float ArmstrongAtm = 0.062f;

        /// <summary>Realistic solar-wind atmospheric stripping per year (0.45%/yr unshielded). A global magnetic shield cuts loss 10×.</summary>
        public const float LossPerYear = 0.0045f;
        public const float LossPerShift = LossPerYear / 52f;
        public const float LossPerSkip = LossPerYear * 10f;
        public const float ShieldLossFactor = 0.1f;

        // Water: only stands as liquid at 0°C or warmer and above the Armstrong limit; melting seas takes decades.
        public const float MeltBasePerYear = 0.12f;
        public const float MeltPerPolarCampPerYear = 0.18f;
        /// <summary>Extra water melt & distribution per Permafrost & water routing network built at a polar or lowland camp (%/year).</summary>
        public const float MeltPerPermafrostSitePerYear = 0.28f;
        public const float FrozenReserveMeltRatePerYear = 0.15f;
        // Legacy per-shift aliases for compatibility.
        public const float MeltBase = MeltBasePerYear / 52f;
        public const float MeltPerPolarCamp = MeltPerPolarCampPerYear / 52f;
        public const float MeltPerPermafrostSite = MeltPerPermafrostSitePerYear / 52f;
        public const float MeltSkipShifts = 10f;
        public const float WaterPerHarvestedIce = 0.01f;
        public const float WaterCap = 60f;
        public const float FrozenReserveMeltShare = 0.15f;

        // Biology: realistic multi-century biosphere expansion and atmospheric oxygenation (per real year).
        public const float MicrobeO2PerYear = 0.012f;
        public const float LichenO2PerYear = 0.025f;
        public const float PlantO2PerYearPerCover = 0.0012f;
        public const float CoverPerYear = 0.55f;
        public const float OxygenCap = 21f;
        public const float CoverCap = 85f;
        // Legacy aliases for EditMode test compilation.
        public const float MicrobeO2PerShift = MicrobeO2PerYear / 52f, MicrobeO2PerSkip = MicrobeO2PerYear * 10f;
        public const float LichenO2PerShift = LichenO2PerYear / 52f, LichenO2PerSkip = LichenO2PerYear * 10f;
        public const float PlantO2PerShiftPerCover = PlantO2PerYearPerCover / 52f, PlantO2PerSkipPerCover = PlantO2PerYearPerCover * 10f;
        public const float CoverPerShift = CoverPerYear / 52f, CoverPerSkip = CoverPerYear * 10f;

        // Soil perchlorate cleanup: decades to a century+ across Mars depending on treatment capacity (%/year).
        public const float SoilCleanPerSitePerYear = 0.45f;
        public const float SoilCleanMicrobeBonusPerYear = 0.18f;
        public const float SoilCleanPerSitePerShift = SoilCleanPerSitePerYear / 52f;
        public const float SoilCleanMicrobeBonusPerShift = SoilCleanMicrobeBonusPerYear / 52f;
        public const float SoilCleanPerSitePerSkip = SoilCleanPerSitePerYear * 10f;
        public const float SoilCleanMicrobeBonusPerSkip = SoilCleanMicrobeBonusPerYear * 10f;
        public const float SoilCleanGoalPercent = 50f;
        public const float WinSoilCleaned = 70f;
        public const float SoilCleanCap = 100f;
        public const float SeedPlantsMinSoil = 10f;
        public const float SeedPlantsExtraCampBonus = 0.25f;

        /// <summary>Pacing (gaps pass): a goal needs at least this many shifts of play after the last one.</summary>
        public const int MinShiftsPerGoal = 4;
        /// <summary>Pacing: a skip stops each meter this share of a step short of its next goal.</summary>
        public const float SkipMarginShare = 0.25f;
        /// <summary>Population the living-planet win needs (A1, approved t628u).</summary>
        public const int WinPopulation = 48;
        /// <summary>Population after the shuttle (12 landed + 6): the start of the population steps.</summary>
        public const int PopulationFloor = 18;

        // Win line (item 12 A1 plus the approved breathable-oxygen condition).
        public const float WinAtmosphere = 1.00f;
        public const float WinTemperature = 15f;
        public static float WinWater => MainGameRealisticPlanetData.Enabled ? (float)MainGameRealisticPlanetData.WinWater : 40f;
        public const float WinPlantCover = 70f;
        /// <summary>Breathable: at least 16% O2 of ~1 atm air (an O2 partial pressure of about 0.16 atm). TBD.</summary>
        public const float BreathableOxygen = 16f;

        // HGW-340: Gradual 3-stage spacesuit transition thresholds as Mars becomes habitable.
        public const float BreatherSuitMinAtm = 0.10f;
        public const float BreatherSuitMinTempC = -10f;
        public const float ShirtsleeveMinAtm = 0.65f;
        public const float ShirtsleeveMinTempC = 0f;
        public const float ShirtsleeveMinO2 = BreathableOxygen;

        // Stage 3 mining & local industry goal (realistic terraforming path, approved Brian 2026-12-19).
        public const float MiningGoalMaterials = 100f;
        public const float MiningMaterialsPerCampPerYear = 8f;
        public const float MiningSkipMaterialsPerCamp = 30f;

        // Trade (background outposts only; the camp in view is played by hand).
        public const int HighlandsMaterials = 6;
        public const int LowlandMaterials = 4;
        public const int EquatorRations = 7;
        public const int EquatorRationsWarm = 21;
        public const int PolarIce = 8;

        // Flood risk in the low basin.
        public static float FloodWarnWater => MainGameRealisticPlanetData.Enabled ? (float)MainGameRealisticPlanetData.FloodWarnCover : 20f;
        public static float FloodWater => MainGameRealisticPlanetData.Enabled ? (float)MainGameRealisticPlanetData.FloodCover : 30f;
        public const int FloodShifts = 3;
        /// <summary>Move to higher ground (STARTING VALUE 2026-12-15, Brian to review): the old low Hellas site farms this many rations a week once it is 5°C.</summary>
        public const int HigherGroundFarmRations = 6;

        public sealed class ProjectDef
        {
            public string Name;
            public int Cost;
            /// <summary>Realistic multi-year build / transit duration in years.</summary>
            public float DurationYears;
            /// <summary>Legacy field kept for EditMode test compatibility.</summary>
            public int Shifts;
            /// <summary>0 = no limit.</summary>
            public int Max;
            public string Effect;
            /// <summary>Clarity pass (t690u): the plain effect label shown on the card and in the Projects box.</summary>
            public string Tag;
            /// <summary>Meters it moves: P air, T temperature, W water, C plants, O oxygen, X protects something.</summary>
            public string Meters;
        }

        public static ProjectDef[] Projects => MainGameRealisticPlanetData.Enabled ? MainGameRealisticWorks.Projects : LegacyProjects;
        public static readonly ProjectDef[] LegacyProjects =
        {
            new ProjectDef { Name = "Greenhouse-gas factory", Cost = 30, DurationYears = 1.0f, Shifts = 3, Max = GreenhouseFactoryMax, Effect = "+6°C to the planet's warming target (super-greenhouse gases)", Tag = "+heat", Meters = "T" },
            new ProjectDef { Name = "Graphene disk loft", Cost = 60, DurationYears = 4.0f, Shifts = 4, Max = 1, Effect = "+30°C to the warming target (graphene disks made from CO2 in Martian air; blocks some UV and releases a little O2)", Tag = "+heat", Meters = "T" },
            new ProjectDef { Name = "Orbital mirror", Cost = 50, DurationYears = 5.0f, Shifts = 4, Max = MirrorMax, Effect = "+5°C, and polar CO2 releases 50% faster", Tag = "+heat, speeds CO2", Meters = "TP" },
            new ProjectDef { Name = "Polar CO2 release", Cost = 25, DurationYears = 2.0f, Shifts = 2, Max = 4, Effect = "Sublimes cap CO2 over decades (ceiling ~0.012 atm; thicker air also warms a little)", Tag = "+air", Meters = "P" },
            new ProjectDef { Name = "Comet / ammonia import", Cost = 50, DurationYears = 6.0f, Shifts = 3, Max = 0, Effect = $"+{CometAtmosphere:0.00} atm and +{CometWater:0.#}% water (as ice) on arrival after multi-year transit", Tag = "+air +water", Meters = "PW" },
            new ProjectDef { Name = "Magnetic shield (L1)", Cost = 120, DurationYears = 8.0f, Shifts = 6, Max = 1, Effect = "Cuts solar-wind atmospheric loss 10×", Tag = "keeps air from leaking", Meters = "P" },
            new ProjectDef { Name = "Seed microbes", Cost = 15, DurationYears = 1.5f, Shifts = 2, Max = 1, Effect = "Oxygen starts to rise over decades", Tag = "+O2", Meters = "O" },
            new ProjectDef { Name = "Seed lichen", Cost = 20, DurationYears = 2.0f, Shifts = 2, Max = 1, Effect = "Oxygen rises faster across bare rock", Tag = "+O2", Meters = "O" },
            new ProjectDef { Name = "Seed plants", Cost = 30, DurationYears = 2.5f, Shifts = 3, Max = 6, Effect = "Plant cover spreads across clean soil over decades (seed from more camps for faster spread; +O2)", Tag = "+plants +O2", Meters = "CO" },
            new ProjectDef { Name = "Lowland levee", Cost = 20, DurationYears = 2.5f, Shifts = 2, Max = 1, Effect = "Protects the Hellas camp when seas form", Tag = "protects Hellas from flooding", Meters = "X" },
            new ProjectDef { Name = "Move to higher ground", Cost = 30, DurationYears = 3.0f, Shifts = 3, Max = 1, Effect = $"Camp moves up to the rocky rim, no Hellas trade while it moves. Old low site farms +{HigherGroundFarmRations} rations once at 5°C", Tag = "protects Hellas, +farmland", Meters = "X" },
            new ProjectDef { Name = "Bake CO2 from soil & carbonates", Cost = 35, DurationYears = 3.0f, Shifts = 3, Max = 4, Effect = $"+{CarbonateBakeAtmosphere:0.000} atm CO2 baked from regolith and carbonates at mining camps", Tag = "+air (mining)", Meters = "P" },
            new ProjectDef { Name = "Equatorial superconducting cables", Cost = 110, DurationYears = 10.0f, Shifts = 6, Max = 1, Effect = "Global magnetic field around the equator (alternative to L1 shield; cuts air loss 10×)", Tag = "keeps air from leaking", Meters = "P" },
            new ProjectDef { Name = "Permafrost & water routing", Cost = 35, DurationYears = 3.0f, Shifts = 3, Max = 3, Effect = $"Melts buried permafrost and routes lowland meltwater (+{MeltPerPermafrostSitePerYear:0.00}% water/yr per site)", Tag = "+water (camps)", Meters = "W" },
            new ProjectDef { Name = "Soil perchlorate treatment", Cost = 25, DurationYears = 2.0f, Shifts = 2, Max = 6, Effect = $"Washes toxic perchlorates out of Martian soil (+{SoilCleanPerSitePerYear:0.00}%/yr per camp)", Tag = "+clean soil", Meters = "S" },
        };

        public static ProjectDef Def(MainGamePlanetProject p) => Projects[(int)p];

        public sealed class GoalDef
        {
            public string Key;
            public string Title;
            public string Narration;
            /// <summary>Main meter: P air, T temperature, W water, C plant cover, O oxygen, N population, * the win.</summary>
            public char Meter;
            public float Target;
        }

        /// <summary>Item 18 staged real thresholds, then the approved A2 steps plus oxygen steps, then the win.</summary>
        public static GoalDef[] Goals => MainGameRealisticPlanetData.Enabled ? MainGameRealisticWorks.Goals : LegacyGoals;
        public static readonly GoalDef[] LegacyGoals =
        {
            new GoalDef { Key = "warming", Meter = 'T', Target = -50f, Title = "First warming: −50°C",
                Narration = "The planet is warming. Next: release the CO2 frozen in the polar caps (about 0.012 atm)." },
            new GoalDef { Key = "polar", Meter = 'P', Target = 0.012f, Title = "Polar CO2 released: 0.012 atm",
                Narration = "The caps' CO2 has about doubled the air, to 0.012 atm. That is Mars's own ceiling. Next: build remote mining outposts and supply lines so local industry can drive terraforming." },
            new GoalDef { Key = "mining", Meter = 'M', Target = MiningGoalMaterials, Title = "Mining & local industry: 100 Materials, EARTH < 50%",
                Narration = "Remote mining outposts and supply convoys now feed Mars's industry, and Earth dependence is under 50%. Next: thicken the air past the Armstrong limit." },
            new GoalDef { Key = "armstrong", Meter = 'P', Target = 0.062f, Title = "Past the Armstrong limit: 0.062 atm",
                Narration = "Air is past 0.062 atm: water no longer boils at body heat, so meltwater can stand. Next: protect the air with a global magnetic shield." },
            new GoalDef { Key = "shield", Meter = 'X', Target = 1f, Title = "Global magnetic shield",
                Narration = "A global magnetic field now protects Mars's atmosphere from solar wind stripping. Next: warm to 0°C with standing water." },
            new GoalDef { Key = "thaw", Meter = 'T', Target = 0f, Title = "0°C with standing water",
                Narration = "The planet is at 0°C with standing water. Next: wash toxic perchlorates out of the soil across your camps so plants can take hold." },
            new GoalDef { Key = "soil", Meter = 'S', Target = SoilCleanGoalPercent, Title = "Soil detoxified: 50% clean",
                Narration = "Half of Mars's reachable soil is cleared of toxic perchlorates. Plants can now spread across treated ground." },
            new GoalDef { Key = "plants", Meter = 'T', Target = 5f, Title = "5°C plant-safe line, first plants",
                Narration = "Past 5°C, and the first plants grow outdoors. Oxygen will climb over centuries of biosphere growth — use Time Skips to advance across decades." },
            new GoalDef { Key = "air50", Meter = 'P', Target = 0.5f, Title = "Air pressure 0.50 atm", Narration = "Air pressure has reached 0.50 atm." },
            new GoalDef { Key = "water10", Meter = 'W', Target = 10f, Title = "Liquid water 10%", Narration = "Liquid water covers 10% of the planet." },
            new GoalDef { Key = "pop24", Meter = 'N', Target = 24f, Title = "Population 24", Narration = "24 people now live on Mars." },
            new GoalDef { Key = "oxygen1", Meter = 'O', Target = 1f, Title = "Oxygen 1%", Narration = "Oxygen is 1% of the air, six times today's Mars." },
            new GoalDef { Key = "plants15", Meter = 'C', Target = 15f, Title = "Plant cover 15%", Narration = "Plants cover 15% of the ground." },
            new GoalDef { Key = "temp10", Meter = 'T', Target = 10f, Title = "Temperature 10°C", Narration = "The planet averages 10°C." },
            new GoalDef { Key = "air75", Meter = 'P', Target = 0.75f, Title = "Air pressure 0.75 atm", Narration = "Air pressure has reached 0.75 atm." },
            new GoalDef { Key = "water20", Meter = 'W', Target = 20f, Title = "Liquid water 20%", Narration = "Liquid water covers 20% of the planet." },
            new GoalDef { Key = "pop36", Meter = 'N', Target = 36f, Title = "Population 36", Narration = "36 people now live on Mars." },
            new GoalDef { Key = "oxygen5", Meter = 'O', Target = 5f, Title = "Oxygen 5%", Narration = "Oxygen is 5% of the air." },
            new GoalDef { Key = "plants30", Meter = 'C', Target = 30f, Title = "Plant cover 30%", Narration = "Plants cover 30% of the ground." },
            new GoalDef { Key = "temp15", Meter = 'T', Target = 15f, Title = "Temperature 15°C", Narration = "The planet averages 15°C, shirtsleeve weather." },
            new GoalDef { Key = "air100", Meter = 'P', Target = 1f, Title = "Air pressure 1.00 atm", Narration = "Air pressure has reached 1.00 atm, about Earth's." },
            new GoalDef { Key = "water30", Meter = 'W', Target = 30f, Title = "Liquid water 30%", Narration = "Liquid water covers 30% of the planet." },
            new GoalDef { Key = "plants50", Meter = 'C', Target = 50f, Title = "Plant cover 50%", Narration = "Plants cover half the ground." },
            new GoalDef { Key = "pop48", Meter = 'N', Target = 48f, Title = "Population 48", Narration = "48 people now live on Mars, the population a living planet needs." },
            new GoalDef { Key = "oxygen10", Meter = 'O', Target = 10f, Title = "Oxygen 10%", Narration = "Oxygen is 10% of the air." },
            new GoalDef { Key = "water40", Meter = 'W', Target = 40f, Title = "Liquid water 40%", Narration = "Seas cover 40% of the planet." },
            new GoalDef { Key = "plants70", Meter = 'C', Target = 70f, Title = "Plant cover 70%", Narration = "Plants cover 70% of the ground." },
            new GoalDef { Key = "living", Meter = '*', Title = "A living planet",
                Narration = "Breathable air under a global magnetic shield, 15°C, seas, clean soil, plants and 48 people across the planet. Mars is a living world." },
        };

        /// <summary>The phase 2–7 ladder (22 goals) as saved before the gaps pass: maps an old index to its key.</summary>
        public static readonly string[] LadderV1Keys =
        {
            "warming", "polar", "armstrong", "thaw", "plants", "air50", "water10", "oxygen1", "plants15", "temp10", "air75",
            "water20", "oxygen5", "plants30", "temp15", "air100", "water30", "plants50", "oxygen10", "water40", "plants70", "living"
        };
        /// <summary>The 25-goal ladder (v2, before realistic mining/shield/soil goals): maps a v2 index to its key.</summary>
        public static readonly string[] LadderV2Keys =
        {
            "warming", "polar", "armstrong", "thaw", "plants", "air50", "water10", "pop24", "oxygen1", "plants15", "temp10",
            "air75", "water20", "pop36", "oxygen5", "plants30", "temp15", "air100", "water30", "plants50", "pop48", "oxygen10",
            "water40", "plants70", "living"
        };
        public static int LadderVersion => MainGameRealisticPlanetData.Enabled ? 7 : 3;

        public static int GoalIndex(string key)
        {
            for (int i = 0; i < Goals.Length; i++) if (Goals[i].Key == key) return i;
            return -1;
        }
    }

    /// <summary>
    /// Phase 6 visible change in the camp view: the sun whitens as the air thickens (the ambient tint is in
    /// ClimateVisualStages). Scene objects only (no material assets are touched), so Play-mode changes revert on exit.
    /// </summary>
    public static class MainGamePlanetLookFx
    {
        static bool captured;
        static Color sun0;
        static Light sun;

        static Terrain terrain;
        static Vector4[] layerRemap0;
        static readonly List<(Renderer r, Color c0)> farGround = new();
        static MaterialPropertyBlock mpb;
        public static Color LastGroundTint { get; private set; } = Color.white;
        public static float LastGroundGreen { get; private set; }
        static Vector4[] layerRemapMin0;

        /// <summary>
        /// Gaps pass: the ground's colour follows the terraform stages. The camp terrain's layers (built at runtime by
        /// PlanetTerrainBuilder, not assets) are tinted through their diffuse remap; the distant ground meshes get a
        /// property-block tint. Nothing on disk changes.
        /// </summary>
        public static void TintGround(Color tint) => TintGround(tint, Color.white, 0f);

        /// <summary>
        /// Green-end pass: tint is the old multiplier; green (0..1) then blends the ground toward a lush grass colour
        /// (the textures are orange sand, so a multiplier alone only ever reached olive).
        /// </summary>
        public static void TintGround(Color tint, Color lush, float green)
        {
            LastGroundTint = tint;
            LastGroundGreen = green;
            if (terrain == null)
            {
                terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
                layerRemap0 = null;
                farGround.Clear();
                foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                {
                    if (r == null || r.sharedMaterial == null) continue;
                    var b = r.bounds.size;
                    if (b.x < 500f || b.z < 500f) continue;
                    // HGW-361: HDRP/LayeredLit handles real multi-layer PBR terraforming blending via _LayerMaskMap.
                    if (r.sharedMaterial.shader != null && r.sharedMaterial.shader.name == "HDRP/LayeredLit") continue;
                    if (!r.sharedMaterial.HasProperty("_BaseColor")) continue;
                    farGround.Add((r, r.sharedMaterial.GetColor("_BaseColor")));
                }
            }
            if (terrain != null && terrain.terrainData != null)
            {
                var layers = terrain.terrainData.terrainLayers;
                if (layers != null && layers.Length > 0)
                {
                    if (layerRemap0 == null || layerRemap0.Length != layers.Length)
                    {
                        layerRemap0 = new Vector4[layers.Length];
                        layerRemapMin0 = new Vector4[layers.Length];
                        for (int i = 0; i < layers.Length; i++)
                        {
                            layerRemap0[i] = layers[i] != null ? layers[i].diffuseRemapMax : Vector4.one;
                            layerRemapMin0[i] = layers[i] != null ? layers[i].diffuseRemapMin : Vector4.zero;
                        }
                    }
                    bool changed = false;
                    for (int i = 0; i < layers.Length; i++)
                    {
                        if (layers[i] == null) continue;
                        // Only runtime layers: never touch a TerrainLayer asset.
                        if (!string.IsNullOrEmpty(layers[i].name) && layers[i].hideFlags == HideFlags.None && IsAsset(layers[i])) continue;
                        var v0 = layerRemap0[i];
                        var m0 = layerRemapMin0[i];
                        var v = new Vector4(v0.x * tint.r, v0.y * tint.g, v0.z * tint.b, v0.w);
                        var m = m0;
                        if (green > 0.001f)
                        {
                            // Remap each channel into a narrow band around the lush colour: the sand's detail stays, its orange goes.
                            var hi = new Vector4(Mathf.Min(1.1f, lush.r * 1.15f), Mathf.Min(1.1f, lush.g * 1.15f), Mathf.Min(1.1f, lush.b * 1.15f), v0.w);
                            var lo = new Vector4(lush.r * 0.50f, lush.g * 0.50f, lush.b * 0.50f, m0.w);
                            v = Vector4.Lerp(v, hi, green);
                            m = Vector4.Lerp(m0, lo, green);
                        }
                        if (layers[i].diffuseRemapMax != v || layers[i].diffuseRemapMin != m) { layers[i].diffuseRemapMax = v; layers[i].diffuseRemapMin = m; changed = true; }
                    }
                    if (changed) terrain.terrainData.terrainLayers = layers;
                }
            }
            if (farGround.Count > 0)
            {
                mpb ??= new MaterialPropertyBlock();
                foreach (var (r, c0) in farGround)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(mpb);
                    var far = new Color(c0.r * tint.r, c0.g * tint.g, c0.b * tint.b, c0.a);
                    if (green > 0.001f) far = Color.Lerp(far, new Color(lush.r * 1.1f, lush.g * 1.1f, lush.b * 1.1f, c0.a), green);
                    mpb.SetColor("_BaseColor", far);
                    r.SetPropertyBlock(mpb);
                }
            }
        }

        static bool IsAsset(UnityEngine.Object o)
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.Contains(o);
#else
            return false;
#endif
        }

        public static void Apply(float look, float air)
        {
            if (!captured)
            {
                captured = true;
                foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional) { sun = l; break; }
                sun0 = sun != null ? sun.color : Color.white;
            }
            else if (sun == null)
            {
                // The scene reloaded (camp switch or Continue): same scene, so the same starting sun color.
                foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional) { sun = l; break; }
            }
            // Ambient sky/equator/ground colors are set by ClimateVisualStages from the same planet look value.
            if (sun != null) sun.color = Color.Lerp(sun0, new Color(0.85f, 0.95f, 1f), Mathf.Clamp01(air) * 0.8f);
        }

        /// <summary>HGW-361: Drive 4-layer HDRP/LayeredLit splat mask across Dust, Cliff, Damp/Lichen, and Lush Grass.</summary>
        public static void UpdateTerraformingSurface(float damp01, float moss01, float grass01)
        {
            GameDevTV.RTS.Environment.HDRPTerrainSurface.UpdateTerraformingBlend(damp01, moss01, grass01);
        }

        /// <summary>A new scene load: capture the scene's own colors again.</summary>
        public static void Reset() { captured = false; sun = null; terrain = null; layerRemap0 = null; layerRemapMin0 = null; farGround.Clear(); }
    }

    /// <summary>
    /// Green-end pass: runtime outdoor flora and basin-conforming ponds.
    /// Water surfaces strictly conform to local terrain basins with tucked perimeters (zero floating planes),
    /// and outdoor vegetation is ground-snapped to true planet height and culled if submerged by ponds or flood water.
    /// </summary>
    public static class MainGameFlora
    {
        public const int MaxPieces = 260;
        public const int MaxPonds = 12;
        public const float DefaultShorelineMargin = 0.25f;

        enum Kind { Tuft, Bush, PineTree, BroadleafTree }

        struct PondRecord
        {
            public Vector2 Center;
            public float RadiusX;
            public float RadiusZ;
            public float WaterY;
            public bool Active;
        }

        static Transform floraRoot, pondRoot;
        static GameDevTV.RTS.Environment.HDRPFoliageWindSway windSway;
        static readonly List<(Transform t, Kind kind, float h)> pieces = new();
        static readonly List<(Transform t, Mesh mesh, Vector2 anchor, bool placed)> ponds = new();
        static readonly List<PondRecord> activePonds = new();
        static GameDevTV.RTS.Environment.HDRPFoliageBuilder.FoliageAssetPack foliagePack;
        static Material pondMat;

        public static int PieceCount => pieces.Count;
        public static int PondCount => ponds.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            floraRoot = null;
            pondRoot = null;
            windSway = null;
            foliagePack = default;
            pondMat = null;
            pieces.Clear();
            ponds.Clear();
            activePonds.Clear();
        }

        /// <summary>How many pieces for a plant-cover fraction (0..1 of the win cover).</summary>
        public static int TargetPieces(float cover01) => Mathf.Clamp(5 + Mathf.RoundToInt(Mathf.Clamp01(cover01) * (MaxPieces - 5)), 5, MaxPieces);
        public static int TargetPonds(float water01) => water01 <= 0.02f ? 0 : Mathf.Clamp(1 + Mathf.RoundToInt(water01 * (MaxPonds - 1)), 1, MaxPonds);

        static float Hash(int n, int k) { float v = Mathf.Sin(n * 12.9898f + k * 78.233f) * 43758.5453f; return v - Mathf.Floor(v); }

        /// <summary>
        /// True if the world position is underwater or within <paramref name="shorelineMargin"/> of any active pond
        /// or camp flood water. Used by MainGameFlora and VegetationManager to guarantee zero underwater vegetation.
        /// </summary>
        public static bool IsSubmerged(Vector3 world, float groundY, float shorelineMargin = DefaultShorelineMargin)
        {
            if (MainGameFloodWater.TryGetActiveWaterLevel(world, out float floodY) && groundY < floodY + shorelineMargin)
                return true;

            for (int i = 0; i < activePonds.Count; i++)
            {
                var p = activePonds[i];
                if (!p.Active) continue;
                float dx = world.x - p.Center.x;
                float dz = world.z - p.Center.y;
                float rx = Mathf.Max(0.25f, p.RadiusX);
                float rz = Mathf.Max(0.25f, p.RadiusZ);
                float normSq = (dx * dx) / (rx * rx) + (dz * dz) / (rz * rz);
                // Strictly keep plants out of the pond footprint + a shoreline buffer ring.
                if (normSq <= 1.38f)
                    return true;
                float maxR = Mathf.Max(rx, rz) + 1.2f;
                if (dx * dx + dz * dz <= maxR * maxR && groundY < p.WaterY + shorelineMargin)
                    return true;
            }
            return false;
        }

        public static void Sync(Transform root, float cover01, float water01)
        {
            if (!Application.isPlaying || root == null) return;
            cover01 = Mathf.Clamp01(cover01);
            EnsureAssets();
            if (!foliagePack.Valid) return;

            if (floraRoot != root)
            {
                for (int i = root.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(root.GetChild(i).gameObject);
                pieces.Clear();
                floraRoot = root;
                windSway = root.GetComponent<GameDevTV.RTS.Environment.HDRPFoliageWindSway>();
                if (windSway == null) windSway = root.gameObject.AddComponent<GameDevTV.RTS.Environment.HDRPFoliageWindSway>();
                windSway.ClearEntries();
            }

            Vector3 home = root.position;

            // Sync ponds FIRST so activePonds has accurate basin positions and water levels before placing/culling plants.
            SyncPonds(home, water01);

            int want = TargetPieces(cover01);
            float treeMaturity = Mathf.Lerp(0.55f, 1.28f, cover01);
            for (int n = pieces.Count; n < want; n++)
            {
                float t = Hash(n, 1);
                Kind kind = Kind.Tuft;
                float treeP = Mathf.Clamp01((cover01 - 0.18f) / 0.55f) * 0.34f;
                if (n < 10 || t < 0.34f) kind = Kind.Bush;
                if (n >= 12 && t >= 0.34f && t < 0.34f + treeP)
                    kind = Hash(n, 11) < 0.58f ? Kind.PineTree : Kind.BroadleafTree;
                else if (n >= 10 && t >= 0.34f + treeP)
                    kind = Kind.Tuft;

                var go = new GameObject("Outdoor Plant");
                go.transform.SetParent(root, false);
                var mf = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                int shade = Mathf.Clamp(Mathf.FloorToInt(Mathf.Clamp01(Hash(n, 3)) * 2.999f), 0, 2);
                switch (kind)
                {
                    case Kind.PineTree:
                        mf.sharedMesh = foliagePack.PineTreeMesh;
                        mr.sharedMaterials = new[] { foliagePack.BarkMat, foliagePack.PineMats[shade % foliagePack.PineMats.Length] };
                        break;
                    case Kind.BroadleafTree:
                        mf.sharedMesh = foliagePack.BroadleafTreeMesh;
                        mr.sharedMaterials = new[] { foliagePack.BarkMat, foliagePack.BroadleafMats[shade % foliagePack.BroadleafMats.Length] };
                        break;
                    case Kind.Bush:
                        mf.sharedMesh = foliagePack.WoodyShrubMesh;
                        mr.sharedMaterials = new[] { foliagePack.BarkMat, foliagePack.BroadleafMats[shade % foliagePack.BroadleafMats.Length] };
                        break;
                    default:
                        mf.sharedMesh = foliagePack.SedgeTuftMesh;
                        mr.sharedMaterials = new[] { foliagePack.SedgeMats[shade % foliagePack.SedgeMats.Length] };
                        break;
                }
                mr.shadowCastingMode = kind == Kind.Tuft
                    ? UnityEngine.Rendering.ShadowCastingMode.Off
                    : UnityEngine.Rendering.ShadowCastingMode.On;
                mr.receiveShadows = true;

                float a = n * 2.39996f + Hash(n, 4) * 0.6f;
                float rBase = (kind == Kind.PineTree || kind == Kind.BroadleafTree) ? 9.5f : 5.2f;
                float r = rBase + 1.85f * Mathf.Sqrt(n + 1f) * (0.82f + 0.38f * Hash(n, 5));
                go.transform.localPosition = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                go.transform.localRotation = Quaternion.Euler((Hash(n, 12) - 0.5f) * 5f, Hash(n, 6) * 360f, (Hash(n, 13) - 0.5f) * 5f);
                if (windSway != null && kind != Kind.Tuft)
                    windSway.Register(go.transform, kind == Kind.Bush ? 1.4f : 1.1f, Hash(n, 14) * 6.283f);
                pieces.Add((go.transform, kind, Hash(n, 2)));
            }

            for (int n = 0; n < pieces.Count; n++)
            {
                var (tr, kind, h) = pieces[n];
                if (tr == null) continue;
                if (n >= want)
                {
                    tr.gameObject.SetActive(false);
                    continue;
                }

                var wp = tr.position;
                float groundY = GroundY(wp, home.y);
                // Strictly cull any plant submerged by a pond or camp flood water, or sitting on a building pad.
                if (IsSubmerged(wp, groundY, DefaultShorelineMargin) || IsOnBuildingPad(wp))
                {
                    tr.gameObject.SetActive(false);
                    continue;
                }

                tr.gameObject.SetActive(true);
                bool isTree = kind == Kind.PineTree || kind == Kind.BroadleafTree;
                float k = isTree ? 0.85f + 0.55f * h : kind == Kind.Bush ? 0.78f + 0.62f * h : 0.85f + 0.85f * h;
                float baseScale = kind == Kind.Tuft
                    ? Mathf.Lerp(0.95f, 1.80f, cover01)
                    : kind == Kind.Bush ? Mathf.Lerp(0.85f, 1.55f, cover01) : treeMaturity;
                tr.localScale = Vector3.one * baseScale * k;
                // Embed roots slightly (-0.06m) so trunks and tufts never float on tilted Martian regolith.
                tr.position = new Vector3(wp.x, groundY - 0.06f, wp.z);
            }
        }

        static void SyncPonds(Vector3 home, float water01)
        {
            int want = TargetPonds(water01);
            if (want > 0 && pondRoot == null)
            {
                pondRoot = new GameObject("Outdoor Water").transform;
                pondRoot.position = Vector3.zero;
                ponds.Clear();
            }
            activePonds.Clear();
            if (pondRoot == null) return;

            for (int n = ponds.Count; n < want; n++)
            {
                var go = new GameObject("Outdoor Pond");
                go.layer = 2; // Ignore Raycast
                go.transform.SetParent(pondRoot, false);
                var mf = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                var mesh = new Mesh { name = $"OutdoorPondMesh_{n}" };
                mf.sharedMesh = mesh;
                mr.sharedMaterial = pondMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = true;

                float a = n * 2.39996f + 0.9f;
                float r = 9.5f + 2.6f * n + 3f * Hash(n, 7);
                Vector2 rawAnchor = new Vector2(home.x + Mathf.Cos(a) * r, home.z + Mathf.Sin(a) * r);
                Vector2 basinCenter = FindLocalBasin(rawAnchor, home.y);
                ponds.Add((go.transform, mesh, basinCenter, false));
            }

            for (int n = 0; n < ponds.Count; n++)
            {
                var entry = ponds[n];
                if (entry.t == null) continue;
                if (n >= want)
                {
                    entry.t.gameObject.SetActive(false);
                    continue;
                }

                float d = Mathf.Lerp(2.0f, 5.4f, water01) * (0.72f + 0.56f * Hash(n, 8)) * (n == 0 ? 1.25f : 1f);
                float rx = d * 0.5f;
                float rz = d * (0.70f + 0.30f * Hash(n, 9)) * 0.5f;

                if (BuildBasinWaterMesh(entry.mesh, entry.anchor, home.y, rx, rz, out float waterY))
                {
                    entry.t.position = Vector3.zero;
                    entry.t.rotation = Quaternion.identity;
                    entry.t.localScale = Vector3.one;
                    entry.t.gameObject.SetActive(true);
                    activePonds.Add(new PondRecord
                    {
                        Center = entry.anchor,
                        RadiusX = rx,
                        RadiusZ = rz,
                        WaterY = waterY,
                        Active = true
                    });
                }
                else
                {
                    entry.t.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>Search a 3x3 local neighborhood around the candidate anchor to settle ponds into real terrain depressions.</summary>
        static Vector2 FindLocalBasin(Vector2 anchor, float fallbackY)
        {
            Vector2 best = anchor;
            float bestY = GroundY(new Vector3(anchor.x, fallbackY, anchor.y), fallbackY);
            const float step = 2.5f;
            for (int iz = -1; iz <= 1; iz++)
                for (int ix = -1; ix <= 1; ix++)
                {
                    if (ix == 0 && iz == 0) continue;
                    Vector2 cand = new Vector2(anchor.x + ix * step, anchor.y + iz * step);
                    float cy = GroundY(new Vector3(cand.x, fallbackY, cand.y), fallbackY);
                    if (cy < bestY)
                    {
                        bestY = cy;
                        best = cand;
                    }
                }
            return best;
        }

        /// <summary>
        /// Builds a subdivided circular water surface conforming to the terrain basin at <paramref name="center"/>.
        /// Interior vertices sit at a level water surface; outer perimeter vertices tuck strictly beneath local
        /// terrain so no water edge can ever float above downhill ground.
        /// </summary>
        static bool BuildBasinWaterMesh(Mesh mesh, Vector2 center, float fallbackY, float rx, float rz, out float waterY)
        {
            const int rings = 3;
            const int segs = 20;

            float centerY = GroundY(new Vector3(center.x, fallbackY, center.y), fallbackY);
            float minRimY = float.MaxValue;
            float sumRimY = 0f;
            for (int s = 0; s < segs; s++)
            {
                float ang = (s / (float)segs) * Mathf.PI * 2f;
                float wx = center.x + Mathf.Cos(ang) * rx;
                float wz = center.y + Mathf.Sin(ang) * rz;
                float gy = GroundY(new Vector3(wx, fallbackY, wz), fallbackY);
                if (gy < minRimY) minRimY = gy;
                sumRimY += gy;
            }
            float avgRimY = sumRimY / segs;
            // Level water surface sits in the basin, capped strictly below the lowest rim or gently pooled at centerY + 0.05m.
            float desiredDepth = Mathf.Clamp((avgRimY - centerY) * 0.72f, 0.07f, 0.30f);
            waterY = Mathf.Min(centerY + desiredDepth, Mathf.Max(centerY + 0.06f, minRimY + 0.04f));

            int vertCount = 1 + rings * segs;
            var verts = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            verts[0] = new Vector3(center.x, Mathf.Max(waterY, centerY + 0.025f), center.y);
            uvs[0] = new Vector2(0.5f, 0.5f);

            for (int r = 1; r <= rings; r++)
            {
                float frac = r / (float)rings;
                for (int s = 0; s < segs; s++)
                {
                    float ang = (s / (float)segs) * Mathf.PI * 2f;
                    float ca = Mathf.Cos(ang);
                    float sa = Mathf.Sin(ang);
                    float wx = center.x + ca * rx * frac;
                    float wz = center.y + sa * rz * frac;
                    float gy = GroundY(new Vector3(wx, fallbackY, wz), fallbackY);

                    float y = waterY;
                    if (r == rings)
                    {
                        // Outer shoreline edge always tucks slightly below terrain so it NEVER floats in midair.
                        y = Mathf.Min(waterY, gy - 0.06f);
                    }
                    else if (r == rings - 1)
                    {
                        // Inner shoreline ring transitions smoothly if the terrain drops off on a slope.
                        y = Mathf.Min(waterY, gy + 0.02f);
                    }

                    int idx = 1 + (r - 1) * segs + s;
                    verts[idx] = new Vector3(wx, y, wz);
                    uvs[idx] = new Vector2(0.5f + ca * 0.5f * frac, 0.5f + sa * 0.5f * frac);
                }
            }

            var tris = new List<int>(segs * 3 + (rings - 1) * segs * 6);
            // Center fan
            for (int s = 0; s < segs; s++)
            {
                int next = (s + 1) % segs;
                tris.Add(0);
                tris.Add(1 + next);
                tris.Add(1 + s);
            }
            // Concentric rings
            for (int r = 1; r < rings; r++)
            {
                int innerStart = 1 + (r - 1) * segs;
                int outerStart = 1 + r * segs;
                for (int s = 0; s < segs; s++)
                {
                    int next = (s + 1) % segs;
                    int i0 = innerStart + s;
                    int i1 = innerStart + next;
                    int o0 = outerStart + s;
                    int o1 = outerStart + next;
                    tris.Add(i0); tris.Add(i1); tris.Add(o1);
                    tris.Add(i0); tris.Add(o1); tris.Add(o0);
                }
            }

            mesh.Clear();
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return true;
        }

        static float GroundY(Vector3 world, float fallback)
        {
            if (GameDevTV.RTS.Environment.PlanetGenerator.Instance != null)
                return GameDevTV.RTS.Player.ColonyTileGrid.SampleGroundY(world);
            var t = Terrain.activeTerrain;
            if (t == null || t.terrainData == null) return fallback;
            return t.SampleHeight(world) + t.GetPosition().y;
        }

        static bool IsOnBuildingPad(Vector3 world)
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null || ctrl.Colony == null || ctrl.Colony.Board == null) return false;
            var tiles = ctrl.Colony.Board.Tiles;
            for (int i = 0; i < tiles.Count; i++)
            {
                if (tiles[i].Building == MainGameBuildingId.None) continue;
                if (!ctrl.TryGetCell(i, out Vector2Int cell)) continue;
                Vector3 tw = GameDevTV.RTS.Player.ColonyTileGrid.CellToWorldOnGround(cell);
                float dx = world.x - tw.x;
                float dz = world.z - tw.z;
                if (dx * dx + dz * dz < 11.5f) return true;
            }
            return false;
        }

        static void EnsureAssets()
        {
            if (foliagePack.Valid && pondMat != null) return;
            foliagePack = GameDevTV.RTS.Environment.HDRPFoliageBuilder.GetOrBuildPack();

            if (pondMat == null)
            {
                // Translucent reflective HDRP basin water material.
                var waterShader = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
                pondMat = new Material(waterShader) { name = "Flora Pond", hideFlags = HideFlags.HideAndDontSave };
                if (pondMat.HasProperty("_SurfaceType")) pondMat.SetFloat("_SurfaceType", 1f);
                if (pondMat.HasProperty("_BlendMode")) pondMat.SetFloat("_BlendMode", 0f);
                if (pondMat.HasProperty("_ZWrite")) pondMat.SetFloat("_ZWrite", 0f);
                pondMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                pondMat.renderQueue = 3000;
                var waterCol = new Color(0.10f, 0.38f, 0.56f, 0.78f);
                if (pondMat.HasProperty("_BaseColor")) pondMat.SetColor("_BaseColor", waterCol);
                else pondMat.color = waterCol;
                if (pondMat.HasProperty("_Smoothness")) pondMat.SetFloat("_Smoothness", 0.94f);
                if (pondMat.HasProperty("_Metallic")) pondMat.SetFloat("_Metallic", 0.05f);
                UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(pondMat);
            }
        }
    }

    public sealed class MainGameWorksJob
    {
        public MainGamePlanetProject Project;
        /// <summary>Continuous years remaining until this planetary project completes.</summary>
        public float YearsLeft;
        public float TotalYears;
        /// <summary>Legacy compatibility accessor (approximate shifts remaining).</summary>
        public int ShiftsLeft
        {
            get => Math.Max(0, Mathf.CeilToInt(YearsLeft * 52f));
            set => YearsLeft = Math.Max(0f, value / 52f);
        }
    }

    /// <summary>
    /// The real-life terraform chapter (PK item 18 phases 2–7, Brian t680s2531): planetary projects, polar CO2, imported
    /// volatiles, atmospheric loss and the magnetic shield, the biology ladder and oxygen, flood risk, trade routes,
    /// 12-year skips (section J) and the living-planet win.
    /// </summary>
    public sealed partial class MainGameColony
    {
        readonly int[] projectsBuilt = new int[(int)MainGamePlanetProject.AerogelCover + 1];
        readonly List<MainGameWorksJob> worksJobs = new();
        readonly Dictionary<string, int> junctureYears = new();

        public int Year { get; private set; } = MainGameWorksData.LandingYear;
        /// <summary>Fractional progress (0..1) through the current calendar year.</summary>
        public float YearFraction { get; private set; }
        public float CalendarYear => Year + YearFraction;
        public int SkipsTaken { get; private set; }
        public float PlantCover { get; private set; }
        public float PolarCo2Left { get; private set; } = MainGameWorksData.PolarCo2Reservoir;
        /// <summary>Imported water still frozen; it melts in once water can stand.</summary>
        public float FrozenWaterReserve { get; private set; }
        /// <summary>Cumulative Materials produced by mining/regolith industry and supply lines in the terraforming chapter.</summary>
        public float PlanetMaterialsMined { get; private set; }
        /// <summary>Percent (0–100) of Martian soil cleared of toxic perchlorates.</summary>
        public float SoilCleaned { get; private set; }

        public void RecordMinedMaterials(float amount)
        {
            if (TerraformChapterActive && amount > 0f) PlanetMaterialsMined += amount;
        }

        public int FoundedMiningCamps(bool workingOnly)
        {
            int n = 0;
            foreach (var s in planetSectors)
            {
                if (!s.Founded) continue;
                bool mining = s.Def.Specialty == MainGameSectorSpecialty.MineralHighlands
                    || s.Def.Specialty == MainGameSectorSpecialty.LowlandBasin;
                if (!mining) continue;
                if (workingOnly && s.Index != ActiveCampIndex && (s.Stalled || s.FloodShifts > 0 || s.Crew.Count == 0)) continue;
                n++;
            }
            return n;
        }
        public bool LivingPlanetWon { get; private set; }
        public bool LivingPlanetCelebrated { get; private set; }
        public bool FloodWarned { get; private set; }
        public bool Flooded { get; private set; }
        public string LastSkipNote { get; private set; } = "";
        /// <summary>Shifts played since the last goal (pacing: <see cref="MainGameWorksData.MinShiftsPerGoal"/>).</summary>
        public int ShiftsSinceGoal { get; private set; } = MainGameWorksData.MinShiftsPerGoal;
        public IReadOnlyList<MainGameWorksJob> WorksJobs => worksJobs;

        /// <summary>Finished, unbroken Greenhouse-Gas Factories at the camp currently in view.</summary>
        public int GhgFactoryCountHere => CountFinished(MainGameBuildingId.GhgFactory);

        /// <summary>All placed Greenhouse-Gas Factories at the camp currently in view (including broken ones awaiting repair).</summary>
        public int GhgFactoryBuiltHere
        {
            get
            {
                int n = 0;
                foreach (var t in Board.Tiles)
                    if (t.Building == MainGameBuildingId.GhgFactory) n++;
                return n;
            }
        }

        /// <summary>Broken Greenhouse-Gas Factories at the camp currently in view.</summary>
        public int GhgFactoryBrokenHere
        {
            get
            {
                int n = 0;
                foreach (var t in Board.Tiles)
                    if (t.Building == MainGameBuildingId.GhgFactory && t.Broken) n++;
                return n;
            }
        }

        /// <summary>Finished, unbroken, powered Greenhouse-Gas Factories at the camp currently in view.</summary>
        public int GhgFactoryPoweredCountHere
        {
            get
            {
                int n = 0;
                foreach (var t in Board.Tiles)
                    if (t.Building == MainGameBuildingId.GhgFactory && !t.Broken && IsPowered(t.Index)) n++;
                return n;
            }
        }

        /// <summary>Greenhouse-Gas Factory construction sites at the camp currently in view.</summary>
        public int GhgFactorySitesCountHere
        {
            get
            {
                int n = 0;
                foreach (var s in Board.Sites)
                    if (s.Id == MainGameBuildingId.GhgFactory) n++;
                return n;
            }
        }

        /// <summary>Finished (including broken) + under-construction GHG Factories at the camp currently in view (capped per camp).</summary>
        public int GhgFactoryTotalHere => GhgFactoryBuiltHere + GhgFactorySitesCountHere;

        /// <summary>All built Greenhouse-Gas Factories across all founded camps (including broken ones awaiting repair).</summary>
        public int GhgFactoryBuiltCount
        {
            get
            {
                int n = GhgFactoryBuiltHere;
                foreach (var s in planetSectors)
                    if (s.Founded && s.Index != ActiveCampIndex) n += s.BgGhgCount;
                return n;
            }
        }

        /// <summary>Finished, unbroken Greenhouse-Gas Factories across all founded camps.</summary>
        public int GhgFactoryCount
        {
            get
            {
                int n = GhgFactoryCountHere;
                foreach (var s in planetSectors)
                    if (s.Founded && s.Index != ActiveCampIndex) n += s.BgGhgCount;
                return n;
            }
        }

        /// <summary>Finished, unbroken, powered Greenhouse-Gas Factories across all working camps.</summary>
        public int GhgFactoryPoweredCount
        {
            get
            {
                int n = GhgFactoryPoweredCountHere;
                foreach (var s in planetSectors)
                    if (s.Founded && s.Index != ActiveCampIndex && !s.Stalled && s.FloodShifts <= 0 && s.Crew.Count > 0)
                        n += s.BgGhgPowered;
                return n;
            }
        }

        /// <summary>Greenhouse-Gas Factory construction sites across all founded camps.</summary>
        public int GhgFactorySitesCount
        {
            get
            {
                int n = GhgFactorySitesCountHere;
                foreach (var s in planetSectors)
                    if (s.Founded && s.Index != ActiveCampIndex) n += s.BgGhgSites;
                return n;
            }
        }

        /// <summary>Number of working camps running at least one powered GHG factory (more camps mix gases faster).</summary>
        public int GhgActiveCampCount
        {
            get
            {
                int n = GhgFactoryPoweredCountHere > 0 ? 1 : 0;
                foreach (var s in planetSectors)
                    if (s.Founded && s.Index != ActiveCampIndex && !s.Stalled && s.FloodShifts <= 0 && s.Crew.Count > 0 && s.BgGhgPowered > 0)
                        n++;
                return n;
            }
        }

        /// <summary>Warming approach speed multiplier from spreading GHG factories across multiple camps.</summary>
        public float GhgWarmingSpeedFactor => MainGameRealisticPlanetData.Enabled ? 1f :
            1f + MainGameWorksData.GhgMultiCampWarmSpeedBonus * Math.Max(0, GhgActiveCampCount + SupportedRemoteRigCampCount - 1);

        /// <summary>All finished + under-construction + legacy GHG Factories across all camps.</summary>
        public int GhgFactoryTotalCount =>
            projectsBuilt[(int)MainGamePlanetProject.GreenhouseFactory] + GhgFactoryCount + GhgFactorySitesCount + GhgExpansionUnits;

        /// <summary>Operational (powered) placed GHG Factories across all camps plus legacy off-map projects, capped at max 5 effective heat.</summary>
        public int ActiveGhgFactoryCount =>
            Math.Min(MainGameWorksData.GreenhouseFactoryMax,
                projectsBuilt[(int)MainGamePlanetProject.GreenhouseFactory] + GhgFactoryPoweredCount + GhgExpansionOnline);

        public static string GhgFactoryBadgeText() => MainGameRealisticPlanetData.Enabled ? "+1 Mt/yr" : "+6°C WARM";

        public static string GhgFactoryCardText() => MainGameRealisticPlanetData.Enabled
            ? $"<b>Greenhouse-Gas Factory</b>\nCosts <b>{MainGameData.GhgFactoryMineralCost} Materials</b>, {MainGameData.BuildTimeText(MainGameBuildingId.GhgFactory)}.\n"
              + $"Draws <b>{MainGameData.GhgFactoryPowerKw} kW</b> for local control. Max {MainGameWorksData.GreenhouseFactoryMax} at Landing Basin (deploy Remote Warming Rigs to outposts from Plan (G)).\n"
              + "Each powered factory runs a <b>1 GW</b> complex making <b>1 Mt of C3F8 a year</b>. Optional and slow: Mars has too little fluorine to warm the whole planet this way. Expand GHG factories in PROJECTS adds 5 more units at a time."
            : $"<b>Greenhouse-Gas Factory</b>\nCosts <b>{MainGameData.GhgFactoryMineralCost} Materials</b>, {MainGameData.BuildTimeText(MainGameBuildingId.GhgFactory)}.\n"
            + $"Draws <b>{MainGameData.GhgFactoryPowerKw} kW</b> power. Max {MainGameWorksData.GreenhouseFactoryMax} per camp (Landing Basin only; deploy Remote Warming Rigs to outposts from Plan (G)).\n"
            + $"Each powered factory adds <b>+{MainGameWorksData.GreenhouseFactoryHeat:0}°C</b> to Mars's warming target.";

        public int Built(MainGamePlanetProject p)
        {
            if (p == MainGamePlanetProject.GreenhouseFactory)
                return Math.Min(MainGameWorksData.GreenhouseFactoryMax,
                    projectsBuilt[(int)p] + GhgFactoryBuiltCount + GhgExpansionUnits);
            return projectsBuilt[(int)p];
        }

        public int Queued(MainGamePlanetProject p)
        {
            int n = 0;
            foreach (var j in worksJobs) if (j.Project == p) n++;
            if (p == MainGamePlanetProject.GreenhouseFactory)
                n += GhgFactorySitesCount + (MainGameRealisticPlanetData.Enabled ? GhgExpansionQueued : 0);
            return n;
        }

        public bool MagneticShieldOnline => Built(MainGamePlanetProject.MagneticShield) > 0 || Built(MainGamePlanetProject.EquatorialCables) > 0;
        public bool MicrobesSeeded => Built(MainGamePlanetProject.SeedMicrobes) > 0;
        public bool LichenSeeded => Built(MainGamePlanetProject.SeedLichen) > 0;
        public bool PlantsSeeded => Built(MainGamePlanetProject.SeedPlants) > 0;
        public bool LiquidWaterPossible => MainGameRealisticPlanetData.Enabled ? realisticPlanet.LiquidWaterPossible :
            PlanetTemperature + 0.0001f >= 0f && PlanetAtmosphere + 0.00001f >= MainGameWorksData.ArmstrongAtm;
        public bool Breathable => MainGameRealisticPlanetData.Enabled ? realisticPlanet.Breathable : PlanetOxygen + 0.0001f >= MainGameWorksData.BreathableOxygen
            && PlanetAtmosphere + 0.0001f >= MainGameWorksData.WinAtmosphere;

        // ── HGW-340: Progressive Atmosphere Suit Stages ────────────────────
        /// <summary>Highest atmosphere suit milestone already announced (0 = EVA only, 1 = Breather Mask, 2 = Shirtsleeve).</summary>
        public int SuitStageAnnounced { get; internal set; }

        public AtmosphereSuitStage CurrentSuitStage
        {
            get
            {
                if (MainGameRealisticPlanetData.Enabled) return RealisticSuitStage(0f);
                if (PlanetAtmosphere + 0.0001f >= MainGameWorksData.ShirtsleeveMinAtm
                    && PlanetTemperature + 0.0001f >= MainGameWorksData.ShirtsleeveMinTempC
                    && PlanetOxygen + 0.0001f >= MainGameWorksData.ShirtsleeveMinO2)
                    return AtmosphereSuitStage.Shirtsleeve;
                if (PlanetAtmosphere + 0.0001f >= MainGameWorksData.BreatherSuitMinAtm
                    && PlanetTemperature + 0.0001f >= MainGameWorksData.BreatherSuitMinTempC)
                    return AtmosphereSuitStage.BreatherMaskGear;
                return AtmosphereSuitStage.FullEvaSpacesuit;
            }
        }

        /// <summary>
        /// Colony O2 life-support multiplier by outdoor atmosphere stage:
        /// Stage 0 (Full EVA) = 100%, Stage 1 (Breather Mask) = 55%, Stage 2 (Shirtsleeve breathable) = 0%.
        /// </summary>
        public float SuitOxygenDrainFactor => CurrentSuitStage switch
        {
            AtmosphereSuitStage.Shirtsleeve => 0f,
            AtmosphereSuitStage.BreatherMaskGear => 0.55f,
            _ => 1f
        };

        /// <summary>
        /// Gradual per-colonist suit transition as Mars crosses atmospheric thresholds, so crew members
        /// visibly adopt breather gear and later shirtsleeve workwear progressively in real time.
        /// </summary>
        public AtmosphereSuitStage EffectiveSuitStageForColonist(int colonistId)
        {
            float stagger = ((uint)(colonistId * 2654435761u) % 100u) / 100f;
            if (MainGameRealisticPlanetData.Enabled) return RealisticSuitStage(stagger);
            float s2Atm = MainGameWorksData.ShirtsleeveMinAtm + stagger * 0.07f;
            float s2Temp = MainGameWorksData.ShirtsleeveMinTempC + stagger * 2.0f;
            float s2O2 = MainGameWorksData.ShirtsleeveMinO2 + stagger * 1.2f;
            if (PlanetAtmosphere + 0.0001f >= s2Atm
                && PlanetTemperature + 0.0001f >= s2Temp
                && PlanetOxygen + 0.0001f >= s2O2)
                return AtmosphereSuitStage.Shirtsleeve;

            float s1Atm = MainGameWorksData.BreatherSuitMinAtm + stagger * 0.04f;
            float s1Temp = MainGameWorksData.BreatherSuitMinTempC + stagger * 3.0f;
            if (PlanetAtmosphere + 0.0001f >= s1Atm
                && PlanetTemperature + 0.0001f >= s1Temp)
                return AtmosphereSuitStage.BreatherMaskGear;

            return AtmosphereSuitStage.FullEvaSpacesuit;
        }

        void CheckAtmosphereSuitMilestones(List<string> log, List<string> parts)
        {
            var stage = CurrentSuitStage;
            if (stage >= AtmosphereSuitStage.BreatherMaskGear && SuitStageAnnounced < 1)
            {
                SuitStageAnnounced = 1;
                string note = MainGameRealisticPlanetData.Enabled ? "Atmosphere milestone: Mars air passed the 6.3 kPa Armstrong limit at −20°C or warmer. Colonists switch from bulky EVA suits to light counter-pressure suits with pressure-breathing oxygen masks (colony O2 drain -45%)." : "Atmosphere milestone: Mars air passed 0.10 atm & -10°C — colonists are transitioning from bulky EVA spacesuits to thermal workwear with compact breather masks (colony O2 drain -45%).";
                LastTerraformNote = note;
                log?.Add(note);
                parts?.Add("breather-mask habitable");
            }
            if (stage >= AtmosphereSuitStage.Shirtsleeve && SuitStageAnnounced < 2)
            {
                SuitStageAnnounced = 2;
                string note = MainGameRealisticPlanetData.Enabled ? "Atmosphere milestone: Mars air is breathable (10 kPa O2, under 1 kPa CO2). Colonists can work outside in outdoor workwear (colony O2 drain eliminated)." : "Atmosphere milestone: Mars air is now breathable (0.65+ atm, 0°C+, 16%+ O2) — colonists can work outside in shirtsleeve colony clothes with no helmets or spacesuits (colony O2 drain eliminated).";
                LastTerraformNote = note;
                log?.Add(note);
                parts?.Add("shirtsleeve breathable");
            }
        }
        public float AtmosphericLossPerYear => MainGameRealisticPlanetData.Enabled ? (float)(MainGameRealisticPlanetData.EscapePaPerYear / MainGameRealisticPlanetData.PaPerAtm) :
            PlanetAtmosphere * MainGameWorksData.LossPerYear * (MagneticShieldOnline ? MainGameWorksData.ShieldLossFactor : 1f);
        public float AtmosphericLossPerShift => MainGameRealisticPlanetData.Enabled ? AtmosphericLossPerYear / 52f :
            PlanetAtmosphere * MainGameWorksData.LossPerShift * (MagneticShieldOnline ? MainGameWorksData.ShieldLossFactor : 1f);

        public float TemperatureTarget
        {
            get
            {
                if (MainGameRealisticPlanetData.Enabled) return RealisticTemperatureTarget();
                float t = MainGameWorksData.BaseTemperature;
                t += MainGameWorksData.GreenhouseFactoryHeat * ActiveGhgFactoryCount;
                t += ModerateHeaterHeatTotal; // M85: powered Moderate Heaters (+3C..+6C each)
                t += RemoteRigHeat; // Slice 2: supported remote warming rigs at outposts
                if (Built(MainGamePlanetProject.NanorodLoft) > 0) t += MainGameWorksData.NanorodHeat;
                t += MainGameWorksData.MirrorHeat * Math.Min(Built(MainGamePlanetProject.OrbitalMirror), MainGameWorksData.MirrorMax);
                t += MainGameWorksData.AirGreenhousePerAtm * Math.Min(PlanetAtmosphere, MainGameWorksData.AirGreenhouseCapAtm);
                return t;
            }
        }

        /// <summary>
        /// Gaps pass: the ground colour for the current stage. Rust while dry; darker, damp soil once water stands;
        /// grey-green once lichen is seeded; greener with plant cover. A multiplier on the terrain's own colours.
        /// </summary>
        public Color GroundTint()
        {
            var c = Color.white;
            if (LiquidWaterPossible && PlanetWater > 0f)
                c = Color.Lerp(c, new Color(0.80f, 0.74f, 0.72f), Mathf.Clamp01(PlanetWater / 15f));
            if (SoilCleaned > 0f)
                c = Color.Lerp(c, new Color(0.84f, 0.80f, 0.76f), Mathf.Clamp01(SoilCleaned / 100f) * 0.45f);
            if (MicrobesSeeded) c = Color.Lerp(c, new Color(c.r * 0.92f, c.g * 0.95f, c.b * 0.9f), 0.6f);
            if (LichenSeeded) c = Color.Lerp(c, new Color(0.70f, 0.78f, 0.62f), 0.35f);
            if (PlantsSeeded) c = Color.Lerp(c, new Color(0.42f, 0.70f, 0.36f), Mathf.Clamp01(PlantCover / MainGameWorksData.WinPlantCover) * 0.85f);
            return c;
        }

        static string Count(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";
        static string Join(List<string> bits)
        {
            if (bits.Count == 0) return "";
            if (bits.Count == 1) return bits[0];
            return string.Join(", ", bits.GetRange(0, bits.Count - 1)) + " and " + bits[bits.Count - 1];
        }
        static string Signed(float v, string fmt) => (v >= 0f ? "+" : "−") + Math.Abs(v).ToString(fmt, System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>Plain-words list of what warms the planet right now (for the shift report).</summary>
        string HeatSourcesText()
        {
            var b = new List<string>();
            int f = ActiveGhgFactoryCount;
            if (f > 0) b.Add(Count(f, "greenhouse-gas factory", "greenhouse-gas factories"));
            if (Built(MainGamePlanetProject.NanorodLoft) > 0) b.Add("the graphene disk loft");
            int m = Math.Min(Built(MainGamePlanetProject.OrbitalMirror), MainGameWorksData.MirrorMax);
            if (m > 0) b.Add(m == 1 ? "the orbital mirror" : $"{m} orbital mirrors");
            float air = MainGameWorksData.AirGreenhousePerAtm * Math.Min(PlanetAtmosphere, MainGameWorksData.AirGreenhouseCapAtm);
            if (air >= 0.5f) b.Add($"the thicker air ({Signed(air, "0.0")}°C)");
            return Join(b);
        }

        /// <summary>
        /// Clarity pass (t690u): sentences saying what moved each meter this shift and why, built from the numbers the
        /// physics just used. Shown in the shift report. Nothing here changes a balance number.
        /// </summary>
        List<string> PlanetShiftWhy()
        {
            if (MainGameRealisticPlanetData.Enabled) return RealisticShiftWhy();
            var w = new List<string>();
            // Temperature
            string heat = HeatSourcesText();
            if (Math.Abs(whyDT) >= 0.05f)
            {
                if (whyDT > 0f)
                    w.Add($"Temperature {Signed(whyDT, "0.0")}°C to {PlanetTemperature:0.0}°C from {(heat.Length > 0 ? heat : "the thin air")} (warming target {whyTargetT:0}°C).");
                else
                    w.Add($"Temperature {Signed(whyDT, "0.0")}°C to {PlanetTemperature:0.0}°C: it is above the warming target of {whyTargetT:0}°C, which {(heat.Length > 0 ? "comes from " + heat : "has no warming project behind it")}.");
            }
            else if (heat.Length == 0 && TerraformChapterActive)
                w.Add($"Temperature is steady at {PlanetTemperature:0}°C: no warming project is running. A greenhouse-gas factory, mirror or the graphene disk loft would raise it.");
            // Air
            var air = new List<string>();
            if (whyCometAtm > 0f) air.Add($"+{whyCometAtm:0.00} atm from the comet");
            if (whyRelease > 0f)
            {
                int st = Built(MainGamePlanetProject.PolarRelease);
                int mir = Math.Min(Built(MainGamePlanetProject.OrbitalMirror), MainGameWorksData.MirrorMax);
                air.Add($"{Signed(whyRelease, "0.0000")} atm from {Count(st, "polar release station", "polar release stations")}{(mir > 0 ? " (the mirror speeds them up)" : "")}");
            }
            if (whyLoss >= 0.00005f)
                air.Add($"{Signed(-whyLoss, "0.0000")} atm leaking to space{(MagneticShieldOnline ? " (the magnetic shield cuts this 10×)" : "; a magnetic shield would cut this 10×")}");
            if (whyCapsCold) air.Add("the caps are too cold to release CO2 (they need −55°C)");
            if (air.Count > 0)
                w.Add($"Air {PlanetAtmosphere:0.000} atm: {string.Join("; ", air)}.");
            // Water
            if (!LiquidWaterPossible)
            {
                if (TerraformChapterActive && PlanetWater <= 0.0001f)
                    w.Add($"Water cannot stand yet: it needs 0°C (now {PlanetTemperature:0}°C) and {MainGameWorksData.ArmstrongAtm:0.000} atm of air (now {PlanetAtmosphere:0.000}).");
            }
            else if (whyWaterGain > 0.004f)
            {
                var src = new List<string>();
                int pc = FoundedPolarCamps(true);
                src.Add(pc > 0 ? $"melting caps ({Count(pc, "polar camp", "polar camps")} helping)" : "melting caps");
                if (whyHarvest > 0.0005f) src.Add("ice drilled at your camps");
                if (whyThaw > 0.0005f) src.Add("comet ice thawing");
                w.Add($"Water {Signed(whyWaterGain, "0.00")}% to {PlanetWater:0.0}% from {Join(src)}.");
            }
            // Plants
            if (PlantsSeeded && whyCoverGain > 0.001f)
            {
                string why = "";
                float wf = Mathf.Clamp(PlanetWater / 20f, 0.3f, 1f), tf = Mathf.Clamp(0.5f + (PlanetTemperature - 5f) / 20f, 0.3f, 1f);
                if (wf < 1f && wf <= tf) why = $", slowed by low water (full speed at 20%)";
                else if (tf < 1f) why = $", slowed by cold (full speed at 15°C)";
                w.Add($"Plants {Signed(whyCoverGain, "0.00")}% to {PlantCover:0.0}% (growing at {whyGrowth * 100f:0}% speed{why}).");
            }
            else if (PlantsSeeded && PlantCover >= MainGameWorksData.CoverCap - 0.01f)
                w.Add($"Plants are at the {MainGameWorksData.CoverCap:0}% cap.");
            // Oxygen
            if (whyO2 > 0f)
            {
                var o = new List<string>();
                if (MicrobesSeeded) o.Add("microbes");
                if (LichenSeeded) o.Add("lichen");
                if (PlantsSeeded) o.Add("plants");
                w.Add($"Oxygen {Signed(whyO2, "0.000")}% to {PlanetOxygen:0.00}% from {Join(o)}.");
            }
            return w;
        }

        /// <summary>Events from this shift that are not a meter number (flood, settlers) — the rest of the old Planet line.</summary>
        static List<string> NonMeterParts(List<string> parts)
        {
            var r = new List<string>();
            foreach (var p in parts)
            {
                if (p.Contains("atm CO2 from the caps") || p.Contains("°C (heading for") || p.Contains("atm lost to space")
                    || p.EndsWith("% water", StringComparison.Ordinal) || p.EndsWith("% clean soil", StringComparison.Ordinal) || p.EndsWith("% plants", StringComparison.Ordinal)
                    || p.EndsWith("% O2", StringComparison.Ordinal) || p.StartsWith("caps too cold", StringComparison.Ordinal)) continue;
                r.Add(p);
            }
            return r;
        }

        // ---------------- Win meters (How to win panel) ----------------

        public sealed class WinMeter
        {
            public string Name;
            public string Now;
            public string Target;
            public float Progress;
            public bool Met;
            /// <summary>The projects and other things that push it, with their state.</summary>
            public string Pushers;
        }

        string ProjectState(MainGamePlanetProject p)
        {
            var d = MainGameWorksData.Def(p);
            int built = Built(p), q = Queued(p);
            string cnt = d.Max > 1 ? $" {built}/{d.Max}" : built > 0 ? " ✓" : q > 0 ? " (building)" : "";
            return d.Name + cnt;
        }

        public List<WinMeter> WinMeters()
        {
            if (MainGameRealisticPlanetData.Enabled) return RealisticWinMeters();
            var L = new List<WinMeter>();
            float tProg = Mathf.Clamp01((PlanetTemperature - MainGameWorksData.BaseTemperature) / (MainGameWorksData.WinTemperature - MainGameWorksData.BaseTemperature));
            var P = MainGamePlanetProject.PolarRelease;
            L.Add(new WinMeter
            {
                Name = "Air pressure", Now = $"{PlanetAtmosphere:0.000} atm", Target = $"{MainGameWorksData.WinAtmosphere:0.00} atm",
                Progress = Mathf.Clamp01(PlanetAtmosphere / MainGameWorksData.WinAtmosphere), Met = PlanetAtmosphere + 0.0001f >= MainGameWorksData.WinAtmosphere,
                Pushers = $"{ProjectState(P)}, {ProjectState(MainGamePlanetProject.BakeSoilCo2)} (at mining camps), {ProjectState(MainGamePlanetProject.CometImport)} (+{MainGameWorksData.CometAtmosphere:0.00} atm each). "
                    + $"Air leaks slowly: {ProjectState(MainGamePlanetProject.MagneticShield)} or {ProjectState(MainGamePlanetProject.EquatorialCables)} cuts loss 10×."
            });
            L.Add(new WinMeter
            {
                Name = "Temperature", Now = $"{PlanetTemperature:0.0}°C", Target = $"{MainGameWorksData.WinTemperature:0}°C",
                Progress = tProg, Met = PlanetTemperature + 0.0001f >= MainGameWorksData.WinTemperature,
                Pushers = $"{ProjectState(MainGamePlanetProject.GreenhouseFactory)} (+{MainGameWorksData.GreenhouseFactoryHeat:0}°C each; {GhgActiveCampCount} active camp{(GhgActiveCampCount == 1 ? "" : "s")}), {ProjectState(MainGamePlanetProject.NanorodLoft)} (+{MainGameWorksData.NanorodHeat:0}°C), "
                    + $"{ProjectState(MainGamePlanetProject.OrbitalMirror)} (+{MainGameWorksData.MirrorHeat:0}°C each), thicker air. Target now {TemperatureTarget:0}°C."
            });
            L.Add(new WinMeter
            {
                Name = "Liquid water", Now = $"{PlanetWater:0.0}%", Target = $"{MainGameWorksData.WinWater:0}%",
                Progress = Mathf.Clamp01(PlanetWater / MainGameWorksData.WinWater), Met = PlanetWater + 0.0001f >= MainGameWorksData.WinWater,
                Pushers = (LiquidWaterPossible ? "Water can stand now. " : $"Needs 0°C and {MainGameWorksData.ArmstrongAtm:0.000} atm first. ")
                    + $"Polar camps ({FoundedPolarCamps(true)} working), {ProjectState(MainGamePlanetProject.PermafrostDistribution)}, drilled ice, {ProjectState(MainGamePlanetProject.CometImport)}. "
                    + $"Hellas floods at {MainGameWorksData.FloodWater:0}% without {ProjectState(MainGamePlanetProject.LowlandLevee)} or {ProjectState(MainGamePlanetProject.HigherGround)}."
            });
            L.Add(new WinMeter
            {
                Name = "Soil cleaned", Now = $"{SoilCleaned:0.0}%", Target = $"{MainGameWorksData.WinSoilCleaned:0}%",
                Progress = Mathf.Clamp01(SoilCleaned / MainGameWorksData.WinSoilCleaned), Met = SoilCleaned + 0.0001f >= MainGameWorksData.WinSoilCleaned,
                Pushers = $"{ProjectState(MainGamePlanetProject.SoilTreatment)} (1 per founded camp; needs liquid water) and {ProjectState(MainGamePlanetProject.SeedMicrobes)} (slow biological breakdown). Clean soil lets plants spread."
            });
            L.Add(new WinMeter
            {
                Name = "Magnetic shield", Now = MagneticShieldOnline ? "Online" : "Offline", Target = "Online",
                Progress = MagneticShieldOnline ? 1f : 0f, Met = MagneticShieldOnline,
                Pushers = $"Build {ProjectState(MainGamePlanetProject.MagneticShield)} (Orbital Engineering) OR {ProjectState(MainGamePlanetProject.EquatorialCables)} (Equatorial Belt camp + Mars Rail). Cuts air loss 10×."
            });
            L.Add(new WinMeter
            {
                Name = "Plant cover", Now = $"{PlantCover:0.0}%", Target = $"{MainGameWorksData.WinPlantCover:0}%",
                Progress = Mathf.Clamp01(PlantCover / MainGameWorksData.WinPlantCover), Met = PlantCover + 0.0001f >= MainGameWorksData.WinPlantCover,
                Pushers = $"{ProjectState(MainGamePlanetProject.SeedPlants)} (needs lichen, 5°C, 5% water, 10% clean soil; seed from more camps for faster spread). Spread scales with water, warmth and clean soil."
            });
            L.Add(new WinMeter
            {
                Name = "Oxygen", Now = $"{PlanetOxygen:0.0}%", Target = $"{MainGameWorksData.BreathableOxygen:0}% (in 1 atm air)",
                Progress = Mathf.Clamp01(PlanetOxygen / MainGameWorksData.BreathableOxygen), Met = Breathable,
                Pushers = $"{ProjectState(MainGamePlanetProject.SeedMicrobes)}, {ProjectState(MainGamePlanetProject.SeedLichen)} (faster), {ProjectState(MainGamePlanetProject.SeedPlants)} (more with more cover). Most of it comes across the 12-year skips."
            });
            L.Add(new WinMeter
            {
                Name = "People", Now = $"{PopulationTotal}", Target = $"{MainGameWorksData.WinPopulation}",
                Progress = Mathf.Clamp01(PopulationTotal / (float)MainGameWorksData.WinPopulation), Met = PopulationTotal >= MainGameWorksData.WinPopulation,
                Pushers = $"Colony ships arrive every Earth–Mars transfer window (~{MainGamePopulationData.ShipIntervalYears:0.0} yrs) if there are free beds and food (build Habitat Domes and Greenhouses); Mars-born generations grow across Time Skips."
            });
            return L;
        }

        /// <summary>Green-end pass: how far (0..1) the ground has been taken over by growth, and the grass colour it moves toward.</summary>
        public float GroundGreen()
        {
            float g = 0f;
            if (LichenSeeded) g = 0.06f;
            if (PlantsSeeded) g = Mathf.Max(g, 0.12f + 0.78f * Mathf.Pow(Mathf.Clamp01(PlantCover / MainGameWorksData.WinPlantCover), 0.8f));
            if (LiquidWaterPossible && PlanetWater > 0f) g *= Mathf.Lerp(0.85f, 1f, Mathf.Clamp01(PlanetWater / MainGameWorksData.WinWater));
            return Mathf.Clamp01(g);
        }

        public static readonly Color LushGround = new Color(0.26f, 0.58f, 0.20f, 1f);

        /// <summary>0 barren … 1 living, for the sky and ground tint.</summary>
        public float PlanetLook =>
            Mathf.Clamp01(0.33f * Mathf.Clamp01((PlanetTemperature - MainGameWorksData.BaseTemperature) / (MainGameRealisticPlanetData.Enabled ? 55f : 75f))
                + 0.33f * Mathf.Clamp01(PlanetWater / MainGameWorksData.WinWater)
                + 0.34f * Mathf.Clamp01(PlantCover / MainGameWorksData.WinPlantCover));

        int FoundedPolarCamps(bool workingOnly)
        {
            int n = 0;
            foreach (var s in planetSectors)
            {
                if (!s.Founded || s.Def.Specialty != MainGameSectorSpecialty.PolarIce) continue;
                if (workingOnly && s.Index != ActiveCampIndex && (s.Stalled || s.FloodShifts > 0 || s.Crew.Count == 0)) continue;
                n++;
            }
            return n;
        }

        int FoundedWaterCamps(bool workingOnly)
        {
            int n = 0;
            foreach (var s in planetSectors)
            {
                if (!s.Founded) continue;
                bool waterCamp = s.Def.Specialty == MainGameSectorSpecialty.PolarIce
                    || s.Def.Specialty == MainGameSectorSpecialty.LowlandBasin;
                if (!waterCamp) continue;
                if (workingOnly && s.Index != ActiveCampIndex && (s.Stalled || s.FloodShifts > 0 || s.Crew.Count == 0)) continue;
                n++;
            }
            return n;
        }

        int SectorOf(MainGameSectorSpecialty sp)
        {
            for (int i = 0; i < planetSectors.Count; i++)
                if (planetSectors[i].Def.Specialty == sp) return i;
            return -1;
        }

        void ResetWorksForNewRun()
        {
            Array.Clear(projectsBuilt, 0, projectsBuilt.Length);
            worksJobs.Clear();
            junctureYears.Clear();
            Year = MainGameWorksData.LandingYear;
            YearFraction = 0f;
            SkipsTaken = 0;
            PlantCover = 0f;
            PolarCo2Left = MainGameWorksData.PolarCo2Reservoir;
            FrozenWaterReserve = 0f;
            PlanetMaterialsMined = 0f;
            SoilCleaned = 0f;
            LivingPlanetWon = false;
            SuitStageAnnounced = 0;
            LivingPlanetCelebrated = false;
            FloodWarned = false;
            Flooded = false;
            LastSkipNote = "";
            ShiftsSinceGoal = MainGameWorksData.MinShiftsPerGoal;
            ResetPopulationForNewRun();
            ResetCivilizationForNewRun();
        }

        public void MarkLivingPlanetCelebrated() => LivingPlanetCelebrated = true;

        /// <summary>Tests and Play checks: set plant cover and oxygen directly.</summary>
        public void DebugSetPlanetLife(float plantCover, float oxygen)
        {
            PlantCover = Math.Max(0f, plantCover);
            PlanetOxygen = Math.Max(0f, oxygen);
            if (plantCover > 0.5f) HasOutdoorPlants = true;
        }

        public void DebugMarkOutdoorPlants() => HasOutdoorPlants = true;

        // ---------------- Projects ----------------

        /// <summary>PK t606u: big planet-scale structures that need local materials and parts (Earth Dependence gate).</summary>
        public static bool IsBigPlanetStructure(MainGamePlanetProject p) =>
            p == MainGamePlanetProject.OrbitalMirror
            || p == MainGamePlanetProject.CometImport
            || p == MainGamePlanetProject.MagneticShield
            || p == MainGamePlanetProject.EquatorialCables;

        bool bigStructureGateWaived;

        /// <summary>Tests that measure only the planet systems.</summary>
        public void DebugWaiveBigStructureGate() => bigStructureGateWaived = true;

        /// <summary>True while the meter is too high for big planet-scale structures.</summary>
        public bool BigStructuresLocked =>
            !bigStructureGateWaived
            && MainGameEarthDependence.DependencePercent(this) >= MainGameDependenceContractData.BigStructureMaxPercent;

        public string WhyCannotStartProject(MainGamePlanetProject p)
        {
            string why = WhyCannotStartProjectCore(p);
            if (!TerraformChapterActive || !IsBigPlanetStructure(p) || !BigStructuresLocked) return why;
            var d = MainGameWorksData.Def(p);
            if (d.Max > 0 && Built(p) + Queued(p) >= d.Max) return why;
            string gate = $"LOCKED: needs EARTH under {MainGameDependenceContractData.BigStructureMaxPercent}% (now {MainGameEarthDependence.DependencePercent(this)}%). "
                + "Big structures need local materials and parts.";
            return why.Length == 0 || why.Contains("Materials") ? gate : gate + " Also: " + why;
        }

        /// <summary>Science Lab research node required for an environmental terraforming project, or None.</summary>
        public static MainGameResearchId RequiredResearchForProject(MainGamePlanetProject p) => p switch
        {
            MainGamePlanetProject.GreenhouseFactory => MainGameResearchId.GreenhouseGasFactories,
            MainGamePlanetProject.PolarRelease => MainGameResearchId.GreenhouseGasFactories,
            MainGamePlanetProject.BakeSoilCo2 => MainGameResearchId.GreenhouseGasFactories,
            MainGamePlanetProject.NanorodLoft => MainGameResearchId.NanorodAerosols,
            MainGamePlanetProject.OrbitalMirror => MainGameResearchId.OrbitalEngineering,
            MainGamePlanetProject.CometImport => MainGameResearchId.OrbitalEngineering,
            MainGamePlanetProject.MagneticShield => MainGameResearchId.OrbitalEngineering,
            MainGamePlanetProject.EquatorialCables => MainGameResearchId.MarsRail,
            MainGamePlanetProject.SoilTreatment => MainGameResearchId.SoilTreatment,
            MainGamePlanetProject.SeedMicrobes => MainGameResearchId.MicrobeSeeding,
            MainGamePlanetProject.SeedLichen => MainGameResearchId.MicrobeSeeding,
            MainGamePlanetProject.SeedPlants => MainGameResearchId.OutdoorCrops,
            MainGamePlanetProject.AerosolExpansion => MainGameResearchId.NanorodAerosols,
            MainGamePlanetProject.AerogelCover => MainGameResearchId.MicrobeSeeding,
            MainGamePlanetProject.SeedDiatoms => MainGameResearchId.MicrobeSeeding,
            MainGamePlanetProject.OxygenDome => MainGameResearchId.MicrobeSeeding,
            MainGamePlanetProject.GhgExpansion => MainGameResearchId.GreenhouseGasFactories,
            _ => MainGameResearchId.None
        };

        public bool IsProjectResearchUnlocked(MainGamePlanetProject p)
        {
            var req = RequiredResearchForProject(p);
            return req == MainGameResearchId.None || (Research != null && Research.IsUnlocked(req));
        }

        public string ProjectResearchLockReason(MainGamePlanetProject p)
        {
            var req = RequiredResearchForProject(p);
            if (req == MainGameResearchId.None || (Research != null && Research.IsUnlocked(req))) return "";
            string name = MainGameResearch.DisplayName(req);
            // HGW-407 pass 5: name the research the player can start now (Sabatier Fuel comes before Greenhouse Gas Factories).
            if (req == MainGameResearchId.GreenhouseGasFactories && Research != null && !Research.IsUnlocked(MainGameResearchId.SabatierFuel))
                name = MainGameResearch.DisplayName(MainGameResearchId.SabatierFuel);
            if (req == MainGameResearchId.NanorodAerosols && Research != null)
                name = MainGameResearch.DisplayName(MissionResearchPath(req));
            if (ScienceLabCount == 0)
                return $"Build a Science Lab and research {name} first.";
            WireResearchGate();
            string ageLock = Research?.AgeLockReason(req);
            if (ageLock != null)
            {
                var need = MainGameTechAge.RequiredAge(req);
                if (need == MarsEra.IndustrialOutposts)
                {
                    if (MainGameRealisticPlanetData.Enabled) return $"Advance to Age II first to research {name}.";
                    if (Research != null && !Research.IsUnlocked(MainGameResearchId.PressurizedRover))
                        return "Advance to Age II first: research Pressurized Rover in the Science Lab, then open Planet Map to scout and found a 2nd camp.";
                    if (FoundedSiteCount() < 2)
                        return "Advance to Age II first: open Planet Map, scout an unclaimed sector with your Pressurized Rover, and found a 2nd camp.";
                    return $"Advance to Age II first: build Habitat Domes for {MainGameEraData.EraMinPopulation(MarsEra.IndustrialOutposts)}+ population (now {PlanetaryPopulation:N0}) and use Time Skip as colony ships arrive.";
                }
                return $"Advance to {MainGameTechAge.AgeTitle(need)} first to research {name}.";
            }
            // HGW-407 pass 6: once that research is under way, say so.
            if (Research != null && Research.Active != MainGameResearchId.None && MainGameResearch.DisplayName(Research.Active) == name)
            {
                string stall = ResearchStallLine();
                return stall.Length > 0 ? $"{name} research is stalled. {stall}" : $"{name} is being researched. Advance time on the Globe.";
            }
            return $"Research {name} in the Science Lab first.";
        }

        string WhyCannotStartProjectCore(MainGamePlanetProject p)
        {
            if (!TerraformChapterActive) return "Finish the prologue contract first.";
            if ((int)p >= MainGameWorksData.Projects.Length || p == MainGamePlanetProject.SolarSailFleet) return "Not available.";
            var d = MainGameWorksData.Def(p);
            int have = Built(p) + Queued(p);
            bool seed = p == MainGamePlanetProject.SeedMicrobes || p == MainGamePlanetProject.SeedLichen || p == MainGamePlanetProject.SeedPlants || p == MainGamePlanetProject.SeedDiatoms;
            if (d.Max > 0 && have >= d.Max)
                return seed ? (Built(p) > 0 ? "Seeded." : "Seeding now.") : (Queued(p) > 0 && Built(p) + Queued(p) >= d.Max ? "Being built." : "Built.");
            string researchLock = ProjectResearchLockReason(p);
            if (researchLock.Length > 0) return researchLock;
            if (p == MainGamePlanetProject.GreenhouseFactory)
                return "Build on the colony map from your hand.";
            if (MainGameRealisticPlanetData.Enabled)
            {
                string real = RealisticProjectBlock(p, have);
                if (real.Length > 0) return real;
                int haveMats = GetStock(MainGameResourceId.Minerals);
                return haveMats < d.Cost ? $"Needs {d.Cost} Materials (you have {haveMats})." : "";
            }
            switch (p)
            {
                case MainGamePlanetProject.OrbitalMirror:
                    if (TerraformMilestone < 1) return "Needs the first warming goal.";
                    break;
                case MainGamePlanetProject.PolarRelease:
                {
                    int polar = FoundedPolarCamps(false);
                    if (polar == 0) return "Found a camp on a polar cap first.";
                    if (PolarCo2Left <= 0.00001f) return "The polar CO2 is used up.";
                    if (have >= polar * MainGameWorksData.PolarStationsPerCamp)
                        return $"Each polar camp runs {MainGameWorksData.PolarStationsPerCamp} release stations.";
                    break;
                }
                case MainGamePlanetProject.CometImport:
                    if (TerraformMilestone < MainGameWorksData.GoalIndex("polar") + 1) return "Release the polar CO2 first (0.012 atm).";
                    if (Queued(p) > 0) return "A comet is already on its way.";
                    break;
                case MainGamePlanetProject.MagneticShield:
                    if (TerraformMilestone < MainGameWorksData.GoalIndex("polar") + 1) return "Needs the polar CO2 goal first.";
                    if (Built(MainGamePlanetProject.EquatorialCables) + Queued(MainGamePlanetProject.EquatorialCables) > 0)
                        return "Global magnetic shield already covered by equatorial cables.";
                    break;
                case MainGamePlanetProject.EquatorialCables:
                {
                    if (TerraformMilestone < MainGameWorksData.GoalIndex("polar") + 1) return "Needs the polar CO2 goal first.";
                    int eq = SectorOf(MainGameSectorSpecialty.WarmEquator);
                    if (eq < 0 || !planetSectors[eq].Founded) return "Found the Equatorial Belt camp first.";
                    if (Built(MainGamePlanetProject.MagneticShield) + Queued(MainGamePlanetProject.MagneticShield) > 0)
                        return "Global magnetic shield already covered by the L1 shield.";
                    break;
                }
                case MainGamePlanetProject.SeedMicrobes:
                    if (!LiquidWaterPossible || PlanetWater + 0.0001f < 1f) return "Needs 0°C, 0.062 atm and 1% standing water.";
                    break;
                case MainGamePlanetProject.SeedLichen:
                    if (!MicrobesSeeded) return "Seed microbes first.";
                    if (PlanetWater + 0.0001f < 3f) return "Needs 3% water.";
                    break;
                case MainGamePlanetProject.SeedPlants:
                    if (!LichenSeeded) return "Seed lichen first.";
                    if (PlanetTemperature + 0.0001f < 5f) return "Needs 5°C (plant-safe).";
                    if (PlanetWater + 0.0001f < 5f) return "Needs 5% water.";
                    if (SoilCleaned + 0.0001f < MainGameWorksData.SeedPlantsMinSoil)
                        return $"Needs at least {MainGameWorksData.SeedPlantsMinSoil:0}% clean soil (treat perchlorates first).";
                    if (have >= FoundedCampCount)
                        return "Already seeded from every founded camp (found more camps to seed wider).";
                    break;
                case MainGamePlanetProject.LowlandLevee:
                {
                    int h = SectorOf(MainGameSectorSpecialty.LowlandBasin);
                    if (h < 0 || !planetSectors[h].Founded) return "Found the Hellas Lowland camp first.";
                    if (Built(MainGamePlanetProject.HigherGround) > 0) return "Not needed: the camp moved to higher ground.";
                    if (Queued(MainGamePlanetProject.HigherGround) > 0) return "Not needed: the camp is moving to higher ground.";
                    break;
                }
                case MainGamePlanetProject.HigherGround:
                {
                    int h = SectorOf(MainGameSectorSpecialty.LowlandBasin);
                    if (h < 0 || !planetSectors[h].Founded) return "Found the Hellas Lowland camp first.";
                    if (Built(MainGamePlanetProject.LowlandLevee) + Queued(MainGamePlanetProject.LowlandLevee) > 0) return "Not needed: you chose the levee.";
                    if (Flooded) return "Too late: the sea already reached Hellas.";
                    break;
                }
                case MainGamePlanetProject.BakeSoilCo2:
                {
                    if (TerraformMilestone < 1) return "Needs the first warming goal (−50°C) first.";
                    int mining = FoundedMiningCamps(false);
                    if (mining == 0) return "Found a mining camp (Tharsis Highlands or Hellas) first.";
                    if (have >= mining * MainGameWorksData.CarbonateBakePerMiningCamp)
                        return $"Each mining camp runs {MainGameWorksData.CarbonateBakePerMiningCamp} carbonate-baking plants.";
                    break;
                }
                case MainGamePlanetProject.PermafrostDistribution:
                {
                    if (!LiquidWaterPossible) return "Needs 0°C and 0.062 atm so liquid water can flow.";
                    int waterCamps = FoundedWaterCamps(false);
                    if (waterCamps == 0) return "Found a polar cap or Hellas Lowland camp first.";
                    if (have >= waterCamps) return "Each polar or lowland camp runs 1 permafrost & water routing network.";
                    break;
                }
                case MainGamePlanetProject.SoilTreatment:
                {
                    if (!LiquidWaterPossible || PlanetWater + 0.0001f < 1f) return "Needs 0°C, 0.062 atm and 1% liquid water to wash perchlorates.";
                    if (have >= FoundedCampCount) return "Each founded camp runs 1 soil-treatment works (found more camps to clean soil faster).";
                    break;
                }
            }
            int mats = GetStock(MainGameResourceId.Minerals);
            if (mats < d.Cost) return $"Needs {d.Cost} Materials (you have {mats}).";
            return "";
        }

        public bool TryStartProject(MainGamePlanetProject p, List<string> log = null)
        {
            string why = WhyCannotStartProject(p);
            if (why.Length > 0) { LastPlanetNote = why; log?.Add(why); return false; }
            var d = MainGameWorksData.Def(p);
            TrySpendStock(MainGameResourceId.Minerals, d.Cost);
            worksJobs.Add(new MainGameWorksJob { Project = p, YearsLeft = d.DurationYears, TotalYears = d.DurationYears });
            LastPlanetNote = $"{d.Name} started: {MainGameWorksData.FormatYears(d.DurationYears)}, {d.Cost} Materials. {d.Effect}.";
            string projectHazard = RollProjectRisk(p);
            if (projectHazard.Length > 0) LastPlanetNote += " " + projectHazard;
            log?.Add(LastPlanetNote);
            if (Application.isPlaying) MainGameController.Instance?.RefreshHandUnlocks();
            return true;
        }

        public const int ProjectCardsInHand = 3;

        /// <summary>
        /// Projects worth a hand card now (gaps pass): ones that can start, or only lack Materials, ordered for the next
        /// goal's meter, then the rest in list order. The Planet Map's Projects box still lists all ten.
        /// </summary>
        public List<MainGamePlanetProject> SuggestedProjects(int max)
        {
            var result = new List<MainGamePlanetProject>();
            if (!TerraformChapterActive || max <= 0) return result;
            char meter = TerraformMilestone >= 0 && TerraformMilestone < MainGameWorksData.Goals.Length
                ? MainGameWorksData.Goals[TerraformMilestone].Meter : '*';
            var P = MainGamePlanetProject.PolarRelease;
            MainGamePlanetProject[] first = meter switch
            {
                'T' => new[] { MainGamePlanetProject.GreenhouseFactory, MainGamePlanetProject.NanorodLoft, MainGamePlanetProject.OrbitalMirror },
                'P' => TerraformMilestone <= MainGameWorksData.GoalIndex("polar")
                    ? new[] { P, MainGamePlanetProject.NanorodLoft, MainGamePlanetProject.GreenhouseFactory }
                    : new[] { MainGamePlanetProject.CometImport, MainGamePlanetProject.BakeSoilCo2, MainGamePlanetProject.MagneticShield, MainGamePlanetProject.EquatorialCables },
                'X' => new[] { MainGamePlanetProject.MagneticShield, MainGamePlanetProject.EquatorialCables },
                'W' => new[] { MainGamePlanetProject.PermafrostDistribution, MainGamePlanetProject.CometImport, MainGamePlanetProject.SeedMicrobes, MainGamePlanetProject.LowlandLevee, MainGamePlanetProject.HigherGround },
                'S' => new[] { MainGamePlanetProject.SoilTreatment, MainGamePlanetProject.SeedMicrobes },
                'O' or 'C' => new[] { MainGamePlanetProject.SoilTreatment, MainGamePlanetProject.SeedMicrobes, MainGamePlanetProject.SeedLichen, MainGamePlanetProject.SeedPlants },
                _ => new MainGamePlanetProject[0]
            };
            if (MainGameRealisticPlanetData.Enabled) first = RealisticSuggestedProjects(meter);
            void Consider(MainGamePlanetProject p)
            {
                // GHG Factory is a real placeable building card in the hand once researched, not an off-map project card.
                if (p == MainGamePlanetProject.GreenhouseFactory || p == MainGamePlanetProject.SolarSailFleet) return;
                if (p == MainGamePlanetProject.AerosolExpansion && !NeedsMoreAerosol) return;
                if (result.Count >= max || result.Contains(p)) return;
                string why = WhyCannotStartProject(p);
                if (why.Length == 0 || why.StartsWith("Needs ", StringComparison.Ordinal) && why.Contains("Materials"))
                    result.Add(p);
            }
            foreach (var p in first) Consider(p);
            for (int i = 0; i < MainGameWorksData.Projects.Length; i++) Consider((MainGamePlanetProject)i);
            return result;
        }

        /// <summary>Advances all running planetary projects by <paramref name="dtYears"/> and returns any finished project names.</summary>
        List<string> AdvancePlanetWorksYears(float dtYears, List<string> log)
        {
            List<string> finished = null;
            for (int i = worksJobs.Count - 1; i >= 0; i--)
            {
                var j = worksJobs[i];
                j.YearsLeft -= dtYears * LawProjectSpeedMultiplier();
                if (j.YearsLeft > 1e-5f) continue;
                worksJobs.RemoveAt(i);
                FinishProject(j.Project, log);
                finished ??= new List<string>();
                finished.Add(MainGameWorksData.Def(j.Project).Name);
            }
            return finished;
        }

        /// <summary>Legacy shift wrapper (7 days = 7/365 yr).</summary>
        void AdvancePlanetWorks(List<string> log) => AdvancePlanetWorksYears(7f / MainGameWorksData.DaysPerYear, log);

        void FinishProject(MainGamePlanetProject p, List<string> log)
        {
            projectsBuilt[(int)p]++;
            var d = MainGameWorksData.Def(p);
            string line = $"{d.Name} is finished.";
            if (MainGameRealisticPlanetData.Enabled) { string done = FinishRealisticProject(p, line); log?.Add(done); return; }
            if (p == MainGamePlanetProject.CometImport)
            {
                whyCometAtm += MainGameWorksData.CometAtmosphere;
                PlanetAtmosphere += MainGameWorksData.CometAtmosphere;
                FrozenWaterReserve += MainGameWorksData.CometWater;
                line = $"A comet was steered in: +{MainGameWorksData.CometAtmosphere:0.00} atm and {MainGameWorksData.CometWater:0.#}% water as ice.";
            }
            else if (p == MainGamePlanetProject.BakeSoilCo2)
            {
                PlanetAtmosphere += MainGameWorksData.CarbonateBakeAtmosphere;
                line = $"Carbonate baking released +{MainGameWorksData.CarbonateBakeAtmosphere:0.000} atm CO2 from Martian soil and rock.";
            }
            else if (p == MainGamePlanetProject.SeedPlants)
            {
                bool first = !HasOutdoorPlants;
                HasOutdoorPlants = true;
                TrySpawnOutdoorPlants();
                line = first
                    ? "The first plants are in the ground outdoors."
                    : "Outdoor plants were seeded from another camp, speeding up global spread.";
            }
            log?.Add(line);
        }

        // ---------------- Physics, each shift ----------------

        /// <summary>Realistic annual liquid water melt rate (%/year) once above 0°C and Armstrong limit.</summary>
        float MeltRatePerYear()
        {
            float ramp = Mathf.Clamp(1f + PlanetTemperature / 15f, 1f, 2f);
            return (MainGameWorksData.MeltBasePerYear
                + MainGameWorksData.MeltPerPolarCampPerYear * FoundedPolarCamps(true)
                + MainGameWorksData.MeltPerPermafrostSitePerYear * Built(MainGamePlanetProject.PermafrostDistribution)
                + WaterPumpMeltBonusHere * 2.5f) * ramp;
        }

        /// <summary>Realistic annual soil perchlorate remediation rate (%/year).</summary>
        float SoilCleanRatePerYear()
        {
            if (!LiquidWaterPossible || PlanetWater <= 0f) return 0f;
            int sites = Built(MainGamePlanetProject.SoilTreatment);
            float g = sites * MainGameWorksData.SoilCleanPerSitePerYear;
            if (MicrobesSeeded) g += MainGameWorksData.SoilCleanMicrobeBonusPerYear;
            return g;
        }

        float PlantGrowthFactor()
        {
            float w = Mathf.Clamp(PlanetWater / 20f, 0.3f, 1f);
            float t = Mathf.Clamp(0.5f + (PlanetTemperature - 5f) / 20f, 0.3f, 1f);
            float s = Mathf.Clamp(SoilCleaned / MainGameWorksData.WinSoilCleaned, 0.15f, 1f);
            int seededCamps = Math.Max(1, Built(MainGamePlanetProject.SeedPlants));
            float spread = 1f + MainGameWorksData.SeedPlantsExtraCampBonus * (seededCamps - 1);
            return w * t * s * spread;
        }

        /// <summary>Realistic annual O2 generation rate (% O2 / year) from Martian biosphere.</summary>
        float OxygenGainPerYear()
        {
            float g = 0f;
            if (MicrobesSeeded) g += MainGameWorksData.MicrobeO2PerYear;
            if (LichenSeeded) g += MainGameWorksData.LichenO2PerYear;
            if (PlantsSeeded) g += PlantCover * MainGameWorksData.PlantO2PerYearPerCover;
            return g;
        }

        // Clarity pass (t690u): what moved the planet, captured by continuous physics below.
        float whyRelease, whyLoss, whyDT, whyWaterGain, whyMeltBase, whyHarvest, whyThaw, whyCoverGain, whyGrowth, whyO2, whyCometAtm;
        float whyTempBefore, whyAirBefore, whyAirAfter, whyTargetT;
        bool whyCapsCold;
        public IReadOnlyList<string> LastPlanetWhy { get; private set; } = new List<string>();

        /// <summary>Advances the continuous calendar by <paramref name="dtYears"/>.</summary>
        void AdvanceCalendarYears(float dtYears)
        {
            if (dtYears <= 0f) return;
            YearFraction += dtYears;
            if (YearFraction >= 1f)
            {
                int add = (int)Math.Floor(YearFraction);
                Year += add;
                YearFraction -= add;
            }
        }

        /// <summary>
        /// Continuous hard-sci-fi planetary physics over <paramref name="dtYears"/>.
        /// Uses exact exponential integration for temperature approach, atmospheric loss, and frozen water thaw so
        /// real-time hourly ticks and multi-year Time Skips produce identical physical results.
        /// </summary>
        void SimulatePlanetPhysicsYears(float dtYears, List<string> log, List<string> parts, bool isTimeSkip)
        {
            if (dtYears <= 0f) return;
            if (MainGameRealisticPlanetData.Enabled) { AdvanceRealisticPlanet(dtYears, log, parts, isTimeSkip); return; }
            whyRelease = whyLoss = whyDT = whyWaterGain = whyMeltBase = whyHarvest = whyThaw = whyCoverGain = whyGrowth = whyO2 = 0f;
            whyCapsCold = false;
            whyTempBefore = PlanetTemperature; whyAirBefore = PlanetAtmosphere;

            int stations = Built(MainGamePlanetProject.PolarRelease);
            if (stations > 0 && PolarCo2Left > 0f && PlanetTemperature >= MainGameWorksData.PolarReleaseMinTemperature)
            {
                float boost = 1f + MainGameWorksData.MirrorPolarBoost * Math.Min(Built(MainGamePlanetProject.OrbitalMirror), MainGameWorksData.MirrorMax);
                float r = Math.Min(PolarCo2Left, MainGameWorksData.PolarReleasePerStationPerYear * stations * boost * dtYears);
                PolarCo2Left -= r;
                PlanetAtmosphere += r;
                whyRelease = r;
                if (parts != null && r >= 0.00005f) parts.Add($"+{r:0.0000} atm CO2 from the caps");
                if (PolarCo2Left <= 0.00001f) log?.Add("The polar caps' CO2 is used up. Only imported volatiles and carbonate baking can thicken the air further.");
            }
            else if (stations > 0 && PolarCo2Left > 0f)
            {
                parts?.Add("caps too cold to release CO2 (needs −55°C)");
                whyCapsCold = true;
            }

            float targetT = TemperatureTarget;
            float warmRate = MainGameWorksData.TempApproachPerYear * GhgWarmingSpeedFactor;
            float approach = 1f - Mathf.Exp(-warmRate * dtYears);
            float dT = (targetT - PlanetTemperature) * approach;
            PlanetTemperature += dT;
            whyDT = dT; whyTargetT = targetT;
            if (parts != null && Math.Abs(dT) >= 0.05f) parts.Add($"{(dT >= 0 ? "+" : "")}{dT:0.0}°C (heading for {targetT:0}°C)");

            float lossRate = MainGameWorksData.LossPerYear * (MagneticShieldOnline ? MainGameWorksData.ShieldLossFactor : 1f);
            float loss = 0f;
            if (PlanetAtmosphere > MainGameWorksData.StartAtmosphere)
            {
                float kept = PlanetAtmosphere * Mathf.Exp(-lossRate * dtYears);
                float next = Math.Max(MainGameWorksData.StartAtmosphere, kept);
                loss = PlanetAtmosphere - next;
                PlanetAtmosphere = next;
            }
            whyLoss = loss;
            if (parts != null && loss >= 0.00005f) parts.Add($"−{loss:0.0000} atm lost to space{(MagneticShieldOnline ? " (shielded)" : "")}");

            if (LiquidWaterPossible)
            {
                float meltBase = MeltRatePerYear() * dtYears;
                float harvest = isTimeSkip ? 0f : IceHarvestedThisWeek * MainGameWorksData.WaterPerHarvestedIce * (dtYears * 52f);
                float thawShare = 1f - Mathf.Exp(-MainGameWorksData.FrozenReserveMeltRatePerYear * dtYears);
                float thaw = FrozenWaterReserve * thawShare;
                FrozenWaterReserve -= thaw;
                float before = PlanetWater;
                PlanetWater = Math.Min(MainGameWorksData.WaterCap, PlanetWater + meltBase + harvest + thaw);
                whyWaterGain = PlanetWater - before;
                whyHarvest = harvest;
                whyMeltBase = meltBase;
                whyThaw = thaw;
                if (parts != null && PlanetWater > before + 0.005f) parts.Add($"+{PlanetWater - before:0.00}% water");
            }

            float soilGain = SoilCleanRatePerYear() * dtYears;
            if (soilGain > 0f)
            {
                float before = SoilCleaned;
                SoilCleaned = Math.Min(MainGameWorksData.SoilCleanCap, SoilCleaned + soilGain);
                if (parts != null && SoilCleaned > before + 0.05f) parts.Add($"+{SoilCleaned - before:0.0}% clean soil");
            }

            if (PlantsSeeded)
            {
                float before = PlantCover;
                whyGrowth = PlantGrowthFactor();
                PlantCover = Math.Min(MainGameWorksData.CoverCap, PlantCover + MainGameWorksData.CoverPerYear * whyGrowth * dtYears);
                whyCoverGain = PlantCover - before;
                if (parts != null && PlantCover > before + 0.005f) parts.Add($"+{PlantCover - before:0.00}% plants");
            }

            int activeFarms = OutdoorFarmActiveCountHere;
            if (activeFarms > 0 && dtYears > 0f)
            {
                float farmCover = activeFarms * MainGameData.OutdoorFarmPlantCoverPerYear * dtYears;
                if (farmCover > 0f && PlantCover < MainGameWorksData.CoverCap)
                {
                    float beforeF = PlantCover;
                    PlantCover = Math.Min(MainGameWorksData.CoverCap, PlantCover + farmCover);
                    if (parts != null && PlantCover > beforeF + 0.005f) parts.Add($"+{PlantCover - beforeF:0.00}% farm crops");
                }
            }

            float o2 = (OxygenGainPerYear() + activeFarms * MainGameData.OutdoorFarmOxygenPerYear) * dtYears;
            if (o2 > 0f)
            {
                PlanetOxygen = Math.Min(MainGameWorksData.OxygenCap, PlanetOxygen + o2);
                whyO2 = o2;
                if (parts != null && o2 >= 0.001f) parts.Add($"+{o2:0.000}% O2");
            }

            if (TerraformChapterActive && isTimeSkip)
            {
                int miningCamps = FoundedMiningCamps(true);
                if (miningCamps > 0)
                {
                    float mined = MainGameWorksData.MiningMaterialsPerCampPerYear * miningCamps * dtYears;
                    PlanetMaterialsMined += mined;
                    int matsWhole = Mathf.FloorToInt(mined);
                    if (matsWhole > 0) AddStock(MainGameResourceId.Minerals, matsWhole);
                }
            }
            whyAirAfter = PlanetAtmosphere;
            CheckAtmosphereSuitMilestones(log, parts);
            CheckFlood(log, parts);
        }

        /// <summary>Legacy shift wrapper (7 days = 7/365 yr).</summary>
        void TickPlanetPhysics(List<string> log, List<string> parts)
        {
            SimulatePlanetPhysicsYears(7f / MainGameWorksData.DaysPerYear, log, parts, isTimeSkip: false);
            if (TerraformChapterActive)
            {
                int localMats = RegolithMaterialsThisWeek;
                foreach (var s in planetSectors)
                    if (s.Founded && s.Index != ActiveCampIndex && !s.Stalled && s.FloodShifts <= 0 && s.Crew.Count > 0)
                        localMats += s.BgMaterials;
                if (localMats > 0) PlanetMaterialsMined += localMats;
            }
        }

        void CheckFlood(List<string> log, List<string> parts)
        {
            int h = SectorOf(MainGameSectorSpecialty.LowlandBasin);
            if (h < 0 || !planetSectors[h].Founded) return;
            var s = planetSectors[h];
            if (!FloodWarned && PlanetWater + 0.0001f >= MainGameWorksData.FloodWarnWater)
            {
                FloodWarned = true;
                string w = Built(MainGamePlanetProject.LowlandLevee) > 0
                    ? "Seas are rising toward Hellas. The levee should hold."
                    : Built(MainGamePlanetProject.HigherGround) > 0
                    ? "Seas are rising toward the old Hellas site. The camp is safe on higher ground."
                    : $"Seas are rising toward the Hellas camp. It will flood at {MainGameWorksData.FloodWater:0}% water. Prepare now: build the Lowland levee, or move the camp to higher ground (Planet Map).";
                log?.Add(w);
                parts?.Add("flood warning at Hellas");
            }
            // HGW-409 stage 10: flood protection already under way keeps the sea out until it is finished.
            if (MainGameRealisticPlanetData.Enabled && !Flooded && Queued(MainGamePlanetProject.LowlandLevee) + Queued(MainGamePlanetProject.HigherGround) > 0) return;
            if (!Flooded && PlanetWater + 0.0001f >= MainGameWorksData.FloodWater)
            {
                Flooded = true;
                if (Built(MainGamePlanetProject.LowlandLevee) > 0)
                {
                    log?.Add("The sea reached Hellas. The levee held.");
                    parts?.Add("Hellas levee held");
                    return;
                }
                if (Built(MainGamePlanetProject.HigherGround) > 0)
                {
                    log?.Add("The sea filled the old Hellas site. The camp on higher ground stayed dry.");
                    parts?.Add("Hellas on higher ground stayed dry");
                    return;
                }
                s.FloodShifts = MainGameWorksData.FloodShifts;
                if (h == ActiveCampIndex)
                    Rations = Rations / 2;
                else
                    s.Rations /= 2;
                log?.Add($"The Hellas camp flooded: half its food is lost and it stops work for {(MainGameWorksData.FloodShifts) * 7} days.");
                parts?.Add("Hellas flooded");
            }
        }

        // ---------------- Trade (phase 7) ----------------

        public string TradeGoodsText(int index)
        {
            if (index < 0 || index >= planetSectors.Count) return "";
            return planetSectors[index].Def.Specialty switch
            {
                MainGameSectorSpecialty.MineralHighlands => $"{MainGameWorksData.HighlandsMaterials} Materials",
                MainGameSectorSpecialty.LowlandBasin => HellasFarmland ? $"{MainGameWorksData.LowlandMaterials} Materials and {MainGameWorksData.HigherGroundFarmRations} rations (farmland)" : $"{MainGameWorksData.LowlandMaterials} Materials",
                MainGameSectorSpecialty.WarmEquator => PlanetTemperature >= MainGameWorksData.PlantSafeC ? $"{MainGameWorksData.EquatorRationsWarm} rations (crops)" : $"{MainGameWorksData.EquatorRations} rations",
                MainGameSectorSpecialty.PolarIce => $"{MainGameWorksData.PolarIce} ice",
                _ => ""
            };
        }

        /// <summary>Move to higher ground is built and it is plant-safe (5°C): the old low Hellas site farms.</summary>
        public bool HellasFarmland => Built(MainGamePlanetProject.HigherGround) > 0 && PlanetTemperature + 0.0001f >= MainGameWorksData.PlantSafeC;

        public static int DefaultRouteFor(MainGameSectorSpecialty s) =>
            s == MainGameSectorSpecialty.WarmEquator || s == MainGameSectorSpecialty.HomeCamp ? -1 : 0;

        /// <summary>Cycle where an outpost ships its goods: each other founded camp, then "keeps them".</summary>
        public bool CycleTradeRoute(int source)
        {
            if (source < 0 || source >= planetSectors.Count) return false;
            var s = planetSectors[source];
            if (!s.Founded || s.IsHome) return false;
            // Order: keep (−1), then sector 0, 1, … ; step to the next valid choice after the current one.
            int n = planetSectors.Count;
            int pos = s.RouteTarget + 1; // −1 → 0
            for (int k = 1; k <= n + 1; k++)
            {
                int cand = (pos + k) % (n + 1) - 1;
                if (cand == -1 || (cand != source && planetSectors[cand].Founded))
                {
                    s.RouteTarget = cand;
                    LastPlanetNote = TradeRouteText(source);
                    return true;
                }
            }
            return false;
        }

        public string TradeRouteText(int source)
        {
            if (source < 0 || source >= planetSectors.Count) return "";
            var s = planetSectors[source];
            if (s.IsHome) return "The home camp has no trade goods.";
            string goods = TradeGoodsText(source);
            return s.RouteTarget >= 0
                ? $"Trade: {s.Def.Name} ships {goods} continuously to {planetSectors[s.RouteTarget].Def.Name}."
                : $"Trade: {s.Def.Name} keeps its {goods}.";
        }

        void Deliver(int target, int mats, int ice, int rations)
        {
            if (mats > 0) RecordMinedMaterials(mats);
            if (target == ActiveCampIndex)
            {
                if (mats > 0) AddStock(MainGameResourceId.Minerals, mats);
                IceStock += ice;
                Rations += rations;
                return;
            }
            var t = planetSectors[target];
            t.Rations += rations;
            t.InboxMaterials += mats;
            t.InboxIce += ice;
        }

        /// <summary>One background outpost's goods this shift. Returns a short report or "".</summary>
        string TickTrade(MainGamePlanetSector s)
        {
            int mats = 0, ice = 0, rations = 0;
            switch (s.Def.Specialty)
            {
                case MainGameSectorSpecialty.MineralHighlands: mats = MainGameWorksData.HighlandsMaterials; break;
                case MainGameSectorSpecialty.LowlandBasin:
                    if (Queued(MainGamePlanetProject.HigherGround) > 0) return $"{s.Def.Name} is moving to higher ground (no trade while it moves)";
                    mats = MainGameWorksData.LowlandMaterials;
                    if (HellasFarmland) rations = MainGameWorksData.HigherGroundFarmRations;
                    break;
                case MainGameSectorSpecialty.WarmEquator: rations = PlanetTemperature >= MainGameWorksData.PlantSafeC ? MainGameWorksData.EquatorRationsWarm : MainGameWorksData.EquatorRations; break;
                case MainGameSectorSpecialty.PolarIce: ice = MainGameWorksData.PolarIce; break;
                default: return "";
            }
            int target = s.RouteTarget >= 0 && s.RouteTarget < planetSectors.Count && planetSectors[s.RouteTarget].Founded ? s.RouteTarget : s.Index;
            Deliver(target, mats, ice, rations);
            string goods = TradeGoodsText(s.Index);
            return target == s.Index ? $"{s.Def.Name} kept {goods}" : $"{s.Def.Name} shipped {goods} to {planetSectors[target].Def.Name}";
        }

        // ---------------- Goals, skips and the win ----------------

        public bool GoalMet(int index)
        {
            if (index < 0 || index >= MainGameWorksData.Goals.Length) return false;
            if (MainGameRealisticPlanetData.Enabled) return RealisticGoalMet(MainGameWorksData.Goals[index]);
            float P = PlanetAtmosphere + 0.0001f, T = PlanetTemperature + 0.0001f, W = PlanetWater + 0.0001f, C = PlantCover + 0.0001f, O = PlanetOxygen + 0.0001f;
            return MainGameWorksData.Goals[index].Key switch
            {
                "warming" => T >= -50f,
                "polar" => P >= MainGameWorksData.PolarCo2Ceiling || (Built(MainGamePlanetProject.PolarRelease) > 0 && PolarCo2Left <= 0.0001f),
                "mining" => FoundedMiningCamps(false) >= 1
                    && PlanetMaterialsMined + 0.0001f >= MainGameWorksData.MiningGoalMaterials
                    && !BigStructuresLocked,
                "armstrong" => P >= MainGameWorksData.ArmstrongAtm,
                "shield" => MagneticShieldOnline,
                "thaw" => T >= 0f && W >= 1f && P >= MainGameWorksData.ArmstrongAtm,
                "soil" => SoilCleaned + 0.0001f >= MainGameWorksData.SoilCleanGoalPercent,
                "plants" => T >= 5f && PlantsSeeded,
                "air50" => P >= 0.5f,
                "water10" => W >= 10f,
                "oxygen1" => O >= 1f,
                "plants15" => C >= 15f,
                "temp10" => T >= 10f,
                "air75" => P >= 0.75f,
                "water20" => W >= 20f,
                "oxygen5" => O >= 5f,
                "plants30" => C >= 30f,
                "temp15" => T >= 15f,
                "air100" => P >= 1f,
                "water30" => W >= 30f,
                "plants50" => C >= 50f,
                "oxygen10" => O >= 10f,
                "water40" => W >= 40f,
                "plants70" => C >= 70f,
                "pop24" => PopulationTotal >= 24,
                "pop36" => PopulationTotal >= 36,
                "pop48" => PopulationTotal >= 48,
                "living" => P >= MainGameWorksData.WinAtmosphere && T >= MainGameWorksData.WinTemperature
                    && W >= MainGameWorksData.WinWater && C >= MainGameWorksData.WinPlantCover && O >= MainGameWorksData.BreathableOxygen
                    && SoilCleaned + 0.0001f >= MainGameWorksData.WinSoilCleaned && MagneticShieldOnline
                    && PopulationTotal >= MainGameWorksData.WinPopulation,
                _ => false
            };
        }

        /// <summary>What to do next for a goal, with the current value.</summary>
        public string GoalProgress(int index)
        {
            if (index < 0 || index >= MainGameWorksData.Goals.Length) return "";
            if (MainGameRealisticPlanetData.Enabled) return RealisticGoalProgress(MainGameWorksData.Goals[index]);
            string key = MainGameWorksData.Goals[index].Key;
            string P = $"{PlanetAtmosphere:0.000} atm", T = $"{PlanetTemperature:0.0}°C", W = $"{PlanetWater:0.0}%", C = $"{PlantCover:0.0}%", O = $"{PlanetOxygen:0.00}%";
            string WarmingHint()
            {
                if (!IsProjectResearchUnlocked(MainGamePlanetProject.GreenhouseFactory))
                    return $"Warm the planet to −50°C (now {T}). {ProjectResearchLockReason(MainGamePlanetProject.GreenhouseFactory)}";
                return $"Warm the planet to −50°C (now {T}). Build a Greenhouse-Gas Factory on the colony map (or research Graphene Aerosols for the Graphene disk loft).";
            }
            string PolarHint()
            {
                if (!IsProjectResearchUnlocked(MainGamePlanetProject.PolarRelease))
                    return $"Release polar CO2 to 0.012 atm (now {P}). {ProjectResearchLockReason(MainGamePlanetProject.PolarRelease)}";
                return $"Release polar CO2 to 0.012 atm (now {P}). Found a polar camp, then build Polar CO2 release.";
            }
            string MiningHint()
            {
                int camps = FoundedMiningCamps(false);
                int earth = MainGameEarthDependence.DependencePercent(this);
                string campPart = camps == 0 ? "Found Tharsis Highlands (or Hellas Lowland) mining camp" : $"{camps} mining camp{(camps == 1 ? "" : "s")} founded";
                string matsPart = $"{PlanetMaterialsMined:0}/{MainGameWorksData.MiningGoalMaterials:0} Materials supplied";
                string earthPart = $"EARTH {earth}% (needs <{MainGameDependenceContractData.BigStructureMaxPercent}%)";
                return $"Local mining & supply: {campPart}; {matsPart}; {earthPart}.";
            }
            string ArmstrongHint()
            {
                if (!IsProjectResearchUnlocked(MainGamePlanetProject.CometImport))
                    return $"Thicken the air past 0.062 atm (now {P}). {ProjectResearchLockReason(MainGamePlanetProject.CometImport)}";
                return $"Thicken the air past 0.062 atm (now {P}). Import comets / ammonia.";
            }
            string ShieldHint()
            {
                if (MagneticShieldOnline) return "Global magnetic shield is online.";
                return "Protect Mars's atmosphere: build the Magnetic shield (L1) [Orbital Engineering] OR Equatorial superconducting cables [Equatorial Belt camp + Mars Rail].";
            }
            string SoilHint()
            {
                if (!IsProjectResearchUnlocked(MainGamePlanetProject.SoilTreatment))
                    return $"Clean toxic perchlorates out of Martian soil to {MainGameWorksData.SoilCleanGoalPercent:0}% (now {SoilCleaned:0.0}%). {ProjectResearchLockReason(MainGamePlanetProject.SoilTreatment)}";
                return $"Clean toxic perchlorates out of Martian soil to {MainGameWorksData.SoilCleanGoalPercent:0}% (now {SoilCleaned:0.0}%). Build Soil perchlorate treatment at each camp (more camps clean faster).";
            }
            string PlantsHint()
            {
                if (!MicrobesSeeded && !IsProjectResearchUnlocked(MainGamePlanetProject.SeedMicrobes))
                    return $"Reach 5°C and seed plants (now {T}). {ProjectResearchLockReason(MainGamePlanetProject.SeedMicrobes)}";
                if (!IsProjectResearchUnlocked(MainGamePlanetProject.SeedPlants))
                    return $"Reach 5°C and seed plants (now {T}). {ProjectResearchLockReason(MainGamePlanetProject.SeedPlants)}";
                return $"Reach 5°C and seed plants (now {T}). Seed microbes, then lichen, then plants.";
            }
            return key switch
            {
                "warming" => WarmingHint(),
                "polar" => PolarHint(),
                "mining" => MiningHint(),
                "armstrong" => ArmstrongHint(),
                "shield" => ShieldHint(),
                "thaw" => $"Reach 0°C with 1% standing water (now {T}, {W}).",
                "soil" => SoilHint(),
                "plants" => PlantsHint(),
                "living" => $"A living planet: {MainGameWorksData.WinAtmosphere:0.00} atm (now {P}), {MainGameWorksData.WinTemperature:0}°C (now {T}), {MainGameWorksData.WinWater:0}% water (now {W}), {MainGameWorksData.WinSoilCleaned:0}% clean soil (now {SoilCleaned:0.0}%), magnetic shield ({(MagneticShieldOnline ? "online" : "needed")}), {MainGameWorksData.WinPlantCover:0}% plants (now {C}), breathable O2 {MainGameWorksData.BreathableOxygen:0}% (now {O}), {MainGameWorksData.WinPopulation} people (now {PopulationTotal}).",
                _ when key.StartsWith("pop") => $"{MainGameWorksData.Goals[index].Title} (now {PopulationTotal}). Build Habitat Domes and Greenhouses: colony ships arrive every ~{MainGamePopulationData.ShipIntervalYears:0.0} yrs, and new generations grow across Time Skips.",
                _ => key.StartsWith("air") ? $"{MainGameWorksData.Goals[index].Title} (now {P})."
                    : key.StartsWith("water") ? $"{MainGameWorksData.Goals[index].Title} (now {W})."
                    : key.StartsWith("oxygen") ? $"{MainGameWorksData.Goals[index].Title} (now {O})."
                    : key.StartsWith("plants") ? $"{MainGameWorksData.Goals[index].Title} (now {C})."
                    : $"{MainGameWorksData.Goals[index].Title} (now {T})."
            };
        }

        /// <summary>True when the player can run a real multi-year Time Skip right now.</summary>
        public bool CanTimeSkip(out string reason)
        {
            if (!TerraformChapterActive) { reason = "Finish the prologue contract before using multi-year Time Skips."; return false; }
            if (ContractCancelled) { reason = "Contract cancelled."; return false; }
            if (Oxygen <= 0) { reason = "Stabilize colony oxygen before skipping years."; return false; }
            if (IsShipGridBlackout()) { reason = "Restore colony power before skipping years."; return false; }
            if (Satisfaction <= 15) { reason = "Stabilize colonist Satisfaction (>15) before skipping years."; return false; }
            if (Faith <= 15) { reason = "Stabilize corporate Faith (>15) before skipping years."; return false; }
            reason = "";
            return true;
        }

        /// <summary>
        /// Real multi-year Time Skip (replaces the old fake post-goal completion skip).
        /// Simulates realistic continuous planetary physics, megaproject construction, population generations,
        /// colony ships, and mining output in 0.25-year sub-steps, stopping early on any milestone, crisis,
        /// Hellas flood warning/event, or (when <paramref name="stopOnProject"/> is true) project completion.
        /// </summary>
        double industryMatsFrac, industryIronFrac, industryCo2Frac, industrySabatierFrac;

        /// <summary>HGW-401: Settles Deep-Core Mining Laser, powered Regolith Processors, CO2 Collectors, and Sabatier Plants
        /// across Geoscape / Time Skip steps at exact uncompressed continuous-time calendar-week rates, carrying fractional
        /// remainders across frames so per-frame Geoscape ticks never lose production.</summary>
        void SettleTimeSkipIndustry(float calWeeks)
        {
            if (calWeeks <= 0f || PopulationTotal <= 0 || Board == null || !ColonistsWorking) return;
            double matsF = 0, ironF = 0, co2F = 0, sabFactorSum = 0;
            int ironBonus = Research != null && Research.IsUnlocked(MainGameResearchId.IronFromRegolith) ? MainGameTechData.IronFromRegolithBonusPerWeek : 0;
            int co2Each = Co2PerCollector(MainGameCampFlavor.Current);
            foreach (var t in Board.Tiles)
            {
                if (t.Broken || !IsPowered(t.Index)) continue;
                float factor = BypassOutputFactor(t) * calWeeks;
                if (t.Building == MainGameBuildingId.RegolithProcessor)
                {
                    matsF += MainGameData.RegolithProcessorMaterialsPerWeek * factor;
                    ironF += (MainGameData.RegolithProcessorIronPerWeek + ironBonus) * factor;
                }
                else if (t.Building == MainGameBuildingId.Co2Collector)
                {
                    co2F += co2Each * factor;
                }
                else if (t.Building == MainGameBuildingId.SabatierPlant)
                {
                    sabFactorSum += factor;
                }
            }
            if (ProcessingMode == MainGameProcessingMode.IronFocus) { ironF *= 1.5; matsF *= 0.75; }
            else if (ProcessingMode == MainGameProcessingMode.WaterFromSulfate) matsF *= 0.75;
            if (HasFinishedMaterialsMine())
                matsF += MineHarvestFor() * (double)calWeeks;

            industryMatsFrac += matsF;
            industryIronFrac += ironF;
            industryCo2Frac += co2F;
            int addMats = (int)Math.Floor(industryMatsFrac + 1e-9);
            int addIron = (int)Math.Floor(industryIronFrac + 1e-9);
            int addCo2 = (int)Math.Floor(industryCo2Frac + 1e-9);
            if (addMats > 0) { industryMatsFrac = Math.Max(0.0, industryMatsFrac - addMats); AddStock(MainGameResourceId.Minerals, addMats); }
            if (addIron > 0) { industryIronFrac = Math.Max(0.0, industryIronFrac - addIron); AddStock(MainGameResourceId.Iron, addIron); }
            if (addCo2 > 0) { industryCo2Frac = Math.Max(0.0, industryCo2Frac - addCo2); AddStock(MainGameResourceId.Co2, addCo2); }

            // Sabatier fuel conversion: only uses surplus Ice above Air safety reserve (accumulates fractional batches).
            if (sabFactorSum > 0.0)
            {
                industrySabatierFrac += sabFactorSum;
                int maxBatches = (int)Math.Floor(industrySabatierFrac + 1e-9);
                if (maxBatches > 0)
                {
                    industrySabatierFrac = Math.Max(0.0, industrySabatierFrac - maxBatches);
                    int availCo2 = MainGameData.SabatierCo2PerWeek > 0 ? GetStock(MainGameResourceId.Co2) / MainGameData.SabatierCo2PerWeek : maxBatches;
                    int availIce = MainGameData.SabatierIcePerWeek > 0 ? Math.Max(0, IceStock - IceReservedForAir()) / MainGameData.SabatierIcePerWeek : maxBatches;
                    int batches = Math.Min(maxBatches, Math.Min(availCo2, availIce));
                    if (batches > 0)
                    {
                        TrySpendStock(MainGameResourceId.Co2, batches * MainGameData.SabatierCo2PerWeek);
                        IceStock -= batches * MainGameData.SabatierIcePerWeek;
                        AddStock(MainGameResourceId.Methane, batches * MainGameData.SabatierMethanePerWeek);
                        AddStock(MainGameResourceId.Oxidizer, batches * MainGameData.SabatierOxidizerPerWeek);
                    }
                }
            }
        }

        /// <summary>During multi-year Time Skips, transfers surplus Materials/Food from Home to founded outposts when transport is built.</summary>
        void SettleTimeSkipAutoConvoys(float equivWeeks)
        {
            if (equivWeeks <= 0f || planetSectors == null || planetSectors.Count < 2 || (!HasFlatbed && !HasRover && !HasHopper)) return;
            var home = planetSectors[0];
            if (home == null || !home.Founded) return;
            int activeIdx = ActiveCampIndex;
            var homeSnap = activeIdx == 0 ? null : StoredCampSnapshot(home);
            int homeMineralsIdx = -1;
            if (homeSnap?.colony?.stocks != null)
            {
                for (int k = 0; k < homeSnap.colony.stocks.Count; k++)
                    if (homeSnap.colony.stocks[k] != null && homeSnap.colony.stocks[k].key == (int)MainGameResourceId.Minerals) { homeMineralsIdx = k; break; }
            }
            bool homeSnapDirty = false;
            int bgMats = activeIdx == 0 ? 0 : Math.Max(0, (int)Math.Floor(home.BgMaterials * equivWeeks));
            int storedMats = activeIdx == 0
                ? Math.Max(0, GetStock(MainGameResourceId.Minerals) - 50)
                : (homeMineralsIdx >= 0 ? Math.Max(0, homeSnap.colony.stocks[homeMineralsIdx].value - 50) : 0);
            int homeSurplusMats = bgMats + storedMats;
            int bgFood = activeIdx == 0 ? 0 : Math.Max(0, (int)Math.Floor(home.BgRations * equivWeeks));
            int storedFood = activeIdx == 0 ? Math.Max(0, AvailableRations - 30) : Math.Max(0, home.Rations - 30);
            int homeSurplusFood = bgFood + storedFood;
            for (int i = 1; i < planetSectors.Count; i++)
            {
                var s = planetSectors[i];
                if (s == null || !s.Founded) continue;
                int curMats = i == activeIdx ? GetStock(MainGameResourceId.Minerals) : s.InboxMaterials;
                if (curMats < 60 && homeSurplusMats > 0)
                {
                    int send = Math.Min(60 - curMats, homeSurplusMats);
                    homeSurplusMats -= send;
                    if (activeIdx == 0) TrySpendStock(MainGameResourceId.Minerals, send);
                    else
                    {
                        int fromBg = Math.Min(send, bgMats);
                        bgMats -= fromBg;
                        int fromStored = send - fromBg;
                        if (fromStored > 0 && homeMineralsIdx >= 0)
                        {
                            homeSnap.colony.stocks[homeMineralsIdx].value = Math.Max(0, homeSnap.colony.stocks[homeMineralsIdx].value - fromStored);
                            homeSnapDirty = true;
                        }
                    }
                    if (i == activeIdx) { AddStock(MainGameResourceId.Minerals, send); if (longStepSampling) longSampledMaterialSpend -= send; } else s.InboxMaterials += send;
                }
                int curFood = i == activeIdx ? AvailableRations : s.Rations;
                if (curFood < 24 && homeSurplusFood > 0)
                {
                    int sendF = Math.Min(24 - curFood, homeSurplusFood);
                    homeSurplusFood -= sendF;
                    if (activeIdx == 0) { if (longStepSampling) longSampledFoodSent += Math.Min(Rations, sendF); Rations = Math.Max(0, Rations - sendF); }
                    else
                    {
                        int fromBgF = Math.Min(sendF, bgFood);
                        bgFood -= fromBgF;
                        int fromStoredF = sendF - fromBgF;
                        if (fromStoredF > 0) home.Rations = Math.Max(0, home.Rations - fromStoredF);
                    }
                    if (i == activeIdx) { Rations += sendF; if (longStepSampling) longSampledFoodSent -= sendF; } else s.Rations += sendF;
                }
            }
            if (homeSnapDirty && homeSnap != null) StoreCampSnapshot(home, homeSnap);
        }

        float skipWeekFrac;

        /// <summary>HGW-364: Advances approved repairs and active construction sites proportionally across a multi-year Time Skip.</summary>
        void SettleTimeSkipRepairsAndSites(float equivWeeks, List<string> log, List<string> completedBuildings = null, bool repairs = true)
        {
            if (equivWeeks <= 0f || PopulationTotal <= 0 || Board == null) return;

            int repairHours = Math.Max(1, (int)Math.Round(equivWeeks * MainGameData.QuickRepairCrewHours));
            int repairedCount = 0;
            foreach (var t in Board.Tiles)
            {
                if (!repairs || !t.Broken || !t.RepairApproved) continue;
                if (t.RepairLeft <= 0) t.RepairLeft = 1;
                t.RepairLeft = Math.Max(0, t.RepairLeft - repairHours);
                if (t.RepairLeft > 0) continue;
                t.Broken = false;
                t.RepairApproved = false;
                t.Bypassed = false;
                t.BreakdownDecided = false;
                t.BrokenBy = 0;
                // Refurbish aging structures when repaired over a multi-year skip so they don't immediately re-break.
                if (t.AgeYears >= EffectiveLifespanYears(t) * 0.8f)
                {
                    t.AgeYears = 0f;
                    t.EndOfLifeWarned = false;
                    t.BuiltEra = (int)CurrentEra;
                }
                repairedCount++;
            }
            if (repairedCount > 0)
                log?.Add($"Crews completed {repairedCount} approved repair{(repairedCount == 1 ? "" : "s")} during the Time Skip.");

            float buildHours = equivWeeks * WorkHoursPerBuildWeek;
            bool anyCompleted = false;
            if (Board.Sites.Count > 0 && buildHours > 0f)
            {
                var snapshotSites = new List<MainGameSite>(Board.Sites);
                foreach (var s in snapshotSites)
                {
                    if (!Board.Sites.Contains(s)) continue;
                    s.WorkHours += buildHours;
                    float need = s.CrewHoursTotal > 0f ? s.CrewHoursTotal : Math.Max(8f, MainGameData.MineralCost(s.Id) * 2f + 8f);
                    if (s.WorkHours >= need)
                    {
                        string doneName = MainGameData.Get(s.Id).DisplayName;
                        CompleteSite(s, log);
                        completedBuildings?.Add(doneName);
                        anyCompleted = true;
                    }
                }
            }
            // Advance Remote Warming Rig construction proportionally over the Time Skip.
            float skipHours = equivWeeks * 7f * 24f;
            if (planetSectors != null && skipHours > 0f && !MainGameRealisticPlanetData.Enabled)
            {
                for (int i = 1; i < planetSectors.Count; i++)
                {
                    var sec = planetSectors[i];
                    if (sec.RemoteRig != 1) continue;
                    sec.RemoteRigHoursLeft = Math.Max(0f, sec.RemoteRigHoursLeft - skipHours);
                    if (sec.RemoteRigHoursLeft <= 0f)
                    {
                        sec.RemoteRig = 2;
                        log?.Add("Remote Warming Rig online at " + sec.Def.Name + ".");
                    }
                }
            }
            if (anyCompleted)
            {
                SyncLabResearch();
                AssignJobs(null);
            }
        }

        /// <summary>HGW-364 / HGW-401: Keeps HUD Week/Day, Earth supply drops, and Earth Dependence contract synced with Geoscape & Time Skips.</summary>
        void AdvanceTimeSkipCalendarWeeks(float dtYears, List<string> log = null)
        {
            if (dtYears <= 0f) return;
            skipWeekFrac += dtYears * (MainGameWorksData.DaysPerYear / (float)DaysPerOldWeek);
            int addWeeks = (int)Math.Floor(skipWeekFrac);
            if (addWeeks <= 0) return;
            skipWeekFrac -= addWeeks;
            // HGW-409: add the weeks in one step; only the dependence checks need to run one by one.
            int endWeek = Week + addWeeks;
            if (DependenceTermPending && endWeek >= DependenceDeadlineWeek)
            {
                Week = Math.Max(Week, DependenceDeadlineWeek - 1);
                while (Week < endWeek && DependenceTermPending)
                {
                    Week++;
                    RunDependenceContract(log);
                    if (ContractCancelled) break;
                }
            }
            if (!ContractCancelled) Week = endWeek;
            if (!EarthDropsPhasedOut && NextSupplyDropWeek > 0 && Week >= NextSupplyDropWeek)
            {
                int drops = 1 + (Week - NextSupplyDropWeek) / Math.Max(1, MainGameSupplyDropData.IntervalWeeks);
                SupplyDropsLanded += drops;
                LastSupplyDropWeek = Week;
                NextSupplyDropWeek = Week + MainGameSupplyDropData.IntervalWeeks;
                for (int i = 0; i < earthCargo.Length; i++)
                {
                    var need = MainGameEarthDependence.AllNeeds[i];
                    if (MainGameEarthDependence.StillNeedsEarth(this, need))
                    {
                        int cap = MainGameSupplyDropData.PerDrop(need) * MainGameSupplyDropData.StartingStockDrops;
                        if (earthCargo[i] < cap) earthCargo[i] = cap;
                    }
                }
            }
        }

        public bool TryAdvanceTimeSkip(float requestedYears, out string summary, bool stopOnProject = false)
        {
            if (MainGameLongStepData.Enabled && RealtimeClock && requestedYears >= 10f)
                return TryAdvanceLongSkip(requestedYears, stopOnProject, out summary);
            if (!CanTimeSkip(out string why))
            {
                summary = why;
                LastSkipNote = why;
                return false;
            }
            if (requestedYears <= 0f) requestedYears = 1f;

            float t0 = PlanetTemperature, p0 = PlanetAtmosphere, w0 = PlanetWater, c0 = PlantCover, o0 = PlanetOxygen, s0 = SoilCleaned;
            int pop0 = PopulationTotal;
            int milestone0 = TerraformMilestone;
            bool floodWarn0 = FloodWarned, flooded0 = Flooded;
            int eraAlert0 = EraDeadlineAlertSerial;

            var log = new List<string>();
            var bits = new List<string>();
            var finishedProjects = new List<string>();
            string stopReason = "";
            float simulated = 0f;
            const float MaxStepYears = 0.25f;

            var waitingTrouble = MostUrgentDueCampTrouble();
            if (waitingTrouble != null)
            {
                summary = $"Time Skip held: [{SiteDisplayName(waitingTrouble.siteIndex)}] {SiteAgeProblemTitle(waitingTrouble.problemId)} needs your decision.";
                LastSkipNote = summary;
                return false;
            }

            // HGW-342: a crisis / situation already waiting at any founded camp stops the skip before it starts.
            EvaluateAllSiteEventTriggers();
            if (AnyCampCrisisPending(out string pending0))
            {
                summary = $"Time Skip held: {pending0} needs your decision.";
                LastSkipNote = summary;
                return false;
            }

            while (simulated + 1e-4f < requestedYears)
            {
                float step = Math.Min(MaxStepYears, requestedYears - simulated);
                if (TerraformChapterActive)
                {
                    // Stop the whole skip when the next camp trouble card is due, keeping every system on the same clock.
                    EnsureSiteAgeProblems();
                    float untilCard = DaysUntilNextCampTroubleCard();
                    if (untilCard < float.MaxValue)
                        step = Math.Min(step, Mathf.Max(0.05f, untilCard + 0.05f) / MainGameWorksData.DaysPerYear);
                }
                AdvanceCalendarYears(step);
                AdvanceTimeSkipCalendarWeeks(step, log);
                simulated += step;

                var doneNow = AdvancePlanetWorksYears(step, log);
                float calWeeks = step * (MainGameWorksData.HoursPerYear / (float)HoursPerOldWeek);
                float workWeeks = calWeeks * (WorkHoursPerBuildWeek / (float)HoursPerOldWeek);
                SettleTimeSkipRepairsAndSites(workWeeks, log);
                SettleTimeSkipIndustry(calWeeks);
                SettleTimeSkipAutoConvoys(workWeeks);
                if (doneNow != null) finishedProjects.AddRange(doneNow);

                // Advance Science Lab research proportionally with skipped years (no scope compression; 1/3 of hours are work hours).
                if (Research != null && Research.Active != MainGameResearchId.None)
                {
                    WireResearchGate();
                    SyncLabResearch();
                    float rRate = StaffedResearchRate();
                    if (rRate > 0f)
                    {
                        float labHours = step * MainGameWorksData.HoursPerYear * (WorkHoursPerBuildWeek / (float)HoursPerOldWeek) * rRate;
                        int beforeRem = Research.WeeksRemaining;
                        var activeId = Research.Active;
                        Research.AddLabHours(labHours, log);
                        ApplyResearchUnlocks(log);
                        if (Research.Active == MainGameResearchId.None && beforeRem > 0)
                        {
                            string rName = MainGameResearch.DisplayName(activeId);
                            finishedProjects.Add($"Research: {rName}");
                            stopReason = $"Research completed: {rName}";
                            break;
                        }
                    }
                }

                SimulatePlanetPhysicsYears(step, log, null, isTimeSkip: true);
                AdvancePopulationYears(step, bits, log);
                AdvanceCivilizationYears(step, bits, log, isTimeSkip: true);
                AdvanceRegolithBurialYears(step, log); // HGW-357: burial crews and cosmic-ray exposure advance with skipped years
                AdvanceCampPathYears(step, log); // HGW-358: camp path crews keep grading through skipped years
                CheckWarmingDeadline(log);
                CheckTerraformMilestones(log);

                // HGW-399: camp trouble pops up and its contract deadline counts down through skipped years too.
                ClearSiteTroubleEvent();
                AdvanceSiteTroubleDays(step * MainGameWorksData.DaysPerYear);
                var troubleNow = LastSiteTroubleEvent;
                if (ContractCancelled)
                {
                    stopReason = ContractMessage;
                    break;
                }
                var dueTrouble = ContractCancelled ? null : MostUrgentDueCampTrouble();
                if (dueTrouble != null)
                {
                    stopReason = $"Camp trouble at {SiteDisplayName(dueTrouble.siteIndex)}: {SiteAgeProblemTitle(dueTrouble.problemId)} - {SiteTroubleDaysLeft(dueTrouble)} days left, then {SiteTroubleMissCostText(dueTrouble.age)}";
                    ClearSiteTroubleEvent();
                    break;
                }
                if (troubleNow.Kind == 1 || troubleNow.Kind == 2)
                {
                    string tCamp = troubleNow.Site >= 0 && troubleNow.Site < PlanetSectors.Count ? PlanetSectors[troubleNow.Site].Def.Name : "a camp";
                    stopReason = troubleNow.Kind == 2
                        ? $"{tCamp} trouble deadline critical - {Mathf.CeilToInt(troubleNow.DaysLeft)} days left, then {SiteTroubleMissCostText(troubleNow.Age)}"
                        : $"Camp trouble at {tCamp}: {SiteAgeProblemTitle(troubleNow.ProblemId)} - {Mathf.CeilToInt(troubleNow.DaysLeft)} days left, then {SiteTroubleMissCostText(troubleNow.Age)}";
                    ClearSiteTroubleEvent();
                    break;
                }

                // HGW-342: outpost crises (raids, unrest, life-support emergencies), round events, petitions and rival
                // contests advance with the skipped years; stop early so the player can intercede.
                AdvanceOutpostCrisisHours(step * MainGameWorksData.HoursPerYear * 0.035f); // ~1 review per 2.5-3 yrs during multi-year skips so +5 Yr does not break every 0.25 yr
                EvaluateAllSiteEventTriggers();
                if (AnyCampCrisisPending(out string campCrisis))
                {
                    stopReason = $"{campCrisis} — needs your decision";
                    break;
                }

                if (ContractCancelled)
                {
                    stopReason = ContractMessage;
                    break;
                }
                if (LivingPlanetWon)
                {
                    stopReason = "Mars is a living planet!";
                    break;
                }
                if (TerraformMilestone > milestone0)
                {
                    int reached = TerraformMilestone - 1;
                    string gTitle = reached >= 0 && reached < MainGameWorksData.Goals.Length
                        ? MainGameWorksData.Goals[reached].Title : "Milestone reached";
                    stopReason = $"Milestone reached: {gTitle}";
                    break;
                }
                if (!flooded0 && Flooded)
                {
                    stopReason = "Hellas flooded!";
                    break;
                }
                if (!floodWarn0 && FloodWarned)
                {
                    stopReason = "Flood warning at Hellas — prepare levee or move to higher ground";
                    break;
                }
                if (stopOnProject && doneNow != null && doneNow.Count > 0)
                {
                    stopReason = $"Finished: {string.Join(", ", doneNow)}";
                    break;
                }
                if (IsShipGridBlackout() || Satisfaction <= 15 || Faith <= 15)
                {
                    stopReason = "Colony crisis requires attention";
                    break;
                }
                if (EraDeadlineAlertSerial != eraAlert0)
                {
                    stopReason = EraOverdue ? $"Era deadline missed - {NextEraDeadlineLine()}" : $"Era deadline approaching - {NextEraDeadlineLine()}";
                    break;
                }
            }

            SkipsTaken++;
            SyncClimateToSupplies();
            UpdatePlanetLook();
            if (Application.isPlaying) MainGameController.Instance?.RefreshHandUnlocks();

            var meterBits = new List<string>();
            if (Math.Abs(PlanetTemperature - t0) >= 0.05f) meterBits.Add($"temp {t0:0.0}→{PlanetTemperature:0.0}°C");
            if (Math.Abs(PlanetAtmosphere - p0) >= 0.0005f) meterBits.Add($"air {p0:0.000}→{PlanetAtmosphere:0.000} atm");
            if (Math.Abs(PlanetWater - w0) >= 0.05f) meterBits.Add($"water {w0:0.0}→{PlanetWater:0.0}%");
            if (Math.Abs(SoilCleaned - s0) >= 0.05f) meterBits.Add($"soil {s0:0.0}→{SoilCleaned:0.0}%");
            if (Math.Abs(PlantCover - c0) >= 0.05f) meterBits.Add($"plants {c0:0.0}→{PlantCover:0.0}%");
            if (Math.Abs(PlanetOxygen - o0) >= 0.005f) meterBits.Add($"O2 {o0:0.00}→{PlanetOxygen:0.00}{(MainGameRealisticPlanetData.Enabled ? " kPa" : "%")}");
            if (PopulationTotal != pop0) meterBits.Add($"pop {pop0}→{PopulationTotal}");
            if (finishedProjects.Count > 0) meterBits.Add($"finished {string.Join(", ", finishedProjects)}");
            if (bits.Count > 0) meterBits.Add(string.Join("; ", bits));

            string span = MainGameWorksData.FormatYears(simulated);
            string body = meterBits.Count > 0 ? string.Join(", ", meterBits) : "steady conditions";
            string stopTag = string.IsNullOrEmpty(stopReason) ? "" : $" [Stopped: {stopReason}]";
            summary = $"Year {Year} (+{span}): {body}.{stopTag}";
            LastSkipNote = summary;
            if (simulated >= 5f) QueueTimeSkipCutscene(simulated, t0, p0, pop0, stopReason);
            return true;
        }

        /// <summary>Skips forward (up to 50 years) until the next milestone, project completion, or colony/planet event.</summary>
        public bool TrySkipToNextEvent(out string summary) => MainGameLongStepData.Enabled && RealtimeClock
            ? TryAdvanceLongSkip(NextEventHorizonYears(), true, out summary)
            : TryAdvanceTimeSkip(50f, out summary, stopOnProject: true);

        /// <summary>Legacy internal helper retained only for old code paths; no longer called automatically on goal completion.</summary>
        void ApplyTimeSkip(List<string> log)
        {
            if (TryAdvanceTimeSkip(MainGameWorksData.SkipYears, out string s))
                log?.Add(s);
        }

        /// <summary>
        /// Pacing (gaps pass, section J): the highest value a 12-year skip may carry a meter to. It stops
        /// <see cref="MainGameWorksData.SkipMarginShare"/> of a step short of the meter's next unfinished goal, so the
        /// last part of every goal is played in shifts. A meter already past it is left alone.
        /// </summary>
        public float SkipCap(char meter, float before, float after)
        {
            if (after <= before) return after;
            var goals = MainGameWorksData.Goals;
            float next = float.MaxValue;
            for (int i = Math.Max(0, TerraformMilestone); i < goals.Length; i++)
            {
                float t;
                if (goals[i].Meter == meter) t = goals[i].Target;
                else if (goals[i].Key == "thaw" && meter == 'W') t = 1f;
                else if (goals[i].Key == "living" && meter == 'O') t = MainGameWorksData.BreathableOxygen;
                else continue;
                if (t > before + 0.00001f && t < next) next = t;
            }
            if (next == float.MaxValue) return after;
            float prev = MeterStart(meter);
            foreach (var g in goals)
                if (g.Meter == meter && g.Target < next - 0.00001f && g.Target > prev) prev = g.Target;
            if (meter == 'W' && next > 1f && prev < 1f) prev = 1f;
            float cap = next - MainGameWorksData.SkipMarginShare * (next - prev);
            return Math.Min(after, Math.Max(before, cap));
        }

        static float MeterStart(char meter) => meter switch
        {
            'P' => MainGameWorksData.StartAtmosphere,
            'T' => MainGameWorksData.BaseTemperature,
            'O' => MainGamePlanetData.OxygenStartPercent,
            'N' => MainGameWorksData.PopulationFloor,
            _ => 0f
        };

        public string JunctureHeading(string id)
        {
            string title = JunctureTitle(id);
            if (id != null && junctureYears.TryGetValue(id, out int y))
                title += $" · Year {y}";
            return title;
        }

        public static string TerraformGoalTitle(string id)
        {
            if (string.IsNullOrEmpty(id) || !id.StartsWith("terraform:", StringComparison.Ordinal)) return null;
            int i = MainGameWorksData.GoalIndex(id.Substring("terraform:".Length));
            return i >= 0 ? MainGameWorksData.Goals[i].Title : null;
        }

        public string LivingPlanetSummary() => MainGameRealisticPlanetData.Enabled ? RealisticLivingSummary() :
            $"Year {Year} — {ColonyLegacyTitle} ({ColonyLegacyEpithet}): {PlanetAtmosphere:0.00} atm with {PlanetOxygen:0.0}% oxygen (breathable, magnetic shield online), {PlanetTemperature:0.0}°C, "
            + $"{PlanetWater:0}% water, {SoilCleaned:0}% clean soil, {PlantCover:0}% plant cover, {MainGameEraData.FormatPopulation(PlanetaryPopulation)} Mars residents ({PopulationTotal} local crew) across {FoundedCampCount} camps. "
            + $"Mars is a living planet ({ChronicleEntries.Count} Chronicle milestones recorded).";

        void UpdatePlanetLook()
        {
            GameDevTV.RTS.Environment.ClimateVisualStages.PlanetLookOverride = TerraformChapterActive ? PlanetLook : -1f;
            if (!Application.isPlaying) return;
            GameDevTV.RTS.Environment.ClimateVisualStages.Instance?.RecalculateTarget();
            MainGamePlanetLookFx.Apply(TerraformChapterActive ? PlanetLook : 0f, Mathf.Clamp01(AirLook));
            if (TerraformChapterActive)
            {
                float damp01 = Mathf.Clamp01(Mathf.Max(
                    LiquidWaterPossible ? PlanetWater / (MainGameRealisticPlanetData.Enabled ? 3f : 15f) : 0f,
                    SoilCleaned / 100f * 0.75f));
                float moss01 = Mathf.Clamp01((MicrobesSeeded ? 0.30f : 0f) + (LichenSeeded ? 0.55f : 0f));
                float grass01 = GroundGreen();
                MainGamePlanetLookFx.UpdateTerraformingSurface(damp01, moss01, grass01);
                MainGamePlanetLookFx.TintGround(GroundTint(), LushGround, grass01);
            }
            else
            {
                MainGamePlanetLookFx.UpdateTerraformingSurface(0f, 0f, 0f);
                MainGamePlanetLookFx.TintGround(Color.white);
            }
            if (HasOutdoorPlants) SyncOutdoorPlants();
        }

        /// <summary>
        /// Phase 6 + green-end pass: outdoor growth around the camp scales with plant cover: from a few small shrubs up to a
        /// lush mix of grass tufts, bushes and trees (about 260 pieces), plus ponds as water stands. Shared meshes and
        /// materials, no colliders, no shadows on the small stuff.
        /// </summary>
        void SyncOutdoorPlants()
        {
            var root = GameObject.Find("Outdoor Plants");
            if (root == null) { TrySpawnOutdoorPlants(); root = GameObject.Find("Outdoor Plants"); }
            if (root == null) return;
            MainGameFlora.Sync(root.transform, PlantCover / MainGameWorksData.WinPlantCover, Mathf.Clamp01(LiquidWaterPossible ? PlanetWater / MainGameWorksData.WinWater : 0f));
        }

        // ---------------- Save ----------------

        internal void CaptureWorks(MainGameColonySnapshot snap)
        {
            snap.worksSaved = true;
            snap.year = Year;
            snap.yearFraction = YearFraction;
            snap.skipsTaken = SkipsTaken;
            snap.plantCover = PlantCover;
            snap.polarCo2Left = PolarCo2Left;
            snap.frozenWaterReserve = FrozenWaterReserve;
            snap.planetMaterialsMined = PlanetMaterialsMined;
            snap.soilCleaned = SoilCleaned;
            snap.livingPlanetWon = LivingPlanetWon;
            snap.livingPlanetCelebrated = LivingPlanetCelebrated;
            snap.floodWarned = FloodWarned;
            snap.flooded = Flooded;
            snap.lastSkipNote = LastSkipNote ?? "";
            snap.ladderVersion = MainGameWorksData.LadderVersion;
            snap.terraformGoalKey = TerraformMilestone >= 0 && TerraformMilestone < MainGameWorksData.Goals.Length
                ? MainGameWorksData.Goals[TerraformMilestone].Key : "done";
            snap.shiftsSinceGoal = ShiftsSinceGoal;
            CapturePopulation(snap);
            CaptureCivilization(snap);
            snap.projectsBuilt.Clear();
            snap.projectsBuilt.AddRange(projectsBuilt);
            snap.worksJobs.Clear();
            snap.worksJobsHundredths.Clear();
            foreach (var j in worksJobs)
            {
                snap.worksJobs.Add(new MainGameIntPair { key = (int)j.Project, value = j.ShiftsLeft });
                snap.worksJobsHundredths.Add(new MainGameIntPair { key = (int)j.Project, value = Math.Max(1, Mathf.RoundToInt(j.YearsLeft * 100f)) });
            }
            snap.junctureYears.Clear();
            foreach (var kv in junctureYears) snap.junctureYears.Add(new MainGameStringIntPair { key = kv.Key, value = kv.Value });
        }

        internal void RestoreWorks(MainGameColonySnapshot snap)
        {
            ResetWorksForNewRun();
            if (snap == null) return;
            RestorePopulation(snap);
            RestoreCivilization(snap);
            if (!snap.worksSaved)
            {
                // Item 11 saves (goals 0–4 on the old Processor/Windmill heat): map onto the new ladder (gaps pass).
                if (TerraformChapterActive) MapItem11Save();
                return;
            }
            Year = snap.year > 0 ? snap.year : MainGameWorksData.LandingYear;
            YearFraction = Mathf.Clamp01(snap.yearFraction);
            SkipsTaken = snap.skipsTaken;
            PlantCover = snap.plantCover;
            PolarCo2Left = snap.polarCo2Left;
            FrozenWaterReserve = snap.frozenWaterReserve;
            PlanetMaterialsMined = snap.planetMaterialsMined;
            SoilCleaned = snap.soilCleaned;
            LivingPlanetWon = snap.livingPlanetWon;
            LivingPlanetCelebrated = snap.livingPlanetCelebrated;
            FloodWarned = snap.floodWarned;
            Flooded = snap.flooded;
            LastSkipNote = snap.lastSkipNote ?? "";
            for (int i = 0; i < projectsBuilt.Length && i < snap.projectsBuilt.Count; i++) projectsBuilt[i] = snap.projectsBuilt[i];
            if (snap.worksJobsHundredths != null && snap.worksJobsHundredths.Count > 0)
            {
                foreach (var kv in snap.worksJobsHundredths)
                    if (kv.key >= 0 && kv.key < projectsBuilt.Length)
                    {
                        var proj = (MainGamePlanetProject)kv.key;
                        worksJobs.Add(new MainGameWorksJob { Project = proj, YearsLeft = kv.value * 0.01f, TotalYears = MainGameWorksData.Def(proj).DurationYears });
                    }
            }
            else
            {
                foreach (var kv in snap.worksJobs)
                    if (kv.key >= 0 && kv.key < projectsBuilt.Length)
                    {
                        var proj = (MainGamePlanetProject)kv.key;
                        float yrs = Math.Max(0.05f, kv.value * 7f / MainGameWorksData.DaysPerYear);
                        worksJobs.Add(new MainGameWorksJob { Project = proj, YearsLeft = yrs, TotalYears = MainGameWorksData.Def(proj).DurationYears });
                    }
            }
            foreach (var kv in snap.junctureYears)
                if (!string.IsNullOrEmpty(kv.key)) junctureYears[kv.key] = kv.value;
            ShiftsSinceGoal = snap.shiftsSinceGoal;
            if (snap.ladderVersion < 2 && TerraformChapterActive)
            {
                // Phase 2–7 saves (v1, 22 goals): map old index to key in the current ladder.
                int old = snap.terraformMilestone;
                if (old >= 0 && old < MainGameWorksData.LadderV1Keys.Length)
                {
                    int now = MainGameWorksData.GoalIndex(MainGameWorksData.LadderV1Keys[old]);
                    if (now >= 0) TerraformMilestone = now;
                }
                else if (old >= MainGameWorksData.LadderV1Keys.Length)
                    TerraformMilestone = MainGameWorksData.GoalIndex("living");
            }
            else if (snap.ladderVersion == 2 && TerraformChapterActive)
            {
                // v2 saves (25 goals): prefer saved key, fall back to LadderV2Keys index.
                if (!string.IsNullOrEmpty(snap.terraformGoalKey))
                {
                    int k = snap.terraformGoalKey == "done" ? MainGameWorksData.Goals.Length : MainGameWorksData.GoalIndex(snap.terraformGoalKey);
                    if (k >= 0) TerraformMilestone = k;
                }
                else
                {
                    int old = snap.terraformMilestone;
                    if (old >= 0 && old < MainGameWorksData.LadderV2Keys.Length)
                    {
                        int now = MainGameWorksData.GoalIndex(MainGameWorksData.LadderV2Keys[old]);
                        if (now >= 0) TerraformMilestone = now;
                    }
                    else if (old >= MainGameWorksData.LadderV2Keys.Length)
                        TerraformMilestone = MainGameWorksData.GoalIndex("living");
                }
            }
            else if (!string.IsNullOrEmpty(snap.terraformGoalKey) && TerraformChapterActive)
            {
                int k = snap.terraformGoalKey == "done" ? MainGameWorksData.Goals.Length : MainGameWorksData.GoalIndex(snap.terraformGoalKey);
                if (k >= 0) TerraformMilestone = k;
            }
        }

        /// <summary>
        /// Item 11 saves (gaps pass, [design decision]): the old chapter warmed the planet with Processors and Windmills,
        /// which no longer move it. Keep what was achieved: credit the warming works that hold today's temperature,
        /// mark the life an old save already grew, move the polar CO2 that is already in the air out of the caps, then
        /// skip every leading goal the saved meters already meet (no Upgrade screens, one 12-year step each).
        /// </summary>
        void MapItem11Save()
        {
            if (HasOutdoorPlants)
            {
                projectsBuilt[(int)MainGamePlanetProject.SeedMicrobes] = 1;
                projectsBuilt[(int)MainGamePlanetProject.SeedLichen] = 1;
                projectsBuilt[(int)MainGamePlanetProject.SeedPlants] = 1;
                if (PlantCover < 1f) PlantCover = 1f;
            }
            PolarCo2Left = Math.Max(0f, MainGameWorksData.PolarCo2Reservoir - Math.Max(0f, PlanetAtmosphere - MainGameWorksData.StartAtmosphere));
            float need = PlanetTemperature - TemperatureTarget;
            if (need > 0f && Built(MainGamePlanetProject.NanorodLoft) == 0 && need > 3f * MainGameWorksData.GreenhouseFactoryHeat)
            {
                projectsBuilt[(int)MainGamePlanetProject.NanorodLoft] = 1;
                need -= MainGameWorksData.NanorodHeat;
            }
            while (need > 0f && Built(MainGamePlanetProject.GreenhouseFactory) < MainGameWorksData.GreenhouseFactoryMax)
            {
                projectsBuilt[(int)MainGamePlanetProject.GreenhouseFactory]++;
                need -= MainGameWorksData.GreenhouseFactoryHeat;
            }
            int i = 0;
            while (i < MainGameWorksData.Goals.Length - 1 && GoalMet(i)) i++;
            TerraformMilestone = i;
            Year = MainGameWorksData.LandingYear + MainGameWorksData.SkipYears * i;
            SkipsTaken = i;
            ShiftsSinceGoal = MainGameWorksData.MinShiftsPerGoal;
            LastSkipNote = i > 0 ? $"An older save: {i} goals already met, so the calendar reads Year {Year}." : "";
        }
    }
}
