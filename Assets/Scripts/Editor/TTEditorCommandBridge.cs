using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace GameDevTV.RTS.EditorTools
{
    /// <summary>
    /// Small file-based Editor command bridge that does not depend on the com.unity.pipeline HTTP gate.
    /// Drop a command file in Temp/TTEditorBridge/cmd/ (e.g. "status", "play", "stop", "pause", "step",
    /// "screenshot /path/shot.png", "autotick on"). Each command runs on EditorApplication.update and writes
    /// Temp/TTEditorBridge/done/&lt;name&gt;.txt. Temp/TTEditorBridge/heartbeat.txt is refreshed every tick.
    /// By default (unless Temp/TTEditorBridge/no-keep-ticking.flag exists), a background timer calls EditorApplication.SignalTick
    /// so an unfocused/occluded Linux Editor keeps running update ticks (which the pipeline settle latch and
    /// dispatcher need). Commands are only read when a file exists, so normal editing is unaffected.
    /// </summary>
    [InitializeOnLoad]
    public static class TTEditorCommandBridge
    {
        public static readonly string Root = Path.Combine(Directory.GetCurrentDirectory(), "Temp/TTEditorBridge");
        static readonly string CmdDir = Path.Combine(Root, "cmd");
        static readonly string DoneDir = Path.Combine(Root, "done");
        static readonly string Heartbeat = Path.Combine(Root, "heartbeat.txt");
        static readonly string NoKeepTickingFlag = Path.Combine(Root, "no-keep-ticking.flag");

        static Action signalTick;
        static System.Threading.Timer wakeTimer;
        static double lastHeartbeat;
        static long ticks;
        static volatile bool keepTicking;

        static TTEditorCommandBridge()
        {
            try
            {
                Directory.CreateDirectory(CmdDir);
                Directory.CreateDirectory(DoneDir);
            }
            catch { }
            BindSignalTick();
            RefreshKeepTicking();
            EditorApplication.update += Tick;
            EditorApplication.delayCall += DelayPump;
            AssemblyReloadEvents.beforeAssemblyReload += () => { try { wakeTimer?.Dispose(); } catch { } };
            wakeTimer = new System.Threading.Timer(_ => Wake(), null, 250, 250);
        }

        static void BindSignalTick()
        {
            try
            {
                var m = typeof(EditorApplication).GetMethod("SignalTick", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (m != null) signalTick = (Action)Delegate.CreateDelegate(typeof(Action), m);
            }
            catch { signalTick = null; }
        }

        static int timerTicks;
        static void RefreshKeepTicking()
        {
            // Runs on the timer thread too, so keep-ticking works even before the first update tick.
            try { keepTicking = !File.Exists(NoKeepTickingFlag); } catch { }
        }

        // Timer thread: only signals a tick; never touches other Unity APIs.
        static void Wake()
        {
            timerTicks++;
            if (timerTicks % 4 == 0) RefreshKeepTicking();
            try { File.WriteAllText(Path.Combine(Root, "timer.txt"), $"time={DateTime.Now:HH:mm:ss.fff}\ntimerTicks={timerTicks}\nkeepTicking={keepTicking}\nsignalTick={(signalTick != null)}\n"); } catch { }
            if (!keepTicking) return;
            try { signalTick?.Invoke(); } catch { }
        }

        static long delayTicks;

        // Fallback pump: delayCall runs even in sessions where EditorApplication.update is not being raised.
        static void DelayPump()
        {
            delayTicks++;
            try { File.WriteAllText(Path.Combine(Root, "delay.txt"), $"time={DateTime.Now:HH:mm:ss.fff}\ndelayTicks={delayTicks}\nupdateTicks={ticks}\npipelinePumps={pipelinePumps}\nsettleReleases={settleReleases}\n"); } catch { }
            ProcessCommands();
            PumpPipelineDispatcher();
            EditorApplication.delayCall += DelayPump;
        }

        static MethodInfo pipelinePump;
        static PropertyInfo pipelineServerProp;
        static PropertyInfo pipelineDispatcherProp;
        static bool pipelineLookupDone;
        static long pipelinePumps;

        /// <summary>
        /// com.unity.pipeline 1.2.0 pumps its main-thread dispatcher only from EditorApplication.update.
        /// In this Linux Editor session EditorApplication.update is not raised (delayCall still runs), so CLI
        /// commands such as "editor status" time out. Pump the same dispatcher from delayCall instead.
        /// </summary>
        static void PumpPipelineDispatcher()
        {
            try
            {
                if (!pipelineLookupDone)
                {
                    pipelineLookupDone = true;
                    foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        var startup = asm.GetType("Unity.Pipeline.Editor.PipelineServerStartup");
                        if (startup == null) continue;
                        pipelineServerProp = startup.GetProperty("Server", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                        break;
                    }
                }
                var server = pipelineServerProp?.GetValue(null);
                if (server == null) return;
                if (pipelineDispatcherProp == null)
                    pipelineDispatcherProp = server.GetType().GetProperty("Dispatcher", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var dispatcher = pipelineDispatcherProp?.GetValue(server);
                if (dispatcher == null) return;
                if (pipelinePump == null)
                    pipelinePump = dispatcher.GetType().GetMethod("ProcessWorkQueue", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
                pipelinePump?.Invoke(dispatcher, null);
                pipelinePumps++;
                ReleaseStuckSettleLatch(server);
            }
            catch { }
        }

        static PropertyInfo pipelineExecutorProp;
        static MethodInfo settleArm;
        static PropertyInfo settledProp;
        static long settleReleases;

        /// <summary>
        /// The pipeline settle latch only clears from an EditorApplication.update tick, which is not raised in this
        /// session, so main-thread commands (e.g. editor.playmode start) kept getting 503 "settling". Once the Editor
        /// is idle, mark the session settled and re-arm the latch, which then settles immediately.
        /// </summary>
        static void ReleaseStuckSettleLatch(object server)
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (pipelineExecutorProp == null)
                pipelineExecutorProp = server.GetType().GetProperty("EditorExecutor", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var executor = pipelineExecutorProp?.GetValue(server);
            if (executor == null) return;
            var et = executor.GetType();
            if (settledProp == null) settledProp = et.GetProperty("IsSettled", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (settledProp != null && (bool)settledProp.GetValue(executor)) return;
            if (settleArm == null) settleArm = et.GetMethod("ArmSettleLatch", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (settleArm == null) return;
            SessionState.SetBool("Unity.Pipeline.EditorSessionSettled", true);
            settleArm.Invoke(executor, null);
            settleReleases++;
        }

        static void Tick()
        {
            ticks++;
            double now = EditorApplication.timeSinceStartup;
            if (now - lastHeartbeat >= 0.5)
            {
                lastHeartbeat = now;
                try
                {
                    keepTicking = !File.Exists(NoKeepTickingFlag);
                    File.WriteAllText(Heartbeat,
                        $"time={DateTime.Now:HH:mm:ss.fff}\nticks={ticks}\nplaying={EditorApplication.isPlaying}\npaused={EditorApplication.isPaused}\n" +
                        $"compiling={EditorApplication.isCompiling}\nupdating={EditorApplication.isUpdating}\nsignalTick={(signalTick != null)}\nkeepTicking={keepTicking}\n");
                }
                catch { }
            }
            ProcessCommands();
        }

        static void ProcessCommands()
        {
            string[] files;
            try { files = Directory.GetFiles(CmdDir); } catch { return; }
            if (files.Length == 0) return;
            Array.Sort(files, StringComparer.Ordinal);
            foreach (var f in files)
            {
                string name = Path.GetFileName(f);
                if (name.EndsWith(".tmp", StringComparison.Ordinal)) continue;
                string text;
                try { text = File.ReadAllText(f).Trim(); File.Delete(f); }
                catch { continue; }
                string result;
                try { result = Execute(text); }
                catch (Exception e) { result = "error: " + e.GetType().Name + ": " + e.Message; }
                try { File.WriteAllText(Path.Combine(DoneDir, name + ".txt"), $"[{DateTime.Now:HH:mm:ss}] {text}\n{result}\n"); } catch { }
            }
        }

        static string Execute(string text)
        {
            if (string.IsNullOrEmpty(text)) return "error: empty command";
            int sp = text.IndexOf(' ');
            string cmd = (sp < 0 ? text : text.Substring(0, sp)).ToLowerInvariant();
            string arg = sp < 0 ? "" : text.Substring(sp + 1).Trim();
            switch (cmd)
            {
                case "status":
                    return $"ok playing={EditorApplication.isPlaying} paused={EditorApplication.isPaused} compiling={EditorApplication.isCompiling} updating={EditorApplication.isUpdating} scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().path} ticks={ticks}";
                case "play":
                    if (EditorApplication.isCompiling) return "busy: compiling";
                    EditorApplication.isPlaying = true;
                    return "ok play requested";
                case "playcontinue":
                {
                    if (EditorApplication.isCompiling) return "busy: compiling";
                    if (!int.TryParse(arg, out int slot1) || slot1 < 1) return "error: bad slot " + arg;
                    if (!GameDevTV.RTS.MainGame.MainGameSaveSlots.BeginContinue(slot1 - 1)) return "error: BeginContinue failed for slot " + slot1;
                    PlayFromMainMenu.SuppressForAutomatedPlay();
                    EditorApplication.isPlaying = true;
                    return $"ok playcontinue slot={slot1}";
                }
                case "playdirect":
                    if (EditorApplication.isCompiling) return "busy: compiling";
                    PlayFromMainMenu.SuppressForAutomatedPlay();
                    EditorApplication.isPlaying = true;
                    return "ok playdirect requested (main menu suppressed for this run)";
                case "stop":
                    PlayFromMainMenu.ClearAutomatedSuppression();
                    EditorApplication.isPlaying = false;
                    return "ok stop requested";
                case "pause":
                    EditorApplication.isPaused = arg != "off";
                    return $"ok paused={EditorApplication.isPaused}";
                case "step":
                    EditorApplication.Step();
                    return "ok stepped";
                case "screenshot":
                {
                    if (string.IsNullOrEmpty(arg)) arg = Path.Combine(Root, $"shot-{DateTime.Now:HHmmss}.png");
                    Directory.CreateDirectory(Path.GetDirectoryName(arg));
                    if (File.Exists(arg)) File.Delete(arg);
                    ScreenCapture.CaptureScreenshot(arg);
                    return "ok screenshot requested (written after the next rendered frame): " + arg;
                }
                case "autotick":
                    return SetPipelineAutoTick(arg != "off");
                case "reload":
                    EditorUtility.RequestScriptReload();
                    return "ok reload requested";
                case "visualqc":
                    return ExecuteVisualQc(arg);
                default:
                    return "error: unknown command " + cmd;
            }
        }

        static string SetPipelineAutoTick(bool on)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType("Unity.Pipeline.Editor.Commands.AutoTickCommand");
                if (t == null) continue;
                var m = t.GetMethod("Set", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (m == null) return "error: AutoTickCommand.Set not found";
                object[] args = { on, 16, true, null };
                bool ok = (bool)m.Invoke(null, args);
                return (ok ? "ok " : "error ") + args[3];
            }
            return "error: pipeline package not loaded";
        }

        static string ExecuteVisualQc(string arg)
        {
            if (!EditorApplication.isPlaying) return "error: not in Play mode";
            var ctrl = GameDevTV.RTS.MainGame.MainGameController.Instance;
            if (arg == "startnew")
            {
                if (ctrl == null)
                {
                    foreach (var btn in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    {
                        if (btn == null || !btn.interactable) continue;
                        var label = btn.GetComponentInChildren<TMPro.TMP_Text>();
                        string txt = label != null ? label.text : btn.name;
                        if (txt != null && txt.IndexOf("NEW GAME", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            btn.onClick.Invoke();
                            return "ok clicked New Game button: " + txt;
                        }
                    }
                    return "error: no MainGameController or New Game button";
                }
                ctrl.BeginNewMainGameRunForPlaytest();
                return "ok started new playtest run";
            }
            if (arg.StartsWith("loadslot "))
            {
                if (!int.TryParse(arg.Substring(9).Trim(), out int slot1) || slot1 < 1) return "error: bad slot";
                if (!GameDevTV.RTS.MainGame.MainGameSaveSlots.BeginContinue(slot1 - 1)) return "error: BeginContinue failed";
                GameDevTV.RTS.MainGame.MainGameSaveSlots.ActiveSlot = -1;
                var pending = GameDevTV.RTS.MainGame.MainGameSaveSlots.PendingLoad;
                if (pending != null && pending.depositSeed != 0)
                    GameDevTV.RTS.MainGame.MainGameDepositSeed.PendingSeed = pending.depositSeed;
                GameDevTV.RTS.UI.MainMenuUI.ReloadForCampSwitch();
                return $"ok loadslot {slot1}";
            }
            if (arg == "dismiss")
            {
                int clicked = 0;
                foreach (var btn in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (btn == null || !btn.interactable) continue;
                    var label = btn.GetComponentInChildren<TMPro.TMP_Text>();
                    string txt = label != null ? label.text : btn.name;
                    if (txt != null && (txt.IndexOf("Continue", StringComparison.OrdinalIgnoreCase) >= 0 || txt.IndexOf("Skip", StringComparison.OrdinalIgnoreCase) >= 0 || txt.IndexOf("Close", StringComparison.OrdinalIgnoreCase) >= 0 || txt.IndexOf("Hold Shuttle", StringComparison.OrdinalIgnoreCase) >= 0 || txt.IndexOf("Address This", StringComparison.OrdinalIgnoreCase) >= 0 || txt.IndexOf("Grant Safe Passage", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        btn.onClick.Invoke();
                        clicked++;
                    }
                }
                return $"ok dismissed={clicked}";
            }
            if (arg == "midday")
            {
                GameDevTV.RTS.MainGame.MainGameDayNight.DebugHourOverride = 12.2f;
                ctrl?.Colony?.DebugForceStorm(false);
                GameDevTV.RTS.MainGame.MainGameDayNight.Tick();
                return "ok midday set";
            }
            if (arg == "storm")
            {
                GameDevTV.RTS.MainGame.MainGameDayNight.DebugHourOverride = 12.2f;
                ctrl?.Colony?.DebugForceStorm(true);
                GameDevTV.RTS.MainGame.MainGameDayNight.Tick();
                return "ok storm forced";
            }
            if (arg == "flora")
            {
                GameDevTV.RTS.MainGame.MainGameDayNight.DebugHourOverride = 12.2f;
                ctrl?.Colony?.DebugForceStorm(false);
                var existing = GameObject.Find("VisualQcFloraRoot") ?? new GameObject("VisualQcFloraRoot");
                Vector3 campPos = ctrl != null ? ctrl.CampCameraWorld() - Vector3.up * 2.5f : Vector3.zero;
                campPos.y = GameDevTV.RTS.Player.ColonyTileGrid.SampleGroundY(campPos);
                existing.transform.position = campPos;
                GameDevTV.RTS.MainGame.MainGameFlora.Sync(existing.transform, 0.80f, 0.72f);
                return $"ok flora synced at {campPos} pieces={GameDevTV.RTS.MainGame.MainGameFlora.PieceCount} ponds={GameDevTV.RTS.MainGame.MainGameFlora.PondCount}";
            }
            if (arg == "living")
            {
                GameDevTV.RTS.MainGame.MainGameDayNight.DebugHourOverride = 12.2f;
                ctrl?.Colony?.DebugForceStorm(false);
                GameDevTV.RTS.MainGame.MainGameDayNight.Tick();
                GameDevTV.RTS.Environment.HDRPTerrainSurface.UpdateTerraformingBlend(1f, 0.95f, 0.92f);
                var existing = GameObject.Find("VisualQcFloraRoot") ?? new GameObject("VisualQcFloraRoot");
                Vector3 campPos = ctrl != null ? ctrl.CampCameraWorld() : Vector3.zero;
                campPos.y = GameDevTV.RTS.Player.ColonyTileGrid.SampleGroundY(campPos);
                existing.transform.position = campPos;
                GameDevTV.RTS.MainGame.MainGameFlora.Sync(existing.transform, 0.85f, 0.78f);
                int active = 0, submerged = 0;
                for (int i = 0; i < existing.transform.childCount; i++)
                {
                    var ch = existing.transform.GetChild(i);
                    if (ch != null && ch.gameObject.activeSelf && !ch.name.Contains("Pond"))
                    {
                        active++;
                        if (GameDevTV.RTS.MainGame.MainGameFlora.IsSubmerged(ch.position, GameDevTV.RTS.Player.ColonyTileGrid.SampleGroundY(ch.position)))
                            submerged++;
                    }
                }
                return $"ok living active={active} submerged={submerged} ponds={GameDevTV.RTS.MainGame.MainGameFlora.PondCount}";
            }
            if (arg.StartsWith("cam "))
            {
                var parts = arg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                float zoom = parts.Length > 1 && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z) ? z : 48f;
                float elev = parts.Length > 2 && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float e) ? e : 28f;
                float yaw = parts.Length > 3 && float.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y) ? y : 35f;
                float dx = parts.Length > 4 && float.TryParse(parts[4], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float ox) ? ox : 0f;
                float dz = parts.Length > 5 && float.TryParse(parts[5], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float oz) ? oz : 0f;
                var pi = GameDevTV.RTS.Player.PlayerInput.Instance;
                if (pi == null) return "error: no PlayerInput.Instance";
                Vector3 camp = ctrl != null ? ctrl.CampCameraWorld() : Vector3.zero;
                Vector3 focus = camp + new Vector3(dx, 0f, dz);
                focus.y = GameDevTV.RTS.Player.ColonyTileGrid.SampleGroundY(focus);
                float rad = yaw * Mathf.Deg2Rad;
                var heading = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
                pi.FrameMainGameShipView(focus, zoom, elev, heading, false);
                return $"ok cam focus={focus} zoom={zoom:0.#} elev={elev:0.#} yaw={yaw:0.#}";
            }
            if (arg == "hubaudit")
            {
                var cp = GameDevTV.RTS.Units.StarshipCommandPostMesh.FindCommandPost();
                if (cp == null) return "error: no Command Post found";
                var col = ctrl != null ? ctrl.Colony : null;
                var sb = new System.Text.StringBuilder();
                sb.Append($"ok camp={col?.ActiveCampIndex} era={col?.CurrentEra} year={col?.Year} outpost={GameDevTV.RTS.MainGame.MainGameOutpostHub.IsOutpost} ccBuilt={GameDevTV.RTS.MainGame.MainGameOutpostHub.CommandCenterBuilt} retired={GameDevTV.RTS.MainGame.MainGameStarshipRetirement.StarshipRetired} hasShip={GameDevTV.RTS.Units.StarshipCommandPostMesh.HasSeatedShip(cp)}");
                sb.Append(" children=[");
                for (int i = 0; i < cp.childCount; i++)
                {
                    var ch = cp.GetChild(i);
                    if (i > 0) sb.Append(", ");
                    sb.Append($"{ch.name}(act={ch.gameObject.activeSelf})");
                }
                sb.Append("] colliders=[");
                var cols = cp.GetComponentsInChildren<Collider>(true);
                int ci = 0;
                foreach (var c in cols)
                {
                    if (ci++ > 0) sb.Append(", ");
                    sb.Append($"{c.gameObject.name}:{c.GetType().Name}(en={c.enabled},act={c.gameObject.activeInHierarchy})");
                }
                sb.Append("]");
                return sb.ToString();
            }
            if (arg.StartsWith("switchcamp "))
            {
                if (ctrl == null || ctrl.Colony == null) return "error: no colony";
                if (!int.TryParse(arg.Substring(11).Trim(), out int campIdx)) return "error: bad camp index";
                typeof(GameDevTV.RTS.MainGame.MainGameColony).GetProperty("ActiveCampIndex")?.SetValue(ctrl.Colony, campIdx);
                GameDevTV.RTS.MainGame.MainGameOutpostHubVisual.Refresh();
                return $"ok switchcamp={campIdx}";
            }
            if (arg == "testshipview")
            {
                bool opened = GameDevTV.RTS.UI.MainGameShipView3D.TryOpen();
                bool isOpen = GameDevTV.RTS.UI.MainGameShipView3D.IsOpen;
                bool intOpen = GameDevTV.RTS.MainGame.MainGameStarshipInterior.IsOpen;
                GameDevTV.RTS.UI.MainGameShipView3D.Close();
                return $"ok opened={opened} isOpen={isOpen} interiorOpen={intOpen} afterClose={GameDevTV.RTS.UI.MainGameShipView3D.IsOpen}";
            }
            return "error: unknown visualqc arg " + arg;
        }

    }
}
