using System.Collections.Generic;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using TMPro;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK item 33 game-layer glue: neighbour lookup for the router, the Connect Power route preview line, the cable models
    /// the crew lays, and the "Laying cable 6/14 tiles" label over the building. The rules live in
    /// <see cref="MainGameColony"/> (MainGameConnectPower.cs).
    /// </summary>
    public static class MainGameConnectPowerVisuals
    {
        static GameObject routeGo;
        static GameObject labelGo;
        static TextMeshPro labelText;
        static bool deferredCableRefresh;

        /// <summary>Wire the colony's neighbour, laid-cable and progress callbacks to this board.</summary>
        public static void Hook(MainGameController ctrl)
        {
            if (ctrl == null || ctrl.Colony == null) return;
            deferredCableRefresh = false;
            ctrl.Colony.NeighborTilesFn = tile => NeighborTiles(ctrl, tile);
            // HGW-423: cables are pure data on Board.Tiles + cableRuns and rendered as one lightweight mesh by
            // MainGamePowerCableVisuals — never spawn per-tile BaseBuilding GameObjects (or churn visuals while Globe is open).
            ctrl.Colony.CableLaid = _ => RequestCableVisualRefresh(ctrl);
            ctrl.Colony.CableJobChanged = () => { RefreshLabel(ctrl); RequestCableVisualRefresh(ctrl); };
            ctrl.Colony.CableStatusTextChanged = () => RefreshLabel(ctrl);
            MainGamePowerCableVisuals.Refresh(ctrl);
        }

        public static void RequestCableVisualRefresh(MainGameController ctrl)
        {
            if (GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing)
            {
                deferredCableRefresh = true;
                return;
            }
            deferredCableRefresh = false;
            MainGamePowerCableVisuals.Refresh(ctrl);
        }

        public static void FlushDeferredCableVisuals(MainGameController ctrl)
        {
            if (!deferredCableRefresh || ctrl == null || GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing) return;
            deferredCableRefresh = false;
            MainGamePowerCableVisuals.Refresh(ctrl);
        }

        static List<int> NeighborTiles(MainGameController ctrl, int tile)
        {
            var list = new List<int>(6);
            if (!ctrl.TryGetCell(tile, out var cell)) return list;
            var cells = new List<Vector2Int>(6);
            ColonyTileGrid.CollectOrthogonalNeighborCells(cell, cells);
            foreach (var c in cells)
                if (ctrl.TryGetTileIndex(ColonyTileGrid.CellToWorld(c, 0f), out int idx)) list.Add(idx);
            return list;
        }

        static Vector3 TileWorld(MainGameController ctrl, int tile)
        {
            return ctrl.TryGetCell(tile, out var cell) ? ColonyTileGrid.CellToWorldOnGround(cell) : Vector3.zero;
        }

        // ── Route preview ───────────────────────────────────────────────────

        public static void ShowRoute(MainGameController ctrl, MainGameCablePlan plan)
        {
            ClearRoute();
            if (ctrl == null || plan == null || plan.Route.Count == 0) return;
            routeGo = new GameObject("Connect Power Route");
            var line = routeGo.AddComponent<LineRenderer>();
            var pts = new List<Vector3> { TileWorld(ctrl, plan.Source) };
            foreach (int t in plan.Route) pts.Add(TileWorld(ctrl, t));
            pts.Add(TileWorld(ctrl, plan.Target));
            // Floating cords (Brian t740u): the preview used to float 0.8 units above each hex centre, so the straight
            // line between hexes hung in the air. Lay it on the drawn ground instead, subdivided so it follows the terrain.
            pts = GroundPreview(pts);
            line.positionCount = pts.Count;
            line.SetPositions(pts.ToArray());
            line.widthMultiplier = 0.7f;
            line.numCornerVertices = 4;
            line.useWorldSpace = true;
            var shader = Shader.Find("HDRP/Unlit") ?? Shader.Find("Sprites/Default");
            var mat = new Material(shader) { color = new Color(1f, 0.85f, 0.15f, 1f) };
            if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", new Color(1f, 0.85f, 0.15f, 1f));
            else if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(1f, 0.85f, 0.15f, 1f));
            line.sharedMaterial = mat;
            line.startColor = line.endColor = new Color(1f, 0.85f, 0.15f, 1f);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        const float PreviewStep = 0.5f;
        const float PreviewHover = 0.12f;

        static List<Vector3> GroundPreview(List<Vector3> keys)
        {
            var outPts = new List<Vector3>(keys.Count * 8);
            for (int i = 0; i < keys.Count; i++)
            {
                if (i > 0)
                {
                    var a = keys[i - 1];
                    var b = keys[i];
                    var d = b - a; d.y = 0f;
                    int n = Mathf.Max(1, Mathf.CeilToInt(d.magnitude / PreviewStep));
                    for (int k = 1; k < n; k++)
                        outPts.Add(OnPreviewGround(Vector3.Lerp(a, b, k / (float)n)));
                }
                outPts.Add(OnPreviewGround(keys[i]));
            }
            return outPts;
        }

        static Vector3 OnPreviewGround(Vector3 p)
        {
            p.y = ColonyTileGrid.SampleGroundY(p) + PreviewHover;
            return p;
        }

        public static void ClearRoute()
        {
            if (routeGo != null) Object.Destroy(routeGo);
            routeGo = null;
        }

        // ── Laid cable ──────────────────────────────────────────────────────

        static void SpawnCable(MainGameController ctrl, int tile)
        {
            if (ctrl == null || !ctrl.TryGetCell(tile, out var cell)) return;
            var card = Resources.Load<UnlockBuildingCardSO>("Cards/PowerCableCard");
            var def = card != null ? card.buildingToUnlock : null;
            if (def == null || def.Prefab == null)
            {
                Debug.LogWarning("[ConnectPower] Power Cable building definition missing; the line is laid on the board without a model.");
                return;
            }
            var go = Object.Instantiate(def.Prefab, ColonyTileGrid.CellToWorldOnGround(cell), Quaternion.identity);
            if (!go.TryGetComponent(out BaseBuilding building))
            {
                Object.Destroy(go);
                return;
            }
            building.BindBuildingDefinition(def);
            var job = go.AddComponent<MainGameConstruction>();
            job.Begin(Owner.Player1, 1);
            job.RestoreFromSave(true, 0); // finished at once: the crew just laid it
            MainGamePowerCableVisuals.HideLegacyMesh(go);
            MainGameBuildingRegistry.Invalidate();
        }

        // ── Progress label over the building ────────────────────────────────

        public static void RefreshLabel(MainGameController ctrl)
        {
            var colony = ctrl != null ? ctrl.Colony : null;
            int target = colony != null ? colony.CableJobTarget : -1;
            // t478u: the CONNECTING POWER marker over the building carries the status now; no second label.
            if (target < 0 || MainGameNoPowerMarker.Running || !colony.TryGetCableProgress(target, out int laid, out int total))
            {
                if (labelGo != null) Object.Destroy(labelGo);
                labelGo = null;
                labelText = null;
                return;
            }
            if (labelGo == null)
            {
                labelGo = new GameObject("Cable Progress Label");
                var billboard = MainGameBillboardLabel.Ensure(labelGo);
                billboard.AnchorToGround = false;
                billboard.SetReadability(100f, 0.8f, 1.2f);
                labelText = labelGo.AddComponent<TextMeshPro>();
                labelText.fontSize = 6f;
                labelText.fontStyle = FontStyles.Bold;
                labelText.alignment = TextAlignmentOptions.Center;
                labelText.textWrappingMode = TextWrappingModes.NoWrap;
                labelText.color = new Color(1f, 0.88f, 0.3f, 1f);
                labelText.outlineWidth = 0.28f;
                labelText.outlineColor = new Color(0.1f, 0.07f, 0f, 1f);
                labelText.raycastTarget = false;
            }
            labelText.text = colony.CableStatusText();
            labelGo.transform.position = TileWorld(ctrl, target) + Vector3.up * 9f;
        }
    }
}
