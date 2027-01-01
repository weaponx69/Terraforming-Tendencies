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
        /// <summary>PK 32 (b): shifts of Engineer restart left after a reactor scram (0 = running). Output is 0 meanwhile.</summary>
        public int ScramLeft;
        /// <summary>PK 32 (b): this reactor already scrammed during the current dust storm (at most once per storm).</summary>
        public bool ScrammedThisStorm;
        /// <summary>PK t606u: piled foundation, safe on thawed ground (MainGameThawGround.cs). Cleared on demolish.</summary>
        public bool Piled;
        /// <summary>Repair sign-off: the player approved repairing this broken building / restarting this scrammed reactor.</summary>
        public bool RepairApproved;
        /// <summary>Breakdown decision events (Brian 2026-12-20): jury-rigged bypass. Online at half output, still needs a full repair.</summary>
        public bool Bypassed;
        /// <summary>Breakdown decision events: the player already answered this breakdown's decision window (no re-pop).</summary>
        public bool BreakdownDecided;
        /// <summary>HGW-341: operational age of this structure in Earth years (50-100 yr lifespan).</summary>
        public float AgeYears;
        /// <summary>HGW-341: MarsEra (0-4) this structure was built or last refurbished in.</summary>
        public int BuiltEra;
        /// <summary>HGW-341: true once the 80% end-of-life warning has been logged.</summary>
        public bool EndOfLifeWarned;
        /// <summary>HGW-357: buried under compacted Martian regolith (shielded from cosmic rays).</summary>
        public bool RegolithBuried;
        /// <summary>HGW-357: a burial crew is piling regolith on this structure.</summary>
        public bool BurialOrdered;
        /// <summary>HGW-357: crew-hours of regolith burial done so far.</summary>
        public float BurialHoursDone;
        /// <summary>HGW-358: finished compacted camp path on this tile.</summary>
        public bool CampPath;
        /// <summary>HGW-358: the path crew is grading this tile.</summary>
        public bool CampPathOrdered;
        /// <summary>HGW-358: crew-hours of grading done so far.</summary>
        public float CampPathHoursDone;
        /// <summary>HGW-358: placement order stamp (path crew works tiles in the order laid).</summary>
        public int CampPathOrder;
        /// <summary>HGW-431: FabricationTier (1-4) of printed components used on this tile.</summary>
        public int PrintTier;
        /// <summary>HGW-431: protective regolith berm completed on this tile.</summary>
        public bool BermBuilt;
        /// <summary>HGW-431: QRF piled foundation currently underway on this tile.</summary>
        public bool PileOrdered;
    }

    public sealed class MainGameSite
    {
        public int Tile;
        public MainGameBuildingId Id;
        public int WeeksDone;
        public int WeeksTotal;
        /// <summary>Placement order (higher = the player's latest order; crews claim it first).</summary>
        public int Order;
        /// <summary>Part C (2026-12-11): crew-hours put in. Each builder on the pad adds one per work hour.</summary>
        public float WorkHours;
        /// <summary>Part C: crew-hours the job needs (Materials x 2 + 8). 0 = work it out from <see cref="Id"/>.</summary>
        public float CrewHoursTotal;
        /// <summary>HGW-233 (Brian, 2026-12-19): this pad deploys a pre-assembled Ship Cargo prefab, so it needs only 1 builder.</summary>
        public bool ShipCargoDrop;
        /// <summary>HGW-431: print order ID when building components must finish printing before assembly.</summary>
        public string PrintOrderId = "";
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
