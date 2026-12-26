using System;
using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using GameDevTV.RTS.Utilities;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Procedural 3D Organic Residential &amp; Civic Districts that grow around the active camp perimeter
    /// as SettlementPopulation and CivicDistricts climb, evolving across MarsEra I-V.
    /// Cosmetic only: no colliders, zero gameplay interference, deterministic per-sector layout,
    /// rebuilt only when (ActiveCampIndex, visualDistrictCount, densityTier, CurrentEra, homeCell) changes.
    /// </summary>
    public static class MainGameOrganicDistrictVisuals
    {
        public const int MaxVisualClusters = 32;
        const float CheckEvery = 0.75f;
        const float MinBuildingClearance = 13.5f;
        const float MinClusterSpacing = 13.0f;
        const float BaseInnerRadius = 56.0f;
        struct DistrictFootprint { public Vector2 XZ; public float ClearRadius; public float TopY; }
        static readonly List<DistrictFootprint> activeFootprints = new(32);

        /// <summary>HGW-364: Keeps the main camera from clipping inside horizon arcology spires when zoomed/panned in late Ages.</summary>
        public static void ClampCameraOutOfDistricts(ref Vector3 camPos)
        {
            if (activeFootprints.Count == 0) return;
            for (int i = 0; i < activeFootprints.Count; i++)
            {
                var fp = activeFootprints[i];
                float dx = camPos.x - fp.XZ.x;
                float dz = camPos.z - fp.XZ.y;
                float dSq = dx * dx + dz * dz;
                if (dSq < fp.ClearRadius * fp.ClearRadius && camPos.y < fp.TopY)
                    camPos.y = fp.TopY;
            }
        }

        static GameObject root;
        static int lastSignature = int.MinValue;
        static float nextCheck;
        static float night01 = 0.25f;
        static readonly List<Light> districtLights = new();

        // Shared procedural meshes (built once, reused across all clusters)
        static Mesh boxMesh;
        static Mesh cylMesh;
        static Mesh horizBarrelMesh;
        static Mesh domeMesh;
        static Mesh domeRibsMesh;
        static Mesh octaPadMesh;
        static Mesh treeCanopyMesh;

        // Shared HDRP PBR materials (built once via TTShader.CreateLit)
        static Material padMat;
        static Material bermMat;
        static Material hullMat;
        static Material steelMat;
        static Material copperMat;
        static Material glassMat;
        static Material windowMat;
        static Material civicStoneMat;
        static Material parkGrassMat;
        static Material foliageMat;
        static Material trunkMat;

        static readonly Color WarmWindowBase = new Color(1.00f, 0.80f, 0.44f, 1f);
        static readonly Color WarmWindowEmissive = new Color(1.00f, 0.68f, 0.24f, 1f);
        static readonly Color WarmLightColor = new Color(1.00f, 0.74f, 0.36f, 1f);

        public static int ActiveClusterCount { get; private set; }

        /// <summary>Maps a founded sector's population and CivicDistricts to the number of 3D perimeter clusters.</summary>
        public static int ComputeVisualDistrictCount(MainGamePlanetSector sector)
        {
            if (sector == null || !sector.Founded) return 0;
            // HGW-359: once district plots are initialized, the perimeter shows exactly the districts opened for this camp.
            if (sector.DistrictPlotsSaved)
                return Mathf.Clamp(sector.OpenedDistricts, 0, MaxVisualClusters);
            return LegacyVisualDistrictCount(sector);
        }

        /// <summary>Pre-HGW-359 passive visual count (population / CivicDistricts driven).</summary>
        public static int LegacyVisualDistrictCount(MainGamePlanetSector sector)
        {
            if (sector == null || !sector.Founded) return 0;
            if (sector.CivicDistricts >= 1)
                return Mathf.Clamp(sector.CivicDistricts, 1, MaxVisualClusters);
            if (sector.SettlementPopulation >= 300) return 2;
            if (sector.SettlementPopulation >= 100) return 1;
            return 0;
        }

        /// <summary>0 = starter outpost, 1 = mature neighborhood, 2 = dense metropolitan cluster.</summary>
        public static int ComputeDensityTier(MainGamePlanetSector sector)
        {
            if (sector == null || !sector.Founded) return 0;
            if (sector.CivicDistricts >= 20 || sector.SettlementPopulation >= 50_000) return 2;
            if (sector.CivicDistricts >= 6 || sector.SettlementPopulation >= 5_000) return 1;
            return 0;
        }

        /// <summary>Called from MainGameController.LateUpdate; cheap check every 0.75s.</summary>
        public static void Tick()
        {
            if (!MainGameController.IsActive)
            {
                if (root != null) Clear();
                return;
            }
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + CheckEvery;
            RebuildIfNeeded(force: false);
        }

        /// <summary>Force an immediate rebuild (e.g., after camp switch or verification hook).</summary>
        public static void RebuildNow()
        {
            nextCheck = Time.unscaledTime + CheckEvery;
            RebuildIfNeeded(force: true);
        }

        public static void Clear()
        {
            districtLights.Clear();
            if (root != null)
            {
                if (Application.isPlaying) Object.Destroy(root);
                else Object.DestroyImmediate(root);
            }
            root = null;
            lastSignature = int.MinValue;
            ActiveClusterCount = 0;
            activeFootprints.Clear();
        }

        /// <summary>Called from MainGameDayNight so perimeter windows and warm street glow respond to dusk/night.</summary>
        public static void SetNightBrightness(float nightFactor01)
        {
            night01 = Mathf.Clamp01(nightFactor01);
            ApplyNightGlow();
        }

        static void ApplyNightGlow()
        {
            if (windowMat != null && windowMat.HasProperty("_EmissiveColor"))
            {
                float mul = Mathf.Lerp(1.35f, 3.60f, night01);
                windowMat.SetColor("_EmissiveColor", WarmWindowEmissive * mul);
            }
            float lightI = Mathf.Lerp(0.45f, 2.20f, night01);
            for (int i = 0; i < districtLights.Count; i++)
            {
                var l = districtLights[i];
                if (l == null) continue;
                l.intensity = lightI;
                l.enabled = lightI > 0.05f;
            }
        }

        static void RebuildIfNeeded(bool force)
        {
            var ctrl = MainGameController.Instance;
            var colony = ctrl != null ? ctrl.Colony : null;
            if (ctrl == null || colony == null || colony.PlanetSectors == null || colony.PlanetSectors.Count == 0)
            {
                if (root != null) Clear();
                return;
            }

            int campIdx = Mathf.Clamp(colony.ActiveCampIndex, 0, colony.PlanetSectors.Count - 1);
            var sector = colony.PlanetSectors[campIdx];
            int count = ComputeVisualDistrictCount(sector);
            int density = ComputeDensityTier(sector);
            MarsEra era = colony.CurrentEra;
            Vector2Int homeCell = ctrl.ResolveHomeCell();

            int sig = 17;
            sig = sig * 31 + campIdx;
            sig = sig * 31 + count;
            sig = sig * 31 + density;
            sig = sig * 31 + (int)era;
            sig = sig * 31 + homeCell.x * 73856093 ^ homeCell.y * 19349663;

            if (!force && sig == lastSignature && (count == 0 || root != null))
                return;

            lastSignature = sig;
            Rebuild(campIdx, count, density, era, homeCell);
        }

        static void Rebuild(int sectorIndex, int clusterCount, int densityTier, MarsEra era, Vector2Int homeCell)
        {
            districtLights.Clear();
            if (root != null)
            {
                if (Application.isPlaying) Object.Destroy(root);
                else Object.DestroyImmediate(root);
                root = null;
            }
            ActiveClusterCount = 0;
            activeFootprints.Clear();

            if (clusterCount <= 0) return;

            EnsureMeshes();
            EnsureMaterials();
            ApplyNightGlow();

            Vector3 homeWorld = ColonyTileGrid.CellToWorldOnGround(homeCell);

            // Determine safe outer patch radius from PlanetGenerator (fallback 105m).
            float maxPatchRadius = 105f;
            var planet = PlanetGenerator.Instance;
            if (planet != null && planet.TryGetPatchWorldSize(out float mapW, out float mapH))
                maxPatchRadius = Mathf.Clamp(Mathf.Min(mapW, mapH) * 0.43f, 58f, 125f);

            // Gather active player buildings so perimeter districts never clip any structure.
            var buildingPositions = new List<Vector3>(32);
            float maxPlayerDist = 18f;
            foreach (var b in BaseBuilding.ActiveBuildings)
            {
                if (b == null) continue;
                Vector3 p = b.transform.position;
                buildingPositions.Add(p);
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(homeWorld.x, homeWorld.z));
                if (d < maxPatchRadius - 24f && d > maxPlayerDist)
                    maxPlayerDist = d;
            }

            float innerRadius = Mathf.Clamp(Mathf.Max(BaseInnerRadius, maxPlayerDist + 24f), 52f, maxPatchRadius - 18f);
            float ringSpan = Mathf.Max(14f, (maxPatchRadius - innerRadius) / 3f);

            root = new GameObject("MainGameOrganicDistricts");
            var placedCenters = new List<Vector2>(clusterCount);

            // Ring capacities: Ring 0 = 10, Ring 1 = 12, Ring 2 = 10 (total 32)
            for (int i = 0; i < clusterCount; i++)
            {
                int ring = i < 10 ? 0 : (i < 22 ? 1 : 2);
                int slotInRing = ring == 0 ? i : (ring == 1 ? i - 10 : i - 22);
                int ringCap = ring == 0 ? 10 : (ring == 1 ? 12 : 10);

                uint seed = HashSeed(sectorIndex, i);
                float baseAngle = (slotInRing / (float)ringCap) * Mathf.PI * 2f + ring * 0.31f + (sectorIndex * 0.47f);
                float angleJitter = (NextFloat01(ref seed) - 0.5f) * (Mathf.PI * 2f / ringCap) * 0.48f;
                float radiusBase = innerRadius + ring * ringSpan + NextFloat01(ref seed) * (ringSpan * 0.55f);
                radiusBase = Mathf.Min(radiusBase, maxPatchRadius - 6f);

                bool foundSpot = false;
                Vector2 chosenXZ = Vector2.zero;
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    float ang = baseAngle + angleJitter + attempt * 0.24f;
                    float rad = Mathf.Min(maxPatchRadius - 5f, radiusBase + (attempt >= 4 ? 7f : 0f));
                    Vector2 cand = new Vector2(homeWorld.x + Mathf.Cos(ang) * rad, homeWorld.z + Mathf.Sin(ang) * rad);

                    if (!IsSpotClear(cand, homeWorld, buildingPositions, placedCenters))
                        continue;

                    chosenXZ = cand;
                    foundSpot = true;
                    break;
                }

                if (!foundSpot) continue;
                placedCenters.Add(chosenXZ);

                float yaw = Mathf.Atan2(homeWorld.x - chosenXZ.x, homeWorld.z - chosenXZ.y) * Mathf.Rad2Deg
                          + (NextFloat01(ref seed) - 0.5f) * 32f;

                var clusterGo = new GameObject($"District_{sectorIndex}_{i}_Age{(int)era + 1}");
                clusterGo.transform.SetParent(root.transform, false);
                BuildCluster(clusterGo.transform, chosenXZ, yaw, era, densityTier, i, ref seed, addLight: ActiveClusterCount < 8);
                float groundY = ColonyTileGrid.SampleTerrainY(new Vector3(chosenXZ.x, 0f, chosenXZ.y));
                float maxH = era >= MarsEra.LivingWorld ? 20f : era >= MarsEra.GreenFrontier ? 16f : 12f;
                activeFootprints.Add(new DistrictFootprint { XZ = chosenXZ, ClearRadius = 9.5f, TopY = groundY + maxH + 3f });
                ActiveClusterCount++;
            }
        }

        /// <summary>
        /// HGW-359: deterministic perimeter plot centers (slot i is where district cluster i is built), so openable
        /// district plot markers line up with the era districts that appear once the player opens them.
        /// </summary>
        public static bool TryGetPlotLayout(MainGameColony colony, out List<Vector2> centers)
        {
            centers = new List<Vector2>(MaxVisualClusters);
            var ctrl = MainGameController.Instance;
            if (ctrl == null || colony == null || colony.PlanetSectors == null || colony.PlanetSectors.Count == 0) return false;
            int sectorIndex = Mathf.Clamp(colony.ActiveCampIndex, 0, colony.PlanetSectors.Count - 1);
            Vector3 homeWorld = ColonyTileGrid.CellToWorldOnGround(ctrl.ResolveHomeCell());

            float maxPatchRadius = 105f;
            var planet = PlanetGenerator.Instance;
            if (planet != null && planet.TryGetPatchWorldSize(out float mapW, out float mapH))
                maxPatchRadius = Mathf.Clamp(Mathf.Min(mapW, mapH) * 0.43f, 58f, 125f);

            var buildingPositions = new List<Vector3>(32);
            float maxPlayerDist = 18f;
            foreach (var b in BaseBuilding.ActiveBuildings)
            {
                if (b == null) continue;
                Vector3 bp = b.transform.position;
                buildingPositions.Add(bp);
                float d = Vector2.Distance(new Vector2(bp.x, bp.z), new Vector2(homeWorld.x, homeWorld.z));
                if (d < maxPatchRadius - 24f && d > maxPlayerDist)
                    maxPlayerDist = d;
            }
            float innerRadius = Mathf.Clamp(Mathf.Max(BaseInnerRadius, maxPlayerDist + 24f), 52f, maxPatchRadius - 18f);
            float ringSpan = Mathf.Max(14f, (maxPatchRadius - innerRadius) / 3f);

            for (int i = 0; i < MaxVisualClusters; i++)
            {
                int ring = i < 10 ? 0 : (i < 22 ? 1 : 2);
                int slotInRing = ring == 0 ? i : (ring == 1 ? i - 10 : i - 22);
                int ringCap = ring == 0 ? 10 : (ring == 1 ? 12 : 10);
                uint seed = HashSeed(sectorIndex, i);
                float baseAngle = (slotInRing / (float)ringCap) * Mathf.PI * 2f + ring * 0.31f + (sectorIndex * 0.47f);
                float angleJitter = (NextFloat01(ref seed) - 0.5f) * (Mathf.PI * 2f / ringCap) * 0.48f;
                float radiusBase = innerRadius + ring * ringSpan + NextFloat01(ref seed) * (ringSpan * 0.55f);
                radiusBase = Mathf.Min(radiusBase, maxPatchRadius - 6f);

                Vector2 chosen = Vector2.zero;
                bool found = false;
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    float ang = baseAngle + angleJitter + attempt * 0.24f;
                    float rad = Mathf.Min(maxPatchRadius - 5f, radiusBase + (attempt >= 4 ? 7f : 0f));
                    Vector2 cand = new Vector2(homeWorld.x + Mathf.Cos(ang) * rad, homeWorld.z + Mathf.Sin(ang) * rad);
                    if (!IsSpotClear(cand, homeWorld, buildingPositions, centers)) continue;
                    chosen = cand;
                    found = true;
                    break;
                }
                if (!found)
                {
                    float ang = baseAngle + angleJitter;
                    chosen = new Vector2(homeWorld.x + Mathf.Cos(ang) * radiusBase, homeWorld.z + Mathf.Sin(ang) * radiusBase);
                }
                centers.Add(chosen);
            }
            return true;
        }

        static bool IsSpotClear(Vector2 cand, Vector3 homeWorld, List<Vector3> buildings, List<Vector2> placed)
        {
            if (Vector2.Distance(cand, new Vector2(homeWorld.x, homeWorld.z)) < 30f)
                return false;

            for (int i = 0; i < buildings.Count; i++)
            {
                Vector3 b = buildings[i];
                float dx = cand.x - b.x;
                float dz = cand.y - b.z;
                if (dx * dx + dz * dz < MinBuildingClearance * MinBuildingClearance)
                    return false;
            }

            for (int i = 0; i < placed.Count; i++)
            {
                if (Vector2.SqrMagnitude(cand - placed[i]) < MinClusterSpacing * MinClusterSpacing)
                    return false;
            }
            return true;
        }

        static void SampleFootprintTerrain(Vector2 centerXZ, float radius, out float maxY, out float minY)
        {
            float cY = ColonyTileGrid.SampleTerrainY(new Vector3(centerXZ.x, 0f, centerXZ.y));
            if (float.IsNaN(cY)) cY = 0f;
            maxY = cY;
            minY = cY;
            for (int k = 0; k < 8; k++)
            {
                float th = k * (Mathf.PI * 0.25f);
                float sy = ColonyTileGrid.SampleTerrainY(new Vector3(centerXZ.x + Mathf.Cos(th) * radius, 0f, centerXZ.y + Mathf.Sin(th) * radius));
                if (float.IsNaN(sy)) continue;
                if (sy > maxY) maxY = sy;
                if (sy < minY) minY = sy;
            }
        }

        static void BuildCluster(Transform parent, Vector2 centerXZ, float yawDeg, MarsEra era, int densityTier, int index, ref uint seed, bool addLight)
        {
            float padRadius = era switch
            {
                MarsEra.FrontierLanding => 4.8f,
                MarsEra.IndustrialOutposts => 5.3f,
                MarsEra.AtmosphericDawn => 6.0f,
                MarsEra.GreenFrontier => 6.8f,
                _ => 7.6f
            };
            if (densityTier >= 1) padRadius += 0.7f;
            if (densityTier >= 2) padRadius += 0.6f;

            SampleFootprintTerrain(centerXZ, padRadius, out float maxY, out float minY);
            float topY = maxY + 0.14f;
            float skirtDepth = Mathf.Max(1.8f, (topY - minY) + 1.2f);

            parent.position = new Vector3(centerXZ.x, topY, centerXZ.y);
            parent.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            // Grounded regolith outer berm + leveled basalt terrace plinth (prevents any floating on slopes)
            AddPart(parent, "RegolithBerm", octaPadMesh, bermMat, new Vector3(0f, -0.10f, 0f), Quaternion.identity, new Vector3(padRadius * 1.16f, skirtDepth, padRadius * 1.16f));
            AddPart(parent, "FoundationPad", octaPadMesh, padMat, Vector3.zero, Quaternion.identity, new Vector3(padRadius, skirtDepth * 0.92f, padRadius));

            switch (era)
            {
                case MarsEra.FrontierLanding:
                case MarsEra.IndustrialOutposts:
                    BuildAge1And2Cluster(parent, era == MarsEra.IndustrialOutposts, densityTier, ref seed);
                    break;
                case MarsEra.AtmosphericDawn:
                    BuildAge3Cluster(parent, densityTier, ref seed);
                    break;
                case MarsEra.GreenFrontier:
                    BuildAge4Cluster(parent, densityTier, ref seed);
                    break;
                default:
                    BuildAge5Cluster(parent, densityTier, ref seed);
                    break;
            }

            if (addLight)
            {
                var lgo = new GameObject("DistrictWarmGlow");
                lgo.transform.SetParent(parent, false);
                lgo.transform.localPosition = new Vector3(0f, era >= MarsEra.GreenFrontier ? 5.2f : 3.4f, 0f);
                var light = lgo.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = WarmLightColor;
                light.range = era >= MarsEra.GreenFrontier ? 26f : 19f;
                light.shadows = LightShadows.None;
                light.intensity = Mathf.Lerp(0.45f, 2.20f, night01);
                districtLights.Add(light);
            }
        }

        static void BuildAge1And2Cluster(Transform parent, bool age2, int densityTier, ref uint seed)
        {
            // Central airlock junction hub
            AddPart(parent, "HubCore", cylMesh, steelMat, Vector3.zero, Quaternion.identity, new Vector3(1.8f, 1.55f, 1.8f));
            AddPart(parent, "HubCap", domeMesh, hullMat, new Vector3(0f, 1.5f, 0f), Quaternion.identity, new Vector3(0.88f, 0.45f, 0.88f));

            // Primary pressurized cylindrical hab modules
            AddHabBarrel(parent, new Vector3(-2.1f, 0f, 0.5f), 0f, 3.4f, 1.45f);
            AddHabBarrel(parent, new Vector3(1.9f, 0f, -0.7f), 90f, 3.1f, 1.38f);
            // Connector tunnels
            AddPart(parent, "AirlockA", boxMesh, steelMat, new Vector3(-1.0f, 0f, 0.25f), Quaternion.identity, new Vector3(1.4f, 0.95f, 0.75f));
            AddPart(parent, "AirlockB", boxMesh, steelMat, new Vector3(0.95f, 0f, -0.35f), Quaternion.identity, new Vector3(1.3f, 0.95f, 0.75f));

            if (age2 || densityTier >= 1)
            {
                AddHabBarrel(parent, new Vector3(0.2f, 0f, 2.3f), 90f, 2.8f, 1.30f);
                // Industrial storage tank / regolith hopper
                AddPart(parent, "Silo", cylMesh, copperMat, new Vector3(-2.2f, 0f, -2.1f), Quaternion.identity, new Vector3(1.1f, 2.4f, 1.1f));
                AddPart(parent, "SiloCap", domeMesh, steelMat, new Vector3(-2.2f, 2.35f, -2.1f), Quaternion.identity, new Vector3(0.55f, 0.35f, 0.55f));
            }

            // Comms mast + warm beacon tip
            AddPart(parent, "CommsMast", cylMesh, steelMat, new Vector3(2.4f, 0f, 2.1f), Quaternion.identity, new Vector3(0.14f, 3.8f, 0.14f));
            AddPart(parent, "BeaconTip", boxMesh, windowMat, new Vector3(2.4f, 3.8f, 2.1f), Quaternion.identity, new Vector3(0.24f, 0.24f, 0.24f));
        }

        static void AddHabBarrel(Transform parent, Vector3 localPos, float yawDeg, float length, float diameter)
        {
            var g = new GameObject("HabBarrel");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = localPos;
            g.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);

            // Hull barrel
            AddPart(g.transform, "Hull", horizBarrelMesh, hullMat, Vector3.zero, Quaternion.identity, new Vector3(diameter, diameter, length));
            // Structural gunmetal ribs
            AddPart(g.transform, "RibA", horizBarrelMesh, steelMat, new Vector3(0f, 0f, -length * 0.32f), Quaternion.identity, new Vector3(diameter * 1.07f, diameter * 1.06f, 0.22f));
            AddPart(g.transform, "RibB", horizBarrelMesh, steelMat, new Vector3(0f, 0f, length * 0.32f), Quaternion.identity, new Vector3(diameter * 1.07f, diameter * 1.06f, 0.22f));
            // Copper thermal endcaps
            AddPart(g.transform, "CapF", boxMesh, copperMat, new Vector3(0f, 0.06f, length * 0.50f), Quaternion.identity, new Vector3(diameter * 0.68f, diameter * 0.68f, 0.16f));
            AddPart(g.transform, "CapB", boxMesh, copperMat, new Vector3(0f, 0.06f, -length * 0.50f), Quaternion.identity, new Vector3(diameter * 0.68f, diameter * 0.68f, 0.16f));
            // Warm amber porthole window strips on both sides
            AddPart(g.transform, "WinL", boxMesh, windowMat, new Vector3(-diameter * 0.49f, diameter * 0.44f, 0f), Quaternion.identity, new Vector3(0.08f, 0.22f, length * 0.58f));
            AddPart(g.transform, "WinR", boxMesh, windowMat, new Vector3(diameter * 0.49f, diameter * 0.44f, 0f), Quaternion.identity, new Vector3(0.08f, 0.22f, length * 0.58f));
        }

        static void BuildAge3Cluster(Transform parent, int densityTier, ref uint seed)
        {
            // Central composite geodesic residential dome
            float domeR = 2.95f + (densityTier >= 1 ? 0.35f : 0f);
            AddPart(parent, "DomeBaseRing", cylMesh, steelMat, Vector3.zero, Quaternion.identity, new Vector3(domeR * 2.08f, 0.55f, domeR * 2.08f));
            AddPart(parent, "DomeGlowRing", cylMesh, windowMat, new Vector3(0f, 0.52f, 0f), Quaternion.identity, new Vector3(domeR * 1.98f, 0.34f, domeR * 1.98f));
            AddPart(parent, "DomeShell", domeMesh, hullMat, new Vector3(0f, 0.80f, 0f), Quaternion.identity, new Vector3(domeR, domeR * 0.82f, domeR));
            AddPart(parent, "DomeCrownGlass", domeMesh, glassMat, new Vector3(0f, 0.80f + domeR * 0.48f, 0f), Quaternion.identity, new Vector3(domeR * 0.66f, domeR * 0.44f, domeR * 0.66f));

            // Curved geodesic meridian rib cage hugging the dome surface
            AddPart(parent, "DomeRibs", domeRibsMesh, steelMat, new Vector3(0f, 0.80f, 0f),
                Quaternion.identity, new Vector3(domeR, domeR * 0.82f, domeR));

            // Flanking pressurized modules + airlock corridors
            AddHabBarrel(parent, new Vector3(domeR + 1.55f, 0f, 0.3f), 90f, 2.9f, 1.35f);
            AddPart(parent, "CorridorE", boxMesh, steelMat, new Vector3(domeR + 0.15f, 0f, 0.3f), Quaternion.identity, new Vector3(1.5f, 0.95f, 0.85f));

            if (densityTier >= 1)
            {
                // Secondary residential dome + connector
                float subR = 1.95f;
                Vector3 subPos = new Vector3(-domeR - 1.1f, 0f, -1.2f);
                AddPart(parent, "SubBase", cylMesh, steelMat, subPos, Quaternion.identity, new Vector3(subR * 2.04f, 0.45f, subR * 2.04f));
                AddPart(parent, "SubGlow", cylMesh, windowMat, subPos + new Vector3(0f, 0.42f, 0f), Quaternion.identity, new Vector3(subR * 1.92f, 0.28f, subR * 1.92f));
                AddPart(parent, "SubDome", domeMesh, hullMat, subPos + new Vector3(0f, 0.66f, 0f), Quaternion.identity, new Vector3(subR, subR * 0.80f, subR));
                AddPart(parent, "CorridorW", boxMesh, steelMat, subPos * 0.52f, Quaternion.Euler(0f, 35f, 0f), new Vector3(1.8f, 0.90f, 0.80f));
            }

            // Warm perimeter plaza bollards
            for (int b = 0; b < 4; b++)
            {
                float th = b * Mathf.PI * 0.5f + 0.4f;
                Vector3 bp = new Vector3(Mathf.Cos(th) * (domeR + 1.6f), 0f, Mathf.Sin(th) * (domeR + 1.6f));
                AddPart(parent, $"Bollard_{b}", cylMesh, windowMat, bp, Quaternion.identity, new Vector3(0.22f, 0.95f, 0.22f));
            }
        }

        static void BuildAge4Cluster(Transform parent, int densityTier, ref uint seed)
        {
            // Sunlit bio-composite terrace + interior green park bio-dome
            float domeR = 3.35f;
            AddPart(parent, "BioBase", cylMesh, civicStoneMat, new Vector3(-0.8f, 0f, 0.3f), Quaternion.identity, new Vector3(domeR * 2.06f, 0.50f, domeR * 2.06f));
            AddPart(parent, "BioParkFloor", cylMesh, parkGrassMat, new Vector3(-0.8f, 0.48f, 0.3f), Quaternion.identity, new Vector3(domeR * 1.88f, 0.14f, domeR * 1.88f));
            AddPart(parent, "BioGlowRing", cylMesh, windowMat, new Vector3(-0.8f, 0.50f, 0.3f), Quaternion.identity, new Vector3(domeR * 2.00f, 0.26f, domeR * 2.00f));
            AddPart(parent, "BioGlassDome", domeMesh, glassMat, new Vector3(-0.8f, 0.72f, 0.3f), Quaternion.identity, new Vector3(domeR, domeR * 0.85f, domeR));

            // Curved steel geodesic ribs hugging the glass bio-dome
            AddPart(parent, "BioDomeRibs", domeRibsMesh, steelMat, new Vector3(-0.8f, 0.72f, 0.3f),
                Quaternion.identity, new Vector3(domeR, domeR * 0.85f, domeR));

            // Mid-rise bio-composite residential wing with warm illuminated window bands
            float wingH = densityTier >= 2 ? 6.8f : (densityTier >= 1 ? 5.2f : 3.8f);
            AddResidentialTower(parent, new Vector3(3.2f, 0f, -1.1f), 2.8f, wingH, 2.4f, 0f);

            // Exterior green planters & young trees
            AddPart(parent, "PlanterA", boxMesh, parkGrassMat, new Vector3(1.6f, 0f, 3.0f), Quaternion.identity, new Vector3(2.8f, 0.32f, 1.4f));
            AddTree(parent, new Vector3(1.1f, 0.30f, 3.0f), 1.15f);
            AddTree(parent, new Vector3(2.2f, 0.30f, 3.0f), 0.95f);

            if (densityTier >= 1)
            {
                AddResidentialTower(parent, new Vector3(-3.3f, 0f, -2.6f), 2.2f, 4.4f, 2.1f, 25f);
            }
        }

        static void BuildAge5Cluster(Transform parent, int densityTier, ref uint seed)
        {
            // Expansive open-sky Martian civic park terrace
            AddPart(parent, "OpenSkyLawn", cylMesh, parkGrassMat, Vector3.zero, Quaternion.identity, new Vector3(12.2f, 0.16f, 12.2f));
            AddPart(parent, "CivicPlaza", cylMesh, civicStoneMat, Vector3.zero, Quaternion.identity, new Vector3(7.6f, 0.28f, 7.6f));

            // Open-sky glass civic pavilion dome
            AddPart(parent, "PavilionGlow", cylMesh, windowMat, new Vector3(-1.4f, 0.26f, 1.2f), Quaternion.identity, new Vector3(3.9f, 0.30f, 3.9f));
            AddPart(parent, "PavilionDome", domeMesh, glassMat, new Vector3(-1.4f, 0.52f, 1.2f), Quaternion.identity, new Vector3(2.15f, 1.85f, 2.15f));

            // Primary sunlit civic spire / terraced tower
            float mainH = densityTier >= 2 ? 11.8f : (densityTier >= 1 ? 9.4f : 7.4f);
            AddResidentialTower(parent, new Vector3(2.2f, 0.25f, -1.2f), 3.1f, mainH, 2.9f, 12f);
            // Crown terrace & glass spire
            AddPart(parent, "SpireCrown", cylMesh, glassMat, new Vector3(2.2f, 0.25f + mainH, -1.2f), Quaternion.identity, new Vector3(1.6f, 1.4f, 1.6f));
            AddPart(parent, "SpireBeacon", cylMesh, windowMat, new Vector3(2.2f, 0.25f + mainH + 1.4f, -1.2f), Quaternion.identity, new Vector3(0.32f, 1.1f, 0.32f));

            // Secondary residential tower
            float secH = densityTier >= 2 ? 8.2f : 5.8f;
            AddResidentialTower(parent, new Vector3(-2.6f, 0.25f, -2.2f), 2.5f, secH, 2.4f, -18f);

            if (densityTier >= 1)
            {
                AddResidentialTower(parent, new Vector3(2.8f, 0.25f, 2.5f), 2.2f, 6.2f, 2.2f, 38f);
            }

            // Lush open-sky park trees encircling the civic plaza
            for (int t = 0; t < 7; t++)
            {
                float th = t * (Mathf.PI * 2f / 7f) + 0.25f;
                float r = 4.9f + (t % 2) * 0.7f;
                float scale = 1.15f + NextFloat01(ref seed) * 0.55f;
                AddTree(parent, new Vector3(Mathf.Cos(th) * r, 0.14f, Mathf.Sin(th) * r), scale);
            }
        }

        static void AddResidentialTower(Transform parent, Vector3 localPos, float width, float height, float depth, float yawDeg)
        {
            var g = new GameObject("CivicTower");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = localPos;
            g.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);

            // Base plinth
            AddPart(g.transform, "Podium", boxMesh, steelMat, Vector3.zero, Quaternion.identity, new Vector3(width * 1.08f, 0.65f, depth * 1.08f));
            // Main bio-composite body
            AddPart(g.transform, "Body", boxMesh, civicStoneMat, new Vector3(0f, 0.60f, 0f), Quaternion.identity, new Vector3(width, height - 0.60f, depth));
            // Corner architectural ribs
            AddPart(g.transform, "Trim", boxMesh, glassMat, new Vector3(0f, 0.65f, 0f), Quaternion.identity, new Vector3(width * 0.62f, height - 0.55f, depth * 1.03f));

            // Warm illuminated floor window bands
            int floors = Mathf.Clamp(Mathf.FloorToInt((height - 1.0f) / 1.45f), 2, 7);
            for (int f = 0; f < floors; f++)
            {
                float fy = 1.15f + f * ((height - 1.6f) / Mathf.Max(1, floors));
                AddPart(g.transform, $"WinFloor_{f}", boxMesh, windowMat, new Vector3(0f, fy, 0f), Quaternion.identity,
                    new Vector3(width * 1.04f, 0.24f, depth * 1.04f));
            }
        }

        static void AddTree(Transform parent, Vector3 localPos, float scale)
        {
            AddPart(parent, "Trunk", cylMesh, trunkMat, localPos, Quaternion.identity, new Vector3(0.20f * scale, 0.95f * scale, 0.20f * scale));
            AddPart(parent, "Canopy", treeCanopyMesh, foliageMat, localPos + new Vector3(0f, 0.78f * scale, 0f), Quaternion.identity, Vector3.one * (0.85f * scale));
        }

        static void AddPart(Transform parent, string name, Mesh mesh, Material mat, Vector3 localPos, Quaternion localRot, Vector3 localScale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
        }

        // ── Deterministic PRNG ──────────────────────────────────────────────────

        static uint HashSeed(int sectorIndex, int districtIndex)
        {
            uint h = (uint)(sectorIndex * 7919 + districtIndex * 104729 + 0x9E3779B9);
            h ^= h >> 16;
            h *= 0x7FEB352Du;
            h ^= h >> 15;
            h *= 0x846CA68Bu;
            h ^= h >> 16;
            return h == 0 ? 1u : h;
        }

        static float NextFloat01(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0x00FFFFFFu) / 16777216f;
        }

        // ── Shared HDRP Materials ───────────────────────────────────────────────

        static Material Lit(string name, Color color, float smoothness, float metallic, Color? emission = null)
        {
            var m = TTShader.CreateLit(name);
            if (m == null) return null;
            m.enableInstancing = true;
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", color);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (emission.HasValue && emission.Value.maxColorComponent > 0.001f && m.HasProperty("_EmissiveColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissiveColor", emission.Value);
            }
            return m;
        }

        static void EnsureMaterials()
        {
            if (padMat != null) return;
            padMat = Lit("OrganicDistrict_Pad", new Color(0.27f, 0.28f, 0.31f, 1f), 0.18f, 0.10f);
            bermMat = Lit("OrganicDistrict_Berm", new Color(0.49f, 0.31f, 0.20f, 1f), 0.08f, 0.00f);
            hullMat = Lit("OrganicDistrict_Hull", new Color(0.78f, 0.81f, 0.84f, 1f), 0.48f, 0.28f);
            steelMat = Lit("OrganicDistrict_Steel", new Color(0.24f, 0.26f, 0.30f, 1f), 0.62f, 0.78f);
            copperMat = Lit("OrganicDistrict_Copper", new Color(0.72f, 0.42f, 0.19f, 1f), 0.50f, 0.55f);
            glassMat = Lit("OrganicDistrict_Glass", new Color(0.24f, 0.50f, 0.64f, 1f), 0.92f, 0.18f, new Color(0.05f, 0.16f, 0.24f, 1f));
            windowMat = Lit("OrganicDistrict_Window", WarmWindowBase, 0.42f, 0.05f, WarmWindowEmissive * 2.2f);
            civicStoneMat = Lit("OrganicDistrict_CivicStone", new Color(0.86f, 0.83f, 0.77f, 1f), 0.34f, 0.06f);
            parkGrassMat = Lit("OrganicDistrict_ParkGrass", new Color(0.20f, 0.46f, 0.24f, 1f), 0.14f, 0.00f);
            foliageMat = Lit("OrganicDistrict_Foliage", new Color(0.13f, 0.36f, 0.18f, 1f), 0.12f, 0.00f);
            trunkMat = Lit("OrganicDistrict_Trunk", new Color(0.29f, 0.20f, 0.13f, 1f), 0.08f, 0.00f);
        }

        // ── Shared Procedural Meshes ────────────────────────────────────────────

        static void EnsureMeshes()
        {
            if (boxMesh != null) return;
            boxMesh = BuildUnitBox();
            cylMesh = BuildUnitCylinder(14, topAtZero: false);
            horizBarrelMesh = BuildHorizontalBarrel(14);
            domeMesh = BuildHemisphereDome(16, 6);
            domeRibsMesh = BuildDomeRibCage(3, 14);
            octaPadMesh = BuildSlopedOctaPad(10, topRadius: 1.0f, bottomRadius: 1.38f);
            treeCanopyMesh = BuildTreeCanopy();
        }

        /// <summary>1x1x1 box with base at Y=0 and top at Y=1.</summary>
        static Mesh BuildUnitBox()
        {
            var m = new Mesh { name = "DistrictUnitBox" };
            Vector3[] v =
            {
                // Front (+Z)
                new(-0.5f, 0f, 0.5f), new(0.5f, 0f, 0.5f), new(0.5f, 1f, 0.5f), new(-0.5f, 1f, 0.5f),
                // Back (-Z)
                new(0.5f, 0f, -0.5f), new(-0.5f, 0f, -0.5f), new(-0.5f, 1f, -0.5f), new(0.5f, 1f, -0.5f),
                // Left (-X)
                new(-0.5f, 0f, -0.5f), new(-0.5f, 0f, 0.5f), new(-0.5f, 1f, 0.5f), new(-0.5f, 1f, -0.5f),
                // Right (+X)
                new(0.5f, 0f, 0.5f), new(0.5f, 0f, -0.5f), new(0.5f, 1f, -0.5f), new(0.5f, 1f, 0.5f),
                // Top (+Y)
                new(-0.5f, 1f, 0.5f), new(0.5f, 1f, 0.5f), new(0.5f, 1f, -0.5f), new(-0.5f, 1f, -0.5f),
                // Bottom (-Y)
                new(-0.5f, 0f, -0.5f), new(0.5f, 0f, -0.5f), new(0.5f, 0f, 0.5f), new(-0.5f, 0f, 0.5f),
            };
            int[] t = new int[36];
            for (int f = 0; f < 6; f++)
            {
                int b = f * 4, o = f * 6;
                t[o] = b; t[o + 1] = b + 2; t[o + 2] = b + 1;
                t[o + 3] = b; t[o + 4] = b + 3; t[o + 5] = b + 2;
            }
            m.vertices = v;
            m.triangles = t;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Cylinder of diameter 1 (or radius 1 if topAtZero), height 1.</summary>
        static Mesh BuildUnitCylinder(int sides, bool topAtZero)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            float r = topAtZero ? 1f : 0.5f;
            float yBot = topAtZero ? -1f : 0f;
            float yTop = topAtZero ? 0f : 1f;

            // Side quads
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                int b = verts.Count;
                verts.Add(new Vector3(Mathf.Cos(a0) * r, yBot, Mathf.Sin(a0) * r));
                verts.Add(new Vector3(Mathf.Cos(a1) * r, yBot, Mathf.Sin(a1) * r));
                verts.Add(new Vector3(Mathf.Cos(a1) * r, yTop, Mathf.Sin(a1) * r));
                verts.Add(new Vector3(Mathf.Cos(a0) * r, yTop, Mathf.Sin(a0) * r));
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
                tris.Add(b); tris.Add(b + 3); tris.Add(b + 2);
            }

            // Top cap
            int topCenter = verts.Count;
            verts.Add(new Vector3(0f, yTop, 0f));
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                verts.Add(new Vector3(Mathf.Cos(a) * r, yTop, Mathf.Sin(a) * r));
            }
            for (int i = 0; i < sides; i++)
            {
                tris.Add(topCenter);
                tris.Add(topCenter + 1 + ((i + 1) % sides));
                tris.Add(topCenter + 1 + i);
            }

            var m = new Mesh { name = topAtZero ? "DistrictOctaPad" : "DistrictUnitCyl" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Horizontal pressurized cylinder along Z, length 1, diameter 1, resting at Y=0.</summary>
        static Mesh BuildHorizontalBarrel(int sides)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            float r = 0.5f;
            float cy = 0.45f; // slightly embedded flat bottom feel

            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                float x0 = Mathf.Cos(a0) * r, y0 = Mathf.Max(0f, cy + Mathf.Sin(a0) * r);
                float x1 = Mathf.Cos(a1) * r, y1 = Mathf.Max(0f, cy + Mathf.Sin(a1) * r);
                int b = verts.Count;
                verts.Add(new Vector3(x0, y0, -0.5f));
                verts.Add(new Vector3(x1, y1, -0.5f));
                verts.Add(new Vector3(x1, y1, 0.5f));
                verts.Add(new Vector3(x0, y0, 0.5f));
                tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
            }

            // Endcaps
            for (int end = 0; end < 2; end++)
            {
                float z = end == 0 ? -0.5f : 0.5f;
                int c = verts.Count;
                verts.Add(new Vector3(0f, cy, z));
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    verts.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Max(0f, cy + Mathf.Sin(a) * r), z));
                }
                for (int i = 0; i < sides; i++)
                {
                    int n = (i + 1) % sides;
                    if (end == 0) { tris.Add(c); tris.Add(c + 1 + n); tris.Add(c + 1 + i); }
                    else { tris.Add(c); tris.Add(c + 1 + i); tris.Add(c + 1 + n); }
                }
            }

            var m = new Mesh { name = "DistrictHabBarrel" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Hemisphere geodesic dome of radius 1, base at Y=0.</summary>
        static Mesh BuildHemisphereDome(int lon, int lat)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();

            for (int j = 0; j <= lat; j++)
            {
                float phi = (j / (float)lat) * (Mathf.PI * 0.5f);
                float y = Mathf.Sin(phi);
                float ringR = Mathf.Cos(phi);
                for (int i = 0; i <= lon; i++)
                {
                    float th = (i / (float)lon) * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(th) * ringR, y, Mathf.Sin(th) * ringR));
                }
            }

            int stride = lon + 1;
            for (int j = 0; j < lat; j++)
            {
                for (int i = 0; i < lon; i++)
                {
                    int a = j * stride + i;
                    int b = a + 1;
                    int c = a + stride;
                    int d = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }

            var m = new Mesh { name = "DistrictGeodesicDome" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }


        /// <summary>Sloped frustum foundation pad (top at Y=0, wider skirt at Y=-1) so berms blend smoothly into Martian slopes.</summary>
        static Mesh BuildSlopedOctaPad(int sides, float topRadius, float bottomRadius)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();

            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                int b = verts.Count;
                verts.Add(new Vector3(Mathf.Cos(a0) * bottomRadius, -1f, Mathf.Sin(a0) * bottomRadius));
                verts.Add(new Vector3(Mathf.Cos(a1) * bottomRadius, -1f, Mathf.Sin(a1) * bottomRadius));
                verts.Add(new Vector3(Mathf.Cos(a1) * topRadius, 0f, Mathf.Sin(a1) * topRadius));
                verts.Add(new Vector3(Mathf.Cos(a0) * topRadius, 0f, Mathf.Sin(a0) * topRadius));
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
                tris.Add(b); tris.Add(b + 3); tris.Add(b + 2);
            }

            int topCenter = verts.Count;
            verts.Add(Vector3.zero);
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                verts.Add(new Vector3(Mathf.Cos(a) * topRadius, 0f, Mathf.Sin(a) * topRadius));
            }
            for (int i = 0; i < sides; i++)
            {
                tris.Add(topCenter);
                tris.Add(topCenter + 1 + ((i + 1) % sides));
                tris.Add(topCenter + 1 + i);
            }

            var m = new Mesh { name = "DistrictSlopedPad" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Curved hemispherical meridian ribs hugging a unit dome.</summary>
        static Mesh BuildDomeRibCage(int archCount, int segments)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            float rIn = 0.995f;
            float rOut = 1.032f;
            float halfW = 0.026f;

            void AddStripQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i0 = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2);
                tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 3);
            }

            for (int a = 0; a < archCount; a++)
            {
                float yaw = a * (Mathf.PI / archCount);
                Vector3 dir = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                Vector3 side = new Vector3(-Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)) * halfW;

                for (int s = 0; s < segments; s++)
                {
                    float t0 = (s / (float)segments) * Mathf.PI;
                    float t1 = ((s + 1) / (float)segments) * Mathf.PI;
                    Vector3 n0 = dir * Mathf.Cos(t0) + Vector3.up * Mathf.Sin(t0);
                    Vector3 n1 = dir * Mathf.Cos(t1) + Vector3.up * Mathf.Sin(t1);

                    Vector3 o0L = n0 * rOut - side, o0R = n0 * rOut + side;
                    Vector3 o1L = n1 * rOut - side, o1R = n1 * rOut + side;
                    Vector3 i0L = n0 * rIn - side, i0R = n0 * rIn + side;
                    Vector3 i1L = n1 * rIn - side, i1R = n1 * rIn + side;

                    AddStripQuad(o0L, o0R, o1R, o1L);
                    AddStripQuad(i0L, o0L, o1L, i1L);
                    AddStripQuad(o0R, i0R, i1R, o1R);
                }
            }

            var m = new Mesh { name = "DistrictDomeRibCage" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Layered organic canopy mesh for Age IV-V park trees.</summary>
        static Mesh BuildTreeCanopy()
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            int sides = 7;

            void AddCone(float y0, float y1, float r0, float r1)
            {
                for (int i = 0; i < sides; i++)
                {
                    float a0 = i * Mathf.PI * 2f / sides;
                    float a1 = (i + 1) * Mathf.PI * 2f / sides;
                    int b = verts.Count;
                    verts.Add(new Vector3(Mathf.Cos(a0) * r0, y0, Mathf.Sin(a0) * r0));
                    verts.Add(new Vector3(Mathf.Cos(a1) * r0, y0, Mathf.Sin(a1) * r0));
                    verts.Add(new Vector3(Mathf.Cos(a1) * r1, y1, Mathf.Sin(a1) * r1));
                    verts.Add(new Vector3(Mathf.Cos(a0) * r1, y1, Mathf.Sin(a0) * r1));
                    tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
                    tris.Add(b); tris.Add(b + 3); tris.Add(b + 2);
                }
            }

            AddCone(0.00f, 0.55f, 0.85f, 0.50f);
            AddCone(0.45f, 1.05f, 0.68f, 0.28f);
            AddCone(0.95f, 1.50f, 0.42f, 0.02f);

            var m = new Mesh { name = "DistrictTreeCanopy" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
