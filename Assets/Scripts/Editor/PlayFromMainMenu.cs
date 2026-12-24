using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GameDevTV.RTS.EditorTools
{
    /// <summary>
    /// Press Play and the game opens on the main menu (Brian t656u). The menu is an overlay built when the game scene
    /// starts, so this is just a switch: Tools > Terraforming > Show Main Menu On Play (default on).
    /// Automated helpers that need the game scene live right away (the horizontal slice tour) call
    /// <see cref="SuppressForAutomatedPlay"/>. That only sets a SessionState flag for this Editor session and never
    /// writes Brian's saved choice, and it is cleared when Play mode ends, so a helper can no longer leave
    /// TT_ShowMainMenuOnPlay stuck at 0 (Fix #10, 2026-12-19). Only the Tools menu toggle changes the saved choice.
    /// </summary>
    [InitializeOnLoad]
    public static class PlayFromMainMenu
    {
        const string PrefKey = "TT_ShowMainMenuOnPlay";
        /// <summary>Session-only: set by automated helpers, cleared when Play mode ends. Never persisted to disk.</summary>
        public const string SessionSuppressKey = "TT_ShowMainMenuOnPlay_AutoSuppress";
        const string RepairKey = "TT_ShowMainMenuOnPlay_Repair_20261219";
        const string MenuPath = "Tools/Terraforming/Show Main Menu On Play";

        static PlayFromMainMenu()
        {
            // An earlier build of this tool set a play-mode start scene; clear it so Play uses the open scene.
            EditorApplication.update += ClearStartScene;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorApplication.update += RepairStuckOffOnce;
        }

        static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            // Helper runs are over once Play mode ends: the next normal Play opens the main menu again.
            if (state == PlayModeStateChange.ExitingPlayMode || state == PlayModeStateChange.EnteredEditMode)
                SessionState.SetBool(SessionSuppressKey, false);
        }

        /// <summary>
        /// One time only: the horizontal slice tour used to save TT_ShowMainMenuOnPlay=0 and never restore it.
        /// Turn it back on once inside the running Editor (so the Editor's own prefs write keeps it), then remember
        /// that the repair ran, so if Brian later unchecks the menu himself it stays off.
        /// </summary>
        static void RepairStuckOffOnce()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            EditorApplication.update -= RepairStuckOffOnce;
            if (EditorPrefs.GetBool(RepairKey, false)) return;
            EditorPrefs.SetBool(RepairKey, true);
            if (!EditorPrefs.GetBool(PrefKey, true))
            {
                EditorPrefs.SetBool(PrefKey, true);
                Debug.Log("[PlayFromMainMenu] Show Main Menu On Play was stuck off; turned it back on.");
            }
        }

        static void ClearStartScene()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            EditorApplication.update -= ClearStartScene;
            if (!EditorApplication.isPlayingOrWillChangePlaymode && EditorSceneManager.playModeStartScene != null)
                EditorSceneManager.playModeStartScene = null;
        }

        public static bool IsEnabled => EditorPrefs.GetBool(PrefKey, true);

        /// <summary>True while an automated helper has asked this Editor session to skip the menu.</summary>
        public static bool IsSuppressedForAutomatedPlay => SessionState.GetBool(SessionSuppressKey, false);

        /// <summary>Skip the main menu for the automated Play run that follows. Session-only; does not touch Brian's saved choice.</summary>
        public static void SuppressForAutomatedPlay() => SessionState.SetBool(SessionSuppressKey, true);

        /// <summary>Undo <see cref="SuppressForAutomatedPlay"/>.</summary>
        public static void ClearAutomatedSuppression() => SessionState.SetBool(SessionSuppressKey, false);

        public static void SetEnabled(bool on) => EditorPrefs.SetBool(PrefKey, on);

        [MenuItem(MenuPath)]
        static void Toggle() => SetEnabled(!IsEnabled);

        [MenuItem(MenuPath, true)]
        static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, IsEnabled);
            return true;
        }
    }
}
