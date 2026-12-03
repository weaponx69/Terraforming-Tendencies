using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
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
        LowlandLevee
    }

    /// <summary>
    /// Numbers for the real-life terraform chapter (PK item 18). Real values are cited in PK; game rates are compressed
    /// and all TBD. A full run is tuned to roughly 100–135 shifts and about 22 twelve-year skips.
    /// </summary>
    public static class MainGameWorksData
    {
        public const int LandingYear = 2184;
        public const int SkipYears = 12;

        /// <summary>Real Mars: about 6.36 mbar (0.006 atm) and −59°C mean (NASA Mars Fact Sheet).</summary>
        public const float StartAtmosphere = 0.006f;
        public const float BaseTemperature = -60f;

        // Warming: the temperature moves toward a target set by what is running.
        public const float GreenhouseFactoryHeat = 6f;
        public const int GreenhouseFactoryMax = 5;
        /// <summary>Ansari et al. 2024: engineered nanorods could warm Mars by ≳30 K.</summary>
        public const float NanorodHeat = 30f;
        public const float MirrorHeat = 5f;
        public const int MirrorMax = 2;
        /// <summary>A thicker CO2/N2 atmosphere holds heat too (°C per atm, capped).</summary>
        public const float AirGreenhousePerAtm = 22f;
        public const float AirGreenhouseCapAtm = 1.2f;
        public const float TempApproachPerShift = 0.12f;
        public const float TempApproachPerSkip = 0.9f;

        /// <summary>NASA 2018: releasing all reachable polar CO2 only about doubles the pressure, to roughly 0.012 atm.</summary>
        public const float PolarCo2Reservoir = 0.0068f;
        public const float PolarCo2Ceiling = 0.012f;
        public const float PolarReleasePerStation = 0.0004f;
        public const float PolarReleaseSkipPerStation = 0.006f;
        public const float PolarReleaseMinTemperature = -55f;
        public const int PolarStationsPerCamp = 2;
        public const float MirrorPolarBoost = 0.5f;

        /// <summary>Imported volatiles: one comet or ammonia shipment (compressed so it is a decision, not a grind).</summary>
        public const float CometAtmosphere = 0.07f;
        public const float CometWater = 1.5f;

        /// <summary>The Armstrong limit: water boils at body heat below about 0.062 atm.</summary>
        public const float ArmstrongAtm = 0.062f;

        /// <summary>Atmospheric loss (MAVEN: about 100 g/s today). A shield at Mars L1 cuts it by about 10×.</summary>
        public const float LossPerShift = 0.002f;
        public const float LossPerSkip = 0.02f;
        public const float ShieldLossFactor = 0.1f;

        // Water: only stands as liquid at 0°C or warmer and above the Armstrong limit.
        public const float MeltBase = 0.05f;
        public const float MeltPerPolarCamp = 0.08f;
        public const float MeltSkipShifts = 10f;
        public const float WaterPerHarvestedIce = 0.01f;
        public const float WaterCap = 60f;
        public const float FrozenReserveMeltShare = 0.2f;

        // Biology (McKay, Toon and Kasting 2001: Earth-like O2 takes >100,000 years; compressed here, mostly on skips).
        // Gaps pass (t682u) pacing: skips carry most of each step but are capped below the next goal (section J).
        public const float MicrobeO2PerShift = 0.008f, MicrobeO2PerSkip = 0.5f;
        public const float LichenO2PerShift = 0.015f, LichenO2PerSkip = 1.0f;
        public const float PlantO2PerShiftPerCover = 0.0015f, PlantO2PerSkipPerCover = 0.08f;
        public const float OxygenCap = 21f;
        public const float CoverPerShift = 0.3f, CoverPerSkip = 8f, CoverCap = 85f;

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
        public const float WinWater = 40f;
        public const float WinPlantCover = 70f;
        /// <summary>Breathable: at least 16% O2 of ~1 atm air (an O2 partial pressure of about 0.16 atm). TBD.</summary>
        public const float BreathableOxygen = 16f;

        // Trade (background outposts only; the camp in view is played by hand).
        public const int HighlandsMaterials = 6;
        public const int LowlandMaterials = 4;
        public const int EquatorRations = 7;
        public const int EquatorRationsWarm = 21;
        public const int PolarIce = 8;

        // Flood risk in the low basin.
        public const float FloodWarnWater = 20f;
        public const float FloodWater = 30f;
        public const int FloodShifts = 3;

        public sealed class ProjectDef
        {
            public string Name;
            public int Cost;
            public int Shifts;
            /// <summary>0 = no limit.</summary>
            public int Max;
            public string Effect;
        }

        public static readonly ProjectDef[] Projects =
        {
            new ProjectDef { Name = "Greenhouse-gas factory", Cost = 30, Shifts = 3, Max = GreenhouseFactoryMax, Effect = "+6°C to the planet's warming target (super-greenhouse gases)" },
            new ProjectDef { Name = "Nanorod loft", Cost = 60, Shifts = 4, Max = 1, Effect = "+30°C to the warming target (engineered dust nanorods)" },
            new ProjectDef { Name = "Orbital mirror", Cost = 50, Shifts = 4, Max = MirrorMax, Effect = "+5°C, and polar CO2 releases 50% faster" },
            new ProjectDef { Name = "Polar CO2 release", Cost = 25, Shifts = 2, Max = 4, Effect = "Sublimes cap CO2 (ceiling about 0.012 atm in total)" },
            new ProjectDef { Name = "Comet / ammonia import", Cost = 50, Shifts = 3, Max = 0, Effect = "+0.09 atm and +1.5% water (as ice) on arrival" },
            new ProjectDef { Name = "Magnetic shield (L1)", Cost = 120, Shifts = 6, Max = 1, Effect = "Cuts atmospheric loss about 10×" },
            new ProjectDef { Name = "Seed microbes", Cost = 15, Shifts = 2, Max = 1, Effect = "Oxygen starts to rise" },
            new ProjectDef { Name = "Seed lichen", Cost = 20, Shifts = 2, Max = 1, Effect = "Oxygen rises faster" },
            new ProjectDef { Name = "Seed plants", Cost = 30, Shifts = 3, Max = 1, Effect = "Plant cover spreads; oxygen climbs with it" },
            new ProjectDef { Name = "Lowland levee", Cost = 20, Shifts = 2, Max = 1, Effect = "Protects the Hellas camp when seas form" },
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
        public static readonly GoalDef[] Goals =
        {
            new GoalDef { Key = "warming", Meter = 'T', Target = -50f, Title = "First warming: −50°C",
                Narration = "The planet is warming. Next: release the CO2 frozen in the polar caps (about 0.012 atm)." },
            new GoalDef { Key = "polar", Meter = 'P', Target = 0.012f, Title = "Polar CO2 released: 0.012 atm",
                Narration = "The caps' CO2 has about doubled the air, to 0.012 atm. That is Mars's own ceiling. Next: import comets and ammonia toward the Armstrong limit." },
            new GoalDef { Key = "armstrong", Meter = 'P', Target = 0.062f, Title = "Past the Armstrong limit: 0.062 atm",
                Narration = "Air is past 0.062 atm: water no longer boils at body heat, so meltwater can stand. Next: 0°C." },
            new GoalDef { Key = "thaw", Meter = 'T', Target = 0f, Title = "0°C with standing water",
                Narration = "The planet is at 0°C with standing water. Microbes and lichen can be seeded. Low basins can flood as seas form." },
            new GoalDef { Key = "plants", Meter = 'T', Target = 5f, Title = "5°C plant-safe line, first plants",
                Narration = "Past 5°C, and the first plants grow outdoors. Oxygen will climb, mostly across the 12-year skips." },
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
                Narration = "Breathable air, 15°C, seas, plants and 48 people across the planet. Mars is a living world." },
        };

        /// <summary>The phase 2–7 ladder (22 goals) as saved before the gaps pass: maps an old index to its key.</summary>
        public static readonly string[] LadderV1Keys =
        {
            "warming", "polar", "armstrong", "thaw", "plants", "air50", "water10", "oxygen1", "plants15", "temp10", "air75",
            "water20", "oxygen5", "plants30", "temp15", "air100", "water30", "plants50", "oxygen10", "water40", "plants70", "living"
        };
        public const int LadderVersion = 2;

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

        /// <summary>
        /// Gaps pass: the ground's colour follows the terraform stages. The camp terrain's layers (built at runtime by
        /// PlanetTerrainBuilder, not assets) are tinted through their diffuse remap; the distant ground meshes get a
        /// property-block tint. Nothing on disk changes.
        /// </summary>
        public static void TintGround(Color tint)
        {
            LastGroundTint = tint;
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
                        for (int i = 0; i < layers.Length; i++) layerRemap0[i] = layers[i] != null ? layers[i].diffuseRemapMax : Vector4.one;
                    }
                    bool changed = false;
                    for (int i = 0; i < layers.Length; i++)
                    {
                        if (layers[i] == null) continue;
                        // Only runtime layers: never touch a TerrainLayer asset.
                        if (!string.IsNullOrEmpty(layers[i].name) && layers[i].hideFlags == HideFlags.None && IsAsset(layers[i])) continue;
                        var v0 = layerRemap0[i];
                        var v = new Vector4(v0.x * tint.r, v0.y * tint.g, v0.z * tint.b, v0.w);
                        if (layers[i].diffuseRemapMax != v) { layers[i].diffuseRemapMax = v; changed = true; }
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
                    mpb.SetColor("_BaseColor", new Color(c0.r * tint.r, c0.g * tint.g, c0.b * tint.b, c0.a));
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

        /// <summary>A new scene load: capture the scene's own colors again.</summary>
        public static void Reset() { captured = false; sun = null; terrain = null; layerRemap0 = null; farGround.Clear(); }
    }

    public sealed class MainGameWorksJob
    {
        public MainGamePlanetProject Project;
        public int ShiftsLeft;
    }

    /// <summary>
    /// The real-life terraform chapter (PK item 18 phases 2–7, Brian t680s2531): planetary projects, polar CO2, imported
    /// volatiles, atmospheric loss and the magnetic shield, the biology ladder and oxygen, flood risk, trade routes,
    /// 12-year skips (section J) and the living-planet win.
    /// </summary>
    public sealed partial class MainGameColony
    {
        readonly int[] projectsBuilt = new int[MainGameWorksData.Projects.Length];
        readonly List<MainGameWorksJob> worksJobs = new();
        readonly Dictionary<string, int> junctureYears = new();

        public int Year { get; private set; } = MainGameWorksData.LandingYear;
        public int SkipsTaken { get; private set; }
        public float PlantCover { get; private set; }
        public float PolarCo2Left { get; private set; } = MainGameWorksData.PolarCo2Reservoir;
        /// <summary>Imported water still frozen; it melts in once water can stand.</summary>
        public float FrozenWaterReserve { get; private set; }
        public bool LivingPlanetWon { get; private set; }
        public bool LivingPlanetCelebrated { get; private set; }
        public bool FloodWarned { get; private set; }
        public bool Flooded { get; private set; }
        public string LastSkipNote { get; private set; } = "";
        /// <summary>Shifts played since the last goal (pacing: <see cref="MainGameWorksData.MinShiftsPerGoal"/>).</summary>
        public int ShiftsSinceGoal { get; private set; } = MainGameWorksData.MinShiftsPerGoal;
        public IReadOnlyList<MainGameWorksJob> WorksJobs => worksJobs;

        public int Built(MainGamePlanetProject p) => projectsBuilt[(int)p];
        public int Queued(MainGamePlanetProject p)
        {
            int n = 0;
            foreach (var j in worksJobs) if (j.Project == p) n++;
            return n;
        }

        public bool MagneticShieldOnline => Built(MainGamePlanetProject.MagneticShield) > 0;
        public bool MicrobesSeeded => Built(MainGamePlanetProject.SeedMicrobes) > 0;
        public bool LichenSeeded => Built(MainGamePlanetProject.SeedLichen) > 0;
        public bool PlantsSeeded => Built(MainGamePlanetProject.SeedPlants) > 0;
        public bool LiquidWaterPossible =>
            PlanetTemperature + 0.0001f >= 0f && PlanetAtmosphere + 0.00001f >= MainGameWorksData.ArmstrongAtm;
        public bool Breathable => PlanetOxygen + 0.0001f >= MainGameWorksData.BreathableOxygen
            && PlanetAtmosphere + 0.0001f >= MainGameWorksData.WinAtmosphere;
        public float AtmosphericLossPerShift =>
            PlanetAtmosphere * MainGameWorksData.LossPerShift * (MagneticShieldOnline ? MainGameWorksData.ShieldLossFactor : 1f);

        public float TemperatureTarget
        {
            get
            {
                float t = MainGameWorksData.BaseTemperature;
                t += MainGameWorksData.GreenhouseFactoryHeat * Math.Min(Built(MainGamePlanetProject.GreenhouseFactory), MainGameWorksData.GreenhouseFactoryMax);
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
            if (MicrobesSeeded) c = Color.Lerp(c, new Color(c.r * 0.92f, c.g * 0.95f, c.b * 0.9f), 0.6f);
            if (LichenSeeded) c = Color.Lerp(c, new Color(0.70f, 0.78f, 0.62f), 0.35f);
            if (PlantsSeeded) c = Color.Lerp(c, new Color(0.42f, 0.70f, 0.36f), Mathf.Clamp01(PlantCover / MainGameWorksData.WinPlantCover) * 0.85f);
            return c;
        }

        /// <summary>0 barren … 1 living, for the sky and ground tint.</summary>
        public float PlanetLook =>
            Mathf.Clamp01(0.33f * Mathf.Clamp01((PlanetTemperature - MainGameWorksData.BaseTemperature) / 75f)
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
            SkipsTaken = 0;
            PlantCover = 0f;
            PolarCo2Left = MainGameWorksData.PolarCo2Reservoir;
            FrozenWaterReserve = 0f;
            LivingPlanetWon = false;
            LivingPlanetCelebrated = false;
            FloodWarned = false;
            Flooded = false;
            LastSkipNote = "";
            ShiftsSinceGoal = MainGameWorksData.MinShiftsPerGoal;
            ResetPopulationForNewRun();
        }

        public void MarkLivingPlanetCelebrated() => LivingPlanetCelebrated = true;

        /// <summary>Tests and Play checks: set plant cover and oxygen directly.</summary>
        public void DebugSetPlanetLife(float plantCover, float oxygen)
        {
            PlantCover = Math.Max(0f, plantCover);
            PlanetOxygen = Math.Max(0f, oxygen);
        }

        // ---------------- Projects ----------------

        public string WhyCannotStartProject(MainGamePlanetProject p)
        {
            if (!TerraformChapterActive) return "Finish the prologue contract first.";
            var d = MainGameWorksData.Def(p);
            int have = Built(p) + Queued(p);
            bool seed = p == MainGamePlanetProject.SeedMicrobes || p == MainGamePlanetProject.SeedLichen || p == MainGamePlanetProject.SeedPlants;
            if (d.Max > 0 && have >= d.Max)
                return seed ? (Built(p) > 0 ? "Seeded." : "Seeding now.") : (Queued(p) > 0 && Built(p) + Queued(p) >= d.Max ? "Being built." : "Built.");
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
                    break;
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
                    break;
                case MainGamePlanetProject.LowlandLevee:
                {
                    int h = SectorOf(MainGameSectorSpecialty.LowlandBasin);
                    if (h < 0 || !planetSectors[h].Founded) return "Found the Hellas Lowland camp first.";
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
            worksJobs.Add(new MainGameWorksJob { Project = p, ShiftsLeft = d.Shifts });
            LastPlanetNote = $"{d.Name} started: {d.Shifts} shifts, {d.Cost} Materials. {d.Effect}.";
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
                    : new[] { MainGamePlanetProject.CometImport, MainGamePlanetProject.MagneticShield },
                'W' => new[] { MainGamePlanetProject.CometImport, MainGamePlanetProject.SeedMicrobes, MainGamePlanetProject.LowlandLevee },
                'O' or 'C' => new[] { MainGamePlanetProject.SeedMicrobes, MainGamePlanetProject.SeedLichen, MainGamePlanetProject.SeedPlants },
                _ => new MainGamePlanetProject[0]
            };
            void Consider(MainGamePlanetProject p)
            {
                if (result.Count >= max || result.Contains(p)) return;
                string why = WhyCannotStartProject(p);
                if (why.Length == 0 || why.StartsWith("Needs ", StringComparison.Ordinal) && why.Contains("Materials"))
                    result.Add(p);
            }
            foreach (var p in first) Consider(p);
            for (int i = 0; i < MainGameWorksData.Projects.Length; i++) Consider((MainGamePlanetProject)i);
            return result;
        }

        void AdvancePlanetWorks(List<string> log)
        {
            for (int i = worksJobs.Count - 1; i >= 0; i--)
            {
                var j = worksJobs[i];
                j.ShiftsLeft--;
                if (j.ShiftsLeft > 0) continue;
                worksJobs.RemoveAt(i);
                FinishProject(j.Project, log);
            }
        }

        void FinishProject(MainGamePlanetProject p, List<string> log)
        {
            projectsBuilt[(int)p]++;
            var d = MainGameWorksData.Def(p);
            string line = $"{d.Name} is finished.";
            if (p == MainGamePlanetProject.CometImport)
            {
                PlanetAtmosphere += MainGameWorksData.CometAtmosphere;
                FrozenWaterReserve += MainGameWorksData.CometWater;
                line = $"A comet was steered in: +{MainGameWorksData.CometAtmosphere:0.00} atm and {MainGameWorksData.CometWater:0.#}% water as ice.";
            }
            else if (p == MainGamePlanetProject.SeedPlants)
            {
                HasOutdoorPlants = true;
                TrySpawnOutdoorPlants();
                line = "The first plants are in the ground outdoors.";
            }
            log?.Add(line);
        }

        // ---------------- Physics, each shift ----------------

        float MeltRate()
        {
            float ramp = Mathf.Clamp(1f + PlanetTemperature / 15f, 1f, 2f);
            return (MainGameWorksData.MeltBase + MainGameWorksData.MeltPerPolarCamp * FoundedPolarCamps(true)) * ramp;
        }

        float PlantGrowthFactor()
        {
            float w = Mathf.Clamp(PlanetWater / 20f, 0.3f, 1f);
            float t = Mathf.Clamp(0.5f + (PlanetTemperature - 5f) / 20f, 0.3f, 1f);
            return w * t;
        }

        float OxygenGain(bool skip)
        {
            float g = 0f;
            if (MicrobesSeeded) g += skip ? MainGameWorksData.MicrobeO2PerSkip : MainGameWorksData.MicrobeO2PerShift;
            if (LichenSeeded) g += skip ? MainGameWorksData.LichenO2PerSkip : MainGameWorksData.LichenO2PerShift;
            if (PlantsSeeded) g += PlantCover * (skip ? MainGameWorksData.PlantO2PerSkipPerCover : MainGameWorksData.PlantO2PerShiftPerCover);
            return g;
        }

        void TickPlanetPhysics(List<string> log, List<string> parts)
        {
            int stations = Built(MainGamePlanetProject.PolarRelease);
            if (stations > 0 && PolarCo2Left > 0f && PlanetTemperature >= MainGameWorksData.PolarReleaseMinTemperature)
            {
                float boost = 1f + MainGameWorksData.MirrorPolarBoost * Math.Min(Built(MainGamePlanetProject.OrbitalMirror), MainGameWorksData.MirrorMax);
                float r = Math.Min(PolarCo2Left, MainGameWorksData.PolarReleasePerStation * stations * boost);
                PolarCo2Left -= r;
                PlanetAtmosphere += r;
                parts.Add($"+{r:0.0000} atm CO2 from the caps");
                if (PolarCo2Left <= 0.00001f) log?.Add("The polar caps' CO2 is used up. Only imported volatiles can thicken the air further.");
            }
            else if (stations > 0 && PolarCo2Left > 0f)
                parts.Add("caps too cold to release CO2 (needs −55°C)");

            float dT = (TemperatureTarget - PlanetTemperature) * MainGameWorksData.TempApproachPerShift;
            PlanetTemperature += dT;
            if (Math.Abs(dT) >= 0.05f) parts.Add($"{(dT >= 0 ? "+" : "")}{dT:0.0}°C (heading for {TemperatureTarget:0}°C)");

            float loss = AtmosphericLossPerShift;
            PlanetAtmosphere = Math.Max(0f, PlanetAtmosphere - loss);
            if (loss >= 0.00005f) parts.Add($"−{loss:0.0000} atm lost to space{(MagneticShieldOnline ? " (shielded)" : "")}");

            if (LiquidWaterPossible)
            {
                float melt = MeltRate() + IceHarvestedThisWeek * MainGameWorksData.WaterPerHarvestedIce;
                float thaw = FrozenWaterReserve * MainGameWorksData.FrozenReserveMeltShare;
                FrozenWaterReserve -= thaw;
                float before = PlanetWater;
                PlanetWater = Math.Min(MainGameWorksData.WaterCap, PlanetWater + melt + thaw);
                if (PlanetWater > before) parts.Add($"+{PlanetWater - before:0.00}% water");
            }

            if (PlantsSeeded)
            {
                float before = PlantCover;
                PlantCover = Math.Min(MainGameWorksData.CoverCap, PlantCover + MainGameWorksData.CoverPerShift * PlantGrowthFactor());
                if (PlantCover > before) parts.Add($"+{PlantCover - before:0.00}% plants");
            }
            float o2 = OxygenGain(false);
            if (o2 > 0f)
            {
                PlanetOxygen = Math.Min(MainGameWorksData.OxygenCap, PlanetOxygen + o2);
                parts.Add($"+{o2:0.000}% O2");
            }
            CheckFlood(log, parts);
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
                    : $"Seas are rising toward the Hellas camp. It will flood at {MainGameWorksData.FloodWater:0}% water unless a Lowland levee is built.";
                log?.Add(w);
                parts.Add("flood warning at Hellas");
            }
            if (!Flooded && PlanetWater + 0.0001f >= MainGameWorksData.FloodWater)
            {
                Flooded = true;
                if (Built(MainGamePlanetProject.LowlandLevee) > 0)
                {
                    log?.Add("The sea reached Hellas. The levee held.");
                    parts.Add("Hellas levee held");
                    return;
                }
                s.FloodShifts = MainGameWorksData.FloodShifts;
                if (h == ActiveCampIndex)
                    Rations = Rations / 2;
                else
                    s.Rations /= 2;
                log?.Add($"The Hellas camp flooded: half its food is lost and it stops work for {MainGameWorksData.FloodShifts} shifts.");
                parts.Add("Hellas flooded");
            }
        }

        // ---------------- Trade (phase 7) ----------------

        public string TradeGoodsText(int index)
        {
            if (index < 0 || index >= planetSectors.Count) return "";
            return planetSectors[index].Def.Specialty switch
            {
                MainGameSectorSpecialty.MineralHighlands => $"{MainGameWorksData.HighlandsMaterials} Materials",
                MainGameSectorSpecialty.LowlandBasin => $"{MainGameWorksData.LowlandMaterials} Materials",
                MainGameSectorSpecialty.WarmEquator => PlanetTemperature >= 5f ? $"{MainGameWorksData.EquatorRationsWarm} rations (crops)" : $"{MainGameWorksData.EquatorRations} rations",
                MainGameSectorSpecialty.PolarIce => $"{MainGameWorksData.PolarIce} ice",
                _ => ""
            };
        }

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
                ? $"Trade: {s.Def.Name} ships {goods} a shift to {planetSectors[s.RouteTarget].Def.Name}."
                : $"Trade: {s.Def.Name} keeps its {goods} a shift.";
        }

        void Deliver(int target, int mats, int ice, int rations)
        {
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
                case MainGameSectorSpecialty.LowlandBasin: mats = MainGameWorksData.LowlandMaterials; break;
                case MainGameSectorSpecialty.WarmEquator: rations = PlanetTemperature >= 5f ? MainGameWorksData.EquatorRationsWarm : MainGameWorksData.EquatorRations; break;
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
            float P = PlanetAtmosphere + 0.0001f, T = PlanetTemperature + 0.0001f, W = PlanetWater + 0.0001f, C = PlantCover + 0.0001f, O = PlanetOxygen + 0.0001f;
            return MainGameWorksData.Goals[index].Key switch
            {
                "warming" => T >= -50f,
                "polar" => P >= MainGameWorksData.PolarCo2Ceiling,
                "armstrong" => P >= MainGameWorksData.ArmstrongAtm,
                "thaw" => T >= 0f && W >= 1f && P >= MainGameWorksData.ArmstrongAtm,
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
                    && PopulationTotal >= MainGameWorksData.WinPopulation,
                _ => false
            };
        }

        /// <summary>What to do next for a goal, with the current value.</summary>
        public string GoalProgress(int index)
        {
            if (index < 0 || index >= MainGameWorksData.Goals.Length) return "";
            string key = MainGameWorksData.Goals[index].Key;
            string P = $"{PlanetAtmosphere:0.000} atm", T = $"{PlanetTemperature:0.0}°C", W = $"{PlanetWater:0.0}%", C = $"{PlantCover:0.0}%", O = $"{PlanetOxygen:0.00}%";
            return key switch
            {
                "warming" => $"Warm the planet to −50°C (now {T}). Build a Greenhouse-gas factory or the Nanorod loft (Planet Map).",
                "polar" => $"Release polar CO2 to 0.012 atm (now {P}). Found a polar camp, then build Polar CO2 release.",
                "armstrong" => $"Thicken the air past 0.062 atm (now {P}). Import comets / ammonia.",
                "thaw" => $"Reach 0°C with 1% standing water (now {T}, {W}).",
                "plants" => $"Reach 5°C and seed plants (now {T}). Seed microbes, then lichen, then plants.",
                "living" => $"A living planet: {MainGameWorksData.WinAtmosphere:0.00} atm (now {P}), {MainGameWorksData.WinTemperature:0}°C (now {T}), {MainGameWorksData.WinWater:0}% water (now {W}), {MainGameWorksData.WinPlantCover:0}% plants (now {C}), breathable O2 {MainGameWorksData.BreathableOxygen:0}% (now {O}), {MainGameWorksData.WinPopulation} people (now {PopulationTotal}).",
                _ when key.StartsWith("pop") => $"{MainGameWorksData.Goals[index].Title} (now {PopulationTotal}). Build Habitat Domes and Greenhouses: colony ships land every {MainGamePopulationData.ShipEveryShifts} shifts, and children are born across the 12-year skips.",
                _ => key.StartsWith("air") ? $"{MainGameWorksData.Goals[index].Title} (now {P})."
                    : key.StartsWith("water") ? $"{MainGameWorksData.Goals[index].Title} (now {W})."
                    : key.StartsWith("oxygen") ? $"{MainGameWorksData.Goals[index].Title} (now {O})."
                    : key.StartsWith("plants") ? $"{MainGameWorksData.Goals[index].Title} (now {C})."
                    : $"{MainGameWorksData.Goals[index].Title} (now {T})."
            };
        }

        /// <summary>
        /// Section J: the calendar moves 12 years after each finished round. Twelve years finish every running project and
        /// carry the planet most of the way to where its machines and life are taking it. Goals are only checked at End
        /// Shift, so a skip never completes a goal by itself.
        /// </summary>
        void ApplyTimeSkip(List<string> log)
        {
            Year += MainGameWorksData.SkipYears;
            SkipsTaken++;
            var bits = new List<string>();
            foreach (var j in worksJobs.ToArray()) FinishProject(j.Project, null);
            worksJobs.Clear();

            float t0 = PlanetTemperature, p0 = PlanetAtmosphere, w0 = PlanetWater, c0 = PlantCover, o0 = PlanetOxygen;
            int stations = Built(MainGamePlanetProject.PolarRelease);
            float released = 0f;
            if (stations > 0 && PolarCo2Left > 0f && PlanetTemperature >= MainGameWorksData.PolarReleaseMinTemperature)
            {
                released = Math.Min(PolarCo2Left, MainGameWorksData.PolarReleaseSkipPerStation * stations);
                PolarCo2Left -= released;
                PlanetAtmosphere += released;
            }
            PlanetTemperature += (TemperatureTarget - PlanetTemperature) * MainGameWorksData.TempApproachPerSkip;
            PlanetAtmosphere -= PlanetAtmosphere * MainGameWorksData.LossPerSkip * (MagneticShieldOnline ? MainGameWorksData.ShieldLossFactor : 1f);
            if (LiquidWaterPossible)
            {
                PlanetWater = Math.Min(MainGameWorksData.WaterCap, PlanetWater + MeltRate() * MainGameWorksData.MeltSkipShifts + FrozenWaterReserve);
                FrozenWaterReserve = 0f;
            }
            if (PlantsSeeded)
                PlantCover = Math.Min(MainGameWorksData.CoverCap, PlantCover + MainGameWorksData.CoverPerSkip * PlantGrowthFactor());
            PlanetOxygen = Math.Min(MainGameWorksData.OxygenCap, PlanetOxygen + OxygenGain(true));

            // Section J: the skip never carries a meter over its next goal. What would overshoot stays where it was:
            // unreleased cap CO2 stays in the caps, unmelted water stays frozen.
            float capT = SkipCap('T', t0, PlanetTemperature);
            if (capT < PlanetTemperature) PlanetTemperature = capT;
            float capP = SkipCap('P', p0, PlanetAtmosphere);
            if (capP < PlanetAtmosphere)
            {
                float back = Math.Min(released, PlanetAtmosphere - capP);
                PolarCo2Left += back;
                PlanetAtmosphere = capP;
            }
            float capW = SkipCap('W', w0, PlanetWater);
            if (capW < PlanetWater) { FrozenWaterReserve += PlanetWater - capW; PlanetWater = capW; }
            PlantCover = Math.Min(PlantCover, SkipCap('C', c0, PlantCover));
            PlanetOxygen = Math.Min(PlanetOxygen, SkipCap('O', o0, PlanetOxygen));

            bits.Add($"temperature {t0:0.0} → {PlanetTemperature:0.0}°C");
            bits.Add($"air {p0:0.000} → {PlanetAtmosphere:0.000} atm");
            if (PlanetWater > w0) bits.Add($"water {w0:0.0} → {PlanetWater:0.0}%");
            if (PlantCover > c0) bits.Add($"plants {c0:0.0} → {PlantCover:0.0}%");
            if (PlanetOxygen > o0) bits.Add($"oxygen {o0:0.00} → {PlanetOxygen:0.00}%");
            SkipPopulation(bits);
            LastSkipNote = $"Year {Year} — twelve years later: {string.Join(", ", bits)}.";
            log?.Add(LastSkipNote);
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
                title += $" · Year {y}, 12 years later";
            return title;
        }

        public static string TerraformGoalTitle(string id)
        {
            if (string.IsNullOrEmpty(id) || !id.StartsWith("terraform:", StringComparison.Ordinal)) return null;
            int i = MainGameWorksData.GoalIndex(id.Substring("terraform:".Length));
            return i >= 0 ? MainGameWorksData.Goals[i].Title : null;
        }

        public string LivingPlanetSummary() =>
            $"Year {Year}: {PlanetAtmosphere:0.00} atm with {PlanetOxygen:0.0}% oxygen (breathable), {PlanetTemperature:0.0}°C, "
            + $"{PlanetWater:0}% water, {PlantCover:0}% plant cover, {PopulationTotal} people in {FoundedCampCount} camps. Mars is a living planet.";

        void UpdatePlanetLook()
        {
            GameDevTV.RTS.Environment.ClimateVisualStages.PlanetLookOverride = TerraformChapterActive ? PlanetLook : -1f;
            if (!Application.isPlaying) return;
            GameDevTV.RTS.Environment.ClimateVisualStages.Instance?.RecalculateTarget();
            MainGamePlanetLookFx.Apply(TerraformChapterActive ? PlanetLook : 0f, Mathf.Clamp01(PlanetAtmosphere));
            MainGamePlanetLookFx.TintGround(TerraformChapterActive ? GroundTint() : Color.white);
            if (HasOutdoorPlants) SyncOutdoorPlants();
        }

        /// <summary>Phase 6: more outdoor plants around the camp as planet plant cover grows (5 at first, up to 45).</summary>
        void SyncOutdoorPlants()
        {
            var root = GameObject.Find("Outdoor Plants");
            if (root == null) { TrySpawnOutdoorPlants(); root = GameObject.Find("Outdoor Plants"); }
            if (root == null) return;
            int want = Mathf.Clamp(5 + Mathf.RoundToInt(PlantCover * 0.5f), 5, 45);
            for (int n = root.transform.childCount; n < want; n++)
            {
                float a = n * 2.39996f; // golden angle spiral
                float r = 4.5f + 0.42f * n;
                var plant = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                plant.name = "Outdoor Plant";
                plant.transform.SetParent(root.transform, false);
                plant.transform.localPosition = new Vector3(Mathf.Cos(a) * r, 0.35f, Mathf.Sin(a) * r);
                plant.transform.localScale = new Vector3(0.28f, 0.45f, 0.28f);
                var rend = plant.GetComponent<Renderer>();
                if (rend != null) rend.material.color = new Color(0.22f, 0.62f, 0.18f, 1f);
                var col = plant.GetComponent<Collider>();
                if (col != null) col.enabled = false;
            }
        }

        // ---------------- Save ----------------

        internal void CaptureWorks(MainGameColonySnapshot snap)
        {
            snap.worksSaved = true;
            snap.year = Year;
            snap.skipsTaken = SkipsTaken;
            snap.plantCover = PlantCover;
            snap.polarCo2Left = PolarCo2Left;
            snap.frozenWaterReserve = FrozenWaterReserve;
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
            snap.projectsBuilt.Clear();
            snap.projectsBuilt.AddRange(projectsBuilt);
            snap.worksJobs.Clear();
            foreach (var j in worksJobs) snap.worksJobs.Add(new MainGameIntPair { key = (int)j.Project, value = j.ShiftsLeft });
            snap.junctureYears.Clear();
            foreach (var kv in junctureYears) snap.junctureYears.Add(new MainGameStringIntPair { key = kv.Key, value = kv.Value });
        }

        internal void RestoreWorks(MainGameColonySnapshot snap)
        {
            ResetWorksForNewRun();
            if (snap == null) return;
            RestorePopulation(snap);
            if (!snap.worksSaved)
            {
                // Item 11 saves (goals 0–4 on the old Processor/Windmill heat): map onto the new ladder (gaps pass).
                if (TerraformChapterActive) MapItem11Save();
                return;
            }
            Year = snap.year > 0 ? snap.year : MainGameWorksData.LandingYear;
            SkipsTaken = snap.skipsTaken;
            PlantCover = snap.plantCover;
            PolarCo2Left = snap.polarCo2Left;
            FrozenWaterReserve = snap.frozenWaterReserve;
            LivingPlanetWon = snap.livingPlanetWon;
            LivingPlanetCelebrated = snap.livingPlanetCelebrated;
            FloodWarned = snap.floodWarned;
            Flooded = snap.flooded;
            LastSkipNote = snap.lastSkipNote ?? "";
            for (int i = 0; i < projectsBuilt.Length && i < snap.projectsBuilt.Count; i++) projectsBuilt[i] = snap.projectsBuilt[i];
            foreach (var kv in snap.worksJobs)
                if (kv.key >= 0 && kv.key < projectsBuilt.Length)
                    worksJobs.Add(new MainGameWorksJob { Project = (MainGamePlanetProject)kv.key, ShiftsLeft = kv.value });
            foreach (var kv in snap.junctureYears)
                if (!string.IsNullOrEmpty(kv.key)) junctureYears[kv.key] = kv.value;
            ShiftsSinceGoal = snap.shiftsSinceGoal;
            if (snap.ladderVersion < MainGameWorksData.LadderVersion && TerraformChapterActive)
            {
                // Phase 2–7 saves (22 goals): same goal keys, so find the saved goal in the new 25-goal ladder.
                int old = snap.terraformMilestone;
                if (old >= 0 && old < MainGameWorksData.LadderV1Keys.Length)
                {
                    int now = MainGameWorksData.GoalIndex(MainGameWorksData.LadderV1Keys[old]);
                    if (now >= 0) TerraformMilestone = now;
                }
                else if (old >= MainGameWorksData.LadderV1Keys.Length)
                    TerraformMilestone = MainGameWorksData.GoalIndex("living");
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
