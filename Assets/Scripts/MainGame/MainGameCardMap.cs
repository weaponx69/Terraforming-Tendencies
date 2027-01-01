using System;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;

namespace GameDevTV.RTS.MainGame
{
    public static class MainGameCardMap
    {
        public static bool TryGetMainGameId(BlueprintCardSO card, out MainGameBuildingId id)
        {
            id = MainGameBuildingId.None;
            if (card == null) return false;

            if (card is UnlockBuildingCardSO unlock && unlock.buildingToUnlock != null)
                return TryGetMainGameId(unlock.buildingToUnlock, out id);

            string n = card.cardName ?? card.name ?? "";
            return MatchName(n, out id);
        }

        public static bool TryGetMainGameId(BuildingSO building, out MainGameBuildingId id)
        {
            id = MainGameBuildingId.None;
            if (building == null) return false;
            // Typed mine cards (Iron, Gas, …) share the unlock deck but are not story buildings.
            if (BuildingSiteRegistry.IsMineBuilding(building)) return false;
            return MatchName(building.Name ?? building.name ?? "", out id);
        }

        /// <summary>Minerals this hand card spends when placed. Orbital uses energy (see EnergyCost), not minerals.</summary>
        public static int MineralCost(BlueprintCardSO card)
        {
            if (card is UnlockBuildingCardSO unlock)
                return MineralCost(unlock.buildingToUnlock);
            // Orbital Scan / Survey: not a mineral spend.
            return 0;
        }

        /// <summary>Energy this hand card spends when played (Orbital Scan pool spend).</summary>
        public static int EnergyCost(BlueprintCardSO card)
        {
            if (card is ScoutingCardSO scout
                && scout.scoutingType == ScoutingCardSO.ScoutingType.OrbitalScan)
                return MainGameData.OrbitalScanEnergyCost;
            return 0;
        }

        public static int MineralCost(BuildingSO building)
        {
            if (building == null) return 0;
            if (BuildingSiteRegistry.IsMineBuilding(building))
                return MainGameData.MineMineralCost;
            if (!TryGetMainGameId(building, out var id) || id == MainGameBuildingId.None || id == MainGameBuildingId.CommandPost)
                return 0;
            return MainGameData.MineralCost(id);
        }

        public static bool IsMainGameScanCard(BlueprintCardSO card)
        {
            if (card == null) return false;
            if (card is ScoutingCardSO scout)
            {
                return scout.scoutingType == ScoutingCardSO.ScoutingType.SurveyDrone
                    || scout.scoutingType == ScoutingCardSO.ScoutingType.OrbitalScan;
            }
            string n = card.cardName ?? card.name ?? "";
            return n.IndexOf("Survey", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Orbital", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Scan", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static bool MatchName(string n, out MainGameBuildingId id)
        {
            id = MainGameBuildingId.None;
            if (string.IsNullOrEmpty(n)) return false;

            // Brian 2026-12-17 (t821u): GHG Factory before the generic "Greenhouse" check below.
            if (n.IndexOf("GHG", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Greenhouse-gas", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Greenhouse Gas", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.GhgFactory;
                return true;
            }
            // PK item 67: dedicated Waste Recycler.
            if (n.IndexOf("Waste Recycler", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Septic", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.WasteRecycler;
                return true;
            }
            if (n.IndexOf("Moderate Heater", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.ModerateHeater;
                return true;
            }
            if (n.IndexOf("Water Pump", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.WaterPump;
                return true;
            }
            if (n.IndexOf("Outdoor Farm", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.OutdoorFarm;
                return true;
            }
            if (n.IndexOf("Hydroponics", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.Hydroponics;
                return true;
            }
            if (n.IndexOf("QRF Station", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.QrfStation;
                return true;
            }
            if (n.IndexOf("foundry", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.Foundry;
                return true;
            }
            // PK 26: research-tree buildings before the generic checks below.
            if (n.IndexOf("Science Lab", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.ScienceLab;
                return true;
            }
            if (n.IndexOf("Sabatier", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.SabatierPlant;
                return true;
            }
            // PK 32 (b): reactor tiers and the cable, before the generic checks below.
            if (n.IndexOf("Kilopower", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.Kilopower;
                return true;
            }
            if (n.IndexOf("Colony Reactor", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.ColonyReactor;
                return true;
            }
            if (n.IndexOf("Power Cable", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.PowerCable;
                return true;
            }
            if (n.IndexOf("Nuclear Reactor", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.SmallReactor;
                return true;
            }
            // PK 25 (b): CO2 Collector before any CO2/air name checks below.
            if (n.IndexOf("CO2 Collector", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.Co2Collector;
                return true;
            }
            // PK 25 (a): before the generic "Processor"/"Oxygen" checks below.
            if (n.IndexOf("Regolith Processor", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.RegolithProcessor;
                return true;
            }

            if (n.IndexOf("Aquifer", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Water Ice", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (n.IndexOf("Iron", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Ore Extractor", StringComparison.OrdinalIgnoreCase) >= 0)
                    return false;
                id = MainGameBuildingId.Aquifer;
                return true;
            }
            // Life-support plant — not Atmospheric Condenser.
            if (n.IndexOf("Atmosphere Processor", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Oxygen Processor", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.Oxygen;
                return true;
            }
            if (n.IndexOf("Oxygen", StringComparison.OrdinalIgnoreCase) >= 0
                && n.IndexOf("Atmos", StringComparison.OrdinalIgnoreCase) < 0)
            {
                id = MainGameBuildingId.Oxygen;
                return true;
            }
            // Colonist needs: food and day-off buildings.
            if (n.IndexOf("Greenhouse", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.Greenhouse;
                return true;
            }
            if (n.IndexOf("Green Commons", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.Commons;
                return true;
            }
            // Solar Panel / Solar Array only — not Solar Greenhouse.
            if ((n.IndexOf("Solar Panel", StringComparison.OrdinalIgnoreCase) >= 0
                 || n.IndexOf("Solar Array", StringComparison.OrdinalIgnoreCase) >= 0)
                && n.IndexOf("Greenhouse", StringComparison.OrdinalIgnoreCase) < 0)
            {
                id = MainGameBuildingId.Solar;
                return true;
            }
            if (n.IndexOf("Habitat", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("BioDome", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Bio Dome", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.Habitat;
                return true;
            }
            // MainGame storm power — hill windmill (not volcano Geothermal).
            if (n.IndexOf("Wind", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Windmill", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.WindTurbine;
                return true;
            }
            if (n.IndexOf("Command Post", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id = MainGameBuildingId.CommandPost;
                return true;
            }
            return false;
        }
    }
}
