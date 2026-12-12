using GameDevTV.RTS.Player;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>MainGame suggest ghost — maps the visible drill mesh to the board tile you can build on.</summary>
    public class MainGameRevealGhostPad : MonoBehaviour
    {
        public int BoardTileIndex = -1;

        /// <summary>Ghost objects are named "RevealGhost_" + the building's name.</summary>
        public const string GhostNamePrefix = "RevealGhost_";

        public bool IsGhostFor(string buildingName) =>
            !string.IsNullOrEmpty(buildingName) && name == GhostNamePrefix + buildingName;

        /// <summary>
        /// Nearest suggest-ghost pad within range. With <paramref name="preferBuilding"/> the card's own ghost wins over another
        /// building's ghost that happens to be closer (a Deep-Core ghost used to capture the Ice Aquifer ghost); with none of the
        /// card's ghosts in range any ghost still counts, as before.
        /// </summary>
        public static bool TryGetPadNear(Vector3 world, float maxHorizontalDist, out int boardTile, out Vector3 padWorld,
            string preferBuilding = null)
        {
            boardTile = -1;
            padWorld = default;
            var pads = Object.FindObjectsByType<MainGameRevealGhostPad>(FindObjectsInactive.Exclude);
            for (int pass = 0; pass < 2; pass++)
            {
                bool ownOnly = pass == 0 && !string.IsNullOrEmpty(preferBuilding);
                if (pass == 1 && string.IsNullOrEmpty(preferBuilding)) break;
                float bestSq = maxHorizontalDist * maxHorizontalDist;
                for (int i = 0; i < pads.Length; i++)
                {
                    var pad = pads[i];
                    if (pad == null || pad.BoardTileIndex < 0) continue;
                    if (ownOnly && !pad.IsGhostFor(preferBuilding)) continue;
                    float sq = ColonyTileGrid.HorizontalDistSq(world, pad.transform.position);
                    if (sq > bestSq) continue;
                    bestSq = sq;
                    boardTile = pad.BoardTileIndex;
                    padWorld = pad.transform.position;
                }
                if (boardTile >= 0) return true;
            }
            return boardTile >= 0;
        }
    }
}