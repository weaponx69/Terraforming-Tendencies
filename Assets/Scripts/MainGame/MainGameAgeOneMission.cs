using System;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>HGW-409: Age I critical mission steps. Guidance only; rates, costs and research locks are unchanged.</summary>
    public static class MainGameAgeOneMission
    {
        public static float WarmGoal => MainGameRealisticPlanetData.Enabled ? (float)MainGameRealisticPlanetData.AgeOneTemperature : -50f;
        public const float AirGoal = 0.015f;
        public const int MinGhgFactories = 3;

        internal static bool R(MainGameColony c, MainGameResearchId id) => c.Research != null && c.Research.IsUnlocked(id);
        static bool Has(MainGameColony c, MainGameBuildingId id) => c.IsBuiltOrBuilding(id);
        static bool Warmed(MainGameColony c) => c.PlanetTemperature >= WarmGoal;
        static bool Mining(MainGameColony c) => c.FoundedMiningCamps(false) > 0;
        static bool Independent(MainGameColony c) => c.DependenceTermMet || c.DependenceUnderTarget;

        public static bool IsGlobal(string id) => id == "warm" || id == "bake" || id == "nanorod" || id == "microbes";

        internal static MainGameMissionStepDef Step(string id, string title, int phase, Func<MainGameColony, bool> done, Func<MainGameColony, MainGameMissionGuide> guide) =>
            new MainGameMissionStepDef { Id = id, Title = title, Phase = phase, Done = done, Guide = guide };

        public static MainGameMissionStepDef[] Steps()
        {
            var all = LegacySteps();
            if (!MainGameRealisticPlanetData.Enabled) return all;
            var list = new System.Collections.Generic.List<MainGameMissionStepDef>();
            foreach (var s in all)
            {
                switch (s.Id)
                {
                    case "ghg":
                        list.Add(Step("nanorod", "Graphene Disk Loft", 1, c => Warmed(c) || MainGameLaterAgeMissions.HaveProject(c, MainGamePlanetProject.NanorodLoft) > 0
                            || MainGameLaterAgeMissions.Covers(c, MainGameRealisticPlanetData.AgeOneTemperature) || MineFirst(c, MainGamePlanetProject.NanorodLoft),
                            c => MainGameLaterAgeMissions.ProjectStep(c, MainGamePlanetProject.NanorodLoft, "for +30°C using graphene made from CO2 air")));
                        break;
                    case "warm":
                        list.Add(Step("warm", "Warm Mars about 30°C", 2, c => Warmed(c) && c.HasWarmingFacilityOnline(),
                            c => MainGameLaterAgeMissions.WarmStep(c, MainGameRealisticPlanetData.AgeOneTemperature, "Age II")));
                        list.Add(Step("microbes", "Pioneer Microbes", 2, c => MainGameLaterAgeMissions.HaveProject(c, MainGamePlanetProject.SeedMicrobes) > 0
                            || !c.RealisticPlanet.CanSeedMicrobes || c.GetStock(MainGameResourceId.Minerals) < MainGameWorksData.Def(MainGamePlanetProject.SeedMicrobes).Cost,
                            c => MainGameLaterAgeMissions.ProjectStep(c, MainGamePlanetProject.SeedMicrobes, "to start life in the ice-covered lakes")));
                        break;
                    case "bake": break;
                    case "population":
                        list.Add(Step("population", s.Title, 2, s.Done, c =>
                        {
                            var g = Population(c);
                            return g.Act == MainGameMissionAct.Wait && c.Satisfaction >= 40 ? MainGameLaterAgeMissions.GrowStep(c, MainGameEraData.EraMinPopulation(MarsEra.IndustrialOutposts)) : g;
                        }));
                        break;
                    default: list.Add(s); break;
                }
            }
            return list.ToArray();
        }

        /// <summary>Short of Materials with no mining camp: found the camp first, then come back to the project.</summary>
        static bool MineFirst(MainGameColony c, MainGamePlanetProject p) =>
            !Mining(c) && R(c, MainGameColony.RequiredResearchForProject(p)) && c.GetStock(MainGameResourceId.Minerals) < MainGameWorksData.Def(p).Cost;

        static MainGameMissionStepDef[] LegacySteps() => new[]
        {
            Step("waste", "Stabilize Camp", 0, c => Has(c, MainGameBuildingId.WasteRecycler),
                c => Build(c, MainGameBuildingId.WasteRecycler, "Waste Recycler", "Build Waste Recycler", false)),
            Step("lab", "Science Lab", 0, c => c.CountStanding(MainGameBuildingId.ScienceLab) > 0,
                c => c.CountSitesOf(MainGameBuildingId.ScienceLab) > 0
                    ? Wait("Science Lab is being built — advance time on the Globe")
                    : Build(c, MainGameBuildingId.ScienceLab, "Science Lab", "Build Science Lab", false)),
            Step("sabatier", "Sabatier Fuel", 0, c => R(c, MainGameResearchId.SabatierFuel) || Mining(c),
                c => Research(MainGameResearchId.SabatierFuel, c)),
            Step("fuel", "Fuel Production", 0,
                c => (Has(c, MainGameBuildingId.Co2Collector) && Has(c, MainGameBuildingId.SabatierPlant)) || (Mining(c) && Independent(c)),
                c => !Has(c, MainGameBuildingId.Co2Collector)
                    ? Build(c, MainGameBuildingId.Co2Collector, "CO2 Collector", "Build CO2 Collector for fuel")
                    : Build(c, MainGameBuildingId.SabatierPlant, "Sabatier Plant", "Build Sabatier Plant to make fuel")),
            Step("regolith", "Regolith Processor", 1, c => Has(c, MainGameBuildingId.RegolithProcessor),
                c => Build(c, MainGameBuildingId.RegolithProcessor, "Regolith Processor", "Build Regolith Processor")),
            Step("independence", "Earth Independence", 1, Independent, Independence),
            Step("ghg", "Greenhouse-Gas Factories", 1, GhgDone, Ghg),
            Step("rover", "Pressurized Rover", 2, c => c.HasRover || Mining(c), Rover),
            Step("mining", "Mining Camp", 2, Mining, MiningCamp),
            Step("warm", "First Warming", 2, c => c.TerraformMilestone >= 1, Warm),
            Step("bake", "Bake CO2", 2, c => MainGameRealisticPlanetData.Enabled || c.PlanetAtmosphere >= AirGoal, Bake),
            Step("population", "Mars Pop 50", 2, c => c.PlanetaryPopulation >= MainGameEraData.EraMinPopulation(MarsEra.IndustrialOutposts), Population),
        };

        /// <summary>Key buildings that broke or went dark while a later step is under way.</summary>
        public static bool Safeguard(MainGameColony c, string step, out MainGameMissionGuide g)
        {
            g = default;
            if (step == "waste" || step == "lab" || step == "sabatier" || step == "fuel" || step == "regolith" || step == "independence" || step == "ghg") return false;
            if (MainGameRealisticPlanetData.Enabled)
            {
                if (MainGameLaterAgeMissions.FloodGuard(c, out g)) return true;
                return Fix(c, MainGameBuildingId.RegolithProcessor, out g);
            }
            if (Fix(c, MainGameBuildingId.GhgFactory, out g, true)) return true;
            if (Fix(c, MainGameBuildingId.RegolithProcessor, out g)) return true;
            return false;
        }

        // ── Guide builders ──

        internal static MainGameMissionGuide Wait(string text) => new MainGameMissionGuide { Act = MainGameMissionAct.Wait, Text = text };

        internal static MainGameMissionGuide Research(MainGameResearchId id, MainGameColony c)
        {
            var now = c.MissionResearchPath(id);
            string name = MainGameResearch.DisplayName(now);
            string text = now == id ? "Research " + name : $"Research {name} (needed for {MainGameResearch.DisplayName(id)})";
            return new MainGameMissionGuide { Act = MainGameMissionAct.Research, Research = now, Text = text };
        }

        static string GenKey(MainGameBuildingId g) => g == MainGameBuildingId.SmallReactor ? "Small Nuclear Reactor" : g == MainGameBuildingId.Kilopower ? "Kilopower Unit" : g == MainGameBuildingId.Solar ? "Solar Array" : "Windmill";

        static MainGameBuildingId Generator(MainGameColony c)
        {
            var g = c.NextGeneratorToSuggest();
            if (g != MainGameBuildingId.Kilopower && R(c, MainGameResearchId.SmallNuclearReactor) && c.Unlocked.Contains(MainGameBuildingId.SmallReactor))
                return MainGameBuildingId.SmallReactor;
            if (g == MainGameBuildingId.None && c.Unlocked.Contains(MainGameBuildingId.Solar)) g = MainGameBuildingId.Solar;
            if (g == MainGameBuildingId.None) return g;
            var req = MainGameColony.RequiredResearchForBuilding(g);
            if (req != MainGameResearchId.None && !R(c, req)) return MainGameBuildingId.None;
            return g;
        }

        static MainGameMissionGuide Power(MainGameColony c, MainGameBuildingId g, string text) =>
            new MainGameMissionGuide { Act = MainGameMissionAct.Build, Building = g, CardKey = GenKey(g), Text = text };

        internal static MainGameMissionGuide Build(MainGameColony c, MainGameBuildingId id, string key, string text, bool checkPower = true)
        {
            var req = MainGameColony.RequiredResearchForBuilding(id);
            if (req != MainGameResearchId.None && req != MainGameResearchId.ScienceLab && !R(c, req) && !c.Unlocked.Contains(id)) return Research(req, c);
            if (checkPower)
            {
                int load = MainGameColony.LoadKwFor(id);
                int spare = c.ProjectedSupplyKw() - c.ProjectedLoadKw();
                if (load > 0 && spare < load)
                {
                    foreach (var tile in c.Board.Tiles)
                        if (tile.Building != MainGameBuildingId.None && MainGameData.Get(tile.Building).PowerOutput > 0 && c.NeedsRepairSignoff(tile.Index) && tile.Broken)
                            return new MainGameMissionGuide { Act = MainGameMissionAct.Repair, Tile = tile.Index, Building = tile.Building,
                                Text = $"Add power first: repair the broken {MainGameData.Get(tile.Building).DisplayName}" };
                    var g = Generator(c);
                    if (g != MainGameBuildingId.None)
                        return Power(c, g, $"Add power first: build a {GenKey(g)} ({MainGameData.Get(id).DisplayName} needs {load} kW, {Math.Max(0, spare)} kW spare)");
                }
            }
            return new MainGameMissionGuide { Act = MainGameMissionAct.Build, Building = id, CardKey = key, Text = text };
        }

        /// <summary>Repair, cable or power an offline key building. False when it is fine.</summary>
        internal static bool Fix(MainGameColony c, MainGameBuildingId id, out MainGameMissionGuide g, bool any = false)
        {
            g = default;
            int t = c.MissionOfflineBuilding(id, any);
            if (t < 0) return false;
            var tile = c.Board.At(t);
            string name = MainGameData.Get(id).DisplayName;
            if (tile.Broken)
            {
                if (c.NeedsRepairSignoff(t))
                {
                    g = new MainGameMissionGuide { Act = MainGameMissionAct.Repair, Tile = t, Building = id, Text = $"The {name} is broken. Approve its repair." };
                    return true;
                }
                g = Wait($"The {name} is being repaired — advance time on the Globe");
                return true;
            }
            if (c.CableWorkPending(t)) { g = Wait($"The cord crew is cabling the {name} — advance time on the Globe"); return true; }
            if (c.MissionCanCable(t))
            {
                g = new MainGameMissionGuide { Act = MainGameMissionAct.Cable, Tile = t, Building = id, Text = $"The {name} has no power. Cable it." };
                return true;
            }
            if (c.IsUnplugged(t) || c.PowerSwitchedOff(t))
            {
                g = new MainGameMissionGuide { Act = MainGameMissionAct.None, Tile = t, Building = id, Text = $"The {name} is switched off. Right-click it to turn it on." };
                return true;
            }
            if (c.GeneratorKwUnderConstruction() + c.GeneratorKwBeingCabled() > 0) { g = Wait($"New power for the {name} is on the way — advance time on the Globe"); return true; }
            var gen = Generator(c);
            if (gen == MainGameBuildingId.None) return false;
            g = Power(c, gen, $"The {name} has no power. Build a {GenKey(gen)}.");
            return true;
        }

        internal static MainGameMissionGuide Materials(MainGameColony c, int cost, string what)
        {
            int have = c.GetStock(MainGameResourceId.Minerals);
            return new MainGameMissionGuide { Act = MainGameMissionAct.Materials, Cost = cost, CardKey = what,
                Text = $"Need {Math.Max(0, cost - have)} more Materials for {what} — advance time on the Globe" };
        }

        // ── Steps ──

        internal static MainGameMissionGuide Independence(MainGameColony c)
        {
            int p = MainGameEarthDependence.DependencePercent(c);
            int days = c.DependenceContractAtRisk ? Math.Max(1, c.DependenceGraceLeft) * 7 : c.DependenceWeeksToDeadline * 7;
            string head = $"EARTH {p}% → under 50% ({days}d left): ";
            MainGameMissionGuide With(MainGameMissionGuide g) { g.Text = head + g.Text; return g; }

            var order = new[] { EarthSupplyNeed.Fuel, EarthSupplyNeed.Materials, EarthSupplyNeed.PowerGear, EarthSupplyNeed.Food, EarthSupplyNeed.Air, EarthSupplyNeed.Water };
            bool pending = false;
            foreach (var need in order)
            {
                if (!MainGameEarthDependence.StillNeedsEarth(c, need)) continue;
                MainGameBuildingId id; string key;
                switch (need)
                {
                    case EarthSupplyNeed.Fuel: id = MainGameBuildingId.SabatierPlant; key = "Sabatier Plant"; break;
                    case EarthSupplyNeed.Materials: id = MainGameBuildingId.RegolithProcessor; key = "Regolith Processor"; break;
                    case EarthSupplyNeed.Food: id = MainGameBuildingId.Greenhouse; key = "Solar Greenhouse"; break;
                    case EarthSupplyNeed.Air: id = MainGameBuildingId.Oxygen; key = "Atmosphere Processor"; break;
                    case EarthSupplyNeed.Water: id = MainGameBuildingId.Aquifer; key = "Water Ice Aquifer"; break;
                    default: id = Generator(c); key = GenKey(id); break;
                }
                if (id == MainGameBuildingId.None) continue;
                if (need == EarthSupplyNeed.Food && c.HydroJobActive) { pending = true; continue; }
                if (need == EarthSupplyNeed.Materials && c.MaterialsMineUnderConstruction) { pending = true; continue; }
                if (c.CountSitesOf(id) > 0) { pending = true; continue; }
                if (c.CountStanding(id) > 0)
                {
                    if (Fix(c, id, out var f))
                    {
                        if (f.Act == MainGameMissionAct.Wait) { pending = true; continue; }
                        return With(f);
                    }
                    continue;
                }
                if (need == EarthSupplyNeed.Water && !c.HasOpenSurveyedAquiferDeposit()) continue;
                if (!c.Unlocked.Contains(id) && MainGameColony.RequiredResearchForBuilding(id) == MainGameResearchId.None) continue;
                return With(Build(c, id, key, $"build {MainGameData.Get(id).DisplayName} for local {MainGameEarthDependence.Label(need)}"));
            }
            return Wait(head + (pending ? "finish the local supply buildings — advance time on the Globe" : "make another need local (see Details)"));
        }

        /// <summary>How many Greenhouse-Gas Factories reach -50°C in time to still finish Bake CO2 before the deadline.</summary>
        public static int GhgWanted(MainGameColony c)
        {
            if (MainGameRealisticPlanetData.Enabled)
            {
                // Aim to finish warming with a fifth of the remaining time to spare.
                double room = Math.Max(1.0, c.CriticalYearsLeft * 0.8);
                int rigs = c.SupportedRemoteRigCount;
                for (int n = MinGhgFactories; n <= MainGameWorksData.GreenhouseFactoryMax; n++)
                {
                    double y = c.RealisticYearsToWarm(WarmGoal, n + rigs);
                    if (y >= 0 && y <= room) return n;
                }
                return MainGameWorksData.GreenhouseFactoryMax;
            }
            float rate = MainGameWorksData.TempApproachPerYear * c.GhgWarmingSpeedFactor;
            float extra = c.RemoteRigHeat + c.ModerateHeaterHeatTotal;
            double years = Math.Max(1.0, c.CriticalYearsLeft - 5.0);
            // Aim to warm within about 20 years so the rest of the mission has room.
            double budget = Math.Min(20.0, years);
            float from = Math.Min(c.PlanetTemperature, WarmGoal - 0.1f);
            for (int n = MinGhgFactories; n <= MainGameWorksData.GreenhouseFactoryMax; n++)
            {
                float target = MainGameWorksData.BaseTemperature + n * MainGameWorksData.GreenhouseFactoryHeat + extra;
                if (target <= WarmGoal + 0.5f) continue;
                double t = Math.Log((target - from) / (target - WarmGoal)) / rate;
                if (t <= budget) return n;
            }
            return MainGameWorksData.GreenhouseFactoryMax;
        }

        static int GhgPlanned(MainGameColony c) => MainGameRealisticPlanetData.Enabled
            ? c.Built(MainGamePlanetProject.GreenhouseFactory) + c.Queued(MainGamePlanetProject.GreenhouseFactory)
            : c.GhgFactoryBuiltCount + c.GhgFactorySitesCount;

        static bool GhgDone(MainGameColony c)
        {
            if (Warmed(c) || c.TerraformMilestone >= 1) return c.HasWarmingFacilityOnline() || (GhgPlanned(c) > 0 && !(c.ActiveCampIndex == 0 && c.MissionOfflineBuilding(MainGameBuildingId.GhgFactory, true) >= 0));
            int want = GhgWanted(c);
            if (GhgPlanned(c) < want) return false;
            if (c.ActiveCampIndex == 0 && c.MissionOfflineBuilding(MainGameBuildingId.GhgFactory, true) >= 0) return false;
            return true;
        }

        static MainGameMissionGuide Ghg(MainGameColony c)
        {
            if (!R(c, MainGameResearchId.GreenhouseGasFactories)) return Research(MainGameResearchId.GreenhouseGasFactories, c);
            if (Fix(c, MainGameBuildingId.GhgFactory, out var f, true)) return f;
            int want = Warmed(c) ? 1 : GhgWanted(c);
            int have = GhgPlanned(c);
            if (MainGameRealisticPlanetData.Enabled && c.GhgFactoryBuiltCount > 0 && want - have >= MainGameRealisticPlanetData.GhgBatch)
            {
                var x = MainGamePlanetProject.GhgExpansion;
                var d = MainGameWorksData.Def(x);
                if (c.WhyCannotStartProject(x).Length == 0)
                    return new MainGameMissionGuide { Act = MainGameMissionAct.Project, Project = x,
                        Text = $"Expand GHG factories in PROJECTS: +{MainGameRealisticPlanetData.GhgBatch} for {d.Cost} Mat ({have} of {want})" };
            }
            return Build(c, MainGameBuildingId.GhgFactory, "GHG Factory", $"Build GHG Factory {have + 1} of {want}");
        }

        static MainGameMissionGuide Rover(MainGameColony c)
        {
            if (!R(c, MainGameResearchId.PressurizedRover)) return Research(MainGameResearchId.PressurizedRover, c);
            return new MainGameMissionGuide { Act = MainGameMissionAct.Rover, Text = "Build Pressurized Rover" };
        }

        public static int MiningSector(MainGameColony c)
        {
            int best = -1;
            for (int i = 1; i < c.PlanetSectors.Count; i++)
            {
                var s = c.PlanetSectors[i];
                var sp = s.Def.Specialty;
                if (sp != MainGameSectorSpecialty.MineralHighlands && sp != MainGameSectorSpecialty.LowlandBasin) continue;
                if (s.TravelShiftsLeft > 0) return i;
                if (best < 0 || (c.IsSectorRivalClaimed(best) && !c.IsSectorRivalClaimed(i))) best = i;
            }
            return best;
        }

        static MainGameMissionGuide MiningCamp(MainGameColony c)
        {
            int i = MiningSector(c);
            var s = c.PlanetSectors[i];
            string name = s.Def.Name;
            if (s.TravelShiftsLeft > 0) return Wait($"The crew is on the way to {name} — advance time on the Globe");
            if (c.IsSectorRivalClaimed(i))
                return new MainGameMissionGuide { Act = MainGameMissionAct.Sector, Sector = i, Text = $"Helios holds {name}. Contest Sector to take it back." };
            if (c.Roster.Count - MainGamePlanetData.CampCrew < MainGamePlanetData.HomeMinimumCrew)
            {
                int need = MainGamePlanetData.HomeMinimumCrew + MainGamePlanetData.CampCrew;
                if (c.BedsReadyOrComing() <= c.Colonists + 1)
                    return Build(c, MainGameBuildingId.Habitat, "Modular Habitat Dome", $"Need {need} crew to found {name} (have {c.Roster.Count}): build a Habitat Dome");
                return Wait($"Need {need} crew to found {name} (have {c.Roster.Count}) — advance time for new colonists");
            }
            c.TripFuel(i, false, out int ch4, out int o2);
            int haveC = c.GetStock(MainGameResourceId.Methane), haveO = c.GetStock(MainGameResourceId.Oxidizer);
            if (haveC < ch4 || haveO < o2)
            {
                if (Fix(c, MainGameBuildingId.Co2Collector, out var f1)) return f1;
                if (Fix(c, MainGameBuildingId.SabatierPlant, out var f2)) return f2;
                if (c.CountSitesOf(MainGameBuildingId.SabatierPlant) > 0 || c.CountSitesOf(MainGameBuildingId.Co2Collector) > 0)
                    return Wait("Fuel buildings are being built — advance time on the Globe");
                string fuel = $"Rover fuel {haveC}/{ch4} methane, {haveO}/{o2} oxygen";
                if (c.MissionSpareIce < MainGameData.SabatierIcePerWeek)
                {
                    if (c.CountSitesOf(MainGameBuildingId.Aquifer) == 0 && c.HasOpenSurveyedAquiferDeposit())
                        return Build(c, MainGameBuildingId.Aquifer, "Water Ice Aquifer", fuel + ": the Sabatier Plant needs spare ice — build a Water Ice Aquifer");
                    return Wait(fuel + ": waiting for spare ice — advance time on the Globe");
                }
                return Wait(fuel + " — advance time while the Sabatier Plant makes it");
            }
            if (c.RoverRepairShifts > 0) return Wait("The Pressurized Rover is being repaired — advance time on the Globe");
            if (c.GetStock(MainGameResourceId.Minerals) < MainGamePlanetData.CampMaterialsCost) return Materials(c, MainGamePlanetData.CampMaterialsCost, "the mining camp");
            if (c.AvailableRations < MainGamePlanetData.CampRationsPacked)
                return Wait($"Need {MainGamePlanetData.CampRationsPacked} rations for the mining camp crew (have {c.AvailableRations}) — advance time on the Globe");
            if (c.MissionIdleCrew < MainGamePlanetData.CampCrew)
                return Wait($"Need {MainGamePlanetData.CampCrew} idle crew for {name} (have {c.MissionIdleCrew}) — advance time on the Globe");
            return new MainGameMissionGuide { Act = MainGameMissionAct.Sector, Sector = i, Text = $"Found a mining camp at {name}" };
        }

        static MainGameMissionGuide Warm(MainGameColony c)
        {
            if (c.ActiveCampIndex == 0 && Fix(c, MainGameBuildingId.GhgFactory, out var f, true)) return f;
            if (c.GhgFactorySitesCount > 0 && c.ActiveGhgFactoryCount == 0) return Wait("GHG Factories are being built — advance time on the Globe");
            if (MainGameRealisticPlanetData.Enabled)
            {
                if (c.RealisticGhgOnline == 0 && c.GhgCommissioningCount > 0)
                    return Wait($"GHG Factories come online in {MainGameWorksData.FormatYears((float)c.GhgCommissioningLeft)} — advance time on the Globe");
                int fleet = c.RealisticGhgOnline + c.GhgCommissioningCount + c.SupportedRemoteRigCount;
                double y = c.RealisticYearsToWarm(WarmGoal, fleet);
                string eta = y > 0 ? $", about {y:N0} yrs to go" : "";
                return Wait($"Warm Mars to -59°C (now {c.PlanetTemperature:0.0}°C{eta}) — advance time on the Globe at 10 yr/s");
            }
            return Wait($"Warm Mars to -50°C (now {c.PlanetTemperature:0.0}°C, heading for {c.TemperatureTarget:0}°C) — advance time on the Globe");
        }

        static MainGameMissionGuide Bake(MainGameColony c)
        {
            var p = MainGamePlanetProject.BakeSoilCo2;
            foreach (var j in c.WorksJobs)
                if (j.Project == p) return Wait($"Baking CO2: {MainGameWorksData.FormatYears(j.YearsLeft)} left — advance time on the Globe");
            var req = MainGameColony.RequiredResearchForProject(p);
            if (!R(c, req)) return c.ActiveCampIndex == 0 ? Research(req, c) : new MainGameMissionGuide { Act = MainGameMissionAct.HomeCamp, Text = "Return to Landing Basin to research " + MainGameResearch.DisplayName(req) };
            var d = MainGameWorksData.Def(p);
            if (c.GetStock(MainGameResourceId.Minerals) < d.Cost) return Materials(c, d.Cost, "Bake CO2");
            string why = c.WhyCannotStartProject(p);
            if (why.Length > 0) return Wait("Bake CO2: " + why);
            return new MainGameMissionGuide { Act = MainGameMissionAct.Project, Project = p,
                Text = $"Start Bake CO2 in PROJECTS ({d.Cost} Mat) to raise air to 0.015 atm" };
        }

        static MainGameMissionGuide Population(MainGameColony c)
        {
            long pop = c.PlanetaryPopulation;
            if (c.BedsReadyOrComing() <= c.Colonists + 1)
                return Build(c, MainGameBuildingId.Habitat, "Modular Habitat Dome", $"Mars Pop {pop}/50: build a Habitat Dome for more people");
            if (c.Satisfaction < 40)
                return Wait($"Mars Pop {pop}/50: raise Satisfaction above 40 (now {c.Satisfaction}) so people arrive");
            return Wait($"Mars Pop {pop}/50 — advance time on the Globe as people arrive");
        }
    }
}
