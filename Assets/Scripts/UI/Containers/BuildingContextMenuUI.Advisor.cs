using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.UI.Containers
{
    /// <summary>
    /// Power advisor (t736u): open a building's right-click menu straight on the Connect Power / Link route preview.
    /// HGW-180: Best Power Routing opens a link from a picked grid, or a Move (unplug, then cable to a grid with spare kW).
    /// </summary>
    public partial class BuildingContextMenuUI
    {
        bool OpenMenuOnTile(int tile)
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null || ctrl.Colony == null) return false;
            BaseBuilding found = null;
            foreach (var b in BaseBuilding.ActiveBuildings)
            {
                if (b == null || b.Owner != Owner.Player1) continue;
                if (ctrl.TryResolveBuildingTile(b, out int t) && t == tile) { found = b; break; }
            }
            if (found == null) return false;
            var cam = Camera.main;
            Vector2 sp = cam != null ? (Vector2)cam.WorldToScreenPoint(found.transform.position) : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            Show(found, sp);
            powerTile = tile;
            connectTile = tile;
            return true;
        }

        public bool ShowPowerPreviewForTile(int tile, bool link) => ShowPowerPreviewForTile(tile, link, -1);

        /// <summary><paramref name="pick"/> is a tile on the grid to run from / link to (-1 = nearest).</summary>
        public bool ShowPowerPreviewForTile(int tile, bool link, int pick)
        {
            if (!OpenMenuOnTile(tile)) return false;
            var col = MainGameController.Instance.Colony;
            if (BeginPowerPreview(col, link, pick)) return true;
            return pick >= 0 && BeginPowerPreview(col, link, -1);
        }

        /// <summary>HGW-180: unplug the building and preview a cable from the grid at <paramref name="pick"/>.</summary>
        public bool ShowMovePreviewForTile(int tile, int pick)
        {
            if (!OpenMenuOnTile(tile)) return false;
            return BeginMove(MainGameController.Instance.Colony, tile, pick);
        }
    }
}
