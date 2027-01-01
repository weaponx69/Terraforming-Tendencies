using System;
using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    public enum PlacementZone
    {
        None = 0,
        LivingCivic = 1,
        PowerWind = 2,
        ReactorSafety = 3,
        IndustryTerraforming = 4,
        ResourceDeposit = 5
    }

    public readonly struct ZonedPad
    {
        public readonly Vector2Int Cell;
        public readonly int TileIndex;
        public readonly Vector3 WorldPos;
        public readonly PlacementZone Zone;
        public readonly float FacingYaw;

        public ZonedPad(Vector2Int cell, int tileIndex, Vector3 worldPos, PlacementZone zone, float facingYaw)
        {
            Cell = cell;
            TileIndex = tileIndex;
            WorldPos = worldPos;
            Zone = zone;
            FacingYaw = facingYaw;
        }
    }

    /// <summary>
    /// Frostpunk 2-style predetermined zoned placement pads around each colony's Command Post.
    /// Playing a building card lights up only the valid unoccupied predetermined pads for that card's zone,
    /// with generous 2-cell (7.5 m x 8.66 m) spacing so buildings, wind rotors, and burial mounds never clip,
    /// and reactors stay in a dedicated safety quadrant clear of Living Quarters and the Starship.
    /// </summary>
    public static class MainGameZonedPlacementPads
    {
        const int PowerDistrictStart = 4;
        public const float PadSnapRadius = 3.25f;
        public const float PadHoldRadius = 4.35f;
        const int MaxVisiblePads = 14;
        const int MaxRingExtent = 34;
        const float PadLift = 0.36f;
        const float BorderWidth = 0.16f;
        const float BracketLength = 0.85f;
        const float BracketWidth = 0.22f;

        static readonly List<ZonedPad> cachedPads = new();
        static readonly List<ZonedPad> fallbackPads = new();
        static readonly HashSet<Vector2Int> seenCells = new();
        static readonly HashSet<Vector2Int> occupiedCells = new();

        sealed class PadVisualSlot
        {
            public GameObject Root;
            public LineRenderer Border;
            public LineRenderer Fill;
            public LineRenderer CrossH;
            public LineRenderer CrossV;
            public LineRenderer GuideRing;   // HGW-388 v2: expanding gold pulse ring on the recommended pad
        }

        static GameObject overlayGo;
        static Material lineMat;
        static readonly List<PadVisualSlot> visualPool = new();

        static int lastCacheFrame = -1;
        static int lastOccupiedSig = -1;
        static BuildingSO lastCacheBuilding;
        static MainGameColony lastCacheColony;

        public static void InvalidateCache() => lastCacheFrame = -1;

        public static bool IsOverlayVisible => overlayGo != null && overlayGo.activeSelf;

        public static PlacementZone GetZone(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Habitat => PlacementZone.LivingCivic,
            MainGameBuildingId.Greenhouse => PlacementZone.LivingCivic,
            MainGameBuildingId.Commons => PlacementZone.LivingCivic,
            MainGameBuildingId.ScienceLab => PlacementZone.LivingCivic,
            MainGameBuildingId.WasteRecycler => PlacementZone.LivingCivic,
            MainGameBuildingId.OutdoorFarm => PlacementZone.LivingCivic,
            MainGameBuildingId.Hydroponics => PlacementZone.LivingCivic,
            MainGameBuildingId.QrfStation => PlacementZone.LivingCivic,
            MainGameBuildingId.Foundry => PlacementZone.IndustryTerraforming,

            MainGameBuildingId.Solar => PlacementZone.PowerWind,
            MainGameBuildingId.WindTurbine => PlacementZone.PowerWind,

            MainGameBuildingId.Kilopower => PlacementZone.ReactorSafety,
            MainGameBuildingId.SmallReactor => PlacementZone.ReactorSafety,
            MainGameBuildingId.ColonyReactor => PlacementZone.ReactorSafety,

            MainGameBuildingId.Oxygen => PlacementZone.IndustryTerraforming,
            MainGameBuildingId.RegolithProcessor => PlacementZone.IndustryTerraforming,
            MainGameBuildingId.Co2Collector => PlacementZone.IndustryTerraforming,
            MainGameBuildingId.SabatierPlant => PlacementZone.IndustryTerraforming,
            MainGameBuildingId.GhgFactory => PlacementZone.IndustryTerraforming,
            MainGameBuildingId.ModerateHeater => PlacementZone.IndustryTerraforming,
            MainGameBuildingId.WaterPump => PlacementZone.IndustryTerraforming,

            MainGameBuildingId.Aquifer => PlacementZone.ResourceDeposit,
            _ => PlacementZone.None
        };

        public static bool IsZonedCard(BuildingSO building, out PlacementZone zone, out MainGameBuildingId id)
        {
            zone = PlacementZone.None;
            id = MainGameBuildingId.None;
            if (building == null) return false;

            if (BuildingSiteRegistry.IsCommandPostBuilding(building))
                return false;

            if (BuildingSiteRegistry.IsMineBuilding(building))
            {
                zone = PlacementZone.ResourceDeposit;
                return true;
            }

            if (MainGameCardMap.TryGetMainGameId(building, out id))
            {
                if (id == MainGameBuildingId.PowerCable || id == MainGameBuildingId.CommandPost)
                    return false;
                zone = GetZone(id);
                return zone != PlacementZone.None;
            }

            return false;
        }

        public static string ZoneDisplayName(PlacementZone zone) => zone switch
        {
            PlacementZone.LivingCivic => "Living & Civic",
            PlacementZone.PowerWind => "Power & Wind",
            PlacementZone.ReactorSafety => "Reactor Safety Zone",
            PlacementZone.IndustryTerraforming => "Industry & Terraforming",
            PlacementZone.ResourceDeposit => "Resource Deposit",
            _ => "Colony"
        };

        public static Color ZoneColor(PlacementZone zone) => zone switch
        {
            PlacementZone.LivingCivic => new Color(0.22f, 0.92f, 0.68f, 1f),
            PlacementZone.PowerWind => new Color(1.00f, 0.78f, 0.22f, 1f),
            PlacementZone.ReactorSafety => new Color(1.00f, 0.36f, 0.18f, 1f),
            PlacementZone.IndustryTerraforming => new Color(0.32f, 0.72f, 1.00f, 1f),
            PlacementZone.ResourceDeposit => new Color(0.18f, 0.94f, 1.00f, 1f),
            _ => new Color(0.75f, 0.92f, 1f, 1f)
        };

        static int FloorHalf(int q) => (q - (q & 1)) / 2;

        static Vector2Int FromAligned(int col, int alignedRow) =>
            new Vector2Int(col, alignedRow - FloorHalf(col));

        static int FindHomeTileIndex(MainGameColony colony)
        {
            if (colony?.Board?.Tiles == null) return -1;
            for (int i = 0; i < colony.Board.Tiles.Count; i++)
                if (colony.Board.Tiles[i].Building == MainGameBuildingId.CommandPost)
                    return i;
            return colony.Board.Tiles.Count > 0 ? 0 : -1;
        }

        static bool TryGetHomeCell(MainGameController ctrl, MainGameColony colony, out Vector2Int homeCell, out int homeTile)
        {
            homeTile = FindHomeTileIndex(colony);
            homeCell = default;
            if (ctrl == null || homeTile < 0) return false;
            return ctrl.TryGetCell(homeTile, out homeCell);
        }

        static float ComputeFacingYaw(Vector2Int cell, Vector2Int homeCell)
        {
            Vector3 padW = ColonyTileGrid.CellToWorld(cell, 0f);
            Vector3 homeW = ColonyTileGrid.CellToWorld(homeCell, 0f);
            Vector3 toHome = homeW - padW;
            if (toHome.sqrMagnitude < 0.01f) return 0f;
            float angle = Mathf.Atan2(toHome.x, toHome.z) * Mathf.Rad2Deg;
            float snapped = Mathf.Round(angle / 90f) * 90f;
            return Mathf.Repeat(snapped, 360f);
        }

        /// <summary>Facing yaw (90-deg snapped toward the Command Post) for a world position in MainGame.</summary>
        public static float GetPadFacingYaw(Vector3 worldPos)
        {
            var ctrl = MainGameController.Instance;
            var colony = ctrl?.Colony;
            if (ctrl == null || colony == null) return 0f;
            if (!TryGetHomeCell(ctrl, colony, out Vector2Int homeCell, out _)) return 0f;
            Vector2Int cell = ColonyTileGrid.WorldToCell(worldPos);
            return ComputeFacingYaw(cell, homeCell);
        }

        static void CollectOccupiedCells(MainGameController ctrl, MainGameColony colony)
        {
            occupiedCells.Clear();
            if (ctrl == null || colony?.Board == null) return;
            for (int i = 0; i < colony.Board.Tiles.Count; i++)
            {
                var t = colony.Board.Tiles[i];
                if (t.Building == MainGameBuildingId.None || t.Building == MainGameBuildingId.PowerCable)
                    continue;
                if (ctrl.TryGetCell(i, out Vector2Int c))
                    occupiedCells.Add(c);
            }
            for (int i = 0; i < colony.Board.Sites.Count; i++)
            {
                var s = colony.Board.Sites[i];
                if (s.Id == MainGameBuildingId.PowerCable) continue;
                if (ctrl.TryGetCell(s.Tile, out Vector2Int c))
                    occupiedCells.Add(c);
            }
            // Approved 2026-12-31 5:01 PM ET: hexes under a multi-hex building's true footprint count as occupied.
            for (int i = 0; i < colony.Board.Tiles.Count; i++)
            {
                if (colony.IsFootprintClaimed(i) && ctrl.TryGetCell(i, out Vector2Int c))
                    occupiedCells.Add(c);
            }
        }

        static bool HasSiteOnTile(MainGameColony colony, int tileIndex)
        {
            if (colony?.Board?.Sites == null) return false;
            for (int i = 0; i < colony.Board.Sites.Count; i++)
                if (colony.Board.Sites[i].Tile == tileIndex)
                    return true;
            return false;
        }

        static bool HasAdjacentBuilding(Vector2Int cell)
        {
            foreach (var occ in occupiedCells)
            {
                int d = ColonyTileGrid.HexDistance(cell, occ);
                if (d <= 1) return true;
            }
            return false;
        }

        /// <summary>
        /// Returns the valid, unoccupied predetermined zoned pads for the given building card.
        /// Cached per frame for zero-GC Hover/UI queries.
        /// </summary>
        static int ComputeOccupiedSignature(MainGameColony colony)
        {
            if (colony?.Board == null) return 0;
            int sig = colony.Board.Sites.Count * 997;
            for (int i = 0; i < colony.Board.Tiles.Count; i++)
                if (colony.Board.Tiles[i].Building != MainGameBuildingId.None)
                    sig = sig * 31 + i + (int)colony.Board.Tiles[i].Building;
            return sig;
        }

        public static IReadOnlyList<ZonedPad> GetValidPads(BuildingSO building)
        {
            var ctrl = MainGameController.Instance;
            var colony = ctrl?.Colony;
            if (ctrl == null || colony == null || building == null)
            {
                cachedPads.Clear();
                return cachedPads;
            }

            int occSig = ComputeOccupiedSignature(colony);
            if (Time.frameCount == lastCacheFrame
                && occSig == lastOccupiedSig
                && lastCacheBuilding == building
                && lastCacheColony == colony)
                return cachedPads;

            lastCacheFrame = Time.frameCount;
            lastOccupiedSig = occSig;
            lastCacheBuilding = building;
            lastCacheColony = colony;
            cachedPads.Clear();
            fallbackPads.Clear();
            seenCells.Clear();

            if (!IsZonedCard(building, out PlacementZone zone, out MainGameBuildingId id))
                return cachedPads;

            if (!TryGetHomeCell(ctrl, colony, out Vector2Int homeCell, out int homeTile))
                return cachedPads;

            CollectOccupiedCells(ctrl, colony);

            if (zone == PlacementZone.ResourceDeposit)
                CollectDepositPads(ctrl, colony, building, id, homeCell);
            else
                CollectQuadrantPads(ctrl, colony, id, zone, homeCell, homeTile);

            bool wind = id == MainGameBuildingId.WindTurbine || WindTurbineMeshBuilder.IsWindBuilding(building);
            cachedPads.RemoveAll(p => ctrl.IsTooCloseToStarship(ColonyTileGrid.CellToWorld(p.Cell, 0f), wind)
                || ctrl.IsTooCloseToStarship(p.WorldPos, wind)
                || OverlapsFoundationDressing(p.WorldPos)
                || OverlapsFoundationDressing(ColonyTileGrid.CellToWorld(p.Cell, 0f)));
            return cachedPads;
        }

        static void CollectDepositPads(
            MainGameController ctrl,
            MainGameColony colony,
            BuildingSO building,
            MainGameBuildingId id,
            Vector2Int homeCell)
        {
            if (BuildingSiteRegistry.IsMineBuilding(building))
            {
                var supplies = UnityEngine.Object.FindObjectsByType<GatherableSupply>(
                    FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                foreach (var gs in supplies)
                {
                    if (gs == null || gs.Amount <= 0) continue;
                    Vector3 pos = gs.transform.position;
                    if (!DiscoverySystem.IsOnDiscoveredMineDeposit(building, pos)) continue;
                    Vector2Int cell = ColonyTileGrid.WorldToCell(pos);
                    if (!seenCells.Add(cell)) continue;
                    if (!ctrl.TryGetTileIndex(pos, out int tileIndex)) continue;
                    if (colony.IsUnsurveyedPadOrDeposit(tileIndex)) continue;
                    if (colony.Board.At(tileIndex).Building != MainGameBuildingId.None || HasSiteOnTile(colony, tileIndex))
                        continue;
                    Vector3 padWorld = ColonyTileGrid.CellToWorldOnHighestGround(cell);
                    cachedPads.Add(new ZonedPad(cell, tileIndex, padWorld, PlacementZone.ResourceDeposit,
                        ComputeFacingYaw(cell, homeCell)));
                }
                SortPadsByDistance(cachedPads, homeCell);
                if (cachedPads.Count > MaxVisiblePads)
                    cachedPads.RemoveRange(MaxVisiblePads, cachedPads.Count - MaxVisiblePads);
                return;
            }

            if (id == MainGameBuildingId.Aquifer)
            {
                int secondIce = colony.MainGameStep >= 4 ? colony.SecondIceTargetTile() : -1;
                Vector2Int anchorCell = homeCell;
                if (secondIce >= 0 && ctrl.TryGetCell(secondIce, out Vector2Int iceCell))
                    anchorCell = iceCell;

                for (int i = 0; i < colony.Board.Tiles.Count; i++)
                {
                    var t = colony.Board.At(i);
                    if (t.Building != MainGameBuildingId.None) continue;
                    if (t.Feature == MainGameFeature.Ice || t.Feature == MainGameFeature.Glacier) continue;
                    if (!colony.CanPlaceAquiferPad(i)) continue;
                    if (!colony.Preview(i, MainGameBuildingId.Aquifer, out _)) continue;
                    if (!ctrl.TryGetCell(i, out Vector2Int cell)) continue;
                    if (!seenCells.Add(cell)) continue;

                    Vector3 padWorld = ColonyTileGrid.CellToWorldOnHighestGround(cell);
                    bool nearNew = secondIce >= 0 && colony.ReachesNewIce(i);
                    var pad = new ZonedPad(cell, i, padWorld, PlacementZone.ResourceDeposit,
                        ComputeFacingYaw(cell, homeCell));
                    if (nearNew || secondIce < 0)
                        cachedPads.Add(pad);
                    else
                        fallbackPads.Add(pad);
                }

                if (cachedPads.Count == 0 && fallbackPads.Count > 0)
                    cachedPads.AddRange(fallbackPads);

                SortPadsByDistance(cachedPads, anchorCell);
                if (cachedPads.Count > MaxVisiblePads)
                    cachedPads.RemoveRange(MaxVisiblePads, cachedPads.Count - MaxVisiblePads);
            }
        }

        static void CollectQuadrantPads(
            MainGameController ctrl,
            MainGameColony colony,
            MainGameBuildingId id,
            PlacementZone zone,
            Vector2Int homeCell,
            int homeTile)
        {
            int c0 = homeCell.x;
            int r0 = ColonyTileGrid.AlignedRow(homeCell);

            // Determine quadrant signs & minimum ring offset.
            int signC, signR, minC, minR;
            switch (zone)
            {
                case PlacementZone.LivingCivic:
                    signC = -1; signR = +1; minC = 2; minR = 2;
                    break;
                case PlacementZone.PowerWind:
                    // Brian t2068u: dedicated Power & Wind district, farther out from the Starship.
                    signC = +1; signR = +1; minC = PowerDistrictStart; minR = PowerDistrictStart;
                    break;
                case PlacementZone.IndustryTerraforming:
                    signC = -1; signR = -1; minC = 2; minR = 2;
                    break;
                case PlacementZone.ReactorSafety:
                    signC = +1; signR = -1;
                    // Brian 2026-12-28: every reactor pad must sit strictly outside BOTH the red exclusion halo
                    // and the yellow caution halo of the Starship and of Living & Civic pads. Start past the
                    // yellow caution radius (Kilopower 6, Small Reactor 8, Colony Reactor 10).
                    int cautionStart = MainGameColony.ReactorCautionTiles(id);
                    if ((cautionStart & 1) != 0) cautionStart++;
                    minC = Math.Max(6, cautionStart);
                    minR = minC;
                    break;
                default:
                    return;
            }

            // Expand ring-by-ring with 2-cell (7.5 m x 8.66 m) stride until we have MaxVisiblePads clean pads.
            for (int ring = 0; ring <= MaxRingExtent && cachedPads.Count < MaxVisiblePads; ring += 2)
            {
                for (int ac = minC; ac <= minC + ring; ac += 2)
                {
                    int ar = minR + ring - (ac - minC);
                    if (ar < minR) continue;
                    TryAddCandidatePad(ctrl, colony, id, zone, homeCell, homeTile,
                        c0 + signC * ac, r0 + signR * ar);
                }
            }

            // HGW-423: if the Living & Civic primary quadrant is crowded or blocked by reactor rings, search adjacent clear quadrants.
            if (zone == PlacementZone.LivingCivic && cachedPads.Count == 0 && fallbackPads.Count == 0)
            {
                (int sc, int sr)[] extraQuads = { (-1, -1), (+1, +1), (+1, -1) };
                foreach (var (sc, sr) in extraQuads)
                {
                    for (int ring = 0; ring <= MaxRingExtent && cachedPads.Count < MaxVisiblePads; ring += 2)
                        for (int ac = 2; ac <= 2 + ring; ac += 2)
                        {
                            int ar = 2 + ring - (ac - 2);
                            if (ar < 2) continue;
                            TryAddCandidatePad(ctrl, colony, id, zone, homeCell, homeTile, c0 + sc * ac, r0 + sr * ar);
                        }
                    if (cachedPads.Count > 0) break;
                }
            }

            // If primary clean pads are fewer than needed (e.g. legacy crowded save or small terrain), add fallbacks.
            if (cachedPads.Count < MaxVisiblePads && fallbackPads.Count > 0)
            {
                SortPadsByDistance(fallbackPads, homeCell);
                int need = MaxVisiblePads - cachedPads.Count;
                for (int i = 0; i < fallbackPads.Count && i < need; i++)
                    cachedPads.Add(fallbackPads[i]);
            }

            SortPadsByDistance(cachedPads, homeCell);
            if (cachedPads.Count > MaxVisiblePads)
                cachedPads.RemoveRange(MaxVisiblePads, cachedPads.Count - MaxVisiblePads);
        }

        static void TryAddCandidatePad(
            MainGameController ctrl,
            MainGameColony colony,
            MainGameBuildingId id,
            PlacementZone zone,
            Vector2Int homeCell,
            int homeTile,
            int col,
            int alignedRow)
        {
            Vector2Int cell = FromAligned(col, alignedRow);
            if (!seenCells.Add(cell)) return;

            Vector3 world = ColonyTileGrid.CellToWorldOnHighestGround(cell);
            if (!ctrl.TryGetTileIndex(world, out int tileIndex)) return;
            if (ctrl.IsTooCloseToStarship(ColonyTileGrid.CellToWorld(cell, 0f), id == MainGameBuildingId.WindTurbine)) return;
            if (zone == PlacementZone.PowerWind
                && ctrl.IsTooCloseToStarshipForPowerDistrict(ColonyTileGrid.CellToWorld(cell, 0f))) return;

            var tile = colony.Board.At(tileIndex);
            if (tile.Feature == MainGameFeature.Ice || tile.Feature == MainGameFeature.Glacier)
                return;

            if (!colony.Preview(tileIndex, id, out _))
                return;

            // Brian 2026-12-28: never light a reactor pad inside the red or yellow halo of the Starship,
            // any resident building, or any predetermined Living & Civic pad. Never light a Living & Civic
            // pad inside an already-placed reactor's red or yellow halo. These are hard rejects, not fallbacks.
            if (zone == PlacementZone.ReactorSafety
                && !ReactorPadClearOfResidentHalos(ctrl, colony, id, cell, homeCell, homeTile))
                return;
            if (zone == PlacementZone.LivingCivic
                && !LivingPadClearOfExistingReactorHalos(ctrl, colony, cell))
                return;

            var pad = new ZonedPad(cell, tileIndex, world, zone, ComputeFacingYaw(cell, homeCell));
            if (HasAdjacentBuilding(cell))
                fallbackPads.Add(pad);
            else
                cachedPads.Add(pad);
        }

        static bool IsResidentBuilding(MainGameBuildingId id) =>
            id == MainGameBuildingId.CommandPost || GetZone(id) == PlacementZone.LivingCivic;

        /// <summary>Yellow caution halo covers every cell whose hex distance is &lt;= the caution radius.</summary>
        static bool InsideHalo(Vector2Int a, Vector2Int b, int cautionTiles) =>
            ColonyTileGrid.HexDistance(a, b) <= cautionTiles;

        static bool ReactorPadClearOfResidentHalos(
            MainGameController ctrl,
            MainGameColony colony,
            MainGameBuildingId reactorId,
            Vector2Int cell,
            Vector2Int homeCell,
            int homeTile)
        {
            int caution = MainGameColony.ReactorCautionTiles(reactorId);
            if (InsideHalo(cell, homeCell, caution))
                return false;
            if (homeTile >= 0 && ctrl.TryGetCell(homeTile, out Vector2Int homeRegistered)
                && InsideHalo(cell, homeRegistered, caution))
                return false;

            for (int i = 0; i < colony.Board.Tiles.Count; i++)
            {
                if (!IsResidentBuilding(colony.Board.Tiles[i].Building)) continue;
                if (!ctrl.TryGetCell(i, out Vector2Int resident)) continue;
                if (InsideHalo(cell, resident, caution)) return false;
            }
            for (int i = 0; i < colony.Board.Sites.Count; i++)
            {
                var s = colony.Board.Sites[i];
                if (!IsResidentBuilding(s.Id)) continue;
                if (!ctrl.TryGetCell(s.Tile, out Vector2Int resident)) continue;
                if (InsideHalo(cell, resident, caution)) return false;
            }

            int c0 = homeCell.x;
            int r0 = ColonyTileGrid.AlignedRow(homeCell);
            for (int ring = 0; ring <= MaxRingExtent; ring += 2)
            {
                for (int ac = 2; ac <= 2 + ring; ac += 2)
                {
                    int ar = 2 + ring - (ac - 2);
                    if (ar < 2) continue;
                    Vector2Int living = FromAligned(c0 - ac, r0 + ar);
                    if (InsideHalo(cell, living, caution)) return false;
                }
            }
            return true;
        }

        static bool LivingPadClearOfExistingReactorHalos(
            MainGameController ctrl,
            MainGameColony colony,
            Vector2Int cell)
        {
            for (int i = 0; i < colony.Board.Tiles.Count; i++)
            {
                var b = colony.Board.Tiles[i].Building;
                if (!MainGameColony.IsReactor(b)) continue;
                if (!ctrl.TryGetCell(i, out Vector2Int reactor)) continue;
                if (InsideHalo(cell, reactor, MainGameColony.ReactorCautionTiles(b))) return false;
            }
            for (int i = 0; i < colony.Board.Sites.Count; i++)
            {
                var s = colony.Board.Sites[i];
                if (!MainGameColony.IsReactor(s.Id)) continue;
                if (!ctrl.TryGetCell(s.Tile, out Vector2Int reactor)) continue;
                if (InsideHalo(cell, reactor, MainGameColony.ReactorCautionTiles(s.Id))) return false;
            }
            return true;
        }

        static void SortPadsByDistance(List<ZonedPad> list, Vector2Int anchor)
        {
            list.Sort((a, b) =>
            {
                int da = ColonyTileGrid.HexDistance(a.Cell, anchor);
                int db = ColonyTileGrid.HexDistance(b.Cell, anchor);
                int c = da.CompareTo(db);
                if (c != 0) return c;
                c = a.Cell.x.CompareTo(b.Cell.x);
                return c != 0 ? c : a.Cell.y.CompareTo(b.Cell.y);
            });
        }

        /// <summary>
        /// Snap cursor world point to the nearest valid predetermined zoned pad within catch radius
        /// (with hysteresis when already hovering a valid pad).
        /// </summary>
        public static bool TryFindHoveredPad(
            BuildingSO building,
            Vector3 cursorWorld,
            Vector2Int? previousStickyCell,
            out ZonedPad hoveredPad)
        {
            hoveredPad = default;
            var pads = GetValidPads(building);
            if (pads.Count == 0) return false;

            float holdSq = PadHoldRadius * PadHoldRadius;
            float snapSq = PadSnapRadius * PadSnapRadius;

            // Hysteresis: stay locked on the previous pad until the pointer clearly leaves the wider ring.
            if (previousStickyCell.HasValue)
            {
                for (int i = 0; i < pads.Count; i++)
                {
                    if (pads[i].Cell != previousStickyCell.Value) continue;
                    if (ColonyTileGrid.HorizontalDistSq(cursorWorld, pads[i].WorldPos) <= holdSq)
                    {
                        hoveredPad = pads[i];
                        return true;
                    }
                    break;
                }
            }

            float bestSq = snapSq;
            int bestIdx = -1;
            for (int i = 0; i < pads.Count; i++)
            {
                float dSq = ColonyTileGrid.HorizontalDistSq(cursorWorld, pads[i].WorldPos);
                if (dSq < bestSq)
                {
                    bestSq = dSq;
                    bestIdx = i;
                }
            }

            if (bestIdx >= 0)
            {
                hoveredPad = pads[bestIdx];
                return true;
            }
            return false;
        }

        /// <summary>Pick the best (nearest clean) predetermined zoned pad for camera focus, guides, or bots.</summary>
        public static bool TryGetBestPad(BuildingSO building, out ZonedPad pad)
        {
            pad = default;
            var pads = GetValidPads(building);
            if (pads.Count == 0) return false;
            pad = pads[0];
            return true;
        }

        // ── FP2-style crisp glowing / pulsing pad visual renderer ─────────────────────────────────────────────

        public static void Tick()
        {
            if (!MainGameController.IsActive
                || !PlayerInput.PlacementGhostActive
                || !PlayerInput.TryGetActivePlacementCard(out BuildingSO building)
                || !IsZonedCard(building, out PlacementZone zone, out _))
            {
                Hide();
                return;
            }

            var pads = GetValidPads(building);
            if (pads.Count == 0)
            {
                Hide();
                return;
            }

            EnsureOverlay();
            if (!overlayGo.activeSelf) overlayGo.SetActive(true);

            bool hasHover = PlayerInput.TryGetHoveredZonedPad(out Vector2Int hoveredCell);
            RebuildOverlayMesh(pads, zone, hasHover, hoveredCell);
        }

        /// <summary>HGW-388 v2 guide: pulse the recommended (best) lit pad with an expanding gold ring while a guided card is armed.</summary>
        public static bool GuidePulseRecommended;

        /// <summary>HGW-388 v2 guide: world centre of the recommended lit pad for the armed zoned card.</summary>
        public static bool TryGetRecommendedPadWorld(out Vector3 world)
        {
            world = default;
            if (!IsOverlayVisible) return false;
            if (!PlayerInput.TryGetActivePlacementCard(out BuildingSO building)) return false;
            if (!TryGetBestPad(building, out ZonedPad pad)) return false;
            world = pad.WorldPos;
            world.y = ColonyTileGrid.SampleGroundY(world) + PadLift;
            return true;
        }

        public static void Hide()
        {
            if (overlayGo != null && overlayGo.activeSelf)
                overlayGo.SetActive(false);
        }

        static void EnsureOverlay()
        {
            if (overlayGo != null) return;
            // Scene reload (save load) destroys the old overlay and its pad outlines; drop the stale pool.
            visualPool.Clear();
            overlayGo = new GameObject("Zoned Placement Pads Overlay");
            var shader = Shader.Find("Sprites/Default") ?? Shader.Find("HDRP/Unlit");
            lineMat = new Material(shader) { name = "ZonedPadLineMat" };
        }

        static LineRenderer MakeLine(Transform parent, string name, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = lineMat;
            lr.useWorldSpace = true;
            lr.loop = loop;
            lr.alignment = LineAlignment.TransformZ;
            lr.numCornerVertices = 2;
            lr.numCapVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            lr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            return lr;
        }

        static PadVisualSlot GetSlot(int index)
        {
            while (visualPool.Count <= index)
            {
                var root = new GameObject($"ZonedPad_{visualPool.Count}");
                root.transform.SetParent(overlayGo.transform, false);
                var slot = new PadVisualSlot
                {
                    Root = root,
                    Fill = MakeLine(root.transform, "Fill", loop: false),
                    Border = MakeLine(root.transform, "Border", loop: true),
                    CrossH = MakeLine(root.transform, "CrossH", loop: false),
                    CrossV = MakeLine(root.transform, "CrossV", loop: false)
                };
                slot.Fill.numCapVertices = 0;
                slot.GuideRing = MakeLine(root.transform, "GuideRing", loop: true);
                visualPool.Add(slot);
            }
            return visualPool[index];
        }

        static void RebuildOverlayMesh(
            IReadOnlyList<ZonedPad> pads,
            PlacementZone zone,
            bool hasHover,
            Vector2Int hoveredCell)
        {
            Color baseCol = ZoneColor(zone);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.4f);
            Vector2 half = ColonyTileGrid.CellHalfExtents * 0.88f;

            int recommended = -1;
            if (GuidePulseRecommended && pads.Count > 0
                && PlayerInput.TryGetActivePlacementCard(out BuildingSO armedBuilding)
                && TryGetBestPad(armedBuilding, out ZonedPad bestPad))
            {
                for (int k = 0; k < pads.Count; k++)
                    if (pads[k].Cell == bestPad.Cell) { recommended = k; break; }
            }

            for (int i = 0; i < pads.Count; i++)
            {
                var pad = pads[i];
                var slot = GetSlot(i);
                if (!slot.Root.activeSelf) slot.Root.SetActive(true);

                bool hovered = hasHover && pad.Cell == hoveredCell;
                Vector3 c = ColonyTileGrid.CellToWorld(pad.Cell, 0f);
                float lift = hovered ? PadLift + 0.08f : PadLift;

                float y00 = ColonyTileGrid.SampleGroundY(new Vector3(c.x - half.x, 0f, c.z - half.y)) + lift;
                float y10 = ColonyTileGrid.SampleGroundY(new Vector3(c.x + half.x, 0f, c.z - half.y)) + lift;
                float y11 = ColonyTileGrid.SampleGroundY(new Vector3(c.x + half.x, 0f, c.z + half.y)) + lift;
                float y01 = ColonyTileGrid.SampleGroundY(new Vector3(c.x - half.x, 0f, c.z + half.y)) + lift;
                float yc = ColonyTileGrid.SampleGroundY(c) + lift + 0.02f;

                // Translucent glowing pad interior fill (wide flat ribbon across the pad).
                Color fillCol = hovered ? Color.Lerp(baseCol, Color.white, 0.35f) : baseCol;
                fillCol.a = hovered ? (0.42f + 0.10f * pulse) : (0.20f + 0.10f * pulse);
                slot.Fill.startColor = fillCol;
                slot.Fill.endColor = fillCol;
                slot.Fill.startWidth = half.y * 1.92f;
                slot.Fill.endWidth = half.y * 1.92f;
                slot.Fill.positionCount = 2;
                slot.Fill.SetPosition(0, new Vector3(c.x - half.x, yc - 0.02f, c.z));
                slot.Fill.SetPosition(1, new Vector3(c.x + half.x, yc - 0.02f, c.z));

                // Crisp bright outer border frame.
                Color edgeCol = hovered
                    ? Color.Lerp(baseCol, Color.white, 0.55f)
                    : Color.Lerp(baseCol, Color.white, 0.20f + 0.12f * pulse);
                edgeCol.a = hovered ? 1.0f : (0.85f + 0.15f * pulse);
                float bw = hovered ? 0.26f : 0.17f;
                slot.Border.startColor = edgeCol;
                slot.Border.endColor = edgeCol;
                slot.Border.startWidth = bw;
                slot.Border.endWidth = bw;
                slot.Border.positionCount = 4;
                slot.Border.SetPosition(0, new Vector3(c.x - half.x, y00 + 0.02f, c.z - half.y));
                slot.Border.SetPosition(1, new Vector3(c.x + half.x, y10 + 0.02f, c.z - half.y));
                slot.Border.SetPosition(2, new Vector3(c.x + half.x, y11 + 0.02f, c.z + half.y));
                slot.Border.SetPosition(3, new Vector3(c.x - half.x, y01 + 0.02f, c.z + half.y));

                // Center target reticle cross (+).
                float r = hovered ? 0.85f : 0.48f;
                float cw = hovered ? 0.16f : 0.10f;
                Color crossCol = hovered ? new Color(1f, 0.98f, 0.82f, 1f) : edgeCol;
                slot.CrossH.startColor = crossCol;
                slot.CrossH.endColor = crossCol;
                slot.CrossH.startWidth = cw;
                slot.CrossH.endWidth = cw;
                slot.CrossH.positionCount = 2;
                slot.CrossH.SetPosition(0, new Vector3(c.x - r, yc + 0.03f, c.z));
                slot.CrossH.SetPosition(1, new Vector3(c.x + r, yc + 0.03f, c.z));

                slot.CrossV.startColor = crossCol;
                slot.CrossV.endColor = crossCol;
                slot.CrossV.startWidth = cw;
                slot.CrossV.endWidth = cw;
                slot.CrossV.positionCount = 2;
                slot.CrossV.SetPosition(0, new Vector3(c.x, yc + 0.03f, c.z - r));
                slot.CrossV.SetPosition(1, new Vector3(c.x, yc + 0.03f, c.z + r));

                // HGW-388 v2: unmistakable rhythmic gold pulse ring expanding out of the recommended pad.
                if (slot.GuideRing != null)
                {
                    bool rec = i == recommended;
                    if (slot.GuideRing.gameObject.activeSelf != rec) slot.GuideRing.gameObject.SetActive(rec);
                    if (rec)
                    {
                        float beat = Mathf.Repeat(Time.unscaledTime * 1.1f, 1f);
                        float grow = 1f + 0.55f * beat;
                        Color ring = new Color(1f, 0.80f, 0.20f, 0.95f * (1f - beat));
                        slot.GuideRing.startColor = ring;
                        slot.GuideRing.endColor = ring;
                        slot.GuideRing.startWidth = 0.30f * (1f - 0.5f * beat) + 0.08f;
                        slot.GuideRing.endWidth = slot.GuideRing.startWidth;
                        Vector2 rh = half * grow + new Vector2(0.25f, 0.25f);
                        float ry = yc + 0.05f;
                        slot.GuideRing.positionCount = 4;
                        slot.GuideRing.SetPosition(0, new Vector3(c.x - rh.x, ry, c.z - rh.y));
                        slot.GuideRing.SetPosition(1, new Vector3(c.x + rh.x, ry, c.z - rh.y));
                        slot.GuideRing.SetPosition(2, new Vector3(c.x + rh.x, ry, c.z + rh.y));
                        slot.GuideRing.SetPosition(3, new Vector3(c.x - rh.x, ry, c.z + rh.y));
                        // Recommended pad itself breathes brighter gold-white.
                        Color hot = Color.Lerp(new Color(1f, 0.80f, 0.20f, 1f), Color.white, 0.25f * pulse);
                        hot.a = 1f;
                        slot.Border.startColor = hot;
                        slot.Border.endColor = hot;
                        slot.Border.startWidth = 0.24f + 0.08f * pulse;
                        slot.Border.endWidth = slot.Border.startWidth;
                    }
                }
            }

            for (int i = pads.Count; i < visualPool.Count; i++)
                if (visualPool[i].Root != null && visualPool[i].Root.activeSelf)
                    visualPool[i].Root.SetActive(false);
        }
    
        /// <summary>Starship foundation HESCO blocks and floodlight poles are obstacles, not build spots.</summary>
        public static bool OverlapsFoundationDressing(Vector3 world)
        {
            var dressing = GameObject.Find(GameDevTV.RTS.Units.ColonyBuildingFmvVisuals.DressingName);
            if (dressing == null) return false;
            const float floodClear = 3.2f;
            const float hescoClear = 2.6f;
            foreach (Transform child in dressing.transform)
            {
                if (child == null) continue;
                string n = child.name;
                float clear = n.StartsWith("FloodPole_", System.StringComparison.Ordinal) ? floodClear
                    : n.StartsWith("Hesco_", System.StringComparison.Ordinal) ? hescoClear
                    : -1f;
                if (clear < 0f) continue;
                Vector3 d = child.position - world;
                d.y = 0f;
                if (d.sqrMagnitude <= clear * clear) return true;
            }
            return false;
        }

}
}
