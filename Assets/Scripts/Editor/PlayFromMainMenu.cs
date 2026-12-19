using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GameDevTV.RTS.EditorTools
{
    /// <summary>
    /// Press Play and the game opens on the main menu (Brian t656u). The menu is an overlay built when the game scene
    /// starts, so this is just a switch: Tools > Terraforming > Show Main Menu On Play (default on).
    /// Scripts that need the game scene live right away (the playtest bot, tp-enter.sh) call
    /// <see cref="SetEnabled"/> with false first and true when they are done.
    /// </summary>
    [InitializeOnLoad]
    public static class PlayFromMainMenu
    {
        const string PrefKey = "TT_ShowMainMenuOnPlay";
        const string MenuPath = "Tools/Terraforming/Show Main Menu On Play";

        static PlayFromMainMenu()
        {
            // An earlier build of this tool set a play-mode start scene; clear it so Play uses the open scene.
            EditorApplication.update += ClearStartScene;
        }

        static void ClearStartScene()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            EditorApplication.update -= ClearStartScene;
            if (!EditorApplication.isPlayingOrWillChangePlaymode && EditorSceneManager.playModeStartScene != null)
                EditorSceneManager.playModeStartScene = null;
        }

        public static bool IsEnabled => EditorPrefs.GetBool(PrefKey, true);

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
