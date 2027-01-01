using System;
using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using UnityEngine;

namespace GameDevTV.RTS.Units
{
    /// <summary>
    /// Central runtime loader & instantiator for all 39 custom hard-surface Mars building .fbx models (+ 3 helpers)
    /// with baked Unity HDRP/Lit PBR textures. Replaces procedural C# structure geometry across Ages I-V.
    /// </summary>
    public static class MarsCustomBuildingLibrary
    {
        public const string CustomVisualName = "MarsCustomBuildingVisual";
        const string ModelResPrefix = "Models/MarsBuildings/";
        const string MatResPrefix   = "Models/MarsBuildings/Materials/";

        static readonly Dictionary<string, GameObject> PrefabCache = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, Material> MatCache = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

        public static GameObject LoadPrefab(string modelName)
        {
            if (string.IsNullOrEmpty(modelName)) return null;
            if (PrefabCache.TryGetValue(modelName, out var cached) && cached != null)
                return cached;
            var loaded = Resources.Load<GameObject>(ModelResPrefix + modelName);
            // Age I pressurized inflatables live under Resources/InflatableBuildings (PK item 45).
            if (loaded == null && modelName.StartsWith("TT_Inflatable_", StringComparison.OrdinalIgnoreCase))
                loaded = Resources.Load<GameObject>(InflatableBuildingMeshes.ResourceFolder + modelName);
            if (loaded != null) PrefabCache[modelName] = loaded;
            else Debug.LogWarning($"[HGW] Missing custom building model in Resources: {ModelResPrefix}{modelName}");
            return loaded;
        }

        public static Material LoadMaterial(string matName)
        {
            if (string.IsNullOrEmpty(matName)) return null;
            string clean = matName.Split(' ')[0].Split('.')[0];
            if (MatCache.TryGetValue(clean, out var cached) && cached != null)
                return cached;
            var loaded = Resources.Load<Material>(MatResPrefix + clean);
            if (loaded == null)
            {
                // Try Mat_HS_<suffix> for <building>_<suffix> names
                int lastUnder = clean.LastIndexOf('_');
                if (lastUnder >= 0 && lastUnder + 1 < clean.Length)
                {
                    string suf = clean.Substring(lastUnder + 1);
                    loaded = Resources.Load<Material>(MatResPrefix + "Mat_HS_" + suf);
                }
            }
            if (loaded != null) MatCache[clean] = loaded;
            return loaded;
        }

        static void EnsureHdrpMaterials(GameObject instance)
        {
            if (instance == null) return;
            var renderers = instance.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = true;
                var mats = r.sharedMaterials;
                if (mats == null || mats.Length == 0) continue;
                bool changed = false;
                for (int m = 0; m < mats.Length; m++)
                {
                    var cur = mats[m];
                    if (cur == null || cur.shader == null || cur.shader.name != "HDRP/Lit")
                    {
                        string key = cur != null ? cur.name : "Mat_HS_white";
                        var rep = LoadMaterial(key) ?? LoadMaterial("Mat_HS_white") ?? LoadMaterial("Mat_AerospaceHullWhite");
                        if (rep != null)
                        {
                            mats[m] = rep;
                            changed = true;
                        }
                    }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        /// <summary>Instantiate a custom .fbx model cleanly at bottom-center Y=0 with given local position, yaw, and uniform scale.</summary>
        public static GameObject SpawnModel(Transform parent, string modelName, Vector3 localPos, float yawDeg, float uniformScale, string instanceName = null)
        {
            var prefab = LoadPrefab(modelName);
            if (prefab == null) return null;
            var go = UnityEngine.Object.Instantiate(prefab, parent, false);
            go.name = string.IsNullOrEmpty(instanceName) ? modelName : instanceName;
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f) * prefab.transform.localRotation;
            go.transform.localScale = Vector3.one * uniformScale;
            // HGW-394: the imported FBX root is pitched 90 deg, so its local Z is world up; stretch height only.
            if (string.Equals(modelName, "age3_dome_cluster_civic", StringComparison.OrdinalIgnoreCase))
            {
                var ls = go.transform.localScale;
                ls.z *= DomeClusterHeightStretch;
                go.transform.localScale = ls;
            }
            // HGW-416: age1_solar_array's tilted solar panel wing clipped into its inflatable power-conditioning module;
            // shift the solar panel assembly cleanly outward so it sits beside the module with zero clipping.
            if (string.Equals(modelName, "age1_solar_array", StringComparison.OrdinalIgnoreCase))
                FixAge1SolarArrayClipping(go);
            EnsureHdrpMaterials(go);
            ApplyAge1MatteMaterials(go);
            return go;
        }

        // HGW-430: Age I buildings get their own matte 3D-printed pewter material variants
        // (Mat_HS_age1_<suffix>, metallic 0, smoothness ~0.12-0.28, pewter-grey albedo, subtle layer lines).
        // The shared Mat_HS_* materials keep their metal sheen for Ages II-V. Assignment is per instance and
        // only while the colony's visual era is Age I, so shared models reused by later-Age era shells are untouched.
        static readonly string[] Age1MatteSuffixes = { "steel", "titanium", "white", "darkmetal", "gunmetal", "radiator", "kevlar", "ruststeel" };

        /// <summary>Editor visual-QC only: lets a Play session respawn the Age I colony with the original shared materials for a fair "before" shot.</summary>
        public static bool Age1MatteSwapDisabledForQc;

        // The wind turbine rotor kept an embedded FBX material (HDRP/Lit, grey 0.8, smoothness 0.5) instead of a shared Mat_HS asset.
        const string Age1RotorEmbeddedMaterial = "shared_wind_turbine_tower_white";
        const string Age1RotorVariant = "Mat_HS_age1_rotor";
        static readonly Dictionary<string, Material> Age1MatteMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        static bool age1MatteMapLoaded;

        public static bool IsAge1VisualEra()
        {
            var ctrl = MainGameController.Instance;
            if (ctrl != null && ctrl.Colony != null)
                return MainGameStarshipRetirement.ComputeVisualEra(ctrl.Colony) <= (int)MarsEra.FrontierLanding;
            return MainGameStarshipRetirement.VisualEra <= (int)MarsEra.FrontierLanding;
        }

        static void LoadAge1MatteMap()
        {
            if (age1MatteMapLoaded) return;
            age1MatteMapLoaded = true;
            foreach (string suf in Age1MatteSuffixes)
            {
                var variant = Resources.Load<Material>(MatResPrefix + "Mat_HS_age1_" + suf);
                if (variant != null) Age1MatteMap["Mat_HS_" + suf] = variant;
            }
            var rotor = Resources.Load<Material>(MatResPrefix + Age1RotorVariant);
            if (rotor != null) Age1MatteMap[Age1RotorEmbeddedMaterial] = rotor;
        }

        static void ApplyAge1MatteMaterials(GameObject instance)
        {
            if (instance == null || !Application.isPlaying) return;
            if (Age1MatteSwapDisabledForQc) return;
            if (!IsAge1VisualEra()) return;
            LoadAge1MatteMap();
            if (Age1MatteMap.Count == 0) return;
            foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                if (mats == null || mats.Length == 0) continue;
                bool changed = false;
                for (int m = 0; m < mats.Length; m++)
                {
                    var cur = mats[m];
                    if (cur == null) continue;
                    string key = cur.name;
                    if (Age1MatteMap.TryGetValue(key, out var variant) && variant != null)
                    {
                        mats[m] = variant;
                        changed = true;
                    }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        static Mesh cleanedAge1SolarArrayMesh;

        static void FixAge1SolarArrayClipping(GameObject go)
        {
            if (go == null) return;
            var mf = go.GetComponentInChildren<MeshFilter>(true);
            if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return;
            if (cleanedAge1SolarArrayMesh == null)
            {
                var src = mf.sharedMesh;
                var mr = mf.GetComponent<MeshRenderer>();
                int solarSub = -1;
                if (mr != null)
                {
                    for (int i = 0; i < mr.sharedMaterials.Length && i < src.subMeshCount; i++)
                    {
                        var mat = mr.sharedMaterials[i];
                        if (mat != null && mat.name.IndexOf("solar", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            solarSub = i;
                            break;
                        }
                    }
                }
                if (solarSub < 0) return;

                var clone = UnityEngine.Object.Instantiate(src);
                clone.name = src.name + "_HGW416_Clean";
                var verts = clone.vertices;
                var solarTris = clone.GetTriangles(solarSub);
                if (solarTris.Length == 0) return;
                var moveSet = new HashSet<int>(solarTris);
                var b5 = new Bounds(verts[solarTris[0]], Vector3.zero);
                for (int i = 0; i < solarTris.Length; i++) b5.Encapsulate(verts[solarTris[i]]);

                // Exclude inflatable module kevlar & orange strap submeshes so only the panel + its steel frame/backing move.
                var protectedSet = new HashSet<int>();
                if (mr != null)
                {
                    for (int s = 0; s < mr.sharedMaterials.Length && s < clone.subMeshCount; s++)
                    {
                        if (s == solarSub) continue;
                        var mat = mr.sharedMaterials[s];
                        string mn = mat != null ? mat.name : "";
                        if (mn.IndexOf("kevlar", StringComparison.OrdinalIgnoreCase) >= 0
                            || mn.IndexOf("strap", StringComparison.OrdinalIgnoreCase) >= 0
                            || mn.IndexOf("titanium", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            var pts = clone.GetTriangles(s);
                            for (int i = 0; i < pts.Length; i++) protectedSet.Add(pts[i]);
                        }
                    }
                }

                // Move frame & backing-strut vertices belonging to the solar panel assembly.
                const float pad = 0.18f;
                for (int s = 0; s < clone.subMeshCount; s++)
                {
                    if (s == solarSub) continue;
                    var ts = clone.GetTriangles(s);
                    for (int i = 0; i < ts.Length; i++)
                    {
                        int vi = ts[i];
                        if (protectedSet.Contains(vi)) continue;
                        Vector3 v = verts[vi];
                        if (v.x >= b5.min.x - pad && v.x <= b5.max.x + pad
                            && v.y >= b5.min.y - pad && v.y <= b5.max.y + pad
                            && v.z >= b5.min.z - pad && v.z <= b5.max.z + pad)
                        {
                            moveSet.Add(vi);
                        }
                    }
                }

                // In FBX local space, -Z is world up; shift panel cleanly outward in (+X, +Y) and slightly higher (-Z).
                Vector3 shift = new Vector3(1.18f, 0.92f, -0.22f);
                foreach (int vi in moveSet)
                    verts[vi] += shift;

                clone.vertices = verts;
                clone.RecalculateBounds();
                cleanedAge1SolarArrayMesh = clone;
            }
            mf.sharedMesh = cleanedAge1SolarArrayMesh;
        }

        /// <summary>
        /// Spawn the custom Wind Turbine tower (exported from Blender without its blades) plus the three blades
        /// as shared_wind_turbine_rotor, centered on the hub, on a "Wind Rotor" pivot whose local Z is the shaft.
        /// WindTurbineRotor spins that pivot in Play mode. One rotor, no baked blades, no runtime mesh splitting.
        /// </summary>
        public static GameObject SpawnWindTurbine(Transform parent, Vector3 localPos, float yawDeg, float scale)
        {
            var root = new GameObject("CustomWindTurbine");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;
            root.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            root.transform.localScale = Vector3.one * scale;

            var tower = SpawnModel(root.transform, "shared_wind_turbine_tower", Vector3.zero, 0f, 1.0f, "TurbineTower");
            Transform towerT = tower != null ? tower.transform : root.transform;
            // Hub of the baked blades, in the tower model's own space (Blender (0, -0.1565, 1.6866) as imported).
            Vector3 hub = TowerPointToLocal(towerT, TowerBladeHub);

            var rotor = new GameObject("Wind Rotor");
            rotor.transform.SetParent(towerT, false);
            rotor.transform.localPosition = hub;
            // Shaft runs along the model's Y (the blades are thin in Y).
            rotor.transform.localRotation = Quaternion.FromToRotation(Vector3.forward, Vector3.up);
            rotor.transform.localScale = Vector3.one;
            rotor.AddComponent<WindTurbineRotor>();

            var blades = SpawnModel(rotor.transform, "shared_wind_turbine_rotor", Vector3.zero, 0f, 1.0f, "TurbineBlades");
            if (blades != null)
            {
                // Match the tower's world orientation so the rotor stays in the vertical plane in front of the nacelle.
                // Multiplying by the prefab's own import rotation again tipped the rotor flat (one blade pointing back through the nacelle).
                blades.transform.rotation = towerT.rotation;
                blades.transform.localPosition = Vector3.zero;
            }
            return root;
        }

        /// <summary>Blade hub in the tower FBX's imported mesh space.</summary>
        static readonly Vector3 TowerBladeHub = new Vector3(0f, -0.672f, -7.252f);

        /// <summary>Convert a point in the tower mesh's local space into <paramref name="towerT"/> local space.</summary>
        static Vector3 TowerPointToLocal(Transform towerT, Vector3 meshPoint)
        {
            var mf = towerT.GetComponentInChildren<MeshFilter>();
            if (mf == null) return meshPoint;
            return towerT.InverseTransformPoint(mf.transform.TransformPoint(meshPoint));
        }


        /// <summary>HGW-394: Colony HQ footprint 9.6 u * 0.7083 = 6.80 u = 17.0 m (was ~25.4-27.6 m).</summary>
        public const float HqScale = 0.7083f;

        /// <summary>HGW-394: Age I Kilopower 4.925 u tall * 0.406 = 2.00 u = 5.0 m (was 11.33 m).</summary>
        public const float KilopowerScale = 0.406f;

        /// <summary>HGW-394: vertical stretch so the flat dome-cluster model reads as a real building, not a pancake.</summary>
        public const float DomeClusterHeightStretch = 1.55f;

        /// <summary>Resolve monumental Command Post / Government HQ model for the given visual era (0=Age I .. 4=Age V).</summary>
        public static GameObject SpawnHq(int era, Transform parent = null)
        {
            string model;
            float scale;
            if (era <= (int)MarsEra.FrontierLanding)
            {
                model = "age1_command_hq";
                scale = HqScale; // HGW-394: ~17.0 m footprint, inside the hub pad
            }
            else if (era <= (int)MarsEra.IndustrialOutposts)
            {
                model = "age2_command_hq";
                scale = HqScale; // HGW-394: ~17.0 m footprint, inside the hub pad
            }
            else if (era == (int)MarsEra.AtmosphericDawn)
            {
                model = "age3_command_hq";
                scale = HqScale; // HGW-394: ~17.0 m footprint, inside the hub pad
            }
            else if (era == (int)MarsEra.GreenFrontier)
            {
                model = "age4_command_hq";
                scale = HqScale; // HGW-394: ~17.0 m footprint, inside the hub pad
            }
            else
            {
                model = "age5_command_hq";
                scale = HqScale; // HGW-394: ~17.0 m footprint, inside the hub pad
            }

            var root = new GameObject(MainGameStarshipRetirement.HqName);
            if (parent != null) root.transform.SetParent(parent, false);
            SpawnModel(root.transform, model, Vector3.zero, 0f, scale, model);
            return root;
        }

        /// <summary>
        /// Age-selectable QRF Station visual: Age II+ uses the custom Blender rigid PBR firehouse
        /// (shared_qrf_station_rigid). Age I currently returns false to keep the procedural fallback
        /// until the dedicated inflatable Age I QRF Station model is dropped in here.
        /// </summary>
        public static bool ResolveQrfStationModel(int era, out string modelName, out float scale)
        {
            if (era >= (int)MarsEra.IndustrialOutposts)
            {
                modelName = "shared_qrf_station_rigid";
                scale = 0.88f;
                return true;
            }
            modelName = null;
            scale = 0.88f;
            return false;
        }

        /// <summary>Map every Age I / placed building name in Terraforming Tendencies to its dedicated custom .fbx model and world-unit scale.</summary>
        public static bool ResolveAge1Building(string rawName, out string modelName, out float scale, out bool isWind)
        {
            modelName = null;
            scale = 0.85f;
            isWind = false;
            if (string.IsNullOrEmpty(rawName)) return false;

            bool Has(string sub) => rawName.IndexOf(sub, StringComparison.OrdinalIgnoreCase) >= 0;

            if (Has("Cable")) return false;
            if (Has("QRF Station")) return ResolveQrfStationModel(MainGameStarshipRetirement.VisualEra, out modelName, out scale);
            if (Has("Wind")) { isWind = true; modelName = "shared_wind_turbine_tower"; scale = 0.82f; return true; }
            if (Has("Solar") && !Has("Greenhouse")) { modelName = "age1_solar_array"; scale = 0.86f; return true; }
            if (Has("Outdoor Farm") || Has("Urban Green Commons")) { modelName = "age4_openair_hydroponic_park"; scale = 0.72f; return true; }
            // Age I Solar Greenhouse is the pressurized inflatable, not the open framed age1_greenhouse.
            if (Has("Solar Greenhouse") || Has("Greenhouse")) { modelName = "age1_ice_greenhouse"; scale = 0.88f; return true; }
            if (Has("Bio-Dome") || Has("Greenery Dome") || Has("Biosphere")) { modelName = "age3_biodome_farm"; scale = 0.82f; return true; }
            if (Has("Lichen") || Has("Algae") || Has("Microbe")) { modelName = "shared_lichen_algae_spreader"; scale = 0.84f; return true; }
            if (Has("Subterranean") || Has("Lava Tube")) { modelName = "shared_subterranean_apartments"; scale = 0.82f; return true; }
            if (Has("Crew Quarter") || Has("Quarter") || Has("Barracks") || Has("Dorm")) { modelName = "infra_crew_quarters"; scale = 0.86f; return true; }
            if (Has("Habitat") || Has("Housing")) { modelName = "age1_habitat_outpost"; scale = 0.86f; return true; }
            if (Has("Colony Reactor")) { modelName = "age2_reactor_colony"; scale = 0.80f; return true; }
            if (Has("Kilopower")) { modelName = "age1_kilopower_reactor"; scale = KilopowerScale; return true; }
            if (Has("Small Nuclear") || Has("Nuclear Reactor")) { modelName = "age1_kilopower_reactor"; scale = 0.92f; return true; }
            if (Has("Magnetic Shield")) { modelName = "shared_magnetic_shield_gen"; scale = 0.82f; return true; }
            if (Has("Geothermal")) { modelName = "shared_geothermal_generator"; scale = 0.84f; return true; }
            if (Has("Deep-Core") || Has("Strip-Mine") || Has("Iron Ore") || Has("Mine")) { modelName = "shared_mining_extractor"; scale = 0.84f; return true; }
            // HGW-394: "Atmospheric Condenser" contains "Condenser" but is an atmosphere plant, not a water pump.
            if (Has("Atmospheric Condenser")) { modelName = "shared_atmosphere_o2_co2"; scale = 0.84f; return true; }
            if (Has("Water") || Has("Subglacial") || Has("Condenser") || Has("Aquifer")) { modelName = "shared_water_pump_extractor"; scale = 0.86f; return true; }
            if (Has("Atmosphere") || Has("Oxygen") || Has("CO2") || Has("Carbon Dioxide")) { modelName = "shared_atmosphere_o2_co2"; scale = 0.84f; return true; }
            if (Has("Sabatier") || Has("Gas Well")) { modelName = "age1_isru_extractor"; scale = 0.86f; return true; }
            if (Has("GHG") || Has("Regolith Processor") || Has("Refinery") || Has("Factory")) { modelName = "age2_industrial_refinery"; scale = 0.80f; return true; }
            if (Has("Heater") || Has("Waste Recycler") || Has("Recycler")) { modelName = "shared_heater_waste_recycler"; scale = 0.86f; return true; }
            if (Has("Science Lab") || Has("Research") || Has("Lab")) { modelName = "age3_dome_cluster_civic"; scale = 0.78f; return true; }
            // HGW-394: Spaceport used to fall through to the generic quonset fallback.
            if (Has("Spaceport")) { modelName = "shared_launchpad_airlock_hub"; scale = 0.76f; return true; }
            if (Has("Sector Command") || Has("Launch") || Has("Landing")) { modelName = "shared_launchpad_airlock_hub"; scale = 0.76f; return true; }
            if (Has("Storage") || Has("Warehouse") || Has("Depot") || Has("Quonset")) { modelName = "age1_quonset_storage"; scale = 0.88f; return true; }

            // Fallback: every structure gets a custom model (never procedural)
            modelName = "age1_quonset_storage";
            scale = 0.85f;
            return true;
        }

        /// <summary>Spawn an era-modernized custom .fbx shell for any building in Ages II-V.</summary>
        public static GameObject SpawnEraShell(string buildingName, int era, Transform parent)
        {
            var root = new GameObject(MainGameStarshipRetirement.ShellName);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            Vector3 ps = parent.lossyScale;
            root.transform.localScale = new Vector3(
                1f / Mathf.Max(0.01f, ps.x),
                1f / Mathf.Max(0.01f, ps.y),
                1f / Mathf.Max(0.01f, ps.z));

            string n = buildingName ?? "";
            bool Has(string sub) => n.IndexOf(sub, StringComparison.OrdinalIgnoreCase) >= 0;

            int seed = Mathf.Abs((parent.name.GetHashCode() * 31) ^ Mathf.RoundToInt(parent.position.x * 13f + parent.position.z * 29f));
            float yaw = (seed % 8) * 45f;

            // Power & specialized infrastructure preserved cleanly across all Ages
            if (Has("Wind"))
            {
                float s = era >= (int)MarsEra.GreenFrontier ? 1.05f : (era >= (int)MarsEra.AtmosphericDawn ? 0.96f : 0.88f);
                SpawnWindTurbine(root.transform, Vector3.zero, yaw, s);
                return root;
            }
            if (Has("Solar") && !Has("Greenhouse"))
            {
                SpawnModel(root.transform, "shared_solar_farm_modern", Vector3.zero, yaw, era >= (int)MarsEra.GreenFrontier ? 0.96f : 0.88f);
                return root;
            }
            if (Has("Nuclear") || Has("Reactor") || Has("Kilopower"))
            {
                SpawnModel(root.transform, era <= (int)MarsEra.FrontierLanding ? "age1_kilopower_reactor" : "age2_reactor_colony", Vector3.zero, yaw, (era <= (int)MarsEra.FrontierLanding && n.IndexOf("Kilopower", StringComparison.OrdinalIgnoreCase) >= 0) ? KilopowerScale : 0.92f);
                return root;
            }
            if (Has("Geothermal")) { SpawnModel(root.transform, "shared_geothermal_generator", Vector3.zero, yaw, 0.90f); return root; }
            if (Has("Magnetic"))   { SpawnModel(root.transform, "shared_magnetic_shield_gen", Vector3.zero, yaw, 0.90f); return root; }
            if (Has("Mine") || Has("Ore"))
            {
                SpawnModel(root.transform, "shared_mining_extractor", Vector3.zero, yaw, 0.90f);
                return root;
            }
            if (Has("Water") || Has("Subglacial") || Has("Aquifer")) { SpawnModel(root.transform, "shared_water_pump_extractor", Vector3.zero, yaw, 0.90f); return root; }
            // HGW-394: "Atmospheric Condenser" / "Carbon Dioxide Import Laser" never matched "Atmosphere" / "CO2".
            if (Has("Atmosphere") || Has("Atmospheric") || Has("Oxygen") || Has("CO2") || Has("Carbon Dioxide")) { SpawnModel(root.transform, "shared_atmosphere_o2_co2", Vector3.zero, yaw, 0.90f); return root; }
            // HGW-394: "Methanogenic Microbe Spreader" never matched "Lichen" / "Algae".
            if (Has("Lichen") || Has("Algae") || Has("Microbe")) { SpawnModel(root.transform, "shared_lichen_algae_spreader", Vector3.zero, yaw, 0.90f); return root; }
            // HGW-394: "Lava Tube Outpost" never matched "Subterranean".
            if (Has("Subterranean") || Has("Lava Tube")) { SpawnModel(root.transform, "shared_subterranean_apartments", Vector3.zero, yaw, 0.90f); return root; }
            if (Has("Heater") || Has("Recycler")) { SpawnModel(root.transform, "shared_heater_waste_recycler", Vector3.zero, yaw, 0.90f); return root; }
            // QRF Station: Age II+ uses the rigid Blender firehouse model; Age I stays on fallback.
            if (Has("QRF Station") && ResolveQrfStationModel(era, out string qrfModel, out float qrfScale)) { SpawnModel(root.transform, qrfModel, Vector3.zero, yaw, qrfScale); return root; }
            // HGW-394: Spaceport shares the launch pad / airlock hub model.
            if (Has("Launch") || Has("Landing") || Has("Sector Command") || Has("Spaceport")) { SpawnModel(root.transform, "shared_launchpad_airlock_hub", Vector3.zero, yaw, 0.85f); return root; }

            // HGW-394: Barracks follows the era habitat models; Urban Green Commons follows the era greenhouse / garden models.
            bool habitat = Has("Habitat") || Has("Quarter") || Has("Housing") || Has("Barracks") || Has("Dorm");
            bool greenhouse = Has("Greenhouse") || Has("Farm") || Has("Food") || Has("Hydroponic") || Has("Urban Green Commons");
            bool dome = Has("Dome") || Has("Biosphere");
            bool isru = Has("Refinery") || Has("Factory") || Has("Processor") || Has("Sabatier") || Has("Gas") || Has("GHG");
            bool civic = Has("Science") || Has("Lab") || Has("Research") || Has("School") || Has("University") || Has("Hospital") || Has("Civic");

            if (era <= (int)MarsEra.IndustrialOutposts)
            {
                // Age II — Sintered Regolith Outposts
                if (habitat) SpawnModel(root.transform, "age2_habitat_printed", Vector3.zero, yaw, 0.95f);
                else if (greenhouse || dome) SpawnModel(root.transform, "age2_greenhouse_industrial", Vector3.zero, yaw, 0.92f);
                else if (isru)
                {
                    SpawnModel(root.transform, "age2_industrial_refinery", Vector3.zero, yaw, 0.90f);
                }
                else SpawnModel(root.transform, "age2_habitat_printed", Vector3.zero, yaw, 0.88f);
            }
            else if (era == (int)MarsEra.AtmosphericDawn)
            {
                // Age III — Domed Settlements & Agriculture
                if (habitat || dome) SpawnModel(root.transform, "age3_geodesic_dome_hab", Vector3.zero, yaw, 0.94f);
                else if (greenhouse) SpawnModel(root.transform, "age3_biodome_farm", Vector3.zero, yaw, 0.92f);
                else if (isru) SpawnModel(root.transform, "age2_industrial_refinery", Vector3.zero, yaw, 0.90f);
                else SpawnModel(root.transform, "age3_dome_cluster_civic", Vector3.zero, yaw, 0.88f);
            }
            else if (era == (int)MarsEra.GreenFrontier)
            {
                // Age IV — Open-Air Martian Metropolis
                // HGW-394: ~13.0 m footprints so even a 45 deg yaw stays inside the 18.75 m pad spacing.
                float s = 0.88f;
                if (habitat)
                {
                    bool cyl = (seed & 1) == 0;
                    SpawnModel(root.transform, cyl ? "age4_cylindrical_arcology" : "age4_terraced_tower_hab", Vector3.zero, yaw, cyl ? 0.6662f : 0.6589f);
                }
                else if (dome)
                    SpawnModel(root.transform, "age3_geodesic_dome_hab", Vector3.zero, yaw, 0.7222f);
                else if (greenhouse)
                    SpawnModel(root.transform, "age4_openair_hydroponic_park", Vector3.zero, yaw, 0.65f);
                else if (isru)
                    SpawnModel(root.transform, "age2_industrial_refinery", Vector3.zero, yaw, 0.92f);
                else if (civic)
                    SpawnModel(root.transform, "age4_civic_science_pavilion", Vector3.zero, yaw, 0.65f);
                else
                {
                    bool pav = (seed % 3) == 0;
                    bool terr = (seed & 1) == 0;
                    SpawnModel(root.transform, pav ? "age4_civic_science_pavilion" : (terr ? "age4_terraced_tower_hab" : "age4_cylindrical_arcology"), Vector3.zero, yaw, pav ? 0.65f : (terr ? 0.6589f : 0.6662f));
                }
            }
            else
            {
                // Age V — Living World Metropolis (all 6 dedicated Age V landmark buildings!)
                // HGW-394: ~13.2 m footprints (45 deg yaw stays inside the 18.75 m pad spacing); height stays landmark-scale.
                float s = 0.94f;
                if (habitat)
                {
                    bool grand = (seed & 1) == 0;
                    SpawnModel(root.transform, grand ? "age5_grand_arcology" : "age5_sky_spire", Vector3.zero, yaw, grand ? 0.55f : 0.6123f);
                }
                else if (dome || greenhouse)
                    SpawnModel(root.transform, "age5_cathedral_garden", Vector3.zero, yaw, 0.6286f);
                else if (isru)
                    SpawnModel(root.transform, "age2_industrial_refinery", Vector3.zero, yaw, 0.92f);
                else if (civic)
                    SpawnModel(root.transform, (seed & 1) == 0 ? "age5_university_campus" : "age5_civic_plaza", Vector3.zero, yaw, 0.6286f);
                else
                {
                    bool plaza = (seed % 3) == 0;
                    bool grand = (seed & 1) == 0;
                    SpawnModel(root.transform, plaza ? "age5_civic_plaza" : (grand ? "age5_grand_arcology" : "age5_sky_spire"), Vector3.zero, yaw, plaza ? 0.6286f : (grand ? 0.55f : 0.6123f));
                }
            }

            return root;
        }
    }
}
