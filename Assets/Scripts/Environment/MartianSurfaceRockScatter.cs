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
    /// Combined static chunks for low draw-call cost (visual only, no colliders).
    /// </summary>
    public static class MartianSurfaceRockScatter
    {
        public const string RootName = "Mars Surface Rocks";
        const int MaxCombinesPerMesh = 420;
        const int PebbleTarget = 3200;
        const int MediumTarget = 720;
        const int BoulderTarget = 110;
        const float WrapMargin = 24f;

        static readonly Color BasaltSunlit = new(0.38f, 0.32f, 0.30f);
        static readonly Color RegolithDust = new(0.58f, 0.36f, 0.26f);
        static readonly Color OchrePebble = new(0.52f, 0.34f, 0.24f);

        sealed class PlacementContext
        {
            public PlanetGenerator Planet;
            public Vector3 Landing;
            public float FlatClear;
            public float MapW;
            public float MapH;
            public readonly List<Vector2> OccupiedXz = new(4096);
            public readonly List<Vector2> BuildingXz = new(64);
            public readonly List<Vector2> SupplyXz = new(128);
        }

        public static void Rebuild(PlanetGenerator planet)
        {
            if (planet == null) return;
            DestroyWrapScatterOnTerrainGhosts(planet.transform);
            var existing = planet.transform.Find(RootName);
            if (existing != null)
            {
                existing.gameObject.name = RootName + " PendingDestroy";
                Object.Destroy(existing.gameObject);
            }
            EnsureBuilt(planet);
            if (Application.isPlaying)
                planet.EnsureWrapStreaming();
        }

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

            var ctx = BuildPlacementContext(planet, mapW, mapH);

            var pebbleCombines = new List<CombineInstance>(MaxCombinesPerMesh);
            var mediumCombines = new List<CombineInstance>(MaxCombinesPerMesh);
            var boulderCombines = new List<CombineInstance>(MaxCombinesPerMesh);
            BuildPrototypeMeshes(seed, out Mesh pebbleProto, out Mesh mediumProto, out Mesh boulderProto);

            Material pebbleMat = MakeRockMaterial("MarsPebbleScatter", OchrePebble, 0.06f);
            Material mediumMat = MakeRockMaterial("MarsRockScatter", RegolithDust, 0.04f);
            Material boulderMat = MakeRockMaterial("MarsBoulderScatter", BasaltSunlit, 0.05f);

            int attempts = (PebbleTarget + MediumTarget + BoulderTarget) * 10;
            int placedPebbles = 0;
            int placedMedium = 0;
            int placedBoulders = 0;

            for (int i = 0; i < attempts; i++)
            {
                if (placedPebbles >= PebbleTarget && placedMedium >= MediumTarget && placedBoulders >= BoulderTarget)
                    break;

                float lx = (float)rng.NextDouble() * mapW;
                float lz = (float)rng.NextDouble() * mapH;
                var local = new Vector3(lx, 0f, lz);
                Vector3 world = planet.transform.TransformPoint(local);

                if (!IsPlacementAllowed(ctx, world, out float minSpacing))
                    continue;

                world.y = planet.SampleGroundY(world);
                local = planet.transform.InverseTransformPoint(world);

                float distLanding = XzDistance(world, ctx.Landing);
                float edgeBias = Mathf.Clamp01((distLanding - ctx.FlatClear * 0.5f) / (mapW * 0.35f));
                float slope = SampleLocalSlope(planet, world, 1.8f);

                int tierRoll = rng.Next(100);
                if (placedBoulders < BoulderTarget && (tierRoll < 4 + edgeBias * 8 || (slope > 2.5f && tierRoll < 18)))
                {
                    TryAddRock(ctx, boulderCombines, boulderProto, local, rng, 1.2f, 2.8f, minSpacing,
                        ref placedBoulders, world);
                    FlushIfFull(root.transform, boulderCombines, boulderMat, "Boulders");
                }
                else if (placedMedium < MediumTarget && tierRoll < 35 + edgeBias * 25)
                {
                    TryAddRock(ctx, mediumCombines, mediumProto, local, rng, 0.45f, 1.15f, minSpacing * 0.85f,
                        ref placedMedium, world);
                    FlushIfFull(root.transform, mediumCombines, mediumMat, "Rocks");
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
                        var clusterWorld = planet.transform.TransformPoint(loc);
                        if (!IsPlacementAllowed(ctx, clusterWorld, out float clusterSpacing))
                            continue;
                        clusterWorld.y = planet.SampleGroundY(clusterWorld);
                        loc = planet.transform.InverseTransformPoint(clusterWorld);
                        TryAddRock(ctx, pebbleCombines, pebbleProto, loc, rng, pebbleScale * 0.8f, pebbleScale * 1.2f,
                            Mathf.Min(minSpacing, clusterSpacing) * 0.35f, ref placedPebbles, clusterWorld);
                    }

                    FlushIfFull(root.transform, pebbleCombines, pebbleMat, "Pebbles");
                }
            }

            FlushChunk(root.transform, pebbleCombines, pebbleMat, "Pebbles");
            FlushChunk(root.transform, mediumCombines, mediumMat, "Rocks");
            FlushChunk(root.transform, boulderCombines, boulderMat, "Boulders");
            AttachEdgeChunksToTerrainGhosts(planet, root.transform, mapW, mapH);

            Debug.Log(
                $"[MartianSurfaceRockScatter] pebbles={placedPebbles} medium={placedMedium} boulders={placedBoulders} seed={seed}");
        }

        static PlacementContext BuildPlacementContext(PlanetGenerator planet, float mapW, float mapH)
        {
            var ctx = new PlacementContext
            {
                Planet = planet,
                Landing = planet.StartingAreaCenter,
                FlatClear = Mathf.Max(planet.Config.LandingFlatRadius + 16f, 42f),
                MapW = mapW,
                MapH = mapH
            };

            foreach (var b in BaseBuilding.ActiveBuildings)
            {
                if (b == null) continue;
                ctx.BuildingXz.Add(new Vector2(b.transform.position.x, b.transform.position.z));
            }

            foreach (var gs in Object.FindObjectsByType<GatherableSupply>(FindObjectsInactive.Exclude))
            {
                if (gs == null) continue;
                ctx.SupplyXz.Add(new Vector2(gs.transform.position.x, gs.transform.position.z));
            }

            return ctx;
        }

        static bool IsPlacementAllowed(PlacementContext ctx, Vector3 world, out float minSpacing)
        {
            minSpacing = 0.55f;
            float xzDist = XzDistance(world, ctx.Landing);
            if (xzDist < ctx.FlatClear) return false;

            if (StarshipCommandPostMesh.LandingPadHeightAt(world, out _) && xzDist < ctx.FlatClear * 0.85f)
                return false;

            var cell = ColonyTileGrid.WorldToCell(world);
            if (IsBlockedGameplayCell(cell)) return false;

            float buildingPad = ColonyTileGrid.TileSize * 1.15f;
            foreach (var b in ctx.BuildingXz)
            {
                if (Vector2.Distance(new Vector2(world.x, world.z), b) < buildingPad) return false;
            }

            foreach (var s in ctx.SupplyXz)
            {
                if (Vector2.Distance(new Vector2(world.x, world.z), s) < 2.2f) return false;
            }

            minSpacing = xzDist < ctx.FlatClear * 1.8f ? 1.2f : 0.55f;
            var xz = new Vector2(world.x, world.z);
            foreach (var p in ctx.OccupiedXz)
            {
                if (Vector2.Distance(p, xz) < minSpacing) return false;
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

        static void TryAddRock(PlacementContext ctx, List<CombineInstance> list, Mesh proto, Vector3 localPos,
            System.Random rng, float scaleMin, float scaleMax, float minSpacing, ref int placed, Vector3 world)
        {
            var xz = new Vector2(world.x, world.z);
            foreach (var p in ctx.OccupiedXz)
            {
                if (Vector2.Distance(p, xz) < minSpacing) return;
            }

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
            ctx.OccupiedXz.Add(xz);
            placed++;
        }

        static void FlushIfFull(Transform root, List<CombineInstance> combines, Material mat, string label)
        {
            if (combines.Count < MaxCombinesPerMesh) return;
            FlushChunk(root, combines, mat, label);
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

        static void AttachEdgeChunksToTerrainGhosts(PlanetGenerator planet, Transform root, float mapW, float mapH)
        {
            if (root == null || planet == null) return;
            var originals = new List<Transform>();
            for (int i = 0; i < root.childCount; i++)
                originals.Add(root.GetChild(i));

            foreach (var chunk in originals)
            {
                if (chunk == null) continue;
                if (!chunk.TryGetComponent<MeshRenderer>(out var srcMr) || srcMr.sharedMaterial == null) continue;
                var bounds = srcMr.bounds;
                Vector3 localCenter = planet.transform.InverseTransformPoint(bounds.center);
                float minX = localCenter.x - bounds.extents.x;
                float maxX = localCenter.x + bounds.extents.x;
                float minZ = localCenter.z - bounds.extents.z;
                float maxZ = localCenter.z + bounds.extents.z;

                for (int gx = -1; gx <= 1; gx++)
                {
                    for (int gz = -1; gz <= 1; gz++)
                    {
                        if (gx == 0 && gz == 0) continue;
                        bool xNeeded = gx == 0
                            || (gx == -1 && maxX > mapW - WrapMargin)
                            || (gx == 1 && minX < WrapMargin);
                        bool zNeeded = gz == 0
                            || (gz == -1 && maxZ > mapH - WrapMargin)
                            || (gz == 1 && minZ < WrapMargin);
                        if (!xNeeded || !zNeeded) continue;

                        Transform ghost = FindTerrainGhost(planet.transform, gx, gz);
                        if (ghost == null) continue;

                        var dup = Object.Instantiate(chunk.gameObject, ghost, false);
                        dup.name = chunk.name + " (wrap)";
                        dup.transform.localPosition = chunk.localPosition;
                        dup.transform.localRotation = chunk.localRotation;
                        dup.transform.localScale = chunk.localScale;
                        if (dup.TryGetComponent<MeshRenderer>(out var mr))
                            mr.enabled = false;
                    }
                }
            }
        }

        static void DestroyWrapScatterOnTerrainGhosts(Transform planet)
        {
            for (int i = 0; i < planet.childCount; i++)
            {
                Transform ghost = planet.GetChild(i);
                if (ghost == null || !ghost.name.StartsWith("Terrain Ghost", System.StringComparison.Ordinal))
                    continue;
                for (int c = ghost.childCount - 1; c >= 0; c--)
                {
                    Transform child = ghost.GetChild(c);
                    if (child == null || !child.name.StartsWith("Mars ", System.StringComparison.Ordinal))
                        continue;
                    Object.Destroy(child.gameObject);
                }
            }
        }

        static Transform FindTerrainGhost(Transform planet, int gx, int gz)
        {
            for (int i = 0; i < planet.childCount; i++)
            {
                Transform child = planet.GetChild(i);
                if (child == null || !child.name.StartsWith("Terrain Ghost", System.StringComparison.Ordinal))
                    continue;
                if (TryParseGhostTile(child.name, out int x, out int z) && x == gx && z == gz)
                    return child;
            }

            return null;
        }

        static bool TryParseGhostTile(string name, out int x, out int z)
        {
            x = 0;
            z = 0;
            int open = name.IndexOf('(');
            int comma = name.IndexOf(',', open + 1);
            int close = name.IndexOf(')', comma + 1);
            if (open < 0 || comma < 0 || close < 0) return false;
            return int.TryParse(name.Substring(open + 1, comma - open - 1), out x)
                && int.TryParse(name.Substring(comma + 1, close - comma - 1), out z);
        }

        static void BuildPrototypeMeshes(int seed, out Mesh pebble, out Mesh medium, out Mesh boulder)
        {
            pebble = MakeRockMesh(seed ^ 0x11, subdiv: 2, radius: 0.35f, noise: 0.22f);
            medium = MakeRockMesh(seed ^ 0x22, subdiv: 3, radius: 0.55f, noise: 0.38f);
            boulder = MakeRockMesh(seed ^ 0x33, subdiv: 3, radius: 0.9f, noise: 0.55f);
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
            if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", baseColor);
            else if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            else if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            return mat;
        }

        static float XzDistance(Vector3 a, Vector3 b) =>
            Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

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