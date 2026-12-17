using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.UI.Containers
{
    /// <summary>Power advisor (t736u): open a building's right-click menu straight on the Connect Power / Link route preview.</summary>
    public partial class BuildingContextMenuUI
    {
        public bool ShowPowerPreviewForTile(int tile, bool link)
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
            return BeginPowerPreview(ctrl.Colony, link, -1);
        }
    }
}

