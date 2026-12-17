using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.Player
{
    /// <summary>
    /// Combolands-style flat-topped hex grid for card placement.
    /// <see cref="TileSize"/> is center-to-vertex radius so one hex ≈ one building (~5 m across).
    /// </summary>
    public static class ColonyTileGrid
    {
        /// <summary>Hex outer radius (center → vertex). Flat-to-flat width = √3 × TileSize ≈ 4.3 m; vertex span = 2 × TileSize = 5 m.</summary>
        public const float TileSize = 2.5f;

        /// <summary>Horizontal span of a hex (vertex to vertex).</summary>
        public static float HexWidth => TileSize * 2f;

        /// <summary>Vertical span of a hex (flat to flat).</summary>
        public static float HexHeight => TileSize * Sqrt3;

        private const float Sqrt3 = 1.73205080757f;

        /// <summary>Stay on the current snap cell until the cursor clearly enters another.</summary>
        public const float StickRadius = TileSize * 0.85f;

        /// <summary>Extra distance the new cell must beat before we leave the sticky cell.</summary>
        public const float StickHysteresis = TileSize * 0.35f;

        /// <summary>Flat-topped axial neighbor offsets (edge-adjacent).</summary>
        private static readonly Vector2Int[] HexNeighbors =
        {
            new Vector2Int(+1, 0),
            new Vector2Int(+1, -1),
            new Vector2Int(0, -1),
            new Vector2Int(-1, 0),
            new Vector2Int(-1, +1),
            new Vector2Int(0, +1),
        };

        // ---------------------------------------------------------------------------------------------------------
        // Item 50 (Brian t749u, 2026-12-16): neat concept-art colony grid.
        // Cells keep their axial (q, r) hex coordinates, so adjacency, distance, combos and every board rule are unchanged.
        // Only the WORLD position changed: the old flat-topped hex layout pushed every odd column half a row (2.165 m)
        // up in Z, so buildings zig-zagged. Now odd columns are un-staggered by OddColumnUnstagger and every cell centre
        // sits on a crisp rectangular lattice: columns 3.75 m apart in X, rows 4.33 m apart in Z, in straight lines.
        // ---------------------------------------------------------------------------------------------------------

        /// <summary>X distance between neighbouring grid columns (1.5 × TileSize = 3.75 m).</summary>
        public static float ColumnSpacing => TileSize * 1.5f;

        /// <summary>Z distance between neighbouring grid rows (√3 × TileSize ≈ 4.33 m).</summary>
        public static float RowSpacing => TileSize * Sqrt3;

        /// <summary>Z shift applied to odd columns versus the old staggered hex layout (−2.165 m).</summary>
        public const float OddColumnUnstagger = -TileSize * Sqrt3 * 0.5f;

        /// <summary>Half the size of one aligned grid cell (x = half column, y = half row).</summary>
        public static Vector2 CellHalfExtents => new Vector2(ColumnSpacing * 0.5f, RowSpacing * 0.5f);

        /// <summary>floor(q / 2) for any sign of q.</summary>
        static int FloorHalf(int q) => (q - (q & 1)) / 2;

        /// <summary>Straight-line row index of a cell on the aligned lattice (cells in one row share the same Z).</summary>
        public static int AlignedRow(Vector2Int cell) => cell.y + FloorHalf(cell.x);

        /// <summary>Two cells share a grid column or a grid row, so a straight axis-aligned link joins them.</summary>
        public static bool AreAxisAligned(Vector2Int a, Vector2Int b) => a.x == b.x || AlignedRow(a) == AlignedRow(b);

        /// <summary>
        /// Aligned rectangular centre of cell (q, r): the legacy staggered hex centre, with odd q columns moved by
        /// <see cref="OddColumnUnstagger"/> so all columns line up.
        /// </summary>
        public static Vector3 AlignedCellCenter(Vector2Int cell, float y)
        {
            float x = ColumnSpacing * cell.x;
            float z = TileSize * ((Sqrt3 / 2f) * cell.x + Sqrt3 * cell.y); // legacy staggered hex centre
            if ((cell.x & 1) != 0) z += OddColumnUnstagger;                  // un-stagger odd columns
            return new Vector3(x, y, z);
        }

        /// <summary>Same XZ snapped to the exact centre of the grid cell it is in; Y is kept.</summary>
        public static Vector3 SnapToCellCenterXZ(Vector3 world) => AlignedCellCenter(WorldToCell(world), world.y);

        /// <summary>Inverse of <see cref="AlignedCellCenter"/>: nearest aligned cell (rectangular cells, 3.75 × 4.33 m).</summary>
        public static Vector2Int WorldToCell(Vector3 world)
        {
            int q = Mathf.RoundToInt(world.x / ColumnSpacing);
            int row = Mathf.RoundToInt(world.z / RowSpacing);
            return new Vector2Int(q, row - FloorHalf(q));
        }

        /// <summary>World centre of a cell. Item 50: always the aligned (un-staggered) lattice centre.</summary>
        public static Vector3 CellToWorld(Vector2Int cell, float y) => AlignedCellCenter(cell, y);

        /// <summary>Cell center with Y from planet Terrain (or 0 if none).</summary>
        public static Vector3 CellToWorldOnGround(Vector2Int cell)
        {
            Vector3 p = CellToWorld(cell, 0f);
            p.y = SampleGroundY(p);
            return p;
        }

        /// <summary>Hex center Y from highest ground sample in the cell (slopes / hill pads).</summary>
        public static Vector3 CellToWorldOnHighestGround(Vector2Int cell)
        {
            Vector3 center = CellToWorld(cell, 0f);
            center.y = HighestGroundYInCell(cell);
            return center;
        }

        /// <summary>Max terrain Y sampled across the hex (center + inner + rim).</summary>
        public static float HighestGroundYInCell(Vector2Int cell)
        {
            Vector3 center = CellToWorld(cell, 0f);
            float y = SampleGroundY(center);
            SampleHexRingY(center, TileSize * 0.42f, ref y);
            SampleHexRingY(center, TileSize * 0.88f, ref y);
            return y;
        }

        /// <summary>Peak − valley inside the hex — used to avoid hillside build suggests.</summary>
        public static float HexLocalSlopeMeters(Vector2Int cell)
        {
            Vector3 center = CellToWorld(cell, 0f);
            float minY = SampleGroundY(center);
            float maxY = minY;
            AccumulateHexRingSlope(center, TileSize * 0.42f, ref minY, ref maxY);
            AccumulateHexRingSlope(center, TileSize * 0.88f, ref minY, ref maxY);
            return maxY - minY;
        }

        static void SampleHexRingY(Vector3 center, float radius, ref float maxY)
        {
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                var sample = center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                maxY = Mathf.Max(maxY, SampleGroundY(sample));
            }
        }

        static void AccumulateHexRingSlope(Vector3 center, float radius, ref float minY, ref float maxY)
        {
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                var sample = center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                float sy = SampleGroundY(sample);
                minY = Mathf.Min(minY, sy);
                maxY = Mathf.Max(maxY, sy);
            }
        }

        /// <summary>Ground height: the terrain, or the Starship's level landing pad where it fills a low spot under the hull.</summary>
        public static float SampleGroundY(Vector3 worldPos)
        {
            float y = SampleTerrainY(worldPos);
            if (StarshipCommandPostMesh.LandingPadHeightAt(worldPos, out float py) && py > y) y = py;
            return y;
        }

        /// <summary>Bare terrain height (visible mesh), ignoring the Starship landing pad.</summary>
        public static float SampleTerrainY(Vector3 worldPos)
        {
            if (PlanetGenerator.Instance != null)
                return PlanetGenerator.Instance.SampleGroundY(worldPos);
            return worldPos.y;
        }

        public static Vector3 SnapToTile(Vector3 world)
        {
            Vector2Int cell = WorldToCell(world);
            Vector3 p = CellToWorld(cell, world.y);
            if (PlanetGenerator.Instance != null)
                p.y = PlanetGenerator.Instance.SampleGroundY(p);
            return p;
        }

        public static float HorizontalDistSq(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        public static int HexDistance(Vector2Int a, Vector2Int b)
        {
            int dq = a.x - b.x;
            int dr = a.y - b.y;
            return (Mathf.Abs(dq) + Mathf.Abs(dq + dr) + Mathf.Abs(dr)) / 2;
        }

        /// <summary>
        /// Snap to the hex under the cursor. Occupied cells resolve to the nearest empty
        /// edge. Optional sticky cell prevents flickering between neighbors.
        /// </summary>
        public static Vector3 SnapForPlacement(
            Vector3 rawWorld,
            Owner owner,
            ref Vector2Int? stickyCell,
            out int joinCount)
        {
            joinCount = 0;
            HashSet<Vector2Int> occupied = GetOccupiedCells(owner);
            Vector2Int desired = ResolveDesiredCell(rawWorld, occupied);

            Vector2Int chosen = desired;
            if (stickyCell.HasValue)
            {
                Vector2Int sticky = stickyCell.Value;
                bool stickyValid = !occupied.Contains(sticky);
                if (stickyValid)
                {
                    Vector3 stickyWorld = CellToWorld(sticky, rawWorld.y);
                    float distStickySq = HorizontalDistSq(rawWorld, stickyWorld);
                    float stickRadiusSq = StickRadius * StickRadius;

                    if (distStickySq <= stickRadiusSq)
                    {
                        chosen = sticky;
                    }
                    else if (sticky == desired)
                    {
                        chosen = sticky;
                    }
                    else
                    {
                        Vector3 desiredWorld = CellToWorld(desired, rawWorld.y);
                        float distDesiredSq = HorizontalDistSq(rawWorld, desiredWorld);
                        float hyst = StickHysteresis;
                        if (distDesiredSq + hyst * hyst < distStickySq)
                            chosen = desired;
                        else
                            chosen = sticky;
                    }
                }
            }

            if (occupied.Contains(chosen))
                chosen = ResolveDesiredCell(rawWorld, occupied);

            stickyCell = chosen;
            joinCount = CountOrthogonalNeighbors(chosen, occupied);
            return CellToWorldOnGround(chosen);
        }

        /// <summary>Keep XZ, set Y from planet height field (mesh / SampleGroundY).</summary>
        public static Vector3 ApplyGroundY(Vector3 world)
        {
            world.y = SampleGroundY(world);
            return world;
        }

        /// <summary>Stateless snap for final place / CanHandle (no hysteresis).</summary>
        public static Vector3 SnapForPlacement(Vector3 rawWorld, Owner owner, out int joinCount)
        {
            Vector2Int? sticky = null;
            return SnapForPlacement(rawWorld, owner, ref sticky, out joinCount);
        }

        private static Vector2Int ResolveDesiredCell(Vector3 rawWorld, HashSet<Vector2Int> occupied)
        {
            Vector2Int rawCell = WorldToCell(rawWorld);
            if (!occupied.Contains(rawCell))
                return rawCell;

            Vector2Int best = rawCell;
            float bestDistSq = float.MaxValue;
            bool found = false;
            for (int i = 0; i < HexNeighbors.Length; i++)
            {
                Vector2Int candidate = rawCell + HexNeighbors[i];
                if (occupied.Contains(candidate)) continue;

                Vector3 candWorld = CellToWorld(candidate, rawWorld.y);
                float distSq = HorizontalDistSq(rawWorld, candWorld);
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = candidate;
                    found = true;
                }
            }

            if (found) return best;

            // Boxed in — walk hex rings for any empty cell.
            for (int ring = 1; ring <= 3; ring++)
            {
                foreach (var candidate in CellsInRing(rawCell, ring))
                {
                    if (occupied.Contains(candidate)) continue;
                    Vector3 candWorld = CellToWorld(candidate, rawWorld.y);
                    float distSq = HorizontalDistSq(rawWorld, candWorld);
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        best = candidate;
                        found = true;
                    }
                }
                if (found) return best;
            }

            return rawCell;
        }

        /// <summary>Cells exactly <paramref name="radius"/> hexes from <paramref name="center"/>.</summary>
        public static IEnumerable<Vector2Int> HexRing(Vector2Int center, int radius) => CellsInRing(center, radius);

        private static IEnumerable<Vector2Int> CellsInRing(Vector2Int center, int radius)
        {
            if (radius <= 0)
            {
                yield return center;
                yield break;
            }

            Vector2Int hex = center + HexNeighbors[4] * radius; // start west
            for (int i = 0; i < 6; i++)
            {
                for (int j = 0; j < radius; j++)
                {
                    yield return hex;
                    hex += HexNeighbors[i];
                }
            }
        }

        private static Vector2Int AxialRound(float q, float r)
        {
            float s = -q - r;
            int qi = Mathf.RoundToInt(q);
            int ri = Mathf.RoundToInt(r);
            int si = Mathf.RoundToInt(s);

            float qDiff = Mathf.Abs(qi - q);
            float rDiff = Mathf.Abs(ri - r);
            float sDiff = Mathf.Abs(si - s);

            if (qDiff > rDiff && qDiff > sDiff)
                qi = -ri - si;
            else if (rDiff > sDiff)
                ri = -qi - si;

            return new Vector2Int(qi, ri);
        }

        static int occupiedCellsFrame = -1;
        static Owner occupiedCellsOwner;
        static HashSet<Vector2Int> occupiedCellsCache;

        public static HashSet<Vector2Int> GetOccupiedCells(Owner owner)
        {
            if (occupiedCellsCache != null
                && occupiedCellsOwner == owner
                && occupiedCellsFrame == Time.frameCount)
                return occupiedCellsCache;

            var set = new HashSet<Vector2Int>();
            foreach (var b in BaseBuilding.ActiveBuildings)
            {
                if (b == null || b.Owner != owner) continue;
                if (!b.enabled) continue;
                if (b.name.StartsWith("Ghost_", System.StringComparison.Ordinal)
                    || b.name.StartsWith("GhostPreview_", System.StringComparison.Ordinal))
                    continue;
                var state = b.Progress.State;
                if (state != BuildingProgress.BuildingState.Completed
                    && state != BuildingProgress.BuildingState.Building
                    && state != BuildingProgress.BuildingState.Paused)
                    continue;
                set.Add(WorldToCell(b.transform.position));
            }
            occupiedCellsFrame = Time.frameCount;
            occupiedCellsOwner = owner;
            occupiedCellsCache = set;
            return set;
        }

        public static int CountOrthogonalNeighbors(Vector2Int cell, Owner owner)
        {
            return CountOrthogonalNeighbors(cell, GetOccupiedCells(owner));
        }

        public static int CountOrthogonalNeighbors(Vector2Int cell, HashSet<Vector2Int> occupied)
        {
            int n = 0;
            for (int i = 0; i < HexNeighbors.Length; i++)
            {
                if (occupied.Contains(cell + HexNeighbors[i])) n++;
            }
            return n;
        }

        public static void CollectOrthogonalNeighborCells(Vector2Int cell, List<Vector2Int> results)
        {
            results.Clear();
            for (int i = 0; i < HexNeighbors.Length; i++)
                results.Add(cell + HexNeighbors[i]);
        }

        public static void CollectOrthogonalNeighborBuildings(
            Vector2Int cell, Owner owner, List<BaseBuilding> results)
        {
            results.Clear();
            var occupiedBuildings = new Dictionary<Vector2Int, BaseBuilding>();
            foreach (var b in BaseBuilding.ActiveBuildings)
            {
                if (b == null || b.Owner != owner) continue;
                if (!b.enabled) continue;
                if (b.name.StartsWith("Ghost_", System.StringComparison.Ordinal)
                    || b.name.StartsWith("GhostPreview_", System.StringComparison.Ordinal))
                    continue;
                var state = b.Progress.State;
                if (state != BuildingProgress.BuildingState.Completed
                    && state != BuildingProgress.BuildingState.Building)
                    continue;
                occupiedBuildings[WorldToCell(b.transform.position)] = b;
            }

            for (int i = 0; i < HexNeighbors.Length; i++)
            {
                if (occupiedBuildings.TryGetValue(cell + HexNeighbors[i], out var neighbor))
                    results.Add(neighbor);
            }
        }

        /// <summary>True when two world positions share an edge on the hex grid.</summary>
        public static bool AreOrthogonalNeighbors(Vector3 a, Vector3 b)
        {
            return HexDistance(WorldToCell(a), WorldToCell(b)) == 1;
        }
    }
}
