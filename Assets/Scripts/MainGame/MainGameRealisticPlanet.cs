using System;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-409 stage 4: constants of the realistic planet model (realism.md sections 0-2).
    /// Pressures are pascals, water is metres of global equivalent layer (GEL), cover is percent of Mars, time is years.
    /// </summary>
    public static class MainGameRealisticPlanetData
    {
        /// <summary>The one switch for the realistic planet model.</summary>
        public static bool Enabled = true;

        public const int SaveVersion = 2;

        // Planet (NASA Mars Fact Sheet)
        public const double AreaM2 = 1.444e14;
        public const double Gravity = 3.73;
        public const double KgPerPa = 3.87e13;
        public const double PaPerAtm = 101325.0;
        public const double StartPressure = 636.0;
        public const double StartCo2 = StartPressure * 0.951;
        public const double StartN2 = StartPressure * 0.0259;
        public const double StartO2 = StartPressure * 0.0016;
        /// <summary>Argon plus the remaining trace gases, so the start totals 636 Pa.</summary>
        public const double StartAr = StartPressure - StartCo2 - StartN2 - StartO2;
        public const double BaseTemperature = -60.0;

        // 1.1 C3F8
        public const double C3F8KgPerPa = 1.67e14;
        public const double C3F8KgPerFactoryYear = 1e9;
        public const double C3F8WarmingAt1Pa = 33.5;
        public const double C3F8Exponent = 0.592;
        public const double C3F8CapPa = 1.5;
        /// <summary>Thermostat setpoint. Half a degree above the win line so the 5-year approach actually crosses −5°C.</summary>
        public const double DefaultThermostatC = -4.5;

        // 1.2 Graphene disk aerosols (internal and saved names keep the original Nanorod identifiers)
        public const double NanorodFirstK = 30.0;
        /// <summary>HGW-409 stage 11: one Graphene disk loft; later warming comes from expanded aerosol capacity.</summary>
        public const int NanorodMax = 1;
        public const double NanorodLifetimeYears = 10.0;
        /// <summary>Assumption: each expansion of graphene disk capacity adds 10°C. Warming past about +30-35°C is extrapolated beyond the studied range.</summary>
        public const double AerosolExpansionK = 10.0;
        public const int AerosolExpansionMax = 3;
        public const int AerosolMax = NanorodMax + AerosolExpansionMax;

        // Graphene disks from Martian CO2 by electrolysis, CO2 -> C + O2 (Kite et al. 2025; Richardson et al. 2026).
        // One full loft makes 30 L/s of solid graphene; each expansion adds up to the same output.
        public const double GrapheneLitresPerSecond = 30.0;
        public const double GrapheneKgPerM3 = 2200.0;
        public const double CarbonMolarMass = 12.011;
        public const double OxygenMolarMass = 31.998;
        public const double Co2MolarMass = CarbonMolarMass + OxygenMolarMass;
        public const double GrapheneCarbonKgPerYear = GrapheneLitresPerSecond / 1000.0 * GrapheneKgPerM3 * 365.25 * 86400.0;
        public const double GrapheneCo2KgPerYear = GrapheneCarbonKgPerYear * Co2MolarMass / CarbonMolarMass;
        public const double GrapheneO2KgPerYear = GrapheneCarbonKgPerYear * OxygenMolarMass / CarbonMolarMass;
        /// <summary>About 1.97e-4 Pa of CO2 used per full loft per year.</summary>
        public const double GrapheneCo2PaPerYear = GrapheneCo2KgPerYear / KgPerPa;
        /// <summary>About 1.43e-4 Pa of O2 released per full loft per year.</summary>
        public const double GrapheneO2PaPerYear = GrapheneO2KgPerYear / KgPerPa;

        // Allowed temperature follows air pressure, because thicker air keeps daytime water from boiling off (Braude et al. 2026).
        /// <summary>Assumption: −29.5°C up to 1,200 Pa, rising in a straight line to −4.5°C at 10 kPa.</summary>
        public const double AllowedStartC = -29.5;
        public const double AllowedStartPa = 1200.0;
        public const double AllowedFullPa = 10000.0;

        // 1.3 Mirrors
        public const double MirrorK = 0.09;
        public const double MirrorMeltPerYear = 0.011;
        public const double IndustrialMeltPerGwYear = 4e-7;

        // 1.4 Thermal
        public const double Co2GreenhouseK = 40.0;
        public const double ThermalRatePerYear = 0.2;

        // 1.5 CO2
        public const double PolarCo2 = 600.0;
        public const double PolarReleaseYears = 200.0;
        public const double PolarReleaseFloorYears = 100.0;
        public const double PolarExtraFactor = 0.75;
        public const double PolarMinC = -60.0;
        public const double RegolithCo2 = 1000.0;
        public const double RegolithReleaseYears = 500.0;
        public const double RegolithMinC = -50.0;
        public const double CarbonateCo2 = 3600.0;
        public const double BakePaPerKilnYear = 0.0002;

        // 1.6 Escape
        public const double EscapePaPerYear = 2.0e-6;

        // 1.7 Imports
        public const double ImportYears = 30.0;
        public const double CometCo2 = 0.038;
        public const double CometCo = 0.006;
        public const double CometN2 = 0.0006;
        public const double CometWater = 3.5e-5;
        public const double AmmoniaN2 = 0.20;

        // 1.8 Water
        public const double WaterInventory = 34.0;
        public const double CoverPerRootGel = 1.5;
        public const double TriplePointPa = 611.0;
        public const double ArmstrongPa = 6300.0;
        public const double MeltPerYear = 0.1;
        /// <summary>Ice-covered lakes and brines begin to form as Mars nears −30°C.</summary>
        public const double MeltStartC = -33.0;
        public const double MeltFullC = -5.0;
        /// <summary>Assumption: 4% of the water is liquid under ice at −30°C (about 1.7% cover).</summary>
        public const double LakeShare = 0.04;
        /// <summary>Warned as soon as meltwater stands, since the thaw now comes in Age I.</summary>
        public const double FloodWarnCover = 0.1;
        public const double FloodCover = 2.0;
        /// <summary>kg of water in one metre GEL.</summary>
        public const double KgPerGel = AreaM2 * 1000.0;

        // 1.9 Soil
        public const double SoilCleanPerYear = 1.5;
        public const double SoilCleanMinMicrobes = 0.0;
        public const double PerchlorateO2 = 65.0;
        public const double SoilWorksKm2PerYear = 220.0;

        // 1.10 Life
        // Logistic growth rates per year, assuming colony-assisted seeding.
        public const double SeedCover = 0.5;
        public const double MicrobeGrowth = 0.25, MicrobeCap = 70.0;
        public const double DiatomGrowth = 0.20, DiatomCap = 60.0, DiatomMinMicrobes = 5.0;
        public const double LichenGrowth = 0.15, LichenCap = 40.0, LichenMinMicrobes = 10.0;
        /// <summary>Braude et al. 2026, Table S1: lichen needs about 800 Pa of O2.</summary>
        public const double LichenMinO2 = 800.0;
        public const double PlantGrowth = 0.10, PlantCap = 80.0, PlantMinDiatoms = 10.0, PlantMinLichen = 10.0;
        /// <summary>Braude et al. 2026, Table S1: hardy flowering plants need about 2 kPa of O2.</summary>
        public const double PlantMinO2 = 2000.0;
        /// <summary>Warming of about +30 K enables outdoor plants once oxygen allows.</summary>
        public const double PlantMinC = -31.0;
        /// <summary>Braude et al. 2026: crops and forests need about 6 kPa of O2.</summary>
        public const double CropMinO2 = 6000.0;
        /// <summary>Temperature at which camp farmland yields more.</summary>
        public const double CropC = -20.0;

        // Aerogel covers (Wordsworth et al. 2019): local warming only.
        /// <summary>Assumption: each camp's aerogel-covered farms support 2,000 more people.</summary>
        public const double AerogelPopulation = 2000.0;

        // 1.11 Oxygen
        public const double BioO2PerYear = 2.2;
        public const double MicrobeWeight = 0.3, DiatomWeight = 0.5, LichenWeight = 0.2, PlantWeight = 1.0, BiosphereFull = 70.0;
        /// <summary>Net photosynthesis stops near the CO2 compensation point (about 5-10 Pa for C3 plants).</summary>
        public const double Co2CompensationPa = 10.0;
        public const double Co2RecycleFloorPa = 100.0;
        /// <summary>Assumption: life recycles CO2 through the mineral reservoirs so the air thickens, and draws CO2 down gradually between 2 and 9 kPa of O2.</summary>
        public const double Co2DrawdownO2 = 2000.0;
        public const double Co2DrawdownEndO2 = 9000.0;
        /// <summary>Managed ceiling on biological O2 to limit fire risk.</summary>
        public const double BioO2CeilingPa = 11000.0;
        /// <summary>Uncertain electron acceptors, in Pa of O2.</summary>
        public const double IronOxideO2 = 780.0;
        public const double SulfateO2 = 5620.0;

        // Oxygen domes
        public const double DomeFillYears = 2.0;
        public const double DomePopulation = 10000.0;
        public const double DomeAreaM2 = 1e6;
        /// <summary>O2 vented by one filled dome: 26.7 mol/m²/yr over its area.</summary>
        public const double DomeO2PerYear = DomeAreaM2 * 26.7 * 0.032 / KgPerPa;
        public const double WorksO2PerYear = 0.036;
        /// <summary>Metres GEL of water split per pascal of O2 (2 H2O per O2).</summary>
        public const double GelPerO2Pa = KgPerPa * (36.03 / 31.998) / KgPerGel;
        /// <summary>Oxygen Works idle here, a little above the win line, so they don't drain the seas.</summary>
        public const double DefaultO2TargetPa = 10100.0;

        // Goals
        public const double WinO2 = 10000.0;
        public const double WinCo2Max = 1000.0;
        public const double WinTemperature = -5.0;
        public const double WinWater = 5.0;
        public const double WinPlants = 70.0;
        public const double WinSoil = 70.0;
        /// <summary>Age I warms Mars about 30°C, enough for pioneer life.</summary>
        public const double AgeOneTemperature = -31.0;
        /// <summary>Polar CO2 reference pressure, used by optional projects.</summary>
        public const double AgeTwoPressure = 1200.0;
        public const double AgeTwoMicrobes = 20.0;
        public const double AgeTwoDiatoms = 10.0;
        public const double AgeThreeLichen = 10.0;
        public const double AgeThreeSoil = 70.0;
        /// <summary>Version of the Age plan a save was made under.</summary>
        public const int AgePlan = 2;
        public const double AgeFourO2 = 3000.0;
        public const double AgeFourPlants = 50.0;
        public const double RadiationSafePa = 10000.0;
        /// <summary>Past the Armstrong limit body fluids no longer boil, so a light counter-pressure suit with a pressure-breathing oxygen mask replaces the full EVA suit.</summary>
        public const double PressureBreathingPa = ArmstrongPa;
        public const double LightSuitC = -20.0;
        public const double WorkwearC = -10.0;
        public const int GhgFactoryMax = 100;
        public const int GhgBatch = 5;
        public const int OxygenWorksMax = 20;
        /// <summary>Share of an Age's allotted time left when each deadline warning fires.</summary>
        public static readonly double[] DeadlineWarnShares = { 0.30, 0.10, 0.02 };

        /// <summary>Deadlines in years from the start of each Age. Reference path: about 50, 20, 480, 1,090 and 3,180 years; the rest is room for population and setup.</summary>
        public static readonly double[] AgeDeadlineYears = { 200, 200, 1000, 2000, 5500 };

        // 1.12 Build times in years, for the integration stage.
        public const double BuildGhg = 5, BuildRemoteRig = 5, BuildNanorod = 10, BuildMirror = 25, BuildPolar = 5,
            BuildImport = 30, BuildShield = 20, BuildCables = 40, BuildMicrobes = 2, BuildLichen = 3, BuildPlants = 5,
            BuildLevee = 5, BuildHigherGround = 5, BuildBake = 5, BuildPermafrost = 10, BuildSoil = 3, BuildOxygenWorks = 20, BuildSailFleet = 25, BuildDiatoms = 3, BuildDome = 5, BuildAerosol = 10, BuildAerogel = 3;

        /// <summary>Internal integration step. Calls are cut on multiples of this, so short and long calls follow the same path.</summary>
        public const double StepYears = 0.25;

        public static double C3F8Warming(double pa) => pa <= 0 ? 0 : C3F8WarmingAt1Pa * Math.Pow(Math.Min(pa, C3F8CapPa), C3F8Exponent);
        public static double C3F8ForWarming(double k) => k <= 0 ? 0 : Math.Min(C3F8CapPa, Math.Pow(k / C3F8WarmingAt1Pa, 1.0 / C3F8Exponent));
        public static double NanorodWarming(double load) =>
            load <= 0 ? 0 : NanorodFirstK * Math.Min(load, 1.0) + AerosolExpansionK * Math.Clamp(load - 1.0, 0.0, AerosolExpansionMax);
        public static double NanorodLoadFor(double k) =>
            k <= 0 ? 0 : k <= NanorodFirstK ? k / NanorodFirstK : Math.Min(AerosolMax, 1.0 + (k - NanorodFirstK) / AerosolExpansionK);
        public static double AllowedC(double pa) =>
            AllowedStartC + (DefaultThermostatC - AllowedStartC) * Math.Clamp((pa - AllowedStartPa) / (AllowedFullPa - AllowedStartPa), 0.0, 1.0);
        public static double PressureFor(double c) =>
            AllowedStartPa + (AllowedFullPa - AllowedStartPa) * Math.Clamp((c - AllowedStartC) / (DefaultThermostatC - AllowedStartC), 0.0, 1.0);
        /// <summary>McKay &amp; Davis, measured from today's CO2 so the start is exactly -60°C.</summary>
        public static double Co2Warming(double pa) => Co2GreenhouseK * (Math.Sqrt(Math.Max(0, pa) / 1e5) - Math.Sqrt(StartCo2 / 1e5));
        /// <summary>Logistic spread toward cap, starting from the seed cover.</summary>
        public static double Spread(double x, double r, double cap, double dt)
        {
            if (cap <= 0 || x >= cap) return x;
            x = Math.Max(x, Math.Min(SeedCover, cap));
            return cap / (1.0 + (cap / x - 1.0) * Math.Exp(-r * dt));
        }
        public static double LiquidShare(double c)
        {
            if (c <= MeltStartC) return 0;
            if (c < -30.0) return LakeShare * (c - MeltStartC) / (-30.0 - MeltStartC);
            double x = Math.Min(1.0, (c + 30.0) / (MeltFullC + 30.0));
            return LakeShare + (1.0 - LakeShare) * x * x;
        }
        public static double Cover(double gel) => gel <= 0 ? 0 : CoverPerRootGel * Math.Sqrt(gel);
        public static double GelForCover(double cover) { double r = Math.Max(0, cover) / CoverPerRootGel; return r * r; }
        public static double PolarYears(int stations, int mirrors)
        {
            int extra = Math.Max(0, stations - 1) + Math.Max(0, mirrors);
            return Math.Max(PolarReleaseFloorYears, PolarReleaseYears * Math.Pow(PolarExtraFactor, extra));
        }
    }

    /// <summary>What the colony is running on the planet.</summary>
    public struct MainGameRealisticPlanetInputs
    {
        public int GhgFactories;
        public int NanorodLofts;
        public int Mirrors;
        public int MirrorsOnIce;
        public int MeltGw;
        public int PolarStations;
        public int BakeKilns;
        public int CometPrograms;
        public int AmmoniaPrograms;
        public int OxygenWorks;
        public int SoilWorks;
        public bool MicrobesSeeded;
        public bool LichenSeeded;
        public bool PlantsSeeded;
        public bool Shield;
        public int AerosolExpansions;
        public bool DiatomsSeeded;
        public int Domes;
    }

    /// <summary>Saved state of the realistic planet model. version 0 means an older save that must be migrated.</summary>
    [Serializable]
    public class MainGameRealisticPlanetSave
    {
        public int version;
        public double years;
        public double co2, n2, o2, ar;
        public double c3f8Kg;
        public double nanorodLoad;
        public double temperature;
        public double polarLeft, regolithLeft, carbonateLeft;
        public double ice, water;
        public double microbes, lichen, plants, soil;
        public double farmKm2;
        public double cometProgress, ammoniaProgress;
        public double cometsDelivered, ammoniaDelivered;
        public double thermostatC;
        public double o2TargetPa;
        public int oxygenWorks;
        public double sailK;
        public double diatoms;
        public double ironLeft, sulfateLeft;
        /// <summary>Sum of each oxygen dome's fill fraction; whole numbers are filled domes.</summary>
        public double domeFill;
        /// <summary>Calendar year the current Age began; 0 until the Age deadline clock starts.</summary>
        public bool ageClockStarted;
        public int ageStartYear;
        public int ageIndex;
        public int ageWarnMask;
        public int agePlan;
        /// <summary>Years left before each newly built Greenhouse-Gas Factory's 1 GW complex comes online.</summary>
        public System.Collections.Generic.List<double> ghgCommissioning = new();

        public MainGameRealisticPlanetSave Clone()
        {
            var c = (MainGameRealisticPlanetSave)MemberwiseClone();
            c.ghgCommissioning = ghgCommissioning != null ? new System.Collections.Generic.List<double>(ghgCommissioning) : new System.Collections.Generic.List<double>();
            return c;
        }
    }

    /// <summary>HGW-409 stage 4: double-precision Mars climate, air, water and biosphere.</summary>
    public sealed class MainGameRealisticPlanet
    {
        public MainGameRealisticPlanetSave S { get; private set; }

        public MainGameRealisticPlanet() { S = Fresh(); }
        public MainGameRealisticPlanet(MainGameRealisticPlanetSave s) { S = s != null && s.version >= 1 ? Upgrade(s.Clone()) : Fresh(); }

        /// <summary>Brings a version-1 save onto the DeBenedictis model, keeping its gases and cover.</summary>
        static MainGameRealisticPlanetSave Upgrade(MainGameRealisticPlanetSave s)
        {
            if (s.version >= MainGameRealisticPlanetData.SaveVersion) return s;
            s.version = MainGameRealisticPlanetData.SaveVersion;
            s.ironLeft = MainGameRealisticPlanetData.IronOxideO2;
            s.sulfateLeft = MainGameRealisticPlanetData.SulfateO2;
            s.carbonateLeft = Math.Min(s.carbonateLeft, MainGameRealisticPlanetData.CarbonateCo2);
            s.thermostatC = MainGameRealisticPlanetData.DefaultThermostatC;
            s.o2TargetPa = MainGameRealisticPlanetData.DefaultO2TargetPa;
            s.sailK = 0; s.domeFill = 0;
            s.diatoms = s.plants > 0 ? MainGameRealisticPlanetData.PlantMinDiatoms : 0;
            s.ageClockStarted = false;
            s.ageWarnMask = 0;
            return s;
        }

        public static MainGameRealisticPlanetSave Fresh() => new MainGameRealisticPlanetSave
        {
            version = MainGameRealisticPlanetData.SaveVersion,
            agePlan = MainGameRealisticPlanetData.AgePlan,
            co2 = MainGameRealisticPlanetData.StartCo2, n2 = MainGameRealisticPlanetData.StartN2,
            o2 = MainGameRealisticPlanetData.StartO2, ar = MainGameRealisticPlanetData.StartAr,
            temperature = MainGameRealisticPlanetData.BaseTemperature,
            polarLeft = MainGameRealisticPlanetData.PolarCo2, regolithLeft = MainGameRealisticPlanetData.RegolithCo2,
            carbonateLeft = MainGameRealisticPlanetData.CarbonateCo2,
            ironLeft = MainGameRealisticPlanetData.IronOxideO2, sulfateLeft = MainGameRealisticPlanetData.SulfateO2,
            ice = MainGameRealisticPlanetData.WaterInventory,
            thermostatC = MainGameRealisticPlanetData.DefaultThermostatC,
            o2TargetPa = MainGameRealisticPlanetData.DefaultO2TargetPa,
        };

        public MainGameRealisticPlanetSave Capture() => S.Clone();

        public double C3F8Pa => S.c3f8Kg / MainGameRealisticPlanetData.C3F8KgPerPa;
        public double Pressure => S.co2 + S.n2 + S.o2 + S.ar + C3F8Pa;
        public double PressureAtm => Pressure / MainGameRealisticPlanetData.PaPerAtm;
        public double WaterCover => MainGameRealisticPlanetData.Cover(S.water);
        public bool LiquidWaterPossible => S.temperature >= MainGameRealisticPlanetData.MeltStartC && Pressure >= MainGameRealisticPlanetData.TriplePointPa;
        public bool WaterStands => LiquidWaterPossible && S.water > 0;
        public bool CanSeedMicrobes => WaterStands;
        public bool CanSeedLichen => WaterStands && S.microbes >= MainGameRealisticPlanetData.LichenMinMicrobes && S.o2 >= MainGameRealisticPlanetData.LichenMinO2;
        public bool CanSeedDiatoms => WaterStands && S.microbes >= MainGameRealisticPlanetData.DiatomMinMicrobes;
        public int DomesFilled => (int)Math.Floor(S.domeFill + 1e-9);
        /// <summary>O2 still held in the uncertain mineral reservoirs.</summary>
        public double ReservoirO2 => S.carbonateLeft + S.ironLeft + S.sulfateLeft;
        public bool CanSeedPlants => WaterStands && S.temperature >= MainGameRealisticPlanetData.PlantMinC && S.o2 >= MainGameRealisticPlanetData.PlantMinO2 && S.diatoms >= MainGameRealisticPlanetData.PlantMinDiatoms && S.lichen >= MainGameRealisticPlanetData.PlantMinLichen && S.soil > 0;
        public double Biosphere => Math.Min(1.0, (MainGameRealisticPlanetData.MicrobeWeight * S.microbes
            + MainGameRealisticPlanetData.DiatomWeight * S.diatoms + MainGameRealisticPlanetData.LichenWeight * S.lichen + MainGameRealisticPlanetData.PlantWeight * S.plants)
            / MainGameRealisticPlanetData.BiosphereFull);
        public bool Breathable => S.o2 >= MainGameRealisticPlanetData.WinO2 && S.co2 < MainGameRealisticPlanetData.WinCo2Max;
        public bool Won => Breathable && S.temperature >= MainGameRealisticPlanetData.WinTemperature
            && WaterCover >= MainGameRealisticPlanetData.WinWater && S.plants >= MainGameRealisticPlanetData.WinPlants
            && S.soil >= MainGameRealisticPlanetData.WinSoil;

        /// <summary>Warmest climate the current air pressure allows.</summary>
        public double Ceiling => Math.Min(S.thermostatC, MainGameRealisticPlanetData.AllowedC(Pressure));

        public double Equilibrium(int mirrors) => Math.Min(Ceiling, MainGameRealisticPlanetData.BaseTemperature
            + MainGameRealisticPlanetData.C3F8Warming(C3F8Pa)
            + MainGameRealisticPlanetData.NanorodWarming(S.nanorodLoad)
            + MainGameRealisticPlanetData.MirrorK * Math.Max(0, mirrors)
            + MainGameRealisticPlanetData.Co2Warming(S.co2));

        public static int AerosolCapacity(in MainGameRealisticPlanetInputs i) => i.NanorodLofts <= 0 ? 0
            : Math.Clamp(i.NanorodLofts, 0, MainGameRealisticPlanetData.NanorodMax) + Math.Clamp(i.AerosolExpansions, 0, MainGameRealisticPlanetData.AerosolExpansionMax);

        /// <summary>C3F8 the thermostat allows, counting the aerosols at their full capacity.</summary>
        public double C3F8Limit(in MainGameRealisticPlanetInputs i)
        {
            double others = MainGameRealisticPlanetData.BaseTemperature
                + MainGameRealisticPlanetData.NanorodWarming(AerosolCapacity(i))
                + MainGameRealisticPlanetData.MirrorK * Math.Max(0, i.Mirrors)
                + MainGameRealisticPlanetData.Co2Warming(S.co2);
            return MainGameRealisticPlanetData.C3F8ForWarming(Ceiling - others);
        }

        public void Advance(double years, in MainGameRealisticPlanetInputs inputs)
        {
            if (!(years > 0) || double.IsInfinity(years)) return;
            double end = S.years + years;
            double q = MainGameRealisticPlanetData.StepYears;
            while (S.years < end)
            {
                double next = (Math.Floor(S.years / q + 1e-9) + 1) * q;
                if (next > end) next = end;
                double dt = next - S.years;
                if (dt <= 0) break;
                Step(dt, inputs);
                S.years = next;
            }
        }

        void Step(double dt, in MainGameRealisticPlanetInputs i)
        {
            var s = S;
            int mirrors = Math.Max(0, i.Mirrors);
            double t0 = s.temperature;

            // C3F8 stock under the thermostat.
            if (i.GhgFactories > 0)
            {
                double limitKg = C3F8Limit(i) * MainGameRealisticPlanetData.C3F8KgPerPa;
                if (s.c3f8Kg < limitKg)
                    s.c3f8Kg = Math.Min(limitKg, s.c3f8Kg + i.GhgFactories * MainGameRealisticPlanetData.C3F8KgPerFactoryYear * dt);
            }

            // Graphene disk loading.
            // Aerosols are released only as far as the air pressure allows.
            double baseT = MainGameRealisticPlanetData.BaseTemperature + MainGameRealisticPlanetData.C3F8Warming(C3F8Pa)
                + MainGameRealisticPlanetData.MirrorK * mirrors + MainGameRealisticPlanetData.Co2Warming(s.co2);
            double lofts = Math.Min(AerosolCapacity(i), MainGameRealisticPlanetData.NanorodLoadFor(Ceiling - baseT + 0.25));
            double previousLoad = s.nanorodLoad;
            s.nanorodLoad = lofts + (s.nanorodLoad - lofts) * Math.Exp(-dt / MainGameRealisticPlanetData.NanorodLifetimeYears);

            // CO2 release.
            if (i.PolarStations > 0 && s.polarLeft > 0 && t0 > MainGameRealisticPlanetData.PolarMinC)
            {
                double r = Math.Min(s.polarLeft, MainGameRealisticPlanetData.PolarCo2 / MainGameRealisticPlanetData.PolarYears(i.PolarStations, mirrors) * dt);
                s.polarLeft -= r; s.co2 += r;
            }
            if (s.regolithLeft > 0 && t0 >= MainGameRealisticPlanetData.RegolithMinC)
            {
                double r = Math.Min(s.regolithLeft, MainGameRealisticPlanetData.RegolithCo2 / MainGameRealisticPlanetData.RegolithReleaseYears * dt);
                s.regolithLeft -= r; s.co2 += r;
            }
            if (i.BakeKilns > 0 && s.carbonateLeft > 0)
            {
                double r = Math.Min(s.carbonateLeft, i.BakeKilns * MainGameRealisticPlanetData.BakePaPerKilnYear * dt);
                s.carbonateLeft -= r; s.co2 += r;
            }

            // Imports: each program delivers one body every 30 years.
            if (i.CometPrograms > 0)
            {
                s.cometProgress += i.CometPrograms * dt / MainGameRealisticPlanetData.ImportYears;
                double n = Math.Floor(s.cometProgress + 1e-9);
                if (n > 0)
                {
                    s.cometProgress -= n; s.cometsDelivered += n;
                    // Comet CO oxidises to CO2 within years.
                    s.co2 += n * (MainGameRealisticPlanetData.CometCo2 + MainGameRealisticPlanetData.CometCo);
                    s.n2 += n * MainGameRealisticPlanetData.CometN2;
                    if (LiquidWaterPossible) s.water += n * MainGameRealisticPlanetData.CometWater;
                    else s.ice += n * MainGameRealisticPlanetData.CometWater;
                }
            }
            if (i.AmmoniaPrograms > 0)
            {
                s.ammoniaProgress += i.AmmoniaPrograms * dt / MainGameRealisticPlanetData.ImportYears;
                double n = Math.Floor(s.ammoniaProgress + 1e-9);
                if (n > 0)
                {
                    s.ammoniaProgress -= n; s.ammoniaDelivered += n;
                    s.n2 += n * MainGameRealisticPlanetData.AmmoniaN2;
                }
            }

            // Graphene production: CO2 -> C + O2, in proportion to the aerosol output the air allows.
            // Runs before the dry-planet return, because the first warming happens before meltwater stands.
            if (lofts > 0)
            {
                double wantedCo2 = lofts * MainGameRealisticPlanetData.GrapheneCo2PaPerYear * dt;
                double availableCo2 = Math.Max(0, s.co2 - MainGameRealisticPlanetData.Co2CompensationPa);
                double usedCo2 = Math.Min(wantedCo2, availableCo2);
                s.co2 -= usedCo2;
                s.o2 += usedCo2 * (MainGameRealisticPlanetData.OxygenMolarMass / MainGameRealisticPlanetData.Co2MolarMass);
                if (usedCo2 < wantedCo2)
                {
                    double limited = lofts * (usedCo2 / wantedCo2);
                    s.nanorodLoad = limited + (previousLoad - limited) * Math.Exp(-dt / MainGameRealisticPlanetData.NanorodLifetimeYears);
                }
            }

            // Escape to space, shared by the gases in proportion.
            double bulk = s.co2 + s.n2 + s.o2 + s.ar;
            if (bulk > 0)
            {
                double keep = Math.Max(0, 1 - MainGameRealisticPlanetData.EscapePaPerYear * dt / bulk);
                s.co2 *= keep; s.n2 *= keep; s.o2 *= keep; s.ar *= keep;
            }

            s.sailK = 0;

            // Thermal response.
            double eq = Equilibrium(mirrors);
            s.temperature = eq + (s.temperature - eq) * Math.Exp(-MainGameRealisticPlanetData.ThermalRatePerYear * dt);

            // Water.
            if (LiquidWaterPossible)
            {
                double rate = MainGameRealisticPlanetData.MeltPerYear
                    + Math.Clamp(i.MirrorsOnIce, 0, mirrors) * MainGameRealisticPlanetData.MirrorMeltPerYear
                    + Math.Max(0, i.MeltGw) * MainGameRealisticPlanetData.IndustrialMeltPerGwYear;
                double want = MainGameRealisticPlanetData.LiquidShare(s.temperature) * (s.ice + s.water);
                if (s.water < want)
                {
                    double m = Math.Min(Math.Min(s.ice, want - s.water), rate * dt);
                    s.ice -= m; s.water += m;
                }
                else if (s.water > want)
                {
                    double f = Math.Min(s.water - want, MainGameRealisticPlanetData.MeltPerYear * dt);
                    s.water -= f; s.ice += f;
                }
            }
            else if (s.water > 0)
            {
                double f = Math.Min(s.water, MainGameRealisticPlanetData.MeltPerYear * dt);
                s.water -= f; s.ice += f;
            }

            if (i.SoilWorks > 0) s.farmKm2 += i.SoilWorks * MainGameRealisticPlanetData.SoilWorksKm2PerYear * dt;

            if (!WaterStands) return;

            // Oxygen Works.
            int works = Math.Max(0, i.OxygenWorks);
            if (works > 0 && s.o2 < s.o2TargetPa)
            {
                double made = Math.Min(works * MainGameRealisticPlanetData.WorksO2PerYear * dt, s.o2TargetPa - s.o2);
                made = Math.Min(made, s.water / MainGameRealisticPlanetData.GelPerO2Pa);
                s.o2 += made;
                s.water = Math.Max(0, s.water - made * MainGameRealisticPlanetData.GelPerO2Pa);
                if (s.water <= 0) return;
            }

            // Oxygen domes fill in parallel.
            int domes = Math.Max(0, i.Domes);
            if (domes > 0 && i.MicrobesSeeded)
            {
                int open = domes - DomesFilled;
                if (open > 0) s.domeFill = Math.Min(domes, s.domeFill + open * dt / MainGameRealisticPlanetData.DomeFillYears);
                s.o2 += DomesFilled * MainGameRealisticPlanetData.DomeO2PerYear * dt;
            }

            // Biosphere. Oxygen is made at the cover held during the step (midpoint).
            double bio0 = Biosphere;
            double mic0 = s.microbes;
            if (i.MicrobesSeeded) s.microbes = MainGameRealisticPlanetData.Spread(s.microbes, MainGameRealisticPlanetData.MicrobeGrowth, MainGameRealisticPlanetData.MicrobeCap, dt);
            if (i.DiatomsSeeded && s.microbes >= MainGameRealisticPlanetData.DiatomMinMicrobes) s.diatoms = MainGameRealisticPlanetData.Spread(s.diatoms, MainGameRealisticPlanetData.DiatomGrowth, MainGameRealisticPlanetData.DiatomCap, dt);
            if (i.LichenSeeded && s.microbes >= MainGameRealisticPlanetData.LichenMinMicrobes) s.lichen = MainGameRealisticPlanetData.Spread(s.lichen, MainGameRealisticPlanetData.LichenGrowth, MainGameRealisticPlanetData.LichenCap, dt);

            double micMid = 0.5 * (mic0 + s.microbes);
            if (micMid > MainGameRealisticPlanetData.SoilCleanMinMicrobes && s.soil < 100)
            {
                double c = Math.Min(100 - s.soil, MainGameRealisticPlanetData.SoilCleanPerYear * (micMid / MainGameRealisticPlanetData.MicrobeCap) * dt);
                s.soil += c;
                s.o2 += c / 100.0 * MainGameRealisticPlanetData.PerchlorateO2;
            }

            if (i.PlantsSeeded && s.temperature >= MainGameRealisticPlanetData.PlantMinC && s.diatoms >= MainGameRealisticPlanetData.PlantMinDiatoms)
                s.plants = MainGameRealisticPlanetData.Spread(s.plants, MainGameRealisticPlanetData.PlantGrowth, Math.Min(MainGameRealisticPlanetData.PlantCap, s.soil), dt);

            double bio = 0.5 * (bio0 + Biosphere);
            double bioMade = Math.Min(MainGameRealisticPlanetData.BioO2PerYear * bio * dt, MainGameRealisticPlanetData.BioO2CeilingPa - s.o2);
            if (bioMade > 0) DrawBioO2(bioMade);
        }

        /// <summary>Biological O2 from CO2, carbonates, iron oxides and sulfates, in that order.</summary>
        void DrawBioO2(double want)
        {
            var s = S;
            double gel = MainGameRealisticPlanetData.GelPerO2Pa;
            double FromCarbon(ref double pool, double floor)
            {
                double x = Math.Min(want, Math.Max(0, pool - floor));
                x = Math.Min(x, s.water / gel);
                if (x <= 0) return 0;
                pool -= x; s.o2 += x; want -= x;
                s.water = Math.Max(0, s.water - x * gel);
                return x;
            }
            void FromMineral(ref double pool)
            {
                double x = Math.Min(want, Math.Max(0, pool));
                if (x <= 0) return;
                pool -= x; s.o2 += x; want -= x;
            }
            double floor = MainGameRealisticPlanetData.Co2RecycleFloorPa;
            if (ReservoirO2 > 0)
            {
                double left = Math.Clamp((MainGameRealisticPlanetData.Co2DrawdownEndO2 - s.o2) / (MainGameRealisticPlanetData.Co2DrawdownEndO2 - MainGameRealisticPlanetData.Co2DrawdownO2), 0.0, 1.0);
                floor += left * (MainGameRealisticPlanetData.StartCo2 + MainGameRealisticPlanetData.PolarCo2 + MainGameRealisticPlanetData.RegolithCo2 - floor);
            }
            FromCarbon(ref s.co2, floor);
            if (want > 0) FromCarbon(ref s.carbonateLeft, 0);
            if (want > 0) FromMineral(ref s.ironLeft);
            if (want > 0) FromMineral(ref s.sulfateLeft);
            if (want > 0 && s.carbonateLeft <= 0 && s.ironLeft <= 0 && s.sulfateLeft <= 0)
                FromCarbon(ref s.co2, MainGameRealisticPlanetData.Co2CompensationPa);
        }

        /// <summary>
        /// Builds a realistic state from an older save's meters. Progress toward each old win line is carried over
        /// as the same share of the new one, within what Mars actually holds.
        /// </summary>
        public static MainGameRealisticPlanet Migrate(double oldAtm, double oldTemp, double oldWater, double oldO2Percent,
            double oldPlants, double oldSoil, int lofts, int mirrors, bool microbes, bool lichen)
        {
            var p = new MainGameRealisticPlanet();
            var s = p.S;
            static double Share(double v, double a, double b) => double.IsNaN(v) ? 0 : Math.Clamp((v - a) / (b - a), 0, 1);

            double air = Share(oldAtm, 0.006, 1.0) * (MainGameRealisticPlanetData.PolarCo2 + MainGameRealisticPlanetData.RegolithCo2);
            double polar = Math.Min(air, s.polarLeft);
            s.polarLeft -= polar; s.co2 += polar;
            double reg = air - polar;
            s.regolithLeft -= reg; s.co2 += reg;

            double temp = double.IsNaN(oldTemp) ? MainGameRealisticPlanetData.BaseTemperature
                : Math.Clamp(oldTemp, MainGameRealisticPlanetData.BaseTemperature, MainGameRealisticPlanetData.DefaultThermostatC);
            s.temperature = temp;
            s.nanorodLoad = Math.Clamp(lofts, 0, MainGameRealisticPlanetData.NanorodMax);
            temp = Math.Min(temp, p.Ceiling);
            double rest = temp - p.Equilibrium(mirrors);
            s.c3f8Kg = MainGameRealisticPlanetData.C3F8ForWarming(rest) * MainGameRealisticPlanetData.C3F8KgPerPa;
            s.temperature = Math.Min(temp, p.Equilibrium(mirrors));

            if (p.LiquidWaterPossible)
            {
                double gel = MainGameRealisticPlanetData.GelForCover(Share(oldWater, 0, 40) * MainGameRealisticPlanetData.WinWater);
                s.water = Math.Min(gel, s.ice); s.ice -= s.water;
            }
            if (p.WaterStands)
            {
                double o2 = Share(oldO2Percent, 0.16, 16) * (MainGameRealisticPlanetData.WinO2 - MainGameRealisticPlanetData.StartO2);
                double fromBio = Math.Min(o2, Math.Max(0, s.co2 - 0.5 * MainGameRealisticPlanetData.WinCo2Max));
                s.co2 -= fromBio;
                double fromWorks = o2 - fromBio;
                double used = fromWorks * MainGameRealisticPlanetData.GelPerO2Pa;
                double fromIce = Math.Min(used, s.ice);
                s.ice -= fromIce;
                s.water = Math.Max(0, s.water - (used - fromIce));
                s.o2 += o2;
                if (microbes)
                {
                    s.soil = Math.Clamp(oldSoil, 0, 100);
                    s.plants = s.o2 >= MainGameRealisticPlanetData.PlantMinO2 ? Math.Clamp(oldPlants, 0, Math.Min(s.soil, MainGameRealisticPlanetData.PlantCap)) : 0;
                    s.microbes = Math.Min(MainGameRealisticPlanetData.MicrobeCap, Math.Max(s.soil > 0 ? MainGameRealisticPlanetData.LichenMinMicrobes + s.soil : 1, 1));
                    if (s.plants > 0) s.diatoms = Math.Max(MainGameRealisticPlanetData.PlantMinDiatoms, Math.Min(MainGameRealisticPlanetData.DiatomCap, s.plants));
                    if (lichen) s.lichen = Math.Min(MainGameRealisticPlanetData.LichenCap, s.microbes * 0.4);
                }
            }
            return p;
        }
    }
}
