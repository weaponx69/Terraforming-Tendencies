using System;
using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using UnityEngine;

namespace GameDevTV.RTS.Units
{
    /// <summary>
    /// HGW-373: Central runtime loader &amp; instantiator for all 35 custom photorealistic Mars building .fbx models
    /// with baked Unity HDRP/Lit PBR textures. Replaces all procedural C# structure geometry across Ages I-V.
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
            if (loaded != null) PrefabCache[modelName] = loaded;
            else Debug.LogWarning($"[HGW-373] Missing custom building model in Resources: {ModelResPrefix}{modelName}");
            return loaded;
        }

        public static Material LoadMaterial(string matName)
        {
            if (string.IsNullOrEmpty(matName)) return null;
            string clean = matName.Split(' ')[0].Split('.')[0];
            if (MatCache.TryGetValue(clean, out var cached) && cached != null)
                return cached;
            var loaded = Resources.Load<Material>(MatResPrefix + clean);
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
                        string key = cur != null ? cur.name : "Mat_AerospaceHullWhite";
                        var rep = LoadMaterial(key) ?? LoadMaterial("Mat_AerospaceHullWhite");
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
            go.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            go.transform.localScale = Vector3.one * uniformScale;
            EnsureHdrpMaterials(go);
            return go;
        }

        /// <summary>
        /// Spawn the custom Wind Turbine tower + separated 3-blade spinning rotor mounted on "Wind Rotor"
        /// so WindTurbineRotor spins smoothly around local Z across all Ages.
        /// </summary>
        public static GameObject SpawnWindTurbine(Transform parent, Vector3 localPos, float yawDeg, float scale = 1.0f)
        {
            var root = new GameObject("WindTurbineCustom");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;
            root.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            root.transform.localScale = Vector3.one * scale;

            var tower = SpawnModel(root.transform, "shared_wind_turbine_tower", Vector3.zero, 0f, 1.0f, "TurbineTower");
            Vector3 hubPos = new Vector3(0f, 8.575f, 0.90f);
            if (tower != null)
            {
                var collar = tower.transform.Find("ShaftCollar");
                if (collar != null) hubPos = collar.localPosition + new Vector3(0f, 0f, 0.12f);
            }

            var hub = new GameObject("Wind Rotor");
            hub.transform.SetParent(root.transform, false);
            hub.transform.localPosition = hubPos;
            hub.transform.localRotation = Quaternion.identity;
            hub.AddComponent<WindTurbineRotor>();
            SpawnModel(hub.transform, "shared_wind_turbine_rotor", Vector3.zero, 0f, 1.0f, "TurbineBlades");
            return root;
        }

        /// <summary>Resolve monumental Command Post / Government HQ model for the given visual era (0=Age I .. 4=Age V).</summary>
        public static GameObject SpawnHq(int era, Transform parent = null)
        {
            string model;
            float scale;
            if (era <= (int)MarsEra.FrontierLanding)
            {
                model = "age1_command_hq";
                scale = 1.15f;
            }
            else if (era <= (int)MarsEra.IndustrialOutposts)
            {
                model = "age2_command_hq";
                scale = 1.12f;
            }
            else if (era == (int)MarsEra.AtmosphericDawn)
            {
                model = "age3_command_hq";
                scale = 1.08f;
            }
            else
            {
                model = "age4_command_hq";
                scale = era >= (int)MarsEra.LivingWorld ? 1.14f : 1.05f;
            }

            var root = new GameObject(MainGameStarshipRetirement.HqName);
            if (parent != null) root.transform.SetParent(parent, false);
            SpawnModel(root.transform, model, Vector3.zero, 0f, scale, model);
            return root;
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
            if (Has("Wind")) { isWind = true; modelName = "shared_wind_turbine_tower"; scale = 0.82f; return true; }
            if (Has("Solar") && !Has("Greenhouse")) { modelName = "age1_solar_array"; scale = 0.86f; return true; }
            if (Has("Outdoor Farm") || Has("Urban Green Commons")) { modelName = "age4_openair_hydroponic_park"; scale = 0.72f; return true; }
            if (Has("Solar Greenhouse") || Has("Greenhouse")) { modelName = "age1_greenhouse"; scale = 0.84f; return true; }
            if (Has("Bio-Dome") || Has("Greenery Dome") || Has("Biosphere")) { modelName = "age3_biodome_farm"; scale = 0.82f; return true; }
            if (Has("Lichen") || Has("Algae") || Has("Microbe")) { modelName = "shared_lichen_algae_spreader"; scale = 0.84f; return true; }
            if (Has("Subterranean") || Has("Lava Tube")) { modelName = "shared_subterranean_apartments"; scale = 0.82f; return true; }
            if (Has("Habitat") || Has("Quarter") || Has("Housing")) { modelName = "age1_habitat_outpost"; scale = 0.86f; return true; }
            if (Has("Colony Reactor")) { modelName = "age2_reactor_colony"; scale = 0.80f; return true; }
            if (Has("Kilopower") || Has("Small Nuclear") || Has("Nuclear Reactor")) { modelName = "age1_kilopower_reactor"; scale = 0.92f; return true; }
            if (Has("Magnetic Shield")) { modelName = "shared_magnetic_shield_gen"; scale = 0.82f; return true; }
            if (Has("Geothermal")) { modelName = "shared_geothermal_generator"; scale = 0.84f; return true; }
            if (Has("Deep-Core") || Has("Strip-Mine") || Has("Iron Ore") || Has("Mine")) { modelName = "shared_mining_extractor"; scale = 0.84f; return true; }
            if (Has("Water") || Has("Subglacial") || Has("Condenser") || Has("Aquifer")) { modelName = "shared_water_pump_extractor"; scale = 0.86f; return true; }
            if (Has("Atmosphere") || Has("Oxygen") || Has("CO2") || Has("Carbon Dioxide")) { modelName = "shared_atmosphere_o2_co2"; scale = 0.84f; return true; }
            if (Has("Sabatier") || Has("Gas Well")) { modelName = "age1_isru_extractor"; scale = 0.86f; return true; }
            if (Has("GHG") || Has("Regolith Processor") || Has("Refinery") || Has("Factory")) { modelName = "age2_industrial_refinery"; scale = 0.80f; return true; }
            if (Has("Heater") || Has("Waste Recycler") || Has("Recycler")) { modelName = "shared_heater_waste_recycler"; scale = 0.86f; return true; }
            if (Has("Science Lab") || Has("Research") || Has("Lab")) { modelName = "age3_dome_cluster_civic"; scale = 0.78f; return true; }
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
                string m = era >= (int)MarsEra.AtmosphericDawn ? "shared_solar_farm_modern" : "age1_solar_array";
                SpawnModel(root.transform, m, Vector3.zero, yaw, 0.92f);
                return root;
            }
            if (Has("Magnetic Shield")) { SpawnModel(root.transform, "shared_magnetic_shield_gen", Vector3.zero, yaw, 0.88f); return root; }
            if (Has("Geothermal")) { SpawnModel(root.transform, "shared_geothermal_generator", Vector3.zero, yaw, 0.88f); return root; }
            if (Has("Colony Reactor") || Has("Nuclear") || Has("Kilopower") || Has("Reactor"))
            {
                string m = (era >= (int)MarsEra.IndustrialOutposts || Has("Colony Reactor")) ? "age2_reactor_colony" : "age1_kilopower_reactor";
                SpawnModel(root.transform, m, Vector3.zero, yaw, 0.86f);
                return root;
            }
            if (Has("Deep-Core") || Has("Strip-Mine") || Has("Iron Ore") || Has("Mine")) { SpawnModel(root.transform, "shared_mining_extractor", Vector3.zero, yaw, 0.88f); return root; }
            if (Has("Water") || Has("Subglacial") || Has("Condenser") || Has("Aquifer")) { SpawnModel(root.transform, "shared_water_pump_extractor", Vector3.zero, yaw, 0.90f); return root; }
            if (Has("Atmosphere") || Has("Oxygen") || Has("CO2") || Has("Carbon Dioxide")) { SpawnModel(root.transform, "shared_atmosphere_o2_co2", Vector3.zero, yaw, 0.88f); return root; }
            if (Has("Heater") || Has("Waste Recycler")) { SpawnModel(root.transform, "shared_heater_waste_recycler", Vector3.zero, yaw, 0.88f); return root; }
            if (Has("Lichen") || Has("Algae") || Has("Microbe")) { SpawnModel(root.transform, "shared_lichen_algae_spreader", Vector3.zero, yaw, 0.88f); return root; }
            if (Has("Subterranean") || Has("Lava Tube")) { SpawnModel(root.transform, "shared_subterranean_apartments", Vector3.zero, yaw, 0.86f); return root; }

            bool greenhouse = Has("Greenhouse") || Has("Farm") || Has("Urban Green");
            bool dome = Has("Dome") || Has("Biosphere");
            bool habitat = Has("Habitat") || Has("Quarter") || Has("Housing");
            bool isru = Has("Sabatier") || Has("Gas") || Has("Processor") || Has("GHG") || Has("Refinery") || Has("Factory");
            bool civic = Has("Lab") || Has("Science") || Has("Research") || Has("School") || Has("Hospital") || Has("Med") || Has("Culture");

            if (era <= (int)MarsEra.IndustrialOutposts)
            {
                // Age II — Industrial Expansion
                if (habitat || dome) SpawnModel(root.transform, "age2_habitat_printed", Vector3.zero, yaw, 0.96f);
                else if (greenhouse) SpawnModel(root.transform, "age2_greenhouse_industrial", Vector3.zero, yaw, 0.88f);
                else if (isru) SpawnModel(root.transform, "age2_industrial_refinery", Vector3.zero, yaw, 0.86f);
                else SpawnModel(root.transform, "age1_quonset_storage", Vector3.zero, yaw, 0.96f);
            }
            else if (era == (int)MarsEra.AtmosphericDawn)
            {
                // Age III — Domed Settlements & Agriculture
                if (habitat || dome) SpawnModel(root.transform, "age3_geodesic_dome_hab", Vector3.zero, yaw, 0.94f);
                else if (greenhouse) SpawnModel(root.transform, "age3_biodome_farm", Vector3.zero, yaw, 0.92f);
                else if (isru) SpawnModel(root.transform, "age2_industrial_refinery", Vector3.zero, yaw, 0.90f);
                else SpawnModel(root.transform, "age3_dome_cluster_civic", Vector3.zero, yaw, 0.88f);
            }
            else
            {
                // Age IV & V — Open-Air Martian Metropolis (terraces, balconies, planters, curbed sidewalks!)
                bool age5 = era >= (int)MarsEra.LivingWorld;
                float s = age5 ? 0.92f : 0.84f;
                if (habitat)
                    SpawnModel(root.transform, (seed & 1) == 0 ? "age4_cylindrical_arcology" : "age4_terraced_tower_hab", Vector3.zero, yaw, s);
                else if (dome)
                    SpawnModel(root.transform, "age3_geodesic_dome_hab", Vector3.zero, yaw, age5 ? 1.02f : 0.95f);
                else if (greenhouse)
                    SpawnModel(root.transform, "age4_openair_hydroponic_park", Vector3.zero, yaw, s);
                else if (isru)
                    SpawnModel(root.transform, "age2_industrial_refinery", Vector3.zero, yaw, 0.92f);
                else if (civic)
                    SpawnModel(root.transform, "age4_civic_science_pavilion", Vector3.zero, yaw, s);
                else
                    SpawnModel(root.transform, (seed % 3) == 0 ? "age4_civic_science_pavilion" : ((seed & 1) == 0 ? "age4_terraced_tower_hab" : "age4_cylindrical_arcology"), Vector3.zero, yaw, s);
            }

            return root;
        }
    }
}
