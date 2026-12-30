using System;
using RD = GameDevTV.RTS.MainGame.MainGameRealisticPlanetData;
using A1 = GameDevTV.RTS.MainGame.MainGameAgeOneMission;
using PJ = GameDevTV.RTS.MainGame.MainGamePlanetProject;
using RI = GameDevTV.RTS.MainGame.MainGameResearchId;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>HGW-409: Age II-V critical mission steps on the DeBenedictis planet model. Guidance only; rates, costs and research locks are unchanged.</summary>
    public static class MainGameLaterAgeMissions
    {
        static MainGameRealisticPlanet P(MainGameColony c) => c.RealisticPlanet;
        static MainGameRealisticPlanetSave S(MainGameColony c) => c.RealisticPlanet.S;
        static int Have(MainGameColony c, PJ p) => c.Built(p) + c.Queued(p);
        static string Pa(double v) => MainGameRealisticWorks.Pa(v);
        static string Pop(long v) => MainGameEraData.FormatPopulation(v);
        static bool Gate(MainGameColony c) => c.HasNextEra ? c.EraGateMet(c.NextEra) : c.LivingPlanetWon;

        static MainGameMissionStepDef Step(string id, string title, int phase, Func<MainGameColony, bool> done, Func<MainGameColony, MainGameMissionGuide> guide) =>
            new MainGameMissionStepDef { Id = id, Title = title, Phase = phase, AtHome = false, Done = c => Gate(c) || done(c), Guide = guide };

        public static MainGameMissionGuide Next(MainGameColony c, MainGameCriticalMissionDef m)
        {
            if (c.LivingPlanetWon)
                return new MainGameMissionGuide { Act = MainGameMissionAct.None, Text = "Mars is a living planet. Keep building freely.", StepId = "won", StepIndex = m.Steps.Length, Phase = 2 };
            for (int i = 0; i < m.Steps.Length; i++)
            {
                var s = m.Steps[i];
                if (s.Done(c)) continue;
                var g = s.Guide(c);
                if (Safeguard(c, s.Id, g, out var guard)) g = guard;
                if (c.ActiveCampIndex != 0 && NeedsHome(c, g))
                    g = new MainGameMissionGuide { Act = MainGameMissionAct.HomeCamp, Sector = 0, Text = "Return to Landing Basin: " + g.Text };
                g.StepId = s.Id; g.StepIndex = i; g.Phase = s.Phase;
                return g;
            }
            return new MainGameMissionGuide { Act = MainGameMissionAct.Wait, Text = m.Title + " is complete. Advance time on the Globe.",
                StepId = "done", StepIndex = m.Steps.Length, Phase = 2 };
        }

        static bool NeedsHome(MainGameColony c, MainGameMissionGuide g)
        {
            switch (g.Act)
            {
                case MainGameMissionAct.Build:
                case MainGameMissionAct.Research:
                case MainGameMissionAct.Repair:
                case MainGameMissionAct.Cable:
                case MainGameMissionAct.Rover:
                case MainGameMissionAct.Hopper:
                case MainGameMissionAct.Sector:
                case MainGameMissionAct.Materials:
                    return true;
                case MainGameMissionAct.Project:
                    return c.GetStock(MainGameResourceId.Minerals) < MainGameWorksData.Def(g.Project).Cost;
                case MainGameMissionAct.None:
                    return g.Building != MainGameBuildingId.None;
                default:
                    return false;
            }
        }

        // ── Steps ──

        // ── Shared with Age I ──
        internal static int HaveProject(MainGameColony c, PJ p) => Have(c, p);
        internal static bool Covers(MainGameColony c, double goal) => FleetCovers(c, goal);
        internal static MainGameMissionGuide ProjectStep(MainGameColony c, PJ p, string purpose) => Project(c, p, purpose);
        internal static MainGameMissionGuide WarmStep(MainGameColony c, double goal, string why) => Warm(c, goal, why);
        internal static MainGameMissionGuide GrowStep(MainGameColony c, long goal) => Grow(c, goal, null);

        public static MainGameMissionStepDef[] AgeTwo() => new[]
        {
            Step("microbe_research", "Microbe Seeding", 0, c => A1.R(c, RI.MicrobeSeeding) || Have(c, PJ.SeedMicrobes) > 0, c => Research(c, RI.MicrobeSeeding)),
            Step("thaw", "Meltwater", 0, c => P(c).WaterStands || Have(c, PJ.SeedMicrobes) > 0, c => Warm(c, RD.MeltStartC, "meltwater")),
            Step("microbes", "Pioneer Microbes", 0, c => Have(c, PJ.SeedMicrobes) > 0, c => Project(c, PJ.SeedMicrobes, "to start life and clean the soil")),
            Step("hopper", "Hopper", 1, c => c.HasHopper || PolarCamp(c), c => Vehicle(c, MainGameVehicle.Hopper)),
            Step("polar_camp", "Polar Camp", 1, PolarCamp, c => Found(c, PolarSector(c), "Found the polar camp at ")),
            Step("polar_station", "Polar CO2 Station", 1, c => Have(c, PJ.PolarRelease) > 0 || c.PolarReleaseRunning,
                c => Project(c, PJ.PolarRelease, "to release the CO2 frozen at the pole")),
            Step("aerogel", "Aerogel Cover", 1, c => Have(c, PJ.AerogelCover) > 0, c => Project(c, PJ.AerogelCover, "to keep local farms warm")),
            Step("dome", "Oxygen Dome", 1, c => Have(c, PJ.OxygenDome) > 0, c => Project(c, PJ.OxygenDome, "for breathable air indoors and room for 10,000 people")),
            Step("diatoms", "Diatoms", 1, c => Have(c, PJ.SeedDiatoms) > 0, c => Project(c, PJ.SeedDiatoms, "to make oxygen in the lakes")),
            Step("microbes20", "20% Microbes", 1, c => S(c).microbes >= RD.AgeTwoMicrobes,
                c => Wait(c, $"Microbes {S(c).microbes:0.0}% of 20%", SpreadYears(S(c).microbes, RD.AgeTwoMicrobes, RD.MicrobeGrowth, RD.MicrobeCap))),
            Step("diatoms10", "10% Diatoms", 1, c => S(c).diatoms >= RD.AgeTwoDiatoms,
                c => c.DiatomsSeeded ? Wait(c, $"Diatoms {S(c).diatoms:0.0}% of 10%", SpreadYears(S(c).diatoms, RD.AgeTwoDiatoms, RD.DiatomGrowth, RD.DiatomCap)) : Building(c, PJ.SeedDiatoms)),
            Step("polar_running", "Polar CO2 Flowing", 1, c => c.PolarReleaseRunning, c => Building(c, PJ.PolarRelease)),
            Step("industry", "Local Industry", 2, c => Industry(c) || LocalIndustry(c).Act == MainGameMissionAct.Wait, LocalIndustry),
            Step("institution", "First Martian Institution", 2,
                c => c.HasInstitution(MartianInstitutionFlags.FirstMarsBorn) || c.HasInstitution(MartianInstitutionFlags.MartianCalendar) || c.PlanetaryPopulation >= 100,
                c => Grow(c, 100, "Martian Calendar & Timekeeping is founded at 100 people")),
            Step("population", "Mars Pop 1,000", 2, c => c.PlanetaryPopulation >= MainGameEraData.EraMinPopulation(MarsEra.AtmosphericDawn),
                c => Grow(c, MainGameEraData.EraMinPopulation(MarsEra.AtmosphericDawn), null)),
        };

        public static MainGameMissionStepDef[] AgeThree() => new[]
        {
            Step("works", "Oxygen Works", 0, c => Have(c, PJ.OxygenWorks) > 0 || S(c).o2 >= RD.LichenMinO2
                || c.GetStock(MainGameResourceId.Minerals) < MainGameWorksData.Def(PJ.OxygenWorks).Cost,
                c => Project(c, PJ.OxygenWorks, "to help through the slow early stretch")),
            Step("oxygen800", "800 Pa Oxygen", 0, c => S(c).o2 >= RD.LichenMinO2 || Have(c, PJ.SeedLichen) > 0,
                c => Oxygen(c, RD.LichenMinO2, "Lichen and moss need 800 Pa of oxygen")),
            Step("lichen", "Lichen and Moss", 1, c => Have(c, PJ.SeedLichen) > 0, c => Project(c, PJ.SeedLichen, "to spread lichen and moss")),
            Step("soil70", "70% Clean Soil", 1, c => S(c).soil >= RD.AgeThreeSoil, c => Soil(c, RD.AgeThreeSoil)),
            Step("lichen10", "10% Lichen and Moss", 1, c => S(c).lichen >= RD.AgeThreeLichen, c => Lichen(c, RD.AgeThreeLichen)),
            Step("institution", "Olympus Technical Institute", 2,
                c => c.HasInstitution(MartianInstitutionFlags.OlympusTechInstitute) || c.HasInstitution(MartianInstitutionFlags.MartianCharterOfRights) || c.EarthDropsPhasedOut
                    || c.PlanetaryPopulation >= 1_000,
                c => Grow(c, 1_000, "Olympus Technical Institute is founded at 1,000 people")),
            Step("population", "Mars Pop 25,000", 2, c => c.PlanetaryPopulation >= MainGameEraData.EraMinPopulation(MarsEra.GreenFrontier),
                c => Grow(c, MainGameEraData.EraMinPopulation(MarsEra.GreenFrontier), null)),
        };

        public static MainGameMissionStepDef[] AgeFour() => new[]
        {
            Step("crops_research", "Outdoor Crops", 0, c => A1.R(c, RI.OutdoorCrops) || Have(c, PJ.SeedPlants) > 0, c => Research(c, RI.OutdoorCrops)),
            Step("plants", "First Plants", 0, c => Have(c, PJ.SeedPlants) > 0, c => Project(c, PJ.SeedPlants, "to grow the first outdoor plants")),
            Step("plants50", "50% Plants", 0, c => S(c).plants >= RD.AgeFourPlants, c => Plants(c, RD.AgeFourPlants)),
            Step("oxygen3", "3 kPa Oxygen", 1, c => S(c).o2 >= RD.AgeFourO2, c => Oxygen(c, RD.AgeFourO2)),
            Step("institution", "Tharsis Agricultural Guilds", 2,
                c => c.HasInstitution(MartianInstitutionFlags.TharsisAgriGuilds) || c.HasInstitution(MartianInstitutionFlags.VallesCulturalRenaissance)
                    || c.PlanetaryPopulation >= 25_000 && (c.HasOutdoorPlants || c.PlantCover >= 5f),
                c => Grow(c, 25_000, "Tharsis Agricultural Guilds are founded at 25,000 people")),
            Step("population", "Mars Pop 250,000", 2, c => c.PlanetaryPopulation >= MainGameEraData.EraMinPopulation(MarsEra.LivingWorld),
                c => Grow(c, MainGameEraData.EraMinPopulation(MarsEra.LivingWorld), null)),
        };

        public static MainGameMissionStepDef[] AgeFive() => new[]
        {
            Step("soil70", "70% Clean Soil", 0, c => S(c).soil >= RD.WinSoil, c => Soil(c, RD.WinSoil)),
            Step("plants70", "70% Plants", 0, c => S(c).plants >= RD.WinPlants, c => Plants(c, RD.WinPlants)),
            Step("forests", "Crops and Forests", 0, c => S(c).o2 >= RD.CropMinO2, c => Oxygen(c, RD.CropMinO2, "Crops and forests need 6 kPa of oxygen")),
            Step("water5", "5% Water", 0, c => P(c).WaterCover >= RD.WinWater, c => Water(c, RD.WinWater)),
            Step("oxygen10", "10 kPa Oxygen", 1, c => S(c).o2 >= RD.WinO2,
                c => c.PopulationTotal < MainGameWorksData.WinPopulation && CrewNeedsAction(c) && !c.NeedsMoreAerosol ? Crew(c) : Oxygen(c, RD.WinO2)),
            Step("temperature", "−5°C", 1, c => S(c).temperature >= RD.WinTemperature, c => Warm(c, RD.WinTemperature, "a living planet")),
            Step("co2", "CO2 under 1 kPa", 1, c => S(c).co2 < RD.WinCo2Max,
                c => Wait(c, $"CO2 {Pa(S(c).co2)}, needs to fall under 1 kPa as life uses it", (S(c).co2 - RD.WinCo2Max) / Math.Max(0.01, O2Rate(c)))),
            Step("crew", "48 Crew", 2, c => c.PopulationTotal >= MainGameWorksData.WinPopulation, Crew),
        };

        // ── Guide builders ──

        static int SpeedFor(MainGameColony c, double years)
        {
            var speeds = MainGameLongStepData.FastSpeeds;
            int open = 0;
            foreach (var s in speeds) if (c.CurrentEra >= s.from) open++;
            if (open == 0) return 0;
            // Aim for roughly 10-20 seconds of fast-forward.
            int pick = 0;
            for (int i = 0; i < open; i++)
                if (years >= speeds[i].daysPerSec / 365.0 * 1.5) pick = i;
            return pick + 1;
        }

        static MainGameMissionGuide Wait(MainGameColony c, string what, double years)
        {
            string eta = years >= 1 ? $", about {years:N0} yr{(years >= 1.5 ? "s" : "")} left" : "";
            int sp = years >= 1 ? SpeedFor(c, years) : 0;
            string how = sp > 0 ? $"fast-forward on the Globe at {MainGameLongStepData.FastSpeeds[sp - 1].label}" : "advance time on the Globe";
            return new MainGameMissionGuide { Act = MainGameMissionAct.Wait, Speed = sp, Text = $"{what}{eta} — {how}" };
        }

        static MainGameMissionGuide Research(MainGameColony c, RI id)
        {
            if (c.ActiveCampIndex == 0 && c.ScienceLabCount == 0)
            {
                if (c.CountSitesOf(MainGameBuildingId.ScienceLab) > 0) return A1.Wait("Science Lab is being built — advance time on the Globe");
                return A1.Build(c, MainGameBuildingId.ScienceLab, "Science Lab", "Build a Science Lab to research " + MainGameResearch.DisplayName(id));
            }
            if (c.ActiveCampIndex == 0 && A1.Fix(c, MainGameBuildingId.ScienceLab, out var f) && f.Act == MainGameMissionAct.Repair) return f;
            return A1.Research(id, c);
        }

        static double JobLeft(MainGameColony c, PJ p)
        {
            double best = -1;
            foreach (var j in c.WorksJobs) if (j.Project == p && (best < 0 || j.YearsLeft < best)) best = j.YearsLeft;
            return best;
        }

        static MainGameMissionGuide Building(MainGameColony c, PJ p)
        {
            double y = Math.Max(0, JobLeft(c, p));
            return Wait(c, $"{MainGameWorksData.Def(p).Name} under way", y);
        }

        /// <summary>The next concrete action toward starting a project, or the wait for it to finish.</summary>
        static MainGameMissionGuide Project(MainGameColony c, PJ p, string purpose)
        {
            var d = MainGameWorksData.Def(p);
            if (c.Queued(p) > 0) return Building(c, p);
            var req = MainGameColony.RequiredResearchForProject(p);
            if (req != RI.None && !A1.R(c, req)) return Research(c, req);
            var s = S(c);
            var r = P(c);
            switch (p)
            {
                case PJ.SeedMicrobes:
                    if (!r.CanSeedMicrobes) return Warm(c, RD.MeltStartC, "meltwater");
                    break;
                case PJ.OxygenDome:
                    if (!c.MicrobesSeeded) return Have(c, PJ.SeedMicrobes) > 0 ? Building(c, PJ.SeedMicrobes) : Project(c, PJ.SeedMicrobes, "to start life");
                    if (!r.WaterStands) return Warm(c, RD.MeltStartC, "meltwater");
                    break;
                case PJ.SeedDiatoms:
                    if (!c.MicrobesSeeded) return Have(c, PJ.SeedMicrobes) > 0 ? Building(c, PJ.SeedMicrobes) : Project(c, PJ.SeedMicrobes, "to start life");
                    if (!r.WaterStands) return Warm(c, RD.MeltStartC, "meltwater");
                    if (s.microbes < RD.DiatomMinMicrobes)
                        return Wait(c, $"Diatoms need 5% microbes (now {s.microbes:0.0}%)", SpreadYears(s.microbes, RD.DiatomMinMicrobes, RD.MicrobeGrowth, RD.MicrobeCap));
                    break;
                case PJ.SeedLichen:
                    if (!c.MicrobesSeeded) return Have(c, PJ.SeedMicrobes) > 0 ? Building(c, PJ.SeedMicrobes) : Project(c, PJ.SeedMicrobes, "to start life");
                    if (!r.WaterStands) return Warm(c, RD.MeltStartC, "meltwater");
                    if (s.microbes < RD.LichenMinMicrobes)
                        return Wait(c, $"Lichen and moss need 10% microbes (now {s.microbes:0.0}%)", SpreadYears(s.microbes, RD.LichenMinMicrobes, RD.MicrobeGrowth, RD.MicrobeCap));
                    if (s.o2 < RD.LichenMinO2) return Oxygen(c, RD.LichenMinO2, "Lichen and moss need 800 Pa of oxygen");
                    break;
                case PJ.AerosolExpansion:
                    if (c.Built(PJ.NanorodLoft) == 0) return Project(c, PJ.NanorodLoft, "for +30°C using graphene made from CO2 air");
                    break;
                case PJ.SeedPlants:
                    if (!c.DiatomsSeeded) return Project(c, PJ.SeedDiatoms, "to prepare for plants");
                    if (!r.WaterStands) return Warm(c, RD.MeltStartC, "meltwater");
                    if (s.temperature < RD.PlantMinC) return Warm(c, RD.PlantMinC, "plants");
                    if (s.lichen < RD.PlantMinLichen) return Lichen(c, RD.PlantMinLichen);
                    if (s.diatoms < RD.PlantMinDiatoms)
                        return Wait(c, $"Plants need 10% diatoms (now {s.diatoms:0.0}%)", SpreadYears(s.diatoms, RD.PlantMinDiatoms, RD.DiatomGrowth, RD.DiatomCap));
                    if (s.o2 < RD.PlantMinO2) return Oxygen(c, RD.PlantMinO2, "Plants need 2 kPa of oxygen");
                    if (s.soil <= 0) return Wait(c, "Plants need clean soil; microbes are cleaning it", 1);
                    break;
                case PJ.PolarRelease:
                    if (c.MissionPolarCamps == 0) return Found(c, PolarSector(c), "Found the polar camp at ");
                    break;
                case PJ.OxygenWorks:
                    if (!r.WaterStands) return Warm(c, RD.MeltStartC, "meltwater");
                    break;
            }
            if (MainGameColony.IsBigPlanetStructure(p) && c.BigStructuresLocked) return Independence(c, d.Name);
            if (c.GetStock(MainGameResourceId.Minerals) < d.Cost) return A1.Materials(c, d.Cost, d.Name);
            string why = c.WhyCannotStartProject(p);
            if (why.Length > 0) return A1.Wait($"{d.Name}: {why}");
            return new MainGameMissionGuide { Act = MainGameMissionAct.Project, Project = p,
                Text = $"Start {d.Name} in PROJECTS ({d.Cost} Mat) {purpose}" };
        }

        static MainGameMissionGuide Independence(MainGameColony c, string what)
        {
            var g = A1.Independence(c);
            string head = $"EARTH {MainGameEarthDependence.DependencePercent(c)}% → under 50% for {what}: ";
            int cut = g.Text.IndexOf("left): ", StringComparison.Ordinal);
            string body = cut >= 0 ? g.Text.Substring(cut + 7) : g.Text;
            g.Text = head + body;
            return g;
        }

        static MainGameMissionGuide Vehicle(MainGameColony c, MainGameVehicle v)
        {
            bool hop = v == MainGameVehicle.Hopper;
            if (hop && !c.HasRover) return Vehicle(c, MainGameVehicle.PressurizedRover);
            var node = hop ? RI.Hopper : RI.PressurizedRover;
            if (!A1.R(c, node)) return Research(c, node);
            string name = hop ? "Hopper" : "Pressurized Rover";
            MainGameColony.VehicleCost(v, out int iron, out int mats);
            int haveIron = c.GetStock(MainGameResourceId.Iron);
            if (haveIron < iron)
            {
                if (c.ActiveCampIndex == 0 && A1.Fix(c, MainGameBuildingId.RegolithProcessor, out var f)) return f;
                return A1.Wait($"Need {iron - haveIron} more Iron for the {name} — advance time while the Regolith Processor makes it");
            }
            if (c.GetStock(MainGameResourceId.Minerals) < mats) return A1.Materials(c, mats, "the " + name);
            return new MainGameMissionGuide { Act = hop ? MainGameMissionAct.Hopper : MainGameMissionAct.Rover, Sector = hop ? PolarSector(c) : 0,
                Text = $"Build the {name} on the Globe ({iron} Iron + {mats} Mat)" + (hop ? " to reach the polar cap" : "") };
        }

        static MainGameMissionGuide Found(MainGameColony c, int i, string lead)
        {
            if (i < 0) return A1.Wait("No sector is left to found — advance time on the Globe");
            var s = c.PlanetSectors[i];
            string name = s.Def.Name;
            if (s.TravelShiftsLeft > 0) return A1.Wait($"The crew is on the way to {name} — advance time on the Globe");
            if (c.IsSectorRivalClaimed(i))
                return new MainGameMissionGuide { Act = MainGameMissionAct.Sector, Sector = i, Text = $"Helios holds {name}. Contest Sector to take it back." };
            var v = MainGameColony.VehicleFor(i);
            if (!c.HasVehicle(v)) return Vehicle(c, v);
            if (c.Roster.Count - MainGamePlanetData.CampCrew < MainGamePlanetData.HomeMinimumCrew)
            {
                int need = MainGamePlanetData.HomeMinimumCrew + MainGamePlanetData.CampCrew;
                if (c.BedsReadyOrComing() <= c.Colonists + 1)
                    return A1.Build(c, MainGameBuildingId.Habitat, "Modular Habitat Dome", $"Need {need} crew to found {name} (have {c.Roster.Count}): build a Habitat Dome");
                return A1.Wait($"Need {need} crew to found {name} (have {c.Roster.Count}) — advance time for new colonists");
            }
            c.TripFuel(i, false, out int ch4, out int o2);
            int haveC = c.GetStock(MainGameResourceId.Methane), haveO = c.GetStock(MainGameResourceId.Oxidizer);
            if (haveC < ch4 || haveO < o2)
            {
                string fuel = $"Fuel {haveC}/{ch4} methane, {haveO}/{o2} oxygen";
                if (c.ActiveCampIndex == 0)
                {
                    if (!c.IsBuiltOrBuilding(MainGameBuildingId.Co2Collector)) return A1.Build(c, MainGameBuildingId.Co2Collector, "CO2 Collector", fuel + ": build a CO2 Collector");
                    if (!c.IsBuiltOrBuilding(MainGameBuildingId.SabatierPlant)) return A1.Build(c, MainGameBuildingId.SabatierPlant, "Sabatier Plant", fuel + ": build a Sabatier Plant");
                    if (A1.Fix(c, MainGameBuildingId.Co2Collector, out var f1)) return f1;
                    if (A1.Fix(c, MainGameBuildingId.SabatierPlant, out var f2)) return f2;
                    if (c.MissionSpareIce < MainGameData.SabatierIcePerWeek && c.CountSitesOf(MainGameBuildingId.Aquifer) == 0 && c.HasOpenSurveyedAquiferDeposit())
                        return A1.Build(c, MainGameBuildingId.Aquifer, "Water Ice Aquifer", fuel + ": the Sabatier Plant needs spare ice — build a Water Ice Aquifer");
                }
                return A1.Wait(fuel + " — advance time while the Sabatier Plant makes it");
            }
            int down = v == MainGameVehicle.Hopper ? c.HopperRepairShifts : c.RoverRepairShifts;
            if (down > 0) return A1.Wait($"The {MainGameColony.VehicleName(v)} is being repaired — advance time on the Globe");
            if (c.GetStock(MainGameResourceId.Minerals) < MainGamePlanetData.CampMaterialsCost) return A1.Materials(c, MainGamePlanetData.CampMaterialsCost, "the " + name + " camp");
            if (c.AvailableRations < MainGamePlanetData.CampRationsPacked)
                return A1.Wait($"Need {MainGamePlanetData.CampRationsPacked} rations for the {name} crew (have {c.AvailableRations}) — advance time on the Globe");
            if (c.MissionIdleCrew < MainGamePlanetData.CampCrew)
                return A1.Wait($"Need {MainGamePlanetData.CampCrew} idle crew for {name} (have {c.MissionIdleCrew}) — advance time on the Globe");
            return new MainGameMissionGuide { Act = MainGameMissionAct.Sector, Sector = i, Text = lead + name };
        }

        // ── Age II ──

        static bool PolarCamp(MainGameColony c) => c.MissionPolarCamps > 0 || Have(c, PJ.PolarRelease) > 0 || c.PolarReleaseRunning;

        public static int PolarSector(MainGameColony c)
        {
            int best = -1;
            for (int i = 1; i < c.PlanetSectors.Count; i++)
            {
                var s = c.PlanetSectors[i];
                if (s.Def.Specialty != MainGameSectorSpecialty.PolarIce || s.Founded) continue;
                if (s.TravelShiftsLeft > 0) return i;
                if (!c.MissionNextToCamp(i)) continue;
                if (best < 0 || (c.IsSectorRivalClaimed(best) && !c.IsSectorRivalClaimed(i))) best = i;
            }
            return best >= 0 ? best : 1;
        }

        static int OpenSector(MainGameColony c)
        {
            int best = -1;
            for (int i = 1; i < c.PlanetSectors.Count; i++)
            {
                var s = c.PlanetSectors[i];
                if (s.Founded) continue;
                if (s.TravelShiftsLeft > 0) return i;
                if (!c.MissionNextToCamp(i) || c.IsSectorRivalClaimed(i)) continue;
                if (best < 0 || MainGameColony.VehicleFor(best) == MainGameVehicle.Hopper && MainGameColony.VehicleFor(i) != MainGameVehicle.Hopper) best = i;
            }
            return best;
        }

        static bool Industry(MainGameColony c) =>
            c.TerraformMilestone > MainGameWorksData.GoalIndex("mining")
            || c.FoundedMiningCamps(false) >= 1 && c.PlanetMaterialsMined + 0.0001f >= MainGameWorksData.MiningGoalMaterials && !c.BigStructuresLocked;

        static MainGameMissionGuide LocalIndustry(MainGameColony c)
        {
            if (c.FoundedMiningCamps(false) == 0) return Found(c, A1.MiningSector(c), "Found a mining camp at ");
            if (c.BigStructuresLocked) return Independence(c, "local industry");
            if (c.FoundedMiningCamps(true) == 0)
                for (int i = 1; i < c.PlanetSectors.Count; i++)
                {
                    var s = c.PlanetSectors[i];
                    var sp = s.Def.Specialty;
                    if (s.Founded && (sp == MainGameSectorSpecialty.MineralHighlands || sp == MainGameSectorSpecialty.LowlandBasin))
                        return new MainGameMissionGuide { Act = MainGameMissionAct.Visit, Sector = i, Text = $"The {s.Def.Name} mining camp has stopped. Go there and get it working again." };
                }
            double left = MainGameWorksData.MiningGoalMaterials - c.PlanetMaterialsMined;
            return Wait(c, $"Local industry {c.PlanetMaterialsMined:0}/100 Materials", left / (MainGameWorksData.MiningMaterialsPerCampPerYear * Math.Max(1, c.FoundedMiningCamps(true))));
        }

        // ── Planet ──

        static double SpreadYears(double now, double goal, double r, double cap)
        {
            now = Math.Max(now, RD.SeedCover);
            if (now >= goal) return 0;
            goal = Math.Min(goal, cap * 0.999);
            return Math.Log(goal / (cap - goal) * ((cap - now) / now)) / r;
        }

        /// <summary>Whether the warming projects built or queued can reach <paramref name="goal"/>.</summary>
        static bool FleetCovers(MainGameColony c, double goal)
        {
            int nano = c.AerosolFleet;
            if (c.AerosolReach >= goal + 0.25) return true;
            int fleet = c.RealisticGhgOnline + c.GhgCommissioningCount + c.SupportedRemoteRigCount;
            return S(c).temperature >= goal && (fleet > 0 || nano > 0) && c.TemperatureTarget >= goal;
        }

        static MainGameMissionGuide Warm(MainGameColony c, double goal, string why)
        {
            if (Have(c, PJ.NanorodLoft) == 0 && !FleetCovers(c, goal)) return Project(c, PJ.NanorodLoft, "for +30°C using graphene made from CO2 air");
            if (c.Queued(PJ.NanorodLoft) > 0 && c.Built(PJ.NanorodLoft) == 0) return Building(c, PJ.NanorodLoft);
            if (!FleetCovers(c, goal) && c.AerosolFleet < RD.AerosolMax && (P(c).Ceiling >= goal || c.NeedsMoreAerosol))
                return Project(c, PJ.AerosolExpansion, "for more warming");
            if (c.Queued(PJ.AerosolExpansion) > 0 && c.TemperatureTarget < goal && P(c).Ceiling >= goal) return Building(c, PJ.AerosolExpansion);
            if (P(c).Ceiling < goal)
            {
                double need = S(c).o2 + Math.Max(0, RD.PressureFor(goal) - P(c).Pressure);
                return Oxygen(c, need, $"Thicker air is needed for {goal:0}°C");
            }
            double t = S(c).temperature;
            double target = Math.Max(goal + 0.5, c.TemperatureTarget);
            double y = t >= goal ? 1 : Math.Log((target - t) / (target - goal)) / RD.ThermalRatePerYear + RD.NanorodLifetimeYears;
            return Wait(c, $"Warm to {goal:0}°C for {why} (now {t:0.0}°C)", y);
        }

        static MainGameMissionGuide Water(MainGameColony c, double goal)
        {
            var r = P(c);
            if (S(c).temperature < RD.MeltStartC) return Warm(c, RD.MeltStartC, "meltwater");
            double gel = Math.Pow(goal / RD.CoverPerRootGel, 2);
            double total = Math.Max(1, S(c).ice + S(c).water);
            if (RD.LiquidShare(S(c).temperature) * total < gel)
            {
                double need = RD.MeltFullC;
                for (double k = -30; k <= RD.MeltFullC; k += 0.5) if (RD.LiquidShare(k) * total >= gel) { need = k; break; }
                return Warm(c, Math.Min(need, RD.WinTemperature), "more water");
            }
            double y = Math.Max(1, (gel - S(c).water) / RD.MeltPerYear);
            return Wait(c, $"Water {r.WaterCover:0.0}% of {goal:0}%", y);
        }

        static MainGameMissionGuide Soil(MainGameColony c, double goal)
        {
            if (!c.MicrobesSeeded) return Project(c, PJ.SeedMicrobes, "to clean the soil");
            double rate = Math.Max(0.05, RD.SoilCleanPerYear * Math.Max(S(c).microbes, 20) / RD.MicrobeCap);
            return Wait(c, $"Clean soil {S(c).soil:0}% of {goal:0}%", (goal - S(c).soil) / rate);
        }

        static MainGameMissionGuide Lichen(MainGameColony c, double goal)
        {
            if (!c.LichenSeeded) return Project(c, PJ.SeedLichen, "to spread lichen and moss");
            return Wait(c, $"Lichen and moss {S(c).lichen:0.0}% of {goal:0}%", SpreadYears(S(c).lichen, goal, RD.LichenGrowth, RD.LichenCap));
        }

        static MainGameMissionGuide Plants(MainGameColony c, double goal)
        {
            if (!c.PlantsSeeded) return Project(c, PJ.SeedPlants, "to grow outdoor plants");
            var s = S(c);
            if (s.temperature < RD.PlantMinC) return Warm(c, RD.PlantMinC, "plants");
            if (s.soil < goal && s.plants >= s.soil - 1) return Soil(c, goal);
            return Wait(c, $"Plants {s.plants:0}% of {goal:0}%", SpreadYears(s.plants, goal, RD.PlantGrowth, RD.PlantCap));
        }

        static double O2Rate(MainGameColony c) =>
            RD.BioO2PerYear * P(c).Biosphere + RD.WorksO2PerYear * c.Built(PJ.OxygenWorks);

        static MainGameMissionGuide Oxygen(MainGameColony c, double goal, string lead = null)
        {
            if (!c.MicrobesSeeded) return Project(c, PJ.SeedMicrobes, "to start making oxygen");
            if (!c.DiatomsSeeded && c.Queued(PJ.SeedDiatoms) == 0 && P(c).CanSeedDiatoms) return Project(c, PJ.SeedDiatoms, "to make more oxygen");
            if (c.NeedsMoreAerosol && c.Queued(PJ.AerosolExpansion) == 0) return Project(c, PJ.AerosolExpansion, "so Mars warms as the air thickens");
            if (Have(c, PJ.SeedLichen) == 0 && P(c).CanSeedLichen) return Project(c, PJ.SeedLichen, "to spread lichen and moss");
            if (c.CurrentEra >= MarsEra.GreenFrontier && Have(c, PJ.SeedPlants) == 0 && P(c).CanSeedPlants) return Project(c, PJ.SeedPlants, "to make most of the oxygen");
            double rate = Math.Max(0.05, O2Rate(c));
            // Plants still spreading will soon lift the rate.
            double expect = c.PlantsSeeded ? Math.Max(rate, RD.BioO2PerYear * 0.9 + RD.WorksO2PerYear * Have(c, PJ.OxygenWorks)) : rate;
            double y = (goal - S(c).o2) / expect;
            double best = expect + RD.WorksO2PerYear * (RD.OxygenWorksMax - Have(c, PJ.OxygenWorks));
            if (y > c.CriticalYearsLeft * 0.95 && (goal - S(c).o2) / best <= c.CriticalYearsLeft && Have(c, PJ.OxygenWorks) < RD.OxygenWorksMax && c.Queued(PJ.OxygenWorks) == 0
                && c.GetStock(MainGameResourceId.Minerals) >= MainGameWorksData.Def(PJ.OxygenWorks).Cost)
                return Project(c, PJ.OxygenWorks, "to add oxygen before the deadline");
            string what = lead != null ? $"{lead} (now {Pa(S(c).o2)})" : $"Oxygen {Pa(S(c).o2)} of {goal / 1000:0.#} kPa";
            return Wait(c, what, y);
        }

        // ── People ──

        static double GrowYears(MainGameColony c, long goal)
        {
            double p0 = Math.Max(1, c.PlanetaryPopulation);
            double cap = c.PlanetaryCapacity();
            double r = c.CurrentEra switch { MarsEra.FrontierLanding => 0.08, MarsEra.IndustrialOutposts => 0.09, MarsEra.AtmosphericDawn => 0.085, MarsEra.GreenFrontier => 0.07, _ => 0.055 };
            if (c.Satisfaction < 60) r *= c.Satisfaction >= 35 ? 0.6 : 0.15;
            if (p0 >= goal || cap <= goal) return 0;
            return Math.Log(goal / (cap - goal) * ((cap - p0) / p0)) / r;
        }

        static MainGameMissionGuide Grow(MainGameColony c, long goal, string institution)
        {
            long pop = c.PlanetaryPopulation;
            string head = institution != null ? $"{institution}: Mars Pop {Pop(pop)}/{Pop(goal)}" : $"Mars Pop {Pop(pop)}/{Pop(goal)}";
            if (pop >= goal) return A1.Wait(head + " — advance time on the Globe");
            if (c.Satisfaction < 35)
                return A1.Wait($"{head}: raise Satisfaction above 35 (now {c.Satisfaction}) so people arrive");
            if (c.PlanetaryCapacity() <= goal * 1.05)
            {
                if (c.CurrentEra >= MarsEra.IndustrialOutposts && Have(c, PJ.OxygenDome) < c.FoundedCampCount && c.MicrobesSeeded && P(c).WaterStands)
                    return Project(c, PJ.OxygenDome, $"to make room for more people ({head})");
                int open = OpenSector(c);
                if (open >= 0) return Found(c, open, $"{head}: found another camp at ");
            }
            if (institution == null)
            {
                string inst = c.CurrentEra switch { MarsEra.IndustrialOutposts => "Martian Calendar", MarsEra.AtmosphericDawn => "Olympus Institute", MarsEra.GreenFrontier => "Tharsis Guilds", _ => null };
                if (inst != null) head += $", {inst} founded";
            }
            return Wait(c, head, GrowYears(c, goal));
        }

        static bool CrewNeedsAction(MainGameColony c) =>
            c.ActiveCampIndex == 0 && (c.BedsReadyOrComing() <= c.Colonists || (!c.MissionFoodFor(c.Roster.Count + 1) && c.CountSitesOf(MainGameBuildingId.Greenhouse) == 0));

        static MainGameMissionGuide Crew(MainGameColony c)
        {
            string head = $"Crew {c.PopulationTotal}/{MainGameWorksData.WinPopulation}";
            if (c.BedsReadyOrComing() <= c.Colonists)
                return A1.Build(c, MainGameBuildingId.Habitat, "Modular Habitat Dome", $"{head}: build a Habitat Dome for more beds");
            if (!c.MissionFoodFor(c.Roster.Count + 1) && c.CountSitesOf(MainGameBuildingId.Greenhouse) == 0)
                return A1.Build(c, MainGameBuildingId.Greenhouse, "Solar Greenhouse", $"{head}: build a Solar Greenhouse to feed more crew");
            return Wait(c, $"{head}: colony ships and Mars-born children are coming", 10);
        }

        // ── Safeguards ──

        static bool Safeguard(MainGameColony c, string step, MainGameMissionGuide g, out MainGameMissionGuide guard) => FloodGuard(c, out guard);

        /// <summary>Hellas floods at 2% water unless protected; offer the levee as soon as the thaw is coming.</summary>
        internal static bool FloodGuard(MainGameColony c, out MainGameMissionGuide guard)
        {
            guard = default;
            if (c.Flooded || Have(c, PJ.LowlandLevee) + Have(c, PJ.HigherGround) > 0) return false;
            bool coming = c.FloodWarned || P(c).WaterStands || (Have(c, PJ.NanorodLoft) > 0 && S(c).temperature > RD.MeltStartC - 10);
            if (!coming || c.WhyCannotStartProject(PJ.LowlandLevee).Length > 0) return false;
            guard = new MainGameMissionGuide { Act = MainGameMissionAct.Project, Project = PJ.LowlandLevee,
                Text = $"Seas will flood Hellas at 2% water. Start Lowland levee in PROJECTS ({MainGameWorksData.Def(PJ.LowlandLevee).Cost} Mat)" };
            return true;
        }
    }
}
