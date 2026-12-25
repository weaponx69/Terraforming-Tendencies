using System;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Individual MainGame resource stocks (<see cref="MainGameResourceId.Minerals"/> is shown as Materials in UI).
    /// Ice stays on <see cref="MainGameColony.IceStock"/>; these cover mineable deposits.
    /// </summary>
    public enum MainGameResourceId
    {
        Minerals = 0,
        Gas = 1,
        Iron = 2,
        Regolith = 3,
        /// <summary>PK 25 (b): CO2 gathered from the thin air by a CO2 Collector. Appended: saves store the int.</summary>
        Co2 = 4,
        /// <summary>PK 26: methane fuel from the Sabatier Plant, stored for rovers and the hopper. Appended.</summary>
        Methane = 5,
        /// <summary>PK 26: oxygen from the Sabatier Plant's water electrolysis, stored as rocket oxidizer (not added to the air). Appended.</summary>
        Oxidizer = 6,
        /// <summary>M82 (PK 25b): hematite beds. The mine feeds Iron plus bonus Materials. Appended: saves store the int.</summary>
        Hematite = 7,
        /// <summary>M82 (PK 25b): hydrated sulfate beds, stored as the Sulfate stock. Appended.</summary>
        Sulfate = 8
    }

    public static class MainGameResourceIdUtil
    {
        public static readonly MainGameResourceId[] All =
        {
            MainGameResourceId.Minerals,
            MainGameResourceId.Gas,
            MainGameResourceId.Iron,
            MainGameResourceId.Regolith,
            MainGameResourceId.Co2,
            MainGameResourceId.Methane,
            MainGameResourceId.Oxidizer,
            MainGameResourceId.Hematite,
            MainGameResourceId.Sulfate
        };

        public static bool TryParse(string typeName, out MainGameResourceId id)
        {
            id = default;
            if (string.IsNullOrEmpty(typeName)) return false;
            if (typeName.Equals("Minerals", StringComparison.OrdinalIgnoreCase)
                || typeName.Equals("Materials", StringComparison.OrdinalIgnoreCase))
            {
                id = MainGameResourceId.Minerals;
                return true;
            }
            if (typeName.Equals("Gas", StringComparison.OrdinalIgnoreCase))
            {
                id = MainGameResourceId.Gas;
                return true;
            }
            if (typeName.Equals("Iron", StringComparison.OrdinalIgnoreCase))
            {
                id = MainGameResourceId.Iron;
                return true;
            }
            if (typeName.Equals("CO2", StringComparison.OrdinalIgnoreCase))
            {
                id = MainGameResourceId.Co2;
                return true;
            }
            if (typeName.Equals("Methane", StringComparison.OrdinalIgnoreCase))
            {
                id = MainGameResourceId.Methane;
                return true;
            }
            if (typeName.Equals("Oxygen fuel", StringComparison.OrdinalIgnoreCase)
                || typeName.Equals("Oxidizer", StringComparison.OrdinalIgnoreCase))
            {
                id = MainGameResourceId.Oxidizer;
                return true;
            }
            if (typeName.Equals("Regolith", StringComparison.OrdinalIgnoreCase))
            {
                id = MainGameResourceId.Regolith;
                return true;
            }
            if (typeName.Equals("Hematite", StringComparison.OrdinalIgnoreCase))
            {
                id = MainGameResourceId.Hematite;
                return true;
            }
            if (typeName.Equals("Sulfate", StringComparison.OrdinalIgnoreCase)
                || typeName.Equals("Sulfates", StringComparison.OrdinalIgnoreCase))
            {
                id = MainGameResourceId.Sulfate;
                return true;
            }
            return false;
        }

        public static string ToTypeName(MainGameResourceId id) => id switch
        {
            MainGameResourceId.Minerals => "Materials",
            MainGameResourceId.Gas => "Gas",
            MainGameResourceId.Iron => "Iron",
            MainGameResourceId.Regolith => "Regolith",
            MainGameResourceId.Co2 => "CO2",
            MainGameResourceId.Methane => "Methane",
            MainGameResourceId.Oxidizer => "Oxygen fuel",
            MainGameResourceId.Hematite => "Hematite",
            MainGameResourceId.Sulfate => "Sulfate",
            _ => id.ToString()
        };

        /// <summary>
        /// True when a deposit or card type name refers to <paramref name="id"/>.
        /// Pads are tagged "Minerals"; the HUD name is "Materials". Both match.
        /// </summary>
        public static bool NamesMatch(MainGameResourceId id, string typeName) =>
            TryParse(typeName, out var parsed) && parsed == id;
    }
}
