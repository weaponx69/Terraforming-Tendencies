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
            if (arg == "camp")
            {
                GameDevTV.RTS.MainGame.MainGameDayNight.DebugHourOverride = 14.5f;
                ctrl?.Colony?.DebugForceStorm(false);
                GameDevTV.RTS.MainGame.MainGameDayNight.Tick();

                // Dismiss any open intro/advisor popup ("Continue") so the camp is unobstructed
                foreach (var btn in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (btn == null || !btn.interactable) continue;
                    var lbl = btn.GetComponentInChildren<TMPro.TMP_Text>();
                    string txt = lbl != null ? lbl.text : btn.name;
                    if (txt != null && txt.IndexOf("Continue", StringComparison.OrdinalIgnoreCase) >= 0)
                        btn.onClick.Invoke();
                }

                var campRoot = GameObject.Find("VisualQcFmvCamp");
                if (campRoot != null) UnityEngine.Object.Destroy(campRoot);
                campRoot = new GameObject("VisualQcFmvCamp");

                Transform cp = GameDevTV.RTS.Units.StarshipCommandPostMesh.FindCommandPost();
                Vector3 origin = cp != null ? cp.position : (ctrl != null ? ctrl.CampCameraWorld() : Vector3.zero);
                if (cp != null) GameDevTV.RTS.Units.ColonyBuildingFmvVisuals.ApplyToStarship(cp);

                // Clean semi-circular Mars outpost cluster clear of the Starship hull
                (string name, string card, Vector2 offset, float yaw)[] layout = {
                    ("Habitat", "Cards/HabitatCard", new Vector2(-11.5f, 3.5f), 25f),
                    ("Habitat", "Cards/HabitatCard", new Vector2(-16.0f, 1.5f), -10f),
                    ("Inflatable Bio-Dome", "Cards/InflatableBioDomeCard", new Vector2(-11.0f, -4.5f), 10f),
                    ("Solar Greenhouse", "Cards/SolarGreenhouseCard", new Vector2(-16.2f, -4.5f), 15f),
                    ("Solar Array", "Cards/SolarPanelCard", new Vector2(10.5f, 5.5f), 0f),
                    ("Solar Array", "Cards/SolarPanelCard", new Vector2(15.0f, 5.5f), 0f),
                    ("Atmosphere Processor", "Cards/OxygenProcessorCard", new Vector2(10.8f, -1.5f), 90f),
                    ("Water Ice Aquifer", "Cards/WaterIceAquiferCard", new Vector2(15.8f, -2.5f), -35f),
                    ("Kilopower Unit", "Cards/KilopowerUnitCard", new Vector2(10.5f, -7.2f), 0f),
                    ("Colony Reactor", "Cards/ColonyReactorCard", new Vector2(5.2f, -8.5f), 15f),
                };

                int spawned = 0;
                for (int i = 0; i < layout.Length; i++)
                {
                    var item = layout[i];
                    var def = GameDevTV.RTS.Player.BlueprintDraftManager.GetBuildingSOByName(item.name);
                    if (def == null)
                    {
                        var card = Resources.Load<GameDevTV.RTS.Player.UnlockBuildingCardSO>(item.card);
                        if (card != null) def = card.buildingToUnlock;
                    }
                    if (def == null || def.Prefab == null) continue;
                    Vector3 wp = new Vector3(origin.x + item.offset.x, 0f, origin.z + item.offset.y);
                    wp.y = GameDevTV.RTS.Player.ColonyTileGrid.SampleTerrainY(wp);
                    var go = UnityEngine.Object.Instantiate(def.Prefab, wp, Quaternion.Euler(0f, item.yaw, 0f), campRoot.transform);
                    go.name = "QC_" + item.name + "_" + i;
                    if (go.TryGetComponent(out GameDevTV.RTS.Units.BaseBuilding bb))
                    {
                        bb.CompleteInstantCardPlace(GameDevTV.RTS.Units.Owner.Player1, def);
                        if (item.name.IndexOf("Aquifer", StringComparison.OrdinalIgnoreCase) >= 0)
                            GameDevTV.RTS.Units.WaterIceAquiferMeshBuilder.Apply(go);
                        GameDevTV.RTS.Units.ColonyBuildingFmvVisuals.Apply(bb);
                        // Pre-warm steam vent particles so plumes are visible immediately
                        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
                        {
                            ps.Simulate(2.2f, true, false);
                            ps.Play(true);
                        }
                        spawned++;
                    }
                }

                // Frame camera cleanly for camp overview (disable camera rig override scripts for static QC framing)
                PositionQcCamera(origin + new Vector3(0.5f, 1.0f, -1.5f), new Vector3(-2.0f, 18.0f, -26.0f));
                return $"ok camp spawned={spawned} origin={origin}";
            }
            if (arg == "closeup")
            {
                Transform cp = GameDevTV.RTS.Units.StarshipCommandPostMesh.FindCommandPost();
                Vector3 origin = cp != null ? cp.position : (ctrl != null ? ctrl.CampCameraWorld() : Vector3.zero);
                // Close-up on Habitats + Geodesic Bio-Dome + Solar Greenhouse
                PositionQcCamera(origin + new Vector3(-13.0f, 1.1f, -1.0f), new Vector3(-7.5f, 4.8f, -10.5f));
                return "ok closeup camera set";
            }
            if (arg == "closeup2")
            {
                Transform cp = GameDevTV.RTS.Units.StarshipCommandPostMesh.FindCommandPost();
                Vector3 origin = cp != null ? cp.position : (ctrl != null ? ctrl.CampCameraWorld() : Vector3.zero);
                // Close-up on Solar Arrays + Atmosphere Processor + Ice Aquifer Drill Mast + Colony Reactor
                PositionQcCamera(origin + new Vector3(11.5f, 1.3f, -1.5f), new Vector3(-7.2f, 5.0f, -11.5f));
                return "ok closeup2 camera set";
            }
            return "error: unknown visualqc arg " + arg;
        }

        static void DismissQcOverlays()
        {
            for (int pass = 0; pass < 3; pass++)
            {
                foreach (var btn in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (btn == null || !btn.interactable) continue;
                    var lbl = btn.GetComponentInChildren<TMPro.TMP_Text>();
                    string txt = lbl != null ? lbl.text : btn.name;
                    if (txt != null && (txt.IndexOf("Continue", StringComparison.OrdinalIgnoreCase) >= 0
                        || txt.IndexOf("Skip", StringComparison.OrdinalIgnoreCase) >= 0))
                        btn.onClick.Invoke();
                }
            }
            // Hide any remaining cutscene/modal root canvases if still fading
            foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (c == null) continue;
                string n = c.name ?? "";
                if (n.IndexOf("Cutscene", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Comms", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Briefing", StringComparison.OrdinalIgnoreCase) >= 0)
                    c.gameObject.SetActive(false);
            }
        }

        static void PositionQcCamera(Vector3 focus, Vector3 offset)
        {
            DismissQcOverlays();
            var cam = Camera.main;
            if (cam == null) return;
            // Disable CinemachineBrain / RTS camera controllers on Camera.main and its parents
            foreach (var mb in cam.GetComponents<MonoBehaviour>())
            {
                if (mb == null) continue;
                string tn = mb.GetType().Name;
                if (tn.IndexOf("Cinemachine", StringComparison.OrdinalIgnoreCase) >= 0
                    || tn.IndexOf("Camera", StringComparison.OrdinalIgnoreCase) >= 0)
                    mb.enabled = false;
            }
            foreach (var mb in cam.GetComponentsInParent<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                string tn = mb.GetType().Name;
                if (tn.IndexOf("Cinemachine", StringComparison.OrdinalIgnoreCase) >= 0
                    || tn.IndexOf("Camera", StringComparison.OrdinalIgnoreCase) >= 0)
                    mb.enabled = false;
            }
            cam.transform.position = focus + offset;
            cam.transform.LookAt(focus);
        }

    }
}