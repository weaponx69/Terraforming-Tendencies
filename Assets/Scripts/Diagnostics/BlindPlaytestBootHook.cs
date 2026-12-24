#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using GameDevTV.RTS.MainGame;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GameDevTV.RTS.Diagnostics
{
    /// <summary>
    /// Strictly gated direct-launch hook for automated blind playthroughs (bypasses CLI bridge).
    /// Does nothing unless TT_RUN_BLIND_PLAYTEST=1 AND the flag file exist.
    /// </summary>
    public static class BlindPlaytestBootHook
    {
        public const string EnvVar = "TT_RUN_BLIND_PLAYTEST";
        public const string FlagFileEnv = "TT_BLIND_PLAYTEST_FLAG";
        public const string DefaultFlagFile = "/tmp/tt-run-blind-playtest.flag";
        public const string SaveRootEnv = "TT_BLIND_PLAYTEST_SAVE_ROOT";
        public const string OutDirEnv = "TT_BLIND_PLAYTEST_OUT_DIR";
        public const string MaxMinutesEnv = "TT_BLIND_PLAYTEST_MAX_MIN";
        public const string RunnerLogEnv = "TT_BLIND_PLAYTEST_RUNNER_LOG";

        public static bool IsActive()
        {
            if (System.Environment.GetEnvironmentVariable(EnvVar) != "1") return false;
            string flag = System.Environment.GetEnvironmentVariable(FlagFileEnv);
            if (string.IsNullOrEmpty(flag)) flag = DefaultFlagFile;
            return File.Exists(flag);
        }

        public static void LogRunner(string msg)
        {
            try
            {
                string logPath = System.Environment.GetEnvironmentVariable(RunnerLogEnv);
                if (string.IsNullOrEmpty(logPath)) return;
                Directory.CreateDirectory(Path.GetDirectoryName(logPath));
                File.AppendAllText(logPath, $"[{DateTime.Now:HH:mm:ss}] [BootHook] {msg}\n");
            }
            catch { }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void OnBeforeSceneLoad()
        {
            if (!IsActive()) return;
            string saveRoot = System.Environment.GetEnvironmentVariable(SaveRootEnv);
            if (string.IsNullOrEmpty(saveRoot)) saveRoot = "/tmp/tt-blind-playtest-2026-12-19/saves";
            Directory.CreateDirectory(saveRoot);
            MainGameSaveSlots.RootOverride = saveRoot;
            MainGameSaveSlots.SkipMenuOnBoot = false;
            MainGameLedger.ResetCache();

            // Add virtual mouse/keyboard before Awake so game input code always finds them.
            if (!InputSystem.devices.OfType<Mouse>().Any(d => d.name == "BlindBotMouse"))
                InputSystem.AddDevice<Mouse>("BlindBotMouse");
            if (!InputSystem.devices.OfType<Keyboard>().Any(d => d.name == "BlindBotKeyboard"))
                InputSystem.AddDevice<Keyboard>("BlindBotKeyboard");

            LogRunner($"BeforeSceneLoad: RootOverride={saveRoot}, SkipMenuOnBoot=false");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void OnAfterSceneLoad()
        {
            if (!IsActive()) return;
            string outDir = System.Environment.GetEnvironmentVariable(OutDirEnv);
            if (string.IsNullOrEmpty(outDir)) outDir = "/tmp/tt-blind-playtest-2026-12-19/shots";
            Directory.CreateDirectory(outDir);

            // Brian 2026-12-23: play through the whole game without a timer. No / 0 TT_BLIND_PLAYTEST_MAX_MIN = no cap.
            float maxMin = 0f;
            string maxStr = System.Environment.GetEnvironmentVariable(MaxMinutesEnv);
            if (!string.IsNullOrEmpty(maxStr) && float.TryParse(maxStr, out float parsed) && parsed > 0.5f)
                maxMin = parsed;

            var go = new GameObject("BlindPlaytestBootShot");
            UnityEngine.Object.DontDestroyOnLoad(go);
            var helper = go.AddComponent<BootShotHelper>();
            helper.Init(outDir, maxMin);
        }

        sealed class BootShotHelper : MonoBehaviour
        {
            string outDir;
            float maxMin;

            public void Init(string dir, float minutes)
            {
                outDir = dir;
                maxMin = minutes;
                StartCoroutine(CaptureThenLaunch());
            }

            IEnumerator CaptureThenLaunch()
            {
                // Let the Main Menu canvas render cleanly for a few frames before snapping boot screenshot.
                yield return null;
                yield return null;
                yield return new WaitForSecondsRealtime(0.6f);
                string bootShot = Path.Combine(outDir, "000_main_menu_boot.png");
                ScreenCapture.CaptureScreenshot(bootShot);
                LogRunner($"Captured {bootShot}; launching BlindUiBot (maxMin={maxMin})");
                yield return new WaitForSecondsRealtime(0.4f);
                string res = BlindUiBot.Launch(outDir, maxMin);
                if (System.Environment.GetEnvironmentVariable("TT_BLIND_PLAYTEST_CONTINUE") == "1") BlindUiBot.PreferContinue = true;
                LogRunner($"BlindUiBot.Launch => {res}");
                Destroy(gameObject);
            }
        }
    }
}
#endif
