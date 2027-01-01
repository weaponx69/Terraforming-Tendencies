using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace GameDevTV.RTS.Editor
{
    /// <summary>
    /// Configures Unity HDRP texture import settings (Albedo sRGB, NormalMap, Linear MaskMap, Emissive),
    /// generates real HDRP/Lit .mat assets, and remaps all 39 hard-surface Mars building .fbx models (+ 3 helpers)
    /// and 6 MV3D Mars vehicle .fbx models with zero missing/pink materials.
    /// </summary>
    public sealed class MarsBuildingsImporter : AssetPostprocessor
    {
        const string RootDir     = "Assets/Resources/Models/MarsBuildings";
        const string TexDir      = RootDir + "/Textures";
        const string MatDir      = RootDir + "/Materials";
        const string VehRootDir  = "Assets/Resources/Models/MarsVehicles";
        const string VehTexDir   = VehRootDir + "/Textures";
        const string VehMatDir   = VehRootDir + "/Materials";

        void OnPreprocessTexture()
        {
            if (string.IsNullOrEmpty(assetPath)) return;
            bool isBldTex = assetPath.StartsWith(TexDir, StringComparison.OrdinalIgnoreCase);
            bool isVehTex = assetPath.StartsWith(VehTexDir, StringComparison.OrdinalIgnoreCase);
            if (!isBldTex && !isVehTex) return;

            var ti = assetImporter as TextureImporter;
            if (ti == null) return;

            string fn = Path.GetFileNameWithoutExtension(assetPath);
            ti.maxTextureSize = 2048; // HGW-430: buildings keep 2048 source detail (was 1024)
            ti.mipmapEnabled = true;
            ti.wrapMode = isVehTex ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 8;

            if (fn.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase))
            {
                ti.textureType = TextureImporterType.NormalMap;
                ti.sRGBTexture = false;
            }
            else if (fn.EndsWith("_MaskMap", StringComparison.OrdinalIgnoreCase))
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
            }
            else
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                if (fn.IndexOf("leafcard", StringComparison.OrdinalIgnoreCase) >= 0)
                    ti.alphaIsTransparency = true;
            }
        }

        static void ConfigureTextureFolder(string dir, int maxSize, TextureWrapMode wrap)
        {
            if (!Directory.Exists(dir)) return;
            string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { dir });
            foreach (string guid in texGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;
                string fn = Path.GetFileNameWithoutExtension(path);
                bool dirty = false;
                if (ti.maxTextureSize != maxSize) { ti.maxTextureSize = maxSize; dirty = true; }
                if (ti.wrapMode != wrap) { ti.wrapMode = wrap; dirty = true; }
                if (fn.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase))
                {
                    if (ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
                    if (ti.sRGBTexture) { ti.sRGBTexture = false; dirty = true; }
                }
                else if (fn.EndsWith("_MaskMap", StringComparison.OrdinalIgnoreCase))
                {
                    if (ti.textureType != TextureImporterType.Default) { ti.textureType = TextureImporterType.Default; dirty = true; }
                    if (ti.sRGBTexture) { ti.sRGBTexture = false; dirty = true; }
                }
                else
                {
                    if (!ti.sRGBTexture) { ti.sRGBTexture = true; dirty = true; }
                    if (fn.IndexOf("leafcard", StringComparison.OrdinalIgnoreCase) >= 0 && !ti.alphaIsTransparency)
                    {
                        ti.alphaIsTransparency = true;
                        dirty = true;
                    }
                }
                if (dirty) ti.SaveAndReimport();
            }
        }

        static float BuildingGlobalScale(string modelName)
        {
            // Keep the 3 existing helper FBXs at their native scale
            if (modelName == "age4_sidewalk_plaza_block"
                || modelName == "age4_sidewalk_promenade"
                || modelName == "shared_wind_turbine_rotor")
                return 1.0f;

            // Our 39 hard-surface Blender buildings are normalized to max dimension = 2.0 units.
            // Scale them to match the game's world-unit architectural footprints:
            if (modelName.EndsWith("_command_hq", StringComparison.OrdinalIgnoreCase)) return 4.8f;
            if (modelName == "shared_wind_turbine_tower") return 4.3f;
            if (modelName == "age5_sky_spire" || modelName == "age5_grand_arcology") return 4.8f;
            if (modelName.StartsWith("age5_", StringComparison.OrdinalIgnoreCase)) return 4.2f;
            if (modelName.StartsWith("age4_", StringComparison.OrdinalIgnoreCase)) return 4.0f;
            if (modelName.StartsWith("age3_", StringComparison.OrdinalIgnoreCase)) return 3.6f;
            if (modelName == "shared_launchpad_airlock_hub" || modelName == "shared_magnetic_shield_gen") return 3.6f;
            if (modelName == "shared_qrf_station_rigid") return 3.0f;
            if (modelName == "age1_ice_greenhouse") return 3.0f;
            if (modelName == "age2_reactor_colony" || modelName == "age2_industrial_refinery") return 3.2f;
            return 2.8f;
        }

                        static Material MakeQrfPbr(
            string matFolder, string texFolder, string matName, string texPrefix,
            float normalScale, float emissiveIntensity, Color? emissiveTint,
            float aoMin, float smoothnessMin, float smoothnessMax)
        {
            Shader hdrpLit = Shader.Find("HDRP/Lit");
            string matPath = $"{matFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(hdrpLit) { name = matName };
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else mat.shader = hdrpLit;

            Texture2D alb  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/{texPrefix}_Albedo.png");
            Texture2D nrm  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/{texPrefix}_Normal.png");
            Texture2D mask = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/{texPrefix}_MaskMap.png");
            Texture2D em   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/{texPrefix}_Emissive.png");

            mat.SetColor("_BaseColor", Color.white);
            if (alb != null) { mat.SetTexture("_BaseColorMap", alb); mat.SetTextureScale("_BaseColorMap", Vector2.one); }
            if (nrm != null)
            {
                mat.SetTexture("_NormalMap", nrm);
                mat.SetTextureScale("_NormalMap", Vector2.one);
                mat.SetFloat("_NormalScale", normalScale);
                mat.EnableKeyword("_NORMALMAP");
                mat.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
            }
            if (mask != null)
            {
                mat.SetTexture("_MaskMap", mask);
                mat.SetTextureScale("_MaskMap", Vector2.one);
                mat.EnableKeyword("_MASKMAP");
                mat.SetFloat("_Metallic", 1.0f);
                mat.SetFloat("_MetallicRemapMin", 0.0f);
                mat.SetFloat("_MetallicRemapMax", 1.0f);
                mat.SetFloat("_SmoothnessRemapMin", smoothnessMin);
                mat.SetFloat("_SmoothnessRemapMax", smoothnessMax);
                mat.SetFloat("_AORemapMin", aoMin);
                mat.SetFloat("_AORemapMax", 1.0f);
            }
            if (emissiveIntensity > 0.001f)
            {
                Color ldr = emissiveTint ?? Color.white;
                if (em != null) { mat.SetTexture("_EmissiveColorMap", em); mat.SetTextureScale("_EmissiveColorMap", Vector2.one); mat.EnableKeyword("_EMISSIVE_COLOR_MAP"); }
                mat.SetColor("_EmissiveColorLDR", ldr);
                mat.SetColor("_EmissiveColor", ldr * emissiveIntensity);
                mat.SetFloat("_UseEmissiveIntensity", 1f);
                mat.SetFloat("_EmissiveIntensity", emissiveIntensity);
                mat.SetFloat("_EmissiveExposureWeight", 1.0f);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// HGW-430: (re)build the Age I matte 3D-printed material variants Mat_HS_age1_<suffix> from the
        /// Textures/Age1/HS_age1_<suffix>_* maps. Only the variant assets are written; the shared Mat_HS_*
        /// materials used by later Ages are not modified. Runtime assignment lives in MarsCustomBuildingLibrary.
        /// </summary>
        [MenuItem("HGW/Build Age I Matte Material Variants")]
        public static void BuildAge1MatteVariants()
        {
            string[] sufs = { "steel", "titanium", "white", "darkmetal", "gunmetal", "radiator", "kevlar", "ruststeel", "rotor" };
            Shader hdrpLit = Shader.Find("HDRP/Lit");
            int built = 0;
            foreach (string suf in sufs)
            {
                // The rotor variant reuses the Age I white printed maps (same pewter tone and layer lines).
                string prefix = $"{TexDir}/Age1/HS_age1_{(suf == "rotor" ? "white" : suf)}";
                foreach (string kind in new[] { "Albedo", "Normal", "MaskMap" })
                {
                    var ti = AssetImporter.GetAtPath($"{prefix}_{kind}.png") as TextureImporter;
                    if (ti == null) continue;
                    ti.maxTextureSize = 2048;
                    ti.wrapMode = TextureWrapMode.Repeat;
                    ti.filterMode = FilterMode.Trilinear;
                    ti.anisoLevel = 8;
                    if (kind == "Normal") { ti.textureType = TextureImporterType.NormalMap; ti.sRGBTexture = false; }
                    else if (kind == "MaskMap") { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = false; }
                    else { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = true; }
                    ti.SaveAndReimport();
                }
                string matPath = $"{MatDir}/Mat_HS_age1_{suf}.mat";
                var src = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/Mat_HS_{(suf == "rotor" ? "white" : suf)}.mat");
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = src != null ? new Material(src) : new Material(hdrpLit);
                    mat.name = $"Mat_HS_age1_{suf}";
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                var alb = AssetDatabase.LoadAssetAtPath<Texture2D>($"{prefix}_Albedo.png");
                var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{prefix}_Normal.png");
                var msk = AssetDatabase.LoadAssetAtPath<Texture2D>($"{prefix}_MaskMap.png");
                if (alb == null || nrm == null || msk == null) { Debug.LogError($"[HGW] Age I matte maps missing for {suf}"); continue; }
                mat.SetTexture("_BaseColorMap", alb);
                mat.SetTexture("_MainTex", alb);
                mat.SetTexture("_NormalMap", nrm);
                mat.SetTexture("_MaskMap", msk);
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_Metallic", 1.0f);
                mat.SetFloat("_MetallicRemapMin", 0.0f);
                mat.SetFloat("_MetallicRemapMax", 0.0f); // mask R is 0 as well: fully dielectric printed composite
                mat.SetFloat("_SmoothnessRemapMin", 0.0f);
                mat.SetFloat("_SmoothnessRemapMax", 1.0f); // mask A already authored in 0.12-0.28
                mat.SetFloat("_NormalScale", suf == "kevlar" ? 1.35f : 1.0f);
                mat.EnableKeyword("_MASKMAP");
                mat.EnableKeyword("_NORMALMAP");
                mat.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
                EditorUtility.SetDirty(mat);
                built++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[HGW] Built {built} Age I matte material variants.");
        }

        [MenuItem("HGW/Import Age I Ice Greenhouse PBR")]
        public static void SetupIceGreenhouse()
        {
            if (!Directory.Exists(MatDir)) Directory.CreateDirectory(MatDir);
            foreach (string suf in new[] { "icearch", "navy" })
            {
                foreach (string kind in new[] { "Albedo", "Normal", "MaskMap", "Emissive" })
                {
                    string tp = $"{TexDir}/HS_{suf}_{kind}.png";
                    var ti = AssetImporter.GetAtPath(tp) as TextureImporter;
                    if (ti == null) continue;
                    ti.maxTextureSize = 2048;
                    ti.wrapMode = TextureWrapMode.Repeat;
                    ti.filterMode = FilterMode.Trilinear;
                    ti.anisoLevel = 8;
                    if (kind == "Normal") { ti.textureType = TextureImporterType.NormalMap; ti.sRGBTexture = false; }
                    else if (kind == "MaskMap") { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = false; }
                    else { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = true; }
                    ti.SaveAndReimport();
                }
            }
            var map = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            map["icearch"] = MakeQrfPbr(MatDir, TexDir, "Mat_HS_icearch", "HS_icearch",
                normalScale: 1.25f, emissiveIntensity: 3.0f, emissiveTint: new Color(1.0f, 0.78f, 0.38f), // HGW-430: was 14
                aoMin: 0.45f, smoothnessMin: 0.25f, smoothnessMax: 0.72f);
            map["navy"] = MakeQrfPbr(MatDir, TexDir, "Mat_HS_navy", "HS_navy",
                normalScale: 1.15f, emissiveIntensity: 0f, emissiveTint: null,
                aoMin: 0.38f, smoothnessMin: 0.20f, smoothnessMax: 0.62f);

            foreach (string suf in new[] { "amber", "asphalt", "ledgreen", "concrete", "darkmetal", "steel", "titanium", "white", "glass" })
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/Mat_HS_{suf}.mat");
                if (m != null) map[suf] = m;
            }
            var solarM = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/Mat_HS_solar_dark.mat");
            if (solarM != null) map["solardark"] = solarM;

            AssetDatabase.SaveAssets();
            string fbxPath = $"{RootDir}/age1_ice_greenhouse.fbx";
            var mi = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (mi != null)
            {
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.importCameras = false;
                mi.importLights = false;
                mi.isReadable = true;
                mi.globalScale = BuildingGlobalScale("age1_ice_greenhouse");
                mi.useFileScale = true;
                mi.bakeAxisConversion = true;
                foreach (var kv in map)
                {
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), $"age1_ice_greenhouse_{kv.Key}"), kv.Value);
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
                }
                mi.SaveAndReimport();
                Debug.Log($"[HGW] Imported age1_ice_greenhouse.fbx with {map.Count} HDRP PBR material remaps.");
            }
            else Debug.LogError($"[HGW] Could not find ModelImporter at {fbxPath}");
        }

        [MenuItem("HGW/Import QRF Station Rigid PBR")]
        public static void SetupQrfStationRigid()
        {
            if (!Directory.Exists(MatDir)) Directory.CreateDirectory(MatDir);
            string[] newSufs = new[] { "amber", "amberbeacon", "asphalt", "ledgreen", "ledred", "navy", "sandbag", "tire" };
            foreach (string suf in newSufs)
            {
                foreach (string kind in new[] { "Albedo", "Normal", "MaskMap" })
                {
                    string tp = $"{TexDir}/HS_{suf}_{kind}.png";
                    var ti = AssetImporter.GetAtPath(tp) as TextureImporter;
                    if (ti == null) continue;
                    ti.maxTextureSize = 2048;
                    ti.wrapMode = TextureWrapMode.Repeat;
                    ti.filterMode = FilterMode.Trilinear;
                    ti.anisoLevel = 8;
                    if (kind == "Normal") { ti.textureType = TextureImporterType.NormalMap; ti.sRGBTexture = false; }
                    else if (kind == "MaskMap") { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = false; }
                    else { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = true; }
                    ti.SaveAndReimport();
                }
            }
            var map = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            foreach (string suf in newSufs)
            {
                float nScale = 1.0f, emInt = 0f, sMin = 0.0f, sMax = 1.0f;
                Color? emCol = null;
                switch (suf)
                {
                    case "amberbeacon": emInt = 14.0f; emCol = new Color(1.0f, 0.42f, 0.02f); sMin = 0.72f; break;
                    case "ledgreen":    emInt = 6.0f;  emCol = new Color(0.12f, 0.98f, 0.34f); sMin = 0.70f; break;
                    case "ledred":      emInt = 6.0f;  emCol = new Color(0.98f, 0.16f, 0.10f); sMin = 0.70f; break;
                    case "sandbag":     nScale = 1.40f; sMax = 0.25f; break;
                    case "asphalt":     sMax = 0.35f; break;
                    case "navy":        nScale = 1.15f; sMin = 0.18f; sMax = 0.62f; break;
                    case "amber":       sMin = 0.25f; sMax = 0.70f; break;
                }
                map[suf] = MakeQrfPbr(MatDir, TexDir, $"Mat_HS_{suf}", $"HS_{suf}",
                    nScale, emInt, emCol, aoMin: 0.30f, smoothnessMin: sMin, smoothnessMax: sMax);
            }
            string[] existingSufs = new[] { "concrete", "paving", "darkmetal", "steel", "gunmetal", "titanium", "white", "glass", "hazard", "floodlight" };
            foreach (string suf in existingSufs)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/Mat_HS_{suf}.mat");
                if (m != null) map[suf] = m;
            }
            AssetDatabase.SaveAssets();
            string fbxPath = $"{RootDir}/shared_qrf_station_rigid.fbx";
            var mi = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (mi != null)
            {
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.importCameras = false;
                mi.importLights = false;
                mi.isReadable = true;
                mi.globalScale = BuildingGlobalScale("shared_qrf_station_rigid");
                mi.useFileScale = true;
                mi.bakeAxisConversion = true;
                foreach (var kv in map)
                {
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), $"shared_qrf_station_rigid_{kv.Key}"), kv.Value);
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
                }
                mi.SaveAndReimport();
                Debug.Log($"[HGW] Imported shared_qrf_station_rigid.fbx with {map.Count} HDRP PBR material remaps.");
            }
            else Debug.LogError($"[HGW] Could not find ModelImporter at {fbxPath}");
        }

        [MenuItem("HGW/Setup Mars PBR Building & Vehicle Materials & Remaps")]
        public static void SetupAll()
        {
            if (!Directory.Exists(MatDir)) Directory.CreateDirectory(MatDir);
            // MarsVehicles removed (warped MV3D vehicles & space shuttle removed)

            // 1. Configure all building & vehicle textures for HDRP
            ConfigureTextureFolder(TexDir, 2048, TextureWrapMode.Repeat); // HGW-430: keep 2048 source detail (was 1024)
            ConfigureTextureFolder(VehTexDir, 2048, TextureWrapMode.Clamp);

            Shader hdrpLit = Shader.Find("HDRP/Lit");
            if (hdrpLit == null)
            {
                Debug.LogError("[HGW] HDRP/Lit shader not found!");
                return;
            }

            // Helper to create/update an HDRP/Lit material
            Material MakePbr(
                string matFolder, string texFolder, string matName, string texPrefix,
                Vector2 tiling, Color baseTint, float normalScale = 1.0f,
                float emissiveIntensity = 0f, Color? emissiveTint = null,
                bool transparentGlass = false, bool alphaCutoutDoubleSided = false,
                float aoMin = 0.25f, float smoothnessMin = 0.0f, float smoothnessMax = 1.0f)
            {
                string matPath = $"{matFolder}/{matName}.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(hdrpLit) { name = matName };
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                else
                {
                    mat.shader = hdrpLit;
                }

                Texture2D alb  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/{texPrefix}_Albedo.png");
                Texture2D nrm  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/{texPrefix}_Normal.png");
                Texture2D mask = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/{texPrefix}_MaskMap.png");
                Texture2D em   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/{texPrefix}_Emissive.png");

                mat.SetColor("_BaseColor", baseTint);
                if (alb != null)
                {
                    mat.SetTexture("_BaseColorMap", alb);
                    mat.SetTextureScale("_BaseColorMap", tiling);
                }
                if (nrm != null)
                {
                    mat.SetTexture("_NormalMap", nrm);
                    mat.SetTextureScale("_NormalMap", tiling);
                    mat.SetFloat("_NormalScale", normalScale);
                    mat.EnableKeyword("_NORMALMAP");
                    mat.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
                }
                if (mask != null)
                {
                    mat.SetTexture("_MaskMap", mask);
                    mat.SetTextureScale("_MaskMap", tiling);
                    mat.EnableKeyword("_MASKMAP");
                    mat.SetFloat("_Metallic", 1.0f);
                    mat.SetFloat("_MetallicRemapMin", 0.0f);
                    mat.SetFloat("_MetallicRemapMax", 1.0f);
                    mat.SetFloat("_SmoothnessRemapMin", smoothnessMin);
                    mat.SetFloat("_SmoothnessRemapMax", smoothnessMax);
                    mat.SetFloat("_AORemapMin", aoMin);
                    mat.SetFloat("_AORemapMax", 1.0f);
                }

                if (emissiveIntensity > 0.001f)
                {
                    Color ec = (emissiveTint ?? Color.white) * emissiveIntensity;
                    if (em != null)
                    {
                        mat.SetTexture("_EmissiveColorMap", em);
                        mat.SetTextureScale("_EmissiveColorMap", tiling);
                        mat.EnableKeyword("_EMISSIVE_COLOR_MAP");
                    }
                    mat.SetColor("_EmissiveColor", ec);
                    mat.SetFloat("_UseEmissiveIntensity", 1f);
                    mat.SetFloat("_EmissiveIntensity", emissiveIntensity);
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }
                else
                {
                    mat.SetColor("_EmissiveColor", Color.black);
                    mat.SetFloat("_EmissiveIntensity", 0f);
                    mat.DisableKeyword("_EMISSIVE_COLOR_MAP");
                }

                if (transparentGlass)
                {
                    mat.SetFloat("_SurfaceType", 1f);
                    mat.SetFloat("_BlendMode", 0f);
                    mat.SetFloat("_ZWrite", 0f);
                    mat.SetFloat("_TransparentZWrite", 0f);
                    mat.SetFloat("_Smoothness", 0.94f);
                    mat.SetFloat("_SmoothnessRemapMin", 0.85f);
                    mat.SetFloat("_SmoothnessRemapMax", 0.96f);
                    mat.SetFloat("_Metallic", 0.12f);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.EnableKeyword("_ENABLE_FOG_ON_TRANSPARENT");
                    mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    mat.renderQueue = 3000;
                }
                else
                {
                    mat.SetFloat("_SurfaceType", 0f);
                    mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = alphaCutoutDoubleSided ? 2450 : 2000;
                }

                if (alphaCutoutDoubleSided)
                {
                    mat.SetFloat("_AlphaCutoffEnable", 1f);
                    mat.SetFloat("_AlphaCutoff", 0.45f);
                    mat.SetFloat("_DoubleSidedEnable", 1f);
                    mat.SetFloat("_CullMode", 0f);
                    mat.SetFloat("_CullModeForward", 0f);
                    mat.EnableKeyword("_ALPHATEST_ON");
                    mat.EnableKeyword("_DOUBLESIDED_ON");
                }
                else
                {
                    mat.SetFloat("_AlphaCutoffEnable", 0f);
                    mat.DisableKeyword("_ALPHATEST_ON");
                }

                EditorUtility.SetDirty(mat);
                return mat;
            }

            Material MakeEmissive(string matName, Color col, float intensity)
            {
                string matPath = $"{MatDir}/{matName}.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(hdrpLit) { name = matName };
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                else mat.shader = hdrpLit;
                mat.SetColor("_BaseColor", col);
                mat.SetFloat("_Metallic", 0.05f);
                mat.SetFloat("_Smoothness", 0.85f);
                mat.SetColor("_EmissiveColor", col * intensity);
                mat.SetFloat("_UseEmissiveIntensity", 1f);
                mat.SetFloat("_EmissiveIntensity", intensity);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                EditorUtility.SetDirty(mat);
                return mat;
            }

            // 2A. Legacy 18 materials (for the 3 kept helper FBXs: age4 sidewalks + wind turbine rotor)
            var legacyMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            void AddLegacy(string m, string t, Vector2 til, Color c, float ns = 1f, float em = 0f, bool glass = false)
                => legacyMap[m] = MakePbr(MatDir, TexDir, m, t, til, c, ns, em, null, glass);

            AddLegacy("Mat_AerospaceHullWhite", "AerospaceHullWhite", new Vector2(1.5f, 1.5f), Color.white, 1.0f);
            AddLegacy("Mat_BrushedTitanium",    "BrushedTitanium",    new Vector2(1.5f, 1.5f), Color.white, 1.0f);
            AddLegacy("Mat_SinteredRegolith",   "SinteredRegolith",   new Vector2(1.5f, 1.5f), Color.white, 1.15f);
            AddLegacy("Mat_IndustrialSteel",    "IndustrialSteel",    new Vector2(2.0f, 2.0f), Color.white, 1.0f);
            AddLegacy("Mat_ArchitecturalGlass", "ArchitecturalGlass", new Vector2(1.5f, 1.5f), Color.white, 0.85f, 3.5f);
            AddLegacy("Mat_DomeGlass",          "ArchitecturalGlass", new Vector2(1.0f, 1.0f), new Color(0.68f, 0.84f, 0.94f, 0.36f), 0.4f, 0f, true);
            AddLegacy("Mat_SolarPhotovoltaic",  "SolarPhotovoltaic",  new Vector2(1.0f, 1.0f), Color.white, 0.9f);
            AddLegacy("Mat_UrbanStoneTerrazzo", "UrbanStoneTerrazzo", new Vector2(1.5f, 1.5f), Color.white, 1.0f);
            AddLegacy("Mat_SidewalkPavers",     "SidewalkPavers",     new Vector2(2.5f, 2.5f), Color.white, 1.1f);
            AddLegacy("Mat_WarmTerraceWood",    "WarmTerraceWood",    new Vector2(2.0f, 2.0f), Color.white, 1.0f);
            AddLegacy("Mat_MartianFoliage",     "MartianFoliage",     new Vector2(2.0f, 2.0f), Color.white, 1.15f);
            AddLegacy("Mat_BronzeCivicCladding","BronzeCivicCladding",new Vector2(1.5f, 1.5f), Color.white, 1.0f);
            AddLegacy("Mat_HazardAccent",       "HazardAccent",       new Vector2(1.5f, 1.5f), Color.white, 0.8f, 0.9f);
            AddLegacy("Mat_PlanterSoil",        "SinteredRegolith",   new Vector2(3.0f, 3.0f), new Color(0.38f, 0.25f, 0.16f, 1f), 1.0f);
            AddLegacy("Mat_TreeBark",           "WarmTerraceWood",    new Vector2(3.0f, 3.0f), new Color(0.45f, 0.34f, 0.24f, 1f), 1.0f);
            legacyMap["Mat_WarmWindowGlow"]  = MakeEmissive("Mat_WarmWindowGlow",  new Color(1.0f, 0.78f, 0.42f, 1f), 8.0f);
            legacyMap["Mat_CoolBeaconGlow"]  = MakeEmissive("Mat_CoolBeaconGlow",  new Color(0.55f, 0.88f, 1.0f, 1f), 10.0f);
            legacyMap["Mat_CivicGoldBeacon"] = MakeEmissive("Mat_CivicGoldBeacon", new Color(1.0f, 0.84f, 0.48f, 1f), 14.0f);

            // 2B. All 42 hard-surface building shared PBR materials (Mat_HS_<suffix>)
            string[] hsSuffixes = new[]
            {
                "amber", "amberbeacon", "asphalt", "bark", "concrete", "cyan_glow", "cypress", "darkmetal", "domeglass", "emerald",
                "floodlight", "glass", "gold", "gunmetal", "hazard", "icearch", "kevlar", "leaf", "leafcard",
                "leafdark", "leaflight", "ledgreen", "ledred", "lushgreen", "mars_rock", "moss_lichen", "navy", "paving", "pearl",
                "poly", "poolwater", "porthole", "radiator", "radwhite", "regolith3d", "ruststeel", "sandbag",
                "soil", "solar", "solar_dark", "spireglass", "steel", "strap", "timber", "tire", "titanium",
                "travertine", "warmwin", "water", "white", "wood"
            };

            var hsMatMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            foreach (string suf in hsSuffixes)
            {
                Color tint = Color.white;
                float nScale = 1.0f;
                float emInt = 0f;
                Color? emCol = null;
                bool glass = false;
                bool cutout = false;
                float sMin = 0.0f, sMax = 1.0f;

                switch (suf)
                {
                    case "kevlar":     nScale = 1.35f; break;
                    case "radiator":   nScale = 1.30f; break;
                    case "regolith3d": nScale = 1.45f; break;
                    case "domeglass":  tint = new Color(0.76f, 0.88f, 0.96f, 0.34f); nScale = 0.4f; glass = true; break;
                    case "poly":       tint = new Color(0.84f, 0.92f, 0.90f, 0.38f); nScale = 0.5f; glass = true; break;
                    case "leafcard":   cutout = true; sMax = 0.45f; break;
                    case "porthole":   emInt = 2.2f; emCol = new Color(1.0f, 0.72f, 0.28f); sMin = 0.65f; break;
                    case "warmwin":    emInt = 1.8f; emCol = new Color(1.0f, 0.76f, 0.36f); sMin = 0.60f; break;
                    case "cyan_glow":  emInt = 4.5f; emCol = new Color(0.35f, 0.88f, 1.0f); sMin = 0.70f; break;
                    case "floodlight": emInt = 5.0f; emCol = new Color(1.0f, 0.96f, 0.86f); sMin = 0.70f; break;
                    case "amberbeacon": emInt = 14.0f; emCol = new Color(1.0f, 0.42f, 0.02f); sMin = 0.72f; break;
                    case "ledgreen": emInt = 6.0f; emCol = new Color(0.12f, 0.98f, 0.34f); sMin = 0.70f; break;
                    case "ledred": emInt = 6.0f; emCol = new Color(0.98f, 0.16f, 0.10f); sMin = 0.70f; break;
                    case "sandbag": nScale = 1.40f; sMax = 0.25f; break;
                    case "asphalt": sMax = 0.35f; break;
                    case "navy": nScale = 1.15f; sMin = 0.18f; sMax = 0.62f; break;
                    case "amber": sMin = 0.25f; sMax = 0.70f; break;
                    case "icearch": nScale = 1.25f; emInt = 3.0f; emCol = new Color(1.0f, 0.78f, 0.38f); sMin = 0.25f; sMax = 0.72f; break;
                    case "glass":
                    case "spireglass":
                    case "poolwater":
                    case "water":      sMin = 0.70f; sMax = 0.96f; break;
                    case "solar_dark":
                    case "solar":      sMin = 0.55f; sMax = 0.92f; break;
                }

                hsMatMap[suf] = MakePbr(
                    MatDir, TexDir, $"Mat_HS_{suf}", $"HS_{suf}",
                    Vector2.one, tint, nScale, emInt, emCol, glass, cutout,
                    aoMin: 0.30f, smoothnessMin: sMin, smoothnessMax: sMax);
            }

            // 2C. All 6 MV3D Vehicle HDRP/Lit PBR materials (2048 maps)
            string[] vehicles = new[]
            {
                "veh_crew_shuttle", "veh_mars_maglev", "veh_drill_rig_truck",
                "veh_regolith_bulldozer", "veh_age1_cargo_rover_b", "veh_cargo_flatbed"
            };
            var vehMatMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(VehRootDir)) foreach (string v in vehicles)
            {
                vehMatMap[v] = MakePbr(
                    VehMatDir, VehTexDir, $"Mat_{v}", v,
                    Vector2.one, Color.white, normalScale: 0.75f,
                    aoMin: 0.42f, smoothnessMin: 0.08f, smoothnessMax: 0.88f);
            }

            AssetDatabase.SaveAssets();

            // 3. Remap every building FBX in Assets/Resources/Models/MarsBuildings
            string[] bFbxFiles = Directory.GetFiles(RootDir, "*.fbx", SearchOption.TopDirectoryOnly);
            int remappedBuildings = 0;
            foreach (string fullPath in bFbxFiles)
            {
                string assetPath = fullPath.Replace("\\", "/");
                string modelName = Path.GetFileNameWithoutExtension(assetPath);
                var mi = AssetImporter.GetAtPath(assetPath) as ModelImporter;
                if (mi == null) continue;

                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.importCameras = false;
                mi.importLights = false;
                mi.isReadable = true;
                mi.globalScale = BuildingGlobalScale(modelName);
                mi.useFileScale = true;
                bool isLegacyHelper = modelName == "age4_sidewalk_plaza_block"
                    || modelName == "age4_sidewalk_promenade"
                    || modelName == "shared_wind_turbine_rotor";
                mi.bakeAxisConversion = !isLegacyHelper;

                // Remap <modelName>_<suffix> -> Mat_HS_<suffix>
                foreach (var kv in hsMatMap)
                {
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), $"{modelName}_{kv.Key}"), kv.Value);
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
                }
                // Keep legacy remaps for helper FBXs
                foreach (var kv in legacyMap)
                {
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
                }
                mi.SaveAndReimport();
                remappedBuildings++;
            }

            // 4. Remap every vehicle FBX in Assets/Resources/Models/MarsVehicles
            string[] vFbxFiles = Directory.Exists(VehRootDir) ? Directory.GetFiles(VehRootDir, "*.fbx", SearchOption.TopDirectoryOnly) : Array.Empty<string>();
            int remappedVehicles = 0;
            foreach (string fullPath in vFbxFiles)
            {
                string assetPath = fullPath.Replace("\\", "/");
                string vehName = Path.GetFileNameWithoutExtension(assetPath);
                var mi = AssetImporter.GetAtPath(assetPath) as ModelImporter;
                if (mi == null) continue;

                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.importCameras = false;
                mi.importLights = false;
                mi.isReadable = true;
                mi.globalScale = 1.0f;
                mi.useFileScale = true;
                mi.bakeAxisConversion = true;

                if (vehMatMap.TryGetValue(vehName, out Material vmat))
                {
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), $"{vehName}_albedo"), vmat);
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), $"{vehName}_mat"), vmat);
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), vehName), vmat);
                }
                mi.SaveAndReimport();
                remappedVehicles++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 5. Strict verification pass: confirm ZERO null/pink/non-HDRP materials across all buildings & vehicles
            int verifiedModels = 0, badMaterials = 0;
            void VerifyFolder(string folder)
            {
                foreach (string fullPath in Directory.GetFiles(folder, "*.fbx", SearchOption.TopDirectoryOnly))
                {
                    string assetPath = fullPath.Replace("\\", "/");
                    var go = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                    if (go == null) { Debug.LogError($"[HGW] Failed to load FBX: {assetPath}"); badMaterials++; continue; }
                    verifiedModels++;
                    foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                    {
                        foreach (var m in r.sharedMaterials)
                        {
                            bool hasColor = m != null && ((m.HasProperty("_BaseColorMap") && m.GetTexture("_BaseColorMap") != null) || (m.HasProperty("_EmissiveIntensity") && m.GetFloat("_EmissiveIntensity") > 0.1f));
                            if (m == null || m.shader == null || m.shader.name != "HDRP/Lit" || !hasColor)
                            {
                                Debug.LogError($"[HGW] Non-HDRP/missing material on {assetPath} ({r.name}): {(m != null ? m.name + " / " + (m.shader != null ? m.shader.name : "null") : "NULL")}");
                                badMaterials++;
                            }
                        }
                    }
                }
            }
            VerifyFolder(RootDir);
            if (Directory.Exists(VehRootDir)) VerifyFolder(VehRootDir);

            Debug.Log($"[HGW] SetupAll COMPLETE: {hsMatMap.Count} building PBR mats + {legacyMap.Count} helper mats + {vehMatMap.Count} vehicle PBR mats | {remappedBuildings} building FBXs + {remappedVehicles} vehicle FBXs remapped | verified={verifiedModels}, badMaterials={badMaterials}");
        }

        [MenuItem("HGW/Audit Mars Models Orientation & Bounds")]
        public static void AuditAllModels()
        {
            var sb = new System.Text.StringBuilder();
            void InspectFolder(string folder)
            {
                sb.AppendLine("=== " + folder + " ===");
                string[] files = Directory.GetFiles(folder, "*.fbx", SearchOption.TopDirectoryOnly);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                foreach (string fullPath in files)
                {
                    string assetPath = fullPath.Replace((char)92, '/');
                    string name = Path.GetFileNameWithoutExtension(assetPath);
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                    if (prefab == null) { sb.AppendLine($"{name}: NULL"); continue; }
                    var mi = AssetImporter.GetAtPath(assetPath) as ModelImporter;
                    var rootRot = prefab.transform.localRotation.eulerAngles;
                    var rootScale = prefab.transform.localScale;
                    int childCount = prefab.transform.childCount;
                    string childRotStr = childCount > 0 ? prefab.transform.GetChild(0).localRotation.eulerAngles.ToString("F0") : "none";

                    // Measure bounds WITH prefab root rotation preserved
                    var goKeep = UnityEngine.Object.Instantiate(prefab);
                    goKeep.transform.position = Vector3.zero;
                    Bounds bKeep = new Bounds();
                    bool hasKeep = false;
                    foreach (var r in goKeep.GetComponentsInChildren<Renderer>(true))
                    {
                        if (!hasKeep) { bKeep = r.bounds; hasKeep = true; }
                        else bKeep.Encapsulate(r.bounds);
                    }
                    UnityEngine.Object.DestroyImmediate(goKeep);

                    // Measure bounds WITH localRotation overwritten to identity (current SpawnModel behavior)
                    var goId = UnityEngine.Object.Instantiate(prefab);
                    goId.transform.position = Vector3.zero;
                    goId.transform.rotation = Quaternion.identity;
                    Bounds bId = new Bounds();
                    bool hasId = false;
                    foreach (var r in goId.GetComponentsInChildren<Renderer>(true))
                    {
                        if (!hasId) { bId = r.bounds; hasId = true; }
                        else bId.Encapsulate(r.bounds);
                    }
                    UnityEngine.Object.DestroyImmediate(goId);

                    sb.AppendLine($"{name,-34} gs={mi?.globalScale:F2} bake={mi?.bakeAxisConversion} rootRot=({rootRot.x:F0},{rootRot.y:F0},{rootRot.z:F0}) ch={childCount} ch0Rot={childRotStr} | KEEP minY={bKeep.min.y:F2} sz=({bKeep.size.x:F1},{bKeep.size.y:F1},{bKeep.size.z:F1}) | ID minY={bId.min.y:F2} sz=({bId.size.x:F1},{bId.size.y:F1},{bId.size.z:F1})");

                    var matList = new List<string>();
                    foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
                    {
                        foreach (var m in r.sharedMaterials)
                        {
                            if (m == null) { matList.Add("NULL"); continue; }
                            string mp = AssetDatabase.GetAssetPath(m);
                            bool hasTex = m.HasProperty("_BaseColorMap") && m.GetTexture("_BaseColorMap") != null;
                            matList.Add($"{m.name}[{(mp.EndsWith(".mat") ? "MAT" : "EMBED")}:{(hasTex ? "TEX" : "NOTEX")}]");
                        }
                    }
                    sb.AppendLine($"  MAT_AUDIT {name}: {string.Join(", ", matList)}");
                }
            }
            InspectFolder(RootDir);
            if (Directory.Exists(VehRootDir)) InspectFolder(VehRootDir);
            string outPath = "/home/brian/hgw-suite/tmp/mars_model_audit.txt";
            Directory.CreateDirectory(Path.GetDirectoryName(outPath));
            File.WriteAllText(outPath, sb.ToString());
            Debug.Log("[HGW] Model audit written to " + outPath);
        }
    }
}
