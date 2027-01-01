using System;
using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Utilities;
using UnityEngine;

namespace GameDevTV.RTS.Units
{
    /// <summary>
    /// HGW-346: Hard-sci-fi FMV visual pass for all placed Mars buildings and camps.
    /// - Swaps procedural/legacy building meshes for high-detail ribbed/geodesic/industrial silhouettes.
    /// - Applies matte sun-baked HDRP/Lit PBR materials with panel-seam normals and heavy bottom-up Martian dust.
    /// - Builds a terrain-conforming regolith foundation berm + scattered Martian basalt rocks around every building &amp; Starship.
    /// - Adds industrial ground dressing (compacted work-pads, utility pipe runs, perimeter stanchions).
    /// - Attaches HDRP-safe alpha-blended steam/exhaust plumes (Hidden/TT/DustParticle) on industrial/processor/reactor stacks.
    /// </summary>
    public static class ColonyBuildingFmvVisuals
    {
        public const string DressingName = "FMV Foundation Dressing";
        public const string SteamVentName = "FMV Steam Vent";

        static readonly Dictionary<string, Mesh> CachedMeshes = new Dictionary<string, Mesh>(StringComparer.OrdinalIgnoreCase);

        static Material matHull;
        static Material matSteel;
        static Material matPit;
        static Material matGlass;
        static Material matSolarPv;
        static Material matTrim;
        static Material matRegolith;
        public static Material GetSharedRegolithMaterial() { EnsureMaterials(); return matRegolith; }
        static Material matBasaltRock;
        static Material matCompactedPad;
        static Material matSteamParticle;
        static Mesh cachedRockMesh;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int BaseColorMapId = Shader.PropertyToID("_BaseColorMap");
        static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        static readonly int NormalMapId = Shader.PropertyToID("_NormalMap");
        static readonly int BumpMapId = Shader.PropertyToID("_BumpMap");
        static readonly int NormalScaleId = Shader.PropertyToID("_NormalScale");
        static readonly int MaskMapId = Shader.PropertyToID("_MaskMap");
        static readonly int MetallicId = Shader.PropertyToID("_Metallic");
        static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");

        public static bool IsDressing(Transform t)
        {
            for (; t != null; t = t.parent)
                if (t.name == DressingName || t.name == SteamVentName)
                    return true;
            return false;
        }

        public static void Apply(BaseBuilding building)
        {
            if (building == null) return;
            var job = building.GetComponent<MainGameConstruction>();
            if (job != null && !job.IsFinished) return;
            if (building.Progress.State == BuildingProgress.BuildingState.Paused
                || building.Progress.State == BuildingProgress.BuildingState.Destroyed)
                return;

            Transform root = building.transform;
            string rawName = building.ResolvedBuildingSO != null
                ? (building.ResolvedBuildingSO.Name ?? building.ResolvedBuildingSO.name ?? root.name)
                : root.name;

            if (MainGamePowerCableVisuals.IsPowerCableBuilding(building)) return;

            bool isStarship = root.name == "MainGameCommandPost"
                || rawName.IndexOf("Command Post", StringComparison.OrdinalIgnoreCase) >= 0;

            EnsureMaterials();

            if (isStarship)
            {
                ApplyFoundationAndCampDressing(root, rawName, isStarship: true);
                return;
            }

            // HGW-373: Every placed structure uses a custom photorealistic .fbx model with baked HDRP/Lit PBR textures (zero procedural structure meshes)
            if (MarsCustomBuildingLibrary.ResolveAge1Building(rawName, out string customModel, out float customScale, out bool isWind))
            {
                ApplyCustomFbxModel(root, customModel, customScale, isWind);
            }
            // QRF Station: Age II+ uses the custom Blender rigid FBX above; Age I keeps the procedural fallback until the inflatable model lands.
            if (rawName.IndexOf("QRF Station", StringComparison.OrdinalIgnoreCase) >= 0
                && !MarsCustomBuildingLibrary.ResolveQrfStationModel(MainGameStarshipRetirement.VisualEra, out _, out _))
                ColonyBuildingMeshLibrary.ApplyQrfStation(root.gameObject);

            ApplyFoundationAndCampDressing(root, rawName, isStarship: false);
            AttachSteamVentIfNeeded(root, rawName);
        }

        /// <summary>Also callable directly on the Starship Command Post transform.</summary>
        public static void ApplyToStarship(Transform starshipRoot)
        {
            if (starshipRoot == null) return;
            EnsureMaterials();
            ApplyFoundationAndCampDressing(starshipRoot, "Command Post", isStarship: true);
        }

        static string ResolveCanonicalMeshName(string rawName)
        {
            if (string.IsNullOrEmpty(rawName)) return null;
            if (Contains(rawName, "Outdoor Farm")) return null; // HGW-340 keeps its own crop plot materials
            if (Contains(rawName, "Habitat")) return "Habitat";
            if (Contains(rawName, "Solar Greenhouse")) return "Solar Greenhouse";
            if (Contains(rawName, "Solar Array") || Contains(rawName, "Solar Panel")) return "Solar Array";
            if (Contains(rawName, "Inflatable Bio-Dome") || Contains(rawName, "Bio-Dome")) return "Inflatable Bio-Dome";
            if (Contains(rawName, "Greenery Dome")) return "Greenery Dome";
            if (Contains(rawName, "Atmosphere Processor") || Contains(rawName, "Oxygen Processor")) return "Atmosphere Processor";
            if (Contains(rawName, "Kilopower")) return "Kilopower Unit";
            if (Contains(rawName, "Colony Reactor")) return "Colony Reactor";
            if (Contains(rawName, "Small Nuclear Reactor") || Contains(rawName, "Magnetic Shield")) return "Small Nuclear Reactor";
            if (Contains(rawName, "Subglacial")) return "Subglacial Water Extractor";
            if (Contains(rawName, "Iron Ore")) return "Iron Ore Extractor";
            if (Contains(rawName, "Gas Well") || Contains(rawName, "CO2 Collector")) return "Gas Well";
            if (Contains(rawName, "GHG Factory")) return "GHG Factory";
            if (Contains(rawName, "Geothermal")) return "Geothermal Generator";
            if (Contains(rawName, "Basalt Strip-Mine") || Contains(rawName, "Regolith Processor")) return "Regolith Processor";
            if (Contains(rawName, "Waste Recycler")) return "Waste Recycler";
            if (Contains(rawName, "Biosphere Center")) return "Biosphere Center";
            if (Contains(rawName, "Science Lab") || Contains(rawName, "Sector Command")) return "Science Lab";
            return null;
        }

        static bool Contains(string haystack, string needle) =>
            haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;

        static Mesh GetOrBuildMesh(string canonical)
        {
            if (CachedMeshes.TryGetValue(canonical, out var m) && m != null)
                return m;
            m = ColonyBuildingMeshLibrary.BuildHardSciFi(canonical);
            if (m != null)
                CachedMeshes[canonical] = m;
            return m;
        }

        static void ApplyCustomFbxModel(Transform root, string modelName, float uniformScale, bool isWindmill)
        {
            if (root == null || string.IsNullOrEmpty(modelName)) return;

            // If era modernization shell is already active on this building, skip spawning an Age I visual underneath it
            if (root.Find(MainGameStarshipRetirement.ShellName) != null) return;

            var existing = root.Find(MarsCustomBuildingLibrary.CustomVisualName);
            if (existing != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(existing.gameObject);
                else UnityEngine.Object.DestroyImmediate(existing.gameObject);
            }

            // Hide legacy procedural / placeholder renderers while keeping interior, dressing, berm, selection & era shells intact
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null || r is ParticleSystemRenderer) continue;
                Transform tr = r.transform;
                if (IsDressing(tr) || BuildingSlopeBerm.IsBerm(tr)) continue;
                if (tr.GetComponentInParent<Canvas>() != null) continue;
                bool keep = false;
                for (var p = tr; p != null && p != root; p = p.parent)
                {
                    string pn = p.name;
                    if (pn == MainGameStarshipRetirement.ShellName
                        || pn == MainGameStarshipRetirement.HqName
                        || pn.StartsWith("BuildingInterior3D", StringComparison.Ordinal)
                        || pn.IndexOf("Selection", StringComparison.OrdinalIgnoreCase) >= 0
                        || pn == "Slope Leveling Berm"
                        || pn == MainGameRegolithBurialVisuals.MoundName
                        || pn == MainGameRegolithBurialVisuals.TunnelMouthName
                        || pn == FoundryModelVisual.VisualName
                        || pn == QrfStationModelVisual.VisualName
                        || pn == HydroponicsModelVisual.VisualName
                        || pn == QrfRescueRoverVisual.VisualName)
                    {
                        keep = true;
                        break;
                    }
                }
                if (!keep) r.enabled = false;
            }

            var holder = new GameObject(MarsCustomBuildingLibrary.CustomVisualName);
            holder.layer = root.gameObject.layer;
            holder.transform.SetParent(root, false);
            holder.transform.localPosition = Vector3.zero;
            holder.transform.localRotation = Quaternion.identity;
            Vector3 ps = root.lossyScale;
            holder.transform.localScale = new Vector3(
                1f / Mathf.Max(0.01f, ps.x),
                1f / Mathf.Max(0.01f, ps.y),
                1f / Mathf.Max(0.01f, ps.z));

            if (isWindmill)
                MarsCustomBuildingLibrary.SpawnWindTurbine(holder.transform, Vector3.zero, 0f, uniformScale);
            else
                MarsCustomBuildingLibrary.SpawnModel(holder.transform, modelName, Vector3.zero, 0f, uniformScale);
        }

        static void ApplyMeshAndMaterials(Transform root, Mesh mesh, bool isSolar, bool isWindmill)
        {
            MeshFilter targetFilter = null;
            var allFilters = root.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < allFilters.Length; i++)
            {
                var f = allFilters[i];
                if (f == null || IsDressing(f.transform) || BuildingSlopeBerm.IsBerm(f.transform)) continue;
                if (f.GetComponentInParent<Canvas>() != null) continue;
                string n = f.gameObject.name;
                if (n == "Building Mesh" || n.IndexOf("Placeholder", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    targetFilter = f;
                    break;
                }
            }
            if (targetFilter == null)
            {
                for (int i = 0; i < allFilters.Length; i++)
                {
                    var f = allFilters[i];
                    if (f == null || IsDressing(f.transform) || BuildingSlopeBerm.IsBerm(f.transform)) continue;
                    if (f.GetComponentInParent<Canvas>() != null) continue;
                    if (f.GetComponent<MeshRenderer>() != null)
                    {
                        targetFilter = f;
                        break;
                    }
                }
            }
            if (targetFilter == null)
            {
                var go = new GameObject("Building Mesh");
                go.layer = root.gameObject.layer;
                go.transform.SetParent(root, false);
                targetFilter = go.AddComponent<MeshFilter>();
                go.AddComponent<MeshRenderer>();
            }

            // Hide duplicate legacy primitive meshes (e.g. old Solar Panel cubes/blocks) while keeping our target visual
            if (!isWindmill)
            {
                for (int i = 0; i < allFilters.Length; i++)
                {
                    var f = allFilters[i];
                    if (f == null || f == targetFilter) continue;
                    if (IsDressing(f.transform) || BuildingSlopeBerm.IsBerm(f.transform)) continue;
                    if (f.GetComponentInParent<Canvas>() != null) continue;
                    string n = f.gameObject.name;
                    if (n.IndexOf("Tube", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("Cable", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("Scaffold", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("Rotor", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("Blade", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("Indicator", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("Beacon", StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;
                    var mr = f.GetComponent<MeshRenderer>();
                    if (mr != null) mr.enabled = false;
                }
            }

            targetFilter.sharedMesh = mesh;
            targetFilter.transform.localPosition = Vector3.zero;
            targetFilter.transform.localRotation = Quaternion.identity;
            targetFilter.transform.localScale = Vector3.one;

            var rend = targetFilter.GetComponent<MeshRenderer>();
            if (rend != null)
            {
                rend.enabled = true;
                var mats = new Material[mesh.subMeshCount];
                Material[] palette = { matHull, matSteel, matPit, isSolar ? matSolarPv : matGlass, matTrim };
                for (int s = 0; s < mats.Length; s++)
                    mats[s] = palette[Mathf.Min(s, palette.Length - 1)];
                rend.sharedMaterials = mats;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                rend.receiveShadows = true;
            }
        }

        static void UpgradeAquiferMaterials(Transform root)
        {
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (r == null || IsDressing(r.transform) || BuildingSlopeBerm.IsBerm(r.transform)) continue;
                var mats = r.sharedMaterials;
                if (mats == null || mats.Length < 4) continue;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string mn = mats[i].name ?? "";
                    if (mn.Contains("ThermalWhite")) { mats[i] = matHull; changed = true; }
                    else if (mn.Contains("WeatheredSteel")) { mats[i] = matSteel; changed = true; }
                    else if (mn.Contains("DarkGunmetal") || mn.Contains("DarkMatte")) { mats[i] = matPit; changed = true; }
                    else if (mn.Contains("HazardOrange")) { mats[i] = matTrim; changed = true; }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        static void ApplyFoundationAndCampDressing(Transform root, string buildingName, bool isStarship)
        {
            var old = root.Find(DressingName);
            if (old != null)
            {
                old.gameObject.SetActive(false);
                old.SetParent(null, false);
                if (Application.isPlaying) UnityEngine.Object.Destroy(old.gameObject);
                else UnityEngine.Object.DestroyImmediate(old.gameObject);
            }

            // Compute visual base bounds of the building (ignoring tall masts/antennas and existing berms)
            float lowest = float.PositiveInfinity;
            var rends = new List<Renderer>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (r == null || !r.enabled || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                if (r.GetComponentInParent<Canvas>() != null || IsDressing(r.transform) || BuildingSlopeBerm.IsBerm(r.transform)) continue;
                rends.Add(r);
                lowest = Mathf.Min(lowest, r.bounds.min.y);
            }
            if (rends.Count == 0) return;

            Bounds b = default;
            bool any = false;
            float baseCutoff = lowest + (isStarship ? 1.5f : 0.7f);
            for (int i = 0; i < rends.Count; i++)
            {
                if (rends[i].bounds.min.y > baseCutoff) continue;
                if (!any) { b = rends[i].bounds; any = true; }
                else b.Encapsulate(rends[i].bounds);
            }
            if (!any) b = rends[0].bounds;

            var holder = new GameObject(DressingName);
            holder.layer = root.gameObject.layer;
            holder.transform.SetParent(root, false);
            holder.transform.localPosition = Vector3.zero;
            holder.transform.localRotation = Quaternion.identity;
            holder.transform.localScale = Vector3.one;

            // HGW-390: ordinary pads stay inside their own tile (flat-to-flat half width ~2.17 m) so neighbouring
            // foundation skirts no longer overlap or run under adjacent buildings (tile spacing is 3.75-4.33 m).
            float hx = isStarship ? Mathf.Clamp(b.extents.x + 0.45f, 3.0f, 10.6f) : Mathf.Clamp(b.extents.x + 0.16f, 1.20f, 1.55f);
            float hz = isStarship ? Mathf.Clamp(b.extents.z + 0.45f, 2.6f, 3.6f) : Mathf.Clamp(b.extents.z + 0.16f, 1.20f, 1.55f);
            Vector3 centerW = new Vector3(b.center.x, 0f, b.center.z);
            float topY = lowest + (isStarship ? 0.03f : 0.02f);

            // 1. Terrain-conforming Regolith Foundation Berm (always grounded into Martian soil)
            BuildRegolithBerm(holder.transform, root, centerW, hx, hz, topY, isStarship);

            // 2. Deterministic Angular Martian Basalt Rocks around the foundation skirt edge
            int seed = Mathf.RoundToInt(root.position.x * 73.1f + root.position.z * 131.7f) ^ (buildingName != null ? buildingName.GetHashCode() : 17);
            var rng = new System.Random(seed);
            int rockCount = isStarship ? 24 : 14;
            float skirtPad = isStarship ? 1.25f : 0.18f;
            for (int i = 0; i < rockCount; i++)
            {
                float a = (i / (float)rockCount) * Mathf.PI * 2f + (float)(rng.NextDouble() - 0.5) * 0.38f;
                float radialJitter = 0.88f + (float)rng.NextDouble() * 0.52f;
                float rx = Mathf.Cos(a) * (hx + skirtPad * radialJitter);
                float rz = Mathf.Sin(a) * (hz + skirtPad * radialJitter);
                Vector3 wp = new Vector3(centerW.x + rx, 0f, centerW.z + rz);
                float gy = SampleTerrainY(wp, lowest);
                wp.y = gy - 0.02f;

                var rock = new GameObject("BermRock_" + i);
                rock.layer = root.gameObject.layer;
                rock.transform.SetParent(holder.transform, false);
                rock.transform.position = wp;
                rock.transform.rotation = Quaternion.Euler(
                    (float)rng.NextDouble() * 35f,
                    (float)rng.NextDouble() * 360f,
                    (float)rng.NextDouble() * 35f);
                float sBase = isStarship ? (0.14f + (float)rng.NextDouble() * 0.24f) : (0.07f + (float)rng.NextDouble() * 0.14f);
                rock.transform.localScale = new Vector3(
                    sBase * (0.9f + (float)rng.NextDouble() * 0.55f),
                    sBase * (0.48f + (float)rng.NextDouble() * 0.35f),
                    sBase * (0.85f + (float)rng.NextDouble() * 0.55f));
                rock.AddComponent<MeshFilter>().sharedMesh = GetRockMesh();
                var rmr = rock.AddComponent<MeshRenderer>();
                rmr.sharedMaterial = matBasaltRock;
                rmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                rmr.receiveShadows = true;
            }

            // 3. Camp Ground Dressing: compacted dirt work-pad, grounded utility pipe runs, and industrial stanchions
            if (!isStarship)
            {
                bool isIndustrial = IsIndustrialBuilding(buildingName);
                BuildCampGroundDressing(holder.transform, root, centerW, hx, hz, topY, isIndustrial, rng);
            }
            else
            {
                // HGW-370 / HGW-386 / HGW-416: elongated HESCO gabion border + corner floodlights aligned parallel to the seated Starship hull
                Vector3 ls = root.lossyScale;
                float sx = Mathf.Max(0.01f, Mathf.Abs(ls.x));
                float sz = Mathf.Max(0.01f, Mathf.Abs(ls.z));
                Vector3 localCenter = root.InverseTransformPoint(new Vector3(centerW.x, lowest, centerW.z));
                localCenter.y = 0f;
                var padPivot = new GameObject("HescoPadAligned").transform;
                padPivot.SetParent(holder.transform, false);
                padPivot.localPosition = localCenter;
                float shipYaw = StarshipCommandPostMesh.LastYaw;
                var site = root.Find("Site Mesh");
                if (site != null) shipYaw = site.localEulerAngles.y;
                padPivot.localRotation = Quaternion.Euler(0f, shipYaw, 0f);
                // Measure hull half-extents along the Starship's own long/cross axes so the pad hugs it cleanly parallel.
                float padHx = (hx + 0.55f) / sx;
                float padHz = (hz + 0.55f) / sz;
                if (site != null)
                {
                    float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue;
                    Quaternion invYaw = Quaternion.Euler(0f, -shipYaw, 0f);
                    bool anyR = false;
                    foreach (var r in site.GetComponentsInChildren<Renderer>())
                    {
                        if (r == null || !r.enabled || r.transform.name == MainGameRegolithBurialVisuals.MoundName) continue;
                        Bounds rb = r.bounds;
                        Vector3 c = rb.center, e = rb.extents;
                        for (int ix = -1; ix <= 1; ix += 2)
                        for (int iz = -1; iz <= 1; iz += 2)
                        {
                            Vector3 lp = invYaw * (root.InverseTransformPoint(new Vector3(c.x + e.x * ix, lowest, c.z + e.z * iz)) - localCenter);
                            if (lp.x < minU) minU = lp.x; if (lp.x > maxU) maxU = lp.x;
                            if (lp.z < minV) minV = lp.z; if (lp.z > maxV) maxV = lp.z;
                            anyR = true;
                        }
                    }
                    if (anyR)
                    {
                        padHx = Mathf.Max(2f, (maxU - minU) * 0.5f + 0.55f / sx);
                        padHz = Mathf.Max(1.5f, (maxV - minV) * 0.5f + 0.55f / sz);
                    }
                }
                MarsArchitectureMeshKit.AddHescoPadAndFloodlights(padPivot, root, Vector3.zero, padHx, padHz);
            }
        }

        static void BuildRegolithBerm(Transform parent, Transform root, Vector3 centerW, float hx, float hz, float topY, bool isStarship)
        {
            const int segs = 32;
            float skirtOut = isStarship ? 2.20f : 0.32f;
            float buryDepth = isStarship ? 0.35f : 0.22f;

            var verts = new Vector3[segs * 2 + 1];
            var norms = new Vector3[segs * 2 + 1];
            var uvs = new Vector2[segs * 2 + 1];
            var tris = new int[segs * 9];

            verts[0] = root.InverseTransformPoint(new Vector3(centerW.x, topY, centerW.z));
            norms[0] = Vector3.up;
            uvs[0] = new Vector2(0.5f, 0.5f);

            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);
                // Rounded-square footprint contour so berms hug rectangular pads tightly
                float rNorm = 1f / Mathf.Pow(Mathf.Pow(Mathf.Abs(ca), 4f) + Mathf.Pow(Mathf.Abs(sa), 4f), 0.25f);
                float ix = ca * hx * rNorm * 0.92f;
                float iz = sa * hz * rNorm * 0.92f;
                float ox = ca * (hx + skirtOut) * rNorm * 0.92f;
                float oz = sa * (hz + skirtOut) * rNorm * 0.92f;

                Vector3 wInner = new Vector3(centerW.x + ix, topY, centerW.z + iz);
                Vector3 wOuter = new Vector3(centerW.x + ox, 0f, centerW.z + oz);
                float gy = SampleTerrainY(wOuter, topY);
                wOuter.y = Mathf.Min(gy - buryDepth, topY - 0.14f);

                verts[1 + i] = root.InverseTransformPoint(wInner);
                verts[1 + segs + i] = root.InverseTransformPoint(wOuter);
                norms[1 + i] = (Vector3.up * 0.7f + new Vector3(ca, 0f, sa) * 0.3f).normalized;
                norms[1 + segs + i] = (Vector3.up * 0.35f + new Vector3(ca, 0f, sa) * 0.65f).normalized;
                uvs[1 + i] = new Vector2(ix * 0.4f, iz * 0.4f);
                uvs[1 + segs + i] = new Vector2(ox * 0.4f, oz * 0.4f);
            }

            int t = 0;
            for (int i = 0; i < segs; i++)
            {
                int next = (i + 1) % segs;
                int i0 = 1 + i;
                int i1 = 1 + next;
                int o0 = 1 + segs + i;
                int o1 = 1 + segs + next;

                // Top cap
                tris[t++] = 0; tris[t++] = i1; tris[t++] = i0;
                // Sloped regolith skirt
                tris[t++] = i0; tris[t++] = i1; tris[t++] = o0;
                tris[t++] = i1; tris[t++] = o1; tris[t++] = o0;
            }

            var mesh = new Mesh { name = "FMVRegolithBerm" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();

            var go = new GameObject("RegolithBerm");
            go.layer = root.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = matRegolith;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
        }

        static void BuildCampGroundDressing(Transform parent, Transform root, Vector3 centerW, float hx, float hz, float topY, bool isIndustrial, System.Random rng)
        {
            // Grounded utility pipe/conduit runs extending out from two sides into the Martian soil
            for (int p = 0; p < 2; p++)
            {
                float dirX = p == 0 ? 1f : 0f;
                float dirZ = p == 0 ? 0f : -1f;
                float startDist = p == 0 ? hx * 0.72f : hz * 0.72f;
                float pipeLen = 0.75f + (float)rng.NextDouble() * 0.45f;
                Vector3 wStart = new Vector3(centerW.x + dirX * startDist, topY + 0.08f, centerW.z + dirZ * startDist);
                Vector3 wEnd = new Vector3(centerW.x + dirX * (startDist + pipeLen), 0f, centerW.z + dirZ * (startDist + pipeLen));
                wEnd.y = SampleTerrainY(wEnd, topY) + 0.04f;

                Vector3 mid = (wStart + wEnd) * 0.5f;
                Vector3 delta = wEnd - wStart;
                float len = delta.magnitude;
                if (len < 0.1f) continue;

                var pipe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pipe.name = "UtilityConduit_" + p;
                pipe.layer = root.gameObject.layer;
                UnityEngine.Object.Destroy(pipe.GetComponent<Collider>());
                pipe.transform.SetParent(parent, false);
                pipe.transform.position = mid;
                pipe.transform.rotation = Quaternion.FromToRotation(Vector3.up, delta / len);
                pipe.transform.localScale = new Vector3(0.085f, len * 0.5f, 0.085f);
                var pmr = pipe.GetComponent<MeshRenderer>();
                pmr.sharedMaterial = matSteel;
                pmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                pmr.receiveShadows = true;

                // Grounded junction flange box at outer end
                var jbox = GameObject.CreatePrimitive(PrimitiveType.Cube);
                jbox.name = "ConduitJunction_" + p;
                jbox.layer = root.gameObject.layer;
                UnityEngine.Object.Destroy(jbox.GetComponent<Collider>());
                jbox.transform.SetParent(parent, false);
                jbox.transform.position = wEnd + Vector3.up * 0.05f;
                jbox.transform.localScale = new Vector3(0.20f, 0.14f, 0.20f);
                var jmr = jbox.GetComponent<MeshRenderer>();
                jmr.sharedMaterial = matTrim;
            }

            // Perimeter safety stanchions/bollards around industrial pads
            if (isIndustrial)
            {
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 wp = new Vector3(centerW.x + sx * (hx + 0.12f), 0f, centerW.z + sz * (hz + 0.12f));
                        wp.y = SampleTerrainY(wp, topY) + 0.22f;
                        var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        post.name = "PerimeterBollard";
                        post.layer = root.gameObject.layer;
                        UnityEngine.Object.Destroy(post.GetComponent<Collider>());
                        post.transform.SetParent(parent, false);
                        post.transform.position = wp;
                        post.transform.localScale = new Vector3(0.06f, 0.24f, 0.06f);
                        var bmr = post.GetComponent<MeshRenderer>();
                        bmr.sharedMaterial = matTrim;
                    }
                }
            }
        }

        static bool IsIndustrialBuilding(string n)
        {
            if (string.IsNullOrEmpty(n)) return false;
            return Contains(n, "Processor") || Contains(n, "Reactor") || Contains(n, "Kilopower")
                || Contains(n, "Aquifer") || Contains(n, "Extractor") || Contains(n, "Drill")
                || Contains(n, "Factory") || Contains(n, "Solar") || Contains(n, "Geothermal")
                || Contains(n, "Gas Well") || Contains(n, "Strip-Mine");
        }

        static void AttachSteamVentIfNeeded(Transform root, string buildingName)
        {
            if (string.IsNullOrEmpty(buildingName)) return;
            Vector3 localVentPos;
            float emissionRate;
            float startSize;

            if (Contains(buildingName, "Atmosphere Processor") || Contains(buildingName, "Oxygen Processor"))
            {
                localVentPos = new Vector3(ColonyBuildingMeshLibrary.OxygenVentXZ.x, 2.08f, ColonyBuildingMeshLibrary.OxygenVentXZ.y);
                emissionRate = 10f;
                startSize = 0.42f;
            }
            else if (Contains(buildingName, "Colony Reactor"))
            {
                localVentPos = new Vector3(0.95f, 2.08f, 0.78f);
                emissionRate = 12f;
                startSize = 0.50f;
            }
            else if (Contains(buildingName, "Small Nuclear Reactor") || Contains(buildingName, "Kilopower"))
            {
                localVentPos = new Vector3(0.92f, 1.82f, 0.48f);
                emissionRate = 7f;
                startSize = 0.34f;
            }
            else if (Contains(buildingName, "Aquifer") || Contains(buildingName, "Subglacial"))
            {
                localVentPos = new Vector3(0.95f, 1.48f, 0.50f);
                emissionRate = 8f;
                startSize = 0.38f;
            }
            else if (Contains(buildingName, "GHG Factory") || Contains(buildingName, "Geothermal"))
            {
                localVentPos = new Vector3(-0.6f, 1.85f, 0.3f);
                emissionRate = 9f;
                startSize = 0.42f;
            }
            else return;

            if (root.Find(SteamVentName) != null) return;

            var go = new GameObject(SteamVentName);
            go.layer = root.gameObject.layer;
            go.transform.SetParent(root, false);
            go.transform.localPosition = localVentPos;

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.55f, 0.95f);
            main.startSize = new ParticleSystem.MinMaxCurve(startSize * 0.7f, startSize * 1.15f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.92f, 0.89f, 0.86f, 0.24f); // soft translucent steam, never cottonball white
            main.maxParticles = 48;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = emissionRate;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 11f;
            shape.radius = 0.08f;
            shape.rotation = new Vector3(-90f, 0f, 0f); // point straight up

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.28f, 0.55f); // gentle Martian breeze drift
            vel.y = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
            vel.z = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.45f),
                new Keyframe(0.45f, 1.35f),
                new Keyframe(1f, 2.35f)));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] {
                    new GradientColorKey(new Color(0.95f, 0.92f, 0.90f), 0f),
                    new GradientColorKey(new Color(0.84f, 0.78f, 0.74f), 1f)
                },
                new[] {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.26f, 0.18f),
                    new GradientAlphaKey(0.16f, 0.65f),
                    new GradientAlphaKey(0f, 1f)
                });
            col.color = grad;

            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Billboard;
            pr.sharedMaterial = matSteamParticle;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;
        }

        static float SampleTerrainY(Vector3 worldPos, float fallbackY)
        {
            if (PlanetGenerator.Instance != null)
                return ColonyTileGrid.SampleTerrainY(worldPos);
            return fallbackY;
        }

        static void EnsureMaterials()
        {
            if (matHull != null && matSteel != null && matSolarPv != null && matRegolith != null && matSteamParticle != null)
                return;

            // 1. Matte sun-baked aerospace hull panels + bottom-up Martian dust
            BuildPanelTextures(
                "FMV_Hull",
                new Color(0.76f, 0.72f, 0.66f),
                new Color(0.54f, 0.28f, 0.16f),
                dustHeight: 0.36f,
                metallicVal: 0.08f,
                smoothnessVal: 0.18f,
                panelFreqX: 4,
                panelFreqY: 4,
                out var hullAlb, out var hullNorm, out var hullMask);
            matHull = CreatePbr("FMV_MatHull", hullAlb, hullNorm, hullMask, 0.08f, 0.18f, 1.0f);

            // 2. Weathered forged gunmetal steel + lower Martian dust
            BuildPanelTextures(
                "FMV_Steel",
                new Color(0.32f, 0.34f, 0.37f),
                new Color(0.46f, 0.25f, 0.15f),
                dustHeight: 0.32f,
                metallicVal: 0.62f,
                smoothnessVal: 0.26f,
                panelFreqX: 6,
                panelFreqY: 6,
                out var steelAlb, out var steelNorm, out var steelMask);
            matSteel = CreatePbr("FMV_MatSteel", steelAlb, steelNorm, steelMask, 0.62f, 0.26f, 1.0f);

            // 3. Dark industrial metal grating / charcoal pad
            BuildPanelTextures(
                "FMV_Pit",
                new Color(0.17f, 0.18f, 0.20f),
                new Color(0.42f, 0.23f, 0.14f),
                dustHeight: 0.28f,
                metallicVal: 0.35f,
                smoothnessVal: 0.16f,
                panelFreqX: 12,
                panelFreqY: 12,
                out var pitAlb, out var pitNorm, out var pitMask);
            matPit = CreatePbr("FMV_MatPit", pitAlb, pitNorm, pitMask, 0.35f, 0.16f, 1.15f);

            // 4. Matte-tinted pressurized dome / armored viewport glass
            BuildPanelTextures(
                "FMV_Glass",
                new Color(0.14f, 0.21f, 0.27f),
                new Color(0.44f, 0.25f, 0.16f),
                dustHeight: 0.12f,
                metallicVal: 0.15f,
                smoothnessVal: 0.48f,
                panelFreqX: 8,
                panelFreqY: 8,
                out var glassAlb, out var glassNorm, out var glassMask);
            matGlass = CreatePbr("FMV_MatGlass", glassAlb, glassNorm, glassMask, 0.15f, 0.48f, 0.6f);
            if (matGlass.HasProperty("_EmissiveColor")) { matGlass.SetColor("_EmissiveColor", new Color(0.55f, 0.42f, 0.22f)); matGlass.EnableKeyword("_EMISSIVE_COLOR_MAP"); }

            // 5. Deep dark navy-blue photovoltaic solar panel grid
            BuildSolarPvTextures(out var pvAlb, out var pvNorm, out var pvMask);
            matSolarPv = CreatePbr("FMV_MatSolarPV", pvAlb, pvNorm, pvMask, 0.25f, 0.38f, 0.9f);

            // 6. Sun-bleached Mars hazard ochre trim
            BuildPanelTextures(
                "FMV_Trim",
                new Color(0.72f, 0.36f, 0.14f),
                new Color(0.50f, 0.26f, 0.15f),
                dustHeight: 0.30f,
                metallicVal: 0.16f,
                smoothnessVal: 0.20f,
                panelFreqX: 4,
                panelFreqY: 4,
                out var trimAlb, out var trimNorm, out var trimMask);
            matTrim = CreatePbr("FMV_MatTrim", trimAlb, trimNorm, trimMask, 0.16f, 0.20f, 0.9f);

            // 7. Grounded Martian Regolith Berm & Basalt Rocks (100% matte)
            BuildRegolithTextures("FMV_Regolith", new Color(0.68f, 0.37f, 0.20f), out var regAlb, out var regNorm);
            matRegolith = CreatePbr("FMV_MatRegolith", regAlb, regNorm, null, 0.0f, 0.05f, 1.2f);

            BuildRegolithTextures("FMV_Basalt", new Color(0.46f, 0.26f, 0.16f), out var rockAlb, out var rockNorm);
            matBasaltRock = CreatePbr("FMV_MatBasaltRock", rockAlb, rockNorm, null, 0.02f, 0.08f, 1.3f);

            BuildRegolithTextures("FMV_Compacted", new Color(0.42f, 0.25f, 0.16f), out var padAlb, out var padNorm);
            matCompactedPad = CreatePbr("FMV_MatCompactedPad", padAlb, padNorm, null, 0.0f, 0.06f, 0.9f);

            // 8. HDRP-safe Steam Particle material using Hidden/TT/DustParticle (never cottonballs!)
            Shader steamShader = Shader.Find("Hidden/TT/DustParticle") ?? TTShader.Unlit();
            matSteamParticle = new Material(steamShader) { name = "FMV_MatSteam" };
            var puffTex = BuildSoftSteamTexture();
            if (matSteamParticle.HasProperty(MainTexId)) matSteamParticle.SetTexture(MainTexId, puffTex);
            if (matSteamParticle.HasProperty("_TintColor")) matSteamParticle.SetColor("_TintColor", Color.white);
        }

        static Material CreatePbr(string name, Texture2D albedo, Texture2D normal, Texture2D mask, float metallic, float smoothness, float normalScale)
        {
            var m = TTShader.CreateLit(name) ?? new Material(TTShader.Lit());
            m.name = name;
            if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, Color.white);
            if (m.HasProperty(ColorId)) m.SetColor(ColorId, Color.white);
            if (albedo != null)
            {
                if (m.HasProperty(BaseColorMapId)) m.SetTexture(BaseColorMapId, albedo);
                if (m.HasProperty(MainTexId)) m.SetTexture(MainTexId, albedo);
            }
            if (normal != null)
            {
                if (m.HasProperty(NormalMapId))
                {
                    m.SetTexture(NormalMapId, normal);
                    m.EnableKeyword("_NORMALMAP");
                    m.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
                }
                if (m.HasProperty(BumpMapId)) m.SetTexture(BumpMapId, normal);
                if (m.HasProperty(NormalScaleId)) m.SetFloat(NormalScaleId, normalScale);
            }
            if (mask != null && m.HasProperty(MaskMapId))
            {
                m.SetTexture(MaskMapId, mask);
                m.EnableKeyword("_MASKMAP");
            }
            if (m.HasProperty(MetallicId)) m.SetFloat(MetallicId, metallic);
            if (m.HasProperty(SmoothnessId)) m.SetFloat(SmoothnessId, smoothness);
            return m;
        }

        static void BuildPanelTextures(
            string prefix,
            Color baseCol,
            Color dustCol,
            float dustHeight,
            float metallicVal,
            float smoothnessVal,
            int panelFreqX,
            int panelFreqY,
            out Texture2D albedo,
            out Texture2D normal,
            out Texture2D mask)
        {
            const int S = 256;
            albedo = new Texture2D(S, S, TextureFormat.RGBA32, true, false) { name = prefix + "_Alb", wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            normal = new Texture2D(S, S, TextureFormat.RGBA32, true, true) { name = prefix + "_Nrm", wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            mask = new Texture2D(S, S, TextureFormat.RGBA32, true, true) { name = prefix + "_Msk", wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };

            var hField = new float[S * S];
            var albPix = new Color32[S * S];
            var mskPix = new Color32[S * S];

            int cellX = Mathf.Max(8, S / panelFreqX);
            int cellY = Mathf.Max(8, S / panelFreqY);

            for (int y = 0; y < S; y++)
            {
                float v = y / (float)(S - 1);
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S;
                    float n1 = Mathf.PerlinNoise(u * 14f + 3.1f, v * 14f + 7.4f);
                    float n2 = Mathf.PerlinNoise(u * 42f + 11.7f, v * 42f + 2.3f);
                    float streak = Mathf.PerlinNoise(u * 26f + 1.9f, v * 4.5f + 5.1f);

                    int lx = x % cellX;
                    int ly = y % cellY;
                    bool seam = lx <= 1 || ly <= 1;
                    bool nearSeam = lx == 2 || ly == 2 || lx == cellX - 1 || ly == cellY - 1;
                    bool rivet = ((lx == 5 || lx == cellX - 5) && (ly == 5 || ly == cellY - 5));

                    // Slight panel-to-panel tonal variation
                    int px = x / cellX;
                    int py = y / cellY;
                    float panelTone = 0.94f + (((px * 37 + py * 17) & 7) / 7f) * 0.11f;

                    Color c = baseCol * panelTone;
                    float ao = 1f;
                    float h = 0.55f + (n2 - 0.5f) * 0.08f;

                    if (seam)
                    {
                        c *= 0.54f;
                        ao = 0.45f;
                        h = 0.15f;
                    }
                    else if (nearSeam)
                    {
                        c *= 0.88f;
                        ao = 0.82f;
                        h = 0.46f;
                    }
                    else if (rivet)
                    {
                        c *= 0.78f;
                        h = 0.82f;
                    }

                    // Weathering grime & vertical sun-baked streaks
                    float grime = Mathf.Clamp01((streak - 0.48f) * 0.65f + (n1 - 0.5f) * 0.25f);
                    c = Color.Lerp(c, c * 0.72f, grime * 0.45f);

                    // Heavy bottom-up reddish-brown Martian dust buildup near the base (v = 0..dustHeight)
                    float dustEdge = dustHeight + (n1 - 0.5f) * 0.18f + (streak - 0.5f) * 0.10f;
                    float dustMask = Mathf.Clamp01(1f - (v / Mathf.Max(0.05f, dustEdge)));
                    dustMask = dustMask * dustMask * (3f - 2f * dustMask);
                    if (seam) dustMask = Mathf.Clamp01(dustMask + 0.18f * (1f - v));

                    c = Color.Lerp(c, dustCol * (0.88f + n2 * 0.24f), dustMask * 0.90f);
                    float effSmooth = Mathf.Lerp(smoothnessVal * (0.85f + n1 * 0.25f), 0.05f, dustMask);
                    float effMetal = Mathf.Lerp(metallicVal, 0.02f, dustMask);

                    int idx = y * S + x;
                    hField[idx] = h + dustMask * n2 * 0.12f;
                    albPix[idx] = (Color32)new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);
                    mskPix[idx] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(effMetal * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(ao * 255f), 0, 255),
                        0,
                        (byte)Mathf.Clamp(Mathf.RoundToInt(effSmooth * 255f), 0, 255));
                }
            }

            albedo.SetPixels32(albPix);
            albedo.Apply(true, true);
            mask.SetPixels32(mskPix);
            mask.Apply(true, true);

            BakeNormalFromHeight(hField, S, 2.2f, normal);
        }

        static void BuildSolarPvTextures(out Texture2D albedo, out Texture2D normal, out Texture2D mask)
        {
            const int S = 256;
            albedo = new Texture2D(S, S, TextureFormat.RGBA32, true, false) { name = "FMV_SolarPV_Alb", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            normal = new Texture2D(S, S, TextureFormat.RGBA32, true, true) { name = "FMV_SolarPV_Nrm", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            mask = new Texture2D(S, S, TextureFormat.RGBA32, true, true) { name = "FMV_SolarPV_Msk", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };

            var hField = new float[S * S];
            var albPix = new Color32[S * S];
            var mskPix = new Color32[S * S];

            Color deepNavy = new Color(0.055f, 0.105f, 0.225f);
            Color busbar = new Color(0.46f, 0.52f, 0.60f);
            Color fineGrid = new Color(0.14f, 0.22f, 0.36f);
            Color lightDust = new Color(0.48f, 0.27f, 0.17f);

            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    bool majorX = (x % 32) == 0 || (x % 32) == 31;
                    bool majorY = (y % 64) == 0 || (y % 64) == 63;
                    bool subX = (x % 8) == 0;
                    float n = Mathf.PerlinNoise(x * 0.06f, y * 0.06f);

                    Color c = deepNavy * (0.90f + n * 0.22f);
                    float h = 0.5f;
                    float sm = 0.42f;
                    if (majorX || majorY) { c = busbar; h = 0.72f; sm = 0.55f; }
                    else if (subX) { c = fineGrid; h = 0.58f; }

                    // Subtle Martian dust film along edges
                    float dust = Mathf.Clamp01((n - 0.55f) * 0.55f);
                    c = Color.Lerp(c, lightDust, dust * 0.35f);
                    sm = Mathf.Lerp(sm, 0.12f, dust);

                    int idx = y * S + x;
                    hField[idx] = h;
                    albPix[idx] = (Color32)new Color(c.r, c.g, c.b, 1f);
                    mskPix[idx] = new Color32(64, 240, 0, (byte)Mathf.RoundToInt(sm * 255f));
                }
            }
            albedo.SetPixels32(albPix);
            albedo.Apply(true, true);
            mask.SetPixels32(mskPix);
            mask.Apply(true, true);
            BakeNormalFromHeight(hField, S, 1.8f, normal);
        }

        static void BuildRegolithTextures(string prefix, Color baseCol, out Texture2D albedo, out Texture2D normal)
        {
            const int S = 128;
            albedo = new Texture2D(S, S, TextureFormat.RGBA32, true, false) { name = prefix + "_Alb", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            normal = new Texture2D(S, S, TextureFormat.RGBA32, true, true) { name = prefix + "_Nrm", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var hField = new float[S * S];
            var albPix = new Color32[S * S];

            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S;
                    float v = y / (float)S;
                    float n1 = Mathf.PerlinNoise(u * 10f + 2.1f, v * 10f + 5.7f);
                    float n2 = Mathf.PerlinNoise(u * 32f + 9.3f, v * 32f + 1.4f);
                    float grit = n1 * 0.65f + n2 * 0.35f;
                    Color c = baseCol * (0.76f + grit * 0.48f);
                    int idx = y * S + x;
                    hField[idx] = grit;
                    albPix[idx] = (Color32)new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);
                }
            }
            albedo.SetPixels32(albPix);
            albedo.Apply(true, true);
            BakeNormalFromHeight(hField, S, 2.8f, normal);
        }

        static void BakeNormalFromHeight(float[] h, int s, float strength, Texture2D dst)
        {
            var pix = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                int ym = Mathf.Max(0, y - 1);
                int yp = Mathf.Min(s - 1, y + 1);
                for (int x = 0; x < s; x++)
                {
                    int xm = (x - 1 + s) % s;
                    int xp = (x + 1) % s;
                    float dx = (h[y * s + xp] - h[y * s + xm]) * strength;
                    float dy = (h[yp * s + x] - h[ym * s + x]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    pix[y * s + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f), 0, 255),
                        255);
                }
            }
            dst.SetPixels32(pix);
            dst.Apply(true, true);
        }

        static Texture2D BuildSoftSteamTexture()
        {
            const int S = 64;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = "FMV_SoftSteam", wrapMode = TextureWrapMode.Clamp };
            var pix = new Color32[S * S];
            for (int y = 0; y < S; y++)
            {
                float ny = (y / (float)(S - 1)) * 2f - 1f;
                for (int x = 0; x < S; x++)
                {
                    float nx = (x / (float)(S - 1)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float falloff = Mathf.Clamp01(1f - r);
                    falloff = falloff * falloff * (3f - 2f * falloff);
                    float wisp = 0.72f + 0.28f * Mathf.PerlinNoise(x * 0.14f + 4.2f, y * 0.14f + 8.7f);
                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(falloff * wisp * 255f), 0, 255);
                    pix[y * S + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(pix);
            tex.Apply(false, true);
            return tex;
        }

        static Mesh GetRockMesh()
        {
            if (cachedRockMesh != null) return cachedRockMesh;
            // Angular faceted low-poly Martian basalt boulder
            var verts = new Vector3[]
            {
                new Vector3(0f, 0.85f, 0f),
                new Vector3(0.95f, 0.25f, 0.15f),
                new Vector3(0.30f, 0.35f, 0.92f),
                new Vector3(-0.78f, 0.22f, 0.58f),
                new Vector3(-0.88f, 0.30f, -0.45f),
                new Vector3(0.18f, 0.28f, -0.95f),
                new Vector3(0.85f, -0.45f, 0.10f),
                new Vector3(0.25f, -0.45f, 0.82f),
                new Vector3(-0.70f, -0.45f, 0.50f),
                new Vector3(-0.78f, -0.45f, -0.40f),
                new Vector3(0.15f, -0.45f, -0.82f),
            };
            var tris = new int[]
            {
                0,2,1, 0,3,2, 0,4,3, 0,5,4, 0,1,5,
                1,2,7, 1,7,6,
                2,3,8, 2,8,7,
                3,4,9, 3,9,8,
                4,5,10, 4,10,9,
                5,1,6, 5,6,10
            };
            // Flat-shaded angular facets
            var flatV = new Vector3[tris.Length];
            var flatT = new int[tris.Length];
            var flatUv = new Vector2[tris.Length];
            for (int i = 0; i < tris.Length; i++)
            {
                flatV[i] = verts[tris[i]];
                flatT[i] = i;
                flatUv[i] = new Vector2(flatV[i].x * 0.5f + 0.5f, flatV[i].z * 0.5f + 0.5f);
            }
            var m = new Mesh { name = "FMVBasaltRock" };
            m.SetVertices(flatV);
            m.SetTriangles(flatT, 0);
            m.SetUVs(0, flatUv);
            m.RecalculateNormals();
            m.RecalculateBounds();
            m.RecalculateTangents();
            cachedRockMesh = m;
            return cachedRockMesh;
        }
    }
}
