using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    public sealed class MainGameTile
    {
        public int Index;
        public MainGameFeature Feature;
        public int DepositLeft; // ice amount remaining
        public bool Revealed;
        public bool Lit; // reachable / power-lit ground for drone start
        public MainGameBuildingId Building;
        public bool Broken;
        /// <summary>Finished-building upgrade tier (0–2). Ice Aquifer and the Command Post are never upgraded.</summary>
        public int UpgradeTier;
        /// <summary>Card hazards: shifts of repair left while <see cref="Broken"/> (one Engineer or Builder a shift).</summary>
        public int RepairLeft;
        /// <summary>The <see cref="MainGameHazard"/> that broke it (for the job list and crew lines).</summary>
        public int BrokenBy;
    }

    public sealed class MainGameSite
    {
        public int Tile;
        public MainGameBuildingId Id;
        public int WeeksDone;
        public int WeeksTotal;
        /// <summary>Placement order (higher = the player's latest order; crews claim it first).</summary>
        public int Order;
    }

    public sealed class MainGameBoardState
    {
        public readonly List<MainGameTile> Tiles = new();
        public readonly List<MainGameSite> Sites = new();
        public readonly HashSet<int> FirstIceTiles = new();
        /// <summary>Non-first ice pads for step 4 (seeded or revealed after step 3).</summary>
        public readonly HashSet<int> SecondIceTiles = new();

        public MainGameTile At(int i) => Tiles[i];

        public int NeighborDistance(int a, int b)
        {
            // Filled by controller using ColonyTileGrid / hex distance.
            // For pure tests, inject via MainGameColony.SetDistanceFn.
            return 0;
        }
    }
}
