using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Brian t925u / t926u (2026-12-18): step-by-step setup guide for a newly founded outpost camp, like the starting
    /// camp's guided DO THIS steps, in the Frostpunk 2 choose-your-own-adventure style (deep simulation underneath,
    /// one crisp numbered step and a clear player choice on top). Computed live from the loaded outpost's real state,
    /// so it works for brand-new outposts and mid-setup saves alike and needs no save changes. The Home Camp
    /// (Landing Basin, index 0) is untouched.
    /// </summary>
    public static class MainGameOutpostSetupGuide
    {
        public const int StepCount = 4;

        static readonly Dictionary<int, int> lastSeenStep = new();
        static readonly HashSet<int> celebrated = new();

        static readonly MainGameBuildingId[] Generators =
        {
            MainGameBuildingId.Solar, MainGameBuildingId.WindTurbine, MainGameBuildingId.Kilopower,
            MainGameBuildingId.SmallReactor, MainGameBuildingId.ColonyReactor
        };

        static bool IsGenerator(MainGameBuildingId id)
        {
            foreach (var g in Generators) if (g == id) return true;
            return false;
        }

        static bool AnySite(MainGameColony c, System.Func<MainGameBuildingId, bool> match)
        {
            foreach (var s in c.Board.Sites)
                if (match(s.Id)) return true;
            return false;
        }

        static bool HydroBuilding(MainGameColony c)
        {
            for (int r = 0; r < 2; r++)
                if (c.HydroRackStateOf(r) == MainGameHydroRackState.Building) return true;
            return false;
        }

        /// <summary>Current setup step (1-4) of the loaded outpost, or 0 when it is online / not an outpost.</summary>
        public static int CurrentStep(MainGameColony c)
        {
            if (c == null || c.ActiveCampIndex == 0) return 0;
            // HGW-364: Established / populated outposts (e.g. 2.9M-pop North Polar Cap in late Ages) have outgrown setup steps.
            if (c.ActiveCampIndex > 0 && c.ActiveCampIndex < c.PlanetSectors.Count)
            {
                var sec = c.PlanetSectors[c.ActiveCampIndex];
                if (sec != null && (sec.SettlementPopulation >= 100 || sec.CivicDistricts > 0 || (int)c.CurrentEra >= (int)MarsEra.AtmosphericDawn))
                    return 0;
            }
            if (!c.OutpostCommandCenterBuilt) return 1;

            bool generatorDone = false;
            foreach (var g in Generators)
                if (c.CountFinished(g) > 0) { generatorDone = true; break; }
            if (!generatorDone) return 2;

            if (!c.ShipOnGeneratorPower()) return 3;

            bool foodOnline = false;
            if (c.AnyHydroRackComplete && c.IsHydroponicsPowered()) foodOnline = true;
            if (!foodOnline)
                foreach (var t in c.Board.Tiles)
                    if (t.Building == MainGameBuildingId.Greenhouse && !t.Broken && c.IsPowered(t.Index)) { foodOnline = true; break; }
            if (!foodOnline) return 4;
            return 0;
        }

        /// <summary>Tag + DO THIS line for the hint pill while the loaded outpost is being set up.</summary>
        public static bool TryGetHint(MainGameColony c, out string tag, out string body)
        {
            tag = null;
            body = null;
            if (c == null || c.ContractCancelled || c.ActiveCampIndex == 0) return false;
            int step = CurrentStep(c);
            if (step == 0) return false;
            tag = $"OUTPOST SETUP · STEP {step}/{StepCount}";
            body = "DO THIS: " + StepLine(c, step);
            return true;
        }

        static string StepLine(MainGameColony c, int step)
        {
            switch (step)
            {
                case 1:
                    return $"Right-click the Outpost Landing Pad and deploy the Inflatable Command Center ({MainGameOutpostHub.CommandCenterCost} Materials) to anchor this camp.";
                case 2:
                    if (AnySite(c, IsGenerator))
                        return "Waiting for crew to finish your power generator. " + MainGameGuidance.RunTimeHint;
                    return "Choose how to power this camp: place a Solar Array (steady sun), a Windmill (works in storms), or a Reactor (high output).";
                case 3:
                {
                    int home = -1;
                    for (int i = 0; i < c.Board.Tiles.Count; i++)
                        if (c.Board.Tiles[i].Building == MainGameBuildingId.CommandPost) { home = i; break; }
                    if (c.CableJobActive && c.CableJobTarget == home)
                        return "Crew is laying the power cable to the Command Center. " + MainGameGuidance.RunTimeHint;
                    return "Right-click the Command Center and click Connect Power (or click Apply Best Power Route) to put the outpost on generator power.";
                }
                default:
                {
                    if (HydroBuilding(c) || AnySite(c, id => id == MainGameBuildingId.Greenhouse))
                        return "Crew is setting up your food source. " + MainGameGuidance.RunTimeHint;
                    foreach (var t in c.Board.Tiles)
                        if (t.Building == MainGameBuildingId.Greenhouse && !t.Broken && !c.IsPowered(t.Index))
                            return "Right-click your Solar Greenhouse and click Connect Power so crops can grow.";
                    if (c.AnyHydroRackComplete && !c.IsHydroponicsPowered())
                        return "Right-click the Command Center and click Connect Power so the Hydroponics Rack can grow food.";
                    return "Choose how to feed this camp: play the Solar Greenhouse card (free from cargo, high output), OR right-click the Command Center to build a Hydroponics Rack (8 Materials, fast indoor starter).";
                }
            }
        }

        /// <summary>
        /// One-time STATUS note when the loaded outpost goes from setup to online during this session. An outpost that
        /// was already online when first seen never shows it.
        /// </summary>
        public static string TakeOnlineNote(MainGameColony c)
        {
            if (c == null || c.ActiveCampIndex == 0) return null;
            int camp = c.ActiveCampIndex;
            int step = CurrentStep(c);
            bool seen = lastSeenStep.TryGetValue(camp, out int prev);
            lastSeenStep[camp] = step;
            if (step != 0 || !seen || prev == 0 || celebrated.Contains(camp)) return null;
            celebrated.Add(camp);
            string name = c.ActiveCamp != null && c.ActiveCamp.Def != null ? c.ActiveCamp.Def.Name : "This outpost";
            return $"{name} is online! Command Center powered and food running — expand with Habitats, extra crew, or planetary projects.";
        }
    }
}

