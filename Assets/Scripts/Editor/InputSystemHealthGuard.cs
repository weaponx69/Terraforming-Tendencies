using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GameDevTV.RTS.EditorTools
{
    /// <summary>
    /// Stops the Input System from silently dying in the Editor. Without a saved InputSettings asset the package keeps its
    /// settings in a temporary object; after Play Mode and a script reload that object can be gone, the Input System fails to
    /// start ("InputSystem type initializer threw: Value cannot be null"), and every mouse click, menu and hotkey is dead until
    /// something happens to reload scripts again. This keeps a real settings asset registered, and if the Input System is
    /// already broken it asks for one script reload to bring it back (at most twice in a row).
    /// </summary>
    [InitializeOnLoad]
    static class InputSystemHealthGuard
    {
        const string AssetPath = "Assets/Settings/InputSystem.inputsettings.asset";
        const string ConfigKey = "com.unity.input.settings";
        const string ReloadCountKey = "InputSystemHealthGuard.reloadRequests";

        static InputSystemHealthGuard()
        {
            EditorApplication.delayCall += Check;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += Check;
            };
        }

        static void Check()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;

            try
            {
                var settings = InputSystem.settings;
                if (settings == null) throw new System.InvalidOperationException("InputSystem.settings is null");

                if (string.IsNullOrEmpty(AssetDatabase.GetAssetPath(settings)))
                {
                    var asset = AssetDatabase.LoadAssetAtPath<InputSettings>(AssetPath);
                    if (asset == null)
                    {
                        asset = ScriptableObject.CreateInstance<InputSettings>();
                        AssetDatabase.CreateAsset(asset, AssetPath);
                        AssetDatabase.SaveAssets();
                    }
                    InputSystem.settings = asset;
                    EditorBuildSettings.AddConfigObject(ConfigKey, asset, true);
                    Debug.Log("[InputSystemHealthGuard] Re-registered the Input System settings asset " + AssetPath + ".");
                }

                SessionState.SetInt(ReloadCountKey, 0);
            }
            catch (System.Exception e)
            {
                int tries = SessionState.GetInt(ReloadCountKey, 0);
                if (tries >= 2)
                {
                    Debug.LogError("[InputSystemHealthGuard] The Input System is broken and reloading scripts did not fix it. Restart Unity (through the Terraforming Tendencies launcher). " + e.Message);
                    return;
                }
                SessionState.SetInt(ReloadCountKey, tries + 1);
                Debug.LogWarning("[InputSystemHealthGuard] The Input System failed to start (" + e.GetType().Name + "). Reloading scripts to recover it.");
                EditorUtility.RequestScriptReload();
            }
        }
    }
}
