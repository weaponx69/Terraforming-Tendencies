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

        static readonly string[] ControlLabels =
        { "II", "1x", "10x", "100x", "1000x", "10,000x", "100,000x", "< Q", "E >", "Hide UI", "Show UI", "Less", "More", "Menu (Esc)", "Details", "Help (H)" };
        static readonly string[] AcceptWords =
        { "done", "continue", "ok", "okay", "got it", "close", "dismiss", "confirm", "understood", "start", "begin", "accept",
          "launch", "proceed", "resume", "land", "skip", "next" };
        static readonly string[] AvoidWords =
        { "quit", "restart", "delete", "main menu", "abandon", "cancel contract", "exit", "load", "save", "settings",
          "options", "credits", "demolish", "hide ui", "sector", "less", "more", "back", "cancel" };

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
            Log($"bot start screen={Screen.width}x{Screen.height}");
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

        void SendMouse(MouseState st)
        {
            if (vm == null) return;
            vm.MakeCurrent();
            if (inputPath == 2) InputState.Change(vm, st);
            else InputSystem.QueueStateEvent(vm, st);
        }

        IEnumerator MouseTo(Vector2 p)
        {
            SendMouse(new MouseState { position = p });
            yield return null;
            yield return null;
            if (inputPath == 0)
            {
                bool ok = (vm.position.ReadValue() - p).sqrMagnitude < 1f;
                inputPath = ok ? 1 : 2;
                if (!ok) { InputState.Change(vm, new MouseState { position = p }); yield return null; }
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
            SendMouse(new MouseState { position = p }.WithButton(button, true));
            yield return null;
            bool pressedSeen = button == MouseButton.Left ? vm.leftButton.isPressed : vm.rightButton.isPressed;
            yield return null;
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
        IEnumerator HoldTimeline(Vector2 ph, List<Btn> buttons, bool walking)
        {
            actions++; playheadDrags++;
            string want = walking ? "1000x" : (prologueDoneLogged ? "100,000x" : "10,000x");
            var sp = buttons.FirstOrDefault(b => LabelIs(b.Label, want));
            if (sp.Sel != null && lastHoldSpeed != want) { yield return ClickButton(sp, "hold speed " + want); lastHoldSpeed = want; }
            var barGo = TopHit(ph);
            if (barGo == null) { holdFails++; yield break; }
            // Rightmost point of the same bar = near the end of the shown span (a player holds far right to run far).
            Vector2 at = new Vector2(ph.x + 40f, ph.y);
            for (float x = Screen.width * 0.97f; x > ph.x + 20f; x -= 8f)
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
        string lastHoldSpeed = ""; bool jogStuckLogged, prologueDoneLogged; int shipBayClicks; float mapNextOpen, mapStayUntil; string stickyHint = ""; public static bool PreferContinue; float handPagesResetAt;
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
                    var pm = Regex.Match(plain, @"^(STEP \d+|TERRAFORMING|PROLOGUE COMPLETE|CONTRACT CANCELLED)\s+(.+)$", RegexOptions.Singleline);
                    if (pm.Success && t.Rect.yMax < Screen.height * 0.6f)
                    {
                        hint = "DO THIS: " + pm.Groups[2].Value.Trim();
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

        bool IsControl(Btn b) => ControlLabels.Any(c => LabelIs(b.Label, c)) || b.Label.StartsWith("Sector");

        // ── main loop ───────────────────────────────────────────────────────────

        float jogUntilHours;
        float idleSince; bool slotPickTried, hiddenMarkFound; int handPages;
        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(1f);
            while (!ended)
            {
                if (Time.realtimeSinceStartup - startReal > maxRealSeconds) { Finish("real-time cap reached"); yield break; }
                FlushErrors();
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

        IEnumerator Decide()
        {
            var ui = SeeTexts(false);
            ReadHud(ui);
            var buttons = SeeButtons();
            string allText = string.Join(" || ", ui.Select(t => t.Text));

            // Prologue complete is not the end (Brian t654u): a player presses Keep Playing and goes on to terraform.
            var keep = buttons.FirstOrDefault(b => LabelIs(b.Label, "Keep Playing"));
            if (keep.Sel != null && allText.IndexOf("A LIVING PLANET", StringComparison.OrdinalIgnoreCase) < 0)
            {
                if (!prologueDoneLogged) { prologueDoneLogged = true; Finding("milestone", "PROLOGUE COMPLETE shown at " + Short(hudTime, 60) + " - pressing Keep Playing."); Shot("prologue_complete"); }
                return ClickButton(keep, "prologue complete -> keep playing");
            }
            // Planet Map: the terraforming chapter's projects live there ("Build a Greenhouse-gas factory ... (Planet Map)").
            bool mapOpen = buttons.Any(b => LabelIs(b.Label, "Close map"));
            if (mapOpen)
            {
                string want = Regex.Replace(string.IsNullOrEmpty(hint) ? stickyHint : hint, @"\(Then:.*$", "");
                foreach (var pb in buttons)
                {
                    string head = Regex.Split(Regex.Replace(pb.Label, "<[^>]+>", ""), @"\s[—\-–(|:]\s?|\n|\|")[0].Trim();
                    if (head.Length < 5 || LabelIs(head, "Close map") || LabelIs(head, "How to win")) continue;
                    if (want.IndexOf(head, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    string key = "map:" + head;
                    if (cardCooldownReal.TryGetValue(key, out float until) && Time.realtimeSinceStartup < until) continue;
                    cardCooldownReal[key] = Time.realtimeSinceStartup + 90f;
                    Log($"  planet map: hint names '{head}' - pressing [{Short(pb.Label, 90)}]");
                    return ClickButton(pb, "planet map project");
                }
                var close = buttons.FirstOrDefault(b => LabelIs(b.Label, "Close map"));
                if (close.Sel != null && !(mapStayUntil > Time.realtimeSinceStartup)) return ClickButton(close, "done with the planet map");
            }
            else if ((hint ?? "").IndexOf("Planet Map", StringComparison.OrdinalIgnoreCase) >= 0 && Time.realtimeSinceStartup > mapNextOpen)
            {
                var open = buttons.FirstOrDefault(b => LabelIs(b.Label, "Planet Map"));
                if (open.Sel != null) { mapNextOpen = Time.realtimeSinceStartup + 60f; mapStayUntil = Time.realtimeSinceStartup + 4f; return ClickButton(open, "hint points at the Planet Map"); }
            }
            // Inside the starship: do what its prompt says (click the glowing bay), else leave with EXIT (Esc).
            if (ui.Any(t => !t.World && t.Text.Trim() == "INSIDE THE STARSHIP"))
            {
                var prompt = ui.FirstOrDefault(t => !t.World && t.Text.Contains("click the glowing bay")).Text ?? "";
                var bay = ui.Where(t => t.World && t.Text.TrimStart().StartsWith("+")).OrderBy(t => t.Pos.x).ToList();
                if (prompt.Length > 0 && bay.Count > 0 && shipBayClicks < 2)
                {
                    shipBayClicks++;
                    Log($"  ship view: prompt '{Short(prompt, 70)}' - clicking bay label '{Short(bay[0].Text, 30)}'");
                    return ClickAt(bay[0].Pos, "glowing bay");
                }
                var exit = buttons.FirstOrDefault(b => b.Label.Trim().StartsWith("EXIT"));
                if (exit.Sel != null) { shipBayClicks = 0; return ClickButton(exit, "leave the starship view"); }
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

            // 2) Dialogs / briefings: accept-type buttons that are not hand cards or controls.
            foreach (var w in AcceptWords)
            {
                var b = buttons.FirstOrDefault(x => !IsControl(x) && x.Label.Length <= 40 && HasWord(x.Label, w)
                    && (x.Pos.y > Screen.height * 0.13f || LabelIs(x.Label, "Done")) /* bottom timeline marks are not dialogs */
                    && !AvoidWords.Any(a => x.Label.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0));
                if (b.Sel != null && !Spammed(b.Label)) return ClickButton(b, "dialog");
            }

            // 3) Follow the hint: play the card it names.
            // If the lead of DO THIS is a blocker ("No volunteers ... Build a Solar Greenhouse (Then: ... Survey Team)"),
            // do not play the Survey Team named only in the "(Then: ...)" clause.
            string hintLead = hint ?? "";
            int thenAt = hintLead.IndexOf("(Then:", StringComparison.OrdinalIgnoreCase);
            if (thenAt >= 0) hintLead = hintLead.Substring(0, thenAt);
            bool surveyBlocked = Regex.IsMatch(hintLead, @"No volunteers|hungry|needs \d+ rations|thirsty|too tired|morale is under", RegexOptions.IgnoreCase);

            var cards = buttons.Where(b => !IsControl(b) && b.Pos.y < Screen.height * 0.35f && b.Label.Length > 2
                && !AvoidWords.Any(a => HasWord(b.Label, a))).ToList();
            if (!string.IsNullOrEmpty(hintLead))
            {
                // A card the hint says "is building" is already placed: don't place another one.
                string building = string.Join(" ", Regex.Matches(hintLead, @"([A-Z][A-Za-z\-]+(?: [A-Z][A-Za-z\-]+){0,3}) (?:is|are) (?:building|being built|under construction)")
                    .Cast<Match>().Select(m => m.Groups[1].Value));
                // Several cards named: play the one the hint names first ("Build X ... The Y card is for later").
                foreach (var c in cards.Select(c => (c, at: CardNameAt(c, hintLead))).Where(x => x.at >= 0).OrderBy(x => x.at).Select(x => x.c))
                {
                    if (surveyBlocked && c.Label.IndexOf("Survey", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (building.Length > 0 && CardNamedIn(c, building)) continue;
                    if (!CoolingDown(c)) return PlayCard(c, surveyBlocked ? "blocker names it" : "hint names it");
                }
            }

            // 3b) Follow other on-screen advice ("No volunteers ... Build a Solar Greenhouse"), paging the hand if needed.
            var advice = ui.Where(t => !t.World).SelectMany(t => Regex.Matches(t.Text,
                    @"(?:Build|build|play|Play|Place|place) (?:a |an |the |another )?([A-Z][A-Za-z\-]+(?: [A-Z][A-Za-z\-]+){0,3})")
                .Cast<Match>().Select(m => m.Groups[1].Value)).Where(n => n.Length > 3).Distinct().ToList();
            foreach (var name in advice)
            {
                var c = cards.FirstOrDefault(x => x.Label.Contains("|") && x.Pos.y > Screen.height * 0.07f
                    && x.Label.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 && !CoolingDown(x));
                if (c.Sel != null) return PlayCard(c, "screen advice: " + name);
            }
            // Page forward only. Clicking "<< back" when "more >>" is gone just flips the hand back and forth.
            if (Time.realtimeSinceStartup > handPagesResetAt) { handPages = 0; handPagesResetAt = Time.realtimeSinceStartup + 90f; }
            if (advice.Count > 0 && handPages < 3)
            {
                var more = buttons.FirstOrDefault(b => Regex.IsMatch(b.Label, @"more\s*>>", RegexOptions.IgnoreCase));
                if (more.Sel != null) { handPages++; return ClickButton(more, "page the hand looking for: " + string.Join(", ", advice.Take(3))); }
            }

            // 4) Clock: if paused and nothing asked, run it fast.
            // The clock now idles at 1x (real time) instead of PAUSED; to a player both mean "nothing is moving fast".
            bool paused = hudTime.Contains("PAUSED") || Regex.IsMatch(hudTime, @"^\s*1x\b");
            if (paused)
            {
                bool walking = ui.Any(t => Regex.IsMatch(t.Text, @"en route|heading out|walking to", RegexOptions.IgnoreCase));
                if (walking && !walkJogLogged) { walkJogLogged = true; Log("  crews walking: holding 1000x instead of dragging the playhead"); }
                if (gameHours < jogUntilHours && !walking) walking = true; // a crew just set out: let it walk (jumps don't move walkers)
                if (holdFails < 3 && FindPlayhead(ui, out var ph)) return HoldTimeline(ph, buttons, walking);
                var fast = buttons.FirstOrDefault(b => LabelIs(b.Label, "1000x"));
                if (fast.Sel != null) return HoldButton(fast, 15f, "run the clock");
            }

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

        static readonly HashSet<string> NotNames = new(StringComparer.OrdinalIgnoreCase)
        { "now", "storm", "proof", "power", "workdays", "workday" };

        int CardNameAt(Btn c, string text)
        {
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
        static string CardKey(Btn c) => Regex.Replace(c.Label, @"\|\s*(Need \d+ have \d+|\d+ materials|\d+ workdays?)\s*", "|").Trim();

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
                yield break;
            }

            // Survey-style: the screen asks for a yellow ? / trail.
            string screenText = string.Join(" || ", ui.Where(t => !t.World).Select(t => t.Text));
            if (card.Label.IndexOf("Survey", StringComparison.OrdinalIgnoreCase) >= 0 && Regex.IsMatch(screenText, @"yellow \?|trail|paint", RegexOptions.IgnoreCase))
            {
                yield return DoSurvey(card);
                yield break;
            }

            // Building-style: find a spot on the map by trying it like a player would.
            yield return PlaceSomewhere(card, beforeMats, beforeCards);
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

        IEnumerator PlaceSomewhere(Btn card, int beforeMats, string beforeCards)
        {
            var center = new Vector2(Screen.width * 0.5f, Screen.height * 0.48f);
            int tries = 0;
            var refusals = new HashSet<string>();
            var placedBefore = new HashSet<string>(SeeTexts(false).Where(t => Regex.IsMatch(t.Text, @"\bplaced\b", RegexOptions.IgnoreCase)).Select(t => t.Text));
            string key = CardKey(card);
            foreach (var p in Spiral(center, 70f, 60))
            {
                if (TopHit(p) != null) continue; // over UI
                if (tries++ >= 30) break;
                yield return MouseTo(p);
                yield return new WaitForSecondsRealtime(0.15f);
                yield return MouseClick(p);
                yield return new WaitForSecondsRealtime(0.45f);
                var ui = SeeTexts(false);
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
                if ((beforeMats >= 0 && mats >= 0 && mats < beforeMats) || placedMsg || cardLeft)
                {
                    Log($"  placed after {tries} tries at {p} (materials {beforeMats}->{mats})");
                    Cool(card, 24f * 30f, 600f); // let the build happen before placing another of the same
                    jogUntilHours = (float)gameHours + 30f;
                    yield break;
                }
                foreach (var t in ui)
                    if (Regex.IsMatch(t.Text, @"can't|cannot|not enough|needs|too far|blocked|invalid|must", RegexOptions.IgnoreCase) && t.Text.Length < 200)
                        refusals.Add(Short(t.Text, 120));
            }
            yield return MouseClick(center, MouseButton.Right);
            Log($"  could not place {Short(card.Label, 40)} after {tries} spots; refusals: {string.Join(" / ", refusals.Take(4))}");
            if (CardNamedIn(card, hint))
                Finding("placement_fail", $"Hint asks for '{Short(card.Label, 40)}' but {tries} map spots near the camp were refused. Messages: {string.Join(" / ", refusals.Take(3))}");
            Cool(card, 12);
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

        // ── progress / stuck detection ─────────────────────────────────────────

        void TrackProgress(string allText)
        {
            string resNoTime = Regex.Replace(hudRes, @"\d+ days left", "");
            string sig = hint + "#" + objective;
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
            int level = idle > 24 * 42 ? 3 : idle > 24 * 14 ? 2 : idle > 24 * 5 ? 1 : 0;
            if (level > stuckLevel)
            {
                stuckLevel = level;
                Finding(level == 3 ? "softlock" : "stuck", $"No hint/objective change for {idle / 24:0.#} game days. Hint: {Short(hint, 160)}");
                if (level == 3) Finish("softlock: no progress for 42 game days");
            }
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
