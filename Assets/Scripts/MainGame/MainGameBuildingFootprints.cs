using System.Collections.Generic;
using GameDevTV.RTS.Player;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Approved by Brian Perry 2026-12-31 5:01 PM ET: every multi-hex building claims every hex under its true
    /// model footprint (bounds plus rotation). Claimed hexes count as occupied for placement, reserved sites,
    /// zoning, camp paths and cables. Starts with the Foundry; the true-scale QRF Station and Hydroponics follow.
    /// Claims are derived from the board (finished buildings and construction sites), so saves need no new data
    /// and old saves restore their claims on load. Single-hex buildings are unaffected.
    /// </summary>
    public sealed partial class MainGameColony
    {
        struct FootprintRect
        {
            public float MinX, MaxX, MinZ, MaxZ;
            public FootprintRect(float minX, float maxX, float minZ, float maxZ) { MinX = minX; MaxX = maxX; MinZ = minZ; MaxZ = maxZ; }
        }

        // Building-local X/Z bounds of the true-scale model at yaw 0 (metres), origin at the pad centre.
        // Foundry: hgw431_foundry FBX imported at scale 1, bounds min (-13.41, -8.60), max (7.38, 8.60).
        static readonly Dictionary<MainGameBuildingId, FootprintRect> MultiHexFootprints = new Dictionary<MainGameBuildingId, FootprintRect>
        {
            { MainGameBuildingId.Foundry, new FootprintRect(-13.41f, 7.38f, -8.60f, 8.60f) },
            // QRF Station: hgw427_qrf FBX imported at scale 1, bounds min (-13.925, -13.360), max (12.560, 13.398).
            { MainGameBuildingId.QrfStation, new FootprintRect(-13.925f, 12.560f, -13.360f, 13.398f) },
            // Hydroponics: hgw427_hydro FBX imported at scale 1, bounds min (-10.011, -7.640), max (10.016, 7.640).
            { MainGameBuildingId.Hydroponics, new FootprintRect(-10.011f, 10.016f, -7.640f, 7.640f) },
        };

        readonly Dictionary<int, int> footprintClaims = new Dictionary<int, int>(); // claimed tile -> owner tile
        readonly Dictionary<int, float> footprintOwnerYaw = new Dictionary<int, float>();
        int footprintClaimSignature = int.MinValue;
        bool footprintOverlapLogged;

        public const string FootprintBlockedReason = "Not enough clear ground for the building's full footprint here.";

        public static bool IsMultiHexBuilding(MainGameBuildingId id) => MultiHexFootprints.ContainsKey(id);

        /// <summary>Yaw (0/90/180/270) the building takes on this tile: its placed visual if present, else the pad facing.</summary>
        public float FootprintYawFor(int tile, MainGameBuildingId id)
        {
            if (footprintOwnerYaw.TryGetValue(tile, out float known)) return known;
            var ctrl = MainGameController.Instance;
            if (ctrl != null && ctrl.TryGetCell(tile, out var cell))
            {
                Vector3 w = ColonyTileGrid.CellToWorld(cell, 0f);
                return MainGameZonedPlacementPads.GetPadFacingYaw(w);
            }
            return 0f;
        }

        static float SnapYaw(float yaw) => Mathf.Repeat(Mathf.Round(yaw / 90f) * 90f, 360f);

        /// <summary>Tiles covered by the building's true footprint when its centre tile is <paramref name="tile"/>.</summary>
        public void GetFootprintTiles(int tile, MainGameBuildingId id, float yaw, List<int> result)
        {
            result.Clear();
            result.Add(tile);
            if (!MultiHexFootprints.TryGetValue(id, out var rect)) return;
            var ctrl = MainGameController.Instance;
            if (ctrl == null || !ctrl.TryGetCell(tile, out var centerCell)) return;
            Vector3 c = ColonyTileGrid.CellToWorld(centerCell, 0f);
            float rad = SnapYaw(yaw) * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
            // Unity yaw: x' = x cos + z sin, z' = -x sin + z cos.
            var corners = new Vector2[4];
            float[] lx = { rect.MinX, rect.MaxX, rect.MaxX, rect.MinX };
            float[] lz = { rect.MinZ, rect.MinZ, rect.MaxZ, rect.MaxZ };
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                float x = lx[i] * cos + lz[i] * sin;
                float z = -lx[i] * sin + lz[i] * cos;
                corners[i] = new Vector2(c.x + x, c.z + z);
                minX = Mathf.Min(minX, corners[i].x); maxX = Mathf.Max(maxX, corners[i].x);
                minZ = Mathf.Min(minZ, corners[i].y); maxZ = Mathf.Max(maxZ, corners[i].y);
            }
            Vector2 half = ColonyTileGrid.CellHalfExtents;
            // Register every cell the footprint can touch, so hexes not yet on the board are claimed too.
            if (ctrl != null)
            {
                float cs = ColonyTileGrid.ColumnSpacing;
                float rs = ColonyTileGrid.RowSpacing;
                int q0 = Mathf.FloorToInt((minX - half.x) / cs) - 1;
                int q1 = Mathf.CeilToInt((maxX + half.x) / cs) + 1;
                int r0 = Mathf.FloorToInt((minZ - half.y) / rs) - 1;
                int r1 = Mathf.CeilToInt((maxZ + half.y) / rs) + 1;
                for (int q = q0; q <= q1; q++)
                for (int rr = r0; rr <= r1; rr++)
                {
                    var probe = new Vector3(q * cs, 0f, rr * rs);
                    ctrl.TryGetTileIndex(probe, out _);
                }
            }
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                if (i == tile) continue;
                if (!ctrl.TryGetCell(i, out var cell)) continue;
                Vector3 p = ColonyTileGrid.CellToWorld(cell, 0f);
                if (p.x + half.x <= minX || p.x - half.x >= maxX || p.z + half.y <= minZ || p.z - half.y >= maxZ) continue;
                if (RectOverlapsOriented(new Vector2(p.x, p.z), half, corners))
                    result.Add(i);
            }
        }

        // Separating-axis test between an axis-aligned cell rectangle and a convex quad.
        static bool RectOverlapsOriented(Vector2 center, Vector2 half, Vector2[] quad)
        {
            const float eps = 0.02f; // touching edges do not count as overlap
            // Axis X
            float qMin = float.MaxValue, qMax = float.MinValue;
            foreach (var q in quad) { qMin = Mathf.Min(qMin, q.x); qMax = Mathf.Max(qMax, q.x); }
            if (qMax <= center.x - half.x + eps || qMin >= center.x + half.x - eps) return false;
            // Axis Z
            qMin = float.MaxValue; qMax = float.MinValue;
            foreach (var q in quad) { qMin = Mathf.Min(qMin, q.y); qMax = Mathf.Max(qMax, q.y); }
            if (qMax <= center.y - half.y + eps || qMin >= center.y + half.y - eps) return false;
            // Quad edge normals
            for (int e = 0; e < 4; e++)
            {
                Vector2 a = quad[e], b = quad[(e + 1) % 4];
                Vector2 n = new Vector2(-(b.y - a.y), b.x - a.x);
                if (n.sqrMagnitude < 1e-8f) continue;
                n.Normalize();
                qMin = float.MaxValue; qMax = float.MinValue;
                foreach (var q in quad) { float d = Vector2.Dot(q, n); qMin = Mathf.Min(qMin, d); qMax = Mathf.Max(qMax, d); }
                float rc = Vector2.Dot(center, n);
                float rr = half.x * Mathf.Abs(n.x) + half.y * Mathf.Abs(n.y);
                if (qMax <= rc - rr + eps || qMin >= rc + rr - eps) return false;
            }
            return true;
        }

        int ComputeFootprintSignature()
        {
            int sig = Board.Sites.Count * 7919 + Board.Tiles.Count;
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                var b = Board.Tiles[i].Building;
                if (b != MainGameBuildingId.None && b != MainGameBuildingId.PowerCable)
                    sig = unchecked(sig * 31 + i * 7 + (int)b);
            }
            foreach (var s in Board.Sites) sig = unchecked(sig * 37 + s.Tile * 11 + (int)s.Id);
            return sig;
        }

        void RefreshFootprintClaims()
        {
            int sig = ComputeFootprintSignature();
            if (sig == footprintClaimSignature) return;
            footprintClaimSignature = sig;
            footprintClaims.Clear();
            footprintOwnerYaw.Clear();
            var owners = new List<(int tile, MainGameBuildingId id)>();
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                var b = Board.Tiles[i].Building;
                if (IsMultiHexBuilding(b)) owners.Add((i, b));
            }
            foreach (var s in Board.Sites)
                if (IsMultiHexBuilding(s.Id) && !owners.Exists(o => o.tile == s.Tile)) owners.Add((s.Tile, s.Id));
            if (owners.Count == 0) return;
            ReadPlacedYaws(owners);
            var buf = new List<int>();
            foreach (var o in owners)
            {
                float yaw = footprintOwnerYaw.TryGetValue(o.tile, out float y) ? y : FootprintYawFor(o.tile, o.id);
                footprintOwnerYaw[o.tile] = yaw;
                GetFootprintTiles(o.tile, o.id, yaw, buf);
                foreach (int t in buf)
                    if (t != o.tile && !footprintClaims.ContainsKey(t)) footprintClaims[t] = o.tile;
            }
        }

        void ReadPlacedYaws(List<(int tile, MainGameBuildingId id)> owners)
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null) return;
            foreach (var bb in Units.BaseBuilding.ActiveBuildings)
            {
                if (bb == null || bb.ResolvedBuildingSO == null) continue;
                if (!MainGameCardMap.TryGetMainGameId(bb.ResolvedBuildingSO, out var bid) || !IsMultiHexBuilding(bid)) continue;
                Vector3 snapped = ColonyTileGrid.SnapToCellCenterXZ(bb.transform.position);
                int best = -1; float bestD = 2.5f * 2.5f;
                foreach (var o in owners)
                {
                    if (o.id != bid || !ctrl.TryGetCell(o.tile, out var cell)) continue;
                    Vector3 w = ColonyTileGrid.CellToWorld(cell, 0f);
                    float d = (new Vector2(w.x - snapped.x, w.z - snapped.z)).sqrMagnitude;
                    if (d < bestD) { bestD = d; best = o.tile; }
                }
                if (best >= 0) footprintOwnerYaw[best] = SnapYaw(bb.transform.eulerAngles.y);
            }
        }

        /// <summary>True when the tile lies under another multi-hex building's footprint.</summary>
        public bool IsFootprintClaimed(int tile)
        {
            RefreshFootprintClaims();
            return footprintClaims.ContainsKey(tile);
        }

        public bool IsFootprintClaimed(int tile, out int ownerTile)
        {
            RefreshFootprintClaims();
            return footprintClaims.TryGetValue(tile, out ownerTile);
        }

        public void InvalidateFootprintClaims() => footprintClaimSignature = int.MinValue;

        static readonly List<int> footprintScratch = new List<int>();

        /// <summary>Checks every hex under a multi-hex building's footprint. Returns a refusal reason or null.</summary>
        public string FootprintPlacementBlock(int tile, MainGameBuildingId id)
        {
            if (!IsMultiHexBuilding(id)) return null;
            RefreshFootprintClaims();
            float yaw = FootprintYawFor(tile, id);
            var tiles = new List<int>();
            GetFootprintTiles(tile, id, yaw, tiles);
            var ctrl = MainGameController.Instance;
            foreach (int t in tiles)
            {
                var cell = Board.At(t);
                if (t != tile && cell.Building != MainGameBuildingId.None && cell.Building != MainGameBuildingId.PowerCable)
                    return FootprintBlockedReason + " Another building stands under it.";
                if (t != tile && SiteOnTile(t))
                    return FootprintBlockedReason + " A construction site is under it.";
                if (footprintClaims.TryGetValue(t, out int owner) && owner != tile)
                    return FootprintBlockedReason + " Another building's footprint covers it.";
                if (t != tile && cell.Building == MainGameBuildingId.PowerCable)
                    return FootprintBlockedReason + " A power cable runs under it.";
                if (t != tile && IsCableRouteTile(t))
                    return FootprintBlockedReason + " A cable crew is laying a power line under it.";
                if (HullBlocked != null && HullBlocked(t))
                    return FootprintBlockedReason + " " + "The Starship Command Post is under it.";
                if (StarshipClearanceBlocked != null && StarshipClearanceBlocked(t))
                    return FootprintBlockedReason + " " + StarshipClearanceReason;
                if (StarshipBuildingClearanceBlocked != null && StarshipBuildingClearanceBlocked(t, id))
                    return FootprintBlockedReason + " " + StarshipClearanceReason;
                if (ctrl != null && ctrl.TryGetCell(t, out var c))
                {
                    Vector3 w = ColonyTileGrid.CellToWorld(c, 0f);
                    if (ctrl.IsTooCloseToStarship(w, false))
                        return FootprintBlockedReason + " " + StarshipClearanceReason;
                }
                if (t != tile && (cell.CampPath || cell.CampPathOrdered))
                    return FootprintBlockedReason + " A camp path runs under it.";
            }
            return null;
        }

        /// <summary>After loading a save: rebuild claims and log (never remove) any overlap already in the save.</summary>
        public void AuditFootprintClaimsAfterLoad()
        {
            InvalidateFootprintClaims();
            RefreshFootprintClaims();
            footprintOverlapLogged = false;
            var buf = new List<int>();
            var owners = new List<int>(footprintOwnerYaw.Keys);
            foreach (int o in owners)
            {
                var id = Board.At(o).Building;
                if (!IsMultiHexBuilding(id))
                {
                    foreach (var s in Board.Sites) if (s.Tile == o) { id = s.Id; break; }
                }
                if (!IsMultiHexBuilding(id)) continue;
                GetFootprintTiles(o, id, footprintOwnerYaw[o], buf);
                foreach (int t in buf)
                {
                    if (t == o) continue;
                    var b = Board.At(t).Building;
                    bool overlap = (b != MainGameBuildingId.None) || SiteOnTile(t) || (footprintClaims.TryGetValue(t, out int other) && other != o);
                    if (!overlap) continue;
                    footprintOverlapLogged = true;
                    Debug.LogWarning($"[Footprint] Loaded save: {id} on tile {o} overlaps tile {t} ({(b != MainGameBuildingId.None ? b.ToString() : SiteOnTile(t) ? "construction site" : "another footprint")}). Left as is.");
                }
            }
            if (owners.Count > 0 && !footprintOverlapLogged)
                Debug.Log($"[Footprint] Loaded save: {owners.Count} multi-hex building(s), claims restored, no overlaps.");
        }
    }
}
