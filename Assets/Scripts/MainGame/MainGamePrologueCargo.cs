using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Prologue prefab economy (Brian t736u/t737u, approved 2026-12-16). Until Fabrication research, everything the colony
    /// sets up is a prefab or inflatable brought on the Starship or dropped by the corporation:
    /// - Ship cargo: each prologue prefab has a starting stock in the hold. Deploying from that stock costs 0 Materials.
    /// - Once the stock is used up, the next one is a corporation drop and costs Materials (the corporation currency).
    /// - Power cords: the Starship carries <see cref="StartingShipCords"/> tiles of cord. Cables use ship cord first
    ///   (0 Materials); past that, cord is bought from the corporation at 2 Materials a tile.
    /// The ship stock still on board is counted from what stands (or is being built) on the map, so demolishing a
    /// ship-stock building puts it back in the hold, and old saves load cleanly without new fields.
    /// STARTING STOCKS are starting values for Brian's playtest.
    /// </summary>
    public sealed partial class MainGameColony
    {
        public const int StartingShipCords = 50;
        /// <summary>PK item 49: supply drops can bring extra cord past the starting stock, up to this many tiles in the hold.</summary>
        public const int MaxShipCords = 200;

        /// <summary>Ship cord tiles still in the hold. -1 = not set yet (new run or old save): starts full.</summary>
        int shipCordsLeft = -1;

        public int ShipCordsLeft
        {
            get
            {
                if (shipCordsLeft < 0) shipCordsLeft = StartingShipCords;
                return shipCordsLeft;
            }
        }

        /// <summary>Any Fabrication-tier research done: the colony builds its own structures and the cargo rule ends.</summary>
        public bool FabricationResearched
        {
            get
            {
                if (Research == null) return false;
                foreach (MainGameResearchId id in Enum.GetValues(typeof(MainGameResearchId)))
                {
                    var node = MainGameTechTree.Get(id);
                    if (node != null && node.Tier == MainGameTechTier.Fabrication && Research.IsUnlocked(id)) return true;
                }
                return false;
            }
        }

        /// <summary>Starting ship stock of a prologue prefab, or 0 when it is not a ship-cargo prefab.</summary>
        public static int ShipCargoStart(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Aquifer => 2,
            MainGameBuildingId.Oxygen => 1,
            MainGameBuildingId.Solar => 4,
            MainGameBuildingId.WindTurbine => 2,
            MainGameBuildingId.Habitat => 2,
            MainGameBuildingId.Greenhouse => 1,
            MainGameBuildingId.Commons => 1,
            MainGameBuildingId.ScienceLab => 1,
            MainGameBuildingId.RegolithProcessor => 1,
            MainGameBuildingId.Co2Collector => 1,
            MainGameBuildingId.SabatierPlant => 1,
            _ => 0
        };

        int CountOnMapOrSites(MainGameBuildingId id)
        {
            int n = 0;
            foreach (var t in Board.Tiles) if (t.Building == id) n++;
            foreach (var s in Board.Sites) if (s.Id == id) n++;
            return n;
        }

        /// <summary>Helper for UI: this building is a prologue ship-cargo prefab.</summary>
        public static bool IsShipCargoPrefab(MainGameBuildingId id) => ShipCargoStart(id) > 0;

        /// <summary>Ship-stock units of <paramref name="id"/> still in the hold (Kilopower uses its own cargo count).</summary>
        public int ShipCargoLeft(MainGameBuildingId id)
        {
            if (id == MainGameBuildingId.Kilopower) return KilopowerCargoLeft;
            int start = ShipCargoStart(id) + SpareShipCargo(id); // PK item 49: spare prefabs from a supply drop
            if (start <= 0 || FabricationResearched) return 0;
            return Math.Max(0, start - CountOnMapOrSites(id));
        }

        /// <summary>Materials to place <paramref name="id"/> now: 0 from ship stock, otherwise the corporation price.</summary>
        public int PlacementCost(MainGameBuildingId id)
        {
            if (id == MainGameBuildingId.Kilopower) return 0;
            if (ShipCargoLeft(id) > 0) return 0;
            return MainGameData.MineralCost(id);
        }

        /// <summary>Card / hover cost text: "Ship cargo (2 left) · 0 Materials" or "Corp drop · 10 Materials".</summary>
        public string PlacementCostText(MainGameBuildingId id)
        {
            if (id == MainGameBuildingId.Kilopower) return $"Ship cargo ({KilopowerCargoLeft} left) · 0 Materials";
            int left = ShipCargoLeft(id);
            if (left > 0) return $"Ship cargo ({left} left) · 0 Materials";
            int cost = MainGameData.MineralCost(id);
            if (cost <= 0) return "";
            return ShipCargoStart(id) > 0 && !FabricationResearched
                ? $"Corp drop · {cost} Materials"
                : $"{cost} Materials";
        }

        // ── Power cords ─────────────────────────────────────────────────────

        /// <summary>Materials for a cable of <paramref name="tiles"/> tiles after using the ship cord in the hold.</summary>
        public int CableMaterialsCost(int tiles) => Math.Max(0, tiles - ShipCordsLeft) * ConnectPowerCostPerTile;

        /// <summary>Ship cord tiles a cable of <paramref name="tiles"/> tiles would use.</summary>
        public int CableShipCordsUsed(int tiles) => Math.Min(Math.Max(0, tiles), ShipCordsLeft);

        /// <summary>"ship cords (44 left)" or "12 Materials (corp cords)" or a mix.</summary>
        public string CableCostText(int tiles)
        {
            int fromShip = CableShipCordsUsed(tiles);
            int corp = Math.Max(0, tiles - fromShip);
            if (corp == 0) return $"ship cords ({ShipCordsLeft - fromShip} left)";
            int mats = corp * ConnectPowerCostPerTile;
            if (fromShip == 0) return $"{mats} Materials (corp cords)";
            return $"{fromShip} ship cords + {mats} Materials (corp cords)";
        }

        /// <summary>Pay for a new cable: ship cord first, then Materials. Records what was paid on the job.</summary>
        void PayForCable(int tiles, out int cordsUsed, out int materialsPaid)
        {
            cordsUsed = CableShipCordsUsed(tiles);
            materialsPaid = (tiles - cordsUsed) * ConnectPowerCostPerTile;
            shipCordsLeft = ShipCordsLeft - cordsUsed;
            if (materialsPaid > 0) TrySpendStock(MainGameResourceId.Minerals, materialsPaid);
        }

        /// <summary>Put <paramref name="cords"/> ship cord tiles back in the hold (never above the starting stock).</summary>
        void ReturnShipCords(int cords)
        {
            if (cords > 0) shipCordsLeft = Math.Min(Math.Max(StartingShipCords, ShipCordsLeft), ShipCordsLeft + cords);
        }

        /// <summary>PK item 49: a supply-drop crate of power cord delivered to the Starship hold.</summary>
        void AddShipCords(int cords)
        {
            if (cords > 0) shipCordsLeft = Math.Min(MaxShipCords, ShipCordsLeft + cords);
        }

        public void CapturePrologueCargoInto(MainGameColonySnapshot s)
        {
            if (s == null) return;
            s.shipCordsLeft = ShipCordsLeft;
        }

        public void RestorePrologueCargoFrom(MainGameColonySnapshot s)
        {
            shipCordsLeft = s != null && s.shipCordsLeft >= 0 ? Math.Min(MaxShipCords, s.shipCordsLeft) : StartingShipCords;
        }

        void ResetPrologueCargo() => shipCordsLeft = StartingShipCords;
    }
}

