using System;
using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Item 50 (Brian t749u, 2026-12-16): concept-art Mars base look. Completed pressurized buildings that sit on
    /// neighbouring grid cells (Habitats, Science Labs, Commons, Greenhouses, Bio-Domes …) are joined by short connector
    /// tubes. Cells in the same grid row or column get one straight tube along that axis; a diagonal hex neighbour gets a
    /// crisp 90° L-elbow (long leg along X, short leg along Z). Visual only: links, costs, power and rules are untouched.
    /// </summary>
    public static class MainGamePressurizedCorridors
    {
        /// <summary>Building names (substring match) that count as pressurized, crew-occupied modules.</summary>
        static readonly string[] PressurizedKeywords =
        {
            "Habitat", "Science Lab", "Commons", "Greenhouse", "Bio-Dome", "Greenery Dome", "Biosphere",
        };

        /// <summary>Seconds between cheap "did the pressurized layout change?" checks.</summary>
        const float CheckEvery = 0.75f;

        static GameObject root;
        static int lastKey = int.MinValue;
        static float nextCheck;
        static readonly Dictionary<Vector2Int, BaseBuilding> cells = new();
        static readonly List<Vector2Int> neighborBuf = new(6);
        static readonly List<Vector3> pathBuf = new(3);

        /// <summary>Called every frame from MainGameController.LateUpdate; rebuilds only when the layout changes.</summary>
        public static void Tick()
        {
            if (!MainGameController.IsActive) { Clear(); return; }
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + CheckEvery;
            Refresh(false);
        }

        public static void Clear()
        {
            if (root != null) Object.Destroy(root);
            root = null;
            lastKey = int.MinValue;
        }

        public static void Refresh(bool force)
        {
            bool solid = BlueprintDraftManager.TubesAreSolid;
            cells.Clear();
            int key = solid ? 7 : 3;
            foreach (var b in BaseBuilding.ActiveBuildings)
            {
                if (!IsPressurized(b)) continue;
                var cell = ColonyTileGrid.WorldToCell(b.transform.position);
                if (cells.ContainsKey(cell)) continue;
                cells[cell] = b;
                key += (cell.x * 73856093) ^ (cell.y * 19349663); // order-independent layout hash
            }
            key ^= cells.Count * 83492791;
            if (!force && key == lastKey) return;
            lastKey = key;

            if (root != null) Object.Destroy(root);
            root = null;
            if (cells.Count < 2) return;

            root = new GameObject("Pressurized Colony Corridors");
            foreach (var kv in cells)
            {
                Vector2Int a = kv.Key;
                ColonyTileGrid.CollectOrthogonalNeighborCells(a, neighborBuf);
                for (int i = 0; i < neighborBuf.Count; i++)
                {
                    Vector2Int n = neighborBuf[i];
                    if (!cells.ContainsKey(n) || !IsFirstOfPair(a, n)) continue;
                    BuildCorridor(a, n, solid);
                }
            }
        }

        /// <summary>Each neighbour pair is drawn once.</summary>
        static bool IsFirstOfPair(Vector2Int a, Vector2Int b) => a.x < b.x || (a.x == b.x && a.y < b.y);

        static void BuildCorridor(Vector2Int a, Vector2Int b, bool solid)
        {
            Vector3 pa = ColonyTileGrid.CellToWorldOnGround(a);
            Vector3 pb = ColonyTileGrid.CellToWorldOnGround(b);
            pathBuf.Clear();
            pathBuf.Add(pa);
            if (!ColonyTileGrid.AreAxisAligned(a, b))
            {
                // Diagonal hex neighbour on the aligned lattice: run along X first, then a clean 90° elbow along Z.
                Vector3 elbow = new Vector3(pb.x, 0f, pa.z);
                elbow.y = ColonyTileGrid.SampleGroundY(elbow);
                pathBuf.Add(elbow);
            }
            pathBuf.Add(pb);

            var go = new GameObject("Corridor_" + a.x + "_" + a.y + "__" + b.x + "_" + b.y);
            go.transform.SetParent(root.transform, false);
            // trimStart / trimEnd keep the tube collars off each building body.
            if (PressurizedTubeMesh.BuildPath(go.transform, pathBuf, solid, true, true) == null)
                Object.Destroy(go);
        }

        static bool IsPressurized(BaseBuilding b)
        {
            if (b == null || !b.enabled || b.Owner != Owner.Player1) return false;
            if (b.name.StartsWith("Ghost_", StringComparison.Ordinal)
                || b.name.StartsWith("GhostPreview_", StringComparison.Ordinal))
                return false;
            if (b.Progress.State != BuildingProgress.BuildingState.Completed) return false;
            var so = b.ResolvedBuildingSO;
            if (so == null || string.IsNullOrEmpty(so.Name)) return false;
            for (int i = 0; i < PressurizedKeywords.Length; i++)
                if (so.Name.IndexOf(PressurizedKeywords[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }
    }
}
