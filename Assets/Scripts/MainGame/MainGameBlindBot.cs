namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Picks hand cards / End Week from banner + map + HUD minerals — not from MainGameStep cheats.
    /// </summary>
    public static class MainGameBlindBot
    {
        public static string ChooseHandCard(MainGameColony colony)
        {
            var o = MainGameBoardObservation.Capture(colony);
            if (o.ContractCancelled || o.RunComplete) return "";

            if (MainGameDroneScan.Instance != null && MainGameDroneScan.Instance.ScanMode)
                return "";
            if (MainGameSurveyMission.Instance != null && MainGameSurveyMission.Instance.IsSearching)
                return "";

            if (o.WantsSurveyDrone)
                return "Survey";

            if (o.HasOxygenOnMap && !colony.AnyPoweredOxygen()
                && (o.CanAfford(MainGameBuildingId.Kilopower) || colony.KilopowerInCargo))
                return "Kilopower";

            if (colony.AsksForMaterialsMine())
            {
                if (!colony.HasSurveyedMineralsDeposit()) return "Survey";
                if (colony.MaterialsMineUnderConstruction) return "";
                return colony.GetStock(MainGameResourceId.Minerals) >= MainGameData.MineMineralCost
                    ? "Deep-Core"
                    : "";
            }

            if (o.SuggestedBuild != MainGameBuildingId.None)
            {
                string key = HandKeyFor(o.SuggestedBuild);
                if (!string.IsNullOrEmpty(key) && o.CanAfford(o.SuggestedBuild))
                    return key;
            }

            // Banner still on survey but hand should nudge Orbital when ice is hidden — player sees Orbital in hand.
            if (!o.RevealedNonFirstIce && o.ObjectiveBanner != null
                && o.ObjectiveBanner.IndexOf("Survey", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return "Survey";

            if (!o.HasOxygenOnMap && o.CanAfford(MainGameBuildingId.Oxygen))
                return "Atmosphere";
            if (o.BedsOnMap < MainGameData.BedsGoal && o.CanAfford(MainGameBuildingId.Habitat))
                return "Habitat";
            if (o.FinishedAquifers < 1 && o.CanAfford(MainGameBuildingId.Aquifer))
                return "Aquifer";
            if (o.RevealedNonFirstIce && !o.SecondAquiferUnderConstruction && o.FinishedAquifers < 2
                && o.CanAfford(MainGameBuildingId.Aquifer))
                return "Aquifer";
            if (!o.HasWindmillOnMap && o.CanAfford(MainGameBuildingId.WindTurbine)
                && o.ObjectiveBanner != null
                && o.ObjectiveBanner.IndexOf("Wind", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return "Windmill";

            return "";
        }

        public static bool ShouldEndWeekForMinerals(MainGameColony colony)
        {
            var o = MainGameBoardObservation.Capture(colony);
            if (o.ContractCancelled || o.AnyConstructionActive) return false;
            string card = ChooseHandCard(colony);
            if (!string.IsNullOrEmpty(card)) return false;

            MainGameBuildingId? need = o.SuggestedBuild != MainGameBuildingId.None
                ? o.SuggestedBuild
                : InferNeedFromBanner(o);
            if (need == null || need == MainGameBuildingId.None) return false;
            return !o.CanAfford(need.Value);
        }

        public static bool ShouldRunClock(MainGameColony colony)
        {
            var o = MainGameBoardObservation.Capture(colony);
            if (o.ContractCancelled) return false;
            return o.AnyConstructionActive || o.SecondAquiferUnderConstruction
                || (MainGameSurveyMission.Instance != null && MainGameSurveyMission.Instance.IsSearching);
        }

        static MainGameBuildingId? InferNeedFromBanner(MainGameBoardObservation o)
        {
            string b = o.ObjectiveBanner ?? "";
            if (b.IndexOf("Aquifer", System.StringComparison.OrdinalIgnoreCase) >= 0
                || b.IndexOf("drill", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return MainGameBuildingId.Aquifer;
            if (b.IndexOf("Atmosphere", System.StringComparison.OrdinalIgnoreCase) >= 0
                || b.IndexOf("Processor", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return MainGameBuildingId.Oxygen;
            if (b.IndexOf("Habitat", System.StringComparison.OrdinalIgnoreCase) >= 0
                || b.IndexOf("bed", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return MainGameBuildingId.Habitat;
            if (b.IndexOf("Wind", System.StringComparison.OrdinalIgnoreCase) >= 0
                || b.IndexOf("Solar", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return MainGameBuildingId.WindTurbine;
            return null;
        }

        static string HandKeyFor(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Aquifer => "Aquifer",
            MainGameBuildingId.Oxygen => "Atmosphere",
            MainGameBuildingId.Habitat => "Habitat",
            MainGameBuildingId.WindTurbine => "Windmill",
            MainGameBuildingId.Solar => "Solar",
            MainGameBuildingId.Kilopower => "Kilopower",
            _ => ""
        };
    }
}