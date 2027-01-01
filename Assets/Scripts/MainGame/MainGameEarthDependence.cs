using System.Text;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK t601u (Brian 2026-12-13): Earth Dependence — how much the colony still needs Earth/orbital
    /// supply. Equal weight per need; a need drops when the colony has a local production recipe.
    /// Derived from colony state (no save field).
    /// </summary>
    public enum EarthSupplyNeed
    {
        Air = 0,
        Water = 1,
        Fuel = 2,
        Food = 3,
        Materials = 4,
        SpareParts = 5,
        PowerGear = 6,
        Electronics = 7,
        Medicine = 8,
    }

    public static class MainGameEarthDependence
    {
        public const int NeedCount = 9;

        public static readonly EarthSupplyNeed[] AllNeeds =
        {
            EarthSupplyNeed.Air,
            EarthSupplyNeed.Water,
            EarthSupplyNeed.Fuel,
            EarthSupplyNeed.Food,
            EarthSupplyNeed.Materials,
            EarthSupplyNeed.SpareParts,
            EarthSupplyNeed.PowerGear,
            EarthSupplyNeed.Electronics,
            EarthSupplyNeed.Medicine,
        };

        public static string Label(EarthSupplyNeed need) => need switch
        {
            EarthSupplyNeed.Air => "Air",
            EarthSupplyNeed.Water => "Water",
            EarthSupplyNeed.Fuel => "Fuel",
            EarthSupplyNeed.Food => "Food",
            EarthSupplyNeed.Materials => "Building materials",
            EarthSupplyNeed.SpareParts => "Spare parts",
            EarthSupplyNeed.PowerGear => "Power gear",
            EarthSupplyNeed.Electronics => "Electronics",
            EarthSupplyNeed.Medicine => "Medicine",
            _ => need.ToString()
        };

        /// <summary>True when this need still draws from Earth / orbital drops.</summary>
        public static bool StillNeedsEarth(MainGameColony colony, EarthSupplyNeed need)
        {
            if (colony == null) return true;
            return !HasLocalRecipe(colony, need);
        }

        /// <summary>Local production recipe online (building producing, or research that unlocks the recipe).</summary>
        public static bool HasLocalRecipe(MainGameColony colony, EarthSupplyNeed need)
        {
            if (colony == null) return false;
            switch (need)
            {
                case EarthSupplyNeed.Air:
                    // Crew life-support oxygen from a powered Atmosphere Processor (not planetary terraform).
                    return colony.AnyPoweredOxygen();
                case EarthSupplyNeed.Water:
                    // Ice Aquifer reaching ice is the local drinking-water / ice path.
                    return colony.AnyCompleteAquiferReachingIce();
                case EarthSupplyNeed.Fuel:
                    return AnyFinished(colony, MainGameBuildingId.SabatierPlant);
                case EarthSupplyNeed.Food:
                    return colony.AnyHydroRackComplete
                           || AnyFinished(colony, MainGameBuildingId.Greenhouse);
                case EarthSupplyNeed.Materials:
                    return colony.HasFinishedMaterialsMine()
                           || AnyFinished(colony, MainGameBuildingId.RegolithProcessor)
                           || colony.HasPoweredStaffedPrinter();
                case EarthSupplyNeed.SpareParts:
                    // HGW-431: powered, staffed Workshop or Foundry makes spare parts local (existing 3D-Printed Parts route also counts).
                    return colony.HasPoweredStaffedPrinter()
                           || (colony.Research != null
                               && colony.Research.IsUnlocked(MainGameResearchId.PrintedParts)
                               && AnyFinished(colony, MainGameBuildingId.RegolithProcessor));
                case EarthSupplyNeed.PowerGear:
                    return AnyFinished(colony, MainGameBuildingId.Solar)
                           || AnyFinished(colony, MainGameBuildingId.WindTurbine)
                           || AnyFinished(colony, MainGameBuildingId.Kilopower)
                           || AnyFinished(colony, MainGameBuildingId.SmallReactor)
                           || AnyFinished(colony, MainGameBuildingId.ColonyReactor);
                case EarthSupplyNeed.Electronics:
                    return colony.Research != null
                           && colony.Research.IsUnlocked(MainGameResearchId.LocalElectronics);
                case EarthSupplyNeed.Medicine:
                    return colony.Research != null
                           && colony.Research.IsUnlocked(MainGameResearchId.LocalMedicine);
                default:
                    return false;
            }
        }

        static bool AnyFinished(MainGameColony colony, MainGameBuildingId id)
        {
            if (colony?.Board?.Tiles == null) return false;
            foreach (var t in colony.Board.Tiles)
            {
                if (t.Building == id && !t.Broken) return true;
            }
            return false;
        }

        public static int EarthNeedCount(MainGameColony colony)
        {
            int n = 0;
            for (int i = 0; i < AllNeeds.Length; i++)
                if (StillNeedsEarth(colony, AllNeeds[i])) n++;
            return n;
        }

        public static int LocalNeedCount(MainGameColony colony) => NeedCount - EarthNeedCount(colony);

        /// <summary>0–100: share of needs still on Earth supply (equal weight).</summary>
        public static int DependencePercent(MainGameColony colony)
        {
            if (NeedCount <= 0) return 0;
            return (EarthNeedCount(colony) * 100 + NeedCount / 2) / NeedCount;
        }

        /// <summary>Banner chip: "EARTH 78%" (or "EARTH local" at 0).</summary>
        public static string MeterChip(MainGameColony colony)
        {
            int p = DependencePercent(colony);
            return p <= 0 ? "EARTH local" : $"EARTH {p}%";
        }

        /// <summary>One line for the Details panel.</summary>
        public static string DetailBlock(MainGameColony colony)
        {
            var sb = new StringBuilder();
            sb.Append("EARTH DEPENDENCE ").Append(DependencePercent(colony)).Append("% · ")
                .Append(LocalNeedCount(colony)).Append('/').Append(NeedCount).Append(" local");
            sb.AppendLine();
            string term = colony != null ? colony.DependenceTermDetail() : "";
            if (!string.IsNullOrEmpty(term)) sb.AppendLine(term);
            for (int i = 0; i < AllNeeds.Length; i++)
            {
                var need = AllNeeds[i];
                bool local = HasLocalRecipe(colony, need);
                sb.Append(local ? "[local] " : "[EARTH] ");
                sb.Append(Label(need));
                if (i < AllNeeds.Length - 1) sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
