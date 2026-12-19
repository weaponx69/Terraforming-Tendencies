using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// What a player can infer from the map + banner objective (no hidden sim fields like MainGameStep).
    /// Used by <see cref="MainGameBlindBot"/> for win-loop playtests.
    /// </summary>
    public sealed class MainGameBoardObservation
    {
        public string ObjectiveBanner { get; private set; }
        public MainGameBuildingId SuggestedBuild { get; private set; }
        public bool WantsSurveyDrone { get; private set; }
        public int MineralsOnHud { get; private set; }
        public bool CrewWorking { get; private set; }
        public int FinishedAquifers { get; private set; }
        public bool SecondAquiferUnderConstruction { get; private set; }
        public bool AnyConstructionActive { get; private set; }
        public bool HasWindmillOnMap { get; private set; }
        public bool HasOxygenOnMap { get; private set; }
        public int BedsOnMap { get; private set; }
        public bool RevealedNonFirstIce { get; private set; }
        public bool ContractCancelled { get; private set; }
        public bool RunComplete { get; private set; }

        public static MainGameBoardObservation Capture(MainGameColony colony)
        {
            var o = new MainGameBoardObservation();
            if (colony == null) return o;

            o.ContractCancelled = colony.ContractCancelled;
            o.RunComplete = !colony.ContractCancelled && colony.MainGameStep >= MainGameData.MainGameSteps;
            o.ObjectiveBanner = colony.ObjectiveText(out MainGameBuildingId suggest, out bool wantDrone);
            o.SuggestedBuild = suggest;
            o.WantsSurveyDrone = wantDrone;
            o.MineralsOnHud = colony.GetStock(MainGameResourceId.Minerals);
            o.CrewWorking = colony.ColonistsWorking;
            o.RevealedNonFirstIce = colony.AnyRevealedNonFirstIce();
            o.SecondAquiferUnderConstruction = colony.IsSecondAquiferUnderConstruction();
            o.HasWindmillOnMap = MapHasFinished(colony, MainGameBuildingId.WindTurbine);
            o.HasOxygenOnMap = MapHasFinished(colony, MainGameBuildingId.Oxygen);
            o.BedsOnMap = colony.TotalBeds();

            foreach (var s in colony.Board.Sites)
            {
                if (s.WeeksDone < s.WeeksTotal)
                {
                    o.AnyConstructionActive = true;
                    break;
                }
            }

            foreach (var t in colony.Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.Aquifer || t.Broken) continue;
                if (SiteBlocksTile(colony, t.Index)) continue;
                o.FinishedAquifers++;
            }

            return o;
        }

        static bool MapHasFinished(MainGameColony colony, MainGameBuildingId id)
        {
            foreach (var t in colony.Board.Tiles)
            {
                if (t.Building != id || t.Broken) continue;
                if (SiteBlocksTile(colony, t.Index)) continue;
                return true;
            }
            return false;
        }

        static bool SiteBlocksTile(MainGameColony colony, int tile)
        {
            foreach (var s in colony.Board.Sites)
            {
                if (s.Tile == tile && s.WeeksDone < s.WeeksTotal) return true;
            }
            return false;
        }

        public bool CanAfford(MainGameBuildingId id)
        {
            int cost = MainGameData.MineralCost(id);
            return cost <= 0 || MineralsOnHud >= cost;
        }
    }
}