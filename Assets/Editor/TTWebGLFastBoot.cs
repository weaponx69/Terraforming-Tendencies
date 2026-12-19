// WebGL fast boot build (PK high-priority item, 2026-12-13). Run in the web-build copy only: it temporarily moves the
// gameplay Resources folders into Addressables, builds the bundles and the Boot-scene-only player, then moves them back.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class TTWebGLFastBoot
{
    public const string BootScene = "Assets/Scenes/Boot.unity";
    const string GameplayScene = "Assets/MainGame.unity";
    const string Stash = "Assets/_WebGLBundledResources";
    // Kept in Resources (out.data): what the title menu needs before the bundles arrive.
    // TT/ holds WebGLUnlit.shader — must stay in Boot .data so Starship materials never hit new Material(null).
    static readonly string[] KeepInMainResources = { "Fonts & Materials", "GameConfiguration.asset", "Audio/Music", "TT" };
    static readonly string[] ExtraResourceRoots = { "Assets/Models/Colonists/Colonist/Resources", "Assets/Models/Buildings/CommandPost/Resources" };

    [MenuItem("Tools/Terraforming/WebGL/Create Boot Scene")]
    public static void EnsureBootScene()
    {
        if (File.Exists(BootScene)) return;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.03f, 0.06f, 0.14f, 1f);
        camGo.AddComponent<AudioListener>();
        new GameObject("Main Menu").AddComponent<GameDevTV.RTS.UI.MainMenuUI>();
        EditorSceneManager.SaveScene(scene, BootScene);
        AssetDatabase.SaveAssets();
    }

    public static void Build()
    {
        string outDir = System.Environment.GetEnvironmentVariable("TT_WEB_OUT");
        if (string.IsNullOrEmpty(outDir)) outDir = "/home/brian/.cache/grok-survey/tt-webbuild/out-fastboot";
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        // IndexedDB was serving the previous player after a refresh, so shader and input fixes never arrived.
        PlayerSettings.WebGL.dataCaching = false;
        PlayerSettings.WebGL.threadsSupport = false;
        PlayerSettings.WebGL.template = "PROJECT:TerraformingTendencies";
        PlayerSettings.WebGL.initialMemorySize = 256;
        PlayerSettings.WebGL.maximumMemorySize = 4096;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        if (System.Environment.GetEnvironmentVariable("TT_DIAG") == "1") PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.FullWithStacktrace; // diagnostic builds only
        PlayerSettings.defaultWebScreenWidth = 1280;
        PlayerSettings.defaultWebScreenHeight = 720;
        PlayerSettings.runInBackground = true;
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.High);

        EnsureBootScene();
        byte[] graphicsBackup = File.ReadAllBytes("ProjectSettings/GraphicsSettings.asset");
        AddAlwaysIncludedShaders();
        var moves = new List<(string from, string to)>();
        bool ok = false;
        try
        {
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            settings.BuildRemoteCatalog = false;
            settings.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.DoNotBuildWithPlayer;
            var sceneGroup = MakeGroup(settings, "TT Gameplay Scene");
            var resGroup = MakeGroup(settings, "TT Gameplay Resources");

            var sceneEntry = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(GameplayScene), sceneGroup, false, false);
            sceneEntry.address = GameDevTV.RTS.Utilities.TTFastBoot.GameplayKey;

            // Move gameplay Resources out (GUIDs stay, so every reference survives) and register each file by its Resources path.
            int n = 0;
            MoveTree("Assets/Resources", Stash + "/Main", "", KeepInMainResources, moves);
            for (int i = 0; i < ExtraResourceRoots.Length; i++)
                if (AssetDatabase.IsValidFolder(ExtraResourceRoots[i])) MoveTree(ExtraResourceRoots[i], Stash + "/Extra" + i, "", new string[0], moves);
            AssetDatabase.Refresh();
            foreach (var (from, to) in moves)
            {
                foreach (var file in FilesUnder(to))
                {
                    string rel = from.Substring(from.IndexOf("/Resources/") + "/Resources/".Length) + file.Substring(to.Length);
                    string address = Path.ChangeExtension(rel, null).Replace('\\', '/');
                    var guid = AssetDatabase.AssetPathToGUID(file);
                    if (string.IsNullOrEmpty(guid)) continue;
                    var e = settings.CreateOrMoveEntry(guid, resGroup, false, false);
                    e.address = address;
                    e.SetLabel(GameDevTV.RTS.Utilities.TTFastBoot.ResLabel, true, true, false);
                    if (AssetImporter.GetAtPath(file) is TextureImporter ti && ti.textureType == TextureImporterType.Sprite)
                        e.SetLabel(GameDevTV.RTS.Utilities.TTFastBoot.SpriteLabel, true, true, false);
                    n++;
                }
            }
            settings.SetDirty(AddressableAssetSettings.ModificationEvent.BatchModification, null, true, true);
            AssetDatabase.SaveAssets();
            Debug.Log($"TTWEB addressable resources: {n} files from {moves.Count} folders/files");

            AddressableAssetSettings.CleanPlayerContent();
            AddressableAssetSettings.BuildPlayerContent(out AddressablesPlayerBuildResult ar);
            Debug.Log($"TTWEB addressables error='{ar.Error}' duration={ar.Duration}");
            if (!string.IsNullOrEmpty(ar.Error)) throw new System.Exception("Addressables build failed: " + ar.Error);

            if (System.Environment.GetEnvironmentVariable("TT_BUNDLES_ONLY") == "1") { ok = true; return; }
            var opts = new BuildPlayerOptions { scenes = new[] { BootScene }, locationPathName = outDir, target = BuildTarget.WebGL, options = BuildOptions.None };
            BuildReport r = BuildPipeline.BuildPlayer(opts);
            Debug.Log($"TTWEB result={r.summary.result} size={r.summary.totalSize} errors={r.summary.totalErrors} time={r.summary.totalTime}");
            foreach (var step in r.steps)
                foreach (var m in step.messages)
                    if (m.type == LogType.Error || m.type == LogType.Exception) Debug.Log("TTWEB ERR " + m.content);
            ok = r.summary.result == BuildResult.Succeeded;
            if (ok) CacheBustIndex(outDir);
        }
        catch (System.Exception ex) { Debug.LogError("TTWEB EXCEPTION " + ex); }
        finally
        {
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings != null)
                foreach (var g in settings.groups.Where(g => g != null && g.Name.StartsWith("TT Gameplay")).ToList()) settings.RemoveGroup(g);
            for (int i = moves.Count - 1; i >= 0; i--)
            {
                string err = AssetDatabase.MoveAsset(moves[i].to, moves[i].from);
                if (!string.IsNullOrEmpty(err)) Debug.LogError("TTWEB restore failed " + moves[i].to + ": " + err);
            }
            if (AssetDatabase.IsValidFolder(Stash)) AssetDatabase.DeleteAsset(Stash);
            File.WriteAllBytes("ProjectSettings/GraphicsSettings.asset", graphicsBackup); // undo the temporary Always Included Shaders
            AssetDatabase.Refresh();
            AssetDatabase.SaveAssets();
        }
        if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
    }

    // Game code calls Shader.Find by name. In the Boot-only player those shaders would only exist inside the bundles, where
    // Shader.Find cannot see them, so they ride along in the main data as Always Included Shaders (build-time only, restored after).
    static readonly string[] FindShaderNames =
    {
        "Universal Render Pipeline/Unlit", "Universal Render Pipeline/Lit", "Universal Render Pipeline/Simple Lit",
        "Universal Render Pipeline/Particles/Unlit", "Universal Render Pipeline/Terrain/Lit", "Standard", "Unlit/Color",
        "Unlit/Transparent", "Sprites/Default", "UI/Default",
        "Hidden/TT/ClimateSkybox", "Skybox/Procedural", "Nature/Terrain/Standard",
        "Legacy Shaders/Transparent/Diffuse", "Transparent/Diffuse",
        "TT/WebGLUnlit"
        // Do NOT list Hidden/Internal-* here: they are HideFlags.DontSave and fail
        // Building Resources/unity_builtin_extra (WebGL player write error).
    };

    static void AddAlwaysIncludedShaders()
    {
        var gs = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
        var so = new SerializedObject(gs);
        var arr = so.FindProperty("m_AlwaysIncludedShaders");
        foreach (var n in FindShaderNames)
        {
            var sh = Shader.Find(n);
            if (sh == null) { Debug.Log("TTWEB shader not found (skipped): " + n); continue; }
            bool have = false;
            for (int i = 0; i < arr.arraySize; i++) if (arr.GetArrayElementAtIndex(i).objectReferenceValue == sh) have = true;
            if (have) continue;
            arr.arraySize++;
            arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = sh;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
        Debug.Log("TTWEB always-included shaders: " + arr.arraySize);
    }

    static void CacheBustIndex(string outDir)
    {
        string index = Path.Combine(outDir, "index.html");
        if (!File.Exists(index)) return;
        string v = System.DateTime.UtcNow.ToString("yyyyMMddHHmmss");
        string t = File.ReadAllText(index);
        t = t.Replace("out-fastboot.loader.js", "out-fastboot.loader.js?v=" + v);
        t = t.Replace("out-fastboot.data.unityweb", "out-fastboot.data.unityweb?v=" + v);
        t = t.Replace("out-fastboot.framework.js.unityweb", "out-fastboot.framework.js.unityweb?v=" + v);
        t = t.Replace("out-fastboot.wasm.unityweb", "out-fastboot.wasm.unityweb?v=" + v);
        File.WriteAllText(index, t);
        Debug.Log("TTWEB cache bust v=" + v);
    }

    static AddressableAssetGroup MakeGroup(AddressableAssetSettings settings, string name)
    {
        var g = settings.FindGroup(name);
        if (g != null) settings.RemoveGroup(g);
        g = settings.CreateGroup(name, false, false, true, null, typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
        var s = g.GetSchema<BundledAssetGroupSchema>();
        s.BuildPath.SetVariableByName(settings, AddressableAssetSettings.kLocalBuildPath);
        s.LoadPath.SetVariableByName(settings, AddressableAssetSettings.kLocalLoadPath);
        s.Compression = BundledAssetGroupSchema.BundleCompressionMode.LZ4;
        s.BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackTogether;
        s.UseAssetBundleCache = false;
        return g;
    }

    // Moves every child of srcRoot into dstRoot except the keep paths (folders that contain a keep path are walked into).
    static void MoveTree(string srcRoot, string dstRoot, string rel, string[] keep, List<(string, string)> moves)
    {
        string src = rel.Length == 0 ? srcRoot : srcRoot + "/" + rel;
        foreach (var child in Directory.GetFileSystemEntries(src).Where(p => !p.EndsWith(".meta")).Select(p => p.Replace('\\', '/')).OrderBy(p => p))
        {
            string childRel = child.Substring(srcRoot.Length + 1);
            if (keep.Any(k => k == childRel)) continue;
            if (Directory.Exists(child) && keep.Any(k => k.StartsWith(childRel + "/"))) { MoveTree(srcRoot, dstRoot, childRel, keep, moves); continue; }
            string dst = dstRoot + "/" + childRel;
            EnsureFolder(Path.GetDirectoryName(dst).Replace('\\', '/'));
            string err = AssetDatabase.MoveAsset(child, dst);
            if (!string.IsNullOrEmpty(err)) { Debug.LogWarning("TTWEB move skipped " + child + ": " + err); continue; }
            moves.Add((child, dst));
        }
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    static IEnumerable<string> FilesUnder(string path)
    {
        if (File.Exists(path)) { yield return path; yield break; }
        foreach (var f in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
            if (!f.EndsWith(".meta") && !f.EndsWith(".cs")) yield return f.Replace('\\', '/');
    }
}
