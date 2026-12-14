using UnityEditor;
using UnityEngine;

namespace GameDevTV.RTS.EditorTools
{
    public static class MainGamePlaythroughMenu
    {
        const string ShellPath = "tools/main-game-ui-playthrough.sh";
        const string FullShellPath = "tools/main-game-full-playthrough.sh";

        [MenuItem("Terraforming Tendencies/MainGame/Run FULL game playthrough (see shell)")]
        public static void ShowFullPlaythroughInstructions()
        {
            EditorUtility.DisplayDialog(
                "Full game playthrough",
                "Prologue UI + terraform chapter bot to living-planet win:\n\n"
                + "  ./" + FullShellPath + "\n\n"
                + "Retry: ./tools/main-game-full-playthrough-until-win.sh\n\n"
                + "docs/specs/2026-12-14-full-game-playthrough-harness.md",
                "OK");
        }

        [MenuItem("Terraforming Tendencies/MainGame/Run player UI playthrough (see shell)")]
        public static void ShowPlaythroughInstructions()
        {
            EditorUtility.DisplayDialog(
                "MainGame player playthrough",
                "MainGame is verified only via the player UI harness (bootstrap + real clicks).\n\n"
                + "From the project root in a terminal:\n"
                + "  ./" + ShellPath + "\n\n"
                + "Requires: Unity Editor Play Mode, Pipeline ready, xdotool, import/scrot.\n"
                + "Project policy: player UI only (see docs/specs/2026-11-23-player-verification-policy.md).",
                "OK");
            Debug.Log(
                "[MainGame] Run: ./" + ShellPath
                + " — screenshots under Assets/Playtest/ui-prologue-*");
        }
    }
}