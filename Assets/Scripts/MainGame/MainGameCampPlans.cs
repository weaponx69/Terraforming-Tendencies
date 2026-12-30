using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Brian t1506u/t1507u (approved): step-by-step mission checklists for the five outpost camps, shown as tabs
    /// beside Landing Basin's 3-act Warming Plan in Plan (G). Read-only view of existing colony / sector state.
    /// Deadlines are the proposed realistic stage deadlines from the camp-by-camp pathway (2184 start).
    /// </summary>
    public sealed class CampPlanView
    {
        public int Sector;
        public string TabLabel;
        public string Mission;
        public string Deadline;
        public bool Founded;
        public List<WarmingPlanStep> Steps = new List<WarmingPlanStep>();
    }

    public sealed partial class MainGameColony
    {
        /// <summary>Tab order: Landing Basin, Hellas, South Pole, Tharsis, North Pole, Equatorial.</summary>
        public static readonly int[] PlanTabSectors = { 0, 4, 5, 2, 1, 3 };

        sealed class CampFacts
        {
            public bool Founded;
            public int Crew;
            public bool Power, Air, Nuclear;
            public int Beds, Aquifers, Greenhouses, Mines, Regolith;
            public int Route = -1;
        }

        static bool IsNuclearId(int b) => b == (int)MainGameBuildingId.Kilopower
            || b == (int)MainGameBuildingId.SmallReactor || b == (int)MainGameBuildingId.ColonyReactor;

        CampFacts FactsFor(int sector)
        {
            var f = new CampFacts();
            if (sector < 0 || sector >= planetSectors.Count) return f;
            var s = planetSectors[sector];
            f.Founded = s.Founded;
            f.Route = s.RouteTarget;
            if (!s.Founded) return f;
            if (sector == ActiveCampIndex)
            {
                f.Crew = Colonists;
                f.Power = EnergyGeneration() > 0;
                f.Air = AnyPoweredOxygen();
                f.Beds = TotalBeds();
                foreach (var t in Board.Tiles)
                {
                    if (t.Building == MainGameBuildingId.None || t.Broken) continue;
                    if (t.Building == MainGameBuildingId.Aquifer) f.Aquifers++;
                    if (t.Building == MainGameBuildingId.Greenhouse) f.Greenhouses++;
                    if (t.Building == MainGameBuildingId.RegolithProcessor) f.Regolith++;
                    if (IsNuclearId((int)t.Building)) f.Nuclear = true;
                }
                f.Mines = FinishedMinesHere();
                return f;
            }
            f.Crew = s.Crew != null ? s.Crew.Count : 0;
            var snap = ParseCamp(s);
            if (snap == null) return f;
            if (snap.buildings != null)
                foreach (var b in snap.buildings)
                    if (b != null && b.finished && IsDeepCoreOrMineName(b.definition)) f.Mines++;
            if (snap.colony?.tiles != null)
                foreach (var t in snap.colony.tiles)
                {
                    if (t == null || t.broken || t.building == 0) continue;
                    var id = (MainGameBuildingId)t.building;
                    if (id == MainGameBuildingId.Solar || id == MainGameBuildingId.WindTurbine || IsNuclearId(t.building)) f.Power = true;
                    if (IsNuclearId(t.building)) f.Nuclear = true;
                    if (id == MainGameBuildingId.Oxygen) f.Air = true;
                    if (id == MainGameBuildingId.Habitat) f.Beds += MainGameData.Get(id).Beds + MainGameData.HabitatUpgradeBeds * Math.Clamp(t.upgradeTier, 0, MainGameData.BuildingUpgradeTierCap);
                    if (id == MainGameBuildingId.Aquifer) f.Aquifers++;
                    if (id == MainGameBuildingId.Greenhouse) f.Greenhouses++;
                    if (id == MainGameBuildingId.RegolithProcessor) f.Regolith++;
                }
            return f;
        }

        bool CampStable(CampFacts f) => f.Founded && f.Power && f.Air && f.Beds >= Math.Max(1, f.Crew);

        string StableText(CampFacts f) => !f.Founded ? "not founded yet"
            : "power " + (f.Power ? "online" : "none") + " · air " + (f.Air ? "processor built" : "no processor") + " · beds " + f.Beds + "/" + f.Crew;

        bool IceRouteInto(int target)
        {
            foreach (var s in planetSectors)
                if (s.Founded && s.Index != target && s.Def.Specialty == MainGameSectorSpecialty.PolarIce && s.RouteTarget == target) return true;
            return target >= 0 && target < planetSectors.Count && planetSectors[target].InboxIce > 0;
        }

        bool PolarIceRouteToDryCamp(int polar)
        {
            if (polar < 0 || polar >= planetSectors.Count || !planetSectors[polar].Founded) return false;
            int t = planetSectors[polar].RouteTarget;
            if (t < 0 || t >= planetSectors.Count || !planetSectors[t].Founded) return false;
            var sp = planetSectors[t].Def.Specialty;
            return sp == MainGameSectorSpecialty.MineralHighlands || sp == MainGameSectorSpecialty.WarmEquator;
        }

        static WarmingPlanStep CS(string title, bool done, string progress, string next) =>
            new WarmingPlanStep { Act = 0, Title = title, Done = done, Progress = progress, NextAction = next };

        static void MarkNext(List<WarmingPlanStep> steps)
        {
            bool nextSet = false;
            foreach (var s in steps)
            {
                if (s.Done) s.Status = WarmingPlanStatus.Done;
                else if (!nextSet) { s.Status = WarmingPlanStatus.Next; nextSet = true; }
                else s.Status = WarmingPlanStatus.Todo;
            }
        }

        static string Yn(bool b, string yes, string no) => b ? yes : no;
        static string F1(float v) => v.ToString("0.0");
        static string F3(float v) => v.ToString("0.000");

        public CampPlanView BuildCampPlan(int sector)
        {
            var v = new CampPlanView { Sector = sector };
            var f = FactsFor(sector);
            v.Founded = f.Founded;
            string founded = f.Founded ? "Founded" : "Not founded yet — open Planet Map to found";
            float temp = PlanetTemperature, atm = PlanetAtmosphere, water = PlanetWater;
            var steps = v.Steps;
            string foundNext = "Open the Planet Map and found this camp.";
            string stableNext = !f.Power ? "Bring a power source online at this camp." : !f.Air ? "Build an Atmosphere Processor at this camp." : "Build more Habitat beds at this camp.";

            switch (sector)
            {
                case 4: // Hellas Lowland
                {
                    v.TabLabel = "Hellas";
                    v.Mission = "HELLAS LOWLAND — REGOLITH MACHINE & FIRST SEA";
                    v.Deadline = "Deadline: Yr 2229 High-Gear Regolith · Yr 2484 Levee";
                    bool surveyed = HasSurveyedMineralsDeposit();
                    bool vein = AnyDeepVeinTapped();
                    CountRegolithSources(out _, out _, out _, out int tier);
                    bool route = f.Founded && f.Route == 0;
                    bool levee = Built(MainGamePlanetProject.LowlandLevee) > 0 || Built(MainGamePlanetProject.HigherGround) > 0;
                    steps.Add(CS("1. Found Hellas Lowland and stabilize local power, air, and beds", CampStable(f), founded + " · " + StableText(f), f.Founded ? stableNext : foundNext));
                    steps.Add(CS("2. Survey mineral pads around the basin", surveyed, "mineral pads " + Yn(surveyed, "surveyed", "not surveyed"), "Send the Survey Team to uncover mineral pads."));
                    steps.Add(CS("3. Build and power Deep-Core Mining Lasers / Extractors + Regolith Processors", f.Mines >= 1 && f.Regolith >= 1,
                        "Hellas mines " + f.Mines + " · Regolith Processors " + f.Regolith, f.Mines < 1 ? "Build a Deep-Core Mining Laser or extractor on a surveyed pad at Hellas." : "Build a Regolith Processor at Hellas and connect it to power."));
                    steps.Add(CS("4. Upgrade nuclear power + Deep-Vein continuous output", f.Nuclear && (vein || tier >= 1),
                        "nuclear " + Yn(f.Nuclear, "online", "none") + " · Deep-Core upgrade tier " + tier + " · deep vein " + Yn(vein, "tapped", "not yet"),
                        !f.Nuclear ? "Build a Kilopower Unit at Hellas (reactors stay behind their research)." : "Upgrade the Deep-Core Mining Laser so deep veins yield more."));
                    steps.Add(CS("5. Link automated Materials trade route to Landing Basin", route, route ? "Hellas ships to Landing Basin" : "Hellas is not shipping to Landing Basin", "On the Planet Map, set the Hellas trade route to Landing Basin."));
                    steps.Add(CS("6. Build the Sea Levee before Mars water reaches " + MainGameWorksData.FloodWater.ToString("0") + "%", levee,
                        "levee " + Yn(Built(MainGamePlanetProject.LowlandLevee) > 0, "built", "not built") + (Built(MainGamePlanetProject.HigherGround) > 0 ? " · camp moved to higher ground" : "") + " · Mars water " + F1(water) + "%",
                        "Start the Sea Levee for Hellas from the Planet Map projects before water reaches " + MainGameWorksData.FloodWater.ToString("0") + "%."));
                    break;
                }
                case 5: // South Polar Cap
                {
                    v.TabLabel = "South Pole";
                    v.Mission = "SOUTH POLAR CAP — POLAR CO2 RELEASE & ORBITAL MIRRORS";
                    v.Deadline = "Deadline: Yr " + WarmingDeadlineYear + " cap sublimation";
                    int polar = Built(MainGamePlanetProject.PolarRelease);
                    int mirrors = Built(MainGamePlanetProject.OrbitalMirror);
                    bool released = polar > 0 && PolarCo2Left <= 0.00001f;
                    steps.Add(CS("1. Found South Polar Cap and stabilize power, air, and beds", CampStable(f), founded + " · " + StableText(f), f.Founded ? stableNext : foundNext));
                    steps.Add(CS("2. Tap local ice aquifers for self-sufficient air/water", f.Aquifers > 0, "ice aquifers at South Polar Cap " + f.Aquifers, "Build a Water Ice Aquifer on surveyed ice at South Polar Cap."));
                    steps.Add(CS(MainGameRealisticPlanetData.Enabled ? "3. Build Polar CO2 Release Stations" : "3. Wait for Mars > -55°C, then build Polar CO2 Release Stations", polar > 0,
                        "now " + F1(temp) + "°C" + (temp < MainGameWorksData.PolarReleaseMinTemperature ? " · needs above -55°C" : " · warm enough") + " · polar release stations " + polar,
                        temp < MainGameWorksData.PolarReleaseMinTemperature ? "Keep Landing Basin warming until Mars passes -55°C." : "Start Polar CO2 Release from the Planet Map projects."));
                    steps.Add(CS("4. Launch and target Orbital Mirrors on the south cap", mirrors > 0, "orbital mirrors " + mirrors + "/" + MainGameWorksData.MirrorMax, "Start an Orbital Mirror from the Planet Map projects."));
                    steps.Add(CS("5. Run cap sublimation until the reachable polar CO2 reservoir is released", released,
                        "polar CO2 left " + (PolarCo2Left / Math.Max(0.00001f, MainGameWorksData.PolarCo2Reservoir) * 100f).ToString("0") + "% · air " + F3(atm) + " atm",
                        "Keep the polar release stations and mirrors running until the polar CO2 is released."));
                    break;
                }
                case 2: // Tharsis Highlands
                {
                    v.TabLabel = "Tharsis";
                    v.Mission = "THARSIS HIGHLANDS — L1 MAGNETIC SHIELD & THICK AIR";
                    v.Deadline = "Deadline: Yr 2260 L1 Shield · Yr 2484 0.50+ atm";
                    bool ice = IceRouteInto(2);
                    bool shield = MagneticShieldOnline;
                    int bake = Built(MainGamePlanetProject.BakeSoilCo2);
                    int comets = Built(MainGamePlanetProject.CometImport);
                    steps.Add(CS("1. Found Tharsis Highlands and set up an ice import route (dry plains)", f.Founded && ice,
                        founded + " · ice import route " + Yn(ice, "linked", "none"), !f.Founded ? foundNext : "Found a polar cap camp and set its trade route to Tharsis."));
                    steps.Add(CS("2. Stabilize nuclear power, air, and beds", CampStable(f) && f.Nuclear,
                        StableText(f) + " · nuclear " + Yn(f.Nuclear, "online", "none"), !f.Nuclear && CampStable(f) ? "Build a Kilopower Unit at Tharsis (reactors stay behind their research)." : stableNext));
                    steps.Add(CS(MainGameRealisticPlanetData.Enabled ? "3. Optional: launch the Mars L1 Magnetic Shield (halves cosmic-ray sickness)" : "3. Build and launch the Mars L1 Magnetic Shield (cuts solar-wind loss 10x)", shield,
                        "magnetic shield " + Yn(shield, "online", "not built"), "Start the Magnetic Shield from the Planet Map projects (after Polar CO2 release starts)."));
                    steps.Add(CS("4. Build and power Carbonate Baking plants", bake > 0, "carbonate baking plants " + bake, "Start Carbonate Baking from the Planet Map projects."));
                    steps.Add(CS(MainGameRealisticPlanetData.Enabled ? "5. Optional: run a comet import program" : "5. Run comet / ammonia volatile imports until Mars passes 0.062 atm to 0.50+ atm", MainGameRealisticPlanetData.Enabled ? comets > 0 : atm + 0.00001f >= 0.5f,
                        "air " + F3(atm) + " atm · comet imports " + comets, "Start comet / ammonia imports from the Planet Map projects."));
                    break;
                }
                case 1: // North Polar Cap
                {
                    v.TabLabel = "North Pole";
                    v.Mission = "NORTH POLAR CAP — ICE LOGISTICS & OCEAN MELT";
                    v.Deadline = "Deadline: Yr 2484 · 10%+ liquid water";
                    bool iceRoute = PolarIceRouteToDryCamp(1);
                    int perma = Built(MainGamePlanetProject.PermafrostDistribution);
                    steps.Add(CS("1. Found North Polar Cap and drill Water Ice Aquifers", f.Founded && f.Aquifers > 0, founded + " · ice aquifers " + f.Aquifers, !f.Founded ? foundNext : "Build a Water Ice Aquifer on surveyed ice at North Polar Cap."));
                    steps.Add(CS("2. Link ice supply routes to dry camps (Tharsis & Equatorial Belt)", iceRoute, "ice route to a dry camp " + Yn(iceRoute, "linked", "not linked"), "On the Planet Map, set the North Polar Cap trade route to Tharsis or Equatorial Belt."));
                    steps.Add(CS(MainGameRealisticPlanetData.Enabled ? "3. Build Permafrost Water Routing once Mars crosses -33°C" : "3. Build Permafrost Water Routing / Pumps once Mars crosses 0°C and 0.062 atm", perma > 0,
                        "now " + F1(temp) + "°C · air " + F3(atm) + " atm · permafrost routing " + perma, LiquidWaterPossible ? "Start Permafrost Water Routing from the Planet Map projects." : (MainGameRealisticPlanetData.Enabled ? "Keep warming until -33°C." : "Keep warming and thickening the air until 0°C and 0.062 atm.")));
                    steps.Add(CS(MainGameRealisticPlanetData.Enabled ? "4. Let polar melt raise standing liquid water to 5%" : "4. Sustain polar melt until standing liquid water reaches 10%+", water + 0.0001f >= (MainGameRealisticPlanetData.Enabled ? 5f : 10f), "standing water " + F1(water) + (MainGameRealisticPlanetData.Enabled ? "% / 5%" : "% / 10%"), "Keep polar melt and water routing running."));
                    break;
                }
                case 3: // Equatorial Belt
                {
                    v.TabLabel = "Equatorial";
                    v.Mission = "EQUATORIAL BELT — FOOD HUB, SOIL CLEANUP & BREATHABLE O2";
                    v.Deadline = "Deadline: Yr 2784 biosphere · Yr 3184 breathable O2";
                    bool ice = IceRouteInto(3);
                    int soil = Built(MainGamePlanetProject.SoilTreatment);
                    bool microbes = MicrobesSeeded, lichen = LichenSeeded;
                    int plants = Built(MainGamePlanetProject.SeedPlants);
                    steps.Add(CS("1. Found Equatorial Belt and set up an ice import route (dry band)", f.Founded && ice, founded + " · ice import route " + Yn(ice, "linked", "none"), !f.Founded ? foundNext : "Found a polar cap camp and set its trade route to Equatorial Belt."));
                    steps.Add(CS(MainGameRealisticPlanetData.Enabled ? "2. Build Greenhouses / Hydroponics to feed the planet (3x yield past -20°C)" : "2. Build Greenhouses / Hydroponics to feed the planet (3x yield past 5°C)", f.Greenhouses > 0,
                        "greenhouses / hydroponics at Equatorial " + f.Greenhouses + " · now " + F1(temp) + "°C", "Build Solar Greenhouses or Hydroponic Racks at Equatorial Belt."));
                    steps.Add(CS("3. Build Soil Treatment Works to strip toxic perchlorates", soil > 0, "soil treatment works " + soil + " · clean soil " + F1(SoilCleaned) + "%", "Start Soil Treatment from the Planet Map projects."));
                    if (MainGameRealisticPlanetData.Enabled)
                    {
                        bool dia = DiatomsSeeded;
                        steps.Add(CS("4. Cascade Microbes -> Diatoms -> Lichen -> Plants across the belt", microbes && dia && plants > 0,
                            "microbes " + F1((float)realisticPlanet.S.microbes) + "% · diatoms " + F1((float)realisticPlanet.S.diatoms) + "% · lichen " + F1((float)realisticPlanet.S.lichen) + "% · plant cover " + F1(PlantCover) + "%",
                            RealisticLifeHint()));
                    }
                    else steps.Add(CS("4. Cascade Microbes -> Lichen -> Plants across the belt", microbes && lichen && plants > 0,
                        "microbes " + Yn(microbes, "seeded", "no") + " · lichen " + Yn(lichen, "seeded", "no") + " · plants " + plants + " · plant cover " + F1(PlantCover) + "%",
                        !microbes ? "Seed microbes from the Planet Map projects." : !lichen ? "Seed lichen from the Planet Map projects." : "Seed plants from the Planet Map projects."));
                    steps.Add(CS("5. Scale plant cover and O2 processing to breathable O2", Breathable,
                        MainGameRealisticPlanetData.Enabled ? "planet O2 " + MainGameRealisticWorks.Pa(realisticPlanet.S.o2) + " · breathable at 10 kPa" : "planet O2 " + PlanetOxygen.ToString("0.00") + "% · breathable at " + MainGameWorksData.BreathableOxygen.ToString("0") + "%", MainGameRealisticPlanetData.Enabled ? "Let the biosphere grow; Oxygen Works can add more." : "Spread plant cover and keep biology growing."));
                    break;
                }
            }
            if (MainGameRealisticPlanetData.Enabled) v.Deadline = RealisticDeadlineYear > 0 ? "Age deadline: Yr " + RealisticDeadlineYear.ToString("N0") : "";
            v.Mission = v.Mission ?? "";
            MarkNext(steps);
            return v;
        }
    }
}
