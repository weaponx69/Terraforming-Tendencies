using System;
using System.IO;
using GameDevTV.RTS.Diagnostics;
using GameDevTV.RTS.MainGame;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GameDevTV.RTS.EditorTools
{
    /// <summary>
    /// Strictly gated direct-launch Editor runner for automated blind playthroughs.
    /// Does nothing during normal Editor usage unless TT_RUN_BLIND_PLAYTEST=1 AND flag file exist.
    /// </summary>
    [InitializeOnLoad]
    public static class BlindPlaytestAutoRunner
    {
        static bool startedPlay;
        static bool exitingPlay;
        static bool exitQueued;
        static bool loggedFirstTick;
        static double finishDetectedAt = -1;
        static double playStartedAt = -1;
        static double maxWallSeconds = 0; // 0 = no wall-clock cap (Brian 2026-12-23: play the whole game without a timer)

        static BlindPlaytestAutoRunner()
        {
            if (!BlindPlaytestBootHook.IsActive()) return;
            InitMaxWall();
            Log("InitializeOnLoad active; registering delayCall, update & playModeStateChanged.");
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorApplication.update += Tick;
            EditorApplication.delayCall += OnDelayCall;
        }

        static void OnDelayCall()
        {
            Log($"delayCall fired: isCompiling={EditorApplication.isCompiling} isUpdating={EditorApplication.isUpdating} isPlaying={EditorApplication.isPlaying}");
            if (!EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling)
                TryEnterPlayMode();
        }

        public static void RunFromCommandLine()
        {
            if (!BlindPlaytestBootHook.IsActive())
            {
                Log("RunFromCommandLine called but gate is inactive; ignoring.");
                return;
            }
            InitMaxWall();
            Log($"RunFromCommandLine invoked: isCompiling={EditorApplication.isCompiling} isUpdating={EditorApplication.isUpdating} isPlaying={EditorApplication.isPlaying}");
            TryEnterPlayMode();
        }

        static void InitMaxWall()
        {
            string maxStr = System.Environment.GetEnvironmentVariable(BlindPlaytestBootHook.MaxMinutesEnv);
            if (!string.IsNullOrEmpty(maxStr) && double.TryParse(maxStr, out double m) && m > 0.5)
                maxWallSeconds = (m + 2.0) * 60.0;
        }

        static void Log(string msg)
        {
            try
            {
                string logPath = System.Environment.GetEnvironmentVariable(BlindPlaytestBootHook.RunnerLogEnv);
                if (string.IsNullOrEmpty(logPath)) logPath = "/tmp/tt-blind-playtest-2026-12-19/runner.log";
                Directory.CreateDirectory(Path.GetDirectoryName(logPath));
                File.AppendAllText(logPath, $"[{DateTime.Now:HH:mm:ss}] [AutoRunner] {msg}\n");
            }
            catch { }
        }

        static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (!BlindPlaytestBootHook.IsActive() && !exitingPlay && !exitQueued) return;
            Log($"PlayModeStateChanged: {state}");
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                playStartedAt = EditorApplication.timeSinceStartup;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && exitingPlay && !exitQueued)
            {
                exitQueued = true;
                RemoveFlag();
                Log("Back in Edit Mode after playthrough; exiting Unity cleanly.");
                EditorApplication.delayCall += () => EditorApplication.Exit(0);
            }
        }

        static void Tick()
        {
            if (!loggedFirstTick)
            {
                loggedFirstTick = true;
                Log($"First Tick: isCompiling={EditorApplication.isCompiling} isUpdating={EditorApplication.isUpdating} isPlaying={EditorApplication.isPlaying}");
            }
            if (exitQueued) return;

            if (!EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                if (exitingPlay)
                {
                    exitQueued = true;
                    RemoveFlag();
                    Log("Edit Mode reached in Tick after exitingPlay; exiting Unity.");
                    EditorApplication.Exit(0);
                    return;
                }
                if (!startedPlay && !EditorApplication.isCompiling && !EditorApplication.isUpdating)
                {
                    TryEnterPlayMode();
                }
                return;
            }

            if (EditorApplication.isPlaying && !exitingPlay)
            {
                if (playStartedAt < 0) playStartedAt = EditorApplication.timeSinceStartup;
                double elapsed = EditorApplication.timeSinceStartup - playStartedAt;

                if (BlindUiBot.Finished)
                {
                    if (finishDetectedAt < 0)
                    {
                        finishDetectedAt = EditorApplication.timeSinceStartup;
                        Log($"BlindUiBot.Finished detected ({BlindUiBot.Status}); waiting 2s for final screenshot flush.");
                    }
                    else if (EditorApplication.timeSinceStartup - finishDetectedAt >= 2.0)
                    {
                        exitingPlay = true;
                        Log("Stopping Play Mode.");
                        EditorApplication.isPlaying = false;
                    }
                }
                else if (maxWallSeconds > 0 && elapsed > maxWallSeconds)
                {
                    Log($"Hard wall-clock timeout ({elapsed:0}s) reached; stopping BlindUiBot and Play Mode.");
                    try { BlindUiBot.Stop(); } catch { }
                    exitingPlay = true;
                    EditorApplication.isPlaying = false;
                }
            }
        }

        static void TryEnterPlayMode()
        {
            if (startedPlay || SessionState.GetBool("TT_BlindPlaytest_Started", false) || EditorApplication.isPlayingOrWillChangePlaymode) return;
            startedPlay = true;
            SessionState.SetBool("TT_BlindPlaytest_Started", true);

            string saveRoot = System.Environment.GetEnvironmentVariable(BlindPlaytestBootHook.SaveRootEnv);
            if (string.IsNullOrEmpty(saveRoot)) saveRoot = "/tmp/tt-blind-playtest-2026-12-19/saves";
            Directory.CreateDirectory(saveRoot);
            MainGameSaveSlots.RootOverride = saveRoot;
            MainGameSaveSlots.SkipMenuOnBoot = false;
            PlayFromMainMenu.ClearAutomatedSuppression();

            var active = SceneManager.GetActiveScene();
            if (active.path != "Assets/MainGame.unity")
            {
                Log($"Opening Assets/MainGame.unity (was '{active.path}').");
                EditorSceneManager.OpenScene("Assets/MainGame.unity", OpenSceneMode.Single);
            }

            Log("Entering Play Mode now.");
            EditorApplication.isPlaying = true;
        }

        static void RemoveFlag()
        {
            try
            {
                string flag = System.Environment.GetEnvironmentVariable(BlindPlaytestBootHook.FlagFileEnv);
                if (string.IsNullOrEmpty(flag)) flag = BlindPlaytestBootHook.DefaultFlagFile;
                if (File.Exists(flag)) File.Delete(flag);
            }
            catch { }
        }
    }
}
