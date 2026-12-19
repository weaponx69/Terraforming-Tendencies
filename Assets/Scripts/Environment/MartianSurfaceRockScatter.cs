using System.Collections.Generic;
using GameDevTV.RTS.Environment.Procedural;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using GameDevTV.RTS.Utilities;
using UnityEngine;

namespace GameDevTV.RTS.Environment
{
    /// <summary>
    /// Procedural Martian rock scatter: pebble clusters, angular rocks, and basalt boulders.
    /// Combined static chunks + optional GPU instancing for draw-call budget (visual only, no colliders).
    /// </summary>
    public static class MartianSurfaceRockScatter
    {
        public const string RootName = "Mars Surface Rocks";
        const int MaxCombinesPerMesh = 420;
        const int PebbleTarget = 3200;
        const int MediumTarget = 720;
        const int BoulderTarget = 110;

        static readonly Color BasaltSunlit = new(0.38f, 0.32f, 0.30f);
        static readonly Color RegolithDust = new(0.58f, 0.36f, 0.26f);
        static readonly Color OchrePebble = new(0.52f, 0.34f, 0.24f);

        public static void EnsureBuilt(PlanetGenerator planet)
        {
            if (planet == null || planet.Config == null) return;
            var existing = planet.transform.Find(RootName);
            if (existing != null) return;

            bool mainGame = Application.isPlaying
                && (MainGameController.IsActive || MainGameController.IsMainGamePlayScene());
            if (!mainGame && !PlanetGenerator.IsMainGamePlacementRun()) return;

            if (!planet.TryGetPatchWorldSize(out float mapW, out float mapH))
            {
                mapW = planet.Config.MapWidth * planet.CellSize;
                mapH = planet.Config.MapHeight * planet.CellSize;
            }

            int seed = planet.Config.TerrainSeed != 0
                ? planet.Config.TerrainSeed
                : StableHash(planet.Config.name) ^ 0x4D415253;
            var rng = new System.Random(seed);

            var root = new GameObject(RootName);
            root.transform.SetParent(planet.transform, false);

            var pebbleCombines = new List<CombineInstance>(MaxCombinesPerMesh);
            var mediumCombines = new List<CombineInstance>(MaxCombinesPerMesh);
            var boulderCombines = new List<CombineInstance>(MaxCombinesPerMesh);
            BuildPrototypeMeshes(seed, out Mesh pebbleProto, out Mesh mediumProto, out Mesh boulderProto);

            Material pebbleMat = MakeRockMaterial("MarsPebbleScatter", OchrePebble, 0.06f);
            Material mediumMat = MakeRockMaterial("MarsRockScatter", RegolithDust, 0.04f);
            Material boulderMat = MakeRockMaterial("MarsBoulderScatter", BasaltSunlit, 0.05f);

            Vector3 landing = planet.StartingAreaCenter;
            float flatClear = Mathf.Max(planet.Config.LandingFlatRadius + 16f, 42f);

            int attempts = (PebbleTarget + MediumTarget + BoulderTarget) * 18;
            int placedPebbles = 0;
            int placedMedium = 0;
            int placedBoulders = 0;
            var occupied = new List<Vector3>(256);

            for (int i = 0; i < attempts; i++)
            {
                float lx = (float)rng.NextDouble() * mapW;
                float lz = (float)rng.NextDouble() * mapH;
                var local = new Vector3(lx, 0f, lz);
                Vector3 world = planet.transform.TransformPoint(local);

                if (!IsPlacementAllowed(planet, world, landing, flatClear, occupied, out float minSpacing))
                    continue;

                float y = planet.SampleGroundY(world);
                world.y = y;
                local = planet.transform.InverseTransformPoint(world);

                float distLanding = Vector3.Distance(new Vector3(world.x, 0f, world.z),
                    new Vector3(landing.x, 0f, landing.z));
                float edgeBias = Mathf.Clamp01((distLanding - flatClear * 0.5f) / (mapW * 0.35f));
                float slope = SampleLocalSlope(planet, world, 1.8f);

                int tierRoll = rng.Next(100);
                if (placedBoulders < BoulderTarget && (tierRoll < 4 + edgeBias * 8 || (slope > 2.5f && tierRoll < 18)))
                {
                    TryAddRock(boulderCombines, boulderProto, local, rng, 1.2f, 2.8f, minSpacing, ref placedBoulders,
                        occupied, world);
                    FlushIfFull(root, boulderCombines, boulderMat, "Boulders", ref placedBoulders, keepCount: false);
                }
                else if (placedMedium < MediumTarget && tierRoll < 35 + edgeBias * 25)
                {
                    TryAddRock(mediumCombines, mediumProto, local, rng, 0.45f, 1.15f, minSpacing * 0.85f,
                        ref placedMedium, occupied, world);
                    FlushIfFull(root, mediumCombines, mediumMat, "Rocks", ref placedMedium, keepCount: false);
                }
                else if (placedPebbles < PebbleTarget && tierRoll < 92)
                {
                    float pebbleScale = 0.12f + (float)rng.NextDouble() * 0.35f;
                    int cluster = rng.Next(2, 6);
                    for (int c = 0; c < cluster && placedPebbles < PebbleTarget; c++)
                    {
                        var offset = new Vector3(
                            ((float)rng.NextDouble() - 0.5f) * 1.4f,
                            0f,
                            ((float)rng.NextDouble() - 0.5f) * 1.4f);
                        var loc = local + offset;
                        var w = planet.transform.TransformPoint(loc);
                        w.y = planet.SampleGroundY(w);
                        if (Vector3.Distance(new Vector3(w.x, 0f, w.z), new Vector3(landing.x, 0f, landing.z)) < flatClear)
                            continue;
                        loc = planet.transform.InverseTransformPoint(w);
                        TryAddRock(pebbleCombines, pebbleProto, loc, rng, pebbleScale * 0.8f, pebbleScale * 1.2f,
                            minSpacing * 0.35f, ref placedPebbles, occupied, w);
                    }

                    FlushIfFull(root, pebbleCombines, pebbleMat, "Pebbles", ref placedPebbles, keepCount: false);
                }
            }

            FlushChunk(root, pebbleCombines, pebbleMat, "Pebbles");
            FlushChunk(root, mediumCombines, mediumMat, "Rocks");
            FlushChunk(root, boulderCombines, boulderMat, "Boulders");

            Debug.Log(
                $"[MartianSurfaceRockScatter] pebbles={placedPebbles} medium={placedMedium} boulders={placedBoulders} seed={seed}");
        }

        static bool IsPlacementAllowed(PlanetGenerator planet, Vector3 world, Vector3 landing, float flatClear,
            List<Vector3> occupied, out float minSpacing)
        {
            minSpacing = 0.55f;
            float xzDist = Vector3.Distance(new Vector3(world.x, 0f, world.z), new Vector3(landing.x, 0f, landing.z));
            if (xzDist < flatClear) return false;

            if (StarshipCommandPostMesh.LandingPadHeightAt(world, out _))
            {
                if (xzDist < flatClear * 0.85f) return false;
            }

            var cell = ColonyTileGrid.WorldToCell(world);
            if (IsBlockedGameplayCell(cell)) return false;

            foreach (var b in BaseBuilding.ActiveBuildings)
            {
                if (b == null) continue;
                float d = Vector3.Distance(new Vector3(world.x, 0f, world.z),
                    new Vector3(b.transform.position.x, 0f, b.transform.position.z));
                float pad = ColonyTileGrid.TileSize * 1.15f;
                if (d < pad) return false;
            }

            foreach (var gs in Object.FindObjectsByType<GatherableSupply>(FindObjectsInactive.Exclude))
            {
                if (gs == null) continue;
                float d = Vector3.Distance(new Vector3(world.x, 0f, world.z),
                    new Vector3(gs.transform.position.x, 0f, gs.transform.position.z));
                if (d < 2.2f) return false;
            }

            minSpacing = xzDist < flatClear * 1.8f ? 1.2f : 0.55f;
            foreach (var p in occupied)
            {
                if (Vector3.Distance(p, world) < minSpacing) return false;
            }

            return true;
        }

        static bool IsBlockedGameplayCell(Vector2Int cell)
        {
            if (!MainGameController.IsActive) return false;
            var ctrl = MainGameController.Instance;
            if (ctrl?.Colony?.Board == null) return false;

            if (LandingSiteResourceLayout.ActiveLandingCell != default)
            {
                if (cell == LandingSiteResourceLayout.ActiveLandingCell) return true;
                if (ColonyTileGrid.HexDistance(cell, LandingSiteResourceLayout.ActiveLandingCell) <= 1)
                    return true;
            }

            int n = ctrl.Colony.Board.Tiles.Count;
            for (int i = 0; i < n; i++)
            {
                if (!ctrl.TryGetCell(i, out Vector2Int c) || c != cell) continue;
                var tile = ctrl.Colony.Board.Tiles[i];
                if (tile.Building != MainGameBuildingId.None) return true;
                foreach (var site in ctrl.Colony.Board.Sites)
                {
                    if (site != null && site.Tile == i) return true;
                }

                return false;
            }

            return false;
        }

        static float SampleLocalSlope(PlanetGenerator planet, Vector3 world, float radius)
        {
            float y0 = planet.SampleGroundY(world);
            float y1 = planet.SampleGroundY(world + new Vector3(radius, 0f, 0f));
            float y2 = planet.SampleGroundY(world + new Vector3(-radius, 0f, 0f));
            float y3 = planet.SampleGroundY(world + new Vector3(0f, 0f, radius));
            float y4 = planet.SampleGroundY(world + new Vector3(0f, 0f, -radius));
            return Mathf.Max(Mathf.Abs(y1 - y0), Mathf.Abs(y2 - y0), Mathf.Abs(y3 - y0), Mathf.Abs(y4 - y0));
        }

        static void TryAddRock(List<CombineInstance> list, Mesh proto, Vector3 localPos, System.Random rng,
            float scaleMin, float scaleMax, float minSpacing, ref int placed, List<Vector3> occupied, Vector3 world)
        {
            float s = scaleMin + (float)rng.NextDouble() * (scaleMax - scaleMin);
            float yaw = (float)rng.NextDouble() * 360f;
            float pitch = ((float)rng.NextDouble() - 0.5f) * 18f;
            float roll = ((float)rng.NextDouble() - 0.5f) * 22f;
            var rot = Quaternion.Euler(pitch, yaw, roll);
            var scale = Vector3.one * s * (0.85f + (float)rng.NextDouble() * 0.35f);
            list.Add(new CombineInstance
            {
                mesh = proto,
                transform = Matrix4x4.TRS(localPos, rot, scale)
            });
            occupied.Add(world);
            placed++;
        }

        static void FlushIfFull(Transform root, List<CombineInstance> combines, Material mat, string label,
            ref int placed, bool keepCount)
        {
            if (combines.Count < MaxCombinesPerMesh) return;
            FlushChunk(root, combines, mat, label);
            if (!keepCount) placed = combines.Count > 0 ? placed : placed;
        }

        static void FlushChunk(Transform root, List<CombineInstance> combines, Material mat, string label)
        {
            if (combines == null || combines.Count == 0) return;
            var merged = new Mesh { name = $"Mars{label}Chunk" };
            merged.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            merged.CombineMeshes(combines.ToArray(), true, true);
            merged.RecalculateBounds();

            var go = new GameObject($"Mars {label} Chunk");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = merged;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;
            combines.Clear();
        }

        static int BuildPrototypeMeshes(int seed, out Mesh pebble, out Mesh medium, out Mesh boulder)
        {
            pebble = MakeRockMesh(seed ^ 0x11, subdiv: 2, radius: 0.35f, noise: 0.22f);
            medium = MakeRockMesh(seed ^ 0x22, subdiv: 3, radius: 0.55f, noise: 0.38f);
            boulder = MakeRockMesh(seed ^ 0x33, subdiv: 3, radius: 0.9f, noise: 0.55f);
            return 3;
        }

        static Mesh MakeRockMesh(int seed, int subdiv, float radius, float noise)
        {
            Mesh m = ProceduralMeshUtils.GenerateIcoSphere(subdiv, radius);
            ProceduralMeshUtils.ApplyNoise(m, 2.8f, noise, seed, flattenBottom: true);
            return m;
        }

        static Material MakeRockMaterial(string name, Color baseColor, float smoothness)
        {
            var mat = TTShader.CreateLit(name);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            else if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            return mat;
        }

        static int StableHash(string s)
        {
            if (string.IsNullOrEmpty(s)) return 42;
            unchecked
            {
                int h = 23;
                for (int i = 0; i < s.Length; i++)
                    h = h * 31 + s[i];
                return h == 0 ? 42 : h;
            }
        }
    }
}