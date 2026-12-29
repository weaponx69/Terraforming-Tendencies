using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>HGW-409 stage 5: projects and goal ladder of the realistic planet model.</summary>
    public static class MainGameRealisticWorks
    {
        static MainGameWorksData.ProjectDef[] projects;
        public static MainGameWorksData.ProjectDef[] Projects => projects ??= BuildProjects();

        static MainGameWorksData.ProjectDef[] BuildProjects()
        {
            var old = MainGameWorksData.LegacyProjects;
            var list = new MainGameWorksData.ProjectDef[(int)MainGamePlanetProject.OxygenWorks + 1];
            void P(MainGamePlanetProject p, double years, string effect, string tag, string meters, int max = -1, string name = null)
            {
                var o = old[(int)p];
                list[(int)p] = new MainGameWorksData.ProjectDef
                {
                    Name = name ?? o.Name, Cost = o.Cost, Shifts = o.Shifts, Max = max >= 0 ? max : o.Max,
                    DurationYears = (float)years, Effect = effect, Tag = tag, Meters = meters
                };
            }
            P(MainGamePlanetProject.GreenhouseFactory, MainGameRealisticPlanetData.BuildGhg, "1 GW complex making 1 Mt of C3F8 a year; the gas builds up and warms Mars", "+heat", "T", MainGameRealisticPlanetData.GhgFactoryMax);
            P(MainGamePlanetProject.NanorodLoft, MainGameRealisticPlanetData.BuildNanorod, "Releases 30 L/s of aluminium nanorods: +30°C, and +8°C more from a second loft", "+heat", "T", MainGameRealisticPlanetData.NanorodMax);
            P(MainGamePlanetProject.OrbitalMirror, MainGameRealisticPlanetData.BuildMirror, "125 km mirror: speeds polar CO2 release, then melts ice (0.011 m a year); +0.09°C overall", "speeds CO2, melts ice", "PW");
            P(MainGamePlanetProject.PolarRelease, MainGameRealisticPlanetData.BuildPolar, "Releases the 600 Pa of CO2 frozen at the pole over about 200 years", "+air", "P");
            P(MainGamePlanetProject.CometImport, MainGameRealisticPlanetData.BuildImport, "Standing program: one 10 Gt comet every 30 years (+0.04 Pa CO2 and a little water each)", "+air, +water", "PW", 0, "Comet import program");
            P(MainGamePlanetProject.MagneticShield, MainGameRealisticPlanetData.BuildShield, "Optional 1-2 T shield that halves cosmic-ray sickness", "less radiation", "X");
            P(MainGamePlanetProject.SeedMicrobes, MainGameRealisticPlanetData.BuildMicrobes, "Microbes spread 0.05% a year and clean perchlorate from the soil once they cover 20%", "+O2, cleans soil", "OS");
            P(MainGamePlanetProject.SeedLichen, MainGameRealisticPlanetData.BuildLichen, "Lichen spreads 0.02% a year and adds a little oxygen", "+O2", "O");
            P(MainGamePlanetProject.SeedPlants, MainGameRealisticPlanetData.BuildPlants, "Plants spread 0.01% a year over clean soil and turn CO2 into O2", "+plants, +O2", "CO", 1);
            P(MainGamePlanetProject.LowlandLevee, MainGameRealisticPlanetData.BuildLevee, "Protects the Hellas camp when seas form", old[(int)MainGamePlanetProject.LowlandLevee].Tag, "X");
            P(MainGamePlanetProject.HigherGround, MainGameRealisticPlanetData.BuildHigherGround, old[(int)MainGamePlanetProject.HigherGround].Effect, old[(int)MainGamePlanetProject.HigherGround].Tag, "X");
            P(MainGamePlanetProject.BakeSoilCo2, MainGameRealisticPlanetData.BuildBake, "1 GW kiln baking 7.8 Mt of CO2 a year out of rock: only 0.0002 Pa a year", "+trace air", "P");
            P(MainGamePlanetProject.EquatorialCables, MainGameRealisticPlanetData.BuildCables, "Equatorial magnetic field (instead of the L1 shield) that halves cosmic-ray sickness", "less radiation", "X");
            P(MainGamePlanetProject.PermafrostDistribution, MainGameRealisticPlanetData.BuildPermafrost, "1 GW melt network for local water; adds only a trace to the seas", "local water", "W");
            P(MainGamePlanetProject.SoilTreatment, MainGameRealisticPlanetData.BuildSoil, "Cleans 220 km² of farmland a year so Outdoor Farms can grow here", "local farmland", "X");
            list[(int)MainGamePlanetProject.OxygenWorks] = new MainGameWorksData.ProjectDef
            {
                Name = "Oxygen Works", Cost = 60, DurationYears = (float)MainGameRealisticPlanetData.BuildOxygenWorks, Shifts = 4,
                Max = MainGameRealisticPlanetData.OxygenWorksMax, Tag = "+O2", Meters = "O",
                Effect = "1 TW electrolysis complex splitting water into 0.036 Pa of O2 a year; idles at 13.1 kPa"
            };
            return list;
        }

        static MainGameWorksData.GoalDef G(string key, char meter, float target, string title, string narration) =>
            new MainGameWorksData.GoalDef { Key = key, Meter = meter, Target = target, Title = title, Narration = narration };

        /// <summary>Oxygen targets are kPa, matching the PlanetOxygen view.</summary>
        public static readonly MainGameWorksData.GoalDef[] Goals =
        {
            G("warming", 'T', -50f, "First warming: −50°C", "Mars is warming. Next: release the CO2 frozen at the pole."),
            G("polar", 'P', (float)(MainGameRealisticPlanetData.AgeTwoPressure / MainGameRealisticPlanetData.PaPerAtm), "Polar CO2 released: 1,200 Pa", "Polar CO2 has about doubled the air. Next: build local mining and industry."),
            G("mining", 'M', MainGameWorksData.MiningGoalMaterials, "Mining & local industry: 100 Materials, EARTH < 50%", "Local industry now feeds terraforming. Next: keep warming Mars."),
            G("temp-25", 'T', -25f, "Temperature −25°C", "Mars averages −25°C. Nanorod lofts can carry it on toward 0°C."),
            G("thaw", 'T', 0f, "0°C with standing water", "Liquid water stands on Mars. Seed microbes and build Oxygen Works."),
            G("oxygen0.1", 'O', 0.1f, "Oxygen 100 Pa", "Oxygen has reached 100 Pa, enough for plants."),
            G("water3", 'W', 3f, "Liquid water 3%", "Liquid water covers 3% of Mars."),
            G("temp5", 'T', 5f, "Temperature 5°C", "Mars averages 5°C, warm enough for plants to grow."),
            G("water5", 'W', 5f, "Liquid water 5%", "Liquid water covers 5% of Mars."),
            G("plants", 'C', 0f, "First outdoor plants", "The first plants grow outdoors and will spread over millennia."),
            G("oxygen1", 'O', 1f, "Oxygen 1 kPa", "Oxygen has reached 1 kPa."),
            G("oxygen2", 'O', 2f, "Oxygen 2 kPa", "Oxygen has reached 2 kPa, where plants grow without strain."),
            G("water8", 'W', 8f, "Liquid water 8%", "Seas cover 8% of Mars, close to all the water it holds."),
            G("plants15", 'C', 15f, "Plant cover 15%", "Plants cover 15% of Mars."),
            G("soil", 'S', 70f, "Clean soil 70%", "Microbes have cleared perchlorate from 70% of the soil."),
            G("oxygen5", 'O', 5f, "Oxygen 5 kPa", "Oxygen has reached 5 kPa."),
            G("temp10", 'T', 10f, "Temperature 10°C", "Mars averages 10°C."),
            G("plants30", 'C', 30f, "Plant cover 30%", "Plants cover 30% of Mars."),
            G("plants50", 'C', 50f, "Plant cover 50%", "Plants cover half of Mars."),
            G("temp15", 'T', 15f, "Temperature 15°C", "Mars averages 15°C."),
            G("plants70", 'C', 70f, "Plant cover 70%", "Plants cover 70% of Mars."),
            G("oxygen10", 'O', 10f, "Oxygen 10 kPa", "Oxygen has reached 10 kPa."),
            G("oxygen13", 'O', 13f, "Oxygen 13 kPa", "Oxygen has reached 13 kPa, enough to breathe."),
            G("living", '*', 0f, "A living planet", "Breathable air, 15°C, seas, clean soil, plants and 48 people. Mars is a living world."),
        };

        public static string Pa(double pa) => pa >= 1000 ? $"{pa / 1000.0:0.00} kPa" : pa >= 10 ? $"{pa:0} Pa" : $"{pa:0.0} Pa";
    }

    public sealed partial class MainGameColony
    {
        public float AirLook => MainGameRealisticPlanetData.Enabled ? (float)(realisticPlanet.Pressure / 13000.0) : PlanetAtmosphere;

        /// <summary>Globe sea level. Real cover stays under 9%, so seas are drawn in the low basins.</summary>
        public float WaterLook => MainGameRealisticPlanetData.Enabled ? 0.3f * PlanetWater / (float)MainGameRealisticPlanetData.WinWater : PlanetWater / MainGameWorksData.WaterCap;

        public int RealisticGhgOnline => Math.Max(0, projectsBuilt[(int)MainGamePlanetProject.GreenhouseFactory] + GhgFactoryPoweredCount - realisticPlanet.S.ghgCommissioning.Count);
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
            if (!MainGameRealisticPlanetData.Enabled || id != MainGameBuildingId.GhgFactory) return;
            realisticPlanet.S.ghgCommissioning.Add(MainGameRealisticPlanetData.BuildGhg);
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
            if (p.Breathable && p.S.temperature >= 2.0 * stagger) return AtmosphereSuitStage.Shirtsleeve;
            if (p.Pressure >= MainGameRealisticPlanetData.PressureBreathingPa + 1500.0 * stagger && p.S.temperature >= 3.0 * stagger)
                return AtmosphereSuitStage.BreatherMaskGear;
            return AtmosphereSuitStage.FullEvaSpacesuit;
        }

        float RealisticTemperatureTarget()
        {
            var i = RealisticPlanetInputs();
            var p = realisticPlanet;
            double c3f8 = i.GhgFactories > 0 ? Math.Max(p.C3F8Pa, p.C3F8Limit(i)) : p.C3F8Pa;
            return (float)(MainGameRealisticPlanetData.BaseTemperature
                + MainGameRealisticPlanetData.C3F8Warming(c3f8)
                + MainGameRealisticPlanetData.NanorodWarming(Math.Clamp(i.NanorodLofts, 0, MainGameRealisticPlanetData.NanorodMax))
                + MainGameRealisticPlanetData.MirrorK * i.Mirrors
                + MainGameRealisticPlanetData.Co2Warming(p.S.co2));
        }

        /// <summary>Years until the current warming fleet reaches <paramref name="c"/>, or -1 if it never does.</summary>
        public double RealisticYearsToWarm(double c, int factories)
        {
            var p = realisticPlanet;
            var i = RealisticPlanetInputs();
            double others = MainGameRealisticPlanetData.BaseTemperature
                + MainGameRealisticPlanetData.NanorodWarming(Math.Clamp(i.NanorodLofts, 0, MainGameRealisticPlanetData.NanorodMax))
                + MainGameRealisticPlanetData.MirrorK * i.Mirrors + MainGameRealisticPlanetData.Co2Warming(p.S.co2);
            double need = c - others;
            if (need <= 0) return 0;
            double pa = Math.Pow(need / MainGameRealisticPlanetData.C3F8WarmingAt1Pa, 1.0 / MainGameRealisticPlanetData.C3F8Exponent);
            if (pa > MainGameRealisticPlanetData.C3F8CapPa) return -1;
            double kg = pa * MainGameRealisticPlanetData.C3F8KgPerPa - p.S.c3f8Kg;
            if (kg <= 0) return 0;
            if (factories <= 0) return -1;
            return kg / (factories * MainGameRealisticPlanetData.C3F8KgPerFactoryYear);
        }

        string RealisticProjectBlock(MainGamePlanetProject p, int have)
        {
            var r = realisticPlanet;
            bool polarDone = r.Pressure >= MainGameRealisticPlanetData.AgeTwoPressure || r.S.polarLeft <= 0;
            switch (p)
            {
                case MainGamePlanetProject.OrbitalMirror:
                    if (TerraformMilestone < 1) return "Needs the first warming goal.";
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
                    if (!polarDone) return "Release the polar CO2 first (1,200 Pa).";
                    break;
                case MainGamePlanetProject.MagneticShield:
                    if (!polarDone) return "Needs the polar CO2 goal first.";
                    if (Built(MainGamePlanetProject.EquatorialCables) + Queued(MainGamePlanetProject.EquatorialCables) > 0)
                        return "Already covered by equatorial cables.";
                    break;
                case MainGamePlanetProject.EquatorialCables:
                {
                    if (!polarDone) return "Needs the polar CO2 goal first.";
                    int eq = SectorOf(MainGameSectorSpecialty.WarmEquator);
                    if (eq < 0 || !planetSectors[eq].Founded) return "Found the Equatorial Belt camp first.";
                    if (Built(MainGamePlanetProject.MagneticShield) + Queued(MainGamePlanetProject.MagneticShield) > 0)
                        return "Already covered by the L1 shield.";
                    break;
                }
                case MainGamePlanetProject.SeedMicrobes:
                    if (!r.CanSeedMicrobes) return "Needs standing liquid water (0°C).";
                    break;
                case MainGamePlanetProject.SeedLichen:
                    if (!MicrobesSeeded) return "Seed microbes first.";
                    if (!r.CanSeedLichen) return "Needs standing liquid water.";
                    break;
                case MainGamePlanetProject.SeedPlants:
                    if (!MicrobesSeeded) return "Seed microbes first.";
                    if (!r.WaterStands) return "Needs standing liquid water.";
                    if (r.S.temperature < MainGameRealisticPlanetData.PlantMinC) return "Needs 5°C (plant-safe).";
                    if (r.S.o2 < MainGameRealisticPlanetData.PlantMinO2) return $"Needs 100 Pa of O2 (now {MainGameRealisticWorks.Pa(r.S.o2)}).";
                    if (r.S.soil <= 0) return $"Needs clean soil: microbes start cleaning at 20% cover (now {r.S.microbes:0.0}%).";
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
                    if (!r.LiquidWaterPossible) return "Needs 0°C so liquid water can flow.";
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
                    if (!r.WaterStands) return "Needs standing liquid water (0°C) to split into oxygen.";
                    break;
            }
            return "";
        }

        MainGamePlanetProject[] RealisticSuggestedProjects(char meter)
        {
            var o = MainGamePlanetProject.OxygenWorks;
            var mic = MainGamePlanetProject.SeedMicrobes;
            var pl = MainGamePlanetProject.SeedPlants;
            var nano = MainGamePlanetProject.NanorodLoft;
            switch (meter)
            {
                case 'T': return new[] { nano, o, mic, MainGamePlanetProject.PolarRelease };
                case 'P': return new[] { MainGamePlanetProject.PolarRelease, MainGamePlanetProject.OrbitalMirror };
                case 'W': return new[] { MainGamePlanetProject.LowlandLevee, mic, o, nano };
                case 'O': case 'C': case 'S': return new[] { o, mic, pl, MainGamePlanetProject.SeedLichen, nano };
                default: return new[] { o, mic, pl, nano };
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
                case "polar": return r.Pressure >= MainGameRealisticPlanetData.AgeTwoPressure || s.polarLeft <= 0;
                case "mining": return FoundedMiningCamps(false) >= 1 && PlanetMaterialsMined + 0.0001f >= MainGameWorksData.MiningGoalMaterials && !BigStructuresLocked;
                case "thaw": return r.WaterStands && r.WaterCover >= 1.0;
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
                default: return false;
            }
        }

        string RealisticNext(MainGamePlanetProject p, string action) =>
            IsProjectResearchUnlocked(p) ? action : ProjectResearchLockReason(p);

        string RealisticGoalProgress(MainGameWorksData.GoalDef g)
        {
            var r = realisticPlanet;
            var s = r.S;
            string T = $"{s.temperature:0.0}°C";
            string O = MainGameRealisticWorks.Pa(s.o2);
            string Works() => Built(MainGamePlanetProject.OxygenWorks) > 0
                ? $"{Built(MainGamePlanetProject.OxygenWorks)} Oxygen Works running; more works add O2 faster."
                : "Build Oxygen Works in PROJECTS.";
            switch (g.Key)
            {
                case "warming":
                    if (!IsProjectResearchUnlocked(MainGamePlanetProject.GreenhouseFactory))
                        return $"Warm the planet to −50°C (now {T}). {ProjectResearchLockReason(MainGamePlanetProject.GreenhouseFactory)}";
                    return $"Warm the planet to −50°C (now {T}). Build Greenhouse-Gas Factories on the colony map; each adds 1 Mt of C3F8 a year.";
                case "polar":
                    return $"Release polar CO2 to 1,200 Pa (now {MainGameRealisticWorks.Pa(r.Pressure)}). "
                        + RealisticNext(MainGamePlanetProject.PolarRelease, "Found a polar camp, then build Polar CO2 release.");
                case "mining":
                {
                    int camps = FoundedMiningCamps(false);
                    string campPart = camps == 0 ? "Found Tharsis Highlands (or Hellas Lowland) mining camp" : $"{camps} mining camp{(camps == 1 ? "" : "s")} founded";
                    return $"Local mining & supply: {campPart}; {PlanetMaterialsMined:0}/{MainGameWorksData.MiningGoalMaterials:0} Materials supplied; EARTH {MainGameEarthDependence.DependencePercent(this)}% (needs <{MainGameDependenceContractData.BigStructureMaxPercent}%).";
                }
                case "thaw":
                    return $"Reach 0°C with 1% standing water (now {T}, {r.WaterCover:0.0}%). " + RealisticWarmHint();
                case "plants":
                    if (!MicrobesSeeded) return "Seed microbes first. " + RealisticNext(MainGamePlanetProject.SeedMicrobes, "Start Seed microbes in PROJECTS.");
                    if (s.o2 < MainGameRealisticPlanetData.PlantMinO2) return $"Plants need 100 Pa of O2 (now {O}). {Works()}";
                    if (s.soil <= 0) return $"Plants need clean soil. Microbes clean it from 20% cover (now {s.microbes:0.0}%).";
                    return "Seed the first outdoor plants. " + RealisticNext(MainGamePlanetProject.SeedPlants, "Start Seed plants in PROJECTS.");
                case "living":
                    return $"A living planet: O2 13 kPa (now {O}), CO2 under 1 kPa (now {MainGameRealisticWorks.Pa(s.co2)}), 15°C (now {T}), "
                        + $"8% water (now {r.WaterCover:0.0}%), 70% plants (now {s.plants:0.0}%), 70% clean soil (now {s.soil:0.0}%), "
                        + $"{MainGameWorksData.WinPopulation} crew (now {PopulationTotal}).";
            }
            switch (g.Meter)
            {
                case 'T': return $"{g.Title} (now {T}). {RealisticWarmHint()}";
                case 'O': return $"{g.Title} (now {O}). {Works()}";
                case 'W': return $"{g.Title} (now {r.WaterCover:0.0}%). Ice melts on its own above 0°C.";
                case 'C': return $"{g.Title} (now {s.plants:0.0}%). Plants spread 0.01% a year.";
                case 'S': return $"{g.Title} (now {s.soil:0.0}%). " + (MicrobesSeeded ? "Microbes clean the soil over time." : RealisticNext(MainGamePlanetProject.SeedMicrobes, "Seed microbes in PROJECTS."));
                default: return g.Title;
            }
        }

        string RealisticWarmHint()
        {
            int nano = Built(MainGamePlanetProject.NanorodLoft) + Queued(MainGamePlanetProject.NanorodLoft);
            if (nano < MainGameRealisticPlanetData.NanorodMax)
                return RealisticNext(MainGamePlanetProject.NanorodLoft, $"Build a Nanorod loft ({nano}/{MainGameRealisticPlanetData.NanorodMax}).");
            return "Add Greenhouse-Gas Factories to warm faster.";
        }

        List<string> RealisticShiftWhy()
        {
            var w = new List<string>();
            if (!TerraformChapterActive) return w;
            var r = realisticPlanet;
            var i = RealisticPlanetInputs();
            if (i.GhgFactories == 0 && i.NanorodLofts == 0)
                w.Add($"Temperature is {r.S.temperature:0}°C: no warming project is running. Build a Greenhouse-Gas Factory.");
            if (!r.LiquidWaterPossible)
                w.Add($"Water cannot stand yet: it needs 0°C (now {r.S.temperature:0}°C).");
            return w;
        }

        List<WinMeter> RealisticWinMeters()
        {
            var r = realisticPlanet;
            var s = r.S;
            var L = new List<WinMeter>();
            void Add(string name, string now, string target, double prog, bool met, string push) =>
                L.Add(new WinMeter { Name = name, Now = now, Target = target, Progress = Mathf.Clamp01((float)prog), Met = met, Pushers = push });
            Add("Oxygen", MainGameRealisticWorks.Pa(s.o2), "13 kPa", s.o2 / MainGameRealisticPlanetData.WinO2, s.o2 >= MainGameRealisticPlanetData.WinO2,
                $"{ProjectState(MainGamePlanetProject.OxygenWorks)} (0.036 Pa a year each) and the biosphere (up to 0.2 Pa a year).");
            Add("CO2", MainGameRealisticWorks.Pa(s.co2), "under 1 kPa", s.co2 < 1000 ? 1 : 1000 / s.co2, s.co2 < MainGameRealisticPlanetData.WinCo2Max,
                "Microbes, lichen and plants turn CO2 into oxygen.");
            Add("Temperature", $"{s.temperature:0.0}°C", "15°C", (s.temperature + 60) / 75, s.temperature >= MainGameRealisticPlanetData.WinTemperature,
                $"{ProjectState(MainGamePlanetProject.GreenhouseFactory)} (1 Mt C3F8 a year each), {ProjectState(MainGamePlanetProject.NanorodLoft)}.");
            Add("Water", $"{r.WaterCover:0.0}%", "8%", r.WaterCover / 8, r.WaterCover >= 8, "Ice melts on its own at 0°C or warmer.");
            Add("Clean soil", $"{s.soil:0.0}%", "70%", s.soil / 70, s.soil >= 70, $"{ProjectState(MainGamePlanetProject.SeedMicrobes)}: microbes clean soil once they cover 20%.");
            Add("Plants", $"{s.plants:0.0}%", "70%", s.plants / 70, s.plants >= 70, $"{ProjectState(MainGamePlanetProject.SeedPlants)}: plants spread 0.01% a year.");
            Add("Air pressure", MainGameRealisticWorks.Pa(r.Pressure), "no target", 1, true,
                "Breathing depends on O2 and CO2, not total pressure. Nitrogen is scarce on Mars, so fire risk stays high.");
            Add("People", $"{PopulationTotal}", $"{MainGameWorksData.WinPopulation}", PopulationTotal / (double)MainGameWorksData.WinPopulation, PopulationTotal >= MainGameWorksData.WinPopulation,
                "Colony ships and Mars-born generations need free beds and food.");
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

        string RealisticMissionTitle(MainGameCriticalMissionDef m) => m.Era == MarsEra.GreenFrontier ? "Oxygen for Plants" : m.Title;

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
