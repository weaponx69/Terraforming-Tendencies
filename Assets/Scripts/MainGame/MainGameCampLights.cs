using System.Collections.Generic;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Warm exterior lamps for the Starship and finished outdoor pads. Brightness follows night
    /// (<see cref="MainGameDayNight"/>); lights are shadowless and one-per-pad for the RTS budget.
    /// </summary>
    public static class MainGameCampLights
    {
        public const int StarshipKey = -1;
        public const float PadHeight = 2.6f;
        public const float PadRange = 16f;
        public const float PadMaxIntensity = 1.55f;
        public const float StarshipMaxIntensity = 1.85f;
        static readonly Color Warm = new Color(1f, 0.78f, 0.48f);

        static Transform root;
        static readonly Dictionary<int, Light> byTile = new();
        static readonly List<Light> starship = new();
        static float night01;

        static Transform Root()
        {
            if (root != null) return root;
            var go = GameObject.Find("MainGameCampLights");
            if (go == null) go = new GameObject("MainGameCampLights");
            root = go.transform;
            return root;
        }

        public static void Clear()
        {
            byTile.Clear();
            starship.Clear();
            if (root != null) Object.Destroy(root.gameObject);
            root = null;
            night01 = 0f;
        }

        public static void SetNightBrightness(float nightFactor01)
        {
            night01 = Mathf.Clamp01(nightFactor01);
            float padI = PadMaxIntensity * night01;
            float shipI = StarshipMaxIntensity * night01;
            foreach (var kv in byTile)
            {
                if (kv.Value == null) continue;
                kv.Value.intensity = padI;
                kv.Value.enabled = padI > 0.02f;
            }
            for (int i = 0; i < starship.Count; i++)
            {
                if (starship[i] == null) continue;
                starship[i].intensity = shipI;
                starship[i].enabled = shipI > 0.02f;
            }
        }

        public static int PadLampCount => byTile.Count;
        public static int StarshipLampCount => starship.Count;

        public static bool HasPadLamp(int tile) => byTile.ContainsKey(tile) && byTile[tile] != null;

        /// <summary>Starship / Command Post: a few warm points at the door and along the hull.</summary>
        public static void EnsureStarshipLights(Transform commandPost)
        {
            if (commandPost == null) return;
            ClearStarshipOnly();
            Vector3 door = StarshipCommandPostMesh.UseStarship
                ? StarshipCommandPostMesh.DoorSpot(commandPost, 0)
                : commandPost.position + commandPost.forward * 4f;
            door.y += 2.2f;
            starship.Add(MakeLight("StarshipDoorLamp", door, StarshipMaxIntensity * night01, 18f));

            Vector3 hullA = commandPost.position + commandPost.right * 6f + Vector3.up * 3.2f;
            Vector3 hullB = commandPost.position - commandPost.right * 6f + Vector3.up * 3.2f;
            if (StarshipCommandPostMesh.UseStarship)
            {
                var mid = StarshipCommandPostMesh.DoorSpot(commandPost, 3);
                mid.y += 3.0f;
                hullA = mid + commandPost.right * 5f;
                hullB = mid - commandPost.right * 5f;
                hullA.y = mid.y;
                hullB.y = mid.y;
            }
            starship.Add(MakeLight("StarshipHullLampA", hullA, StarshipMaxIntensity * night01 * 0.85f, 14f));
            starship.Add(MakeLight("StarshipHullLampB", hullB, StarshipMaxIntensity * night01 * 0.85f, 14f));
        }

        public static void EnsurePadLight(int tile, Vector3 world)
        {
            if (tile < 0) return;
            if (byTile.TryGetValue(tile, out var existing) && existing != null) return;
            Vector3 p = world + Vector3.up * PadHeight;
            byTile[tile] = MakeLight($"PadLamp_{tile}", p, PadMaxIntensity * night01, PadRange);
        }

        public static void RemovePadLight(int tile)
        {
            if (!byTile.TryGetValue(tile, out var light)) return;
            byTile.Remove(tile);
            if (light != null) Object.Destroy(light.gameObject);
        }

        /// <summary>Boot / load: starship lamps plus one lamp per finished outdoor building.</summary>
        public static void RebuildFromBoard(MainGameController ctrl)
        {
            if (ctrl == null || ctrl.Colony == null) return;
            var keep = new HashSet<int>();
            for (int i = 0; i < ctrl.Colony.Board.Tiles.Count; i++)
            {
                var id = ctrl.Colony.Board.At(i).Building;
                if (id == MainGameBuildingId.None || id == MainGameBuildingId.CommandPost) continue;
                keep.Add(i);
                if (!ctrl.TryGetCell(i, out var cell)) continue;
                EnsurePadLight(i, ColonyTileGrid.CellToWorldOnGround(cell));
            }

            var stale = new List<int>();
            foreach (var kv in byTile)
                if (!keep.Contains(kv.Key)) stale.Add(kv.Key);
            foreach (int t in stale) RemovePadLight(t);

            Transform cp = StarshipCommandPostMesh.FindCommandPost();
            if (cp == null)
            {
                var go = GameObject.Find("MainGameCommandPost");
                if (go != null) cp = go.transform;
            }
            if (cp != null) EnsureStarshipLights(cp);
            SetNightBrightness(night01);
        }

        static void ClearStarshipOnly()
        {
            for (int i = 0; i < starship.Count; i++)
                if (starship[i] != null) Object.Destroy(starship[i].gameObject);
            starship.Clear();
        }

        static Light MakeLight(string name, Vector3 world, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Root(), false);
            go.transform.position = world;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = Warm;
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.ForcePixel;
            light.enabled = intensity > 0.02f;
            return light;
        }
    }
}
