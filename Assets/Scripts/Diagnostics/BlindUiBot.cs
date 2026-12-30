#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using GameDevTV.RTS.MainGame;

namespace GameDevTV.RTS.Diagnostics
{
    /// <summary>
    /// Editor-only blind playtest bot (Brian t124u). It sees only what is drawn on screen (visible UI text, visible
    /// world labels and their screen positions, reachable buttons) and acts only through input: a virtual mouse and
    /// keyboard (Input System devices) plus pointer events on whatever the EventSystem raycast hits. It never reads
    /// or writes game state. Logs errors, dead ends and stuck spots with screenshots.
    /// </summary>
    public class BlindUiBot : MonoBehaviour
    {
        public static BlindUiBot Instance;
        public static string Status = "idle";
        public static bool Finished;

        string outDir;
        float maxRealSeconds;
        float startReal;
        StreamWriter logW;
        Mouse vm;
        Keyboard vk;
        int shotN;
        int actions;
        readonly List<string> findings = new();
        readonly Dictionary<string, int> errorSeen = new();
        readonly Queue<string> pendingErrors = new();
        readonly Dictionary<string, float> cardCooldown = new(); // card text -> game-hours stamp when it may be retried
        string lastSig = "";
        double sigSinceHours = -1;
        int stuckLevel;
        double gameHours; // from the visible HUD clock
        string hudTime = "", hudRes = "", hint = "", objective = "";
        string farthest = "";
        bool ended;
        string stopPart = "";
        int stopDay = 0;
        bool partStopTriggered = false;

        static readonly string[] ControlLabels =
        { "II", "1x", "10x", "100x", "1000x", "10,000x", "100,000x", "< Q", "E >", "Hide UI", "Show UI", "Less", "More", "Menu (Esc)", "Details", "Help (H)" };
        static readonly string[] AcceptWords =
        { "done", "continue", "ok", "okay", "got it", "close", "dismiss", "confirm", "understood", "start", "begin", "accept",
          "launch", "proceed", "resume", "land", "skip", "next" };
        static readonly string[] AvoidWords =
        { "quit", "restart", "delete", "main menu", "abandon", "cancel contract", "exit", "load", "save", "settings",
          "options", "credits", "demolish", "hide ui", "sector", "less", "more", "back", "cancel", "next camp" };

        public static string Launch(string dir, float maxMinutes)
        {
            if (Instance != null) return "already running";
            var go = new GameObject("BlindUiBot");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<BlindUiBot>();
            Instance.outDir = dir;
            Instance.maxRealSeconds = maxMinutes * 60f;
            Finished = false;
            return "launched";
        }

        public static string Stop()
        {
            if (Instance == null) return "not running";
            Instance.Finish("stopped by harness");
            return "stopping";
        }

        void Start()
        {
            Directory.CreateDirectory(outDir);
            logW = new StreamWriter(Path.Combine(outDir, "bot.log"), false) { AutoFlush = true };
            startReal = Time.realtimeSinceStartup;
            Application.logMessageReceivedThreaded += OnLog;
            // Never swap InputSystem.settings: a non-asset settings object breaks the Input System after a domain reload.
            // The editor routes pointer/keyboard input away from the Game view when it lacks focus
            // (Brian's editor runs unfocused while the bot plays), so world clicks never reached the game.
            // Flip two flags on the existing settings object for the run and put them back in Cleanup.
            var set = InputSystem.settings;
            savedBg = set.backgroundBehavior;
            savedEd = set.editorInputBehaviorInPlayMode;
            set.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            set.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            changedSettings = true;
            // run.sh adds these before Play so the game's own Awake code finds a mouse; reuse them if present.
            vm = InputSystem.devices.OfType<Mouse>().FirstOrDefault(d => d.name == "BlindBotMouse") ?? InputSystem.AddDevice<Mouse>("BlindBotMouse");
            vk = InputSystem.devices.OfType<Keyboard>().FirstOrDefault(d => d.name == "BlindBotKeyboard") ?? InputSystem.AddDevice<Keyboard>("BlindBotKeyboard");
            InitPartStop();
            Log($"bot start screen={Screen.width}x{Screen.height} stopPart='{stopPart}' stopDay={stopDay}");
            StartCoroutine(Run());
        }

        void Update()
        {
            if (vm != null && Mouse.current != vm) vm.MakeCurrent();
            if (vk != null && Keyboard.current != vk) vk.MakeCurrent();
        }

        InputSettings.BackgroundBehavior savedBg;
        InputSettings.EditorInputBehaviorInPlayMode savedEd;
        bool changedSettings;

        GameObject heldGo; PointerEventData heldPed;
        void ReleaseHeld()
        {
            if (heldGo != null && heldPed != null) ExecuteEvents.ExecuteHierarchy(heldGo, heldPed, ExecuteEvents.pointerUpHandler);
            heldGo = null; heldPed = null;
        }

        void OnDestroy() => Cleanup();

        void Cleanup()
        {
            Application.logMessageReceivedThreaded -= OnLog;
            try { ReleaseHeld(); } catch { }
            try
            {
                if (vm != null) InputSystem.RemoveDevice(vm);
                if (vk != null) InputSystem.RemoveDevice(vk);
                vm = null; vk = null;
            }
            catch { }
            try
            {
                if (changedSettings)
                {
                    InputSystem.settings.backgroundBehavior = savedBg;
                    InputSystem.settings.editorInputBehaviorInPlayMode = savedEd;
                    changedSettings = false;
                }
            }
            catch { }
        }

        // ── logging ─────────────────────────────────────────────────────────────

        void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Log || type == LogType.Warning) return;
            if (msg.StartsWith("[BlindBot]")) return;
            string key = msg.Length > 160 ? msg.Substring(0, 160) : msg;
            lock (pendingErrors)
            {
                errorSeen.TryGetValue(key, out int n);
                errorSeen[key] = n + 1;
                if (n == 0)
                {
                    string top = (stack ?? "").Split('\n').FirstOrDefault(l => l.Contains("GameDevTV")) ?? (stack ?? "").Split('\n').FirstOrDefault() ?? "";
                    pendingErrors.Enqueue($"{type}: {key} @ {top.Trim()}");
                }
            }
        }

        string Stamp()
        {
            float t = Time.realtimeSinceStartup - startReal;
            return $"[{(int)(t / 60):00}:{(int)(t % 60):00} | {hudTime}]";
        }

        void Log(string s)
        {
            logW?.WriteLine($"{Stamp()} {s}");
        }

        string Shot(string tag)
        {
            shotN++;
            string safe = Regex.Replace(tag, "[^a-zA-Z0-9_-]+", "_");
            if (safe.Length > 40) safe = safe.Substring(0, 40);
            string p = Path.Combine(outDir, $"{shotN:000}_{safe}.png");
            ScreenCapture.CaptureScreenshot(p);
            return p;
        }

        void Finding(string kind, string what)
        {
            string p = Shot(kind);
            string line = $"{Stamp()} {kind}: {what} | shot={Path.GetFileName(p)}";
            findings.Add(line);
            File.AppendAllText(Path.Combine(outDir, "findings.txt"), line + "\n");
            Log("FINDING " + kind + ": " + what);
        }

        void FlushErrors()
        {
            lock (pendingErrors)
            {
                while (pendingErrors.Count > 0) Finding("error", pendingErrors.Dequeue());
            }
        }

        // ── vision ──────────────────────────────────────────────────────────────

        struct Txt { public string Text; public Vector2 Pos; public Rect Rect; public bool World; }
        struct Btn { public Selectable Sel; public string Label; public Vector2 Pos; public GameObject Hit; }

        static float GroupAlpha(Component c)
        {
            float a = 1f;
            foreach (var g in c.GetComponentsInParent<CanvasGroup>())
            {
                a *= g.alpha;
                if (g.ignoreParentGroups) break;
            }
            return a;
        }

        static Camera GameCam() => Camera.main;

        List<Txt> SeeTexts(bool worldToo)
        {
            var list = new List<Txt>();
            var cam = GameCam();
            foreach (var t in FindObjectsByType<TMP_Text>(FindObjectsSortMode.None))
            {
                if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text) || t.color.a < 0.05f) continue;
                var canvas = t.canvas;
                bool world = canvas == null || canvas.renderMode == RenderMode.WorldSpace;
                if (world && !worldToo) continue;
                if (canvas != null && (!canvas.enabled || GroupAlpha(t) < 0.05f)) continue;
                Vector2 pos; Rect rect;
                var rt = t.rectTransform;
                if (!world)
                {
                    var root = canvas.rootCanvas;
                    Camera c = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
                    var corners = new Vector3[4];
                    rt.GetWorldCorners(corners);
                    Vector2 a = RectTransformUtility.WorldToScreenPoint(c, corners[0]);
                    Vector2 b = RectTransformUtility.WorldToScreenPoint(c, corners[2]);
                    rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
                    pos = rect.center;
                }
                else
                {
                    if (cam == null) continue;
                    Vector3 sp = cam.WorldToScreenPoint(rt.position);
                    if (sp.z <= 0f) continue;
                    pos = sp; rect = new Rect(pos.x - 5, pos.y - 5, 10, 10);
                }
                if (pos.x < 0 || pos.y < 0 || pos.x > Screen.width || pos.y > Screen.height) continue;
                list.Add(new Txt { Text = t.GetParsedText(), Pos = pos, Rect = rect, World = world });
            }
            return list;
        }

        GameObject TopHit(Vector2 pos)
        {
            var es = EventSystem.current;
            if (es == null) return null;
            var ped = new PointerEventData(es) { position = pos };
            var hits = new List<RaycastResult>();
            es.RaycastAll(ped, hits);
            return hits.Count > 0 ? hits[0].gameObject : null;
        }

        List<Btn> SeeButtons()
        {
            var list = new List<Btn>();
            foreach (var s in Selectable.allSelectablesArray)
            {
                if (s == null || !s.isActiveAndEnabled || !s.IsInteractable()) continue;
                if (s is Scrollbar || s is Slider || s is InputField || s is TMP_InputField) continue;
                if (GroupAlpha(s) < 0.05f) continue;
                var rt = s.transform as RectTransform;
                if (rt == null) continue;
                var canvas = s.GetComponentInParent<Canvas>();
                if (canvas == null) continue;
                var root = canvas.rootCanvas;
                Camera c = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
                Vector2 pos = RectTransformUtility.WorldToScreenPoint(c, rt.TransformPoint(rt.rect.center));
                if (pos.x < 0 || pos.y < 0 || pos.x > Screen.width || pos.y > Screen.height) continue;
                var hit = TopHit(pos);
                if (hit == null || !(hit == s.gameObject || hit.transform.IsChildOf(s.transform))) continue;
                var sb = new StringBuilder();
                foreach (var t in s.GetComponentsInChildren<TMP_Text>())
                    if (t.isActiveAndEnabled && !string.IsNullOrWhiteSpace(t.text)) sb.Append(t.GetParsedText().Replace("\n", " ")).Append(" | ");
                list.Add(new Btn { Sel = s, Label = sb.ToString().Trim(' ', '|'), Pos = pos, Hit = hit });
            }
            return list;
        }

        // ── input ───────────────────────────────────────────────────────────────

        int inputPath; // 0 unknown, 1 queued events work, 2 direct state writes
        bool loggedInput;
        int directMoves;

        void SendMouse(MouseState st)
        {
            if (vm == null) return;
            vm.MakeCurrent();
            if (inputPath == 2) InputState.Change(vm, st);
            else InputSystem.QueueStateEvent(vm, st);
        }

        bool At(Vector2 p) => vm != null && (vm.position.ReadValue() - p).sqrMagnitude < 1f;

        IEnumerator MouseTo(Vector2 p)
        {
            // HGW-310 run3: the first probe waited only 2 frames; when the queued move had not been processed yet the bot
            // switched to direct state writes for the whole run. Direct writes move the pointer (hover trail shows) but the
            // game never sees the button press, so survey ? clicks and map placement clicks did nothing. Give queued events
            // more time, and keep re-trying them later if direct writes were chosen.
            if (inputPath != 2 || ++directMoves % 10 == 0)
            {
                vm.MakeCurrent();
                InputSystem.QueueStateEvent(vm, new MouseState { position = p });
                for (int f = 0; f < 12 && !At(p); f++) yield return null;
                if (At(p))
                {
                    if (inputPath == 2) Log("  input: queued events work now; leaving direct state writes");
                    inputPath = 1;
                }
                else if (inputPath == 0) inputPath = 2;
            }
            if (inputPath == 2)
            {
                InputState.Change(vm, new MouseState { position = p });
                yield return null;
            }
            if (!loggedInput)
            {
                loggedInput = true;
                Log($"input path={(inputPath == 1 ? "queued events" : "direct state")} current={(Mouse.current == vm)} pos={Mouse.current?.position.ReadValue()}");
            }
        }

        IEnumerator MouseClick(Vector2 p, MouseButton button = MouseButton.Left)
        {
            yield return MouseTo(p);
            // Press through queued events whenever they work; on the direct path also queue the press so the
            // Input System records a real press edge (wasPressedThisFrame) for world clicks.
            if (inputPath == 2 && vm != null) InputSystem.QueueStateEvent(vm, new MouseState { position = p }.WithButton(button, true));
            SendMouse(new MouseState { position = p }.WithButton(button, true));
            yield return null;
            bool pressedSeen = button == MouseButton.Left ? vm.leftButton.isPressed : vm.rightButton.isPressed;
            yield return null;
            if (inputPath == 2 && vm != null) InputSystem.QueueStateEvent(vm, new MouseState { position = p });
            SendMouse(new MouseState { position = p });
            yield return null;
            yield return null;
            if (!pressedSeen) Log("  warn: virtual mouse press not seen by the Input System");
        }

        IEnumerator Key(Key k)
        {
            vk.MakeCurrent();
            if (inputPath == 2) InputState.Change(vk, new KeyboardState(k)); else InputSystem.QueueStateEvent(vk, new KeyboardState(k));
            yield return null;
            yield return null;
            if (inputPath == 2) InputState.Change(vk, new KeyboardState()); else InputSystem.QueueStateEvent(vk, new KeyboardState());
            yield return null;
            yield return null;
        }

        // ── timeline playhead (drag forward to skip time) ─────────────────────────
        int playheadFails, playheadDrags, playheadOk; bool walkJogLogged, walkJumpFound;
        double playheadGameMinutes;
        static readonly Regex GameClockRx = new Regex(@"(?:Week\s+(\d+)\s*.\s*Day\s+(\d+)/7|Day\s+(\d+))\s*.\s*(\d\d):(\d\d)");

        double GameMinutes()
        {
            var m = GameClockRx.Match(hudTime ?? "");
            if (!m.Success) return -1;
            int totalDays = m.Groups[1].Success
                ? int.Parse(m.Groups[1].Value) * 7 + int.Parse(m.Groups[2].Value) - 1
                : int.Parse(m.Groups[3].Value) - 1;
            return (totalDays * 24 + int.Parse(m.Groups[4].Value)) * 60.0
                   + int.Parse(m.Groups[5].Value);
        }

        static bool Draggable(GameObject go) => go != null && ExecuteEvents.GetEventHandler<IBeginDragHandler>(go) != null;

        /// <summary>The playhead is the "NOW" (or "D3 08:00") tag on the bottom strip; find a draggable spot under it.</summary>
        bool FindPlayhead(List<Txt> ui, out Vector2 pos)
        {
            pos = default;
            foreach (var t in ui.Where(t => !t.World && t.Pos.y < Screen.height * 0.12f
                         && (t.Text.Trim() == "NOW" || Regex.IsMatch(t.Text.Trim(), @"^D\d+ \d\d?:\d\d"))))
            {
                for (float dy = 0; dy <= 30; dy += 3)
                    foreach (var p in new[] { new Vector2(t.Pos.x, t.Pos.y - dy), new Vector2(t.Pos.x, t.Pos.y + dy) })
                        if (p.y > 0 && Draggable(TopHit(p))) { pos = p; return true; }
            }
            return false;
        }

        IEnumerator DragPlayhead(Vector2 from, List<Txt> ui, List<Btn> buttons)
        {
            actions++; playheadDrags++;
            // Aim just past the nearest mark to the right on the strip (a job finishing), else a fifth of the screen ahead.
            float stripTop = Screen.height * 0.12f;
            var marks = ui.Where(t => !t.World && t.Pos.y < stripTop && t.Pos.x > from.x + 12 && t.Text.Trim() != "NOW")
                .Select(t => t.Pos.x)
                .Concat(buttons.Where(b => b.Pos.y < stripTop && b.Pos.x > from.x + 12).Select(b => b.Pos.x))
                .OrderBy(x => x).ToList();
            float toX = marks.Count > 0 ? marks[0] + 8f : from.x + Screen.width * 0.2f;
            toX = Mathf.Min(toX, Screen.width * 0.985f);
            if (toX <= from.x + 4f) { playheadFails++; yield break; }
            var to = new Vector2(toX, from.y);

            var es = EventSystem.current;
            var hits = new List<RaycastResult>();
            var ped = new PointerEventData(es) { position = from, pressPosition = from, button = PointerEventData.InputButton.Left };
            es.RaycastAll(ped, hits);
            if (hits.Count == 0) { playheadFails++; yield break; }
            var rr = hits[0];
            ped.pointerCurrentRaycast = rr; ped.pointerPressRaycast = rr;
            double before = GameMinutes();
            string beforeTime = hudTime;
            bool enRouteBefore = ui.Any(t => t.Text.IndexOf("en route", StringComparison.OrdinalIgnoreCase) >= 0);
            yield return MouseTo(from);
            ExecuteEvents.ExecuteHierarchy(rr.gameObject, ped, ExecuteEvents.pointerEnterHandler);
            var press = ExecuteEvents.ExecuteHierarchy(rr.gameObject, ped, ExecuteEvents.pointerDownHandler);
            ped.pointerPress = press; ped.rawPointerPress = rr.gameObject;
            var dragGo = ExecuteEvents.GetEventHandler<IDragHandler>(rr.gameObject);
            ped.pointerDrag = dragGo;
            if (dragGo != null) ExecuteEvents.Execute(dragGo, ped, ExecuteEvents.initializePotentialDrag);
            yield return null;
            ped.dragging = true;
            if (dragGo != null) ExecuteEvents.Execute(dragGo, ped, ExecuteEvents.beginDragHandler);
            for (int i = 1; i <= 8; i++)
            {
                var p = Vector2.Lerp(from, to, i / 8f);
                ped.delta = p - ped.position; ped.position = p;
                yield return MouseTo(p);
                if (dragGo != null) ExecuteEvents.Execute(dragGo, ped, ExecuteEvents.dragHandler);
            }
            // Read what the strip says before letting go (the tag shows the target time).
            string aim = string.Join(" ", SeeTexts(false).Where(t => t.Pos.y < stripTop && Regex.IsMatch(t.Text.Trim(), @"^D\d \d")).Select(t => t.Text.Trim()));
            ExecuteEvents.ExecuteHierarchy(press ?? rr.gameObject, ped, ExecuteEvents.pointerUpHandler);
            if (dragGo != null) ExecuteEvents.Execute(dragGo, ped, ExecuteEvents.endDragHandler);
            ped.dragging = false;

            // Wait for the jump to land (the strip says "Jumping…" while it runs).
            float until = Time.realtimeSinceStartup + 40f;
            string stripMsg = "";
            while (Time.realtimeSinceStartup < until && !ended)
            {
                yield return new WaitForSecondsRealtime(0.5f);
                FlushErrors();
                var now = SeeTexts(false);
                ReadHud(now);
                stripMsg = string.Join(" | ", now.Where(t => t.Pos.y < stripTop && Regex.IsMatch(t.Text, "Jump|jump|Forward only|Drag")).Select(t => t.Text.Trim()));
                if (stripMsg.IndexOf("Jumping", StringComparison.OrdinalIgnoreCase) < 0 && Time.realtimeSinceStartup > until - 38f) break;
            }
            double after = GameMinutes();
            double gained = before >= 0 && after >= 0 ? after - before : -1;
            Log($"  playhead drag {from.x:0}->{to.x:0} aim='{aim}' strip='{Short(stripMsg, 80)}' game +{gained:0} min ({Short(beforeTime, 60)} -> {Short(hudTime, 60)})");
            if (gained > 1) { playheadOk++; playheadGameMinutes += gained; playheadFails = 0; }
            if (!walkJumpFound && enRouteBefore && gained > 16 * 60
                && SeeTexts(false).Any(t => t.Text.IndexOf("en route", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                walkJumpFound = true;
                Finding("playhead_walk", $"After a playhead jump of {gained / 60:0} game hours a build crew is still 'Crew en route' (walk did not advance during the jump).");
            }
            else
            {
                playheadFails++;
                if (stripMsg.IndexOf("Cannot jump", StringComparison.OrdinalIgnoreCase) >= 0)
                    Finding("playhead", $"Dragged the timeline playhead forward but the strip said '{Short(stripMsg, 80)}'; clock did not move. Hint: {Short(hint, 100)}");
                else if (playheadFails == 3)
                    Finding("playhead", $"Three playhead drags in a row did not move the clock (strip: '{Short(stripMsg, 80)}'). Falling back to the speed buttons.");
            }
            if (Regex.IsMatch(hudTime ?? "", "JOG|PAUSED") == false) { }
        }


        // ── timeline hold (Dec 2026 time model): pick a HOLD SPEED, then hold the left mouse on the bar ahead of NOW ──
        int holdFails; bool holdPathLogged;
        bool wakeLogged;
        /// <summary>Hover the bottom edge so the auto-hidden minimal timeline expands (playtest bot only).</summary>
        bool timelineWakeTried;
        bool hintFirstWaiting;
        bool kiloDeployed; int kiloPageTries;
        IEnumerator WakeTimeline()
        {
            yield return MouseTo(new Vector2(Screen.width * 0.5f, 6f));
            yield return new WaitForSecondsRealtime(0.6f);
            var ui = SeeTexts(false);
            if (FindPlayhead(ui, out _) && !wakeLogged) { wakeLogged = true; Log("  timeline was hidden; hovered the bottom edge to wake it"); }
        }
        static readonly Regex SituationChoice = new(@"^\s*[-\u2013\u2014]\s+(.+?)\s+[-\u2013\u2014]\s*(\|.*)?$", RegexOptions.Singleline);

        bool PaceNeedsAttention(List<Btn> buttons)
        {
            string txt = string.Join(" || ", SeeTexts(false).Select(t => t.Text)) + " " + (hudRes ?? "") + " " + (hint ?? "") + " " + (objective ?? "");
            if (Regex.IsMatch(txt, @"BATT EMPTY|ship battery is empty|POWER FORECAST:\s*(short|battery running down)|EARLY WARNING|SHIP BATTERY IS DRAINING|POWER IS RUNNING SHORT|POWER SITUATION|BEST POWER ROUTING|OXYGEN IS RUNNING LOW|WATER IS RUNNING LOW", RegexOptions.IgnoreCase)) return true;
            if (SeeTexts(true).Any(t => t.World && Regex.IsMatch(t.Text, @"NO POWER|OVERLOADED|SHIP BATTERY EMPTY", RegexOptions.IgnoreCase))) return true;
            if (buttons != null && buttons.Any(b => SituationChoice.IsMatch(b.Label ?? ""))) return true;
            var col = MainGameController.Instance?.Colony;
            if (col != null)
            {
                if (col.EarlyPowerWarningActive(out _) || col.EarlyOxygenWarningActive() || col.EarlyWaterWarningActive() || col.EarlyHydroponicsWarningActive()) return true;
                var want = Regex.Match((hint ?? "") + " " + (objective ?? ""), @"\bresearch ([A-Z][A-Za-z\-]+(?: [A-Z][A-Za-z\-]+){0,3})", RegexOptions.IgnoreCase);
                if (want.Success && col.Research != null && col.Research.Active == MainGameResearchId.None
                    && !Regex.IsMatch(want.Groups[1].Value, @"team|points|lab", RegexOptions.IgnoreCase)) return true;
            }
            return false;
        }

        IEnumerator HoldTimeline(Vector2 ph, List<Btn> buttons, bool walking)
        {
            actions++; playheadDrags++;
            if (!prologueDoneLogged && MainGameController.Instance?.Colony?.TerraformChapterActive == true) prologueDoneLogged = true;
            string want = walking ? (prologueDoneLogged ? "10,000x" : "1000x") : (prologueDoneLogged ? "100,000x" : "10,000x");
            // HGW-313 (Brian 2026-12-23): the bot kept failing because it speed-ran at 100,000x instead of making logical
            // choices. Hold a slower pace while power is short, a Science Lab is unpowered, an early warning is up,
            // or the objective's research has not been started yet.
            if (want == "100,000x" && PaceNeedsAttention(buttons)) want = "10,000x";
            var sp = buttons.FirstOrDefault(b => LabelIs(b.Label, want));
            if (sp.Sel != null && lastHoldSpeed != want) { yield return ClickButton(sp, "hold speed " + want); lastHoldSpeed = want; }
            var barGo = TopHit(ph);
            if (barGo == null) { holdFails++; yield break; }
            // Rightmost point of the draggable timeline track, staying left of the HOLD SPEED buttons on the far right.
            Vector2 at = new Vector2(Mathf.Min(ph.x + 60f, Screen.width * 0.76f), ph.y);
            for (float x = Screen.width * 0.76f; x > ph.x + 20f; x -= 8f)
            {
                var p = new Vector2(x, ph.y);
                var h = TopHit(p);
                if (h != null && (h == barGo || Draggable(h))) { at = p; break; }
            }
            double before = GameMinutes();
            string beforeTime = hudTime, startHint = hint;
            int startButtons = buttons.Count;
            yield return MouseTo(at);
            // Real path: press the virtual mouse button and keep it down (the UI input module delivers PointerDown).
            SendMouse(new MouseState { position = at }.WithButton(MouseButton.Left, true));
            bool viaEvents = false; GameObject evGo = null; PointerEventData ped = null;
            float t0 = Time.realtimeSinceStartup, until = t0 + 25f;
            while (Time.realtimeSinceStartup < until && !ended)
            {
                yield return new WaitForSecondsRealtime(0.5f);
                FlushErrors();
                var now = SeeTexts(false);
                ReadHud(now);
                if (!viaEvents && Time.realtimeSinceStartup - t0 > 1.6f && GameMinutes() - before < 1)
                {
                    // Fallback: deliver the press straight to the bar under the cursor.
                    SendMouse(new MouseState { position = at });
                    yield return null;
                    var es = EventSystem.current;
                    evGo = TopHit(at);
                    if (es == null || evGo == null) break;
                    ped = new PointerEventData(es) { position = at, pressPosition = at, button = PointerEventData.InputButton.Left };
                    ped.pointerCurrentRaycast = new RaycastResult { gameObject = evGo }; ped.pointerPressRaycast = ped.pointerCurrentRaycast;
                    ExecuteEvents.ExecuteHierarchy(evGo, ped, ExecuteEvents.pointerDownHandler);
                    viaEvents = true;
                }
                if (Regex.Replace(hint ?? "", @"\d+", "#") != Regex.Replace(startHint ?? "", @"\d+", "#") || SeeButtons().Count != startButtons) break;
                if (now.Any(t => !t.World && t.Text.IndexOf("Arrived at", StringComparison.OrdinalIgnoreCase) >= 0)) break;
            }
            if (viaEvents && evGo != null) ExecuteEvents.ExecuteHierarchy(evGo, ped, ExecuteEvents.pointerUpHandler);
            else SendMouse(new MouseState { position = at });
            yield return null; yield return null;
            ReadHud(SeeTexts(false));
            double gained = before >= 0 && GameMinutes() >= 0 ? GameMinutes() - before : -1;
            if (hudTime.StartsWith("JOG") && holdFails == 0 && !jogStuckLogged) { jogStuckLogged = true; Log($"  note: HUD still says {Short(hudTime, 30)} right after releasing the bar"); }
            if (!holdPathLogged || gained <= 1) { holdPathLogged = true; Log($"  timeline hold at x={at.x:0} speed={want} path={(viaEvents ? "pointer events" : "virtual mouse button")} game +{gained:0} min ({Short(beforeTime, 50)} -> {Short(hudTime, 50)})"); }
            if (gained > 1) { playheadOk++; playheadGameMinutes += gained; holdFails = 0; }
            else if (++holdFails == 3) Finding("timeline", $"Three timeline holds in a row did not move the clock. Hint: {Short(hint, 100)}");
        }
        string lastHoldSpeed = ""; bool jogStuckLogged, prologueDoneLogged; int shipBayClicks; bool shipFittingHydroponics; float hydroTriedUntil, powerFixCooldownUntil, podSalvageTriedUntil, researchTriedUntil; bool needSurveyBeforeBuild; readonly List<Vector2> refusedSpots = new(); float mapNextOpen, mapStayUntil; string stickyHint = ""; public static bool PreferContinue; float handPagesResetAt; bool needFuelPlant; int powerPageTries; bool powerPagingForward; int researchPageTries; bool researchPagingForward; int surveyPageTries; float surveyHoldUntil; int fuelPageTries; bool fuelPagingForward; int fuelCo2Built, fuelSabatierBuilt; bool needIronChain; int ironPageTries; bool ironPagingForward; int regolithBuilt, ironRefineryBuilt; float wasteRecyclerTriedUntil;
        float timeSkipNextAt;
        bool victoryLogged;
        float habitatTriedUntil;
        IEnumerator ClickAt(Vector2 p, string why)
        {
            actions++;
            Log($"click at ({p.x:0},{p.y:0}) ({why})");
            yield return MouseClick(p);
            yield return new WaitForSecondsRealtime(0.8f);
        }


        /// <summary>Press and hold a visible button (jog shuttle) until <paramref name="seconds"/> pass or the screen asks for something.</summary>
        IEnumerator HoldButton(Btn b, float seconds, string why)
        {
            actions++;
            yield return MouseTo(b.Pos);
            var es = EventSystem.current;
            var hit = TopHit(b.Pos);
            if (es == null || hit == null) yield break;
            var ped = new PointerEventData(es) { position = b.Pos, button = PointerEventData.InputButton.Left };
            ped.pointerCurrentRaycast = new RaycastResult { gameObject = hit };
            ExecuteEvents.ExecuteHierarchy(hit, ped, ExecuteEvents.pointerEnterHandler);
            var down = ExecuteEvents.ExecuteHierarchy(hit, ped, ExecuteEvents.pointerDownHandler);
            heldGo = down ?? hit; heldPed = ped;
            float until = Time.realtimeSinceStartup + seconds;
            string startHint = hint;
            int startButtons = SeeButtons().Count;
            while (Time.realtimeSinceStartup < until && !ended)
            {
                yield return new WaitForSecondsRealtime(0.5f);
                FlushErrors();
                ReadHud(SeeTexts(false));
                if (hint != startHint || SeeButtons().Count != startButtons) break; // something new to read
            }
            ReleaseHeld();
            if (playheadFails >= 3) playheadFails = 2; // retry the playhead once after each hold
            if (holdFails >= 3) holdFails = 2;
            yield return null;
        }

        /// <summary>Click a visible button: move the virtual mouse there and deliver the pointer events to what the raycast hits.</summary>
        readonly Dictionary<string, int> dialogClicks = new();
        readonly Dictionary<string, float> spamUntil = new();
        /// <summary>The same dialog button pressed 3+ times without leaving: it cycles (e.g. "Endurance 4 - next"), so leave it alone for a minute.</summary>
        bool Spammed(string label)
        {
            if (spamUntil.TryGetValue(label, out float u) && Time.realtimeSinceStartup < u) return true;
            dialogClicks.TryGetValue(label, out int n);
            if (n >= 3) { spamUntil[label] = Time.realtimeSinceStartup + 60f; dialogClicks[label] = 0; Log($"  skipping [{Short(label, 50)}]: clicked 3x without the dialog closing"); return true; }
            return false;
        }

        IEnumerator ClickButton(Btn b, string why)
        {
            actions++;
            if (why == "dialog") { dialogClicks.TryGetValue(b.Label, out int n); dialogClicks[b.Label] = n + 1; }
            else dialogClicks.Clear();
            Log($"click [{b.Label}] ({why})");
            yield return MouseTo(b.Pos);
            var es = EventSystem.current;
            var hit = TopHit(b.Pos);
            if (es == null || hit == null) { Log("  nothing under the pointer any more"); yield break; }
            var ped = new PointerEventData(es) { position = b.Pos, button = PointerEventData.InputButton.Left, clickCount = 1 };
            ped.pointerCurrentRaycast = new RaycastResult { gameObject = hit };
            ExecuteEvents.ExecuteHierarchy(hit, ped, ExecuteEvents.pointerEnterHandler);
            var down = ExecuteEvents.ExecuteHierarchy(hit, ped, ExecuteEvents.pointerDownHandler);
            ped.pointerPress = down ?? ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
            ped.rawPointerPress = hit;
            yield return null;
            ExecuteEvents.Execute(ped.pointerPress, ped, ExecuteEvents.pointerUpHandler);
            var clickTarget = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
            if (clickTarget != null) ExecuteEvents.Execute(clickTarget, ped, ExecuteEvents.pointerClickHandler);
            yield return null;
            yield return new WaitForSecondsRealtime(0.25f);
        }

        // ── reading the HUD ─────────────────────────────────────────────────────

        static readonly Regex ClockRx = new(@"(?:Week\s+(\d+)\s*.\s*Day\s+(\d+)/7|Day\s+(\d+))\s*.\s*(\d\d):(\d\d)");
        static readonly Regex MaterialsRx = new(@"materials\s+(\d+)", RegexOptions.IgnoreCase);

        void ReadHud(List<Txt> ui)
        {
            hint = ""; objective = "";
            foreach (var t in ui)
            {
                var m = ClockRx.Match(t.Text);
                if (m.Success && t.Text.Contains("TIME"))
                {
                    hudTime = t.Text.Replace("TIME", "").Trim();
                    if (hudTime.Length > 90) hudTime = hudTime.Substring(0, 90);
                    int totalDays = m.Groups[1].Success
                        ? int.Parse(m.Groups[1].Value) * 7 + int.Parse(m.Groups[2].Value) - 1
                        : int.Parse(m.Groups[3].Value) - 1;
                    gameHours = totalDays * 24.0
                                + int.Parse(m.Groups[4].Value) + int.Parse(m.Groups[5].Value) / 60.0;
                }
                if (t.Text.IndexOf("materials", StringComparison.OrdinalIgnoreCase) >= 0 && t.Text.Contains("AIR")) hudRes = t.Text;
                if (t.Text.StartsWith("DO THIS:")) hint = t.Text;
                // Dec 2026 HUD: the objective lives in one pill above the cards: "STEP 2   Build ..." / "TERRAFORMING   ...".
                if (!t.World)
                {
                    string plain = Regex.Replace(t.Text, "<[^>]+>", "").Trim();
                    var pm = Regex.Match(plain, @"^(STEP \d+|OUTPOST SETUP\s*-\s*STEP \d+/\d+|TERRAFORMING|PROLOGUE COMPLETE|CONTRACT CANCELLED)\s+(.+)$", RegexOptions.Singleline);
                    if (pm.Success && t.Rect.yMax < Screen.height * 0.6f)
                    {
                        string p2 = pm.Groups[2].Value.Trim();
                        hint = p2.StartsWith("DO THIS:", StringComparison.Ordinal) ? p2 : "DO THIS: " + p2;
                        string tag = pm.Groups[1].Value;
                        objective = (tag.StartsWith("STEP") ? "PROLOGUE - " + tag.Replace("STEP", "Step") : tag) + " " + pm.Groups[2].Value.Trim();
                    }
                }
                if (t.Text.StartsWith("PROLOGUE") || t.Text.StartsWith("CHAPTER") || t.Text.Contains("Step ")) if (t.Text.Length > objective.Length && t.Rect.yMax > Screen.height * 0.8f) objective = t.Text;
            }
        }

        int Materials()
        {
            var m = MaterialsRx.Match(hudRes);
            return m.Success ? int.Parse(m.Groups[1].Value) : -1;
        }

        static bool LabelIs(string label, string w) =>
            string.Equals(label.Trim(), w, StringComparison.OrdinalIgnoreCase);

        static bool HasWord(string label, string w) =>
            Regex.IsMatch(label, @"(^|[^a-z])" + Regex.Escape(w) + @"([^a-z]|$)", RegexOptions.IgnoreCase);

        bool IsControl(Btn b) => ControlLabels.Any(c => LabelIs(b.Label, c)) || b.Label.StartsWith("Sector") || b.Label.StartsWith("Next camp", StringComparison.OrdinalIgnoreCase) || b.Label.StartsWith("Next:", StringComparison.OrdinalIgnoreCase) || LabelIs(b.Label, "Next >") || LabelIs(b.Label, "Home");

        // ── main loop ───────────────────────────────────────────────────────────

        float jogUntilHours;
        float idleSince; bool slotPickTried, hiddenMarkFound; int handPages;
        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(1f);
            while (!ended)
            {
                if (maxRealSeconds > 0f && Time.realtimeSinceStartup - startReal > maxRealSeconds) { Finish("real-time cap reached"); yield break; }
                FlushErrors();
                CheckPartStop();
                if (ended) yield break;
                IEnumerator step = null;
                try { step = Decide(); }
                catch (Exception e) { Log("bot decide error: " + e.Message); }
                if (step != null) { yield return step; idleSince = Time.realtimeSinceStartup; }
                else if (Time.realtimeSinceStartup - idleSince > 20f)
                {
                    idleSince = Time.realtimeSinceStartup;
                    var bs = SeeButtons();
                    Log($"idle 20s; buttons seen: {Short(string.Join(" ; ", bs.Select(b => $"[{b.Label}]@{b.Pos.x:0},{b.Pos.y:0}")), 600)}");
                    Shot("idle");
                }
                Status = $"running {Stamp()} actions={actions} findings={findings.Count} hint={Short(hint, 70)}";
                yield return new WaitForSecondsRealtime(0.4f);
            }
        }

        static string Short(string s, int n) => string.IsNullOrEmpty(s) ? "" : (s.Length > n ? s.Substring(0, n) : s).Replace("\n", " ");

        string hintLeadForDispatch()
        {
            string h = string.IsNullOrEmpty(hint) ? stickyHint : hint;
            int t = (h ?? "").IndexOf("(Then:", StringComparison.OrdinalIgnoreCase);
            return t >= 0 ? h.Substring(0, t) : (h ?? "");
        }

        // ── MCP live control (Brian 2026-12-23: "write an mcp in the bot so you can tweak it as you go") ──
        // hgw bot-mcp writes <blind run root>/control/bot_control.json; the bot polls it every decision and writes
        // bot_status.json back. Only the isolated blind-playtest folder is used.
        [Serializable]
        class McpControl
        {
            public int seq;
            public bool paused;
            public List<string> skip_cards = new List<string>();
            public List<string> prefer_cards = new List<string>();
            public string click_label = "";
            public int click_seq;
            public float stuck_days;
            public string oneshot = "";
            public int oneshot_seq;
            public string stop_part = "";
            public int stop_day;
        }
        McpControl mcp = new McpControl();
        int mcpClickDone, mcpOneshotDone;
        float mcpNextPoll, mcpNextStatus;
        string mcpNote = "";

        string McpDir()
        {
            string parent = null;
            try { parent = Path.GetDirectoryName(outDir ?? ""); } catch (Exception) { }
            return Path.Combine(string.IsNullOrEmpty(parent) ? "/tmp/hgw_blind_start" : parent, "control");
        }

        void McpPoll()
        {
            if (Time.realtimeSinceStartup < mcpNextPoll) return;
            mcpNextPoll = Time.realtimeSinceStartup + 0.5f;
            try
            {
                string p = Path.Combine(McpDir(), "bot_control.json");
                if (!File.Exists(p)) return;
                var c = JsonUtility.FromJson<McpControl>(File.ReadAllText(p));
                if (c == null) return;
                if (c.skip_cards == null) c.skip_cards = new List<string>();
                if (c.prefer_cards == null) c.prefer_cards = new List<string>();
                if (c.seq != mcp.seq)
                    Log($"  MCP control applied (seq {c.seq}): paused={c.paused} skip=[{string.Join(", ", c.skip_cards)}] prefer=[{string.Join(", ", c.prefer_cards)}] stuck_days={c.stuck_days}");
                mcp = c;
            }
            catch (Exception) { }
        }

        static string McpEsc(string s) => (s ?? "").Replace("\\", "/").Replace("\"", "'").Replace("\n", " ").Replace("\r", " ");

        void McpWriteStatus(string action, bool force = false)
        {
            if (!force && Time.realtimeSinceStartup < mcpNextStatus) return;
            mcpNextStatus = Time.realtimeSinceStartup + 1f;
            try
            {
                Directory.CreateDirectory(McpDir());
                string j = "{\"applied_seq\": " + mcp.seq + ", \"paused\": " + (mcp.paused ? "true" : "false")
                    + ", \"click_done\": " + mcpClickDone + ", \"oneshot_done\": " + mcpOneshotDone
                    + ", \"hud\": \"" + McpEsc(hudTime) + "\""
                    + ", \"objective\": \"" + McpEsc(Short(objective ?? "", 200)) + "\""
                    + ", \"last_action\": \"" + McpEsc(action) + "\""
                    + ", \"note\": \"" + McpEsc(mcpNote) + "\", \"visible_seq\": " + mcpVisibleSeq + ", \"action_done\": " + mcpActionDone + ", \"real_time\": \"" + DateTime.Now.ToString("HH:mm:ss") + "\"}";
                File.WriteAllText(Path.Combine(McpDir(), "bot_status.json"), j);
            }
            catch (Exception) { }
        }

        static bool McpNames(Btn b, List<string> names) =>
            names != null && names.Any(n => !string.IsNullOrEmpty(n) && (b.Label ?? "").IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>Action chosen by the MCP control file, or null to let the bot decide normally.</summary>
        // ── MCP live unstick interventions (Brian 2026-12-23: "You will also be able to help the bot if it gets stuck.") ──
        [Serializable]
        class McpAction
        {
            public int id;
            public string type = "";
            public float x = -1, y = -1;
            public string label = "";
            public string button = "left";
            public string direction = "right";
            public int steps = 1;
            public string speed = "1000x";
        }
        [Serializable]
        class McpActions { public List<McpAction> actions = new List<McpAction>(); }
        int mcpActionDone, mcpVisibleSeq;

        List<McpAction> McpReadActions()
        {
            try
            {
                string p = Path.Combine(McpDir(), "bot_control.json");
                if (!File.Exists(p)) return new List<McpAction>();
                var a = JsonUtility.FromJson<McpActions>(File.ReadAllText(p));
                return a != null && a.actions != null ? a.actions : new List<McpAction>();
            }
            catch (Exception) { return new List<McpAction>(); }
        }

        void McpWriteVisible(int id)
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append("{\"seq\": ").Append(id).Append(", \"screen\": [").Append(Screen.width).Append(", ").Append(Screen.height).Append("], \"buttons\": [");
                var bs = SeeButtons();
                for (int i = 0; i < bs.Count; i++)
                    sb.Append(i > 0 ? ", " : "").Append("{\"label\": \"").Append(McpEsc(Short(bs[i].Label, 80))).Append("\", \"x\": ").Append((int)bs[i].Pos.x).Append(", \"y\": ").Append((int)bs[i].Pos.y).Append("}");
                sb.Append("], \"world_labels\": [");
                var ws = SeeTexts(true).Where(t => t.World).ToList();
                for (int i = 0; i < ws.Count; i++)
                    sb.Append(i > 0 ? ", " : "").Append("{\"text\": \"").Append(McpEsc(Short(ws[i].Text, 60))).Append("\", \"x\": ").Append((int)ws[i].Pos.x).Append(", \"y\": ").Append((int)ws[i].Pos.y).Append("}");
                sb.Append("]}");
                Directory.CreateDirectory(McpDir());
                File.WriteAllText(Path.Combine(McpDir(), "bot_visible.json"), sb.ToString());
                mcpVisibleSeq = id;
            }
            catch (Exception e) { Log("  MCP list_visible failed: " + e.Message); }
        }

        IEnumerator McpRunAction(McpAction a, List<Btn> buttons)
        {
            Log($"  MCP action #{a.id}: {a.type} {a.label} {a.x:0},{a.y:0} {a.button} {a.direction} {a.speed}");
            switch (a.type)
            {
                case "world_click":
                {
                    Vector2 p = new Vector2(a.x, a.y);
                    if (!string.IsNullOrEmpty(a.label))
                    {
                        var w = SeeTexts(true).Where(t => t.World && (t.Text ?? "").IndexOf(a.label, StringComparison.OrdinalIgnoreCase) >= 0)
                            .OrderBy(t => (t.Pos - new Vector2(Screen.width * 0.5f, Screen.height * 0.5f)).sqrMagnitude).FirstOrDefault();
                        if (w.Text == null) { mcpNote = "world_click: no world label " + a.label; Log("  MCP " + mcpNote); yield break; }
                        // Click on the object itself, a little below its name label, unless a position was given.
                        p = a.x >= 0 && a.y >= 0 ? new Vector2(a.x, a.y) : w.Pos + new Vector2(0f, -30f);
                        if (TopHit(p) != null) p = w.Pos;
                    }
                    yield return MouseClick(p, a.button == "right" ? MouseButton.Right : MouseButton.Left);
                    yield return new WaitForSecondsRealtime(0.6f);
                    yield break;
                }
                case "turn_camera":
                {
                    string rx = a.direction == "left" ? @"^<\s*Q$" : @"^E\s*>$";
                    for (int i = 0; i < Math.Max(1, a.steps); i++)
                    {
                        var rot = SeeButtons().FirstOrDefault(b => Regex.IsMatch((b.Label ?? "").Trim(), rx));
                        if (rot.Sel == null) { mcpNote = "turn_camera: rotate button not visible"; Log("  MCP " + mcpNote); yield break; }
                        yield return ClickButton(rot, "MCP turn camera " + a.direction);
                        yield return new WaitForSecondsRealtime(0.6f);
                    }
                    yield break;
                }
                case "run_clock":
                {
                    var b = SeeButtons().FirstOrDefault(x => LabelIs(x.Label, string.IsNullOrEmpty(a.speed) ? "1000x" : a.speed));
                    if (b.Sel != null) { yield return ClickButton(b, "MCP run clock " + a.speed); yield break; }
                    yield return Key(UnityEngine.InputSystem.Key.Space);
                    yield break;
                }
                case "dismiss":
                {
                    string[] words = { "X", "Close", "Done", "-   DONE   -", "Skip", "SKIP  >>", "Continue", "Got it", "OK", "Dismiss" };
                    var bs = SeeButtons();
                    foreach (var w in words)
                    {
                        var b = bs.FirstOrDefault(x => LabelIs((x.Label ?? "").Trim(), w) || (w.Length > 2 && (x.Label ?? "").IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0 && x.Label.Length < 30));
                        if (b.Sel != null && b.Pos.y > Screen.height * 0.13f || (b.Sel != null && w == "X"))
                        { yield return ClickButton(b, "MCP dismiss dialog"); yield break; }
                    }
                    var exit = bs.FirstOrDefault(x => (x.Label ?? "").Trim().StartsWith("EXIT"));
                    if (exit.Sel != null) { yield return ClickButton(exit, "MCP dismiss: exit view"); yield break; }
                    yield return Key(UnityEngine.InputSystem.Key.Escape);
                    yield break;
                }
                case "list_visible":
                    McpWriteVisible(a.id);
                    yield break;
            }
            mcpNote = "unknown MCP action " + a.type;
            Log("  MCP " + mcpNote);
        }

        IEnumerator McpDecide(List<Btn> buttons)
        {
            mcpNote = "";
            if (mcp.paused)
            {
                mcpNote = "paused by MCP";
                McpWriteStatus("paused");
                return McpWait(1f);
            }
            // Queued live interventions (world click, camera, clock, dismiss, list visible) run in order, even while paused.
            foreach (var a in McpReadActions())
            {
                if (a == null || a.id <= mcpActionDone) continue;
                mcpActionDone = a.id;
                McpWriteStatus("MCP action " + a.type, true);
                return McpRunAction(a, buttons);
            }
            if (mcp.click_seq != mcpClickDone && !string.IsNullOrEmpty(mcp.click_label))
            {
                mcpClickDone = mcp.click_seq;
                var b = buttons.FirstOrDefault(x => (x.Label ?? "").IndexOf(mcp.click_label, StringComparison.OrdinalIgnoreCase) >= 0);
                if (b.Sel != null) { McpWriteStatus("force click " + mcp.click_label, true); return ClickButton(b, "MCP force click: " + mcp.click_label); }
                mcpNote = "force click: no button labelled " + mcp.click_label;
                Log("  MCP " + mcpNote);
            }
            if (mcp.oneshot_seq != mcpOneshotDone && !string.IsNullOrEmpty(mcp.oneshot))
            {
                mcpOneshotDone = mcp.oneshot_seq;
                string ins = mcp.oneshot.Trim();
                bool isPlay = ins.StartsWith("play ", StringComparison.OrdinalIgnoreCase);
                bool isClick = ins.StartsWith("click ", StringComparison.OrdinalIgnoreCase);
                if (isPlay || isClick)
                {
                    string name = ins.Substring(ins.IndexOf(' ') + 1).Trim();
                    var b = buttons.FirstOrDefault(x => (x.Label ?? "").IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 && (isClick || x.Pos.y < Screen.height * 0.35f));
                    if (b.Sel == null) b = buttons.FirstOrDefault(x => (x.Label ?? "").IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (b.Sel != null)
                    {
                        McpWriteStatus("oneshot " + ins, true);
                        return isPlay ? PlayCard(b, "MCP one-shot: " + ins) : ClickButton(b, "MCP one-shot: " + ins);
                    }
                    mcpNote = "one-shot '" + ins + "': nothing on screen matches";
                }
                else if (ins.Equals("survey", StringComparison.OrdinalIgnoreCase))
                {
                    var b = buttons.FirstOrDefault(x => (x.Label ?? "").IndexOf("Survey Team", StringComparison.OrdinalIgnoreCase) >= 0 && x.Pos.y < Screen.height * 0.35f);
                    if (b.Sel != null) { McpWriteStatus("oneshot survey", true); return PlayCard(b, "MCP one-shot: survey"); }
                    mcpNote = "one-shot survey: Survey Team card not in hand";
                }
                else if (ins.Equals("wait", StringComparison.OrdinalIgnoreCase))
                {
                    McpWriteStatus("oneshot wait", true);
                    return McpWait(2f);
                }
                if (mcpNote.Length > 0) Log("  MCP " + mcpNote);
            }
            if (mcp.prefer_cards != null && mcp.prefer_cards.Count > 0)
            {
                var c = buttons.FirstOrDefault(x => !IsControl(x) && x.Pos.y < Screen.height * 0.35f && (x.Label ?? "").Contains("|")
                    && McpNames(x, mcp.prefer_cards) && !McpNames(x, mcp.skip_cards) && !CoolingDown(x) && !Unaffordable(x));
                if (c.Sel != null) { McpWriteStatus("prefer " + Short(c.Label, 40), true); return PlayCard(c, "MCP prefer card"); }
            }
            McpWriteStatus("normal decision");
            return null;
        }

        IEnumerator McpWait(float s)
        {
            yield return new WaitForSecondsRealtime(s);
        }

        IEnumerator Decide()
        {
            var ui = SeeTexts(false);
            ReadHud(ui);
            var buttons = SeeButtons();
            // MCP live control: poll the control file, drop skipped cards, and let MCP-chosen actions go first.
            McpPoll();
            if (mcp.skip_cards != null && mcp.skip_cards.Count > 0)
                buttons = buttons.Where(b => !(b.Pos.y < Screen.height * 0.35f && (b.Label ?? "").Contains("|") && McpNames(b, mcp.skip_cards))).ToList();
            var mcpAction = McpDecide(buttons);
            if (mcpAction != null) return mcpAction;
            // Never pick a hand card the colony cannot pay for ("Need 18 have 7").
            buttons = buttons.Where(b => !(b.Pos.y < Screen.height * 0.35f && (b.Label ?? "").Contains("|") && Unaffordable(b))).ToList();
            string allText = string.Join(" || ", ui.Select(t => t.Text));

            // Prologue complete is not the end (Brian t654u): a player presses Keep Playing and goes on to terraform.
            var keep = buttons.FirstOrDefault(b => LabelIs(b.Label, "Keep Playing"));
            if (keep.Sel != null && allText.IndexOf("A LIVING PLANET", StringComparison.OrdinalIgnoreCase) < 0)
            {
                if (!prologueDoneLogged) { prologueDoneLogged = true; Finding("milestone", "PROLOGUE COMPLETE shown at " + Short(hudTime, 60) + " - pressing Keep Playing."); Shot("prologue_complete"); }
                return ClickButton(keep, "prologue complete -> keep playing");
            }
            // Planet Map: found polar camps and start terraforming projects instead of opening & closing immediately.
            var polarCol = MainGameController.Instance?.Colony;
            bool onPolarGoal = polarCol != null && polarCol.TerraformChapterActive && polarCol.TerraformMilestone == MainGameWorksData.GoalIndex("polar");
            bool wantsPolarCamp = onPolarGoal || Regex.IsMatch((hint ?? "") + " " + (objective ?? "") + " " + (stickyHint ?? ""), @"found a polar camp|polar camp|found camp|release polar co2|polar co2 release", RegexOptions.IgnoreCase);
            bool researchOpen = Regex.IsMatch(allText, @"Research tree|Tap a project to begin", RegexOptions.IgnoreCase);
            // Objective says "Research <project> ... in the Science Lab": open the Research card and start that project.
            var wantResearch = Regex.Match((hint ?? "") + " " + (objective ?? ""), @"\b[Rr]esearch ([A-Z][A-Za-z\-]+(?: [A-Z][A-Za-z\-]+){0,3})");
            bool researchRunning = false;
            bool wantResearchAlreadyDone = false;
            {
                var rc0 = MainGameController.Instance?.Colony;
                researchRunning = rc0 != null && rc0.Research != null && rc0.Research.Active != MainGameResearchId.None;
                if (wantResearch.Success && rc0?.Research != null)
                {
                    string wantProj = wantResearch.Groups[1].Value.Trim();
                    foreach (MainGameResearchId rid in System.Enum.GetValues(typeof(MainGameResearchId)))
                    {
                        if (rid == MainGameResearchId.None || !rc0.Research.IsUnlocked(rid)) continue;
                        string dn = MainGameResearch.DisplayName(rid) ?? "";
                        if (dn.Length > 0 && (dn.IndexOf(wantProj, StringComparison.OrdinalIgnoreCase) >= 0 || wantProj.IndexOf(dn, StringComparison.OrdinalIgnoreCase) >= 0))
                        { wantResearchAlreadyDone = true; break; }
                    }
                }
            }
            if (researchOpen && wantResearch.Success && !wantsPolarCamp && !Regex.IsMatch(allText, @"In progress:", RegexOptions.IgnoreCase))
            {
                string proj = wantResearch.Groups[1].Value.Trim();
                var node = buttons.FirstOrDefault(b => b.Label.IndexOf(proj, StringComparison.OrdinalIgnoreCase) >= 0
                    && b.Label.IndexOf("pts", StringComparison.OrdinalIgnoreCase) >= 0
                    && !Regex.IsMatch(b.Label.TrimStart(), @"^(DONE|LOCKED|PLANNED|RUNNING|NO RESEARCH)", RegexOptions.IgnoreCase));
                if (node.Sel != null)
                {
                    Log($"  research tree: starting {proj}");
                    researchTriedUntil = Time.realtimeSinceStartup + 120f;
                    return ClickButton(node, "research tree: start " + proj);
                }
                // HGW-314: the target is LOCKED behind a prerequisite ("Needs Sabatier Fuel first"): start the
                // prerequisite instead of closing the tree as "not startable". Walks back if it is locked too.
                {
                    string want = proj;
                    for (int depth = 0; depth < 6; depth++)
                    {
                        // Locked rows are not interactable, so they are not in buttons; read them from the tree text.
                        string lockedLabel = null;
                        foreach (var tx in ui)
                            if (!tx.World && Regex.IsMatch(tx.Text.TrimStart(), @"^LOCKED\b", RegexOptions.IgnoreCase)
                                && Regex.IsMatch(tx.Text, @"\b" + Regex.Escape(want) + @"\b", RegexOptions.IgnoreCase)) { lockedLabel = tx.Text; break; }
                        if (lockedLabel == null) break;
                        var pm = Regex.Match(lockedLabel, @"Needs (.+?) first", RegexOptions.IgnoreCase);
                        if (!pm.Success) break;
                        Btn pick = default;
                        string pickedName = "";
                        foreach (var alt in pm.Groups[1].Value.Split(new[] { " or " }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            string a = alt.Trim();
                            foreach (var b in buttons)
                                if (b.Label.IndexOf("pts", StringComparison.OrdinalIgnoreCase) >= 0
                                    && Regex.IsMatch(b.Label, @"\b" + Regex.Escape(a) + @"\b", RegexOptions.IgnoreCase)
                                    && !Regex.IsMatch(b.Label.TrimStart(), @"^(DONE|LOCKED|PLANNED|RUNNING|NO RESEARCH)", RegexOptions.IgnoreCase))
                                { pick = b; pickedName = a; break; }
                            if (pick.Sel != null) break;
                        }
                        if (pick.Sel != null)
                        {
                            Log($"  research tree: {want} is locked ({pm.Value}); starting prerequisite {pickedName}");
                            researchTriedUntil = Time.realtimeSinceStartup + 120f;
                            return ClickButton(pick, "research tree: start prerequisite " + pickedName + " (needed for " + proj + ")");
                        }
                        want = pm.Groups[1].Value.Split(new[] { " or " }, StringSplitOptions.RemoveEmptyEntries)[0].Trim();
                    }
                }
                // Fallback when target tech is scrolled off-screen: resolve the first startable prerequisite via MainGameTechTree
                // and scroll the Research Tree ScrollRect so the real UI button is visible and clickable.
                {
                    var colR = MainGameController.Instance?.Colony;
                    var resR = colR?.Research;
                    if (resR != null && resR.Active == MainGameResearchId.None)
                    {
                        MainGameTechNode targetNode = null;
                        foreach (var tn in MainGameTechTree.Nodes)
                            if (tn != null && !tn.IsPlanned && tn.Name.IndexOf(proj, StringComparison.OrdinalIgnoreCase) >= 0)
                            { targetNode = tn; break; }

                        MainGameResearchId pickId = MainGameResearchId.None;
                        if (targetNode != null)
                        {
                            var q = new Queue<MainGameResearchId>();
                            var seen = new HashSet<MainGameResearchId>();
                            q.Enqueue(targetNode.Id);
                            seen.Add(targetNode.Id);
                            while (q.Count > 0)
                            {
                                var curId = q.Dequeue();
                                if (resR.IsUnlocked(curId)) continue;
                                if (resR.WhyCannotBegin(curId, ignoreActive: true) == null)
                                { pickId = curId; break; }
                                var curNode = MainGameTechTree.Get(curId);
                                if (curNode?.AnyOf != null)
                                    foreach (var pre in curNode.AnyOf)
                                        if (seen.Add(pre)) q.Enqueue(pre);
                            }
                        }
                        if (pickId != MainGameResearchId.None)
                        {
                            string pickName = MainGameResearch.DisplayName(pickId);
                            var pickBtn = buttons.FirstOrDefault(b => b.Label.IndexOf(pickName, StringComparison.OrdinalIgnoreCase) >= 0
                                && b.Label.IndexOf("pts", StringComparison.OrdinalIgnoreCase) >= 0
                                && b.Label.IndexOf("AGE LOCKED", StringComparison.OrdinalIgnoreCase) < 0
                                && !Regex.IsMatch(b.Label.TrimStart(), @"^(\[AGE [IVX]+\]\s*)?(DONE|LOCKED|PLANNED|RUNNING|NO RESEARCH)", RegexOptions.IgnoreCase));
                            if (pickBtn.Sel != null)
                            {
                                Log($"  research tree: resolved startable tech {pickName} for {proj}");
                                researchTriedUntil = Time.realtimeSinceStartup + 120f;
                                return ClickButton(pickBtn, "research tree: start " + pickName + " (for " + proj + ")");
                            }
                            // Target button exists in the ScrollRect but is scrolled out of view: scroll the tree to it.
                            var pickerUi = GameDevTV.RTS.UI.MainGameResearchPickerUI.Instance;
                            if (pickerUi != null)
                            {
                                var sr = pickerUi.GetComponentInChildren<UnityEngine.UI.ScrollRect>(true);
                                if (sr != null && sr.content != null)
                                {
                                    foreach (var b2 in sr.content.GetComponentsInChildren<UnityEngine.UI.Button>(true))
                                    {
                                        if (!b2.interactable) continue;
                                        var tmp2 = b2.GetComponentInChildren<TMPro.TMP_Text>(true);
                                        if (tmp2 != null && tmp2.text.IndexOf(pickName, StringComparison.OrdinalIgnoreCase) >= 0)
                                        {
                                            var brt = b2.GetComponent<RectTransform>();
                                            float h = Mathf.Max(1f, sr.content.rect.height - sr.viewport.rect.height);
                                            float y = Mathf.Clamp(-brt.anchoredPosition.y - sr.viewport.rect.height * 0.4f, 0f, h);
                                            sr.verticalNormalizedPosition = 1f - (y / h);
                                            Canvas.ForceUpdateCanvases();
                                            Log($"  research tree: scrolled to {pickName}");
                                            return null;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                var okR = buttons.FirstOrDefault(b => LabelIs(b.Label, "OK"));
                if (okR.Sel != null) { researchTriedUntil = Time.realtimeSinceStartup + 180f; return ClickButton(okR, "close research tree (project not startable)"); }
            }
            if (researchOpen && (researchRunning || Regex.IsMatch(allText, @"In progress:", RegexOptions.IgnoreCase)))
            {
                var okClose = buttons.FirstOrDefault(b => LabelIs(b.Label, "OK") || LabelIs(b.Label, "Close") || LabelIs(b.Label, "Done"));
                if (okClose.Sel != null) return ClickButton(okClose, "close research tree (research running)");
            }
            bool inTerraform = polarCol != null && polarCol.TerraformChapterActive;
            if (polarCol != null && polarCol.LivingPlanetWon)
            {
                if (!victoryLogged)
                {
                    victoryLogged = true;
                    string vp = Shot("living_planet_victory");
                    Log($"VICTORY: LIVING PLANET REACHED! Week={polarCol.Week} Year={polarCol.Year} Air={polarCol.PlanetAtmosphere:0.000} O2={polarCol.PlanetOxygen:0.00}% Temp={polarCol.PlanetTemperature:0.0}C Water={polarCol.PlanetWater:0.0}% Soil={polarCol.SoilCleaned:0.0}% Plants={polarCol.PlantCover:0.0}% People={polarCol.PopulationTotal} Sat={polarCol.Satisfaction} shot={Path.GetFileName(vp)}");
                    try { MainGameSaveSlots.SaveNow("living planet victory"); } catch (Exception e) { Log("Victory save warning: " + e.Message); }
                    Finish("victory: LIVING PLANET REACHED");
                }
                return null;
            }
            bool needMoreTerraformTech = polarCol != null && polarCol.Research != null && (
                !polarCol.Research.IsUnlocked(MainGameResearchId.OrbitalEngineering)
                || !polarCol.Research.IsUnlocked(MainGameResearchId.NanorodAerosols)
                || !polarCol.Research.IsUnlocked(MainGameResearchId.MicrobeSeeding)
                || !polarCol.Research.IsUnlocked(MainGameResearchId.SoilTreatment)
                || !polarCol.Research.IsUnlocked(MainGameResearchId.OutdoorCrops)
                || !polarCol.Research.IsUnlocked(MainGameResearchId.AutonomousFlatbed)
                || !polarCol.Research.IsUnlocked(MainGameResearchId.MarsRail));
            bool wantTerraformResearch = inTerraform && !wantsPolarCamp && polarCol.ActiveCampIndex == 0 && polarCol.ScienceLabCount > 0 && needMoreTerraformTech;
            bool needBuildLabFirst = Regex.IsMatch(hint ?? "", @"Build a Science Lab", RegexOptions.IgnoreCase);
            if (!researchOpen && ((wantResearch.Success && !wantResearchAlreadyDone && !needBuildLabFirst) || wantTerraformResearch) && !wantsPolarCamp && !researchRunning && Time.realtimeSinceStartup > researchTriedUntil
                && !Regex.IsMatch(allText, @"research(ing)? in progress", RegexOptions.IgnoreCase))
            {
                var rc = buttons.FirstOrDefault(b => !IsControl(b) && b.Pos.y < Screen.height * 0.35f && b.Label.Contains("|")
                    && Regex.IsMatch(b.Label, @"(^\||^)\s*Research\s*(\||$)", RegexOptions.IgnoreCase));
                if (rc.Sel != null)
                {
                    researchTriedUntil = Time.realtimeSinceStartup + 30f;
                    researchPageTries = 0;
                    researchPagingForward = false;
                    return ClickButton(rc, "objective asks for research: open the research tree");
                }
                // Sweep all the way back to page 1 first, then forward, so a 15+ card hand never stalls mid-way.
                var moreR = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"more\s*>>", RegexOptions.IgnoreCase));
                var backR = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"<<|back", RegexOptions.IgnoreCase) && b.Pos.y < Screen.height * 0.45f);
                if (!researchPagingForward && researchPageTries < 24)
                {
                    if (backR.Sel != null)
                    { researchPageTries++; return ClickButton(backR, "page the hand looking for the Research card"); }
                    // If HandMoreLeft is active but momentarily covered by the waking timeline bar, nudge it directly so we reach page 1.
                    var leftSel = Selectable.allSelectablesArray.FirstOrDefault(s => s != null && s.isActiveAndEnabled && s.IsInteractable() && s.gameObject.name == "HandMoreLeft");
                    if (leftSel is Button leftBtn)
                    {
                        researchPageTries++;
                        leftBtn.onClick.Invoke();
                        return McpWait(0.15f);
                    }
                }
                researchPagingForward = true;
                if (moreR.Sel != null && researchPageTries < 44)
                { researchPageTries++; return ClickButton(moreR, "page the hand looking for the Research card"); }
                researchPageTries = 0;
                researchPagingForward = false;
                researchTriedUntil = Time.realtimeSinceStartup + 90f;
            }
            else if (researchRunning || researchOpen || wantResearchAlreadyDone) { researchPageTries = 0; researchPagingForward = false; }
            if (researchOpen && wantsPolarCamp)
            {
                bool running = Regex.IsMatch(allText, @"In progress:", RegexOptions.IgnoreCase);
                if (!running)
                {
                    foreach (var want in new[] { "Pressurized Rover", "Hopper", "Sabatier Fuel" })
                    {
                        var node = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"\b" + want + @"\b", RegexOptions.IgnoreCase)
                            && b.Label.IndexOf("pts", StringComparison.OrdinalIgnoreCase) >= 0
                            && !Regex.IsMatch(b.Label.TrimStart(), @"^(DONE|LOCKED|PLANNED|RUNNING|NO RESEARCH)", RegexOptions.IgnoreCase));
                        if (node.Sel != null)
                        {
                            Log($"  research tree: starting {want}");
                            return ClickButton(node, "research tree: start " + want);
                        }
                    }
                }
                var okResearch = buttons.FirstOrDefault(b => LabelIs(b.Label, "OK"));
                if (okResearch.Sel != null) return ClickButton(okResearch, "close research tree");
            }
            if (researchOpen && inTerraform && !wantsPolarCamp)
            {
                bool running = researchRunning || Regex.IsMatch(allText, @"In progress:", RegexOptions.IgnoreCase);
                if (!running)
                {
                    var startable = buttons.Where(b => b.Label.IndexOf("pts", StringComparison.OrdinalIgnoreCase) >= 0
                        && !Regex.IsMatch(b.Label.TrimStart(), @"^(DONE|LOCKED|PLANNED|RUNNING|NO RESEARCH)", RegexOptions.IgnoreCase)).ToList();
                    Btn pick = default;
                    foreach (var kw in new[] { "Flatbed", "Graphene", "Orbital", "Magnetic", "Shield", "Carbonate", "Comet", "Permafrost", "Soil", "Microbe", "Lichen", "Plant", "Printed", "Reactor" })
                    {
                        pick = startable.FirstOrDefault(b => b.Label.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0);
                        if (pick.Sel != null) break;
                    }
                    if (pick.Sel == null && startable.Count > 0) pick = startable[0];
                    if (pick.Sel != null)
                    {
                        Log($"  research tree (terraform): starting [{Short(pick.Label, 60)}]");
                        return ClickButton(pick, "research tree: start terraforming research");
                    }
                }
                var okT = buttons.FirstOrDefault(b => LabelIs(b.Label, "OK") || LabelIs(b.Label, "Close") || LabelIs(b.Label, "Done"));
                if (okT.Sel != null) { researchTriedUntil = Time.realtimeSinceStartup + 180f; return ClickButton(okT, "close research tree (terraform)"); }
            }
            if (inTerraform && !wantsPolarCamp && polarCol.ActiveCampIndex != 0 && !buttons.Any(b => LabelIs(b.Label, "Close map")))
            {
                var homeBtn = buttons.FirstOrDefault(b => LabelIs(b.Label, "Home") || b.Label.TrimStart().StartsWith("Home:", StringComparison.OrdinalIgnoreCase));
                if (homeBtn.Sel != null) return ClickButton(homeBtn, "terraform: return to Home Base");
            }
            bool mapOpen = buttons.Any(b => LabelIs(b.Label, "Close map"));
            if (mapOpen)
            {
                if (wantsPolarCamp)
                {
                    var detail = ui.FirstOrDefault(t => !t.World && Regex.IsMatch(t.Text.TrimStart(), @"^(Landing Basin|North Polar Cap|South Polar Cap|Tharsis Highlands|Equatorial Belt|Hellas Lowland)\s+[—–-]"));
                    string selectedSector = detail.Text ?? "";
                    bool polarSelected = Regex.IsMatch(selectedSector.TrimStart(), @"^(North|South) Polar Cap", RegexOptions.IgnoreCase);
                    bool atSelected = selectedSector.IndexOf("you are here", StringComparison.OrdinalIgnoreCase) >= 0;
                    var polarTiles = buttons.Where(b => Regex.IsMatch(b.Label.TrimStart(), @"^(North|South) Polar Cap", RegexOptions.IgnoreCase)).ToList();
                    var claimedPolar = polarTiles.FirstOrDefault(b => Regex.IsMatch(b.Label, @"OUTPOST|ON THE WAY", RegexOptions.IgnoreCase));
                    if (claimedPolar.Sel != null)
                    {
                        bool claimedSelected = polarSelected && Regex.IsMatch(claimedPolar.Label, selectedSector.TrimStart().StartsWith("South", StringComparison.OrdinalIgnoreCase) ? "South Polar Cap" : "North Polar Cap", RegexOptions.IgnoreCase);
                        if (!claimedSelected)
                        {
                            mapStayUntil = Time.realtimeSinceStartup + 6f;
                            return ClickButton(claimedPolar, "planet map: select the polar camp");
                        }
                        if (claimedPolar.Label.IndexOf("ON THE WAY", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            var closeWait = buttons.FirstOrDefault(b => LabelIs(b.Label, "Close map"));
                            if (closeWait.Sel != null) { mapNextOpen = Time.realtimeSinceStartup + 40f; return ClickButton(closeWait, "polar crew is on the way"); }
                        }
                        if (!atSelected)
                        {
                            var go = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"^Go (home )?to this camp", RegexOptions.IgnoreCase));
                            if (go.Sel != null) { mapStayUntil = Time.realtimeSinceStartup + 6f; return ClickButton(go, "planet map: go to the polar camp"); }
                        }
                        else
                        {
                            var autoOff = buttons.FirstOrDefault(b => b.Label.IndexOf("AUTO Mode: OFF", StringComparison.OrdinalIgnoreCase) >= 0);
                            if (autoOff.Sel != null)
                            {
                                mapStayUntil = Time.realtimeSinceStartup + 6f;
                                return ClickButton(autoOff, "planet map: enable AUTO Mode for polar camp");
                            }
                            var release = buttons.FirstOrDefault(b => b.Label.TrimStart().StartsWith("Polar CO2 release", StringComparison.OrdinalIgnoreCase));
                            if (release.Sel != null)
                            {
                                string key = "map:polar_release";
                                if (!cardCooldownReal.TryGetValue(key, out float uRel) || Time.realtimeSinceStartup >= uRel)
                                {
                                    cardCooldownReal[key] = Time.realtimeSinceStartup + 20f;
                                    mapStayUntil = Time.realtimeSinceStartup + 6f;
                                    return ClickButton(release, "planet map: start Polar CO2 release");
                                }
                            }
                        }
                        var closeDone = buttons.FirstOrDefault(b => LabelIs(b.Label, "Close map"));
                        if (closeDone.Sel != null && !(mapStayUntil > Time.realtimeSinceStartup)) { mapNextOpen = Time.realtimeSinceStartup + 40f; return ClickButton(closeDone, "done with the planet map"); }
                        return null;
                    }

                    // Pick the polar cap before founding anything, so Found camp here founds the polar camp.
                    if (!polarSelected)
                    {
                        var polarPick = polarTiles.FirstOrDefault(b => b.Label.IndexOf("North Polar Cap", StringComparison.OrdinalIgnoreCase) >= 0 && b.Label.IndexOf("too far", StringComparison.OrdinalIgnoreCase) < 0);
                        if (polarPick.Sel == null) polarPick = polarTiles.FirstOrDefault(b => b.Label.IndexOf("too far", StringComparison.OrdinalIgnoreCase) < 0);
                        if (polarPick.Sel == null) polarPick = polarTiles.FirstOrDefault();
                        if (polarPick.Sel != null)
                        {
                            mapStayUntil = Time.realtimeSinceStartup + 8f;
                            Log($"  planet map: selecting polar sector -> [{Short(polarPick.Label, 70)}]");
                            return ClickButton(polarPick, "planet map: select polar sector");
                        }
                    }
                    else
                    {
                        var foundBtn = buttons.FirstOrDefault(b => b.Label.IndexOf("Found camp here", StringComparison.OrdinalIgnoreCase) >= 0);
                        if (foundBtn.Sel != null)
                        {
                            mapStayUntil = Time.realtimeSinceStartup + 6f;
                            Log("  planet map: founding polar camp -> [Found camp here]");
                            return ClickButton(foundBtn, "planet map: found polar camp");
                        }
                        var contestBtn = buttons.FirstOrDefault(b => b.Label.TrimStart().StartsWith("Contest Sector", StringComparison.OrdinalIgnoreCase));
                        bool selectedRivalClaimed = ui.Any(t => !t.World && (
                            (t.Text.IndexOf("Rival claimed", StringComparison.OrdinalIgnoreCase) >= 0 && t.Text.IndexOf("contest", StringComparison.OrdinalIgnoreCase) >= 0)
                            || t.Text.IndexOf("Rival consortium claimed this sector", StringComparison.OrdinalIgnoreCase) >= 0));
                        var matsMatch = Regex.Match(allText, @"Materials packed \((\d+) here", RegexOptions.IgnoreCase);
                        int matsHere = matsMatch.Success && int.TryParse(matsMatch.Groups[1].Value, out int mh) ? mh : -1;
                        bool enoughMatsToContestAndFound = matsHere < 0 || matsHere >= 26;
                        if (contestBtn.Sel != null && selectedRivalClaimed && enoughMatsToContestAndFound)
                        {
                            string key = "map:contest_polar";
                            if (!cardCooldownReal.TryGetValue(key, out float uCon) || Time.realtimeSinceStartup >= uCon)
                            {
                                cardCooldownReal[key] = Time.realtimeSinceStartup + 120f;
                                mapStayUntil = Time.realtimeSinceStartup + 6f;
                                Log($"  planet map: contesting rival claim -> [{Short(contestBtn.Label, 70)}]");
                                return ClickButton(contestBtn, "planet map: contest polar sector");
                            }
                        }
                    }
                    var stepBtn = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"Open Research|BUILD [A-Z ]*(ROVER|HOPPER)|Build [A-Za-z ]*(Rover|Hopper)", RegexOptions.IgnoreCase)
                        && b.Label.IndexOf("in progress", StringComparison.OrdinalIgnoreCase) < 0
                        && b.Label.IndexOf("Flatbed", StringComparison.OrdinalIgnoreCase) < 0);
                    if (stepBtn.Sel != null)
                    {
                        string key = "map:step:" + Short(stepBtn.Label, 30);
                        if (!cardCooldownReal.TryGetValue(key, out float uStep) || Time.realtimeSinceStartup >= uStep)
                        {
                            cardCooldownReal[key] = Time.realtimeSinceStartup + 20f;
                            mapStayUntil = Time.realtimeSinceStartup + 8f;
                            Log($"  planet map: polar camp prerequisite -> [{Short(stepBtn.Label, 70)}]");
                            return ClickButton(stepBtn, "planet map: polar prerequisite");
                        }
                    }
                    if (Regex.IsMatch(allText, @"Needs \d+ methane|Need more trip fuel", RegexOptions.IgnoreCase))
                    {
                        var closeFuel = buttons.FirstOrDefault(b => LabelIs(b.Label, "Close map"));
                        if (closeFuel.Sel != null) { mapNextOpen = Time.realtimeSinceStartup + 30f; if (fuelCo2Built == 0 || fuelSabatierBuilt == 0) needFuelPlant = true; return ClickButton(closeFuel, "polar trip needs fuel"); }
                    }
                    var closePolar = buttons.FirstOrDefault(b => LabelIs(b.Label, "Close map"));
                    if (closePolar.Sel != null && !(mapStayUntil > Time.realtimeSinceStartup)) { mapNextOpen = Time.realtimeSinceStartup + 30f; return ClickButton(closePolar, "done with the planet map"); }
                    return null;
                }
                else
                {
                    if (inTerraform && polarCol.ActiveCampIndex == 0)
                    {
                        if (!polarCol.HasFlatbed)
                        {
                            var flatBtn = buttons.FirstOrDefault(b => b.Label.IndexOf("Flatbed", StringComparison.OrdinalIgnoreCase) >= 0
                                && b.Label.IndexOf("Build", StringComparison.OrdinalIgnoreCase) >= 0
                                && b.Label.IndexOf("in progress", StringComparison.OrdinalIgnoreCase) < 0);
                            if (flatBtn.Sel != null)
                            {
                                mapStayUntil = Time.realtimeSinceStartup + 6f;
                                return ClickButton(flatBtn, "planet map: build Autonomous Flatbed (0-fuel convoys)");
                            }
                        }
                        bool needMining = polarCol.FoundedMiningCamps(false) == 0;
                        if (needMining)
                        {
                            var tharsisTile = buttons.FirstOrDefault(b => b.Label.TrimStart().StartsWith("Tharsis Highlands", StringComparison.OrdinalIgnoreCase));
                            if (tharsisTile.Sel != null && tharsisTile.Label.IndexOf("ON THE WAY", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                var closeWaitM = buttons.FirstOrDefault(b => LabelIs(b.Label, "Close map"));
                                if (closeWaitM.Sel != null) { mapNextOpen = Time.realtimeSinceStartup + 40f; return ClickButton(closeWaitM, "mining crew is on the way"); }
                            }
                            var detailM = ui.FirstOrDefault(t => !t.World && Regex.IsMatch(t.Text.TrimStart(), @"^(Landing Basin|North Polar Cap|South Polar Cap|Tharsis Highlands|Equatorial Belt|Hellas Lowland)\s+[—–-]"));
                            bool tharsisSelected = (detailM.Text ?? "").TrimStart().StartsWith("Tharsis Highlands", StringComparison.OrdinalIgnoreCase);
                            if (!tharsisSelected && tharsisTile.Sel != null)
                            {
                                mapStayUntil = Time.realtimeSinceStartup + 8f;
                                return ClickButton(tharsisTile, "planet map: select Tharsis Highlands mining sector");
                            }
                            if (tharsisSelected)
                            {
                                var roverStepM = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"BUILD [A-Z ]*(ROVER|HOPPER)|Build [A-Za-z ]*(Rover|Hopper)|Scout this sector|Send scout", RegexOptions.IgnoreCase)
                                    && b.Label.IndexOf("in progress", StringComparison.OrdinalIgnoreCase) < 0
                                    && b.Label.IndexOf("Flatbed", StringComparison.OrdinalIgnoreCase) < 0);
                                if (roverStepM.Sel != null)
                                {
                                    string keyR = "map:mining_step:" + Short(roverStepM.Label, 30);
                                    if (!cardCooldownReal.TryGetValue(keyR, out float uR) || Time.realtimeSinceStartup >= uR)
                                    {
                                        cardCooldownReal[keyR] = Time.realtimeSinceStartup + 20f;
                                        mapStayUntil = Time.realtimeSinceStartup + 8f;
                                        Log($"  planet map: Age I 2nd-camp prerequisite -> [{Short(roverStepM.Label, 70)}]");
                                        return ClickButton(roverStepM, "planet map: build rover / scout for 2nd camp");
                                    }
                                }
                                if (Regex.IsMatch(allText, @"Needs \d+ methane|Need more trip fuel", RegexOptions.IgnoreCase))
                                {
                                    if (fuelCo2Built == 0 || fuelSabatierBuilt == 0) needFuelPlant = true;
                                }
                                if (!polarCol.HasRover && polarCol.Research != null && polarCol.Research.IsUnlocked(MainGameResearchId.PressurizedRover))
                                {
                                    if (polarCol.CountFinished(MainGameBuildingId.RegolithProcessor) == 0 && regolithBuilt == 0) needIronChain = true;
                                    if (polarCol.CountFinished(MainGameBuildingId.Co2Collector) == 0) { fuelCo2Built = 0; needFuelPlant = true; }
                                    else if (polarCol.CountFinished(MainGameBuildingId.SabatierPlant) == 0) { fuelCo2Built = 1; fuelSabatierBuilt = 0; needFuelPlant = true; }
                                    if (needIronChain || needFuelPlant || polarCol.GetStock(MainGameResourceId.Iron) < 12 || polarCol.GetStock(MainGameResourceId.Minerals) < 18)
                                    {
                                        var closeNeed = buttons.FirstOrDefault(b => LabelIs(b.Label, "Close map"));
                                        if (closeNeed.Sel != null)
                                        {
                                            mapNextOpen = Time.realtimeSinceStartup + 35f;
                                            return ClickButton(closeNeed, "planet map: need Iron/Mats/fuel before building Pressurized Rover");
                                        }
                                    }
                                }
                                var foundM = buttons.FirstOrDefault(b => b.Label.IndexOf("Found camp here", StringComparison.OrdinalIgnoreCase) >= 0);
                                if (foundM.Sel != null)
                                {
                                    mapStayUntil = Time.realtimeSinceStartup + 6f;
                                    Log("  planet map: founding Tharsis Highlands -> [Found camp here]");
                                    return ClickButton(foundM, "planet map: found mining camp");
                                }
                                var contestM = buttons.FirstOrDefault(b => b.Label.TrimStart().StartsWith("Contest Sector", StringComparison.OrdinalIgnoreCase));
                                bool selRivalM = ui.Any(t => !t.World && (
                                    (t.Text.IndexOf("Rival claimed", StringComparison.OrdinalIgnoreCase) >= 0 && t.Text.IndexOf("contest", StringComparison.OrdinalIgnoreCase) >= 0)
                                    || t.Text.IndexOf("Rival consortium claimed this sector", StringComparison.OrdinalIgnoreCase) >= 0));
                                var matsMatchM = Regex.Match(allText, @"Materials packed \((\d+) here", RegexOptions.IgnoreCase);
                                int matsHereM = matsMatchM.Success && int.TryParse(matsMatchM.Groups[1].Value, out int mhM) ? mhM : -1;
                                polarCol.TripFuel(2, false, out int needCh4M, out int needO2M);
                                bool fuelReadyM = polarCol.GetStock(MainGameResourceId.Methane) >= needCh4M && polarCol.GetStock(MainGameResourceId.Oxidizer) >= needO2M;
                                if (contestM.Sel != null && selRivalM && fuelReadyM && (matsHereM < 0 || matsHereM >= 26))
                                {
                                    string keyM = "map:contest_mining";
                                    if (!cardCooldownReal.TryGetValue(keyM, out float uConM) || Time.realtimeSinceStartup >= uConM)
                                    {
                                        cardCooldownReal[keyM] = Time.realtimeSinceStartup + 60f;
                                        mapStayUntil = Time.realtimeSinceStartup + 6f;
                                        return ClickButton(contestM, "planet map: contest Tharsis Highlands");
                                    }
                                }
                            }
                            var closeM = buttons.FirstOrDefault(b => LabelIs(b.Label, "Close map"));
                            if (closeM.Sel != null && !(mapStayUntil > Time.realtimeSinceStartup)) { mapNextOpen = Time.realtimeSinceStartup + 30f; return ClickButton(closeM, "done with the planet map"); }
                            return null;
                        }
                        else
                        {
                            bool savingForShield = !polarCol.MagneticShieldOnline
                                && polarCol.Queued(MainGamePlanetProject.MagneticShield) == 0
                                && polarCol.TerraformMilestone >= MainGameWorksData.GoalIndex("polar") + 1
                                && string.IsNullOrEmpty(polarCol.ProjectResearchLockReason(MainGamePlanetProject.MagneticShield));
                            string[] projOrder = savingForShield
                                ? new[] { "Magnetic shield (L1)" }
                                : new[] {
                                    "Graphene disk loft", "Orbital mirror",
                                    "Permafrost & water routing", "Soil perchlorate treatment",
                                    "Seed microbes", "Seed lichen", "Seed plants",
                                    "Bake CO2 from soil", "Comet / ammonia import"
                                };
                            foreach (var pName in projOrder)
                            {
                                if (pName == "Comet / ammonia import" && polarCol.PlanetAtmosphere >= 1.05f) continue;
                                string pKey = "map:proj:" + pName;
                                if (cardCooldownReal.TryGetValue(pKey, out float uP) && Time.realtimeSinceStartup < uP) continue;
                                var pBtn = buttons.FirstOrDefault(b => b.Label.TrimStart().StartsWith(pName, StringComparison.OrdinalIgnoreCase));
                                if (pBtn.Sel == null)
                                {
                                    // Project may be startable but scrolled below the Planet Map Projects Viewport: scroll it into view.
                                    Selectable offscreen = null;
                                    foreach (var s in Selectable.allSelectablesArray)
                                    {
                                        if (s == null || !s.isActiveAndEnabled || !s.IsInteractable()) continue;
                                        if (s.transform.parent == null || s.transform.parent.name != "Projects Content") continue;
                                        var lbl = s.GetComponentInChildren<TMP_Text>();
                                        if (lbl == null) continue;
                                        string txt = lbl.GetParsedText().TrimStart();
                                        if (txt.StartsWith(pName, StringComparison.OrdinalIgnoreCase)) { offscreen = s; break; }
                                    }
                                    if (offscreen != null)
                                    {
                                        var sr = offscreen.GetComponentInParent<ScrollRect>();
                                        var childRt = offscreen.transform as RectTransform;
                                        if (sr != null && sr.content != null && childRt != null)
                                        {
                                            float contentH = sr.content.rect.height;
                                            float vpH = (sr.viewport != null ? sr.viewport.rect.height : ((RectTransform)sr.transform).rect.height);
                                            float maxScroll = Mathf.Max(1f, contentH - vpH);
                                            float childCenterY = -childRt.anchoredPosition.y + childRt.rect.height * 0.5f;
                                            float targetTop = Mathf.Clamp(childCenterY - vpH * 0.5f, 0f, maxScroll);
                                            sr.verticalNormalizedPosition = Mathf.Clamp01(1f - (targetTop / maxScroll));
                                            Canvas.ForceUpdateCanvases();
                                            mapStayUntil = Time.realtimeSinceStartup + 6f;
                                            Log($"  planet map (terraform): scrolling to [{pName}] (norm={sr.verticalNormalizedPosition:0.00})");
                                            return McpWait(0.15f);
                                        }
                                    }
                                    continue;
                                }
                                cardCooldownReal[pKey] = Time.realtimeSinceStartup + 25f;
                                mapStayUntil = Time.realtimeSinceStartup + 6f;
                                Log($"  planet map (terraform): starting [{pName}]");
                                return ClickButton(pBtn, "planet map: start " + pName);
                            }
                        }
                    }
                    string want = Regex.Replace(string.IsNullOrEmpty(hint) ? stickyHint : hint, @"\(Then:.*$", "");
                    foreach (var pb in buttons)
                    {
                        string head = Regex.Split(Regex.Replace(pb.Label, "<[^>]+>", ""), @"\s[—\-–(|:]\s?|\n|\|")[0].Trim();
                        if (head.Length < 5 || LabelIs(head, "Close map") || LabelIs(head, "How to win") || head.StartsWith("DO THIS", StringComparison.OrdinalIgnoreCase)) continue;
                        if (want.IndexOf(head, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        string key = "map:" + head;
                        if (cardCooldownReal.TryGetValue(key, out float until) && Time.realtimeSinceStartup < until) continue;
                        cardCooldownReal[key] = Time.realtimeSinceStartup + 90f;
                        Log($"  planet map: hint names '{head}' - pressing [{Short(pb.Label, 90)}]");
                        return ClickButton(pb, "planet map project");
                    }
                }
                var close = buttons.FirstOrDefault(b => LabelIs(b.Label, "Close map"));
                if (close.Sel != null) { mapNextOpen = Time.realtimeSinceStartup + 25f; return ClickButton(close, "done with the planet map"); }
            }
            else if (((hint ?? "").IndexOf("Planet Map", StringComparison.OrdinalIgnoreCase) >= 0 || wantsPolarCamp || (inTerraform && polarCol.ActiveCampIndex == 0)) && Time.realtimeSinceStartup > mapNextOpen)
            {
                var open = buttons.FirstOrDefault(b => b.Label.TrimStart().StartsWith("Planet Map", StringComparison.OrdinalIgnoreCase));
                if (open.Sel != null) { mapNextOpen = Time.realtimeSinceStartup + 35f; mapStayUntil = Time.realtimeSinceStartup + 8f; return ClickButton(open, wantsPolarCamp ? "open Planet Map to found polar camp" : "hint points at the Planet Map"); }
            }
            // Inside the starship: complete hydroponics rack or glowing bay before leaving with EXIT (Esc).
            if (ui.Any(t => !t.World && t.Text.Trim() == "INSIDE THE STARSHIP"))
            {
                if (shipFittingHydroponics)
                {
                    // "Build Hydroponics for food — need 8 Materials": cannot pay, so stop clicking it and leave.
                    bool hydroTooCostly = buttons.Any(b => Regex.IsMatch(b.Label, @"Hydroponic", RegexOptions.IgnoreCase)
                        && Regex.IsMatch(b.Label, @"need \d+ Materials", RegexOptions.IgnoreCase))
                        || ui.Any(t => Regex.IsMatch(t.Text, @"Hydroponic", RegexOptions.IgnoreCase)
                        && Regex.IsMatch(t.Text, @"need \d+ Materials", RegexOptions.IgnoreCase));
                    if (hydroTooCostly)
                    {
                        shipFittingHydroponics = false;
                        hydroTriedUntil = Time.realtimeSinceStartup + 300f;
                        var exitPoor = buttons.FirstOrDefault(b => b.Label.Trim().StartsWith("EXIT"));
                        if (exitPoor.Sel != null) return ClickButton(exitPoor, "hydroponics rack not affordable: leave the starship view");
                    }
                    var hydroBtn = buttons.FirstOrDefault(b => !b.Label.Trim().StartsWith("EXIT")
                        && Regex.IsMatch(b.Label, @"Hydroponic|Fit|Install|Confirm|Build", RegexOptions.IgnoreCase));
                    if (hydroBtn.Sel != null && shipBayClicks < 4)
                    {
                        shipBayClicks++;
                        Log($"  ship view: fitting hydroponics -> [{Short(hydroBtn.Label, 60)}]");
                        return ClickButton(hydroBtn, "fit hydroponics rack in ship");
                    }
                }
                var prompt = ui.FirstOrDefault(t => !t.World && Regex.IsMatch(t.Text, @"click the glowing bay|hydroponic|bay", RegexOptions.IgnoreCase)).Text ?? "";
                var bay = SeeTexts(true).Where(t => t.World && (t.Text.TrimStart().StartsWith("+") || t.Text.IndexOf("Hydroponic", StringComparison.OrdinalIgnoreCase) >= 0)).OrderBy(t => t.Pos.x).ToList();
                if ((prompt.Length > 0 || shipFittingHydroponics) && bay.Count > 0 && shipBayClicks < 4)
                {
                    shipBayClicks++;
                    Log($"  ship view: prompt '{Short(prompt, 70)}' - clicking bay label '{Short(bay[0].Text, 30)}'");
                    return ClickAt(bay[0].Pos, "glowing bay / hydroponics");
                }
                var exit = buttons.FirstOrDefault(b => b.Label.Trim().StartsWith("EXIT"));
                if (exit.Sel != null) { shipBayClicks = 0; shipFittingHydroponics = false; return ClickButton(exit, "leave the starship view"); }
            }
            // HGW-310 stuck fix: a placement click on a finished building opens its interior ("INSIDE THE ATMOSPHERE
            // PROCESSOR" ...). Leave with the on-screen EXIT (Esc) button, or the bot stays inside and never sees the objective.
            if (ui.Any(t => !t.World && Regex.IsMatch(t.Text.Trim(), @"^INSIDE THE ")))
            {
                var exitIn = buttons.FirstOrDefault(b => b.Label.Trim().StartsWith("EXIT"));
                if (exitIn.Sel != null) return ClickButton(exitIn, "leave the building interior");
            }
            if (allText.IndexOf("A LIVING PLANET", StringComparison.OrdinalIgnoreCase) >= 0 && allText.IndexOf("HOW TO WIN", StringComparison.OrdinalIgnoreCase) < 0
                && buttons.Any(b => LabelIs(b.Label, "Main Menu")))
            {
                Finding("end_screen", "'A LIVING PLANET' victory shown at " + Short(hudTime, 60));
                Finish("end screen: A LIVING PLANET");
                return null;
            }
            // End states a player would see.
            foreach (var w in new[] { "CONTRACT CANCELLED", "Contract cancelled", "GAME OVER", "colony has failed", "YOU WIN", "Victory" })
                if (allText.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Finding("end_screen", $"'{w}' shown. Last hint: {Short(hint, 150)}");
                    Finish("end screen: " + w);
                    return null;
                }

            TrackProgress(allText);

            if (!string.IsNullOrEmpty(hint)) stickyHint = hint;
            // 0) Resume run: a player picks CONTINUE and their colony's slot.
            if (PreferContinue)
            {
                var cont = buttons.FirstOrDefault(b => LabelIs(b.Label, "CONTINUE"));
                if (cont.Sel != null) return ClickButton(cont, "main menu (resume saved colony)");
                var slot = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"^1 \|") && b.Label.IndexOf("EMPTY", StringComparison.OrdinalIgnoreCase) < 0);
                if (slot.Sel != null && buttons.Any(b => LabelIs(b.Label, "BACK"))) { PreferContinue = false; return ClickButton(slot, "continue slot 1"); }
            }
            // HGW-310 run5: the "COLONISTS ON THE WAY" corporate dispatch offers BUILD MODULAR HABITAT DOME /
            // FIT CREW QUARTERS IN STARSHIP / PREPARE BEDS LATER. None is an accept word, so the bot held the timeline
            // behind it from Day 8 until the time cap. Pick the choice the DO THIS step names, like a player.
            if (ui.Any(t => !t.World && t.Text.Trim().Equals("COLONISTS ON THE WAY", StringComparison.OrdinalIgnoreCase)))
            {
                string dh = hintLeadForDispatch();
                Btn pick = default;
                if (Regex.IsMatch(dh, "Crew Quarters", RegexOptions.IgnoreCase))
                    pick = buttons.FirstOrDefault(b => b.Label.IndexOf("FIT CREW QUARTERS", StringComparison.OrdinalIgnoreCase) >= 0);
                if (pick.Sel == null && Regex.IsMatch(dh, "Habitat", RegexOptions.IgnoreCase))
                    pick = buttons.FirstOrDefault(b => b.Label.IndexOf("BUILD MODULAR HABITAT", StringComparison.OrdinalIgnoreCase) >= 0);
                if (pick.Sel == null) pick = buttons.FirstOrDefault(b => b.Label.IndexOf("PREPARE BEDS LATER", StringComparison.OrdinalIgnoreCase) >= 0);
                if (pick.Sel == null) pick = buttons.FirstOrDefault(b => b.Label.IndexOf("FIT CREW QUARTERS", StringComparison.OrdinalIgnoreCase) >= 0
                    || b.Label.IndexOf("BUILD MODULAR HABITAT", StringComparison.OrdinalIgnoreCase) >= 0);
                if (pick.Sel != null) return ClickButton(pick, "colonists on the way: choose beds");
            }

            // 1) Main menu: start a new game.
            var newGame = buttons.FirstOrDefault(b => LabelIs(b.Label, "NEW GAME") || LabelIs(b.Label, "New Game"));
            if (newGame.Sel != null) return ClickButton(newGame, "main menu");

            // 1a) New-game slot picker with an empty slot available: pick the first empty slot.
            if (buttons.Any(b => LabelIs(b.Label, "BACK")))
            {
                var emptySlot = buttons.Where(b => b.Label.IndexOf("EMPTY SLOT", StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderByDescending(b => b.Pos.y).FirstOrDefault();
                if (emptySlot.Sel != null) return ClickButton(emptySlot, "slot picker (empty slot)");
            }

            // 1b) New-game slot picker with every slot used: take slot 1 (a player would overwrite one).
            if (buttons.Any(b => LabelIs(b.Label, "BACK")) && !buttons.Any(b => b.Label.IndexOf("EMPTY SLOT", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                var full = buttons.Where(b => Regex.IsMatch(b.Label, @"^\d \| COLONY")).OrderByDescending(b => b.Pos.y).ToList();
                if (full.Count > 0 && !slotPickTried)
                {
                    slotPickTried = true;
                    Finding("ux", "New-game slot picker: every slot is used and there is no empty slot; trying to overwrite slot 1.");
                    return ClickButton(full[0], "slot picker (all full)");
                }
            }

            // HGW-313: general situation/decision card handler. Any card whose choices are framed "- ... -" gets the most
            // logical affordable action; defer only when nothing constructive is offered. Never sit paused behind a card.
            {
                var sit = buttons.Where(b => SituationChoice.IsMatch(b.Label ?? "")).ToList();
                if (sit.Count > 0 && !sit.Any(b => Regex.IsMatch(b.Label, @"RIDE IT OUT|FIT HYDROPONICS|BUILD SOLAR GREENHOUSE|OUTBREAK PROTOCOL|FULL REPAIR|PREPARE BEDS LATER|KEEP PLAYING", RegexOptions.IgnoreCase)))
                {
                    string core(Btn b) => SituationChoice.Match(b.Label).Groups[1].Value;
                    bool defer(Btn b) => Regex.IsMatch(core(b), @"LEAVE IT|LATER|FOR NOW|KEEP WATCHING|RIDE IT OUT|CONTINUE OPERATIONS|NOT NOW|IGNORE|DISMISS|^CLOSE$", RegexOptions.IgnoreCase);
                    int rank(Btn b)
                    {
                        string c = core(b);
                        if (defer(b)) return 50;
                        // HGW-314: on power / battery-drain cards, cable idle generators / split grids first (cord crew),
                        // before spending on another generator.
                        if (Regex.IsMatch(c, @"BEST POWER ROUT|CABLE|CONNECT", RegexOptions.IgnoreCase)) return 5;
                        if (Regex.IsMatch(c, @"^(BUILD|DEPLOY|FIT|PLACE|INSTALL)", RegexOptions.IgnoreCase)) return 10;
                        if (Regex.IsMatch(c, @"REPAIR|FIX|CABLE|CONNECT|ROUTE|POWER", RegexOptions.IgnoreCase)) return 20;
                        if (Regex.IsMatch(c, @"OUTBREAK|TREAT", RegexOptions.IgnoreCase)) return 25;
                        var colM = MainGameController.Instance?.Colony;
                        int matsNow = colM?.GetStock(MainGameResourceId.Minerals) ?? 99;
                        int matFloor = 35;
                        if (colM != null && colM.TerraformChapterActive)
                        {
                            bool needShield = !colM.MagneticShieldOnline
                                && colM.Queued(MainGamePlanetProject.MagneticShield) == 0
                                && colM.TerraformMilestone >= MainGameWorksData.GoalIndex("polar") + 1;
                            matFloor = needShield ? 130 : 60;
                        }
                        if (matsNow < matFloor && Regex.IsMatch(c, @"-\s*\d+\s*MAT", RegexOptions.IgnoreCase)) return 45;
                        if (Regex.IsMatch(c, @"APPROVE|SEND|START|CHOOSE|RESEARCH|RATION|PRIORITIZE|THROTTLE", RegexOptions.IgnoreCase)) return 30;
                        return 40;
                    }
                    var pick = sit.OrderBy(rank).ThenByDescending(b => b.Pos.y).First();
                    string why = "situation card: " + core(pick).ToLowerInvariant();
                    if (rank(pick) == 10 && Regex.IsMatch(core(pick), @"^(BUILD|DEPLOY|FIT|PLACE|INSTALL)", RegexOptions.IgnoreCase))
                        return ClickAndPlace(pick, why);
                    return ClickButton(pick, why);
                }
            }
            // Build Modular Habitat Dome when population growth to 48 needs more beds (after Magnetic Shield is started/online).
            if (inTerraform && polarCol.ActiveCampIndex == 0
                && (polarCol.MagneticShieldOnline || polarCol.Queued(MainGamePlanetProject.MagneticShield) > 0)
                && polarCol.PopulationTotal < MainGameWorksData.WinPopulation
                && polarCol.FreeBeds < 4
                && polarCol.GetStock(MainGameResourceId.Minerals) >= 24
                && Time.realtimeSinceStartup > habitatTriedUntil)
            {
                var habBtn = buttons.FirstOrDefault(b => !IsControl(b) && b.Pos.y < Screen.height * 0.35f
                    && b.Label.IndexOf("Modular Habitat", StringComparison.OrdinalIgnoreCase) >= 0);
                if (habBtn.Sel != null)
                {
                    habitatTriedUntil = Time.realtimeSinceStartup + 90f;
                    return ClickAndPlace(habBtn, "terraform: build Modular Habitat Dome for population growth");
                }
            }
            // HGW-310 run11: the "THE DUST STORM DRAWS NEAR" colony crisis offers DEPLOY KILOPOWER UNIT /
            // BUILD WINDMILL GENERATOR / RIDE IT OUT ON CURRENT GRID. None is an accept word, so the bot sat paused
            // behind it until the time cap. Ride it out on the current grid like a player who already has power set up.
            if (buttons.Any(b => b.Label.IndexOf("RIDE IT OUT", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                var ride = buttons.FirstOrDefault(b => b.Label.IndexOf("RIDE IT OUT", StringComparison.OrdinalIgnoreCase) >= 0);
                return ClickButton(ride, "dust storm crisis: ride it out on current grid");
            }
            // Food shortage: fit a hydroponics rack in the ship or build a Solar Greenhouse (never dismiss).
            if (buttons.Any(b => b.Label.IndexOf("FIT HYDROPONICS", StringComparison.OrdinalIgnoreCase) >= 0 || b.Label.IndexOf("BUILD SOLAR GREENHOUSE", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                var hydro = buttons.FirstOrDefault(b => b.Label.IndexOf("FIT HYDROPONICS", StringComparison.OrdinalIgnoreCase) >= 0);
                if (hydro.Sel != null && Time.realtimeSinceStartup > hydroTriedUntil)
                {
                    shipFittingHydroponics = true;
                    shipBayClicks = 0;
                    hydroTriedUntil = Time.realtimeSinceStartup + 120f;
                    return ClickButton(hydro, "food shortage: fit hydroponics rack in ship");
                }
                var gh = buttons.FirstOrDefault(b => b.Label.IndexOf("BUILD SOLAR GREENHOUSE", StringComparison.OrdinalIgnoreCase) >= 0);
                if (gh.Sel != null) return ClickAndPlace(gh, "food shortage: build solar greenhouse");
            }
            // Sickness spreading & building breakdown dialogs: take the proper recovery action instead of sitting paused.
            if (buttons.Any(b => b.Label.IndexOf("OUTBREAK PROTOCOL", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                var colW = MainGameController.Instance?.Colony;
                bool hasWasteRecycler = colW != null && (colW.CountFinished(MainGameBuildingId.WasteRecycler) > 0
                    || colW.Board.Sites.Any(st => st.Id == MainGameBuildingId.WasteRecycler));
                var wr = buttons.FirstOrDefault(b => b.Label.IndexOf("BUILD WASTE RECYCLER", StringComparison.OrdinalIgnoreCase) >= 0);
                if (!hasWasteRecycler && wr.Sel != null && Time.realtimeSinceStartup > wasteRecyclerTriedUntil)
                {
                    wasteRecyclerTriedUntil = Time.realtimeSinceStartup + 60f;
                    return ClickAndPlace(wr, "sickness spreading: build waste recycler");
                }
                var outb = buttons.FirstOrDefault(b => b.Label.IndexOf("OUTBREAK PROTOCOL", StringComparison.OrdinalIgnoreCase) >= 0);
                return ClickButton(outb, "sickness spreading: outbreak protocol");
            }
            if (buttons.Any(b => b.Label.IndexOf("FULL REPAIR", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                var rep = buttons.FirstOrDefault(b => b.Label.IndexOf("FULL REPAIR", StringComparison.OrdinalIgnoreCase) >= 0);
                return ClickButton(rep, "building breakdown: send crew for full repair");
            }
            // HGW-310 run10: the floating CARGO POD plate over the landed pod ("CARGO POD EMPTY / Next manifest: ...")
            // matched the accept word "next", so the bot clicked it, which opens the pod popup. Never treat it as a dialog.
            // Empty cargo pod ready to salvage: open its popup (the salvage click follows next decision).
            if (!MainGameSupplyPodOpen() && Time.realtimeSinceStartup > podSalvageTriedUntil)
            {
                var plate = buttons.FirstOrDefault(b => b.Label.IndexOf("CARGO POD", StringComparison.OrdinalIgnoreCase) >= 0
                    && b.Label.IndexOf("Ready to Salvage", StringComparison.OrdinalIgnoreCase) >= 0);
                if (plate.Sel != null)
                {
                    podSalvageTriedUntil = Time.realtimeSinceStartup + 120f;
                    return ClickButton(plate, "empty cargo pod ready to salvage: open it");
                }
            }
            if (MainGameSupplyPodOpen())
            {
                var salvage = buttons.FirstOrDefault(b => b.Label.TrimStart().StartsWith("SALVAGE POD", StringComparison.OrdinalIgnoreCase)
                    && b.Sel != null && b.Sel.interactable);
                if (salvage.Sel != null) return ClickButton(salvage, "cargo pod empty: salvage it for iron and materials");
                var x = buttons.FirstOrDefault(b => LabelIs(b.Label, "X"));
                if (x.Sel != null) return ClickButton(x, "close the cargo pod popup");
            }

            // 2) Dialogs / briefings: accept-type buttons that are not hand cards or controls.
            foreach (var w in AcceptWords)
            {
                var b = buttons.FirstOrDefault(x => !IsControl(x) && x.Label.Length <= 40 && HasWord(x.Label, w)
                    && (x.Pos.y > Screen.height * 0.13f || LabelIs(x.Label, "Done")) /* bottom timeline marks are not dialogs */
                    && !AvoidWords.Any(a => x.Label.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0));
                if (b.Sel != null && b.Label.IndexOf("CARGO POD", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (b.Sel != null && !Spammed(b.Label)) return ClickButton(b, "dialog");
            }

            // HGW-310 (Brian 2026-12-23): the Kilopower comes in the cargo hold and should be deployed early, before the
            // ship battery runs out. The POWER line asks for it, but DO THIS names other cards first, so the bot never did.
            // Once ice is found, deploy it from cargo; placing it near the camp lets the cord crew auto-cable it.
            {
                bool surveying = Regex.IsMatch(objective ?? "", @"walking|scanning|heading", RegexOptions.IgnoreCase)
                    || buttons.Any(b => b.Label.Trim() == "OK");
                string kHint = hint ?? "";
                int kThen = kHint.IndexOf("(Then:", StringComparison.OrdinalIgnoreCase);
                if (kThen >= 0) kHint = kHint.Substring(0, kThen);
                bool kIceFirst = Regex.IsMatch(kHint, @"FIND ICE FIRST", RegexOptions.IgnoreCase);
                bool kPastIce = Regex.IsMatch(objective ?? "", @"Step [1-9]", RegexOptions.IgnoreCase)
                    || Regex.IsMatch(kHint, @"Build Ice Aquifer|Atmosphere Processor|Deep-Core", RegexOptions.IgnoreCase);
                bool wantsKilo = !kIceFirst && kPastIce && !surveying && !kiloDeployed;
                if (wantsKilo)
                {
                    var kilo = buttons.FirstOrDefault(b => b.Label.IndexOf("Kilopower", StringComparison.OrdinalIgnoreCase) >= 0
                        && b.Pos.y < Screen.height * 0.35f && b.Label.Contains("|"));
                    if (kilo.Sel != null)
                    {
                        if (!CoolingDown(kilo) && !PlacedAlready(kilo)) return PlayCard(kilo, "deploy the Kilopower before the ship battery runs out");
                        if (PlacedAlready(kilo)) kiloDeployed = true;
                    }
                    else if (kiloPageTries < 4)
                    {
                        var back = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"back", RegexOptions.IgnoreCase) && b.Pos.y < Screen.height * 0.35f);
                        var more = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"more\s*>>", RegexOptions.IgnoreCase));
                        var pg = back.Sel != null ? back : more;
                        if (pg.Sel != null) { kiloPageTries++; return ClickButton(pg, "page the hand looking for the Kilopower Unit"); }
                    }
                }
            }

            // 3) Follow the hint: play the card it names.
            // If the lead of DO THIS is a blocker ("No volunteers ... Build a Solar Greenhouse (Then: ... Survey Team)"),
            // do not play the Survey Team named only in the "(Then: ...)" clause.
            string hintLead = hint ?? "";
            int thenAt = hintLead.IndexOf("(Then:", StringComparison.OrdinalIgnoreCase);
            if (thenAt >= 0) hintLead = hintLead.Substring(0, thenAt);
            bool surveyBlocked = Regex.IsMatch(hintLead, @"No volunteers|hungry|needs \d+ rations|thirsty|too tired|morale is under", RegexOptions.IgnoreCase);

            // Empty ship battery or colony power deficit: add storm-proof power (Windmill / Kilopower, never Solar Array).
            bool battOrPowerShort = Regex.IsMatch(allText + " " + hudRes, @"BATT EMPTY|ship battery is empty|SHIP BATTERY empty|POWER FORECAST:\s*(short|battery running down|.*SCRAMMED)", RegexOptions.IgnoreCase)
                || SeeTexts(true).Any(t => t.World && Regex.IsMatch(t.Text, @"NO POWER|OVERLOADED|SHIP BATTERY EMPTY", RegexOptions.IgnoreCase));
            bool stormPower = Regex.IsMatch(allText + " " + (hint ?? ""), @"dust storm|Solar Arrays? go dark|go dark in a storm|storm-proof", RegexOptions.IgnoreCase);
            if (battOrPowerShort && Time.realtimeSinceStartup > powerFixCooldownUntil)
            {
                var applyWind = buttons.FirstOrDefault(b => b.Label.IndexOf("Place Windmill", StringComparison.OrdinalIgnoreCase) >= 0
                    && b.Label.IndexOf("[Apply]", StringComparison.OrdinalIgnoreCase) >= 0);
                if (applyWind.Sel == null)
                    applyWind = buttons.FirstOrDefault(b => b.Label.IndexOf("Place Windmill", StringComparison.OrdinalIgnoreCase) >= 0);
                // Only use the Power Advisor [Apply] row when a Windmill can be paid for; otherwise it never
                // enters placement and the bot looped on it (run 17).
                if (applyWind.Sel != null && WindmillAffordable())
                {
                    powerFixCooldownUntil = Time.realtimeSinceStartup + 90f; // refreshed after the attempt ends
                    powerApplyAttempt = true;
                    return ClickAndPlace(applyWind, "power deficit / empty ship battery: place Windmill");
                }
                var powerCard = buttons.FirstOrDefault(b => !IsControl(b) && b.Pos.y < Screen.height * 0.35f && b.Label.Contains("|")
                    && (b.Label.IndexOf("Kilopower", StringComparison.OrdinalIgnoreCase) >= 0 || b.Label.IndexOf("Windmill", StringComparison.OrdinalIgnoreCase) >= 0
                        || b.Label.IndexOf("Nuclear Reactor", StringComparison.OrdinalIgnoreCase) >= 0)
                    && !CoolingDown(b));
                if (powerCard.Sel != null)
                {
                    powerFixCooldownUntil = Time.realtimeSinceStartup + 60f; // refreshed after the attempt ends
                    powerApplyAttempt = true;
                    powerPageTries = 0;
                    powerPagingForward = false;
                    return PlayCard(powerCard, "power deficit / empty ship battery: add storm-proof power");
                }
                var cableRoute = buttons.FirstOrDefault(b => b.Label.IndexOf("Apply Best Power Route", StringComparison.OrdinalIgnoreCase) >= 0);
                if (cableRoute.Sel != null)
                {
                    powerFixCooldownUntil = Time.realtimeSinceStartup + 25f;
                    return ClickButton(cableRoute, "power deficit / empty ship battery: cable the idle generator");
                }
                var moreP = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"more\s*>>", RegexOptions.IgnoreCase));
                var backP = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"back", RegexOptions.IgnoreCase) && b.Pos.y < Screen.height * 0.35f);
                if (!powerPagingForward && backP.Sel != null && powerPageTries < 20)
                { powerPageTries++; return ClickButton(backP, "page the hand looking for a generator"); }
                powerPagingForward = true;
                if (moreP.Sel != null && powerPageTries < 36)
                { powerPageTries++; return ClickButton(moreP, "page the hand looking for a generator"); }
                powerPageTries = 0;
                powerPagingForward = false;
                // No affordable generator found on any hand page: wait longer so paging does not keep dropping the clock to 1x.
                powerFixCooldownUntil = Time.realtimeSinceStartup + 120f;
            }
            var eraCol = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (eraCol != null && eraCol.TerraformChapterActive && eraCol.HasNextEra && eraCol.CurrentEra < MarsEra.IndustrialOutposts
                && eraCol.PlanetSectors.Count(s => s.Founded) >= 2 && eraCol.PlanetaryPopulation < MainGameEraData.EraMinPopulation(MarsEra.IndustrialOutposts)
                && eraCol.TotalBeds() < 56 && eraCol.FreeBeds < 16 && Time.realtimeSinceStartup > wasteRecyclerTriedUntil)
            {
                var habCard = buttons.FirstOrDefault(b => !IsControl(b) && b.Pos.y < Screen.height * 0.35f && b.Label.Contains("|")
                    && Regex.IsMatch(b.Label, @"Modular\s+Habitat\s+Dome|Habitat\s+Dome", RegexOptions.IgnoreCase)
                    && b.Label.IndexOf("Need ", StringComparison.OrdinalIgnoreCase) < 0 && !CoolingDown(b));
                if (habCard.Sel != null)
                {
                    return PlayCard(habCard, "Age II requires 50+ pop: build Modular Habitat Dome for more beds");
                }
                var backH = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"back", RegexOptions.IgnoreCase) && b.Pos.y < Screen.height * 0.35f);
                var moreH = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"more\s*>>", RegexOptions.IgnoreCase));
                if (moreH.Sel != null && fuelPageTries < 16) { fuelPageTries++; return ClickButton(moreH, "page hand for Modular Habitat Dome"); }
                if (backH.Sel != null && fuelPageTries < 32) { fuelPageTries++; return ClickButton(backH, "page back for Modular Habitat Dome"); }
                fuelPageTries = 0; wasteRecyclerTriedUntil = Time.realtimeSinceStartup + 25f;
            }
            if (needIronChain)
            {
                string wantPatternI = @"Regolith\s+Processor";
                string wantNameI = "Regolith Processor";
                var ironCard = buttons.FirstOrDefault(b => !IsControl(b) && b.Pos.y < Screen.height * 0.35f && b.Label.Contains("|")
                    && Regex.IsMatch(b.Label, wantPatternI, RegexOptions.IgnoreCase) && !CoolingDown(b));
                if (ironCard.Sel != null)
                {
                    regolithBuilt++; needIronChain = false;
                    ironPageTries = 0;
                    ironPagingForward = false;
                    return PlayCard(ironCard, $"need Iron for Pressurized Rover: build {wantNameI}");
                }
                else
                {
                    var backI = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"back", RegexOptions.IgnoreCase) && b.Pos.y < Screen.height * 0.35f);
                    var moreI = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"more\s*>>", RegexOptions.IgnoreCase));
                    if (!ironPagingForward && backI.Sel != null && ironPageTries < 20) { ironPageTries++; return ClickButton(backI, $"page back looking for {wantNameI}"); }
                    ironPagingForward = true;
                    if (moreI.Sel != null && ironPageTries < 40) { ironPageTries++; return ClickButton(moreI, $"page forward looking for {wantNameI}"); }
                    ironPageTries = 0; ironPagingForward = false; needIronChain = false;
                }
            }
            if (needFuelPlant)
            {
                string wantPattern = fuelCo2Built == 0 ? @"CO2\s+Collector" : @"Sabatier";
                string wantName = fuelCo2Built == 0 ? "CO2 Collector" : "Sabatier";
                var fuelCard = buttons.FirstOrDefault(b => !IsControl(b) && b.Pos.y < Screen.height * 0.35f && b.Label.Contains("|")
                    && Regex.IsMatch(b.Label, wantPattern, RegexOptions.IgnoreCase) && !CoolingDown(b));
                if (fuelCard.Sel != null)
                {
                    if (fuelCo2Built == 0) fuelCo2Built++;
                    else { fuelSabatierBuilt++; needFuelPlant = false; }
                    fuelPageTries = 0;
                    fuelPagingForward = false;
                    return PlayCard(fuelCard, $"need methane for the polar trip: build {wantName}");
                }
                else
                {
                    var backF = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"back", RegexOptions.IgnoreCase) && b.Pos.y < Screen.height * 0.35f);
                    var moreF = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"more\s*>>", RegexOptions.IgnoreCase));
                    if (!fuelPagingForward && backF.Sel != null && fuelPageTries < 20)
                    {
                        fuelPageTries++;
                        return ClickButton(backF, $"page back looking for {wantName}");
                    }
                    fuelPagingForward = true;
                    if (moreF.Sel != null && fuelPageTries < 40)
                    {
                        fuelPageTries++;
                        return ClickButton(moreF, $"page forward looking for {wantName}");
                    }
                    fuelPageTries = 0;
                    fuelPagingForward = false;
                    needFuelPlant = false;
                }
            }
            // Survey before building: a visible ? only triggers auto-survey during Prologue (after Prologue, placement refusal sets needSurveyBeforeBuild).
            bool inPrologueSurvey = Regex.IsMatch((objective ?? "") + " " + (hint ?? ""), @"PROLOGUE|FIND ICE", RegexOptions.IgnoreCase);
            if (inPrologueSurvey && !surveyBlocked && Time.realtimeSinceStartup > surveyHoldUntil && SeeTexts(true).Any(t => t.World && t.Text.Trim() == "?" && TopHit(t.Pos) == null)
                && !Regex.IsMatch((objective ?? "") + " " + (hint ?? ""), @"walking to tile|heading out|scanning", RegexOptions.IgnoreCase))
                needSurveyBeforeBuild = true;
            // Survey before building when placement hit unsurveyed ground.
            if (needSurveyBeforeBuild && !surveyBlocked)
            {
                var survCard = buttons.FirstOrDefault(b => !IsControl(b) && b.Pos.y < Screen.height * 0.35f && b.Label.Contains("|")
                    && b.Label.IndexOf("Survey", StringComparison.OrdinalIgnoreCase) >= 0 && !CoolingDown(b));
                if (survCard.Sel != null)
                {
                    needSurveyBeforeBuild = false;
                    return PlayCard(survCard, "survey before building on unsurveyed tiles");
                }
                if (surveyPageTries < 8)
                {
                    var moreS = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"more\s*>>", RegexOptions.IgnoreCase));
                    var backBtn = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"back", RegexOptions.IgnoreCase) && b.Pos.y < Screen.height * 0.35f);
                    var pgS = backBtn.Sel != null ? backBtn : moreS;
                    if (pgS.Sel != null) { surveyPageTries++; return ClickButton(pgS, "page the hand to find Survey Team"); }
                }
                surveyPageTries = 0;
                needSurveyBeforeBuild = false;
                surveyHoldUntil = Time.realtimeSinceStartup + 45f;
            }

            var cards = buttons.Where(b => !IsControl(b) && b.Pos.y < Screen.height * 0.35f && b.Label.Length > 2 && b.Label.Contains("|")
                && !AvoidWords.Any(a => HasWord(b.Label, a))
                && !(stormPower && b.Label.IndexOf("Solar Array", StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            // HGW-310 run3: while the step is FIND ICE FIRST, only the Survey Team moves it on. The same hint strip also
            // mentions the Kilopower Unit ("deploy the Kilopower Unit..."), and the bot kept trying to place it.
            hintFirstWaiting = false;
            bool iceFirst = Regex.IsMatch(hintLead, @"FIND ICE FIRST", RegexOptions.IgnoreCase)
                && cards.Any(c => c.Label.IndexOf("Survey", StringComparison.OrdinalIgnoreCase) >= 0);
            if (iceFirst) cards = cards.Where(c => c.Label.IndexOf("Survey", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (!string.IsNullOrEmpty(hintLead))
            {
                // A card the hint says "is building" is already placed: don't place another one.
                string building = string.Join(" ", Regex.Matches(hintLead, @"([A-Z][A-Za-z\-]+(?: [A-Z][A-Za-z\-]+){0,3}) (?:is|are) (?:building|being built|under construction)")
                    .Cast<Match>().Select(m => m.Groups[1].Value));
                // Several cards named: play the one the hint names first ("Build X ... The Y card is for later").
                var named = cards.Select(c => (c, at: CardNameAt(c, hintLead))).Where(x => x.at >= 0).OrderBy(x => x.at).Select(x => x.c).ToList();
                // HGW-314: "Research | Now" is not a building card; only the dedicated research logic opens it
                // (it used to be picked here as "hint names it" and fail with "could not place Research | Now").
                named = named.Where(c => !Regex.IsMatch(c.Label, @"(^\||^)\s*Research\s*(\||$)", RegexOptions.IgnoreCase)).ToList();
                // HGW-313: "Research X in the Science Lab" names the lab only as the place to research. If a lab already
                // stands, never place another one (run 18 placed duplicate Science Labs on Day 132 and 133).
                {
                    var colLab = MainGameController.Instance?.Colony;
                    bool researchAsk = Regex.IsMatch(hintLead, @"\bresearch\b", RegexOptions.IgnoreCase)
                        && !Regex.IsMatch(hintLead, @"\bBuild (a |an |the )?Science Lab", RegexOptions.IgnoreCase);
                    if (researchAsk && colLab != null && colLab.ScienceLabCount > 0)
                        named = named.Where(c => c.Label.IndexOf("Science Lab", StringComparison.OrdinalIgnoreCase) < 0).ToList();
                }
                if (named.Count > 0 && (PlacedAlready(named[0]) || CoolingDown(named[0]) || (building.Length > 0 && CardNamedIn(named[0], building))))
                {
                    hintFirstWaiting = true;
                    named = new List<Btn>();
                }
                foreach (var c in named)
                {
                    if (surveyBlocked && c.Label.IndexOf("Survey", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (building.Length > 0 && CardNamedIn(c, building)) continue;
                    if (PlacedAlready(c)) continue;
                    if (!CoolingDown(c)) return PlayCard(c, surveyBlocked ? "blocker names it" : "hint names it");
                }
                // HGW-310 run5: the first card the DO THIS step names is the one to do. If it is placed, building or cooling
                // down, wait for it instead of building the cards the hint only mentions afterwards ("The Atmosphere
                // Processor card is unlocked for build...").

            }

            // 3b) Follow other on-screen advice ("No volunteers ... Build a Solar Greenhouse"), paging the hand if needed.
            var advice = ui.Where(t => !t.World).SelectMany(t => Regex.Matches(t.Text,
                    @"(?:Build|build|play|Play|Place|place) (?:a |an |the |another )?([A-Z][A-Za-z\-]+(?: [A-Z][A-Za-z\-]+){0,3})")
                .Cast<Match>().Select(m => m.Groups[1].Value)).Where(n => n.Length > 3).Distinct().ToList();
            // HGW-310 stuck fix: side panels (POWER FORECAST best routes, "Apply: ...") also say "Build ...", and the bot
            // spent ship cargo and materials on buildings the objective never asked for. Only follow advice in the DO THIS hint.
            advice = advice.Where(n => hintLead.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            // "Deep-Core Mining Laser is building" still names the card; don't place a second one from advice.
            string buildingAdvice = string.Join(" ", Regex.Matches(hintLead, @"([A-Z][A-Za-z\-]+(?: [A-Z][A-Za-z\-]+){0,3}) (?:is|are) (?:building|being built|under construction)")
                .Cast<Match>().Select(m => m.Groups[1].Value));
            if (buildingAdvice.Length > 0) advice = advice.Where(n => buildingAdvice.IndexOf(n, StringComparison.OrdinalIgnoreCase) < 0).ToList();
            if (hintFirstWaiting) advice.Clear();
            foreach (var name in advice)
            {
                var c = cards.FirstOrDefault(x => x.Label.Contains("|") && x.Pos.y > Screen.height * 0.07f
                    && x.Label.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 && !CoolingDown(x) && !PlacedAlready(x));
                if (c.Sel != null) return PlayCard(c, "screen advice: " + name);
            }
            // Page forward only. Clicking "<< back" when "more >>" is gone just flips the hand back and forth.
            if (Time.realtimeSinceStartup > handPagesResetAt) { handPages = 0; handPagesResetAt = Time.realtimeSinceStartup + 150f; }
            if (advice.Count > 0 && handPages < 12)
            {
                var more = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"more\s*>>", RegexOptions.IgnoreCase));
                if (more.Sel != null) { handPages++; return ClickButton(more, "page the hand looking for: " + string.Join(", ", advice.Take(3))); }
            }

            // 4) Clock: if paused and nothing asked, run it fast (or use real multi-year Time Skip in terraforming).
            var tsCol = MainGameController.Instance?.Colony;
            if (tsCol != null && tsCol.TerraformChapterActive && !tsCol.LivingPlanetWon
                && tsCol.CanTimeSkip(out _) && tsCol.Board.Sites.Count == 0
                && Time.realtimeSinceStartup > timeSkipNextAt)
            {
                bool hasPlanetProgress = tsCol.WorksJobs.Count > 0
                    || tsCol.TemperatureTarget > tsCol.PlanetTemperature + 0.5f
                    || tsCol.Built(MainGamePlanetProject.PolarRelease) > 0
                    || tsCol.Built(MainGamePlanetProject.SoilTreatment) > 0
                    || tsCol.Built(MainGamePlanetProject.PermafrostDistribution) > 0
                    || tsCol.MicrobesSeeded || tsCol.LichenSeeded || tsCol.PlantsSeeded
                    || (tsCol.Research != null && tsCol.Research.Active != MainGameResearchId.None && tsCol.StaffedScientists() > 0)
                    || (!tsCol.HasRover && tsCol.Research != null && tsCol.Research.IsUnlocked(MainGameResearchId.PressurizedRover) && tsCol.CountFinished(MainGameBuildingId.RegolithProcessor) > 0 && (tsCol.GetStock(MainGameResourceId.Iron) < 15 || tsCol.GetStock(MainGameResourceId.Minerals) < 25))
                    || (tsCol.HasNextEra && tsCol.PlanetaryPopulation < MainGameEraData.EraMinPopulation(tsCol.NextEra) && (tsCol.FreeBeds > 0 || tsCol.CurrentEra >= MarsEra.IndustrialOutposts));
                if (hasPlanetProgress)
                {
                    var skipBtn = buttons.FirstOrDefault(b =>
                        LabelIs(b.Label, "Next Event") || LabelIs(b.Label, "Skip Next Event")
                        || LabelIs(b.Label, "+5 Yr") || LabelIs(b.Label, "Skip +5 Yr"));
                    if (skipBtn.Sel != null)
                    {
                        timeSkipNextAt = Time.realtimeSinceStartup + 4f;
                        return ClickButton(skipBtn, "real multi-year Time Skip for planetary terraforming progress");
                    }
                }
            }
            // The clock now idles at 1x (real time) instead of PAUSED; to a player both mean "nothing is moving fast".
            bool paused = hudTime.Contains("PAUSED") || Regex.IsMatch(hudTime, @"^\s*1x\b");
            if (paused)
            {
                bool walking = ui.Any(t => Regex.IsMatch(t.Text, @"en route|heading out|walking to", RegexOptions.IgnoreCase));
                if (walking && !walkJogLogged) { walkJogLogged = true; Log("  crews walking: holding 1000x instead of dragging the playhead"); }
                if (gameHours < jogUntilHours && !walking) walking = true; // a crew just set out: let it walk (jumps don't move walkers)
                if (holdFails < 3 && FindPlayhead(ui, out var ph)) { timelineWakeTried = false; return HoldTimeline(ph, buttons, walking); }
                // The timeline auto-hides to a thin line (Dec 21), which hides the playhead tag and HOLD SPEED row,
                // so the bot sat idle at 1x. A player moves the cursor to the bottom edge to wake it: do the same.
                if (holdFails < 3 && !timelineWakeTried)
                {
                    timelineWakeTried = true;
                    return WakeTimeline();
                }
                timelineWakeTried = false;
                var fast = buttons.FirstOrDefault(b => LabelIs(b.Label, "1000x"));
                if (fast.Sel != null) return HoldButton(fast, 15f, "run the clock");
            }

            // HGW-310 run8: "Hook the Atmosphere Processor up to power: right-click it and choose Connect Power".
            // The bot had no right-click action, so it waited, then the stuck fallback placed unrelated buildings.
            string powerText = (hint ?? "") + " || " + string.Join(" || ", ui.Where(t => !t.World).Select(t => t.Text));
            if (Regex.IsMatch(powerText, "Connect Power", RegexOptions.IgnoreCase))
                return ConnectPowerStep(buttons);

            // 5) Stuck: try other cards a player might try.
            if (stuckLevel > 0)
            {
                foreach (var c in cards)
                    if (!CoolingDown(c)) return PlayCard(c, $"stuck level {stuckLevel}: trying another card");
                if (paused)
                {
                    var fast = buttons.FirstOrDefault(b => LabelIs(b.Label, "1000x"));
                    if (fast.Sel != null) return HoldButton(fast, 15f, "stuck: run the clock");
                }
            }
            return null;
        }

        bool SurveyPending() => false;
        static bool MainGameSupplyPodOpen()
        {
            var pod = FindAnyObjectByType<GameDevTV.RTS.UI.MainGameSupplyPodUI>();
            return pod != null && GameDevTV.RTS.UI.MainGameSupplyPodUI.IsOpen;
        }

        static readonly HashSet<string> NotNames = new(StringComparer.OrdinalIgnoreCase)
        { "now", "storm", "proof", "power", "workdays", "workday" };

        static string NormalizeCardAlias(string text) => string.IsNullOrEmpty(text) ? "" : Regex.Replace(text, @"Greenhouse[\-\s]+Gas Factory", "GHG Factory", RegexOptions.IgnoreCase);

        int CardNameAt(Btn c, string text)
        {
            text = NormalizeCardAlias(text);
            int best = -1;
            foreach (var part in c.Label.Split('|'))
            {
                string p = part.Trim();
                if (p.Length < 4 || NotNames.Contains(p) || Regex.IsMatch(p, @"^\+?\d")) continue;
                if (Regex.IsMatch(p, @"\d+\s*(workdays?|materials)", RegexOptions.IgnoreCase)) continue;
                var w = p.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var cand in new[] { p, w.Length >= 3 ? w[w.Length - 2] + " " + w[w.Length - 1] : null })
                {
                    if (cand == null) continue;
                    int i = text.IndexOf(cand, StringComparison.OrdinalIgnoreCase);
                    if (i < 0) continue;
                    // Named right after an action verb ("Place a Solar Array") beats a mere mention ("Give the Atmosphere Processor power").
                    string before = text.Substring(0, i);
                    int score = Regex.IsMatch(before, @"(Build|build|Place|place|Play|play|Fit|fit)\s+(?:a |an |the |another |second |more )?$") ? i : 100000 + i;
                    if (best < 0 || score < best) best = score;
                }
            }
            return best;
        }

        bool CardNamedIn(Btn c, string text)
        {
            text = NormalizeCardAlias(text);
            foreach (var part in c.Label.Split('|'))
            {
                string p = part.Trim();
                if (p.Length < 4 || NotNames.Contains(p) || Regex.IsMatch(p, @"^\+?\d")) continue;
                if (Regex.IsMatch(p, @"\d+\s*(workdays?|materials)", RegexOptions.IgnoreCase)) continue;
                if (text.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                // "Water Ice Aquifer" vs hint "Build Ice Aquifer": accept the last two words of a 3+ word name.
                var w = p.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (w.Length >= 3 && HasWord(text, w[w.Length - 2] + " " + w[w.Length - 1])) return true;
            }
            return false;
        }

        readonly Dictionary<string, float> cardCooldownReal = new();
        static string CardKey(Btn c) => Regex.Replace(Regex.Replace(c.Label, @"\|\s*(Need \d+ have \d+|\d+ materials|\d+ workdays?)\s*", "|"), @"Ship cargo \(\d+ left\)", "Ship cargo").Trim();

        /// <summary>A hand card showing "Need N have M": the colony cannot afford it.</summary>
        static bool Unaffordable(Btn b) => Regex.IsMatch(b.Label ?? "", @"Need \d+ have \d+", RegexOptions.IgnoreCase);

        /// <summary>Windmill costs 18 Materials; affordable if Materials are unknown or at least 18.</summary>
        bool WindmillAffordable() { int m = Materials(); return m < 0 || m >= 18; }

        bool CoolingDown(Btn c) => cardCooldown.TryGetValue(CardKey(c), out float until) && gameHours < until
            && cardCooldownReal.TryGetValue(CardKey(c), out float r) && Time.realtimeSinceStartup < r;

        void Cool(Btn c, float hours, float realSeconds = -1f)
        {
            cardCooldown[CardKey(c)] = (float)gameHours + hours;
            cardCooldownReal[CardKey(c)] = Time.realtimeSinceStartup + (realSeconds >= 0 ? realSeconds : 20f + hours * 2f);
        }

        // ── playing a card ──────────────────────────────────────────────────────

        IEnumerator PlayCard(Btn card, string why)
        {
            string beforeHint = hint;
            yield return ClickButton(card, "card: " + why);
            yield return new WaitForSecondsRealtime(0.6f);
            var ui = SeeTexts(true);
            ReadHud(ui.Where(t => !t.World).ToList());
            int beforeMats = Materials();
            string beforeCards = string.Join(";", SeeButtons().Select(b => b.Label));
            if (hint != beforeHint && !LooksLikePlacementHint(hint))
            {
                Log($"  card resolved at once; hint now: {Short(hint, 120)}");
                Cool(card, 6);
                powerApplyAttempt = false;
                yield break;
            }

            // Survey-style: the screen asks for a yellow ? / trail.
            string screenText = string.Join(" || ", ui.Where(t => !t.World).Select(t => t.Text));
            if (card.Label.IndexOf("Survey", StringComparison.OrdinalIgnoreCase) >= 0 && Regex.IsMatch(screenText, @"yellow \?|trail|paint", RegexOptions.IgnoreCase))
            {
                powerApplyAttempt = false;
                yield return DoSurvey(card);
                yield break;
            }

            // Building-style: find a spot on the map by trying it like a player would.
            yield return PlaceSomewhere(card, beforeMats, beforeCards);
            if (powerApplyAttempt) { powerApplyAttempt = false; powerFixCooldownUntil = Time.realtimeSinceStartup + 60f; }
        }

        static bool LooksLikePlacementHint(string h) =>
            Regex.IsMatch(h ?? "", @"place|click (a|the) (tile|spot|ground)|ghost|right-click to cancel|Esc to cancel", RegexOptions.IgnoreCase);

        IEnumerator DoSurvey(Btn card)
        {
            var cam = GameCam();
            var center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            var marks = SeeTexts(true).Where(t => t.World && t.Text.Trim() == "?" && TopHit(t.Pos) == null)
                .OrderBy(t => (t.Pos - center).sqrMagnitude).ToList();
            Log($"  survey mode: {marks.Count} yellow ? visible");
            // None in view: turn the camera with the on-screen E > / < Q buttons like a player would.
            for (int turn = 0; marks.Count == 0 && turn < 8; turn++)
            {
                var rot = SeeButtons().FirstOrDefault(b => Regex.IsMatch(b.Label.Trim(), turn < 4 ? @"^E\s*>$" : @"^<\s*Q$"));
                if (rot.Sel == null) break;
                yield return ClickButton(rot, "turn camera to find a ?");
                yield return new WaitForSecondsRealtime(0.8f);
                marks = SeeTexts(true).Where(t => t.World && t.Text.Trim() == "?" && TopHit(t.Pos) == null)
                    .OrderBy(t => (t.Pos - center).sqrMagnitude).ToList();
                if (marks.Count > 0)
                {
                    Log($"  after {turn + 1} camera turns: {marks.Count} yellow ? visible");
                    if (!hiddenMarkFound)
                    {
                        hiddenMarkFound = true;
                        Finding("ui_overlap", "Survey step: no yellow ? was clickable in the default view (the only one sat under the right-hand GUIDE panel); had to turn the camera to reach one.");
                    }
                }
            }
            if (marks.Count == 0)
            {
                Finding("dead_end", "Survey asks for a yellow ? but none is visible on screen (or all are under UI).");
                yield return MouseClick(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), MouseButton.Right);
                Cool(card, 24);
                yield break;
            }
            int tried = 0;
            foreach (var m in marks)
            {
                if (tried++ >= 4) break;
                yield return MouseClick(m.Pos);
                yield return new WaitForSecondsRealtime(0.5f);
                string txt = string.Join(" || ", SeeTexts(false).Select(t => t.Text));
                var mt = Regex.Match(txt, @"Trail (\d+)/(\d+)");
                bool walking = Regex.IsMatch(txt, @"walking to tile|heading out", RegexOptions.IgnoreCase);
                bool cardGone = !SeeButtons().Any(b => b.Label == card.Label);
                Log($"  clicked ? at {m.Pos}: {Short(Regex.Match(txt, @"Trail[^|]*|Survey Team (heading|walking)[^|]*").Value, 100)}");
                if (walking || (cardGone && !mt.Success))
                {
                    Log("  survey started (team heading out)");
                    Cool(card, 24);
                    yield break;
                }
                // HGW-310 run3: a click on the ? can paint the trail without starting the search. The hint says
                // "then [OK]": the green OK marker stands on the last painted tile. Click it like a player would.
                var ok = SeeTexts(true).Where(t => t.World && t.Text.Trim() == "OK").OrderBy(t => (t.Pos - m.Pos).sqrMagnitude).FirstOrDefault();
                if (ok.Text != null)
                {
                    yield return MouseClick(ok.Pos);
                    yield return new WaitForSecondsRealtime(0.8f);
                    string after = string.Join(" || ", SeeTexts(false).Select(t => t.Text));
                    if (Regex.IsMatch(after, @"walking|heading out|scanning", RegexOptions.IgnoreCase))
                    {
                        Log($"  clicked the green OK at {ok.Pos}; survey started");
                        Cool(card, 24);
                        yield break;
                    }
                    Log($"  clicked the green OK at {ok.Pos} but the survey did not start");
                }
                if (mt.Success && int.Parse(mt.Groups[1].Value) > 0)
                {
                    yield return Key(UnityEngine.InputSystem.Key.Enter);
                    yield return new WaitForSecondsRealtime(0.6f);
                    var ui = SeeTexts(false);
                    ReadHud(ui);
                    Log($"  confirmed trail; hint now: {Short(hint, 120)}");
                    Cool(card, 24);
                    yield break;
                }
            }
            Finding("dead_end", "Clicked visible yellow ? markers but no survey trail started.");
            yield return MouseClick(center, MouseButton.Right);
            yield return MouseClick(center, MouseButton.Right);
            Cool(card, 24);
        }

        bool powerApplyAttempt;

        IEnumerator ClickAndPlace(Btn actionBtn, string why)
        {
            int beforeMats = Materials();
            string beforeCards = string.Join(";", SeeButtons().Select(b => b.Label));
            yield return ClickButton(actionBtn, why);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return PlaceSomewhere(actionBtn, beforeMats, beforeCards);
            // Cooldown starts after the ~60 s placement attempt, not before it (run 17 Power Advisor loop).
            if (powerApplyAttempt) { powerApplyAttempt = false; powerFixCooldownUntil = Time.realtimeSinceStartup + 90f; }
        }

        IEnumerator PlaceSomewhere(Btn card, int beforeMats, string beforeCards)
        {
            var center = new Vector2(Screen.width * 0.5f, Screen.height * 0.48f);
            int tries = 0, unsurveyedHits = 0;
            var refusals = new HashSet<string>();
            var placedBefore = new HashSet<string>(SeeTexts(false).Where(t => Regex.IsMatch(t.Text, @"\bplaced\b", RegexOptions.IgnoreCase)).Select(t => t.Text));
            var worldNow = SeeTexts(true).Where(t => t.World).ToList();
            var occupiedSpots = worldNow.Where(t => { string s = t.Text.Trim(); return s.Length > 0 && s != "?" && s != "OK"; }).Select(t => t.Pos).ToList();
            var unsurveyedSpots = worldNow.Where(t => t.Text.Trim() == "?").Select(t => t.Pos).ToList();
            string key = CardKey(card);
            foreach (var p in Spiral(center, 70f, 60))
            {
                if (TopHit(p) != null) continue; // over UI
                if (occupiedSpots.Any(o => (o - p).sqrMagnitude < 70f * 70f)) continue; // already occupied tile
                if (unsurveyedSpots.Any(u => (u - p).sqrMagnitude < 55f * 55f)) continue; // unsurveyed ? tile
                if (refusedSpots.Any(r => (r - p).sqrMagnitude < 30f * 30f)) continue; // previously refused tile
                if (tries++ >= 30) break;
                yield return MouseTo(p);
                yield return new WaitForSecondsRealtime(0.15f);
                yield return MouseClick(p);
                yield return new WaitForSecondsRealtime(0.45f);
                var ui = SeeTexts(false);
                if (ui.Any(t => !t.World && Regex.IsMatch(t.Text.Trim(), @"^INSIDE THE ") && t.Text.Trim() != "INSIDE THE STARSHIP"))
                {
                    var exitIn = SeeButtons().FirstOrDefault(b => b.Label.Trim().StartsWith("EXIT"));
                    if (exitIn.Sel != null) yield return ClickButton(exitIn, "spot was a building interior");
                    yield return new WaitForSecondsRealtime(0.5f);
                    yield return ClickButton(card, "re-pick card after interior opened");
                    yield return new WaitForSecondsRealtime(0.5f);
                    continue;
                }
                if (ui.Any(t => !t.World && t.Text.Trim() == "INSIDE THE STARSHIP"))
                {
                    // That spot was the Starship: it opened the ship view instead of placing. Leave it and try elsewhere.
                    var exitB = SeeButtons().FirstOrDefault(b => b.Label.Trim().StartsWith("EXIT"));
                    if (exitB.Sel != null) yield return ClickButton(exitB, "spot was the Starship");
                    yield return new WaitForSecondsRealtime(0.5f);
                    yield return ClickButton(card, "re-pick card after Starship click");
                    yield return new WaitForSecondsRealtime(0.5f);
                    continue;
                }
                ReadHud(ui);
                string cardsNow = string.Join(";", SeeButtons().Select(b => b.Label));
                int mats = Materials();
                bool placedMsg = ui.Any(t => Regex.IsMatch(t.Text, @"\bplaced\b", RegexOptions.IgnoreCase) && !placedBefore.Contains(t.Text));
                bool cardLeft = !SeeButtons().Any(b => CardKey(b) == key);
                // HGW-310 stuck fix: ship-cargo cards cost 0 materials, and the card stays in hand with a lower "(N left)",
                // so a real placement shows as the cargo count dropping.
                int cargoBefore = CargoLeft(card.Label), cargoNow = CargoLeft(SeeButtons().Where(b => CardKey(b) == key).Select(b => b.Label).FirstOrDefault());
                bool cargoDropped = cargoBefore >= 0 && cargoNow >= 0 && cargoNow < cargoBefore;
                if ((beforeMats >= 0 && mats >= 0 && mats < beforeMats) || placedMsg || cardLeft || cargoDropped)
                {
                    Log($"  placed after {tries} tries at {p} (materials {beforeMats}->{mats})");
                    placedForObjective.Add(PlacedName(card.Label));
                    if (card.Label.IndexOf("Kilopower", StringComparison.OrdinalIgnoreCase) >= 0) kiloDeployed = true;
                    Cool(card, 24f * 30f, 600f); // let the build happen before placing another of the same
                    jogUntilHours = (float)gameHours + 30f;
                    yield break;
                }
                bool hitTaken = false, hitUnsurveyed = false;
                foreach (var t in ui)
                {
                    if (t.Text.Length >= 200) continue;
                    if (Regex.IsMatch(t.Text, @"can't|cannot|not enough|needs|too far|blocked|invalid|must|already taken|occupied|unsurveyed|survey", RegexOptions.IgnoreCase))
                        refusals.Add(Short(t.Text, 120));
                    if (Regex.IsMatch(t.Text, @"already taken|occupied|already has|overlap", RegexOptions.IgnoreCase)) hitTaken = true;
                    if (Regex.IsMatch(t.Text, @"unsurveyed|survey (this spot )?first|must be surveyed|unexplored tile", RegexOptions.IgnoreCase)) hitUnsurveyed = true;
                }
                if (hitTaken || hitUnsurveyed)
                {
                    refusedSpots.Add(p);
                    if (refusedSpots.Count > 40) refusedSpots.RemoveAt(0);
                }
                bool isSurveyCard = card.Label.IndexOf("Survey", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isSurveyCard && hitUnsurveyed && ++unsurveyedHits >= 6)
                {
                    needSurveyBeforeBuild = true;
                    Log($"  placement hit unsurveyed tiles ({unsurveyedHits}x); deferring build to survey first");
                    break;
                }
            }
            yield return MouseClick(center, MouseButton.Right);
            bool isSurveyCardEnd = card.Label.IndexOf("Survey", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!isSurveyCardEnd && refusals.Any(x => Regex.IsMatch(x, @"unsurveyed|survey (this spot )?first|must be surveyed|unexplored tile", RegexOptions.IgnoreCase)))
                needSurveyBeforeBuild = true;
            Log($"  could not place {Short(card.Label, 40)} after {tries} spots; refusals: {string.Join(" / ", refusals.Take(4))}");
            if (CardNamedIn(card, hint))
                Finding("placement_fail", $"Hint asks for '{Short(card.Label, 40)}' but {tries} map spots near the camp were refused. Messages: {string.Join(" / ", refusals.Take(3))}");
            if (refusals.Any(x => x.IndexOf("already has", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                Log($"  {Short(card.Label, 40)} is already placed (deposit already has one); not placing another");
                Cool(card, 24f * 30f, 900f);
                yield break;
            }
            Cool(card, 12);
        }

        // HGW-310 run5: card cooldowns are wiped whenever the hint text changes (survey progress lines do that), so the bot
        // re-placed an Ice Aquifer that was still building, and extra Atmosphere Processors / Mining Lasers. Remember what
        // was placed until the DO THIS step itself changes.
        readonly HashSet<string> placedForObjective = new HashSet<string>();
        string placedObjective = null;
        static string PlacedName(string label)
        {
            foreach (var part in (label ?? "").Split('|'))
            {
                string q = part.Trim();
                if (q.Length < 4 || Regex.IsMatch(q, @"^\+?\d") || Regex.IsMatch(q, @"materials|workdays?|cargo|Now", RegexOptions.IgnoreCase)) continue;
                return q.ToLowerInvariant();
            }
            return (label ?? "").ToLowerInvariant();
        }
        bool PlacedAlready(Btn c) => placedForObjective.Contains(PlacedName(c.Label));

        static int CargoLeft(string label)
        {
            var m = Regex.Match(label ?? "", @"Ship cargo \((\d+) left\)");
            return m.Success ? int.Parse(m.Groups[1].Value) : -1;
        }

        static IEnumerable<Vector2> Spiral(Vector2 c, float step, int n)
        {
            yield return c;
            int k = 1;
            while (k < n)
            {
                for (int ring = 1; k < n; ring++)
                {
                    int pts = ring * 6;
                    for (int i = 0; i < pts && k < n; i++, k++)
                    {
                        float a = i * Mathf.PI * 2f / pts;
                        yield return c + new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.6f) * step * ring;
                    }
                }
            }
        }


        // ── Connect Power (right-click a building, choose Connect Power, pick the source, Confirm) ──
        int connectTries;
        IEnumerator ConnectPowerStep(List<Btn> buttons)
        {
            var menu = buttons.FirstOrDefault(b => b.Label.IndexOf("Connect Power", StringComparison.OrdinalIgnoreCase) >= 0 && b.Label.Length < 60);
            if (menu.Sel != null) return ClickButton(menu, "context menu: Connect Power");
            var confirm = buttons.FirstOrDefault(b => LabelIs(b.Label, "Confirm") || b.Label.Trim().StartsWith("Confirm", StringComparison.OrdinalIgnoreCase));
            if (confirm.Sel != null) return ClickButton(confirm, "confirm the power route");
            var all = SeeTexts(true);
            string allt = string.Join(" || ", all.Where(t => !t.World).Select(t => t.Text));
            // The ship battery is empty and no Kilopower is out: deploy it from cargo first, as the banner says.
            if (Regex.IsMatch(allt, "[Dd]eploy the Kilopower") && !all.Any(t => t.World && t.Text.IndexOf("KILOPOWER", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                var kilo = buttons.FirstOrDefault(b => b.Label.IndexOf("Kilopower", StringComparison.OrdinalIgnoreCase) >= 0 && b.Pos.y < Screen.height * 0.35f);
                if (kilo.Sel != null && !CoolingDown(kilo)) return PlayCard(kilo, "power step: deploy the Kilopower Unit");
            }
            // Pick a power source if the menu asks for one.
            var src = buttons.FirstOrDefault(b => b.Label.IndexOf("Kilopower", StringComparison.OrdinalIgnoreCase) >= 0 && b.Pos.y >= Screen.height * 0.2f && b.Pos.y < Screen.height * 0.8f && b.Label.Length < 80);
            if (src.Sel != null && buttons.Any(b => b.Label.IndexOf("Connect Power", StringComparison.OrdinalIgnoreCase) >= 0 || b.Label.IndexOf("source", StringComparison.OrdinalIgnoreCase) >= 0))
                return ClickButton(src, "pick the Kilopower as power source");
            return ConnectRightClick(all);
        }

        IEnumerator ConnectRightClick(List<Txt> all)
        {
            connectTries++;
            string[] wanted = { "ATMOSPHERE PROCESSOR", "STARSHIP" };
            foreach (var w in wanted)
            {
                var lab = all.Where(t => t.World && t.Text.ToUpperInvariant().Contains(w) && TopHit(t.Pos) == null)
                    .OrderBy(t => (t.Pos - new Vector2(Screen.width * 0.5f, Screen.height * 0.5f)).sqrMagnitude).FirstOrDefault();
                if (lab.Text == null) continue;
                // Right-click on the building itself, a little below its name label.
                var p = lab.Pos + new Vector2(0f, -40f);
                if (TopHit(p) != null) p = lab.Pos;
                Log($"  connect power: right-click {w} at {p}");
                yield return MouseClick(p, MouseButton.Right);
                yield return new WaitForSecondsRealtime(0.8f);
                var bs = SeeButtons();
                Log("  after right-click, buttons: " + Short(string.Join(" ; ", bs.Select(b => "[" + b.Label + "]")), 400));
                if (bs.Any(b => b.Label.IndexOf("Connect Power", StringComparison.OrdinalIgnoreCase) >= 0)) yield break;
            }
            if (connectTries % 2 == 0)
            {
                var rot = SeeButtons().FirstOrDefault(b => Regex.IsMatch(b.Label.Trim(), @"^E\s*>$"));
                if (rot.Sel != null) yield return ClickButton(rot, "turn camera to find the building to connect");
            }
            yield return new WaitForSecondsRealtime(1f);
        }

        // ── progress / stuck detection ─────────────────────────────────────────

        void TrackProgress(string allText)
        {
            string resNoTime = Regex.Replace(hudRes, @"\d+ days left", "");
            string sig = hint + "#" + objective;
            var sm = Regex.Match(objective ?? "", @"Step \d+|TERRAFORMING|PROLOGUE COMPLETE");
            string stepKey = sm.Success ? sm.Value : Regex.Replace(objective ?? "", @"\d+", "#");
            if (placedObjective != null && stepKey != placedObjective) placedForObjective.Clear();
            placedObjective = stepKey;
            if (!string.IsNullOrEmpty(objective) && objective != farthest)
            {
                farthest = objective;
                Log("OBJECTIVE: " + Short(objective, 160));
                Shot("objective");
            }
            if (sig != lastSig)
            {
                lastSig = sig;
                cardCooldown.Clear(); cardCooldownReal.Clear(); handPages = 0;
                sigSinceHours = gameHours;
                if (stuckLevel > 0) Log("progress resumed");
                stuckLevel = 0;
                return;
            }
            double idle = gameHours - sigSinceHours;
            double sd = mcp.stuck_days > 0 ? mcp.stuck_days : 5;
            int level = idle > 24 * Math.Max(42, sd * 8.4) ? 3 : idle > 24 * Math.Max(14, sd * 2.8) ? 2 : idle > 24 * sd ? 1 : 0;
            if (level > stuckLevel)
            {
                stuckLevel = level;
                Finding(level == 3 ? "softlock" : "stuck", $"No hint/objective change for {idle / 24:0.#} game days. Hint: {Short(hint, 160)}");
                // No timer stop (Brian 2026-12-23): a softlock is reported, and the run goes on so MCP live controls can help.
                if (level == 3) Log("softlock reported; run continues (no timer stop)");
            }
        }

        void InitPartStop()
        {
            stopPart = (System.Environment.GetEnvironmentVariable("TT_BLIND_PLAYTEST_STOP_PART")
                ?? System.Environment.GetEnvironmentVariable("HGW_BLIND_STOP_PART") ?? "").Trim().ToLowerInvariant();
            string sd = System.Environment.GetEnvironmentVariable("TT_BLIND_PLAYTEST_STOP_DAY")
                ?? System.Environment.GetEnvironmentVariable("HGW_BLIND_STOP_DAY") ?? "";
            if (int.TryParse(sd.Trim(), out int parsedDay) && parsedDay > 0) stopDay = parsedDay;
            if (stopPart.StartsWith("day:") && int.TryParse(stopPart.Substring(4), out int pDay) && pDay > 0)
            {
                stopDay = pDay;
                stopPart = "";
            }
        }

        void CheckPartStop()
        {
            if (ended || partStopTriggered) return;
            var col = MainGameController.Instance?.Colony;
            if (col == null || string.IsNullOrEmpty(hudTime)) return;
            string activePart = !string.IsNullOrEmpty(mcp?.stop_part) ? mcp.stop_part.Trim().ToLowerInvariant() : stopPart;
            int activeDay = (mcp != null && mcp.stop_day > 0) ? mcp.stop_day : stopDay;
            if (string.IsNullOrEmpty(activePart) && activeDay <= 0) return;

            double curDay = Math.Max(gameHours / 24.0, col.Week * 7.0);
            bool hit = false;
            string reason = "";

            if (activeDay > 0 && curDay >= activeDay)
            {
                hit = true;
                reason = $"part stop: day {activeDay} reached (day {curDay:0.#}, era {col.CurrentEra})";
            }
            else if (!string.IsNullOrEmpty(activePart))
            {
                switch (activePart)
                {
                    case "prologue":
                    case "part1":
                        if (col.TerraformChapterActive)
                        {
                            hit = true;
                            reason = $"part stop: prologue complete (day {curDay:0.#}, TerraformChapterActive=true)";
                        }
                        break;
                    case "early":
                    case "part2":
                    case "industrial":
                        if (col.TerraformChapterActive && (col.CurrentEra >= MarsEra.IndustrialOutposts || curDay >= 84.0))
                        {
                            hit = true;
                            reason = $"part stop: early colony complete (day {curDay:0.#}, era {col.CurrentEra})";
                        }
                        break;
                    case "mid":
                    case "part3":
                    case "atmospheric":
                        if (col.TerraformChapterActive && (col.CurrentEra >= MarsEra.AtmosphericDawn || curDay >= 134.0))
                        {
                            hit = true;
                            reason = $"part stop: mid colony complete (day {curDay:0.#}, era {col.CurrentEra})";
                        }
                        break;
                    case "late":
                    case "part4":
                    case "green":
                        if (col.TerraformChapterActive && (col.CurrentEra >= MarsEra.GreenFrontier || curDay >= 536.0))
                        {
                            hit = true;
                            reason = $"part stop: late terraforming complete (day {curDay:0.#}, era {col.CurrentEra})";
                        }
                        break;
                    case "victory":
                    case "part5":
                    case "living":
                    case "living_planet":
                        if (col.LivingPlanetWon)
                        {
                            hit = true;
                            reason = $"part stop: living planet victory (day {curDay:0.#}, year {col.Year})";
                        }
                        break;
                    default:
                        if (activePart.StartsWith("era:") && int.TryParse(activePart.Substring(4), out int eraNum))
                        {
                            if ((int)col.CurrentEra >= eraNum)
                            {
                                hit = true;
                                reason = $"part stop: era {col.CurrentEra} reached (day {curDay:0.#})";
                            }
                        }
                        else if (activePart.StartsWith("milestone:") && int.TryParse(activePart.Substring(10), out int msNum))
                        {
                            if (col.TerraformChapterActive && col.TerraformMilestone >= msNum)
                            {
                                hit = true;
                                reason = $"part stop: terraform milestone {col.TerraformMilestone} reached (day {curDay:0.#})";
                            }
                        }
                        break;
                }
            }

            if (!hit) return;
            partStopTriggered = true;
            string tag = "part_done_" + Regex.Replace(string.IsNullOrEmpty(activePart) ? ("day" + activeDay) : activePart, "[^a-zA-Z0-9_-]+", "_");
            Shot(tag);
            try { MainGameSaveSlots.SaveNow(reason); Log("Saved checkpoint slot after " + reason); }
            catch (Exception e) { Log("Checkpoint save warning: " + e.Message); }
            Finish(reason);
        }

        void Finish(string why)
        {
            if (ended) return;
            ended = true;
            Log("FINISH: " + why);
            Shot("finish");
            FlushErrors();
            var sb = new StringBuilder();
            sb.AppendLine($"finish={why}");
            sb.AppendLine($"real_minutes={(Time.realtimeSinceStartup - startReal) / 60f:0.0}");
            sb.AppendLine($"hud_time={hudTime}");
            sb.AppendLine($"objective={Short(objective, 200)}");
            sb.AppendLine($"hint={Short(hint, 200)}");
            sb.AppendLine($"actions={actions} findings={findings.Count}");
            sb.AppendLine($"playhead_drags={playheadDrags} ok={playheadOk} game_minutes_skipped={playheadGameMinutes:0}");
            foreach (var kv in errorSeen) sb.AppendLine($"error x{kv.Value}: {kv.Key}");
            File.WriteAllText(Path.Combine(outDir, "summary.txt"), sb.ToString());
            Status = "finished: " + why;
            Finished = true;
            Cleanup();
        }
    }
}
#endif
