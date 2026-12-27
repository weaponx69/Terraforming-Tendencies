using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.Units
{
    /// <summary>
    /// Central runtime loader & instantiator for the 6 custom PBR Mars vehicle .fbx models
    /// (HDRP/Lit 2048 PBR maps) in Resources/Models/MarsVehicles/.
    /// </summary>
    public static class MarsCustomVehicleLibrary
    {
        public const string CustomVisualName = "MarsCustomVehicleVisual";
        const string ModelResPrefix = "Models/MarsVehicles/";
        const string MatResPrefix   = "Models/MarsVehicles/Materials/";

        static readonly Dictionary<string, GameObject> PrefabCache = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, Material> MatCache = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

        public static GameObject LoadPrefab(string vehicleName)
        {
            if (string.IsNullOrEmpty(vehicleName)) return null;
            if (PrefabCache.TryGetValue(vehicleName, out var cached) && cached != null)
                return cached;
            var loaded = Resources.Load<GameObject>(ModelResPrefix + vehicleName);
            if (loaded != null) PrefabCache[vehicleName] = loaded;
            else Debug.LogWarning($"[HGW] Missing custom vehicle model in Resources: {ModelResPrefix}{vehicleName}");
            return loaded;
        }

        public static Material LoadMaterial(string vehicleName)
        {
            if (string.IsNullOrEmpty(vehicleName)) return null;
            string matName = vehicleName.StartsWith("Mat_", StringComparison.OrdinalIgnoreCase)
                ? vehicleName
                : "Mat_" + vehicleName;
            if (MatCache.TryGetValue(matName, out var cached) && cached != null)
                return cached;
            var loaded = Resources.Load<Material>(MatResPrefix + matName);
            if (loaded != null) MatCache[matName] = loaded;
            return loaded;
        }

        static void EnsureHdrpMaterials(GameObject instance, string vehicleName)
        {
            if (instance == null) return;
            var fallback = LoadMaterial(vehicleName);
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
                        if (fallback != null) { mats[m] = fallback; changed = true; }
                    }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        /// <summary>
        /// Instantiate a custom vehicle FBX under parent with clean ground alignment (minY = 0) and HDRP/Lit materials.
        /// Note: all 6 vehicle FBXs are normalized to 2.0 units max length along their forward axis.
        /// </summary>
        public static GameObject SpawnVehicle(
            Transform parent, string vehicleName, Vector3 localPos, float yawDeg, float uniformScale,
            string instanceName = null)
        {
            var prefab = LoadPrefab(vehicleName);
            if (prefab == null) return null;
            var go = UnityEngine.Object.Instantiate(prefab, parent, false);
            go.name = string.IsNullOrEmpty(instanceName) ? CustomVisualName : instanceName;
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f) * prefab.transform.localRotation;
            go.transform.localScale = Vector3.one * uniformScale;
            EnsureHdrpMaterials(go, vehicleName);
            return go;
        }
    }
}
