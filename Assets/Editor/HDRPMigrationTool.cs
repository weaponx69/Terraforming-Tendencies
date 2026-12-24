using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

public static class HDRPMigrationTool
{
    private const string RpAssetPath = "Assets/Settings/HDRP_RPAsset.asset";
    private const string GlobalSettingsPath = "Assets/Settings/HDRenderPipelineGlobalSettings.asset";
    private const string MarsVolumePath = "Assets/Settings/HDRP_MarsVolumeProfile.asset";

    // Original URP shader GUIDs from URP 17.4.0
    private const string GuidUrpLit = "933532a4fcc9baf4fa0491de14d08ed7";
    private const string GuidUrpUnlit = "650dd9526735d5b46b79224bc6e94025";
    private const string GuidUrpParticlesUnlit = "0406db5a14f94604a8c57ccfbc9f3b46";
    private const string GuidUrpDecal = "9b4e681081e2b4c469111bb649e2f7ee";

    [MenuItem("Tools/HDRP/Run Full URP to HDRP Migration")]
    public static void RunFullMigration()
    {
        Debug.Log("[HDRP_MIGRATE] === Starting Full URP -> HDRP Migration ===");

        var rpAsset = CreateAndAssignPipelineAssets();
        var marsProfile = CreateMarsVolumeProfile();
        int upgradedMats = UpgradeMaterials();
        int updatedGraphs = UpgradeShaderGraphs();
        UpdateScenes(marsProfile);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[HDRP_MIGRATE] === Done: RPAsset={rpAsset != null}, UpgradedMats={upgradedMats}, UpdatedGraphs={updatedGraphs} ===");
    }

    private static HDRenderPipelineAsset CreateAndAssignPipelineAssets()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Settings"))
            AssetDatabase.CreateFolder("Assets", "Settings");

        var rpAsset = AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(RpAssetPath);
        if (rpAsset == null)
        {
            rpAsset = ScriptableObject.CreateInstance<HDRenderPipelineAsset>();
            rpAsset.name = "HDRP_RPAsset";
            AssetDatabase.CreateAsset(rpAsset, RpAssetPath);
        }

        // Tune RenderPipelineSettings for RTX 3050 8 GB VRAM via SerializedObject
        var so = new SerializedObject(rpAsset);
        var rpsProp = so.FindProperty("m_RenderPipelineSettings");
        if (rpsProp != null)
        {
            SetBool(rpsProp, "supportDecals", true);
            SetBool(rpsProp, "supportSSAO", true);
            SetBool(rpsProp, "supportSSR", true);
            SetBool(rpsProp, "supportVolumetrics", true);
            SetBool(rpsProp, "supportShadowMask", true);
            SetBool(rpsProp, "supportTransparentBackface", true);
            var shadowInit = rpsProp.FindPropertyRelative("hdShadowInitParams");
            if (shadowInit != null)
            {
                var pAtlas = shadowInit.FindPropertyRelative("punctualLightShadowAtlas.shadowAtlasResolution");
                if (pAtlas != null) pAtlas.intValue = 2048;
                var aAtlas = shadowInit.FindPropertyRelative("areaLightShadowAtlas.shadowAtlasResolution");
                if (aAtlas != null) aAtlas.intValue = 1024;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        EditorUtility.SetDirty(rpAsset);

        // Assign to GraphicsSettings.defaultRenderPipeline
        GraphicsSettings.defaultRenderPipeline = rpAsset;

        // Assign to every Quality Level
        int prevQuality = QualitySettings.GetQualityLevel();
        string[] qNames = QualitySettings.names;
        for (int i = 0; i < qNames.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = rpAsset;
        }
        QualitySettings.SetQualityLevel(prevQuality, false);

        // Ensure HDRenderPipelineGlobalSettings exists (internal class in HDRP 17.4) and lives at Assets/Settings/
        var gsType = typeof(HDRenderPipelineAsset).Assembly.GetType("UnityEngine.Rendering.HighDefinition.HDRenderPipelineGlobalSettings");
        var ensureMethod = gsType?.GetMethod("Ensure", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        UnityEngine.Object gs = ensureMethod?.Invoke(null, new object[] { true }) as UnityEngine.Object;
        if (gs != null)
        {
            string currentPath = AssetDatabase.GetAssetPath(gs);
            if (!string.IsNullOrEmpty(currentPath) && currentPath != GlobalSettingsPath)
            {
                if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(GlobalSettingsPath) == null)
                {
                    string err = AssetDatabase.MoveAsset(currentPath, GlobalSettingsPath);
                    if (string.IsNullOrEmpty(err))
                        Debug.Log($"[HDRP_MIGRATE] Moved GlobalSettings from {currentPath} to {GlobalSettingsPath}");
                    else
                        Debug.LogWarning($"[HDRP_MIGRATE] GlobalSettings stays at {currentPath} (move note: {err})");
                }
            }
            Debug.Log($"[HDRP_MIGRATE] GlobalSettings active at: {AssetDatabase.GetAssetPath(gs)}");
        }
        else
        {
            Debug.LogWarning("[HDRP_MIGRATE] HDRenderPipelineGlobalSettings.Ensure returned null.");
        }

        Debug.Log($"[HDRP_MIGRATE] Assigned HDRP_RPAsset to GraphicsSettings + {qNames.Length} Quality levels ({string.Join(", ", qNames)}).");
        return rpAsset;
    }

    private static void SetBool(SerializedProperty parent, string relName, bool val)
    {
        var p = parent.FindPropertyRelative(relName);
        if (p != null && p.propertyType == SerializedPropertyType.Boolean) p.boolValue = val;
    }

    private static VolumeProfile CreateMarsVolumeProfile()
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(MarsVolumePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, MarsVolumePath);
        }

        if (!profile.TryGet<VisualEnvironment>(out var visEnv))
            visEnv = profile.Add<VisualEnvironment>(true);
        visEnv.skyType.Override((int)SkyType.PhysicallyBased);
        visEnv.skyAmbientMode.Override(SkyAmbientMode.Dynamic);

        if (!profile.TryGet<PhysicallyBasedSky>(out var pbs))
            pbs = profile.Add<PhysicallyBasedSky>(true);
        pbs.groundTint.Override(new Color(0.45f, 0.22f, 0.14f, 1f));
        pbs.horizonTint.Override(new Color(0.88f, 0.56f, 0.38f, 1f));
        pbs.zenithTint.Override(new Color(0.62f, 0.38f, 0.28f, 1f));
        pbs.exposure.Override(0f);

        if (!profile.TryGet<Exposure>(out var exp))
            exp = profile.Add<Exposure>(true);
        exp.mode.Override(ExposureMode.Automatic);
        exp.limitMin.Override(9.5f);
        exp.limitMax.Override(14.5f);
        exp.compensation.Override(0f);

        if (!profile.TryGet<Tonemapping>(out var tm))
            tm = profile.Add<Tonemapping>(true);
        tm.mode.Override(TonemappingMode.ACES);

        if (!profile.TryGet<Bloom>(out var bloom))
            bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(1.2f);
        bloom.intensity.Override(0.18f);

        if (!profile.TryGet<Fog>(out var fog))
            fog = profile.Add<Fog>(true);
        fog.enabled.Override(true);
        fog.meanFreePath.Override(650f);
        fog.albedo.Override(new Color(0.75f, 0.48f, 0.35f, 1f));

        EditorUtility.SetDirty(profile);
        Debug.Log($"[HDRP_MIGRATE] Created/updated Mars VolumeProfile at {MarsVolumePath}");
        return profile;
    }

    private static int UpgradeMaterials()
    {
        var hdLit = Shader.Find("HDRP/Lit");
        var hdUnlit = Shader.Find("HDRP/Unlit");
        var hdDecal = Shader.Find("HDRP/Decal");

        if (hdLit == null || hdUnlit == null || hdDecal == null)
        {
            Debug.LogError($"[HDRP_MIGRATE] Missing HDRP shaders! Lit={hdLit != null} Unlit={hdUnlit != null} Decal={hdDecal != null}");
            return 0;
        }

        string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { "Assets" });
        int litCount = 0, unlitCount = 0, decalCount = 0, particleCount = 0;

        foreach (string guid in matGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".mat")) continue;

            string yaml = File.ReadAllText(path);
            Shader targetShader = null;
            string kind = null;
            if (yaml.Contains(GuidUrpLit)) { targetShader = hdLit; kind = "Lit"; }
            else if (yaml.Contains(GuidUrpUnlit)) { targetShader = hdUnlit; kind = "Unlit"; }
            else if (yaml.Contains(GuidUrpParticlesUnlit)) { targetShader = hdUnlit; kind = "ParticlesUnlit"; }
            else if (yaml.Contains(GuidUrpDecal)) { targetShader = hdDecal; kind = "Decal"; }

            if (targetShader == null) continue;

            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) continue;

            // Read old URP serialized properties via SerializedObject BEFORE swapping shader
            var so = new SerializedObject(mat);
            Color baseColor = ReadSavedColor(so, "_BaseColor", Color.white);
            Color emissionColor = ReadSavedColor(so, "_EmissionColor", Color.black);
            Texture baseMap = ReadSavedTex(so, "_BaseMap", out Vector2 baseScale, out Vector2 baseOffset);
            Texture bumpMap = ReadSavedTex(so, "_BumpMap", out _, out _);
            Texture emissionMap = ReadSavedTex(so, "_EmissionMap", out _, out _);
            float metallic = ReadSavedFloat(so, "_Metallic", 0f);
            float smoothness = ReadSavedFloat(so, "_Smoothness", 0.5f);
            float bumpScale = ReadSavedFloat(so, "_BumpScale", 1f);
            float surface = ReadSavedFloat(so, "_Surface", 0f);
            float blend = ReadSavedFloat(so, "_Blend", 0f);
            float alphaClip = ReadSavedFloat(so, "_AlphaClip", 0f);
            float cutoff = ReadSavedFloat(so, "_Cutoff", 0.5f);

            mat.shader = targetShader;

            if (kind == "Lit")
            {
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
                if (baseMap != null && mat.HasProperty("_BaseColorMap"))
                {
                    mat.SetTexture("_BaseColorMap", baseMap);
                    mat.SetTextureScale("_BaseColorMap", baseScale);
                    mat.SetTextureOffset("_BaseColorMap", baseOffset);
                }
                if (bumpMap != null && mat.HasProperty("_NormalMap"))
                {
                    mat.SetTexture("_NormalMap", bumpMap);
                    if (mat.HasProperty("_NormalScale")) mat.SetFloat("_NormalScale", bumpScale);
                }
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
                if (emissionColor.maxColorComponent > 0.001f || emissionMap != null)
                {
                    if (mat.HasProperty("_EmissiveColor")) mat.SetColor("_EmissiveColor", emissionColor);
                    if (mat.HasProperty("_EmissiveColorLDR")) mat.SetColor("_EmissiveColorLDR", emissionColor);
                    if (emissionMap != null && mat.HasProperty("_EmissiveColorMap"))
                        mat.SetTexture("_EmissiveColorMap", emissionMap);
                }
                ApplySurfaceAndBlend(mat, surface, blend, alphaClip, cutoff);
                litCount++;
            }
            else if (kind == "Unlit" || kind == "ParticlesUnlit")
            {
                if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", baseColor);
                if (baseMap != null && mat.HasProperty("_UnlitColorMap"))
                {
                    mat.SetTexture("_UnlitColorMap", baseMap);
                    mat.SetTextureScale("_UnlitColorMap", baseScale);
                    mat.SetTextureOffset("_UnlitColorMap", baseOffset);
                }
                ApplySurfaceAndBlend(mat, surface, blend, alphaClip, cutoff);
                if (kind == "Unlit") unlitCount++; else particleCount++;
            }
            else if (kind == "Decal")
            {
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
                if (baseMap != null && mat.HasProperty("_BaseColorMap"))
                    mat.SetTexture("_BaseColorMap", baseMap);
                decalCount++;
            }

            HDMaterial.ValidateMaterial(mat);
            EditorUtility.SetDirty(mat);
        }

        int total = litCount + unlitCount + particleCount + decalCount;
        Debug.Log($"[HDRP_MIGRATE] Upgraded {total} materials: Lit={litCount}, Unlit={unlitCount}, ParticlesUnlit={particleCount}, Decal={decalCount}");
        return total;
    }

    private static void ApplySurfaceAndBlend(Material mat, float surface, float blend, float alphaClip, float cutoff)
    {
        if (mat.HasProperty("_SurfaceType"))
            mat.SetFloat("_SurfaceType", surface > 0.5f ? 1f : 0f);
        if (surface > 0.5f)
        {
            float hdBlend = 0f;
            if (Mathf.Approximately(blend, 2f)) hdBlend = 1f;
            else if (Mathf.Approximately(blend, 1f)) hdBlend = 4f;
            if (mat.HasProperty("_BlendMode")) mat.SetFloat("_BlendMode", hdBlend);
        }
        if (alphaClip > 0.5f && mat.HasProperty("_AlphaCutoffEnable"))
        {
            mat.SetFloat("_AlphaCutoffEnable", 1f);
            if (mat.HasProperty("_AlphaCutoff")) mat.SetFloat("_AlphaCutoff", cutoff);
        }
    }

    private static Color ReadSavedColor(SerializedObject so, string propName, Color fallback)
    {
        var colors = so.FindProperty("m_SavedProperties.m_Colors");
        if (colors == null) return fallback;
        for (int i = 0; i < colors.arraySize; i++)
        {
            var el = colors.GetArrayElementAtIndex(i);
            if (el.FindPropertyRelative("first").stringValue == propName)
                return el.FindPropertyRelative("second").colorValue;
        }
        return fallback;
    }

    private static float ReadSavedFloat(SerializedObject so, string propName, float fallback)
    {
        var floats = so.FindProperty("m_SavedProperties.m_Floats");
        if (floats == null) return fallback;
        for (int i = 0; i < floats.arraySize; i++)
        {
            var el = floats.GetArrayElementAtIndex(i);
            if (el.FindPropertyRelative("first").stringValue == propName)
                return el.FindPropertyRelative("second").floatValue;
        }
        return fallback;
    }

    private static Texture ReadSavedTex(SerializedObject so, string propName, out Vector2 scale, out Vector2 offset)
    {
        scale = Vector2.one;
        offset = Vector2.zero;
        var texEnvs = so.FindProperty("m_SavedProperties.m_TexEnvs");
        if (texEnvs == null) return null;
        for (int i = 0; i < texEnvs.arraySize; i++)
        {
            var el = texEnvs.GetArrayElementAtIndex(i);
            if (el.FindPropertyRelative("first").stringValue == propName)
            {
                var sec = el.FindPropertyRelative("second");
                scale = sec.FindPropertyRelative("m_Scale").vector2Value;
                offset = sec.FindPropertyRelative("m_Offset").vector2Value;
                return sec.FindPropertyRelative("m_Texture").objectReferenceValue as Texture;
            }
        }
        return null;
    }

    private static int UpgradeShaderGraphs()
    {
        string[] graphs =
        {
            "Assets/Shaders/Explored Fog of War.shadergraph",
            "Assets/Shaders/Fog of War.shadergraph",
            "Assets/Shaders/Ghost Placement.shadergraph",
            "Assets/Shaders/Toon.shadergraph",
            "Assets/Shaders/Water.shadergraph"
        };
        int count = 0;
        foreach (string g in graphs)
        {
            if (File.Exists(g))
            {
                var sh = AssetDatabase.LoadAssetAtPath<Shader>(g);
                Debug.Log($"[HDRP_MIGRATE] ShaderGraph '{g}': loaded={sh != null}, hasErrors={(sh != null ? ShaderUtil.ShaderHasError(sh).ToString() : "N/A")}");
                count++;
            }
        }
        return count;
    }

    private static void UpdateScenes(VolumeProfile marsProfile)
    {
        string[] scenes = { "Assets/MainGame.unity", "Assets/Scenes/Boot.unity" };
        foreach (string scenePath in scenes)
        {
            if (!File.Exists(scenePath)) continue;
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            int missingRemoved = 0;
            int camsUpdated = 0;
            int lightsUpdated = 0;
            int fogObjectsFound = 0;

            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    var go = t.gameObject;
                    missingRemoved += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(go);

                    if (go.name.IndexOf("Fog", StringComparison.OrdinalIgnoreCase) >= 0)
                        fogObjectsFound++;

                    if (go.TryGetComponent<Camera>(out var cam))
                    {
                        cam.allowHDR = true;
                        if (!go.TryGetComponent<HDAdditionalCameraData>(out var hdCam))
                            hdCam = go.AddComponent<HDAdditionalCameraData>();
                        hdCam.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
                        if (cam.clearFlags == CameraClearFlags.Skybox)
                            hdCam.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
                        else if (cam.clearFlags == CameraClearFlags.SolidColor)
                            hdCam.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
                        else
                            hdCam.clearColorMode = HDAdditionalCameraData.ClearColorMode.None;
                        camsUpdated++;
                        Debug.Log($"[HDRP_MIGRATE] Scene '{scenePath}' Camera '{go.name}': clearFlags={cam.clearFlags}, targetTex={cam.targetTexture != null}");
                    }

                    if (go.TryGetComponent<Light>(out var light))
                    {
                        if (!go.TryGetComponent<HDAdditionalLightData>(out var hdLight))
                            hdLight = go.AddComponent<HDAdditionalLightData>();

                        if (light.type == LightType.Directional && light.intensity < 100f)
                        {
                            light.intensity = Mathf.Max(light.intensity, 1f) * 60000f;
                        }
                        else if ((light.type == LightType.Point || light.type == LightType.Spot) && light.intensity < 50f)
                        {
                            light.intensity = Mathf.Max(light.intensity, 1f) * 600f;
                        }
                        lightsUpdated++;
                        Debug.Log($"[HDRP_MIGRATE] Scene '{scenePath}' Light '{go.name}': type={light.type}, intensity={light.intensity}");
                    }
                }
            }

            if (scenePath == "Assets/MainGame.unity" && marsProfile != null)
            {
                Volume existingHdrpVol = null;
                foreach (var v in UnityEngine.Object.FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (v.gameObject.name == "Global HDRP Volume")
                    {
                        existingHdrpVol = v;
                    }
                    else if (v.isGlobal && v.sharedProfile != marsProfile)
                    {
                        v.enabled = false;
                        Debug.Log($"[HDRP_MIGRATE] Disabled legacy URP Global Volume on '{v.gameObject.name}'");
                    }
                }

                if (existingHdrpVol == null)
                {
                    var volGo = new GameObject("Global HDRP Volume");
                    existingHdrpVol = volGo.AddComponent<Volume>();
                }
                existingHdrpVol.isGlobal = true;
                existingHdrpVol.priority = 10f;
                existingHdrpVol.weight = 1f;
                existingHdrpVol.sharedProfile = marsProfile;
                existingHdrpVol.enabled = true;
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[HDRP_MIGRATE] Saved '{scenePath}': missingScriptsRemoved={missingRemoved}, cameras={camsUpdated}, lights={lightsUpdated}, fogNamedObjects={fogObjectsFound}");
        }
    }
}
