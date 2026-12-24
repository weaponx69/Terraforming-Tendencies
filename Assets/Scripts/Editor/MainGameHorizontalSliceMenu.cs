using GameDevTV.RTS.MainGame;
using UnityEditor;
using UnityEngine;

namespace GameDevTV.RTS.EditorTools
{
    /// <summary>
    /// Editor horizontal slice: six chapter snapshots of the full game arc (contract → terraform → living planet).
    /// </summary>
    [InitializeOnLoad]
    public static class MainGameHorizontalSliceMenu
    {
        const string Root = "Tools/Terraforming/Horizontal slice tour/";

        static MainGameHorizontalSliceMenu()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingPlayMode)
                {
                    PlayFromMainMenu.ClearAutomatedSuppression();
                    MainGameSaveSlots.SkipMenuOnBoot = false;
                    MainGameHorizontalSlice.ClearPlayPersistence();
                }
            };
        }

        [MenuItem(Root + "1 Opening (play the contract hunt)")]
        static void ChOpening() => Play(MainGameHorizontalSlice.Chapter.Opening);

        [MenuItem(Root + "2 Mid-contract (habitat / shuttle beat)")]
        static void ChMid() => Play(MainGameHorizontalSlice.Chapter.MidPrologue);

        [MenuItem(Root + "3 Contract complete (prologue victory)")]
        static void ChContract() => Play(MainGameHorizontalSlice.Chapter.ContractWon);

        [MenuItem(Root + "4 Terraform chapter start (planet map)")]
        static void ChTerraformStart() => Play(MainGameHorizontalSlice.Chapter.TerraformStart);

        [MenuItem(Root + "5 Terraform mid (thaw + biosphere)")]
        static void ChTerraformMid() => Play(MainGameHorizontalSlice.Chapter.TerraformMid);

        [MenuItem(Root + "6 Living planet (end-state tease)")]
        static void ChLiving() => Play(MainGameHorizontalSlice.Chapter.LivingPlanet);

        [MenuItem(Root + "How it works")]
        static void Help()
        {
            EditorUtility.DisplayDialog(
                "Horizontal slice tour",
                "Six Editor snapshots of the full game:\n"
                + "survival contract → corporate contract win → planet-scale terraform → living planet.\n\n"
                + "While a tour is active, press F10 in Play Mode to load the next chapter.\n"
                + "Chapter 1 is a real opening run; chapters 2–6 jump state after boot.\n\n"
                + "Env var TT_HORIZONTAL_SLICE=Opening|MidPrologue|… also works for harnesses.",
                "OK");
        }

        static void Play(MainGameHorizontalSlice.Chapter chapter)
        {
            // Session-only skip (Fix #10): never saves TT_ShowMainMenuOnPlay=0, and is cleared when Play mode ends.
            PlayFromMainMenu.SuppressForAutomatedPlay();
            MainGameHorizontalSlice.PersistChapterForNextPlay(chapter);
            MainGameSaveSlots.SkipMenuOnBoot = true;

            if (EditorApplication.isPlaying)
            {
                var ctrl = Object.FindAnyObjectByType<MainGameController>();
                if (ctrl != null)
                    ctrl.BeginHorizontalSliceChapter(chapter);
                else
                    Debug.LogWarning("[HorizontalSlice] Play Mode is on but MainGameController is missing.");
                return;
            }

            if (!OpenMainGameScene())
            {
                Debug.LogWarning("[HorizontalSlice] Open Assets/MainGame.unity and press Play, or run this menu again.");
                // Play never started, so no ExitingPlayMode will clear the skip.
                PlayFromMainMenu.ClearAutomatedSuppression();
                MainGameSaveSlots.SkipMenuOnBoot = false;
                return;
            }

            EditorApplication.isPlaying = true;
        }

        static bool OpenMainGameScene()
        {
            var scene = UnityEditor.AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/MainGame.unity");
            if (scene == null) return false;
            if (UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path != "Assets/MainGame.unity")
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/MainGame.unity");
            return true;
        }
    }
}