using System;
using System.Collections.Generic;
using UnityEngine;
using RD = GameDevTV.RTS.MainGame.MainGameRealisticPlanetData;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>HGW-409: projects and goal ladder of the DeBenedictis realistic planet model.</summary>
    public static class MainGameRealisticWorks
    {
        static MainGameWorksData.ProjectDef[] projects;
        public static MainGameWorksData.ProjectDef[] Projects => projects ??= BuildProjects();

        static MainGameWorksData.ProjectDef[] BuildProjects()
        {
            var old = MainGameWorksData.LegacyProjects;
            var list = new MainGameWorksData.ProjectDef[(int)MainGamePlanetProject.AerogelCover + 1];
            void P(MainGamePlanetProject p, double years, string effect, string tag, string meters, int max = -1, string name = null)
            {
                var o = old[(int)p];
                list[(int)p] = new MainGameWorksData.ProjectDef
                {
                    Name = name ?? o.Name, Cost = o.Cost, Shifts = o.Shifts, Max = max >= 0 ? max : o.Max,
                    DurationYears = (float)years, Effect = effect, Tag = tag, Meters = meters
                };
            }
            void N(MainGamePlanetProject p, string name, int cost, double years, int shifts, int max, string effect, string tag, string meters) =>
                list[(int)p] = new MainGameWorksData.ProjectDef { Name = name, Cost = cost, DurationYears = (float)years, Shifts = shifts, Max = max, Effect = effect, Tag = tag, Meters = meters };

            P(MainGamePlanetProject.GreenhouseFactory, RD.BuildGhg, "Optional, slow warming: 1 Mt of C3F8 a year each. Mars has too little fluorine to warm the whole planet this way", "+heat", "T", RD.GhgFactoryMax);
            P(MainGamePlanetProject.NanorodLoft, RD.BuildNanorod, "Releases 30 L/s of graphene disks made by electrolysis of CO2 from Martian air, without mining regolith: about +30°C over roughly 30 years. Blocks some UV and releases a little O2 (0.00014 Pa a year)", "+heat", "T", RD.NanorodMax);
            P(MainGamePlanetProject.OrbitalMirror, RD.BuildMirror, "125 km mirror: speeds polar CO2 release, then melts ice (0.011 m a year); +0.09°C overall", "speeds CO2, melts ice", "PW");
            P(MainGamePlanetProject.PolarRelease, RD.BuildPolar, "Releases the 600 Pa of CO2 frozen at the pole over about 200 years", "+air", "P");
            P(MainGamePlanetProject.CometImport, RD.BuildImport, "Standing program: one 10 Gt comet every 30 years (+0.04 Pa CO2 and a little water each)", "+air, +water", "PW", 0, "Comet import program");
            P(MainGamePlanetProject.MagneticShield, RD.BuildShield, "Optional 1-2 T shield that halves cosmic-ray sickness", "less radiation", "X");
            P(MainGamePlanetProject.SeedMicrobes, RD.BuildMicrobes, "Engineered microbes take hold in ice-covered lakes, spread over decades and clean perchlorate from the soil", "+O2, cleans soil", "OS", 1, "Pioneer microbes");
            P(MainGamePlanetProject.SeedLichen, RD.BuildLichen, "Lichen and moss spread once oxygen reaches 800 Pa and prepare the ground for plants", "+O2", "O", 1, "Seed lichen and moss");
            P(MainGamePlanetProject.SeedPlants, RD.BuildPlants, "Hardy plants follow lichen and moss at 2 kPa of O2, green the clean soil and build most of the oxygen", "+plants, +O2", "CO", 1, "Seed hardy plants");
            P(MainGamePlanetProject.LowlandLevee, RD.BuildLevee, "Protects the Hellas camp when seas form", old[(int)MainGamePlanetProject.LowlandLevee].Tag, "X");
            P(MainGamePlanetProject.HigherGround, RD.BuildHigherGround, old[(int)MainGamePlanetProject.HigherGround].Effect.Replace("5°C", "−20°C"), old[(int)MainGamePlanetProject.HigherGround].Tag, "X");
            P(MainGamePlanetProject.BakeSoilCo2, RD.BuildBake, "1 GW kiln baking 7.8 Mt of CO2 a year out of rock: only 0.0002 Pa a year", "+trace air", "P");
            P(MainGamePlanetProject.EquatorialCables, RD.BuildCables, "Equatorial magnetic field (instead of the L1 shield) that halves cosmic-ray sickness", "less radiation", "X");
            P(MainGamePlanetProject.PermafrostDistribution, RD.BuildPermafrost, "1 GW melt network for local water; adds only a trace to the seas", "local water", "W");
            P(MainGamePlanetProject.SoilTreatment, RD.BuildSoil, "Cleans 220 km² of farmland a year so Outdoor Farms can grow here", "local farmland", "X");
            N(MainGamePlanetProject.OxygenWorks, "Oxygen Works", 60, RD.BuildOxygenWorks, 4, RD.OxygenWorksMax,
                "Helps through the slow early stretch: 1 TW electrolysis complex splitting water into 0.036 Pa of O2 a year; idles at 10.1 kPa", "+O2", "O");
            N(MainGamePlanetProject.SolarSailFleet, "Solar-sail fleet", 80, RD.BuildSailFleet, 5, 1,
                "Retired", "", "X");
            N(MainGamePlanetProject.SeedDiatoms, "Seed diatoms", 20, RD.BuildDiatoms, 2, 1,
                "Algae spread through the ice-covered lakes once microbes cover 5%; they make oxygen", "+O2", "O");
            N(MainGamePlanetProject.OxygenDome, "Oxygen dome", 40, RD.BuildDome, 3, 0,
                "A 100-m dome fills with breathable oxygen in 2 years and houses 10,000 more people (1 per founded camp)", "+housing", "X");
            N(MainGamePlanetProject.GhgExpansion, "Expand GHG factories", MainGameData.GhgFactoryMineralCost * RD.GhgBatch, RD.BuildGhg, 3, 0,
                $"Adds {RD.GhgBatch} more factory units to an existing Greenhouse-Gas Factory or Remote Warming Rig, 1 Mt of C3F8 a year each", "+heat", "T");
            N(MainGamePlanetProject.AerosolExpansion, "Expand aerosol capacity", 50, RD.BuildAerosol, 4, RD.AerosolExpansionMax,
                "More graphene disks made from CO2 in Martian air, up to +10°C each, with a little more O2. Released gradually as thicker air allows, up to −5°C (assumed beyond +30°C)", "+heat", "T");
            N(MainGamePlanetProject.AerogelCover, "Aerogel cover", 25, RD.BuildAerogel, 2, 0,
                "A 2-3 cm silica aerogel layer keeps local farmland above freezing. Opens Outdoor Farms early and supports 2,000 more people (1 per camp, no global warming)", "local farms", "X");
            return list;
        }

        static MainGameWorksData.GoalDef G(string key, char meter, float target, string title, string narration) =>
            new MainGameWorksData.GoalDef { Key = key, Meter = meter, Target = target, Title = title, Narration = narration };

        /// <summary>Oxygen targets are kPa, matching the PlanetOxygen view. B is microbes, D diatoms, H filled domes.</summary>
        public static readonly MainGameWorksData.GoalDef[] Goals =
        {
            G("thaw", 'T', (float)RD.MeltStartC, "First meltwater", "Meltwater stands in ice-covered lakes and brines. Camp ground is soft now; pile foundations from a building's menu."),
            G("warming", 'T', (float)RD.AgeOneTemperature, "Mars warmed about 30°C", "Graphene disks made from CO2 in the air have warmed Mars by about 30°C and block some UV. They add a little oxygen; life in the ice-covered lakes will make far more."),
            G("mining", 'M', MainGameWorksData.MiningGoalMaterials, "Mining & local industry: 100 Materials, EARTH < 50%", "Local industry now feeds terraforming. Next: release the CO2 frozen at the pole."),
            G("polar", 'R', 1f, "Polar CO2 release running", "The polar CO2 is flowing into the air."),
            G("microbes20", 'B', 20f, "Pioneer microbes 20%", "Pioneer microbes cover 20% of Mars and are cleaning the soil."),
            G("dome", 'H', 1f, "First oxygen dome filled", "An oxygen dome is filled with breathable air."),
            G("diatoms10", 'D', 10f, "Diatoms 10%", "Diatoms cover 10% of Mars."),
            G("soil", 'S', 70f, "Clean soil 70%", "Microbes have cleared perchlorate from 70% of the soil."),
            G("oxygen0.1", 'O', 0.8f, "Oxygen 800 Pa: lichen and moss", "Oxygen has reached 800 Pa, enough for lichen and moss."),
            G("lichen10", 'L', 10f, "Lichen and moss 10%", "Lichen and moss cover 10% of Mars."),
            G("oxygen1", 'O', 1f, "Oxygen 1 kPa", "Oxygen has reached 1 kPa."),
            G("water3", 'W', 3f, "Liquid water 3%", "Liquid water covers 3% of Mars."),
            G("oxygen2", 'O', 2f, "Oxygen 2 kPa: ozone shield and plants", "Oxygen has reached 2 kPa, where an ozone shield can soften the UV and hardy plants can grow."),
            G("plants", 'C', 0f, "First outdoor plants", "The first hardy plants grow outdoors."),
            G("plants15", 'C', 15f, "Plant cover 15%", "Plants cover 15% of Mars."),
            G("plants50", 'C', 50f, "Plant cover 50%", "Plants cover half of Mars."),
            G("plants70", 'C', 70f, "Plant cover 70%", "Plants cover 70% of Mars."),
            G("oxygen3", 'O', 3f, "Oxygen 3 kPa", "Oxygen has reached 3 kPa."),
            G("water5", 'W', 5f, "Liquid water 5%", "Lakes and seas cover 5% of Mars."),
            G("oxygen5", 'O', 5f, "Oxygen 5 kPa", "Oxygen has reached 5 kPa."),
            G("oxygen6", 'O', 6f, "Oxygen 6 kPa: crops and forests", "Oxygen has reached 6 kPa, enough for open-air crops and forests."),
            G("oxygen8", 'O', 8f, "Oxygen 8 kPa", "Oxygen has reached 8 kPa."),
            G("temp-5", 'T', -5f, "Temperature −5°C", "Mars averages −5°C, its alpine end-state climate."),
            G("oxygen10", 'O', 10f, "Oxygen 10 kPa: breathable", "Oxygen has reached 10 kPa, enough to breathe."),
            G("living", '*', 0f, "A living planet", "Breathable air, −5°C, lakes and seas, clean soil, plants and 48 people. Mars is a living world."),
        };

        public static string Pa(double pa) => pa >= 1000 ? $"{pa / 1000.0:0.00} kPa" : pa >= 10 ? $"{pa:0} Pa" : $"{pa:0.0} Pa";
    }

    public sealed partial class MainGameColony
    {
        public float AirLook => RD.Enabled ? (float)(realisticPlanet.Pressure / 10000.0) : PlanetAtmosphere;

        /// <summary>Globe sea level. Real cover stays under 9%, so seas are drawn in the low basins.</summary>
        public float WaterLook => RD.Enabled ? 0.3f * PlanetWater / (float)RD.WinWater : PlanetWater / MainGameWorksData.WaterCap;

        public bool DiatomsSeeded => Built(MainGamePlanetProject.SeedDiatoms) > 0;

        public bool PolarReleaseRunning => Built(MainGamePlanetProject.PolarRelease) > 0 || realisticPlanet.S.polarLeft <= 0;
        public bool AgeTwoLifeMet => realisticPlanet.S.microbes >= RD.AgeTwoMicrobes && realisticPlanet.S.diatoms >= RD.AgeTwoDiatoms;
        public bool AgeThreeLichenMet => realisticPlanet.S.lichen >= RD.AgeThreeLichen && realisticPlanet.S.soil >= RD.AgeThreeSoil;
        public int AerogelCovers => RD.Enabled ? Built(MainGamePlanetProject.AerogelCover) : 0;
        public int AerosolFleet => Built(MainGamePlanetProject.NanorodLoft) + Queued(MainGamePlanetProject.NanorodLoft) > 0
            ? 1 + Built(MainGamePlanetProject.AerosolExpansion) + Queued(MainGamePlanetProject.AerosolExpansion) : 0;
        /// <summary>Warmest climate the built and queued aerosol fleet can reach, ignoring the pressure limit.</summary>
        public double AerosolReach => RD.BaseTemperature + RD.NanorodWarming(AerosolFleet)
            + RD.MirrorK * (Built(MainGamePlanetProject.OrbitalMirror) + Queued(MainGamePlanetProject.OrbitalMirror)) + RD.Co2Warming(realisticPlanet.S.co2);
        /// <summary>True when more aerosol capacity would let Mars follow the pressure limit.</summary>
        public bool NeedsMoreAerosol => AerosolFleet > 0 && AerosolFleet < RD.AerosolMax && AerosolReach < realisticPlanet.Ceiling - 1.0;

        public int GhgExpansionUnits => RD.Enabled ? projectsBuilt[(int)MainGamePlanetProject.GhgExpansion] * RD.GhgBatch : 0;
        int GhgExpansionQueued
        {
            get
            {
                int n = 0;
                foreach (var j in worksJobs) if (j.Project == MainGamePlanetProject.GhgExpansion) n += RD.GhgBatch;
                return n;
            }
        }
        /// <summary>Expansion units run while their host factory is powered or a remote rig is supported.</summary>
        int GhgExpansionOnline => GhgExpansionUnits > 0 && (GhgFactoryPoweredCount > 0 || SupportedRemoteRigCount > 0) ? GhgExpansionUnits : 0;

        public int RealisticGhgOnline => Math.Min(RD.GhgFactoryMax, Math.Max(0, projectsBuilt[(int)MainGamePlanetProject.GreenhouseFactory] + GhgFactoryPoweredCount + GhgExpansionOnline - realisticPlanet.S.ghgCommissioning.Count));
        public int GhgCommissioningCount => realisticPlanet.S.ghgCommissioning.Count;
        public double GhgCommissioningLeft
        {
            get
            {
                double best = 0;
                foreach (double y in realisticPlanet.S.ghgCommissioning) if (best <= 0 || y < best) best = y;
                return best;
            }
        }

        void BeginGhgCommissioning(MainGameBuildingId id, List<string> log)
        {
            if (!RD.Enabled || id != MainGameBuildingId.GhgFactory) return;
            realisticPlanet.S.ghgCommissioning.Add(RD.BuildGhg);
            log?.Add("The Greenhouse-Gas Factory's 1 GW complex comes online in 5 years.");
        }

        void AdvanceRealisticConstruction(double years, List<string> log)
        {
            var q = realisticPlanet.S.ghgCommissioning;
            for (int i = q.Count - 1; i >= 0; i--)
            {
                q[i] -= years;
                if (q[i] > 1e-6) continue;
                q.RemoveAt(i);
                log?.Add("A Greenhouse-Gas Factory's 1 GW complex is online.");
            }
            float hours = (float)(years * MainGameWorksData.HoursPerYear);
            for (int i = 1; i < planetSectors.Count; i++)
            {
                var s = planetSectors[i];
                if (s.RemoteRig != 1) continue;
                s.RemoteRigHoursLeft = Math.Max(0f, s.RemoteRigHoursLeft - hours);
                if (s.RemoteRigHoursLeft > 0.01f) continue;
                s.RemoteRigHoursLeft = 0f;
                s.RemoteRig = 2;
                LastPlanetNote = "Remote Warming Rig online at " + s.Def.Name + ".";
                log?.Add(LastPlanetNote);
            }
        }

        AtmosphereSuitStage RealisticSuitStage(float stagger)
        {
            var p = realisticPlanet;
            if (p.Breathable && p.S.temperature >= RD.WorkwearC + 2.0 * stagger) return AtmosphereSuitStage.Shirtsleeve;
            if (p.Pressure >= RD.PressureBreathingPa + 1500.0 * stagger && p.S.temperature >= RD.LightSuitC + 3.0 * stagger)
                return AtmosphereSuitStage.BreatherMaskGear;
            return AtmosphereSuitStage.FullEvaSpacesuit;
        }

        float RealisticTemperatureTarget()
        {
            var i = RealisticPlanetInputs();
            var p = realisticPlanet;
            double c3f8 = i.GhgFactories > 0 ? Math.Max(p.C3F8Pa, p.C3F8Limit(i)) : p.C3F8Pa;
            double t = RD.BaseTemperature
                + RD.C3F8Warming(c3f8)
                + RD.NanorodWarming(MainGameRealisticPlanet.AerosolCapacity(i))
                + RD.MirrorK * i.Mirrors
                + RD.Co2Warming(p.S.co2);
            return (float)Math.Min(t, p.Ceiling);
        }

        /// <summary>Years until the current warming fleet reaches <paramref name="c"/>, or -1 if it never does.</summary>
        public double RealisticYearsToWarm(double c, int factories)
        {
            var p = realisticPlanet;
            var i = RealisticPlanetInputs();
            double others = RD.BaseTemperature
                + RD.NanorodWarming(MainGameRealisticPlanet.AerosolCapacity(i))
                + RD.MirrorK * i.Mirrors + RD.Co2Warming(p.S.co2);
            double need = c - others;
            if (need <= 0) return 0;
            double pa = Math.Pow(need / RD.C3F8WarmingAt1Pa, 1.0 / RD.C3F8Exponent);
            if (pa > RD.C3F8CapPa) return -1;
            double kg = pa * RD.C3F8KgPerPa - p.S.c3f8Kg;
            if (kg <= 0) return 0;
            if (factories <= 0) return -1;
            return kg / (factories * RD.C3F8KgPerFactoryYear);
        }

        string RealisticProjectBlock(MainGamePlanetProject p, int have)
        {
            var r = realisticPlanet;
            bool polarDone = PolarReleaseRunning || r.Pressure >= RD.AgeTwoPressure;
            switch (p)
            {
                case MainGamePlanetProject.OrbitalMirror:
                    if (r.S.temperature < RD.MeltStartC) return "Needs −33°C first.";
                    break;
                case MainGamePlanetProject.SolarSailFleet:
                    return "Not available.";
                case MainGamePlanetProject.AerosolExpansion:
                    if (Built(MainGamePlanetProject.NanorodLoft) == 0) return "Build a Graphene disk loft first.";
                    break;
                case MainGamePlanetProject.AerogelCover:
                    if (have >= FoundedCampCount) return "Each founded camp runs 1 aerogel cover.";
                    break;
                case MainGamePlanetProject.PolarRelease:
                {
                    int polar = FoundedPolarCamps(false);
                    if (polar == 0) return "Found a camp on a polar cap first.";
                    if (r.S.polarLeft <= 0) return "The polar CO2 is used up.";
                    if (have >= polar * MainGameWorksData.PolarStationsPerCamp)
                        return $"Each polar camp runs {MainGameWorksData.PolarStationsPerCamp} release stations.";
                    break;
                }
                case MainGamePlanetProject.CometImport:
                    if (!polarDone) return "Start Polar CO2 release first.";
                    break;
                case MainGamePlanetProject.MagneticShield:
                    if (!polarDone) return "Start Polar CO2 release first.";
                    if (Built(MainGamePlanetProject.EquatorialCables) + Queued(MainGamePlanetProject.EquatorialCables) > 0)
                        return "Already covered by equatorial cables.";
                    break;
                case MainGamePlanetProject.EquatorialCables:
                {
                    if (!polarDone) return "Start Polar CO2 release first.";
                    int eq = SectorOf(MainGameSectorSpecialty.WarmEquator);
                    if (eq < 0 || !planetSectors[eq].Founded) return "Found the Equatorial Belt camp first.";
                    if (Built(MainGamePlanetProject.MagneticShield) + Queued(MainGamePlanetProject.MagneticShield) > 0)
                        return "Already covered by the L1 shield.";
                    break;
                }
                case MainGamePlanetProject.SeedMicrobes:
                    if (!r.CanSeedMicrobes) return "Needs meltwater (about −33°C).";
                    break;
                case MainGamePlanetProject.SeedDiatoms:
                    if (!MicrobesSeeded) return "Seed pioneer microbes first.";
                    if (!r.WaterStands) return "Needs standing liquid water.";
                    if (!r.CanSeedDiatoms) return $"Needs 5% microbe cover (now {r.S.microbes:0.0}%).";
                    break;
                case MainGamePlanetProject.SeedLichen:
                    if (!MicrobesSeeded) return "Seed pioneer microbes first.";
                    if (!r.WaterStands) return "Needs standing liquid water.";
                    if (r.S.microbes < RD.LichenMinMicrobes) return $"Needs 10% microbe cover (now {r.S.microbes:0.0}%).";
                    if (r.S.o2 < RD.LichenMinO2) return $"Needs 800 Pa of O2 (now {MainGameRealisticWorks.Pa(r.S.o2)}).";
                    break;
                case MainGamePlanetProject.SeedPlants:
                    if (!MicrobesSeeded) return "Seed pioneer microbes first.";
                    if (!DiatomsSeeded) return "Seed diatoms first.";
                    if (!r.WaterStands) return "Needs standing liquid water.";
                    if (!LichenSeeded) return "Seed lichen and moss first.";
                    if (r.S.temperature < RD.PlantMinC) return "Needs about −30°C (plant-safe).";
                    if (r.S.diatoms < RD.PlantMinDiatoms) return $"Needs 10% diatom cover (now {r.S.diatoms:0.0}%).";
                    if (r.S.lichen < RD.PlantMinLichen) return $"Needs 10% lichen and moss (now {r.S.lichen:0.0}%).";
                    if (r.S.o2 < RD.PlantMinO2) return $"Needs 2 kPa of O2 (now {MainGameRealisticWorks.Pa(r.S.o2)}).";
                    if (r.S.soil <= 0) return "Needs clean soil.";
                    break;
                case MainGamePlanetProject.OxygenDome:
                    if (!MicrobesSeeded) return "Seed pioneer microbes first.";
                    if (!r.WaterStands) return "Needs standing liquid water.";
                    if (have >= FoundedCampCount) return "Each founded camp runs 1 oxygen dome.";
                    break;
                case MainGamePlanetProject.GhgExpansion:
                    if (GhgFactoryBuiltCount == 0 && OnlineRemoteRigCount == 0) return "Build a Greenhouse-Gas Factory or Remote Warming Rig first.";
                    if (GhgFactoryTotalCount + GhgExpansionQueued + RD.GhgBatch > RD.GhgFactoryMax)
                        return $"No room for {RD.GhgBatch} more units (max {RD.GhgFactoryMax}).";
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
                    if (r.S.temperature < RD.MeltStartC) return "Needs −33°C first.";
                    int mining = FoundedMiningCamps(false);
                    if (mining == 0) return "Found a mining camp (Tharsis Highlands or Hellas) first.";
                    if (have >= mining * MainGameWorksData.CarbonateBakePerMiningCamp)
                        return $"Each mining camp runs {MainGameWorksData.CarbonateBakePerMiningCamp} carbonate-baking plants.";
                    break;
                }
                case MainGamePlanetProject.PermafrostDistribution:
                {
                    if (!r.LiquidWaterPossible) return "Needs −33°C so meltwater can flow.";
                    int waterCamps = FoundedWaterCamps(false);
                    if (waterCamps == 0) return "Found a polar cap or Hellas Lowland camp first.";
                    if (have >= waterCamps) return "Each polar or lowland camp runs 1 permafrost & water routing network.";
                    break;
                }
                case MainGamePlanetProject.SoilTreatment:
                    if (!r.WaterStands) return "Needs standing liquid water to wash perchlorates.";
                    if (have >= FoundedCampCount) return "Each founded camp runs 1 soil-treatment works.";
                    break;
                case MainGamePlanetProject.OxygenWorks:
                    if (!r.WaterStands) return "Needs standing liquid water (about −33°C) to split into oxygen.";
                    break;
            }
            return "";
        }

        MainGamePlanetProject[] RealisticSuggestedProjects(char meter)
        {
            var o = MainGamePlanetProject.OxygenWorks;
            var mic = MainGamePlanetProject.SeedMicrobes;
            var dia = MainGamePlanetProject.SeedDiatoms;
            var pl = MainGamePlanetProject.SeedPlants;
            var nano = MainGamePlanetProject.NanorodLoft;
            var sail = MainGamePlanetProject.AerosolExpansion;
            var lic = MainGamePlanetProject.SeedLichen;
            var dome = MainGamePlanetProject.OxygenDome;
            switch (meter)
            {
                case 'T': return new[] { nano, sail, MainGamePlanetProject.LowlandLevee, mic, dia, MainGamePlanetProject.PolarRelease };
                case 'R': case 'P': return new[] { MainGamePlanetProject.PolarRelease, mic, MainGamePlanetProject.OrbitalMirror };
                case 'M': return new[] { MainGamePlanetProject.PolarRelease, mic, nano, sail };
                case 'W': return new[] { MainGamePlanetProject.LowlandLevee, mic, dia, nano, sail };
                case 'H': return new[] { dome, mic, dia, pl };
                case 'B': case 'D': case 'L': case 'O': case 'C': case 'S': return new[] { mic, dia, lic, pl, dome, MainGamePlanetProject.AerogelCover, o, sail };
                default: return new[] { mic, dia, pl, nano, sail };
            }
        }

        string FinishRealisticProject(MainGamePlanetProject p, string line)
        {
            switch (p)
            {
                case MainGamePlanetProject.CometImport:
                    // The first body arrives as the 30-year program starts.
                    realisticPlanet.S.cometProgress += 1.0;
                    return "A comet import program is running: one 10 Gt comet every 30 years.";
                case MainGamePlanetProject.BakeSoilCo2:
                    return "A carbonate kiln is running, baking 0.0002 Pa of CO2 a year.";
                case MainGamePlanetProject.OxygenWorks:
                    return $"Oxygen Works online ({Built(p)} running): each makes 0.036 Pa of O2 a year.";
                case MainGamePlanetProject.NanorodLoft:
                    return "The Graphene disk loft is running. It splits CO2 from Martian air into graphene disks and a little oxygen.";
                case MainGamePlanetProject.AerosolExpansion:
                    return $"Aerosol capacity expanded ({Built(p)}/{RD.AerosolExpansionMax}). More graphene disks from Martian CO2 air are released as thicker air allows.";
                case MainGamePlanetProject.AerogelCover:
                    return "An aerogel cover keeps local farmland warm. Outdoor Farms can grow under it.";
                case MainGamePlanetProject.SeedLichen:
                    return "Lichen and moss are spreading across Mars.";
                case MainGamePlanetProject.SeedMicrobes:
                    return "Pioneer microbes are spreading through the meltwater.";
                case MainGamePlanetProject.SeedDiatoms:
                    return "Diatoms are spreading through the lakes.";
                case MainGamePlanetProject.OxygenDome:
                    return "An oxygen dome is built and will fill with breathable air over 2 years.";
                case MainGamePlanetProject.GhgExpansion:
                    return $"{RD.GhgBatch} more Greenhouse-Gas Factory units are online ({Built(MainGamePlanetProject.GreenhouseFactory)} in all).";
                case MainGamePlanetProject.SeedPlants:
                    HasOutdoorPlants = true;
                    TrySpawnOutdoorPlants();
                    return "The first plants are in the ground outdoors.";
                default:
                    return line;
            }
        }

        bool RealisticGoalMet(MainGameWorksData.GoalDef g)
        {
            var r = realisticPlanet;
            var s = r.S;
            switch (g.Key)
            {
                case "polar": return PolarReleaseRunning || CurrentEra > MarsEra.IndustrialOutposts;
                case "mining": return CurrentEra > MarsEra.IndustrialOutposts || FoundedMiningCamps(false) >= 1 && PlanetMaterialsMined + 0.0001f >= MainGameWorksData.MiningGoalMaterials && !BigStructuresLocked;
                case "thaw": return r.WaterStands && r.WaterCover >= 0.1;
                case "plants": return PlantsSeeded;
                case "living": return r.Won && PopulationTotal >= MainGameWorksData.WinPopulation;
            }
            switch (g.Meter)
            {
                case 'T': return s.temperature >= g.Target;
                case 'O': return s.o2 >= g.Target * 1000.0 - 0.01;
                case 'W': return r.WaterCover >= g.Target;
                case 'C': return s.plants >= g.Target;
                case 'S': return s.soil >= g.Target;
                case 'B': return s.microbes >= g.Target;
                case 'D': return s.diatoms >= g.Target;
                case 'L': return s.lichen >= g.Target;
                case 'H': return r.DomesFilled >= g.Target;
                default: return false;
            }
        }

        string RealisticNext(MainGamePlanetProject p, string action) =>
            IsProjectResearchUnlocked(p) ? action : ProjectResearchLockReason(p);

        /// <summary>The next step along the biosphere chain.</summary>
        string RealisticLifeHint()
        {
            var r = realisticPlanet;
            var s = r.S;
            string Doing(MainGamePlanetProject p, string action) =>
                Queued(p) > 0 ? $"{MainGameWorksData.Def(p).Name} is under way." : RealisticNext(p, action);
            if (!r.WaterStands) return RealisticWarmHint();
            if (!MicrobesSeeded) return Doing(MainGamePlanetProject.SeedMicrobes, "Start Pioneer microbes in PROJECTS.");
            if (!DiatomsSeeded)
                return r.CanSeedDiatoms ? Doing(MainGamePlanetProject.SeedDiatoms, "Start Seed diatoms in PROJECTS.") : $"Diatoms can be seeded at 5% microbe cover (now {s.microbes:0.0}%).";
            if (NeedsMoreAerosol) return RealisticWarmHint();
            if (!LichenSeeded)
                return r.CanSeedLichen ? Doing(MainGamePlanetProject.SeedLichen, "Start Seed lichen and moss in PROJECTS.")
                    : $"Lichen and moss need 800 Pa of O2 (now {MainGameRealisticWorks.Pa(s.o2)}). Oxygen Works can help.";
            if (!PlantsSeeded)
            {
                if (s.temperature < RD.PlantMinC) return "Plants need about −30°C. " + RealisticWarmHint();
                if (s.diatoms < RD.PlantMinDiatoms) return $"Plants need 10% diatom cover (now {s.diatoms:0.0}%).";
                if (s.lichen < RD.PlantMinLichen) return $"Plants need 10% lichen and moss (now {s.lichen:0.0}%).";
                if (s.o2 < RD.PlantMinO2) return $"Plants need 2 kPa of O2 (now {MainGameRealisticWorks.Pa(s.o2)}); the biosphere is making it.";
                return Doing(MainGamePlanetProject.SeedPlants, "Start Seed hardy plants in PROJECTS.");
            }
            return "The biosphere makes up to 2.2 Pa of O2 a year. Oxygen Works can add more.";
        }

        string RealisticGoalProgress(MainGameWorksData.GoalDef g)
        {
            var r = realisticPlanet;
            var s = r.S;
            string T = $"{s.temperature:0.0}°C";
            string O = MainGameRealisticWorks.Pa(s.o2);
            switch (g.Key)
            {
                case "warming":
                    return $"Warm Mars to about −30°C (goal −31°C, now {T}). " + RealisticWarmHint();
                case "polar":
                    if (Queued(MainGamePlanetProject.PolarRelease) > 0) return "Polar CO2 release is being built.";
                    return "Start releasing the CO2 frozen at the pole. "
                        + RealisticNext(MainGamePlanetProject.PolarRelease, "Found a polar camp, then build Polar CO2 release.");
                case "mining":
                {
                    int camps = FoundedMiningCamps(false);
                    string campPart = camps == 0 ? "Found Tharsis Highlands (or Hellas Lowland) mining camp" : $"{camps} mining camp{(camps == 1 ? "" : "s")} founded";
                    return $"Local mining & supply: {campPart}; {PlanetMaterialsMined:0}/{MainGameWorksData.MiningGoalMaterials:0} Materials supplied; EARTH {MainGameEarthDependence.DependencePercent(this)}% (needs <{MainGameDependenceContractData.BigStructureMaxPercent}%).";
                }
                case "thaw":
                    return $"Reach meltwater at about −33°C (now {T}, {r.WaterCover:0.0}%). " + RealisticWarmHint();
                case "microbes20":
                    return $"Pioneer microbes 20% (now {s.microbes:0.0}%). " + (MicrobesSeeded ? "They spread on their own." : RealisticLifeHint());
                case "diatoms10":
                    return $"Diatoms 10% (now {s.diatoms:0.0}%). " + (DiatomsSeeded ? "They spread on their own." : RealisticLifeHint());
                case "dome":
                    if (Built(MainGamePlanetProject.OxygenDome) > 0) return $"Oxygen dome filling: {Math.Min(100, s.domeFill * 100):0}%.";
                    if (Queued(MainGamePlanetProject.OxygenDome) > 0) return "An oxygen dome is being built.";
                    return "Build an oxygen dome. " + RealisticNext(MainGamePlanetProject.OxygenDome, "Start Oxygen dome in PROJECTS.");
                case "plants":
                    return "Seed the first outdoor plants. " + RealisticLifeHint();
                case "living":
                    return $"A living planet: O2 10 kPa (now {O}), CO2 under 1 kPa (now {MainGameRealisticWorks.Pa(s.co2)}), −5°C (now {T}), "
                        + $"5% water (now {r.WaterCover:0.0}%), 70% plants (now {s.plants:0.0}%), 70% clean soil (now {s.soil:0.0}%), "
                        + $"{MainGameWorksData.WinPopulation} crew (now {PopulationTotal}).";
            }
            switch (g.Meter)
            {
                case 'T': return $"{g.Title} (now {T}). {RealisticWarmHint()}";
                case 'O': return $"{g.Title} (now {O}). {RealisticLifeHint()}";
                case 'W': return $"{g.Title} (now {r.WaterCover:0.0}%). " + (s.temperature < RD.MeltFullC ? RealisticWarmHint() : "Ice keeps melting at this temperature.");
                case 'C': return $"{g.Title} (now {s.plants:0.0}%). " + (PlantsSeeded ? "Plants spread over the clean soil." : RealisticLifeHint());
                case 'L': return $"{g.Title} (now {s.lichen:0.0}%). " + (LichenSeeded ? "They spread on their own." : RealisticLifeHint());
                case 'S': return $"{g.Title} (now {s.soil:0.0}%). " + (MicrobesSeeded ? "Microbes clean the soil as they spread." : RealisticLifeHint());
                default: return g.Title;
            }
        }

        string RealisticWarmHint()
        {
            int nano = Built(MainGamePlanetProject.NanorodLoft) + Queued(MainGamePlanetProject.NanorodLoft);
            if (nano < 1)
                return RealisticNext(MainGamePlanetProject.NanorodLoft, "Build a Graphene disk loft in PROJECTS.");
            if (NeedsMoreAerosol)
                return RealisticNext(MainGamePlanetProject.AerosolExpansion, "Start Expand aerosol capacity in PROJECTS.");
            if (realisticPlanet.S.temperature >= RD.AgeOneTemperature && realisticPlanet.Ceiling < RD.WinTemperature)
                return $"The air allows {realisticPlanet.Ceiling:0.0}°C for now; it rises as oxygen thickens the air.";
            return "The warming fleet is running; Mars warms over decades.";
        }

        List<string> RealisticShiftWhy()
        {
            var w = new List<string>();
            if (!TerraformChapterActive) return w;
            var r = realisticPlanet;
            var i = RealisticPlanetInputs();
            if (i.GhgFactories == 0 && i.NanorodLofts == 0)
                w.Add($"Temperature is {r.S.temperature:0}°C: no warming project is running. Build a Graphene disk loft.");
            if (!r.LiquidWaterPossible)
                w.Add($"Water cannot stand yet: it needs about −33°C (now {r.S.temperature:0}°C).");
            return w;
        }

        List<WinMeter> RealisticWinMeters()
        {
            var r = realisticPlanet;
            var s = r.S;
            var L = new List<WinMeter>();
            void Add(string name, string now, string target, double prog, bool met, string push) =>
                L.Add(new WinMeter { Name = name, Now = now, Target = target, Progress = Mathf.Clamp01((float)prog), Met = met, Pushers = push });
            Add("Oxygen", MainGameRealisticWorks.Pa(s.o2), "10 kPa", s.o2 / RD.WinO2, s.o2 >= RD.WinO2,
                $"The biosphere (up to 2.2 Pa a year) and optional {ProjectState(MainGamePlanetProject.OxygenWorks)} (0.036 Pa a year each). "
                + $"Mineral O2 sources (uncertain): carbonates {MainGameRealisticWorks.Pa(s.carbonateLeft)}, iron oxides {MainGameRealisticWorks.Pa(s.ironLeft)}, sulfates {MainGameRealisticWorks.Pa(s.sulfateLeft)} left.");
            Add("CO2", MainGameRealisticWorks.Pa(s.co2), "under 1 kPa", s.co2 < 1000 ? 1 : 1000 / s.co2, s.co2 < RD.WinCo2Max,
                "Microbes, diatoms, lichen and plants turn CO2 into oxygen.");
            Add("Temperature", $"{s.temperature:0.0}°C", "−5°C", (s.temperature + 60) / 55, s.temperature >= RD.WinTemperature,
                $"{ProjectState(MainGamePlanetProject.NanorodLoft)}, {ProjectState(MainGamePlanetProject.AerosolExpansion)}. The air allows {r.Ceiling:0.0}°C now and more as it thickens. Optional {ProjectState(MainGamePlanetProject.GreenhouseFactory)} (fluorine-limited).");
            Add("Water", $"{r.WaterCover:0.0}%", "5%", r.WaterCover / RD.WinWater, r.WaterCover >= RD.WinWater, "Ice-covered lakes form near −30°C; ice melts fully by −5°C.");
            Add("Clean soil", $"{s.soil:0.0}%", "70%", s.soil / 70, s.soil >= 70, $"{ProjectState(MainGamePlanetProject.SeedMicrobes)}: microbes ({s.microbes:0}% cover) clean soil as they spread.");
            Add("Plants", $"{s.plants:0.0}%", "70%", s.plants / 70, s.plants >= 70, $"{ProjectState(MainGamePlanetProject.SeedPlants)} after {ProjectState(MainGamePlanetProject.SeedLichen)} ({s.lichen:0}% cover) at 2 kPa O2. Crops and forests at 6 kPa.");
            Add("Air pressure", MainGameRealisticWorks.Pa(r.Pressure), "no target", 1, true,
                "Thicker air allows a warmer climate. Nitrogen is scarce on Mars, so fire risk stays high.");
            Add("People", $"{PopulationTotal}", $"{MainGameWorksData.WinPopulation}", PopulationTotal / (double)MainGameWorksData.WinPopulation, PopulationTotal >= MainGameWorksData.WinPopulation,
                $"Colony ships and Mars-born generations need free beds and food. Oxygen domes filled: {r.DomesFilled}. Aerogel covers: {AerogelCovers}.");
            return L;
        }

        string RealisticLivingSummary() =>
            $"Year {Year:N0} — {ColonyLegacyTitle} ({ColonyLegacyEpithet}): {MainGameRealisticWorks.Pa(realisticPlanet.S.o2)} oxygen, {MainGameRealisticWorks.Pa(realisticPlanet.S.co2)} CO2, {PlanetTemperature:0.0}°C, "
            + $"{PlanetWater:0.0}% water, {SoilCleaned:0}% clean soil, {PlantCover:0}% plant cover, {MainGameEraData.FormatPopulation(PlanetaryPopulation)} Mars residents ({PopulationTotal} local crew). "
            + "Mars is a living planet.";

        // ── Age deadlines ──

        void StartRealisticAgeClock()
        {
            var s = realisticPlanet.S;
            s.ageClockStarted = true;
            s.ageStartYear = Year;
            s.ageIndex = (int)CurrentEra;
            s.ageWarnMask = 0;
        }

        public double RealisticAgeLength => MainGameRealisticPlanetData.AgeDeadlineYears[(int)CurrentEra];

        public int RealisticDeadlineYear
        {
            get
            {
                if (!TerraformChapterActive || LivingPlanetWon) return 0;
                var s = realisticPlanet.S;
                int start = s.ageClockStarted && s.ageIndex == (int)CurrentEra ? s.ageStartYear : Year;
                return start + (int)RealisticAgeLength;
            }
        }

        public double RealisticWarnYears(int i) => RealisticAgeLength * MainGameRealisticPlanetData.DeadlineWarnShares[i];

        string RealisticMissionTitle(MainGameCriticalMissionDef m) => m.Title;

        public string RealisticDeadlineLine()
        {
            int dl = RealisticDeadlineYear;
            if (dl <= 0) return LivingPlanetWon ? "Mars is a living planet." : "";
            var m = MainGameMissionData.For(CurrentEra);
            double left = Math.Max(0, dl - CurrentYearExact);
            string l = left >= 1 ? $"{Math.Ceiling(left):N0} yrs left" : $"{Math.Max(1, (int)Math.Ceiling(left * 365)):0} days left";
            return (left <= RealisticWarnYears(0) ? "DEADLINE · " : "MISSION: ") + $"{RealisticMissionTitle(m)} · by {dl:N0} ({l})";
        }

        void AdvanceRealisticDeadline(List<string> bits, List<string> log)
        {
            if (!TerraformChapterActive || ContractCancelled || LivingPlanetWon) return;
            var s = realisticPlanet.S;
            if (!s.ageClockStarted || s.ageIndex != (int)CurrentEra) StartRealisticAgeClock();
            if (HasNextEra ? EraGateMet(NextEra) : realisticPlanet.Won && PopulationTotal >= MainGameWorksData.WinPopulation)
            {
                s.ageWarnMask = ~0;
                return;
            }
            var m = MainGameMissionData.For(CurrentEra);
            int dl = RealisticDeadlineYear;
            double left = dl - CurrentYearExact;
            string title = RealisticMissionTitle(m);
            if (left <= 0)
            {
                string need = HasNextEra ? NextEraRequirementSummary() : RealisticGoalProgress(MainGameWorksData.Goals[MainGameWorksData.Goals.Length - 1]);
                CancelContract($"Critical mission failed: {title} was not finished by Year {dl:N0}. {need.TrimEnd('.')}.");
                log?.Add(ContractMessage);
                return;
            }
            int fire = -1;
            for (int i = 0; i < MainGameRealisticPlanetData.DeadlineWarnShares.Length; i++)
            {
                int bit = 1 << i;
                if (left <= RealisticWarnYears(i) && (s.ageWarnMask & bit) == 0) { s.ageWarnMask |= bit; fire = i; }
            }
            if (fire < 0) return;
            EraDeadlineAlertSerial++;
            missionAlertSerial = EraDeadlineAlertSerial;
            int yrs = Math.Max(1, (int)Math.Ceiling(left));
            MissionAlertTitle = $"{title}: {yrs:N0} year{(yrs == 1 ? "" : "s")} left";
            string next = CriticalMission != null ? CriticalNextStep().Text
                : HasNextEra ? NextEraRequirementSummary() : RealisticGoalProgress(MainGameWorksData.Goals[MainGameWorksData.Goals.Length - 1]);
            MissionAlertDetail = $"Finish by Year {dl:N0} or the run ends. Next: {next}";
            LastCivilizationNote = MissionAlertTitle + ". " + MissionAlertDetail;
            bits?.Add("critical mission deadline near");
            log?.Add(LastCivilizationNote);
        }
    }
}
