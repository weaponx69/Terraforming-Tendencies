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
                case "isolate":
                {
                    string dir = (arg ?? "").Trim();
                    GameDevTV.RTS.MainGame.MainGameSaveSlots.RootOverride = (dir == "clear" || dir == "null" || dir.Length == 0) ? null : dir;
                    GameDevTV.RTS.MainGame.MainGameSaveSlots.ActiveSlot = -1;
                    return "ok isolate=" + (GameDevTV.RTS.MainGame.MainGameSaveSlots.RootOverride ?? "null");
                }
                case "hgw424":
                    return ExecuteHgw424(arg);
                case "hgw425":
                    return ExecuteHgw425(arg);
                default:
                    return "error: unknown command " + cmd;
            }
        }


        static string ExecuteHgw425(string arg)
        {
            var ctrl = GameDevTV.RTS.MainGame.MainGameController.Instance;
            var col = ctrl != null ? ctrl.Colony : null;
            if (col == null) return "error: no live MainGameColony (enter Play mode first)";
            var map = UnityEngine.Object.FindFirstObjectByType<GameDevTV.RTS.UI.MainGamePlanetMapUI>(UnityEngine.FindObjectsInactive.Include);
            string a = (arg ?? "").Trim().ToLowerInvariant();
            if (a == "status")
            {
                var sb = new System.Text.StringBuilder();
                sb.Append($"ok teams={col.QrfTeams.Count}/{col.MaxQrfTeams()} formed={col.QrfFirstTeamFormed} camp={col.ActiveCampIndex} root={GameDevTV.RTS.MainGame.MainGameSaveSlots.RootOverride ?? "null"}");
                foreach (var t in col.QrfTeams)
                {
                    var v = col.GetQrfTeamView(t);
                    sb.Append($" | {t.name}@{v.StationName} {v.StatusLabel} xp={t.teamXp} crew=[{string.Join("; ", v.CrewLines)}] ribbons={t.ribbons.Count} dep={t.activeDeploymentId}");
                }
                foreach (var d in col.ActiveCrewDeployments)
                    sb.Append($" | dep {d.missionTitle} {d.Phase} qrf={d.qrfTeamId} {d.distanceKm:F0}km travel={d.travelDaysOneWay:F2}d done={d.phaseDaysDone:F2}");
                var rep = col.ComputeSiteReadiness(col.ActiveCampIndex);
                sb.Append($" | grade={rep.Grade}({rep.Score}) qrfBonus={col.QrfStandbyReadinessBonusFor(col.ActiveCampIndex)}");
                return sb.ToString();
            }
            if (a == "open_editor")
            {
                GameDevTV.RTS.UI.MainGameCrewDeployUI.OpenForQrfTeam(col, "", null, () => { });
                return "ok qrf editor opened";
            }
            if (a == "form")
            {
                GameDevTV.RTS.UI.MainGameCrewDeployUI.CloseAll();
                var pool = col.GetQrfAssignableColonists("");
                var ids = new System.Collections.Generic.List<int>();
                for (int role = 0; role < 4 && ids.Count < 4; role++)
                    for (int i = 0; i < pool.Count; i++)
                        if ((int)GameDevTV.RTS.MainGame.MainGameColony.GetColonistFieldRole(pool[i]) == role) { ids.Add(pool[i].Id); break; }
                var veh = col.HasHopper ? GameDevTV.RTS.MainGame.MainGameVehicle.Hopper : GameDevTV.RTS.MainGame.MainGameVehicle.PressurizedRover;
                if (!col.FormQrfTeam(ids, veh, GameDevTV.RTS.MainGame.MissionGearLoadout.TraumaMedkit, out string tid, out string err)) return "error: " + err;
                return "ok formed " + tid + " with " + ids.Count;
            }
            if (a == "open_panel")
            {
                GameDevTV.RTS.UI.MainGameCrewDeployUI.CloseAll();
                GameDevTV.RTS.UI.MainGameQrfUI.OpenPanel(col);
                return "ok panel opened";
            }
            if (a == "select_mission")
            {
                col.EnsureGlobeAnomalies();
                col.EnsureGlobeMissionBoard();
                var pick = col.FindQrfDispatchCandidate();
                if (pick == null) return "error: no mission";
                if (map != null && !GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing) GameDevTV.RTS.UI.MainGamePlanetMapUI.Open();
                map?.SelectAnomaly(pick.id);
                return $"ok selected {pick.id} ({pick.name}) counter={pick.isCounterMission}";
            }
            if (a == "dispatch")
            {
                var pick = col.FindQrfDispatchCandidate();
                if (pick == null) return "error: no mission";
                var team = col.FindNearestReadyQrf(pick, out float km);
                if (team == null) return "error: no ready team";
                if (!col.DispatchQrf(team.teamId, pick.id, out string err)) return "error: " + err;
                var dep = col.FindActiveDeploymentForMission(pick.id);
                if (dep != null) { col.AdvanceCrewDeployments(dep.travelDaysOneWay * 0.5f); col.AdvanceQrfTeams(dep.travelDaysOneWay * 0.5f); }
                if (map != null) { if (!GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing) GameDevTV.RTS.UI.MainGamePlanetMapUI.Open(); map.SelectAnomaly(pick.id); }
                return $"ok dispatched {team.name} to {pick.name} {km:F0} km";
            }
            if (a == "finish")
            {
                for (int i = 0; i < 60 && col.PendingMissionDebrief == null; i++) { col.AdvanceCrewDeployments(5f); col.AdvanceQrfTeams(5f); }
                var debrief = col.PendingMissionDebrief;
                if (debrief == null) return "error: no debrief produced";
                GameDevTV.RTS.UI.MainGameCrewDeployUI.OpenDebrief(col, debrief, null, () => { });
                return $"ok debrief {debrief.MissionTitle} tier={debrief.OutcomeTier} qrf='{debrief.QrfTeamLine}'";
            }
            if (a == "open_deploy")
            {
                col.EnsureGlobeAnomalies();
                col.EnsureGlobeMissionBoard();
                var pick = col.FindQrfDispatchCandidate();
                if (pick == null) return "error: no mission";
                if (map != null && !GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing) GameDevTV.RTS.UI.MainGamePlanetMapUI.Open();
                map?.SelectAnomaly(pick.id);
                GameDevTV.RTS.UI.MainGameCrewDeployUI.OpenForMission(col, pick, null, () => { });
                return $"ok crew select opened for {pick.name}";
            }
            if (a == "close")
            {
                GameDevTV.RTS.UI.MainGameCrewDeployUI.CloseAll();
                GameDevTV.RTS.UI.MainGameQrfUI.ClosePanel();
                return "ok closed";
            }
            if (a == "stations")
                return $"ok stations={col.CountQrfStations()} here={col.CountQrfStationsAt(col.ActiveCampIndex)} max={col.MaxQrfTeams()} canForm={col.CanFormQrfTeam()} camp={col.ActiveCampIndex} tf={col.TerraformChapterActive}";
            if (a == "place_station")
            {
                int tile = -1;
                float best = float.MaxValue;
                UnityEngine.Vector3 cp = UnityEngine.Vector3.zero;
                foreach (var bb in GameDevTV.RTS.Units.BaseBuilding.ActiveBuildings)
                    if (bb != null && bb.ResolvedBuildingSO != null && (bb.ResolvedBuildingSO.Name ?? "").IndexOf("Command Post", System.StringComparison.OrdinalIgnoreCase) >= 0) { cp = bb.transform.position; break; }
                var cellM = typeof(GameDevTV.RTS.MainGame.MainGameController).GetMethod("TryGetCell", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                for (int i = 0; i < col.Board.Tiles.Count; i++)
                {
                    if (!col.Preview(i, GameDevTV.RTS.MainGame.MainGameBuildingId.QrfStation, out _)) continue;
                    object[] ca = new object[] { i, null };
                    if (!(bool)cellM.Invoke(ctrl, ca)) continue;
                    var cell = (UnityEngine.Vector2Int)ca[1];
                    var wp = GameDevTV.RTS.Player.ColonyTileGrid.SnapToCellCenterXZ(GameDevTV.RTS.Player.ColonyTileGrid.CellToWorldOnGround(cell));
                    float dd = (wp - cp).sqrMagnitude;
                    if (dd < best) { best = dd; tile = i; }
                }
                if (tile < 0) return "error: no placeable tile";
                if (!col.TryPlaceImmediate(tile, GameDevTV.RTS.MainGame.MainGameBuildingId.QrfStation, out string perr)) return "error: " + perr;
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
                var defs = typeof(GameDevTV.RTS.MainGame.MainGameController).GetMethod("CollectBuildingDefinitions", flags)?.Invoke(null, null);
                typeof(GameDevTV.RTS.MainGame.MainGameController).GetMethod("ReconcileMissingTileBuildingVisuals", flags)?.Invoke(ctrl, new object[] { defs });
                return $"ok placed station tile={tile} stations={col.CountQrfStations()} canForm={col.CanFormQrfTeam()}";
            }
            return "error: unknown hgw425 subcommand " + a;
        }

        static string ExecuteHgw424(string arg)
        {
            var ctrl = GameDevTV.RTS.MainGame.MainGameController.Instance;
            var col = ctrl != null ? ctrl.Colony : null;
            if (col == null) return "error: no live MainGameColony (enter Play mode first)";
            var map = UnityEngine.Object.FindFirstObjectByType<GameDevTV.RTS.UI.MainGamePlanetMapUI>(UnityEngine.FindObjectsInactive.Include);
            string a = (arg ?? "").Trim().ToLowerInvariant();

            if (a == "status")
            {
                var rep = col.ComputeSiteReadiness(col.ActiveCampIndex);
                return $"ok year={col.Year} camp={col.ActiveCampIndex} roster={col.Roster.Count} deployed={col.CountDeployedColonistsAtActiveCamp()} activeDeps={col.ActiveCrewDeployments.Count} grade={rep.Grade}({rep.Score}) streak={rep.IncidentFreeDays:F1}d doctrines={col.UnlockedDoctrineCount()} comms={col.CrewCommendations.Count} achs={col.UnlockedAchievementCount()}";
            }
            if (a == "open_globe")
            {
                if (map == null) return "error: no MainGamePlanetMapUI";
                GameDevTV.RTS.UI.MainGamePlanetMapUI.Open();
                return "ok globe opened";
            }
            if (a == "prep_age1")
            {
                var brief = UnityEngine.Object.FindFirstObjectByType<GameDevTV.RTS.UI.MainGameBriefingPanel>(UnityEngine.FindObjectsInactive.Include);
                if (brief != null) brief.gameObject.SetActive(false);
                if (!col.TerraformChapterActive)
                {
                    var prop = typeof(GameDevTV.RTS.MainGame.MainGameColony).GetProperty("MainGameStep");
                    prop?.SetValue(col, GameDevTV.RTS.MainGame.MainGameData.MainGameSteps);
                    col.BeginTerraformChapter();
                }
                col.EnsureGlobeAnomalies();
                col.EnsureGlobeMissionBoard();
                return $"ok prep_age1 tf={col.TerraformChapterActive} anomalies={col.GlobeAnomalies.Count}";
            }
            if (a == "open_deploy")
            {
                col.EnsureGlobeAnomalies();
                col.EnsureGlobeMissionBoard();
                GameDevTV.RTS.MainGame.MainGameGlobeAnomalySave pick = null;
                foreach (var an in col.GlobeAnomalies)
                    if (an != null && !an.completed && !an.expired && an.isCounterMission) { pick = an; break; }
                if (pick == null)
                    foreach (var an in col.GlobeAnomalies)
                        if (an != null && !an.completed && !an.expired) { pick = an; break; }
                if (pick == null) return "error: no active globe mission";
                if (map != null && !GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing) GameDevTV.RTS.UI.MainGamePlanetMapUI.Open();
                GameDevTV.RTS.UI.MainGameCrewDeployUI.OpenForMission(col, pick, map != null ? map.transform : null, () => { });
                return $"ok deploy modal opened for {pick.id} ({pick.name})";
            }
            if (a == "launch_mission")
            {
                GameDevTV.RTS.UI.MainGameCrewDeployUI.CloseAll();
                col.EnsureGlobeAnomalies();
                col.EnsureGlobeMissionBoard();
                GameDevTV.RTS.MainGame.MainGameGlobeAnomalySave pick = null;
                foreach (var an in col.GlobeAnomalies)
                    if (an != null && !an.completed && !an.expired && an.isCounterMission && col.FindActiveDeploymentForMission(an.id) == null) { pick = an; break; }
                if (pick == null)
                    foreach (var an in col.GlobeAnomalies)
                        if (an != null && !an.completed && !an.expired && col.FindActiveDeploymentForMission(an.id) == null) { pick = an; break; }
                if (pick == null) return "error: no launchable mission";
                var avail = col.GetDeployableColonists();
                var ids = new System.Collections.Generic.List<int>();
                for (int i = 0; i < avail.Count && ids.Count < 2; i++) ids.Add(avail[i].Id);
                var veh = col.HasHopper ? GameDevTV.RTS.MainGame.MainGameVehicle.Hopper : GameDevTV.RTS.MainGame.MainGameVehicle.PressurizedRover;
                if (!col.LaunchCrewDeployment(pick.id, ids, veh, GameDevTV.RTS.MainGame.MissionGearLoadout.TelemetryRelay, out string err))
                    return "error: " + err;
                // Advance half-way outbound so crew pin is visibly mid-transit on the 3D Mars Globe!
                var dep = col.FindActiveDeploymentForMission(pick.id);
                if (dep != null) col.AdvanceCrewDeployments(dep.travelDaysOneWay * 0.52f);
                if (map != null) { if (!GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing) GameDevTV.RTS.UI.MainGamePlanetMapUI.Open(); map.SelectAnomaly(pick.id); }
                return $"ok launched {pick.name} with {ids.Count} crew ({veh}), deployedNow={col.CountDeployedColonistsAtActiveCamp()}";
            }
            if (a == "complete_mission")
            {
                // Advance enough real game days to complete the active mission on-site and open the Debrief & Commendation screen!
                col.AdvanceCrewDeployments(30f);
                col.AdvancePreventionStreaks(95f); // also verify 90-day streak milestone
                var debrief = col.PendingMissionDebrief;
                if (debrief == null) return "error: no debrief produced";
                if (map != null && !GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing) GameDevTV.RTS.UI.MainGamePlanetMapUI.Open();
                GameDevTV.RTS.UI.MainGameCrewDeployUI.OpenDebrief(col, debrief, map != null ? map.transform : null, () => { });
                return $"ok debrief opened: {debrief.MissionTitle} tier={debrief.OutcomeTier} odds={debrief.SuccessOddsPct}% roll={debrief.RollValue}";
            }
            if (a.StartsWith("prev_tab_"))
            {
                GameDevTV.RTS.UI.MainGameCrewDeployUI.CloseAll();
                int tab = 0;
                int.TryParse(a.Substring("prev_tab_".Length), out tab);
                GameDevTV.RTS.UI.MainGamePreventionUI.OpenTab(col, tab);
                return $"ok prevention tab {tab} opened";
            }
            if (a == "close_all")
            {
                GameDevTV.RTS.UI.MainGameCrewDeployUI.CloseAll();
                GameDevTV.RTS.UI.MainGamePreventionUI.ClosePanel();
                if (map != null && GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing) map.Close();
                return "ok closed all overlays";
            }
            return "error: unknown hgw424 subcommand " + a;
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
            if (arg.StartsWith("isolate "))
            {
                string dir = arg.Substring(8).Trim();
                GameDevTV.RTS.MainGame.MainGameSaveSlots.RootOverride = (dir == "clear" || dir == "null" || dir.Length == 0) ? null : dir;
                GameDevTV.RTS.MainGame.MainGameSaveSlots.ActiveSlot = -1;
                return "ok isolate=" + (GameDevTV.RTS.MainGame.MainGameSaveSlots.RootOverride ?? "null");
            }
            if (arg == "enter_age1")
            {
                if (ctrl == null || ctrl.Colony == null) return "error: no colony";
                var col = ctrl.Colony;
                var prop = typeof(GameDevTV.RTS.MainGame.MainGameColony).GetProperty("MainGameStep");
                prop?.SetValue(col, GameDevTV.RTS.MainGame.MainGameData.MainGameSteps);
                col.BeginTerraformChapter();
                ctrl.RefreshHandUnlocks();
                return $"ok age1 tf={col.TerraformChapterActive} era={col.CurrentEra} year={col.Year}";
            }
            if (arg == "criticalpath_verify")
            {
                if (ctrl == null || ctrl.Colony == null) return "error: no colony";
                var col = ctrl.Colony;
                var st0 = col.GetCriticalPathMissionStatus();
                string headline0 = col.CriticalPathMissionHeadline();
                string advLabel0 = col.NextMissionAdvanceLabel();
                bool canWm0 = col.CanTriggerWanderingMonsterEncounter();
                col.NoteWanderingMonsterEncounter();
                bool canWmAfter = col.CanTriggerWanderingMonsterEncounter();
                float peaceH = col.WanderingMonsterPeaceHoursLeft;
                bool usedLeg = col.WanderingEncounterUsedThisLeg;
                col.BeginMissionAdvanceLeg();
                bool usedAfterReset = col.WanderingEncounterUsedThisLeg;
                int yearBefore = col.Year;
                bool advOk = col.AdvanceToNextMissionEvent(out string advSummary);
                int yearAfter = col.Year;
                bool hasAdv = col.TryGetProactivePreventionAdvisory(out string advisory);
                int skipBtnCount = 0;
                string skipBtnLabels = "";
                foreach (var b in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (b == null) continue;
                    if (b.name.Contains("TimeSkip") || b.name.Contains("Mission Advance"))
                    {
                        skipBtnCount++;
                        var t = b.GetComponentInChildren<TMPro.TMP_Text>(true);
                        skipBtnLabels += (skipBtnLabels.Length > 0 ? " | " : "") + b.name + ":" + (t != null ? t.text : "");
                    }
                }
                return $"ok tf={col.TerraformChapterActive} era={st0.Era} mission={st0.MissionIndex + 1}/{st0.TotalMissions} headline=\"{headline0}\" advBtn=\"{advLabel0}\" wm0={canWm0} wmAfter={canWmAfter} peaceH={peaceH:0} usedLeg={usedLeg}->{usedAfterReset} advOk={advOk} yr={yearBefore}->{yearAfter} hasAdv={hasAdv} skipBtns={skipBtnCount} [{skipBtnLabels}] summary=\"{advSummary}\"";
            }
            if (arg == "openglobe")
            {
                if (!GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing) GameDevTV.RTS.UI.MainGamePlanetMapUI.Open();
                return "ok globe=" + GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing;
            }
            if (arg == "closeglobe")
            {
                if (GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing) GameDevTV.RTS.UI.MainGamePlanetMapUI.Instance?.Close();
                return "ok globe=" + GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing;
            }
                        if (arg == "sweep420_matrix")
            {
                if (ctrl == null || ctrl.Colony == null) return "error: no colony";
                var col = ctrl.Colony;
                var sb = new System.Text.StringBuilder();
                int fails = 0;

                // 1. Vehicle / Polar / Hopper Unlock Matrix
                var saveVeh = (col.HasFlatbed, col.HasRover, col.HasHopper);
                var propF = typeof(GameDevTV.RTS.MainGame.MainGameColony).GetProperty("HasFlatbed");
                var propR = typeof(GameDevTV.RTS.MainGame.MainGameColony).GetProperty("HasRover");
                var propH = typeof(GameDevTV.RTS.MainGame.MainGameColony).GetProperty("HasHopper");
                propF?.SetValue(col, false); propR?.SetValue(col, false); propH?.SetValue(col, false);
                var tv0 = col.TripVehicle(1); // North Polar Cap
                if (tv0 != GameDevTV.RTS.MainGame.MainGameVehicle.PressurizedRover) { fails++; sb.Append($"[FAIL tv0={tv0}] "); }
                propR?.SetValue(col, true);
                var tvR = col.TripVehicle(1);
                bool rp = col.RoverPolarTrip(1);
                if (tvR != GameDevTV.RTS.MainGame.MainGameVehicle.PressurizedRover || !rp) { fails++; sb.Append($"[FAIL tvR={tvR} rp={rp}] "); }
                propH?.SetValue(col, true);
                var tvH = col.TripVehicle(1);
                if (tvH != GameDevTV.RTS.MainGame.MainGameVehicle.Hopper) { fails++; sb.Append($"[FAIL tvH={tvH}] "); }
                propF?.SetValue(col, saveVeh.HasFlatbed); propR?.SetValue(col, saveVeh.HasRover); propH?.SetValue(col, saveVeh.HasHopper);
                sb.Append($"vehMatrix=ok(0:{tv0},R:{tvR}/polar={rp},H:{tvH}) ");

                // 2. All 22 Narrative Missions & Political Cards
                int narrOk = 0, narrErr = 0;
                col.AddStock(GameDevTV.RTS.MainGame.MainGameResourceId.Minerals, 500);
                typeof(GameDevTV.RTS.MainGame.MainGameColony).GetProperty("CurrentEra")?.SetValue(col, GameDevTV.RTS.MainGame.MarsEra.AtmosphericDawn);
                foreach (var def in GameDevTV.RTS.MainGame.MainGameNarrativeMissionData.StoryAndPolitical)
                {
                    var card = col.GetNarrativeMissionCardContent(def.Id);
                    if (string.IsNullOrEmpty(card.Title) || card.Choices == null || card.Choices.Count < 2)
                    { narrErr++; sb.Append($"[FAIL card:{def.Id}] "); continue; }
                    if (!col.ResolveNarrativeMissionChoice(def.Id, 0, out string outMsg) || string.IsNullOrEmpty(outMsg))
                    { narrErr++; sb.Append($"[FAIL resolve:{def.Id}] "); continue; }
                    narrOk++;
                }
                if (narrErr > 0) fails += narrErr;
                sb.Append($"narr={narrOk}/{GameDevTV.RTS.MainGame.MainGameNarrativeMissionData.StoryAndPolitical.Length} laws=({col.ActiveGovernanceLaw},{col.ActivePopulationLaw},{col.ActiveEcologyLaw},{col.ActiveCultureLaw}) ");

                // 3. Camp Switch Persistence (Home -> Outpost 1)
                if (col.PlanetSectors.Count > 1 && ctrl.TryCaptureSnapshot(out var curSnap))
                {
                    col.PlanetSectors[1].Founded = true;
                    if (col.PlanetSectors[1].Crew.Count == 0) col.PlanetSectors[1].Crew.Add(new GameDevTV.RTS.MainGame.MainGameColonistSave { id = 999, name = "Test Outpost Lead" });
                    var nextSnap = col.PrepareCampSwitch(1, curSnap, out _, out string swWhy);
                    bool lawsKept = nextSnap != null && nextSnap.colony != null
                        && nextSnap.colony.lawGovernance == (int)col.ActiveGovernanceLaw
                        && nextSnap.colony.lawPopulation == (int)col.ActivePopulationLaw
                        && nextSnap.colony.lawEcology == (int)col.ActiveEcologyLaw
                        && nextSnap.colony.lawCulture == (int)col.ActiveCultureLaw;
                    bool cfKept = nextSnap?.colony?.cardFlow?.narrativeMissionsCompleted != null && nextSnap.colony.cardFlow.narrativeMissionsCompleted.Count >= 15;
                    bool chronKept = nextSnap?.colony?.chronicle != null && nextSnap.colony.chronicle.entries != null && nextSnap.colony.chronicle.entries.Count > 0;
                    bool freshCmd = nextSnap?.colony != null && !nextSnap.colony.outpostCommandCenterBuilt;
                    if (!lawsKept || !cfKept || !chronKept || !freshCmd) { fails++; sb.Append($"[FAIL switch({swWhy}) laws={lawsKept} cf={cfKept} chron={chronKept} freshCmd={freshCmd}] "); }
                    else sb.Append($"campSwitch=ok(laws,cf={nextSnap.colony.cardFlow.narrativeMissionsCompleted.Count},chron={nextSnap.colony.chronicle.entries.Count},freshCmd=true) ");
                }

                // 4. Save / Load Round-Trip on Isolated Slot #2
                propF?.SetValue(col, true); propR?.SetValue(col, true);
                int prevSlot = GameDevTV.RTS.MainGame.MainGameSaveSlots.ActiveSlot;
                bool prevOwns = GameDevTV.RTS.MainGame.MainGameSaveSlots.RunOwnsSlot;
                GameDevTV.RTS.MainGame.MainGameSaveSlots.ActiveSlot = 1;
                GameDevTV.RTS.MainGame.MainGameSaveSlots.RunOwnsSlot = true;
                bool saved = GameDevTV.RTS.MainGame.MainGameSaveSlots.SaveNow("sweep420");
                string slot2Path = Path.Combine(GameDevTV.RTS.MainGame.MainGameSaveSlots.RootOverride ?? "", "slot_2.json");
                if (!File.Exists(slot2Path)) slot2Path = Path.Combine(GameDevTV.RTS.MainGame.MainGameSaveSlots.RootOverride ?? "", "MainGameSlots", "slot_2.json");
                GameDevTV.RTS.MainGame.MainGameGameSnapshot loaded = File.Exists(slot2Path)
                    ? JsonUtility.FromJson<GameDevTV.RTS.MainGame.MainGameGameSnapshot>(File.ReadAllText(slot2Path)) : null;
                GameDevTV.RTS.MainGame.MainGameSaveSlots.ActiveSlot = prevSlot;
                GameDevTV.RTS.MainGame.MainGameSaveSlots.RunOwnsSlot = prevOwns;
                bool rtOk = saved && loaded != null && loaded.colony != null
                    && loaded.colony.hasFlatbed && loaded.colony.hasRover
                    && loaded.colony.lawGovernance == (int)col.ActiveGovernanceLaw
                    && loaded.colony.cardFlow != null && loaded.colony.cardFlow.narrativeMissionsCompleted.Count >= 15;
                if (!rtOk) { fails++; sb.Append($"[FAIL saveRT saved={saved} pathExists={File.Exists(slot2Path)}] "); }
                else sb.Append("saveRT=ok ");

                return (fails == 0 ? "PASS " : $"FAIL({fails}) ") + sb.ToString();
            }
            if (arg == "sweep420_ship_open")
            {
                bool opened = GameDevTV.RTS.UI.MainGameShipView3D.TryOpen();
                var dp = GameObject.Find("Districts Panel");
                return $"ok shipOpened={opened} isOpen={GameDevTV.RTS.UI.MainGameShipView3D.IsOpen} districtsPanelActive={(dp != null ? dp.activeSelf.ToString() : "null")} declutter={GameDevTV.RTS.UI.ShipHudDeclutter.Active}";
            }
            if (arg == "sweep420_ship_close")
            {
                GameDevTV.RTS.UI.MainGameShipView3D.Close();
                return $"ok shipClosed isOpen={GameDevTV.RTS.UI.MainGameShipView3D.IsOpen}";
            }
            if (arg == "sweep420_globe_hopper")
            {
                if (ctrl == null || ctrl.Colony == null) return "error: no colony";
                var col = ctrl.Colony;
                typeof(GameDevTV.RTS.MainGame.MainGameColony).GetProperty("HasRover")?.SetValue(col, true);
                typeof(GameDevTV.RTS.MainGame.MainGameColony).GetProperty("HasHopper")?.SetValue(col, false);
                var unl = typeof(GameDevTV.RTS.MainGame.MainGameResearch).GetField("unlocked", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(col.Research) as System.Collections.Generic.HashSet<GameDevTV.RTS.MainGame.MainGameResearchId>;
                unl?.Add(GameDevTV.RTS.MainGame.MainGameResearchId.PressurizedRover);
                unl?.Add(GameDevTV.RTS.MainGame.MainGameResearchId.Hopper);
                col.AddStock(GameDevTV.RTS.MainGame.MainGameResourceId.Iron, 100);
                col.AddStock(GameDevTV.RTS.MainGame.MainGameResourceId.Minerals, 100);
                var pm = UnityEngine.Object.FindFirstObjectByType<GameDevTV.RTS.UI.MainGamePlanetMapUI>(FindObjectsInactive.Include);
                if (pm == null) return "error: no planetmap";
                GameDevTV.RTS.UI.MainGamePlanetMapUI.Open();
                var mSel = typeof(GameDevTV.RTS.UI.MainGamePlanetMapUI).GetMethod("SelectSector", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                mSel?.Invoke(pm, new object[] { 4 }); // Polar Shelf
                var dp = GameObject.Find("Districts Panel");
                return $"ok globeHopper showing={GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing} districtsActive={(dp != null ? dp.activeSelf.ToString() : "null")} buildHopperBtn={(pm.GuideBuildHopperButton != null)}";
            }
            if (arg == "sweep420_globe_close")
            {
                var pm = UnityEngine.Object.FindFirstObjectByType<GameDevTV.RTS.UI.MainGamePlanetMapUI>(FindObjectsInactive.Include);
                pm?.Close();
                return $"ok globeClosed showing={GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing}";
            }
            return "error: unknown visualqc arg " + arg;
        }

    }
}
