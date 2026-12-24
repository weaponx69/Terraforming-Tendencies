using GameDevTV.RTS.UI;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>What the player can build in a ship bay right now (PK 42D v4 UX pass, Brian t558u).</summary>
    public enum StarshipBayAction { None, FitHydro, FitQuarters, Upgrade }

    /// <summary>
    /// PK 42D v4 UX (Brian t558u: "make it obvious when to build and how to build stuff in the starship"): which bays are
    /// actionable, their cost from the existing colony rules (no new numbers), short badge text, and the one-line
    /// "why/when" prompt for the ship bar. Pure reads of colony state.
    /// </summary>
    public static class StarshipBayActions
    {
        public static StarshipBayAction ActionOf(MainGameColony colony, int bay)
        {
            if (colony == null || bay < 0 || bay >= StarshipInteriorLayout.BayCount) return StarshipBayAction.None;
            var b = StarshipInteriorLayout.Effective(bay, colony);
            int rack = MainGameColony.HydroRackForBay(bay), q = MainGameColony.CrewQuartersForBay(bay);
            if (b.HydroKit && rack >= 0 && colony.HydroRackStateOf(rack) == MainGameHydroRackState.ReadyToFit) return StarshipBayAction.FitHydro;
            if (b.QuartersKit && q >= 0 && colony.CrewQuartersStateOf(q) == MainGameHydroRackState.ReadyToFit) return StarshipBayAction.FitQuarters;
            if (rack >= 0 && colony.HydroRackStateOf(rack) == MainGameHydroRackState.Complete && colony.CanUpgradeHydroRack(rack)) return StarshipBayAction.Upgrade;
            return StarshipBayAction.None;
        }

        public static int CostOf(MainGameColony colony, int bay)
        {
            int rack = MainGameColony.HydroRackForBay(bay);
            switch (ActionOf(colony, bay))
            {
                case StarshipBayAction.FitHydro: return MainGameColony.HydroFitCost(rack);
                case StarshipBayAction.FitQuarters: return MainGameData.CrewQuartersMineralCost;
                case StarshipBayAction.Upgrade: return MainGameColony.HydroUpgradeCost(colony.HydroRackLevelOf(rack));
                default: return 0;
            }
        }

        public static bool Affordable(MainGameColony colony, int bay) =>
            ActionOf(colony, bay) != StarshipBayAction.None && colony.GetStock(MainGameResourceId.Minerals) >= CostOf(colony, bay);

        /// <summary>Short in-world badge, e.g. "+ Hydroponics · 8 Mat".</summary>
        public static string BadgeText(MainGameColony colony, int bay)
        {
            int cost = CostOf(colony, bay);
            switch (ActionOf(colony, bay))
            {
                case StarshipBayAction.FitHydro: return $"+ Hydroponics · {cost} Mat";
                case StarshipBayAction.FitQuarters: return $"+ {MainGameData.CrewQuartersBunksPerBay} Bunks · {cost} Mat";
                case StarshipBayAction.Upgrade:
                    return $"UPGRADE {MainGameColony.HydroLevelName(colony.HydroRackLevelOf(MainGameColony.HydroRackForBay(bay)) + 1)} · {cost} Mat";
                default: return null;
            }
        }

        /// <summary>The build card's one primary button, naming the benefit.</summary>
        public static string ButtonText(MainGameColony colony, int bay)
        {
            int cost = CostOf(colony, bay), rack = MainGameColony.HydroRackForBay(bay);
            string main;
            switch (ActionOf(colony, bay))
            {
                case StarshipBayAction.FitHydro: main = $"BUILD HYDROPONICS (+FOOD) — {cost} MAT"; break;
                case StarshipBayAction.FitQuarters: main = $"FIT CREW QUARTERS (+{MainGameData.CrewQuartersBunksPerBay} BEDS) — {cost} MAT"; break;
                case StarshipBayAction.Upgrade:
                    main = $"UPGRADE TO {MainGameColony.HydroLevelName(colony.HydroRackLevelOf(rack) + 1).ToUpperInvariant()} (+FOOD) — {cost} MAT"; break;
                default: return null;
            }
            if (!Affordable(colony, bay)) main += $"\n<size=75%>Need {cost} Materials (have {colony.GetStock(MainGameResourceId.Minerals)})</size>";
            return main;
        }

        static int First(MainGameColony c, StarshipBayAction a)
        {
            for (int i = 0; i < StarshipInteriorLayout.BayCount; i++) if (ActionOf(c, i) == a) return i;
            return -1;
        }

        /// <summary>One line telling the player what to build now and why, plus the bay it points at (-1 = none).</summary>
        public static string Prompt(MainGameColony colony, out int bay)
        {
            bay = -1;
            if (colony == null) return "Click any bay to inspect it";
            int hydro = First(colony, StarshipBayAction.FitHydro);
            int quarters = First(colony, StarshipBayAction.FitQuarters);
            int up = First(colony, StarshipBayAction.Upgrade);
            bool bedsShort = colony.BaseBeds() < MainGameData.BedsGoal || colony.Roster.Count >= colony.BaseBeds();
            string tail(int b) => Affordable(colony, b) ? " — click the glowing bay" : $" — need {CostOf(colony, b)} Materials";
            if (hydro >= 0 && !colony.AnyHydroRackComplete) { bay = hydro; return "Build Hydroponics for food" + tail(hydro); }
            if (quarters >= 0 && bedsShort) { bay = quarters; return $"Fit Crew Quarters (+{MainGameData.CrewQuartersBunksPerBay} beds)" + tail(quarters); }
            if (up >= 0 && Affordable(colony, up)) { bay = up; return "Hydroponics upgrade ready (more food) — click the rack"; }
            if (hydro >= 0) { bay = hydro; return "Build a second Hydroponics rack for more food" + tail(hydro); }
            return "Click any bay to inspect it";
        }
    }
}
