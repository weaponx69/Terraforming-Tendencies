using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace GameDevTV.RTS.Editor
{
    /// <summary>
    /// HGW-373: Configures Unity HDRP texture import settings (Albedo sRGB, NormalMap, Linear MaskMap, Emissive),
    /// generates real HDRP/Lit .mat assets, and remaps all 35 custom Mars building .fbx models to use them.
    /// </summary>
    public sealed class MarsBuildingsImporter : AssetPostprocessor
    {
        const string RootDir = "Assets/Resources/Models/MarsBuildings";
        const string TexDir  = RootDir + "/Textures";
        const string MatDir  = RootDir + "/Materials";

        void OnPreprocessTexture()
        {
            if (string.IsNullOrEmpty(assetPath) || !assetPath.StartsWith(TexDir, StringComparison.OrdinalIgnoreCase))
                return;

            var ti = assetImporter as TextureImporter;
            if (ti == null) return;

            string fn = Path.GetFileNameWithoutExtension(assetPath);
            ti.maxTextureSize = 1024;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Repeat;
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
            }
        }

        [MenuItem("HGW/Setup Mars PBR Building Materials & Remaps")]
        public static void SetupAll()
        {
            if (!Directory.Exists(MatDir))
                Directory.CreateDirectory(MatDir);

            // 1. Ensure all textures have correct HDRP import settings first
            string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { TexDir });
            foreach (string guid in texGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;
                string fn = Path.GetFileNameWithoutExtension(path);
                bool dirty = false;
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
                }
                if (dirty) ti.SaveAndReimport();
            }

            // 2. Build/update all 18 real HDRP/Lit materials
            Shader hdrpLit = Shader.Find("HDRP/Lit");
            if (hdrpLit == null)
            {
                Debug.LogError("[HGW-373] HDRP/Lit shader not found!");
                return;
            }

            var matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

            Material MakePbr(string matName, string texPrefix, Vector2 tiling, Color baseTint, float normalScale = 1.0f,
                             float emissiveIntensity = 0f, bool transparentGlass = false)
            {
                string matPath = $"{MatDir}/{matName}.mat";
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

                Texture2D alb  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{texPrefix}_Albedo.png");
                Texture2D nrm  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{texPrefix}_Normal.png");
                Texture2D mask = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{texPrefix}_MaskMap.png");
                Texture2D em   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{texPrefix}_Emissive.png");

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
                    mat.SetFloat("_SmoothnessRemapMin", 0.0f);
                    mat.SetFloat("_SmoothnessRemapMax", 1.0f);
                    mat.SetFloat("_AORemapMin", 0.25f);
                    mat.SetFloat("_AORemapMax", 1.0f);
                }

                if (em != null && emissiveIntensity > 0.001f)
                {
                    mat.SetTexture("_EmissiveColorMap", em);
                    mat.SetTextureScale("_EmissiveColorMap", tiling);
                    mat.SetColor("_EmissiveColor", Color.white * emissiveIntensity);
                    mat.SetFloat("_UseEmissiveIntensity", 1f);
                    mat.SetFloat("_EmissiveIntensity", emissiveIntensity);
                    mat.EnableKeyword("_EMISSIVE_COLOR_MAP");
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }

                if (transparentGlass)
                {
                    mat.SetFloat("_SurfaceType", 1f); // Transparent
                    mat.SetFloat("_BlendMode", 0f);   // Alpha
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
                    mat.SetFloat("_SurfaceType", 0f); // Opaque
                    mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = 2000;
                }

                EditorUtility.SetDirty(mat);
                matMap[matName] = mat;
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
                else
                {
                    mat.shader = hdrpLit;
                }
                mat.SetColor("_BaseColor", col);
                mat.SetFloat("_Metallic", 0.05f);
                mat.SetFloat("_Smoothness", 0.85f);
                mat.SetColor("_EmissiveColor", col * intensity);
                mat.SetFloat("_UseEmissiveIntensity", 1f);
                mat.SetFloat("_EmissiveIntensity", intensity);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                EditorUtility.SetDirty(mat);
                matMap[matName] = mat;
                return mat;
            }

            MakePbr("Mat_AerospaceHullWhite", "AerospaceHullWhite", new Vector2(1.5f, 1.5f), Color.white, 1.0f);
            MakePbr("Mat_BrushedTitanium",    "BrushedTitanium",    new Vector2(1.5f, 1.5f), Color.white, 1.0f);
            MakePbr("Mat_SinteredRegolith",   "SinteredRegolith",   new Vector2(1.5f, 1.5f), Color.white, 1.15f);
            MakePbr("Mat_IndustrialSteel",    "IndustrialSteel",    new Vector2(2.0f, 2.0f), Color.white, 1.0f);
            MakePbr("Mat_ArchitecturalGlass", "ArchitecturalGlass", new Vector2(1.5f, 1.5f), Color.white, 0.85f, emissiveIntensity: 3.5f);
            MakePbr("Mat_DomeGlass",          "ArchitecturalGlass", new Vector2(1.0f, 1.0f), new Color(0.68f, 0.84f, 0.94f, 0.36f), 0.4f, transparentGlass: true);
            MakePbr("Mat_SolarPhotovoltaic",  "SolarPhotovoltaic",  new Vector2(1.0f, 1.0f), Color.white, 0.9f);
            MakePbr("Mat_UrbanStoneTerrazzo", "UrbanStoneTerrazzo", new Vector2(1.5f, 1.5f), Color.white, 1.0f);
            MakePbr("Mat_SidewalkPavers",     "SidewalkPavers",     new Vector2(2.5f, 2.5f), Color.white, 1.1f);
            MakePbr("Mat_WarmTerraceWood",    "WarmTerraceWood",    new Vector2(2.0f, 2.0f), Color.white, 1.0f);
            MakePbr("Mat_MartianFoliage",     "MartianFoliage",     new Vector2(2.0f, 2.0f), Color.white, 1.15f);
            MakePbr("Mat_BronzeCivicCladding","BronzeCivicCladding",new Vector2(1.5f, 1.5f), Color.white, 1.0f);
            MakePbr("Mat_HazardAccent",       "HazardAccent",       new Vector2(1.5f, 1.5f), Color.white, 0.8f, emissiveIntensity: 0.9f);
            MakePbr("Mat_PlanterSoil",        "SinteredRegolith",   new Vector2(3.0f, 3.0f), new Color(0.38f, 0.25f, 0.16f, 1f), 1.0f);
            MakePbr("Mat_TreeBark",           "WarmTerraceWood",    new Vector2(3.0f, 3.0f), new Color(0.45f, 0.34f, 0.24f, 1f), 1.0f);

            MakeEmissive("Mat_WarmWindowGlow",  new Color(1.0f, 0.78f, 0.42f, 1f), 8.0f);
            MakeEmissive("Mat_CoolBeaconGlow",  new Color(0.55f, 0.88f, 1.0f, 1f), 10.0f);
            MakeEmissive("Mat_CivicGoldBeacon", new Color(1.0f, 0.84f, 0.48f, 1f), 14.0f);

            AssetDatabase.SaveAssets();

            // 3. Remap every FBX model in Assets/Resources/Models/MarsBuildings to our real HDRP/Lit materials
            string[] fbxFiles = Directory.GetFiles(RootDir, "*.fbx", SearchOption.TopDirectoryOnly);
            int remappedModels = 0;
            foreach (string fullPath in fbxFiles)
            {
                string assetPath = fullPath.Replace("\\", "/");
                var mi = AssetImporter.GetAtPath(assetPath) as ModelImporter;
                if (mi == null) continue;

                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                mi.materialLocation = ModelImporterMaterialLocation.External;
                mi.importCameras = false;
                mi.importLights = false;
                mi.isReadable = true;

                // Remap every known material name (and Blender duplicate suffixes just in case)
                foreach (var kv in matMap)
                {
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
                }
                mi.SaveAndReimport();
                remappedModels++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[HGW-373] MarsBuildingsImporter.SetupAll complete: {matMap.Count} HDRP/Lit materials, {remappedModels} FBX models remapped.");
        }
    }
}
