using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using TMPro;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Floating "?" markers over unrevealed ice so the player can see where to send the survey drone.
    /// </summary>
    public class MainGameIceMarkers : MonoBehaviour
    {
        public static MainGameIceMarkers Instance { get; private set; }

        readonly Dictionary<int, GameObject> markers = new();
        readonly Dictionary<int, float> markerGroundY = new();
        const float MarkerHeight = 7f;
        /// <summary>Readable from camp without dominating the view.</summary>
        public const float MarkerScale = 2.45f;
        /// <summary>Deposit "?" height — tall enough to read over dunes.</summary>
        public const float DepositFloatHeight = 4.5f;
        public const float MarkerFontSize = 14f;
        const float PingSeconds = 20f;
        float pingUntil;
        int pingTile = -1;
        Transform pingDeposit;
        bool pulseAllUnrevealedMarks;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ensure()
        {
            if (Object.FindAnyObjectByType<MainGameIceMarkers>() != null) return;
            var go = new GameObject("MainGameIceMarkers");
            DontDestroyOnLoad(go);
            go.AddComponent<MainGameIceMarkers>();
        }

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            ClearAll();
        }

        float nextBillboard;

        void LateUpdate()
        {
            if (!MainGameController.IsActive)
            {
                if (markers.Count > 0) ClearAll();
                return;
            }

            if (Time.unscaledTime < nextBillboard) return;
            nextBillboard = Time.unscaledTime + 0.05f;

            // Keep markers facing the camera (20 Hz — not every frame). Do not bounce.
            Camera cam = PlayerInput.Instance != null ? PlayerInput.Instance.GameplayCamera : null;
            if (cam == null) cam = Camera.main;
            float t = Time.unscaledTime;
            bool pinging = Time.unscaledTime < pingUntil;
            if (!pinging)
                pulseAllUnrevealedMarks = false;
            // All "?" glyphs use the same root scale as deposit marks (Vector3.one).
            // Ice used to be MarkerScale (2.45) and pings used to enlarge some marks.
            if (SectorManager.Instance?.Sectors != null && SectorManager.Instance.Sectors.Count > 0)
            {
                foreach (var node in SectorManager.Instance.Sectors[0].Nodes)
                {
                    if (node?.questionMarkGO == null || !node.questionMarkGO.activeInHierarchy) continue;
                    node.questionMarkGO.transform.localScale = Vector3.one;
                }
            }

            bool hideIceMarksForGeoscape = MainGameController.Instance?.Colony != null
                && MainGameController.Instance.Colony.TerraformChapterActive;
            foreach (var kv in markers)
            {
                if (kv.Value == null) continue;
                if (kv.Value.activeSelf == hideIceMarksForGeoscape)
                    kv.Value.SetActive(!hideIceMarksForGeoscape);
                if (hideIceMarksForGeoscape) continue;
                Transform tr = kv.Value.transform;
                Vector3 p = tr.position;
                if (!markerGroundY.TryGetValue(kv.Key, out float groundY))
                {
                    groundY = ColonyTileGrid.SampleGroundY(p);
                    markerGroundY[kv.Key] = groundY;
                }
                // Owner 2026-11-30: no question-mark bounce, including idle bob and ping extra height.
                p.y = groundY + MarkerHeight;
                tr.position = p;
                tr.localScale = Vector3.one;
                tr.rotation = Quaternion.identity;
            }
        }

        /// <summary>
        /// Orbital Scan: pulse the next objective — ice, minerals/gas ?, or geothermal feature.
        /// </summary>
        public string PingNearestTarget()
        {
            var colony = MainGameController.Instance?.Colony;
            if (colony == null) return "No signal.";

            if (colony.MainGameStep <= 4 && colony.HasUnrevealedIce())
                return PingNearestIce();

            if (colony.SecondIceSurveyOpen && !colony.SecondIceDrill() && colony.SecondIceTargetTile() >= 0)
                return PingNearestIce();

            if (TryFindNearestDeposit(out SectorNode node, out int dist, out string dir, wantGeothermal: false))
            {
                string label = DepositLabel(node);
                bool typed = colony.Research != null
                               && colony.Research.IsUnlocked(MainGameResearchId.ExtraScanType);
                if (typed)
                    return PingDepositNode(node, label, dist, dir);
                return PingDepositNode(node, "Resource", dist, dir);
            }

            if (colony.HasUnrevealedIce())
                return PingNearestIce();

            return "Satellites found no unsurveyed targets near camp.";
        }

        /// <summary>Survey Team card armed — pulse every active unrevealed ? briefly (no camera move).</summary>
        public void PulseActiveSurveyObjectives(float pulseSeconds = 16f)
        {
            EnsureMarkersForActiveObjectives();
            pingDeposit = null;
            pingTile = -1;
            pingUntil = 0f;
            pulseAllUnrevealedMarks = false;
            HideSurveySnapGround();
        }

        /// <summary>Pulse one chosen ? after Survey Team picks a target (no camera move).</summary>
        public void PulseTileForSurvey(int tileIndex)
        {
            pulseAllUnrevealedMarks = false;
            var ctrl = MainGameController.Instance;
            var colony = ctrl?.Colony;
            if (colony == null || tileIndex < 0 || tileIndex >= colony.Board.Tiles.Count)
                return;
            // Survey Team snap highlights the ground under the snapped ?, not the ? glyph.
            ShowSurveySnapGround(tileIndex);
        }

        /// <summary>Returns world position of the nearest unrevealed survey target (for HUD occlusion check).</summary>
        public bool TryGetNearestObjectiveWorld(out Vector3 world)
        {
            world = Vector3.zero;
            if (!TryResolveNearestSurveyTarget(out int iceTile, out SectorNode deposit))
                return false;
            return TryObjectiveWorldPosition(iceTile, deposit, out world);
        }

        /// <summary>Pan camera to the same target Orbital Scan pings. Not used by Survey Team card.</summary>
        public void FlyCameraToNearestSurveyTarget(bool pulseMarker = true, float pulseSeconds = PingSeconds)
        {
            if (!TryResolveNearestSurveyTarget(out int iceTile, out SectorNode deposit))
                return;

            if (!TryObjectiveWorldPosition(iceTile, deposit, out Vector3 world))
                return;

            if (iceTile >= 0)
            {
                EnsureMarker(iceTile);
                if (markers.TryGetValue(iceTile, out GameObject iceMark) && iceMark != null)
                    world = iceMark.transform.position;
            }
            else if (deposit?.questionMarkGO != null)
                world = deposit.questionMarkGO.transform.position;

            if (pulseMarker)
            {
                if (iceTile >= 0)
                    BeginIcePing(iceTile, pulseSeconds);
                else
                    BeginDepositPing(deposit, pulseSeconds);
            }

            PlayerInput.FlyCameraToWorldPosition(world);
        }

        /// <summary>
        /// Company Orbital Scan: highlight objective ice (first deposit, or second ice on step 4+).
        /// </summary>
        public string PingNearestIce()
        {
            var ctrl = MainGameController.Instance;
            if (ctrl?.Colony == null) return "No ice signal.";

            var colony = ctrl.Colony;
            if (!TryPickNearestIceTile(out int best, out int bestDist, out int home, out bool secondIceObjective))
            {
                if (secondIceObjective)
                    return "No second ice on the board — advance the week or run a fresh bootstrap.";
                return "Satellites found no unsurveyed ice.";
            }

            BeginIcePing(best, PingSeconds);
            if (!ctrl.TryGetCell(best, out Vector2Int cell) || !ctrl.TryGetCell(home, out Vector2Int homeCell))
            {
                string tag = secondIceObjective ? "Second ice" : "Ice";
                return $"{tag} about {bestDist} tiles from camp. Look for the pulsing yellow ? on the ridge.";
            }

            Vector3 ice = ColonyTileGrid.CellToWorldOnGround(cell);
            Vector3 camp = ColonyTileGrid.CellToWorldOnGround(homeCell);
            Vector3 delta = ice - camp;
            delta.y = 0f;
            string dir = Compass(delta);
            float rise = ice.y - camp.y;
            string elev = rise > 1.5f
                ? $" It sits about {rise:F0}m higher up the slope."
                : rise < -1.5f
                    ? $" It is lower in the valley."
                    : "";
            string label = secondIceObjective ? "Second ice" : "Ice";
            return $"{label} {bestDist} tiles {dir} of camp. Yellow ? pulsing — Survey Team toward it.{elev}";
        }

        string PingDepositNode(SectorNode node, string label, int dist, string dir)
        {
            if (node?.questionMarkGO == null)
                return $"{label} about {dist} tiles {dir} — look for a yellow ?.";
            BeginDepositPing(node, PingSeconds);
            return $"{label} signal {dist} tiles {dir} of camp. The yellow ? is pulsing — paint Survey toward it.";
        }

        void BeginIcePing(int tileIndex, float pulseSeconds)
        {
            Refresh();
            EnsureMarker(tileIndex);
            pingDeposit = null;
            pingTile = tileIndex;
            pingUntil = Time.unscaledTime + pulseSeconds;
        }

        void BeginDepositPing(SectorNode node, float pulseSeconds)
        {
            pingTile = -1;
            pingDeposit = node?.questionMarkGO != null ? node.questionMarkGO.transform : null;
            pingUntil = Time.unscaledTime + pulseSeconds;
        }

        /// <summary>Spawn ? markers on objective ice (including second ice) so they show on hills.</summary>
        public void EnsureMarkersForActiveObjectives()
        {
            var colony = MainGameController.Instance?.Colony;
            if (colony == null) return;

            bool secondIce = colony.SecondIceSurveyOpen && !colony.SecondIceDrill();
            if (secondIce)
                colony.RefreshSecondIceTiles();

            for (int i = 0; i < colony.Board.Tiles.Count; i++)
            {
                var tile = colony.Board.At(i);
                if (tile.DepositLeft <= 0) continue;
                if (tile.Feature != MainGameFeature.Ice && tile.Feature != MainGameFeature.Glacier) continue;
                if (secondIce && colony.Board.FirstIceTiles.Contains(i)) continue;
                if (tile.Revealed) continue;
                if (colony.ShouldHoldSecondaryIce(i)) { RemoveMarker(i); continue; } // Brian 2026-12-24: next ice ? hidden until it is time
                EnsureMarker(i);
            }
        }

        /// <summary>Current survey goal on the prologue board (second ice, next deposit, etc.).</summary>
        public bool TryGetNearestSurveyBoardTile(out int tileIndex, out Vector3 world)
        {
            tileIndex = -1;
            world = default;
            var ctrl = MainGameController.Instance;
            if (ctrl == null || !TryResolveNearestSurveyTarget(out int iceTile, out SectorNode deposit))
                return false;

            if (iceTile >= 0)
            {
                EnsureMarker(iceTile);
                tileIndex = iceTile;
                if (ctrl.TryGetCell(iceTile, out Vector2Int cell))
                    world = ColonyTileGrid.CellToWorldOnHighestGround(cell);
                return tileIndex >= 0;
            }

            if (deposit == null) return false;
            MainGameDepositVisuals.SeatNode(deposit);
            if (deposit.questionMarkGO != null
                && !deposit.isExplored
                && MainGameResourceFog.IsActiveMysteryTarget(ctrl, deposit))
                deposit.questionMarkGO.SetActive(true);
            Vector3 ground = deposit.position;
            ground.y = ColonyTileGrid.SampleGroundY(ground);
            if (!ctrl.TryGetTileIndex(ground, out tileIndex))
            {
                Vector2Int cell = ColonyTileGrid.WorldToCell(ground);
                if (!ctrl.TryGetTileIndex(ColonyTileGrid.CellToWorldOnHighestGround(cell), out tileIndex))
                    return false;
            }
            if (ctrl.TryGetCell(tileIndex, out Vector2Int boardCell))
                world = ColonyTileGrid.CellToWorldOnHighestGround(boardCell);
            else
                world = ground;
            return true;
        }

        /// <summary>
        /// Next still-unrevealed survey ? after <paramref name="afterTile"/>, in stable tile-index order.
        /// Same ice + deposit set as EnsureMarkersForActiveObjectives / IsActiveMysteryTarget.
        /// When afterTile is unset, prefers the current nearest objective if it is in that set.
        /// </summary>
        public bool TryGetNextSurveyBoardTile(int afterTile, out int tileIndex, out Vector3 world)
        {
            tileIndex = -1;
            world = default;
            var tiles = new List<int>();
            CollectUnrevealedSurveyTiles(tiles);
            if (tiles.Count == 0) return false;
            tiles.Sort();

            int pick;
            if (tiles.Count == 1)
            {
                pick = tiles[0];
            }
            else if (afterTile < 0)
            {
                if (TryGetNearestSurveyBoardTile(out int nearest, out _) && tiles.Contains(nearest))
                    pick = nearest;
                else
                    pick = tiles[0];
            }
            else
            {
                pick = tiles[0];
                for (int i = 0; i < tiles.Count; i++)
                {
                    if (tiles[i] > afterTile)
                    {
                        pick = tiles[i];
                        break;
                    }
                }
            }

            tileIndex = pick;
            return TryGetSurveyMarkWorld(pick, out world);
        }

        /// <summary>Where the ? glyph of a survey tile is drawn.</summary>
        public bool TryGetSurveyMarkGlyphWorld(int tileIndex, out Vector3 world)
        {
            if (!TryGetSurveyMarkWorld(tileIndex, out world)) return false;
            Transform root = markers.TryGetValue(tileIndex, out GameObject iceMark) && iceMark != null ? iceMark.transform : null;
            if (root == null && SectorManager.Instance?.Sectors != null && SectorManager.Instance.Sectors.Count > 0)
                foreach (var node in SectorManager.Instance.Sectors[0].Nodes)
                    if (node != null && node.questionMarkGO != null && node.questionMarkGO.transform.position == world)
                    { root = node.questionMarkGO.transform; break; }
            var label = root != null ? root.GetComponentInChildren<MainGameWorldQuestionLabel>() : null;
            if (label != null) world = label.transform.position;
            return true;
        }

        /// <summary>Live ? world position for a survey tile (ice marker or deposit ?).</summary>
        public bool TryGetSurveyMarkWorld(int tileIndex, out Vector3 world)
        {
            world = default;
            if (tileIndex < 0) return false;

            if (markers.TryGetValue(tileIndex, out GameObject iceMark) && iceMark != null)
            {
                world = iceMark.transform.position;
                return true;
            }

            var ctrl = MainGameController.Instance;
            if (ctrl != null && SectorManager.Instance?.Sectors != null && SectorManager.Instance.Sectors.Count > 0)
            {
                foreach (var node in SectorManager.Instance.Sectors[0].Nodes)
                {
                    if (node == null) continue;
                    if (node.isExplored || !MainGameResourceFog.IsActiveMysteryTarget(ctrl, node)) continue;
                    Vector3 ground = node.position;
                    ground.y = ColonyTileGrid.SampleGroundY(ground);
                    if (!ctrl.TryGetTileIndex(ground, out int t))
                    {
                        Vector2Int cellProbe = ColonyTileGrid.WorldToCell(ground);
                        if (!ctrl.TryGetTileIndex(ColonyTileGrid.CellToWorldOnHighestGround(cellProbe), out t))
                            continue;
                    }
                    if (t != tileIndex) continue;
                    if (node.questionMarkGO != null)
                    {
                        world = node.questionMarkGO.transform.position;
                        return true;
                    }
                    ground.y += DepositFloatHeight;
                    world = ground;
                    return true;
                }
            }

            if (ctrl != null && ctrl.TryGetCell(tileIndex, out Vector2Int cell))
            {
                world = ColonyTileGrid.CellToWorldOnHighestGround(cell);
                world.y += MarkerHeight;
                return true;
            }

            return false;
        }

        public int PulseAllUnrevealedSurveyMarks()
        {
            var tiles = new List<int>();
            CollectUnrevealedSurveyTiles(tiles);
            for (int i = 0; i < tiles.Count; i++)
                PulseTileForSurvey(tiles[i]);
            return tiles.Count;
        }

        public bool TryGetNearestUnrevealedSurveyTileToScreen(Vector2 screenPx, Camera cam, out int tileIndex)
        {
            tileIndex = -1;
            if (cam == null) return false;
            var tiles = new List<int>();
            CollectUnrevealedSurveyTiles(tiles);
            float best = float.MaxValue;
            for (int i = 0; i < tiles.Count; i++)
            {
                int tile = tiles[i];
                if (!TryGetSurveyMarkWorld(tile, out Vector3 world)) continue;
                Vector3 screen = cam.WorldToScreenPoint(world);
                if (screen.z < 0.01f) continue;
                float px = Vector2.Distance(new Vector2(screen.x, screen.y), screenPx);
                if (px >= best) continue;
                best = px;
                tileIndex = tile;
            }
            return tileIndex >= 0;
        }

        void CollectUnrevealedSurveyTiles(List<int> tiles)
        {
            tiles.Clear();
            var ctrl = MainGameController.Instance;
            var colony = ctrl?.Colony;
            if (colony == null) return;

            bool secondIce = colony.SecondIceSurveyOpen && !colony.SecondIceDrill();
            if (secondIce)
                colony.RefreshSecondIceTiles();

            for (int i = 0; i < colony.Board.Tiles.Count; i++)
            {
                var tile = colony.Board.At(i);
                if (tile.DepositLeft <= 0) continue;
                if (tile.Feature != MainGameFeature.Ice && tile.Feature != MainGameFeature.Glacier) continue;
                if (secondIce && colony.Board.FirstIceTiles.Contains(i)) continue;
                if (tile.Revealed) continue;
                if (colony.ShouldHoldSecondaryIce(i)) continue;
                tiles.Add(i);
            }

            if (ctrl == null || SectorManager.Instance?.Sectors == null || SectorManager.Instance.Sectors.Count == 0)
                return;

            foreach (var node in SectorManager.Instance.Sectors[0].Nodes)
            {
                if (node == null) continue;
                if (node.isExplored) continue;
                if (!MainGameResourceFog.IsActiveMysteryTarget(ctrl, node)) continue;
                Vector3 ground = node.position;
                ground.y = ColonyTileGrid.SampleGroundY(ground);
                if (!ctrl.TryGetTileIndex(ground, out int tileIndex))
                {
                    Vector2Int cell = ColonyTileGrid.WorldToCell(ground);
                    if (!ctrl.TryGetTileIndex(ColonyTileGrid.CellToWorldOnHighestGround(cell), out tileIndex))
                        continue;
                }
                if (!tiles.Contains(tileIndex))
                    tiles.Add(tileIndex);
            }
        }

        bool TryResolveNearestSurveyTarget(out int iceTile, out SectorNode deposit)
        {
            iceTile = -1;
            deposit = null;
            var colony = MainGameController.Instance?.Colony;
            if (colony == null) return false;

            // Step 2 Deep-Core gate: aim Survey Team at the Minerals ? before held/extra ice marks.
            if (colony.AsksForMaterialsMine() && !colony.HasSurveyedMineralsDeposit()
                && TryFindNearestDeposit(out SectorNode minerals, out _, out _, wantGeothermal: false,
                    onlyNodeType: SectorNode.NodeType.Minerals))
            {
                deposit = minerals;
                return true;
            }

            if (colony.MainGameStep <= 4 && colony.HasUnrevealedIce()
                && TryPickNearestIceTile(out iceTile, out _, out _, out _))
                return true;

            if (colony.SecondIceSurveyOpen && !colony.SecondIceDrill() && colony.SecondIceTargetTile() >= 0
                && TryPickNearestIceTile(out iceTile, out _, out _, out _))
                return true;

            if (TryFindNearestDeposit(out SectorNode node, out _, out _, wantGeothermal: false))
            {
                deposit = node;
                return true;
            }

            if (colony.HasUnrevealedIce()
                && TryPickNearestIceTile(out iceTile, out _, out _, out _))
                return true;

            return false;
        }

        static bool TryObjectiveWorldPosition(int iceTile, SectorNode deposit, out Vector3 world)
        {
            world = default;
            var ctrl = MainGameController.Instance;
            if (iceTile >= 0 && ctrl != null && ctrl.TryGetCell(iceTile, out Vector2Int cell))
            {
                world = ColonyTileGrid.CellToWorldOnHighestGround(cell);
                world.y += MarkerHeight;
                return true;
            }

            if (deposit != null)
            {
                if (deposit.questionMarkGO != null)
                {
                    world = deposit.questionMarkGO.transform.position;
                    return true;
                }

                world = deposit.position;
                world.y = ColonyTileGrid.SampleGroundY(world) + DepositFloatHeight;
                return true;
            }

            return false;
        }

        bool TryPickNearestIceTile(out int best, out int bestDist, out int home, out bool secondIceObjective)
        {
            best = -1;
            bestDist = int.MaxValue;
            home = 0;
            secondIceObjective = false;

            var ctrl = MainGameController.Instance;
            var colony = ctrl?.Colony;
            if (colony == null) return false;

            for (int i = 0; i < colony.Board.Tiles.Count; i++)
            {
                if (colony.Board.At(i).Building == MainGameBuildingId.CommandPost)
                {
                    home = i;
                    break;
                }
            }

            secondIceObjective = colony.SecondIceSurveyOpen;

            if (secondIceObjective)
            {
                colony.RefreshSecondIceTiles();
                best = colony.NewIceTile();
                if (best < 0)
                    best = colony.SecondIceTargetTile();
                if (best >= 0)
                    bestDist = colony.Dist(home, best);
            }

            if (best < 0)
            {
                int inRangeBest = -1;
                int inRangeDist = int.MaxValue;
                int anyBest = -1;
                int anyDist = int.MaxValue;
                int objectiveCap = secondIceObjective
                    ? LandingSiteResourceLayout.SurveyCorridorMaxHex
                    : LandingSiteResourceLayout.FirstObjectiveIceMaxHex;
                for (int i = 0; i < colony.Board.Tiles.Count; i++)
                {
                    var tile = colony.Board.At(i);
                    if (tile.DepositLeft <= 0) continue;
                    if (tile.Feature != MainGameFeature.Ice && tile.Feature != MainGameFeature.Glacier) continue;
                    if (secondIceObjective)
                    {
                        if (colony.Board.FirstIceTiles.Contains(i)) continue;
                    }
                    else if (tile.Revealed) continue;
                    int d = colony.Dist(home, i);
                    if (d <= objectiveCap && d < inRangeDist)
                    {
                        inRangeDist = d;
                        inRangeBest = i;
                    }

                    if (d < anyDist)
                    {
                        anyDist = d;
                        anyBest = i;
                    }
                }

                if (inRangeBest >= 0)
                {
                    best = inRangeBest;
                    bestDist = inRangeDist;
                }
                else
                {
                    best = anyBest;
                    bestDist = anyDist;
                }
            }

            return best >= 0;
        }

        bool TryFindNearestDeposit(out SectorNode best, out int bestDist, out string dir, bool wantGeothermal,
            SectorNode.NodeType? onlyNodeType = null)
        {
            best = null;
            bestDist = int.MaxValue;
            dir = "nearby";
            var ctrl = MainGameController.Instance;
            var colony = ctrl?.Colony;
            if (ctrl == null || colony == null || SectorManager.Instance?.Sectors == null
                || SectorManager.Instance.Sectors.Count == 0)
                return false;

            int home = 0;
            for (int i = 0; i < colony.Board.Tiles.Count; i++)
            {
                if (colony.Board.At(i).Building == MainGameBuildingId.CommandPost)
                {
                    home = i;
                    break;
                }
            }

            foreach (var node in SectorManager.Instance.Sectors[0].Nodes)
            {
                if (node == null) continue;
                if (!MainGameResourceFog.IsActiveMysteryTarget(ctrl, node)) continue;
                if (onlyNodeType.HasValue && node.type != onlyNodeType.Value) continue;
                if (wantGeothermal)
                {
                    string lbl = node.labelOverride ?? string.Empty;
                    if (node.type != SectorNode.NodeType.Feature
                        || lbl.IndexOf("Volcan", System.StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                }

                if (!ctrl.TryGetTileIndex(node.position, out int tile)) continue;
                int d = colony.Dist(home, tile);
                if (d >= bestDist) continue;
                bestDist = d;
                best = node;
            }

            if (best == null || !ctrl.TryGetCell(home, out Vector2Int homeCell)
                || !ctrl.TryGetTileIndex(best.position, out int bestTile)
                || !ctrl.TryGetCell(bestTile, out Vector2Int destCell))
                return best != null;

            Vector3 camp = ColonyTileGrid.CellToWorldOnGround(homeCell);
            Vector3 dest = ColonyTileGrid.CellToWorldOnGround(destCell);
            Vector3 delta = dest - camp;
            delta.y = 0f;
            dir = Compass(delta);
            return true;
        }

        static string DepositLabel(SectorNode node)
        {
            if (node == null) return "Resource";
            if (!string.IsNullOrEmpty(node.labelOverride))
                return node.labelOverride;
            return node.type switch
            {
                SectorNode.NodeType.Minerals => "Minerals",
                SectorNode.NodeType.Gas => "Gas",
                SectorNode.NodeType.Iron => "Iron",
                SectorNode.NodeType.Regolith => "Regolith",
                SectorNode.NodeType.Feature => "Geology",
                _ => "Resource"
            };
        }

        static string Compass(Vector3 flat)
        {
            if (flat.sqrMagnitude < 0.01f) return "beside";
            float ang = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            if (ang < 0f) ang += 360f;
            if (ang < 22.5f || ang >= 337.5f) return "north";
            if (ang < 67.5f) return "northeast";
            if (ang < 112.5f) return "east";
            if (ang < 157.5f) return "southeast";
            if (ang < 202.5f) return "south";
            if (ang < 247.5f) return "southwest";
            if (ang < 292.5f) return "west";
            return "northwest";
        }

        /// <summary>Boot / planet sync only — spawn ? for unrevealed ice once.</summary>
        public void RebuildAll()
        {
            var ctrl = MainGameController.Instance;
            if (ctrl?.Colony == null)
            {
                ClearAll();
                return;
            }

            var keep = new HashSet<int>();
            var colony = ctrl.Colony;
            for (int i = 0; i < colony.Board.Tiles.Count; i++)
            {
                var tile = colony.Board.At(i);
                if (tile.Feature != MainGameFeature.Ice && tile.Feature != MainGameFeature.Glacier)
                    continue;
                if (tile.DepositLeft <= 0) continue;
                if (tile.Revealed) continue;
                if (colony.ShouldHoldSecondaryIce(i)) continue; // Brian 2026-12-24: next ice ? hidden until it is time

                keep.Add(i);
                EnsureMarker(i);
            }

            var stale = new List<int>();
            foreach (var kv in markers)
            {
                if (!keep.Contains(kv.Key))
                    stale.Add(kv.Key);
            }
            foreach (int id in stale)
                RemoveMarker(id);

            MainGameRevealGhosts.BootstrapFromColonyIfNeeded();
        }

        /// <summary>Full pass — prefer <see cref="OnTileRevealed"/> after survey.</summary>
        public void Refresh() => RebuildAll();

        public void OnTileRevealed(int tileIndex)
        {
            var ctrl = MainGameController.Instance;
            var colony = ctrl?.Colony;
            if (colony == null) return;
            if (tileIndex < 0 || tileIndex >= colony.Board.Tiles.Count) return;

            var tile = colony.Board.At(tileIndex);
            if (tile.Feature == MainGameFeature.Ice || tile.Feature == MainGameFeature.Glacier)
            {
                if (tile.Revealed || tile.DepositLeft <= 0)
                    RemoveMarker(tileIndex);
            }

            MainGameResourceFog.OnSurveyBoardTileRevealed(ctrl, tileIndex);
            MainGameDepositVisuals.SeatNodesForBoardTile(ctrl, tileIndex);
            ClearDepositPingIfSurveyed(tileIndex);
            MainGameRevealGhosts.OnTileSurveyRevealed(tileIndex);
        }

        void ClearDepositPingIfSurveyed(int tileIndex)
        {
            if (pingDeposit == null) return;
            var ctrl = MainGameController.Instance;
            if (ctrl == null || SectorManager.Instance?.Sectors == null) return;
            foreach (var sector in SectorManager.Instance.Sectors)
            {
                if (sector?.Nodes == null) continue;
                foreach (var node in sector.Nodes)
                {
                    if (node?.questionMarkGO == null) continue;
                    if (node.questionMarkGO.transform != pingDeposit && node.questionMarkGO.transform != pingDeposit.parent)
                        continue;
                    if (!ctrl.TryGetTileIndex(node.position, out int t) || t != tileIndex) continue;
                    if (node.isExplored || !MainGameResourceFog.IsActiveMysteryTarget(ctrl, node))
                    {
                        pingDeposit = null;
                        pingUntil = 0f;
                    }
                    return;
                }
            }
        }

        public void EnsureMarker(int tileIndex)
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null) return;
            if (markers.TryGetValue(tileIndex, out var existing) && existing != null) return;
            markers[tileIndex] = CreateMarker(tileIndex, ctrl);
        }

        public void RemoveMarker(int tileIndex)
        {
            if (markers.TryGetValue(tileIndex, out var go) && go != null)
                Destroy(go);
            markers.Remove(tileIndex);
            markerGroundY.Remove(tileIndex);
        }

        GameObject CreateMarker(int tileIndex, MainGameController ctrl)
        {
            if (!ctrl.TryGetCell(tileIndex, out Vector2Int cell))
                return null;

            Vector3 world = ColonyTileGrid.CellToWorldOnGround(cell);
            markerGroundY[tileIndex] = world.y;
            world.y += MarkerHeight;

            var root = new GameObject($"IceMarker_?_{tileIndex}");
            root.transform.SetParent(transform, false);
            root.transform.position = world;
            root.transform.localScale = Vector3.one;

            // Bright pedestal so it reads against Mars red even from far away.
            var pedestal = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pedestal.name = "Pedestal";
            pedestal.transform.SetParent(root.transform, false);
            pedestal.transform.localPosition = new Vector3(0f, -0.35f, 0f);
            pedestal.transform.localScale = new Vector3(0.42f, 0.06f, 0.42f);
            Object.Destroy(pedestal.GetComponent<Collider>());
            pedestal.GetComponent<MeshRenderer>().sharedMaterial = MakeMat(new Color(1f, 0.35f, 0.85f, 1f));

            MainGameWorldQuestionLabel.Create(
                root.transform,
                MarkerFontSize,
                new Color(1f, 0.92f, 0.2f, 1f));

            // Big click sphere so the player can hit the ? easily.
            var clickGo = new GameObject("ClickTarget");
            clickGo.transform.SetParent(root.transform, false);
            clickGo.transform.localPosition = Vector3.zero;
            clickGo.transform.localScale = Vector3.one; // world hit size via radius below
            var sphere = clickGo.AddComponent<SphereCollider>();
            sphere.radius = 0.7f * MarkerScale; // world click size, independent of the "?" visual scale
            sphere.isTrigger = false;
            var click = clickGo.AddComponent<MainGameIceMarkerClick>();
            click.Setup(tileIndex);
            // Also on root for parent walk.
            var rootClick = root.AddComponent<MainGameIceMarkerClick>();
            rootClick.Setup(tileIndex);

            return root;
        }

        static Material MakeMat(Color c)
        {
            var shader = Shader.Find("HDRP/Unlit")
                         ?? Shader.Find("Unlit/Color")
                         ?? Shader.Find("Standard");
            if (shader == null) shader = GameDevTV.RTS.Utilities.TTShader.Unlit();
            if (shader == null)
            {
                Debug.LogWarning("[MainGameIceMarkers] No shader available for ice marker material.");
                return null;
            }
            var m = new Material(shader);
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            m.color = c;
            return m;
        }

        /// <summary>Drop stale marker visuals (e.g. after script/hierarchy changes).</summary>
        public void ClearAllMarkers() => ClearAll();


        GameObject surveySnapGround;
        Material surveySnapGroundMat;
        int surveySnapGroundTile = -1;

        /// <summary>Yellow disc on the hex the Survey Team line is snapped to. No collider, so a click still commits the snapped ?.</summary>
        public void ShowSurveySnapGround(int tileIndex)
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null || tileIndex < 0 || !ctrl.TryGetCell(tileIndex, out Vector2Int cell))
            {
                HideSurveySnapGround();
                return;
            }

            // Only show a subtle ground ring while actively routing a survey target (never leave a flat blue disc on Mars).
            if (MainGameDroneScan.Instance == null || !MainGameDroneScan.Instance.IsRoutingSurveyMark)
            {
                HideSurveySnapGround();
                return;
            }
            if (surveySnapGround == null)
            {
                surveySnapGround = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                surveySnapGround.name = "SurveySnapGround";
                surveySnapGround.transform.SetParent(transform, false);
                Object.Destroy(surveySnapGround.GetComponent<Collider>());
                Color c = new Color(0.32f, 0.78f, 0.92f, 0.28f);
                surveySnapGroundMat = MakeMat(c);
                if (surveySnapGroundMat != null)
                {
                    if (surveySnapGroundMat.HasProperty("_SurfaceType")) surveySnapGroundMat.SetFloat("_SurfaceType", 1f);
                    if (surveySnapGroundMat.HasProperty("_BlendMode")) surveySnapGroundMat.SetFloat("_BlendMode", 0f);
                    if (surveySnapGroundMat.HasProperty("_ZWrite")) surveySnapGroundMat.SetFloat("_ZWrite", 0f);
                    surveySnapGroundMat.renderQueue = 3000;
                }
                surveySnapGround.GetComponent<MeshRenderer>().sharedMaterial = surveySnapGroundMat;
            }

            Vector3 pos = ColonyTileGrid.CellToWorldOnHighestGround(cell);
            pos.y += 0.05f;
            surveySnapGround.transform.position = pos;
            surveySnapGround.transform.localScale = new Vector3(1.4f, 0.025f, 1.4f);
            if (surveySnapGroundMat != null)
            {
                Color disc = new Color(0.32f, 0.78f, 0.92f, 0.28f);
                if (surveySnapGroundMat.HasProperty("_UnlitColor")) surveySnapGroundMat.SetColor("_UnlitColor", disc);
                else if (surveySnapGroundMat.HasProperty("_BaseColor")) surveySnapGroundMat.SetColor("_BaseColor", disc);
                if (surveySnapGroundMat.HasProperty("_Color")) surveySnapGroundMat.SetColor("_Color", disc);
            }
            surveySnapGround.SetActive(true);
            surveySnapGroundTile = tileIndex;
        }

        public void HideSurveySnapGround()
        {
            surveySnapGroundTile = -1;
            if (surveySnapGround != null)
                surveySnapGround.SetActive(false);
        }

        void ClearAll()
        {
            foreach (var kv in markers)
            {
                if (kv.Value != null) Destroy(kv.Value);
            }
            markers.Clear();
            markerGroundY.Clear();
            HideSurveySnapGround();
            if (surveySnapGround != null)
            {
                Destroy(surveySnapGround);
                surveySnapGround = null;
                surveySnapGroundMat = null;
            }
        }
    }
}
