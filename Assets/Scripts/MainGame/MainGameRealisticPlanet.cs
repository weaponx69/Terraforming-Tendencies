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

        public const int SaveVersion = 1;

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
        /// <summary>Thermostat setpoint. Half a degree above the win line so the 5-year approach actually crosses 15°C.</summary>
        public const double DefaultThermostatC = 15.5;

        // 1.2 Nanorods
        public const double NanorodFirstK = 30.0;
        public const double NanorodSecondK = 8.0;
        public const int NanorodMax = 2;
        public const double NanorodLifetimeYears = 10.0;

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
        public const double PolarMinC = -55.0;
        public const double RegolithCo2 = 1000.0;
        public const double RegolithReleaseYears = 500.0;
        public const double RegolithMinC = -50.0;
        public const double CarbonateCo2 = 5000.0;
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
        public const double FloodWarnCover = 1.0;
        public const double FloodCover = 2.0;
        /// <summary>kg of water in one metre GEL.</summary>
        public const double KgPerGel = AreaM2 * 1000.0;

        // 1.9 Soil
        public const double SoilCleanPerYear = 0.04;
        public const double SoilCleanMinMicrobes = 20.0;
        public const double PerchlorateO2 = 5.0;
        public const double SoilWorksKm2PerYear = 220.0;

        // 1.10 Life
        public const double MicrobePerYear = 0.05, MicrobeCap = 70.0;
        public const double LichenPerYear = 0.02, LichenCap = 40.0;
        public const double PlantPerYear = 0.01;
        public const double PlantMinO2 = 100.0;
        /// <summary>Existing plant-safe line, which the spec's reference timeline assumes; about the start of the temperate growing season.</summary>
        public const double PlantMinC = 5.0;

        // 1.11 Oxygen
        public const double BioO2PerYear = 0.2;
        public const double MicrobeWeight = 0.3, LichenWeight = 0.2, PlantWeight = 1.0, BiosphereFull = 70.0;
        /// <summary>Net photosynthesis stops near the CO2 compensation point (about 5-10 Pa for C3 plants).</summary>
        public const double Co2CompensationPa = 10.0;
        public const double WorksO2PerYear = 0.036;
        /// <summary>Metres GEL of water split per pascal of O2 (2 H2O per O2).</summary>
        public const double GelPerO2Pa = KgPerPa * (36.03 / 31.998) / KgPerGel;
        /// <summary>Oxygen Works idle here, a little above the win line, so they don't drain the seas.</summary>
        public const double DefaultO2TargetPa = 13100.0;

        // Goals
        public const double WinO2 = 13000.0;
        public const double WinCo2Max = 1000.0;
        public const double WinTemperature = 15.0;
        public const double WinWater = 8.0;
        public const double WinPlants = 70.0;
        public const double WinSoil = 70.0;
        public const double AgeOneTemperature = -50.0;
        public const double AgeTwoPressure = 1200.0;
        public const double AgeThreeWater = 5.0;
        public const double AgeFourO2 = 2000.0;
        public const double RadiationSafePa = 0.1 * PaPerAtm;
        /// <summary>Past the Armstrong limit body fluids no longer boil, so a light counter-pressure suit with a pressure-breathing oxygen mask replaces the full EVA suit.</summary>
        public const double PressureBreathingPa = ArmstrongPa;
        public const int GhgFactoryMax = 20;
        public const int OxygenWorksMax = 20;
        /// <summary>Share of an Age's allotted time left when each deadline warning fires.</summary>
        public static readonly double[] DeadlineWarnShares = { 0.30, 0.10, 0.02 };

        /// <summary>Deadlines in years from the start of each Age (about 50% over the reference durations).</summary>
        public static readonly double[] AgeDeadlineYears = { 11000, 1500, 11500, 2500, 38000 };

        // 1.12 Build times in years, for the integration stage.
        public const double BuildGhg = 5, BuildRemoteRig = 5, BuildNanorod = 10, BuildMirror = 25, BuildPolar = 5,
            BuildImport = 30, BuildShield = 20, BuildCables = 40, BuildMicrobes = 2, BuildLichen = 3, BuildPlants = 5,
            BuildLevee = 5, BuildHigherGround = 5, BuildBake = 5, BuildPermafrost = 10, BuildSoil = 3, BuildOxygenWorks = 20;

        /// <summary>Internal integration step. Calls are cut on multiples of this, so short and long calls follow the same path.</summary>
        public const double StepYears = 0.25;

        public static double C3F8Warming(double pa) => pa <= 0 ? 0 : C3F8WarmingAt1Pa * Math.Pow(Math.Min(pa, C3F8CapPa), C3F8Exponent);
        public static double C3F8ForWarming(double k) => k <= 0 ? 0 : Math.Min(C3F8CapPa, Math.Pow(k / C3F8WarmingAt1Pa, 1.0 / C3F8Exponent));
        public static double NanorodWarming(double load) =>
            load <= 0 ? 0 : NanorodFirstK * Math.Min(load, 1.0) + NanorodSecondK * Math.Clamp(load - 1.0, 0.0, 1.0);
        /// <summary>McKay &amp; Davis, measured from today's CO2 so the start is exactly -60°C.</summary>
        public static double Co2Warming(double pa) => Co2GreenhouseK * (Math.Sqrt(Math.Max(0, pa) / 1e5) - Math.Sqrt(StartCo2 / 1e5));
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
        /// <summary>Calendar year the current Age began; 0 until the Age deadline clock starts.</summary>
        public bool ageClockStarted;
        public int ageStartYear;
        public int ageIndex;
        public int ageWarnMask;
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
        public MainGameRealisticPlanet(MainGameRealisticPlanetSave s) { S = s != null && s.version >= MainGameRealisticPlanetData.SaveVersion ? s.Clone() : Fresh(); }

        public static MainGameRealisticPlanetSave Fresh() => new MainGameRealisticPlanetSave
        {
            version = MainGameRealisticPlanetData.SaveVersion,
            co2 = MainGameRealisticPlanetData.StartCo2, n2 = MainGameRealisticPlanetData.StartN2,
            o2 = MainGameRealisticPlanetData.StartO2, ar = MainGameRealisticPlanetData.StartAr,
            temperature = MainGameRealisticPlanetData.BaseTemperature,
            polarLeft = MainGameRealisticPlanetData.PolarCo2, regolithLeft = MainGameRealisticPlanetData.RegolithCo2,
            carbonateLeft = MainGameRealisticPlanetData.CarbonateCo2,
            ice = MainGameRealisticPlanetData.WaterInventory,
            thermostatC = MainGameRealisticPlanetData.DefaultThermostatC,
            o2TargetPa = MainGameRealisticPlanetData.DefaultO2TargetPa,
        };

        public MainGameRealisticPlanetSave Capture() => S.Clone();

        public double C3F8Pa => S.c3f8Kg / MainGameRealisticPlanetData.C3F8KgPerPa;
        public double Pressure => S.co2 + S.n2 + S.o2 + S.ar + C3F8Pa;
        public double PressureAtm => Pressure / MainGameRealisticPlanetData.PaPerAtm;
        public double WaterCover => MainGameRealisticPlanetData.Cover(S.water);
        public bool LiquidWaterPossible => S.temperature >= 0 && Pressure >= MainGameRealisticPlanetData.TriplePointPa;
        public bool WaterStands => LiquidWaterPossible && S.water > 0;
        public bool CanSeedMicrobes => WaterStands;
        public bool CanSeedLichen => WaterStands && S.microbes > 0;
        public bool CanSeedPlants => WaterStands && S.temperature >= MainGameRealisticPlanetData.PlantMinC && S.o2 >= MainGameRealisticPlanetData.PlantMinO2 && S.soil > 0;
        public double Biosphere => Math.Min(1.0, (MainGameRealisticPlanetData.MicrobeWeight * S.microbes
            + MainGameRealisticPlanetData.LichenWeight * S.lichen + MainGameRealisticPlanetData.PlantWeight * S.plants)
            / MainGameRealisticPlanetData.BiosphereFull);
        public bool Breathable => S.o2 >= MainGameRealisticPlanetData.WinO2 && S.co2 < MainGameRealisticPlanetData.WinCo2Max;
        public bool Won => Breathable && S.temperature >= MainGameRealisticPlanetData.WinTemperature
            && WaterCover >= MainGameRealisticPlanetData.WinWater && S.plants >= MainGameRealisticPlanetData.WinPlants
            && S.soil >= MainGameRealisticPlanetData.WinSoil;

        public double Equilibrium(int mirrors) => MainGameRealisticPlanetData.BaseTemperature
            + MainGameRealisticPlanetData.C3F8Warming(C3F8Pa)
            + MainGameRealisticPlanetData.NanorodWarming(S.nanorodLoad)
            + MainGameRealisticPlanetData.MirrorK * Math.Max(0, mirrors)
            + MainGameRealisticPlanetData.Co2Warming(S.co2);

        /// <summary>C3F8 the thermostat allows, counting the lofts at their settled loading.</summary>
        public double C3F8Limit(in MainGameRealisticPlanetInputs i)
        {
            double others = MainGameRealisticPlanetData.BaseTemperature
                + MainGameRealisticPlanetData.NanorodWarming(Math.Clamp(i.NanorodLofts, 0, MainGameRealisticPlanetData.NanorodMax))
                + MainGameRealisticPlanetData.MirrorK * Math.Max(0, i.Mirrors)
                + MainGameRealisticPlanetData.Co2Warming(S.co2);
            return MainGameRealisticPlanetData.C3F8ForWarming(S.thermostatC - others);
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

            // Nanorod loading.
            double lofts = Math.Clamp(i.NanorodLofts, 0, MainGameRealisticPlanetData.NanorodMax);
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

            // Escape to space, shared by the gases in proportion.
            double bulk = s.co2 + s.n2 + s.o2 + s.ar;
            if (bulk > 0)
            {
                double keep = Math.Max(0, 1 - MainGameRealisticPlanetData.EscapePaPerYear * dt / bulk);
                s.co2 *= keep; s.n2 *= keep; s.o2 *= keep; s.ar *= keep;
            }

            // Thermal response.
            double eq = Equilibrium(mirrors);
            s.temperature = eq + (s.temperature - eq) * Math.Exp(-MainGameRealisticPlanetData.ThermalRatePerYear * dt);

            // Water.
            if (LiquidWaterPossible)
            {
                double rate = MainGameRealisticPlanetData.MeltPerYear
                    + Math.Clamp(i.MirrorsOnIce, 0, mirrors) * MainGameRealisticPlanetData.MirrorMeltPerYear
                    + Math.Max(0, i.MeltGw) * MainGameRealisticPlanetData.IndustrialMeltPerGwYear;
                double m = Math.Min(s.ice, rate * dt);
                s.ice -= m; s.water += m;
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

            // Biosphere. Oxygen is made at the cover held during the step (midpoint).
            double bio0 = Biosphere;
            double mic0 = s.microbes;
            if (i.MicrobesSeeded) s.microbes = Math.Min(MainGameRealisticPlanetData.MicrobeCap, s.microbes + MainGameRealisticPlanetData.MicrobePerYear * dt);
            if (i.LichenSeeded && s.microbes > 0) s.lichen = Math.Min(MainGameRealisticPlanetData.LichenCap, s.lichen + MainGameRealisticPlanetData.LichenPerYear * dt);

            double micMid = 0.5 * (mic0 + s.microbes);
            if (micMid >= MainGameRealisticPlanetData.SoilCleanMinMicrobes && s.soil < 100)
            {
                double c = Math.Min(100 - s.soil, MainGameRealisticPlanetData.SoilCleanPerYear * (micMid / MainGameRealisticPlanetData.MicrobeCap) * dt);
                s.soil += c;
                s.o2 += c / 100.0 * MainGameRealisticPlanetData.PerchlorateO2;
            }

            if (i.PlantsSeeded && s.temperature >= MainGameRealisticPlanetData.PlantMinC && s.o2 >= MainGameRealisticPlanetData.PlantMinO2 && s.plants < s.soil)
                s.plants = Math.Min(s.soil, s.plants + MainGameRealisticPlanetData.PlantPerYear * dt);

            double bio = 0.5 * (bio0 + Biosphere);
            double spare = s.co2 - MainGameRealisticPlanetData.Co2CompensationPa;
            if (bio > 0 && spare > 0)
            {
                double x = Math.Min(spare, MainGameRealisticPlanetData.BioO2PerYear * bio * dt);
                s.co2 -= x; s.o2 += x;
            }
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
                    s.plants = s.o2 >= MainGameRealisticPlanetData.PlantMinO2 ? Math.Clamp(oldPlants, 0, s.soil) : 0;
                    s.microbes = Math.Min(MainGameRealisticPlanetData.MicrobeCap,
                        Math.Max(s.soil > 0 ? MainGameRealisticPlanetData.SoilCleanMinMicrobes + s.soil / MainGameRealisticPlanetData.SoilCleanPerYear * MainGameRealisticPlanetData.MicrobePerYear : 1, 1));
                    if (lichen) s.lichen = Math.Min(MainGameRealisticPlanetData.LichenCap, s.microbes * 0.4);
                }
            }
            return p;
        }
    }
}
