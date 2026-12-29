using System.Collections;
using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Survey Team job: after paint + ✓, colony days tick on the time-lapse clock while
    /// drones/crew walk the painted path <b>forward only</b> (no ping-pong), revealing as they go.
    /// Spec: docs/specs/2026-11-19-prologue-survey-team-design.md
    /// </summary>
    public class MainGameSurveyMission : MonoBehaviour
    {
        public static MainGameSurveyMission Instance { get; private set; }

        /// <summary>Paint cap per Survey Team card (design: docs/specs/2026-11-19-prologue-survey-team-design.md).</summary>
        public const int DefaultTileBudget = 5;
        public const int DefaultDays = 3;

        /// <summary>Max new path tiles revealed per frame while the clock runs (timescale-safe).</summary>
        public const int MaxRevealTilesPerFrame = 4;

        // ── PK item 31 option A (APPROVED Brian t75s433, 2026-12-05): the team walks the trail on foot at the
        // colonist walk speed, scans each trail tile for ScanSeconds, and walks home.
        // PK item 36 (Brian t116u-t118u): the walk is REAL time at ~1 m/s (2x/4x scale it) and costs no colony days, because the
        // PK item 37 (t122u): the clock no longer holds for walks; the team walks and scans in work hours only.
        // A tile, its deposits and ghosts (and ice within HarvestRange) are found only when that scan ends. ──

        /// <summary>Scaled seconds a surveyor stands and scans at each trail tile (the scanner sweep).</summary>
        /// <summary>
        /// Brian t465u (2026-12-11): the team walks straight out at normal speed, scans for ice at the destination for about
        /// an hour of work time, and walks straight back. Walking past a tile on the way scans nothing.
        /// </summary>
        public const float ScanHours = 1f;
        public const float ScanSeconds = ScanHours * MainGameWorkday.SecondsPerWorkHour;
        /// <summary>Side-by-side spacing of the two surveyors (game units, either side of the trail line).</summary>
        public const float SurveyorLaneOffset = 0.22f;
        /// <summary>Walk speed: ~1 m/s in real time (PK item 36), game units per scaled second.</summary>
        public const float WalkSpeed = MainGameColonistDots.VisualWalkSpeed;

        /// <summary>Scaled seconds in one shift = one workday of 8 work hours (PK item 37); DaysRequired/DaysElapsed count these.</summary>
        public static float SecondsPerColonyDay => MainGameTimeLapse.SecondsPerShiftNormal;

        /// <summary>
        /// Set by an automatic week roll (the week bar filling, a day step): time really passed, so the survey keeps
        /// walking. A direct End Week (diagnostics, the hidden End Shift button) still finishes the survey at once.
        /// </summary>
        public static bool AutoWeekRoll;

        public enum FootPhase { WalkingOut, Scanning, WalkingHome, Home }

        /// <summary>Walk-around hook: fills <c>via</c> with detour waypoints so the straight line a to b never passes under the Starship hull.</summary>
        public delegate void RouteFn(Vector3 a, Vector3 b, List<Vector3> via);

        /// <summary>Walking-point hook (2026-12-16): <c>p</c> moved out from under the Starship (hull, flaps, lift tower) toward <c>toward</c>; unchanged when clear.</summary>
        public delegate Vector3 ClearFn(Vector3 p, Vector3 toward);

        /// <summary>Seconds the second surveyor steps out of the airlock behind the first (Brian t495u).</summary>
        public const float SurveyorExitStagger = 2.2f;

        /// <summary>The on-foot timeline: door → each trail tile (walk, then scan) → door. Seconds are colony-clock (scaled) seconds.</summary>
        public sealed class FootPlan
        {
            public Vector3 Door;
            public readonly List<Vector3> Trail = new();
            public readonly List<float> ArriveAt = new();
            public readonly List<float> ScanEndAt = new();
            /// <summary>Walk to Trail[i]: the previous spot, any hull-clearance waypoints, then the tile (never under the hull).</summary>
            public readonly List<Vector3[]> Legs = new();
            public readonly List<float> LegLen = new();
            /// <summary>The walk home: last tile, any hull-clearance waypoints, the door.</summary>
            public Vector3[] HomeLeg = System.Array.Empty<Vector3>();
            public float HomeLen;
            public float HomeAt;
            public RouteFn Router;
            public ClearFn Clear;
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        static readonly List<Vector3> viaScratch = new();

        /// <summary>[a, hull-clearance waypoints…, b].</summary>
        static Vector3[] MakeRoute(Vector3 a, Vector3 b, RouteFn router, ClearFn clear = null)
        {
            if (clear != null)
            {
                // 2026-12-16: never start or end a leg under the ship; step out to the side the leg is heading for.
                Vector3 ca = clear(a, b);
                Vector3 cb = clear(b, ca);
                if (Flat(ca, a) > 1e-4f) ca = clear(a, cb);
                a = ca;
                b = cb;
            }
            viaScratch.Clear();
            if (router != null) router(a, b, viaScratch);
            var r = new Vector3[viaScratch.Count + 2];
            r[0] = a;
            for (int i = 0; i < viaScratch.Count; i++) r[i + 1] = viaScratch[i];
            r[r.Length - 1] = b;
            viaScratch.Clear();
            return r;
        }

        static float RouteLen(Vector3[] r)
        {
            float len = 0f;
            for (int i = 0; i + 1 < r.Length; i++) len += Flat(r[i], r[i + 1]);
            return len;
        }

        /// <summary>Last heading of a route (the approach into its end).</summary>
        static Vector3 LastDir(Vector3[] r)
        {
            for (int i = r.Length - 1; i > 0; i--)
                if (Flat(r[i - 1], r[i]) > 1e-4f) return r[i] - r[i - 1];
            return Vector3.forward;
        }

        /// <summary>The point <paramref name="dist"/> (flat game units) along the route, and the heading there.</summary>
        static Vector3 PointAlongRoute(Vector3[] r, float dist, out Vector3 dir)
        {
            dir = Vector3.forward;
            if (r == null || r.Length == 0) return Vector3.zero;
            if (r.Length == 1) return r[0];
            float rem = Mathf.Max(0f, dist);
            for (int i = 0; i + 1 < r.Length; i++)
            {
                float seg = Flat(r[i], r[i + 1]);
                if (seg > 1e-5f) dir = r[i + 1] - r[i];
                if (rem <= seg || i == r.Length - 2)
                {
                    float u = seg > 1e-5f ? Mathf.Clamp01(rem / seg) : 1f;
                    return Vector3.Lerp(r[i], r[i + 1], u);
                }
                rem -= seg;
            }
            return r[r.Length - 1];
        }

        /// <summary>How close (world units, a bit over one hex step of 4.3) the walk must pass a trail tile for it to count as reached when the team skips its centre.</summary>
        public const float PassByReach = 5.0f;

        /// <summary>The part of <paramref name="r"/> between flat distances <paramref name="s0"/> and <paramref name="s1"/> along it.</summary>
        static Vector3[] SubRoute(Vector3[] r, float s0, float s1)
        {
            var o = new List<Vector3> { PointAlongRoute(r, s0, out _) };
            float cum = 0f;
            for (int k = 0; k + 1 < r.Length; k++)
            {
                cum += Flat(r[k], r[k + 1]);
                if (cum > s0 + 1e-4f && cum < s1 - 1e-4f) o.Add(r[k + 1]);
            }
            o.Add(PointAlongRoute(r, s1, out _));
            return o.ToArray();
        }

        /// <summary>
        /// Shortest walk (Brian 2026-12-15): when the Starship hull forces a detour to reach trail tile <paramref name="i"/> (a hex beside the
        /// ship on the far side) and the tiles after it are reached sooner by going round the hull straight on, the team takes that
        /// shorter route and counts each skipped tile as reached where the route passes it, instead of rounding the hull to the
        /// tile centre and doubling back along the ship. Returns how many tiles after <paramref name="i"/> the one walk covers
        /// (0 = keep the old walk to the tile centre; also when no tile is passed within <see cref="PassByReach"/>).
        /// <paramref name="pieces"/> / <paramref name="ends"/> get one leg and one reached point per tile i..i+n.
        /// </summary>
        static int TryPassBy(Vector3 at, Vector3[] visitLeg, IList<Vector3> trail, int i, RouteFn router, List<Vector3[]> pieces, List<Vector3> ends, ClearFn clear = null)
        {
            if (router == null || visitLeg.Length <= 2 || i + 1 >= trail.Count) return 0; // only a walk that has to go round the hull
            for (int j = trail.Count - 1; j > i; j--)
            {
                var alt = MakeRoute(at, trail[j], router, clear);
                float visit = RouteLen(visitLeg);
                for (int k = i; k < j; k++) visit += RouteLen(MakeRoute(trail[k], trail[k + 1], router, clear));
                if (RouteLen(alt) + 0.5f >= visit) continue;
                var arcs = new List<float>();
                bool ok = true;
                float prevArc = 0f;
                for (int k = i; k < j && ok; k++)
                {
                    float best = float.MaxValue, bestArc = 0f, cum = 0f;
                    for (int s = 0; s + 1 < alt.Length; s++)
                    {
                        Vector3 a = alt[s], ab = alt[s + 1] - alt[s];
                        ab.y = 0f;
                        float l2 = ab.sqrMagnitude, sl = Mathf.Sqrt(l2);
                        float u = l2 > 1e-8f ? Mathf.Clamp01(Vector3.Dot(new Vector3(trail[k].x - a.x, 0f, trail[k].z - a.z), ab) / l2) : 0f;
                        float d = Flat(Vector3.Lerp(a, alt[s + 1], u), trail[k]);
                        if (d < best) { best = d; bestArc = cum + u * sl; }
                        cum += sl;
                    }
                    if (best > PassByReach || bestArc < prevArc - 1e-3f) ok = false;
                    arcs.Add(bestArc);
                    prevArc = bestArc;
                }
                if (!ok) continue;
                float total = RouteLen(alt), from = 0f;
                pieces.Clear();
                ends.Clear();
                for (int k = 0; k <= j - i; k++)
                {
                    float to = k < j - i ? arcs[k] : total;
                    pieces.Add(SubRoute(alt, from, to));
                    ends.Add(k < j - i ? PointAlongRoute(alt, to, out _) : trail[j]);
                    from = to;
                }
                return j - i;
            }
            return 0;
        }

        public static FootPlan BuildFootPlan(Vector3 door, IList<Vector3> trail, float walkSpeed, float scanSeconds, RouteFn router = null, ClearFn clear = null)
        {
            var p = new FootPlan { Door = door, Router = router, Clear = clear };
            float v = Mathf.Max(0.01f, walkSpeed);
            float t = 0f;
            Vector3 at = door;
            var pieces = new List<Vector3[]>();
            var ends = new List<Vector3>();
            if (trail != null)
            {
                int i = 0;
                while (i < trail.Count)
                {
                    var leg = MakeRoute(at, trail[i], router, clear);
                    int passed = TryPassBy(at, leg, trail, i, router, pieces, ends, clear);
                    for (int k = 0; k <= passed; k++)
                    {
                        int idx = i + k;
                        var lg = passed > 0 ? pieces[k] : leg;
                        float len = RouteLen(lg);
                        p.Legs.Add(lg);
                        p.LegLen.Add(len);
                        t += len / v;
                        p.Trail.Add(trail[idx]);
                        p.ArriveAt.Add(t);
                        if (idx == trail.Count - 1) t += Mathf.Max(0f, scanSeconds); // only the destination is scanned; the rest is walked straight through
                        p.ScanEndAt.Add(t);
                        at = passed > 0 ? ends[k] : trail[idx];
                    }
                    i += passed + 1;
                }
            }
            p.HomeLeg = MakeRoute(at, door, router, clear);
            p.HomeLen = RouteLen(p.HomeLeg);
            t += p.HomeLen / v;
            p.HomeAt = t;
            return p;
        }

        /// <summary>Trail tiles whose scan has finished by time <paramref name="t"/> (0 before the first scan ends).</summary>
        public static int ScansDoneAt(FootPlan p, float t)
        {
            if (p == null) return 0;
            int n = 0;
            while (n < p.ScanEndAt.Count && t >= p.ScanEndAt[n]) n++;
            return n;
        }

        /// <summary>Where the team is at time <paramref name="t"/>. <paramref name="tile"/> is the plan index walked to or scanned (-1 going home).</summary>
        public static FootPhase PoseAt(FootPlan p, float t, out Vector3 pos, out Vector3 dir, out int tile, out float scanT)
        {
            scanT = 0f;
            tile = -1;
            if (p == null)
            {
                pos = Vector3.zero;
                dir = Vector3.forward;
                return FootPhase.Home;
            }
            Vector3 prev = p.Door;
            float prevT = 0f;
            dir = Vector3.forward;
            for (int i = 0; i < p.Trail.Count; i++)
            {
                if (t < p.ArriveAt[i])
                {
                    float u = p.ArriveAt[i] > prevT ? Mathf.Clamp01((t - prevT) / (p.ArriveAt[i] - prevT)) : 1f;
                    pos = PointAlongRoute(p.Legs[i], u * p.LegLen[i], out dir);
                    tile = i;
                    return FootPhase.WalkingOut;
                }
                if (t < p.ScanEndAt[i])
                {
                    pos = p.Trail[i];
                    dir = LastDir(p.Legs[i]);
                    tile = i;
                    scanT = t - p.ArriveAt[i];
                    return FootPhase.Scanning;
                }
                if (Flat(prev, p.Trail[i]) > 0.001f) dir = LastDir(p.Legs[i]);
                prev = p.Trail[i];
                prevT = p.ScanEndAt[i];
            }
            if (t < p.HomeAt)
            {
                float u = p.HomeAt > prevT ? Mathf.Clamp01((t - prevT) / (p.HomeAt - prevT)) : 1f;
                pos = PointAlongRoute(p.HomeLeg, u * p.HomeLen, out dir);
                return FootPhase.WalkingHome;
            }
            pos = p.Door;
            dir = LastDir(p.HomeLeg);
            return FootPhase.Home;
        }

        /// <summary>Colony days of scanning work in a trip: the one scan at the destination (the walk costs no colony days).</summary>
        public static float EstimateTripDays() => ScanSeconds / SecondsPerColonyDay;

        /// <summary>"1 work hour" (the destination scan).</summary>
        public static string ScanHoursText =>
            Mathf.Approximately(ScanHours, 1f) ? "1 work hour" : MainGameWorkday.HoursText(ScanHours);

        /// <summary>Real seconds (at 1x) to walk a straight <paramref name="tiles"/>-hex trail out and back.</summary>
        public static float EstimateWalkSeconds(int tiles)
        {
            tiles = Mathf.Max(1, tiles);
            return MainGameWalk.SecondsForTiles(2f * tiles);
        }

        /// <summary>"about 2 min on foot there and back, plus 1 work hour of scanning at the destination".</summary>
        public static string TripSummary(int tiles) =>
            $"{MainGameWalk.DurationText(EstimateWalkSeconds(tiles))} on foot there and back, plus {ScanHoursText} of scanning at the destination"
            + EvaSuffix(tiles);

        // ── Part C (APPROVED 2026-12-11, Brian): no colony-day penalty for long trails. The EVA team carries a fixed
        // budget of suit-hours (air, water, rations); a trail that needs more than that is cut back to what they can carry. ──

        /// <summary>Suit-hours the EVA team carries this sortie (base 8; Extended Survey +25%).</summary>
        public static float EvaSuitHoursLimit(MainGameColony colony) =>
            colony?.Research != null ? colony.Research.EvaSuitHours() : MainGameData.SurveyEvaSuitHours;

        /// <summary>Suit-hours a straight <paramref name="tiles"/>-hex trail needs: walk out and back plus the scan.</summary>
        public static float EvaSuitHoursForTrip(int tiles) =>
            EstimateWalkSeconds(tiles) / MainGameTimeLapse.SecondsPerHour + ScanHours;

        /// <summary>True when the trail needs more suit-hours than the team carries (minus the safety reserve).</summary>
        public static bool ExceedsEvaLimit(int tiles, float suitHours) =>
            EvaSuitHoursForTrip(tiles) > suitHours - MainGameData.SurveyEvaReserveHours + 1e-4f;

        /// <summary>Longest trail (tiles) that fits inside <paramref name="suitHours"/> with the safety reserve kept.</summary>
        public static int MaxEvaTiles(float suitHours)
        {
            int n = 1;
            while (n < 100000 && !ExceedsEvaLimit(n + 1, suitHours)) n++;
            return n;
        }

        /// <summary>Player-facing warning for a trail over the EVA limit, or "".</summary>
        public static string EvaLimitWarning(int tiles, float suitHours)
        {
            if (!ExceedsEvaLimit(tiles, suitHours)) return "";
            return $"EVA limit: a {tiles}-hex trail needs {EvaSuitHoursForTrip(tiles):0.#} suit-hours, but the team carries {suitHours:0.#} " +
                   $"(air, water and rations, keeping {MainGameData.SurveyEvaReserveHours:0.#} h in reserve). They will turn back after {MaxEvaTiles(suitHours)} hexes.";
        }

        static string EvaSuffix(int tiles)
        {
            float cap = EvaSuitHoursLimit(MainGameController.Instance != null ? MainGameController.Instance.Colony : null);
            string warn = EvaLimitWarning(tiles, cap);
            return string.IsNullOrEmpty(warn)
                ? $" ({EvaSuitHoursForTrip(Mathf.Max(1, tiles)):0.#} of {cap:0.#} EVA suit-hours)"
                : " — " + warn;
        }

        /// <summary>Scaled seconds the plan spends scanning (the colony-day work).</summary>
        public static float ScanSecondsTotal(FootPlan p)
        {
            float t = 0f;
            for (int i = 0; i < p.Trail.Count; i++) t += p.ScanEndAt[i] - p.ArriveAt[i];
            return t;
        }

        /// <summary>Scaled seconds of scanning finished by timeline time <paramref name="t"/>.</summary>
        public static float ScanSecondsDoneAt(FootPlan p, float t)
        {
            float done = 0f;
            for (int i = 0; i < p.Trail.Count; i++)
                done += Mathf.Clamp(t - p.ArriveAt[i], 0f, p.ScanEndAt[i] - p.ArriveAt[i]);
            return done;
        }

        /// <summary>True while the team is walking (out or home) rather than scanning: the colony clock waits for them.</summary>
        public bool TeamWalking
        {
            get
            {
                if (!IsSearching || plan == null || plan.Trail.Count == 0) return false;
                var ph = CurrentPhase(out _);
                return ph == FootPhase.WalkingOut || ph == FootPhase.WalkingHome;
            }
        }

        /// <summary>"about 8 weeks" / "about 9 days".</summary>
        public static string TripLengthText(float days)
        {
            if (days < 14f) return $"about {Mathf.Max(1, Mathf.RoundToInt(days))} day{(Mathf.RoundToInt(days) == 1 ? "" : "s")}";
            return $"about {Mathf.RoundToInt(days)} days";
        }

        FootPlan plan;
        readonly List<int> planPathIndex = new();
        int scansDone;
        int stepAtStart = -1;

        public bool IsSearching { get; private set; }
        string lastCrewRefusal;
        public float DaysRequired { get; private set; }

        /// <summary>Scaled mission seconds left until the team is home (0 if idle). Used by the card timeline ETA.</summary>
        public float RemainingMissionSeconds()
        {
            if (!IsSearching) return 0f;
            if (plan != null && plan.HomeAt > 0f)
                return Mathf.Max(0f, plan.HomeAt - dayAccum);
            float need = DaysRequired * SecondsPerColonyDay;
            return Mathf.Max(0f, need - dayAccum);
        }

        /// <summary>
        /// Colony days to walk the painted path — scales with trail length; card base is time for <paramref name="budgetTiles"/> hexes.
        /// </summary>
        public static float SearchDaysForPath(int pathTileCount, int budgetTiles, int baseDays)
        {
            if (pathTileCount <= 0) return Mathf.Max(1f, baseDays);
            float scale = pathTileCount / (float)Mathf.Max(1, budgetTiles);
            return Mathf.Max(1f, baseDays * scale);
        }
        public float DaysElapsed { get; private set; }
        public int TileBudget { get; private set; } = DefaultTileBudget;

        readonly List<int> searchPath = new();
        readonly List<int> clustersClearedThisSearch = new();
        bool clusterRecordingActive;

        internal List<int> ClustersClearedBuffer => clustersClearedThisSearch;
        internal bool ClusterRecordingActive => clusterRecordingActive;
        readonly List<GameObject> team = new();
        readonly List<Vector3> waypoints = new();
        /// <summary>Next waypoint index along the painted path (0…Count-1). Never wraps backward.</summary>
        readonly List<int> pathIndex = new();
        int revealedThrough = -1;
        float dayAccum;
        GameObject teamRoot;
        readonly List<int> litVisualQueue = new(64);
        Coroutine litSpreadRoutine;
        const int LitVisualSpreadFrames = 3;
        const int LitVisualMinChunk = 8;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ensure()
        {
            if (GameDevTV.RTS.Utilities.TTFastBoot.InBootScene) return; // web fast boot: the Boot title scene runs no game helpers (replayed when MainGame loads)
            if (Object.FindAnyObjectByType<MainGameSurveyMission>() != null) return;
            var go = new GameObject("MainGameSurveyMission");
            DontDestroyOnLoad(go);
            go.AddComponent<MainGameSurveyMission>();
        }

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            ClearTeam();
        }

        /// <summary>Called when the Survey Team card is played — enter paint mode with budget.</summary>
        public void BeginFromCard(int tileBudget, int days)
        {
            TileBudget = Mathf.Max(2, tileBudget);
            if (IsSearching)
            {
                ShowHint("A survey team is already in the field — wait for them to finish.");
                return;
            }

            // Colonists decide who goes: 2 volunteers + packed rations, before the (locked) card arm.
            // On a refusal the card stays in hand and the note says why.
            var colony = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (colony != null && !colony.TryReserveSurveyTeam(Mathf.Max(1, days), out string crewWhy))
            {
                lastCrewRefusal = crewWhy;
                ShowHint(crewWhy);
                GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(colony);
                return;
            }
            lastCrewRefusal = "";
            var scan = MainGameDroneScan.Instance
                       ?? new GameObject("MainGameDroneScan").AddComponent<MainGameDroneScan>();
            scan.ArmSurveyFromCard(TileBudget, days);
            // If the nearest active '?' marker sits behind the top HUD or off-screen, gently frame it.
            var markers = MainGameIceMarkers.Instance;
            if (markers != null && markers.TryGetNearestObjectiveWorld(out Vector3 targetWorld))
            {
                Camera cam = GameDevTV.RTS.Player.PlayerInput.Instance != null ? GameDevTV.RTS.Player.PlayerInput.Instance.GameplayCamera : Camera.main;
                if (cam != null && Screen.width > 0 && Screen.height > 0)
                {
                    Vector3 sp = cam.WorldToScreenPoint(targetWorld);
                    float scale = Mathf.Pow(2f, Mathf.Lerp(Mathf.Log(Screen.width / 1920f, 2f), Mathf.Log(Screen.height / 1080f, 2f), 0.5f));
                    float topSafe = Screen.height - (GameDevTV.RTS.UI.MainGameUiLayout.BannerHeight + 92f) * scale;
                    float botSafe = (GameDevTV.RTS.UI.MainGameUiLayout.AboveCardDockY + 96f) * scale;
                    float rightSafe = Screen.width - (GameDevTV.RTS.UI.MainGameUiLayout.StatsPanelWidth + 48f) * scale;
                    bool visibleClear = sp.z > 0.5f && sp.x > 48f * scale && sp.x < rightSafe && sp.y > botSafe && sp.y < topSafe;
                    if (!visibleClear)
                        markers.FlyCameraToNearestSurveyTarget(pulseMarker: false);
                }
            }
            // The locked arm writes its own "Survey Team ready" note; put who volunteered on top of it.
            if (colony != null && !string.IsNullOrEmpty(colony.LastSurveyNote))
                GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(colony.LastSurveyNote);
            string holdWarn = colony != null ? MainGameGuidance.SurveyTeamHoldWarning(colony) : null;
            if (!string.IsNullOrEmpty(holdWarn))
                GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(holdWarn);
        }

        /// <summary>Paint confirmed — start the day timer + team animation.</summary>
        public bool StartSearch(List<int> path, int days)
        {
            if (IsSearching || path == null || path.Count == 0) return false;

            // Part C: the team only goes as far as its suit-hours allow (no colony days are charged for long trails).
            string evaWarn = null;
            float evaCap = EvaSuitHoursLimit(MainGameController.Instance != null ? MainGameController.Instance.Colony : null);
            if (ExceedsEvaLimit(path.Count, evaCap))
            {
                evaWarn = EvaLimitWarning(path.Count, evaCap);
                path = path.GetRange(0, Mathf.Clamp(MaxEvaTiles(evaCap), 1, path.Count));
            }

            searchPath.Clear();
            searchPath.AddRange(path);
            clustersClearedThisSearch.Clear();
            clusterRecordingActive = true;
            if (days <= 0)
                days = Mathf.CeilToInt(SearchDaysForPath(path.Count, TileBudget > 0 ? TileBudget : DefaultTileBudget, DefaultDays));
            DaysRequired = Mathf.Max(1f, days);
            DaysElapsed = 0f;
            dayAccum = 0f;
            revealedThrough = -1;
            scansDone = 0;
            brk = BreakPhase.None;
            ClearLiftLags();
            BeginLiftExit();
            IsSearching = true;

            BuildWaypoints();
            // PK 31 (A): the volunteers walk the trail on foot; the mission length is the real walk + scans + walk home,
            // and nothing is revealed on [OK] (no FlushSurveyConfirmImmediate burst, no tile underfoot).
            BuildPlan();
            if (plan != null && plan.Trail.Count > 0)
                DaysRequired = Mathf.Max(0.1f, ScanSecondsTotal(plan) / SecondsPerColonyDay);
            var ctrl = MainGameController.Instance;
            stepAtStart = ctrl != null && ctrl.Colony != null ? ctrl.Colony.MainGameStep : -1;
            // Volunteers head out (never blocks the search).
            MainGameController.Instance?.Colony?.BeginReservedSurvey(Mathf.CeilToInt(DaysRequired));
            CardDeckController.Instance?.ConsumeMainGameSurveyCard();
            // The Survey ✓ is a normal play (Brian t654u): it never starts the clock. The search days only
            // move when time does (Space / speed buttons / the third-play day step).
            MainGameTimeLapse.RecordPlay();
            string searchHint =
                $"Survey Team heading out on foot ({searchPath.Count} tiles): {MainGameWalk.DurationText(plan != null && plan.Trail.Count > 0 ? plan.HomeAt - ScanSecondsTotal(plan) : EstimateWalkSeconds(searchPath.Count))} walking there and back, plus {ScanHoursText} of scanning at the destination (the team goes back aboard for breaks and the night). What is out there shows up when the scan ends.";
            string holdWarn = MainGameGuidance.SurveyTeamHoldWarning(ctrl != null ? ctrl.Colony : null);
            if (!string.IsNullOrEmpty(holdWarn))
                searchHint = searchHint + " " + holdWarn;
            if (!string.IsNullOrEmpty(evaWarn))
                searchHint = evaWarn + " " + searchHint;
            ShowHint(searchHint);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(
                MainGameController.Instance != null ? MainGameController.Instance.Colony : null);
            MainGameRadioChatter.OnSurveyDeparted(ctrl != null ? ctrl.Colony : null);
            return true;
        }

        void Update()
        {
            if (MainGameController.IsActive && !IsSearching)
            {
                ReleaseCrewIfPickCancelled();
                MaybeExplainBlockedMarkClick();
            }
            if (!MainGameController.IsActive || !IsSearching) return;

            // Colony days share Time.timeScale with the rest of the game: pause freezes the team, 2x/4x speed it up.
            if (Time.timeScale <= 0.01f) return;
            // PK item 37: the team works 08:00-12:00 and 13:00-17:00; off duty they go back aboard (see TickTeam).
            TickTeam(MainGameTimeLapse.GameDelta, MainGameWorkday.OffDuty); // colony clock seconds (1x = real time)
        }

        // ── Breaks (Brian t465u): the team is never left standing on the dirt while the crew is off duty. At break, evening
        // and night they walk back to the ship door and go aboard (hidden); when work starts they walk back out to
        // the spot they left and the mission clock carries on from there. A team already walking home just finishes. ──
        enum BreakPhase { None, GoingAboard, Aboard, ComingBack }
        BreakPhase brk;
        Vector3 brkFrom, brkTo, brkPos, brkReturn;
        float brkT, brkLen, brkRouteLen;
        Vector3[] brkRoute;

        /// <summary>The team is walking to or from the ship, or aboard it, because the crew is off duty.</summary>
        public bool TeamOnBreak => IsSearching && brk != BreakPhase.None;

        /// <summary>The team is inside the ship (hidden).</summary>
        public bool TeamAboard => IsSearching && brk == BreakPhase.Aboard;

        // ── PK 42A follow-up (Brian t517u, 2026-12-12): the mission clock waits while the Survey Team rides the crew lift down.
        // The wait is the ride length from StarshipCrewLift (the single source of truth, same timing the dots ride with), counted
        // down in colony seconds by TickTeam. Time jumps (AdvanceClock from a playhead jump) skip the wait, like the visuals snap.
        // 100x+ visuals snap too, so there is no wait then either. ──
        float liftExitLeft;
        float brkLiftExitLeft;

        /// <summary>The Survey Team's ride down: both surveyors ride together, the second SurveyorExitStagger behind the first.</summary>
        public static float SurveyLiftExitSeconds => GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship
            ? StarshipCrewLift.Defaults.ExitDownSeconds(2, SurveyorExitStagger) : 0f;

        static bool LiftVisualsSnap => MainGameTimeLapse.Instance != null && MainGameTimeLapse.Instance.SimOutpacesVisuals;

        /// <summary>Colony seconds the team still spends on the lift before this walk starts (0 = on the ground).</summary>
        public float LiftExitLeft => brk != BreakPhase.None ? (brk == BreakPhase.ComingBack ? brkLiftExitLeft : 0f) : liftExitLeft;

        /// <summary>The team is still on the lift coming down from the upper airlock: the walk (and reveals) have not started.</summary>
        public bool TeamOnLift => IsSearching && LiftExitLeft > 0f;

        void BeginLiftExit()
        {
            liftExitLeft = LiftVisualsSnap || MainGameOutpostHub.IsOutpost ? 0f : SurveyLiftExitSeconds; // Fix #6: no crew lift at an outpost
            brkLiftExitLeft = 0f;
        }

        /// <summary>Test hook: the team leaves by the crew lift, as it does when a real search starts.</summary>
        public void DebugRideLiftDown() => BeginLiftExit();

        // ── PK 42A (Brian t507u): the crew lift. Visual only: the dots ride each surveyor down the lift and then report the
        // clock time they stepped off; that surveyor's pose then trails the mission clock by that much and catches up (on the
        // walk back from a break, or over the first 5 minutes of the destination scan). Reveals, scans, EVA hours and
        // completion still run off the one mission clock, so the survey timing is unchanged. ──
        readonly float[] liftLag = { -1f, -1f };
        readonly float[] brkLiftLag = { -1f, -1f };

        /// <summary>The clock the current walk runs on: the break leg's own clock while on a break, else the mission clock.</summary>
        public float LiftClock => brk != BreakPhase.None ? brkT : dayAccum;
        /// <summary>The team is walking back out from a break (they came down the lift for it).</summary>
        public bool TeamComingBack => IsSearching && brk == BreakPhase.ComingBack;

        /// <summary>Surveyor <paramref name="lane"/> stepped off the lift <paramref name="seconds"/> into the current walk.</summary>
        public void SetLaneLiftLag(int lane, float seconds)
        {
            int i = lane & 1;
            if (brk != BreakPhase.None) brkLiftLag[i] = Mathf.Max(0f, seconds);
            else liftLag[i] = Mathf.Max(0f, seconds);
        }

        public bool HasLaneLiftLag(int lane) => (brk != BreakPhase.None ? brkLiftLag[lane & 1] : liftLag[lane & 1]) >= 0f;

        void ClearLiftLags()
        {
            liftLag[0] = liftLag[1] = -1f;
            brkLiftLag[0] = brkLiftLag[1] = -1f;
        }

        static float EaseLag(FootPlan p, float t, float lag0)
        {
            float arrived = p.ArriveAt.Count > 0 ? p.ArriveAt[p.ArriveAt.Count - 1] : 0f;
            float k = Mathf.Clamp01((t - arrived - lag0) / 300f);
            return lag0 * (1f - Mathf.SmoothStep(0f, 1f, k));
        }

        /// <summary>One frame of colony time for the team: the mission clock in work hours, the walk to and from the ship otherwise.</summary>
        public void TickTeam(float dt, bool offDuty)
        {
            if (!IsSearching || dt <= 0f) return;
            if (plan == null) BuildPlan();
            if (LiftVisualsSnap) { liftExitLeft = 0f; brkLiftExitLeft = 0f; }
            if (offDuty)
            {
                // Already on the way home: finish the short walk instead of turning round for a break.
                if (brk == BreakPhase.None && plan != null && CurrentPhase(out _) == FootPhase.WalkingHome)
                {
                    AdvanceClock(dt);
                    return;
                }
                StepBreak(dt, true);
                return;
            }
            if (brk != BreakPhase.None)
            {
                StepBreak(dt, false);
                return;
            }
            if (liftExitLeft > 0f)
            {
                // Still riding down: the mission clock (walk, reveals, scans) waits for their boots to hit the ground.
                float used = Mathf.Min(dt, liftExitLeft);
                liftExitLeft -= used;
                dt -= used;
                if (dt <= 1e-5f) return;
            }
            AdvanceClock(dt);
        }

        void StepBreak(float dt, bool offDuty)
        {
            if (plan == null) return;
            if (offDuty)
            {
                if (brk == BreakPhase.None && liftExitLeft > 0f)
                {
                    // Break starts before they were out of the lift: they stay aboard and ride down when work starts.
                    brk = BreakPhase.Aboard;
                    brkReturn = plan.Door;
                    brkPos = plan.Door;
                    return;
                }
                if (brk == BreakPhase.None)
                {
                    PoseAt(plan, dayAccum, out Vector3 here, out _, out _, out _);
                    brkReturn = here;
                    BeginBreakLeg(BreakPhase.GoingAboard, here, plan.Door);
                }
                else if (brk == BreakPhase.ComingBack)
                    BeginBreakLeg(BreakPhase.GoingAboard, brkPos, plan.Door);
                if (brk == BreakPhase.GoingAboard && StepBreakLeg(dt))
                {
                    brk = BreakPhase.Aboard;
                    brkPos = plan.Door;
                }
                return;
            }
            if (brk == BreakPhase.GoingAboard || brk == BreakPhase.Aboard)
                BeginBreakLeg(BreakPhase.ComingBack, brkPos, brkReturn);
            if (brk == BreakPhase.ComingBack && brkLiftExitLeft > 0f)
            {
                float used = Mathf.Min(dt, brkLiftExitLeft);
                brkLiftExitLeft -= used;
                dt -= used;
                if (dt <= 1e-5f) return;
            }
            if (brk == BreakPhase.ComingBack && StepBreakLeg(dt))
            {
                brk = BreakPhase.None;
                liftExitLeft = 0f; // back at the spot; the outbound ride wait is over
            }
        }

        void BeginBreakLeg(BreakPhase leg, Vector3 from, Vector3 to)
        {
            brk = leg;
            brkLiftLag[0] = brkLiftLag[1] = -1f;
            brkLiftExitLeft = leg == BreakPhase.ComingBack && !LiftVisualsSnap && !MainGameOutpostHub.IsOutpost ? SurveyLiftExitSeconds : 0f;
            brkFrom = brkPos = from;
            brkTo = to;
            brkT = 0f;
            brkRoute = MakeRoute(from, to, plan != null ? plan.Router : null, plan != null ? plan.Clear : null); // around the hull, never under it
            brkRouteLen = RouteLen(brkRoute);
            brkLen = brkRouteLen / Mathf.Max(0.01f, WalkSpeed);
        }

        /// <summary>Advance the current walk to or from the ship; true when it has arrived.</summary>
        bool StepBreakLeg(float dt)
        {
            brkT += dt;
            float u = brkLen <= 1e-4f ? 1f : Mathf.Clamp01(brkT / brkLen);
            brkPos = brkRoute != null ? PointAlongRoute(brkRoute, u * brkRouteLen, out _) : Vector3.Lerp(brkFrom, brkTo, u);
            return u >= 1f;
        }

        /// <summary>Move the team <paramref name="scaledSeconds"/> along the on-foot timeline: scans that finish reveal, home ends the mission.</summary>
        public void AdvanceClock(float scaledSeconds)
        {
            if (!IsSearching || scaledSeconds <= 0f) return;
            if (plan == null) BuildPlan();
            brk = BreakPhase.None; // a time jump or a day step: the team is back at its spot
            liftExitLeft = 0f;
            brkLiftExitLeft = 0f;
            dayAccum += scaledSeconds;
            if (plan == null || plan.Trail.Count == 0)
            {
                DaysElapsed = dayAccum / SecondsPerColonyDay;
                if (DaysElapsed >= DaysRequired) CompleteSearch();
                return;
            }
            DaysElapsed = ScanSecondsDoneAt(plan, dayAccum) / SecondsPerColonyDay; // scanning is the only colony-day work
            int done = ScansDoneAt(plan, dayAccum);
            int guard = 0;
            while (scansDone < done && guard++ < 64)
            {
                ScanTile(scansDone);
                scansDone++;
                if (!IsSearching) return;
            }
            if (dayAccum >= plan.HomeAt)
                CompleteSearch();
        }

        /// <summary>
        /// Bot / harness week skip: the rest of this week passes for the team too, then the week rolls without
        /// finishing the survey (the way the week bar ends a shift in play).
        /// </summary>
        public static void EndWeekKeepingSurvey()
        {
            var m = Instance;
            var tl = MainGameTimeLapse.Instance;
            if (m != null && m.IsSearching && tl != null)
                m.AdvanceClock((1f - tl.WeekProgress01) * MainGameTimeLapse.SecondsPerWeekNormal);
            AutoWeekRoll = true;
            try { MainGameController.Instance?.EndWeek(); }
            finally { AutoWeekRoll = false; }
        }

        /// <summary>A surveyor finished scanning plan tile <paramref name="k"/>: reveal it, its deposits, ghosts and ice in range.</summary>
        void ScanTile(int k)
        {
            if (k < 0 || k >= planPathIndex.Count) return;
            int pi = planPathIndex[k];
            if (pi < 0 || pi >= searchPath.Count) return;
            var ctrl = MainGameController.Instance;
            var colony = ctrl != null ? ctrl.Colony : null;
            bool hadIce = colony != null && colony.HasSurveyedIce();
            int stepBefore = colony != null ? colony.MainGameStep : -1;
            RevealPathThrough(pi);
            if (colony == null) return;
            // Walking past a tile only uncovers the ground (above). The scan at the destination is what finds ice and
            // deposits, and its sweep covers the whole painted route (Brian t465u).
            if (plan == null || k != plan.Trail.Count - 1) return;
            var one = new List<int>(searchPath);
            MainGameResourceFog.RevealAlongSurveyPath(ctrl, one);
            MainGameResourceFog.FinishSurveyPathDismissals(ctrl, one, clustersClearedThisSearch);
            foreach (int tile in RevealIceDepositsNearPath(ctrl, one))
                MainGameIceMarkers.Instance?.OnTileRevealed(tile);
            MainGameRevealGhosts.RefreshIceGhostsForRevealedPads();
            MainGameIceMarkers.Instance?.EnsureMarkersForActiveObjectives();
            bool hasIce = colony.HasSurveyedIce();
            if (hasIce)
                DiscoverySystem.MarkTypeKnownWithoutMassReveal("Ice");
            if (colony.MainGameStep != stepBefore || hasIce != hadIce)
            {
                ctrl.RefreshHandUnlocks();
                GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(colony);
            }
            if (!hadIce && hasIce)
                ShowHint("Survey Team found ice at the survey spot! They are walking home now.");
        }

        void BuildPlan()
        {
            plan = null;
            if (waypoints.Count == 0) BuildWaypoints();
            if (waypoints.Count == 0) return;
            Vector3 door = waypoints[0];
            var dots = MainGameColonistDots.Instance;
            if (dots == null || !dots.TryGetSurveyDoor(out door))
            {
                var ctrl = MainGameController.Instance;
                door = waypoints[0];
                if (ctrl != null && ctrl.Colony != null && ctrl.TryGetCell(ctrl.Colony.DotHomeTile(), out Vector2Int cell))
                    door = ColonyTileGrid.CellToWorldOnGround(cell);
            }
            RouteFn router = dots != null ? (RouteFn)dots.RouteAroundHull : null; // Brian t495u: walk round the Starship, never under it
            MainGameSurveyMission.ClearFn clear = dots != null ? (MainGameSurveyMission.ClearFn)dots.PushSurveySpotClear : null; // 2026-12-16: trail tiles under the ship are walked beside it
            plan = BuildFootPlan(door, waypoints, WalkSpeed, ScanSeconds, router, clear);
        }

        /// <summary>Surveyor <paramref name="lane"/> (0 or 1) on the timeline now. False when no team is out.</summary>
        public bool TryGetSurveyorPose(int lane, out Vector3 pos, out bool scanning, out float scanT) =>
            TryGetSurveyorPose(lane, out pos, out scanning, out scanT, out _);

        // ── Autonomous surveyors (Brian t495u): the two walk as individuals, not twins on a rail. The second one steps out
        // of the airlock SurveyorExitStagger seconds after the first, each drifts a little ahead or behind along the
        // route, weaves with its own slow lateral sway, and at the destination they stand at different scan spots.
        // Mission time (reveals, EVA hours, completion) still runs off the one dayAccum clock. ──

        /// <summary>Seconds the second surveyor trails the first: the exit stagger, easing out over 5 minutes of scanning.</summary>
        static float ExitLag(FootPlan p, float t)
        {
            float arrived = p.ArriveAt.Count > 0 ? p.ArriveAt[p.ArriveAt.Count - 1] : 0f;
            float k = Mathf.Clamp01((t - arrived - SurveyorExitStagger) / 300f);
            return SurveyorExitStagger * (1f - Mathf.SmoothStep(0f, 1f, k));
        }

        static bool WalkLegAt(FootPlan p, float t, out float start, out float end)
        {
            start = 0f;
            end = 0f;
            for (int i = 0; i < p.Trail.Count; i++)
            {
                if (t < p.ArriveAt[i]) { end = p.ArriveAt[i]; return true; }
                if (t < p.ScanEndAt[i]) return false;
                start = p.ScanEndAt[i];
            }
            if (t < p.HomeAt) { end = p.HomeAt; return true; }
            return false;
        }

        /// <summary>Seconds a surveyor runs ahead (+) or behind (-) the team clock mid-leg; zero at both ends of the leg.</summary>
        static float WalkDrift(FootPlan p, float t, int lane)
        {
            if (!WalkLegAt(p, t, out float start, out float end)) return 0f;
            float dur = end - start;
            if (dur < 1f) return 0f;
            bool second = (lane & 1) == 1;
            float u = Mathf.Clamp01((t - start) / dur);
            float amp = Mathf.Min(1.2f, 0.05f * dur) * (second ? 1f : 0.7f);
            float cycles = Mathf.Max(0.5f, dur / (second ? 19f : 26f));
            return amp * Mathf.Sin(Mathf.PI * u) * Mathf.Sin(6.2832f * cycles * u + (second ? 1.7f : 0.3f));
        }

        /// <summary>Slow side-to-side sway (game units) of a surveyor off the route centre line at lane time <paramref name="t"/>.</summary>
        public static float LateralSway(int lane, float t)
        {
            bool second = (lane & 1) == 1;
            float sign = second ? 1f : -1f;
            return sign * SurveyorLaneOffset * (1f + 0.45f * Mathf.Sin(0.21f * t + (second ? 2.1f : 0.4f)))
                   + 0.05f * Mathf.Sin(0.083f * t + (second ? 0.9f : 3.3f));
        }

        /// <summary>Where a surveyor stands while scanning, in the approach frame (forward, side): two different spots round the tile.</summary>
        static Vector2 ScanSpot(int lane) => (lane & 1) == 1 ? new Vector2(-0.20f, 0.20f) : new Vector2(0.14f, -0.30f);

        /// <summary>
        /// Surveyor pose with <paramref name="hidden"/> true while that surveyor is still inside the ship (the second one
        /// before it steps out of the airlock) or the team is aboard for a break.
        /// </summary>
        public bool TryGetSurveyorPose(int lane, out Vector3 pos, out bool scanning, out float scanT, out bool hidden)
        {
            pos = default;
            scanning = false;
            scanT = 0f;
            hidden = false;
            if (!IsSearching) return false;
            if (plan == null) BuildPlan();
            if (plan == null) return false;
            bool second = (lane & 1) == 1;
            FootPhase phase;
            Vector3 dir = Vector3.forward;
            float laneT;
            float spotW = 0f;
            if (brk != BreakPhase.None)
            {
                float u = brkLen > 1e-4f ? Mathf.Clamp01(brkT / brkLen) : 1f;
                float dist = u * brkRouteLen;
                float bl = brk == BreakPhase.ComingBack ? brkLiftLag[lane & 1] : -1f;
                if (bl >= 0f)
                {
                    // PK 42A: came down the lift; catch the lift ride up by the time they are back at the spot
                    dist -= bl * WalkSpeed * (1f - u);
                }
                else if (second && brk == BreakPhase.ComingBack)
                {
                    // out of the airlock one behind the other, catching up the gap by the time they are back at the spot
                    dist -= SurveyorExitStagger * WalkSpeed * (1f - u);
                    if (dist < 0f) hidden = true;
                }
                pos = brkRoute != null ? PointAlongRoute(brkRoute, Mathf.Max(0f, dist), out dir) : brkPos;
                if (brkRoute == null) dir = brkTo - brkFrom;
                if (brk == BreakPhase.Aboard) { pos = brkPos; hidden = true; }
                if (brk == BreakPhase.ComingBack && brkLiftExitLeft > 0f && bl < 0f) hidden = true; // still on the lift down
                phase = FootPhase.WalkingOut;
                laneT = brkT;
            }
            else
            {
                float ll = liftLag[lane & 1];
                if (liftExitLeft > 0f) ll = -1f;
                float t = dayAccum - (ll >= 0f ? EaseLag(plan, dayAccum, ll) : second ? ExitLag(plan, dayAccum) : 0f);
                if (t < 0f) hidden = true; // still inside: steps out of the airlock a moment after the first surveyor
                if (liftExitLeft > 0f) hidden = true; // still riding the crew lift down from the upper airlock
                t = Mathf.Max(0f, t);
                laneT = t + WalkDrift(plan, t, lane);
                phase = PoseAt(plan, laneT, out pos, out dir, out _, out scanT);
                if (plan.Trail.Count > 0)
                {
                    if (phase == FootPhase.Scanning) spotW = Mathf.SmoothStep(0f, 1f, scanT / 3f);
                    else if (phase == FootPhase.WalkingHome) spotW = 1f - Mathf.SmoothStep(0f, 1f, (laneT - plan.ScanEndAt[plan.ScanEndAt.Count - 1]) / 3f);
                }
            }
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f) dir = Vector3.forward;
            Vector3 fwd = dir.normalized;
            Vector3 side = Vector3.Cross(Vector3.up, fwd);
            Vector3 off = side * LateralSway(lane, laneT);
            if (spotW > 0f && plan.Legs.Count > 0)
            {
                Vector3 af = LastDir(plan.Legs[plan.Legs.Count - 1]);
                af.y = 0f;
                af = af.sqrMagnitude < 1e-6f ? fwd : af.normalized;
                Vector2 sp = ScanSpot(lane);
                Vector3 spot = af * sp.x + Vector3.Cross(Vector3.up, af) * sp.y;
                off = Vector3.Lerp(off, spot, spotW);
            }
            pos += off;
            scanning = phase == FootPhase.Scanning;
            return true;
        }

        public FootPhase CurrentPhase(out int planTile)
        {
            planTile = -1;
            if (!IsSearching || plan == null) return FootPhase.Home;
            return PoseAt(plan, dayAccum, out _, out _, out planTile, out _);
        }

        public int PlanTileCount => plan != null ? plan.Trail.Count : searchPath.Count;

        /// <summary>Test hook: put a ready-made on-foot plan in the field without a board (tiles are named 0…n-1).</summary>
        public void DebugBeginOnPlan(FootPlan p)
        {
            searchPath.Clear();
            planPathIndex.Clear();
            for (int i = 0; i < p.Trail.Count; i++) { searchPath.Add(i); planPathIndex.Add(i); }
            plan = p;
            dayAccum = 0f;
            scansDone = 0;
            brk = BreakPhase.None;
            DaysRequired = Mathf.Max(0.1f, ScanSecondsTotal(p) / SecondsPerColonyDay);
            ClearLiftLags();
            liftExitLeft = 0f;
            brkLiftExitLeft = 0f;
            IsSearching = true;
        }
        public int ScansDone => scansDone;

        /// <summary>True once the step the team went out for has moved on (e.g. the ice was found on the way).</summary>
        public bool StepAdvancedSinceStart(MainGameColony colony) =>
            IsSearching && colony != null && stepAtStart >= 0 && colony.MainGameStep > stepAtStart;

        /// <summary>Yellow hint line: "Survey Team scanning tile 2 of 5 — scan day 2 of 7" (walking phases carry no day count).</summary>
        public string ProgressLine()
        {
            if (!IsSearching) return "";
            int total = Mathf.Max(1, Mathf.CeilToInt(DaysRequired * MainGameWorkday.WorkHoursPerShift));
            int day = Mathf.Clamp(Mathf.FloorToInt(DaysElapsed * MainGameWorkday.WorkHoursPerShift) + 1, 1, total);
            switch (brk)
            {
                case BreakPhase.GoingAboard: return "Survey Team heading back to the ship until the next work hours";
                case BreakPhase.Aboard: return "Survey Team resting aboard the ship — they head back out when work hours resume";
                case BreakPhase.ComingBack: return "Survey Team heading back out to finish the scan";
            }
            var phase = CurrentPhase(out int k);
            int n = PlanTileCount;
            int step = MainGameController.Instance?.Colony?.MainGameStep ?? 0;
            string scanWhat = step <= 1 ? "scanning for ice"
                : step == 2 ? "scanning for minerals"
                : "scanning the survey spot";
            return phase switch
            {
                FootPhase.WalkingOut => $"Survey Team walking out to the survey spot ({k + 1} of {n} tiles)",
                FootPhase.Scanning => $"Survey Team {scanWhat} — work hour {day} of {total}",
                FootPhase.WalkingHome => "Survey Team walking home",
                _ => "Survey Team arriving home"
            };
        }

        /// <summary>
        /// Trail tile the Survey Team has reached on the colony-day clock (same pace as the reveal), or -1.
        /// Read by the colonist map dots.
        /// </summary>
        public int CurrentTrailTile
        {
            get
            {
                if (!IsSearching || searchPath.Count == 0) return -1;
                var phase = CurrentPhase(out int k);
                if (phase == FootPhase.WalkingHome || phase == FootPhase.Home) return -1;
                if (k < 0 || k >= planPathIndex.Count) return -1;
                int i = planPathIndex[k];
                return i >= 0 && i < searchPath.Count ? searchPath[i] : -1;
            }
        }

        /// <summary>End Week skips remaining colony-day timer — survey finishes immediately.</summary>
        public void FinishOnEndWeek()
        {
            if (!IsSearching) return;
            // PK 31 (A): the week bar rolling is just time passing — the team keeps walking. A direct End Week still
            // finishes the survey at once and reveals every remaining trail tile (CompleteSearch).
            if (AutoWeekRoll) return;
            CompleteSearch();
        }

        /// <summary>Fresh playtest run — clear in-flight survey so bootstrap does not resume mid-search.</summary>
        public void AbortForPlaytest()
        {
            IsSearching = false;
            clusterRecordingActive = false;
            clustersClearedThisSearch.Clear();
            brk = BreakPhase.None;
            MainGameController.Instance?.Colony?.ReleaseSurveyTeam();
            searchPath.Clear();
            revealedThrough = -1;
            DaysElapsed = 0;
            dayAccum = 0;
            scansDone = 0;
            plan = null;
            ClearTeam();
            MainGameDroneScan.Instance?.SetScanMode(false);
        }

        // ── Full save and load, phase 2 (PK item 16) ──────────────────────────────────────────────────────────

        /// <summary>The search in progress, for the save file. False when no team is out.</summary>
        public bool TryCaptureSearch(out List<int> path, out float daysRequired, out float accum, out int through, out int budget)
        {
            path = new List<int>(searchPath);
            daysRequired = DaysRequired;
            accum = dayAccum;
            through = revealedThrough;
            budget = TileBudget;
            return IsSearching && searchPath.Count > 0;
        }

        /// <summary>
        /// Put a saved search back in the field. The card and the play were spent before the save, so this only sets
        /// the timer and the path; the crew reservation comes back with the colony.
        /// </summary>
        public void RestoreSearchFromSave(List<int> path, float daysRequired, float accum, int through, int budget)
        {
            if (path == null || path.Count == 0) return;
            ClearTeam();
            litVisualQueue.Clear();
            searchPath.Clear();
            searchPath.AddRange(path);
            DaysRequired = Mathf.Max(1f, daysRequired);
            dayAccum = Mathf.Max(0f, accum);
            float secondsPerDay = SecondsPerColonyDay;
            DaysElapsed = secondsPerDay > 0f ? dayAccum / secondsPerDay : 0f;
            revealedThrough = Mathf.Clamp(through, -1, searchPath.Count - 1);
            if (budget > 0) TileBudget = budget;
            brk = BreakPhase.None;
            ClearLiftLags();
            IsSearching = true;
            BuildWaypoints();
            BuildPlan();
            if (plan != null && plan.Trail.Count > 0)
            {
                DaysRequired = Mathf.Max(0.1f, ScanSecondsTotal(plan) / SecondsPerColonyDay);
                DaysElapsed = ScanSecondsDoneAt(plan, dayAccum) / SecondsPerColonyDay;
            }
            // Scans already behind the team: everything up to the saved revealed-through tile.
            scansDone = 0;
            while (scansDone < planPathIndex.Count && planPathIndex[scansDone] <= revealedThrough) scansDone++;
            var c = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            stepAtStart = c != null ? c.MainGameStep : -1;
        }

        /// <summary>
        /// After a load: redraw what earlier surveys uncovered (fog, dirt trail, cleared "?" marks, ice markers) from the
        /// restored board. Visual calls only; nothing here spends or changes colony state the save doesn't put back.
        /// </summary>
        public static void RestoreSurveyedVisuals(MainGameController ctrl, List<int> revealed, List<int> trail)
        {
            if (ctrl?.Colony == null) return;
            revealed ??= new List<int>();
            trail ??= new List<int>();
            if (revealed.Count > 0)
                MainGameVisionThrottle.QueueSurveyFog(ctrl, revealed);
            if (trail.Count > 0)
            {
                MainGameSearchedTiles.Instance?.PaintTrailTiles(trail, immediateGpu: true);
                MainGameSearchedTiles.Instance?.RefreshForTiles(trail);
            }
            foreach (int tile in revealed)
                MainGameIceMarkers.Instance?.OnTileRevealed(tile);
            if (trail.Count > 0)
            {
                MainGameResourceFog.RevealAlongSurveyPath(ctrl, trail);
                MainGameResourceFog.FinishSurveyPathDismissals(ctrl, trail);
            }
            // HGW-252: at an outpost, deposits the load replay uncovered without a survey go back under "?".
            MainGameResourceFog.RehideOutpostDepositsAwayFromSurvey(ctrl, trail);
            MainGameRevealGhosts.RefreshIceGhostsForRevealedPads();
            MainGameRevealGhosts.RefreshDepositGhostsForExploredNodes(); // HGW-252: Minerals/Iron/Regolith ghosts too, not only ice
            MainGameIceMarkers.Instance?.EnsureMarkersForActiveObjectives();
            MainGameVisionThrottle.PumpPendingUntilIdle(64);
        }

        /// <summary>Diagnostics: simulate crew partway along the painted path (vision / road churn).</summary>
        public void AutomationSimulateRevealProgress(int waypointIndex) =>
            RevealPathThrough(waypointIndex);

        /// <summary>Volunteers suited up but the ? pick ended without a search: they go back to the job board.</summary>
        void ReleaseCrewIfPickCancelled()
        {
            var colony = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (colony == null || !colony.HasSurveyReservation) return;
            var scan = MainGameDroneScan.Instance;
            if (scan != null && (scan.AwaitingMarkPick || scan.ScanMode)) return;
            colony.ReleaseSurveyTeam();
        }

        void CompleteSearch()
        {
            IsSearching = false;
            brk = BreakPhase.None;
            var ctrl = MainGameController.Instance;
            ClearTeam();
            ctrl?.Colony?.ReleaseSurveyTeam();

            if (ctrl?.Colony != null && searchPath.Count > 0)
            {
                bool hadIce = ctrl.Colony.HasSurveyedIce();
                bool secondFoundBefore = ctrl.Colony.SecondIceObjectiveFound;

                ctrl.Colony.RevealTiles(searchPath);
                MainGameVisionThrottle.QueueSurveyFog(ctrl, searchPath);

                EnqueueLitAndTrailVisuals(searchPath, flushAllImmediately: true);

                ctrl.RefreshHandUnlocks();
                GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(ctrl.Colony);
                foreach (int tile in searchPath)
                    MainGameIceMarkers.Instance?.OnTileRevealed(tile);
                MainGameResourceFog.RevealAlongSurveyPath(ctrl, searchPath);
                MainGameResourceFog.FinishSurveyPathDismissals(ctrl, searchPath, clustersClearedThisSearch);
                ctrl.Colony.OnSurveyClustersCleared(clustersClearedThisSearch);
                clustersClearedThisSearch.Clear();
                clusterRecordingActive = false;
                var iceRevealed = RevealIceDepositsNearPath(ctrl, searchPath);
                foreach (int tile in iceRevealed)
                    MainGameIceMarkers.Instance?.OnTileRevealed(tile);
                MainGameRevealGhosts.RefreshIceGhostsForRevealedPads();
                MainGameIceMarkers.Instance?.EnsureMarkersForActiveObjectives();
                MainGameVisionThrottle.PumpPendingUntilIdle(64);

                if (ctrl.Colony.HasSurveyedIce())
                    DiscoverySystem.MarkTypeKnownWithoutMassReveal("Ice");

                ctrl.Colony.ObjectiveText(out _, out bool wantMore);
                ShowHint("The Survey Team is back inside. " + MainGameGuidance.SurveyCompleteHint(ctrl.Colony, wantMore));
                MainGameRadioChatter.OnSurveyArrived(ctrl.Colony);
                // Only call ice-found when this search actually uncovered ice (not every return after first ice).
                bool newlyFoundIce = iceRevealed.Count > 0
                    || (!hadIce && ctrl.Colony.HasSurveyedIce())
                    || (!secondFoundBefore && ctrl.Colony.SecondIceObjectiveFound);
                if (newlyFoundIce)
                    MainGameRadioChatter.OnIceFound(ctrl.Colony);
            }

            clusterRecordingActive = false;
            searchPath.Clear();
            plan = null;
            planPathIndex.Clear();
            scansDone = 0;
            stepAtStart = -1;
            litVisualQueue.Clear();
            if (litSpreadRoutine != null)
            {
                StopCoroutine(litSpreadRoutine);
                litSpreadRoutine = null;
            }
            MainGameDroneScan.Instance?.NotifySearchFinished();
        }

        void BuildWaypoints()
        {
            waypoints.Clear();
            planPathIndex.Clear();
            var ctrl = MainGameController.Instance;
            if (ctrl == null) return;
            for (int i = 0; i < searchPath.Count; i++)
            {
                if (!ctrl.TryGetCell(searchPath[i], out Vector2Int cell)) continue;
                Vector3 p = ColonyTileGrid.CellToWorldOnGround(cell);
                p.y += 0.2f;
                waypoints.Add(p);
                planPathIndex.Add(i);
            }
        }

        void SpawnSearchTeam()
        {
            ClearTeam();
            if (waypoints.Count == 0) return;

            teamRoot = new GameObject("SurveySearchTeam");
            DontDestroyOnLoad(teamRoot);

            // Stagger along the route so the team reads as a column walking out, not a swarm.
            // 2 aerial drones + 2 ground crew — all start near the first painted tile.
            Vector3 start = waypoints[0];
            for (int i = 0; i < 2; i++)
            {
                var drone = BuildMiniDrone($"SurveyDrone_{i}");
                drone.transform.SetParent(teamRoot.transform, false);
                Vector3 p = start + new Vector3((i - 0.5f) * 1.2f, 5.5f + i * 0.8f, -1.2f * i);
                drone.transform.position = p;
                team.Add(drone);
                pathIndex.Add(0);
            }

            for (int i = 0; i < 2; i++)
            {
                var crew = BuildCrewCapsule($"SurveyCrew_{i}");
                crew.transform.SetParent(teamRoot.transform, false);
                Vector3 p = start + new Vector3((i - 0.5f) * 0.9f, 0.9f, -0.8f - i * 0.7f);
                crew.transform.position = p;
                team.Add(crew);
                pathIndex.Add(0);
            }
        }

        void AnimateTeam()
        {
            if (waypoints.Count == 0 || team.Count == 0) return;
            // Progressive patrol: walk painted waypoints in order; hold at the last (no wrap / ping-pong).
            float speed = 4.5f * Time.deltaTime;
            int lead = 0;

            for (int i = 0; i < team.Count; i++)
            {
                var go = team[i];
                if (go == null) continue;
                bool airborne = go.name.StartsWith("SurveyDrone");
                int wi = Mathf.Clamp(pathIndex[i], 0, waypoints.Count - 1);
                Vector3 goal = waypoints[wi];
                float groundY = ColonyTileGrid.SampleGroundY(goal);
                goal.y = airborne ? (groundY + 5.5f + (i % 2) * 0.8f) : (groundY + 0.9f);

                Vector3 pos = go.transform.position;
                go.transform.position = Vector3.MoveTowards(pos, goal, speed);
                Vector3 flat = goal - pos;
                flat.y = 0f;
                if (flat.sqrMagnitude > 0.01f)
                    go.transform.rotation = Quaternion.Slerp(
                        go.transform.rotation,
                        Quaternion.LookRotation(flat.normalized, Vector3.up),
                        8f * Mathf.Max(Time.deltaTime, 0.01f));

                if (Vector3.Distance(go.transform.position, goal) < 0.35f && wi < waypoints.Count - 1)
                    pathIndex[i] = wi + 1;

                lead = Mathf.Max(lead, pathIndex[i]);

                if (airborne)
                {
                    var p = go.transform.position;
                    p.y += Mathf.Sin(Time.unscaledTime * 3f + i) * 0.02f;
                    go.transform.position = p;
                }
            }

            RevealPathThrough(lead);
        }

        void RevealPathThrough(int waypointIndex)
        {
            if (waypointIndex <= revealedThrough) return;
            var ctrl = MainGameController.Instance;
            if (ctrl?.Colony == null) return;

            int from = revealedThrough + 1;
            int to = Mathf.Min(waypointIndex, searchPath.Count - 1);
            var batch = new List<int>();
            for (int i = from; i <= to; i++)
                batch.Add(searchPath[i]);
            ctrl.Colony.RevealTiles(batch);
            MainGameVisionThrottle.QueueSurveyFog(ctrl, batch);
            revealedThrough = to;

            EnqueueLitAndTrailVisuals(batch, flushAllImmediately: false);
            foreach (int tile in batch)
                MainGameIceMarkers.Instance?.OnTileRevealed(tile);
        }

        void EnqueueLitAndTrailVisuals(IReadOnlyList<int> tiles, bool flushAllImmediately)
        {
            if (tiles == null || tiles.Count == 0) return;
            // Remember the walked tiles so a saved game can repaint them (PK item 16, phase 2).
            MainGameController.Instance?.Colony?.NoteSurveyTrail(tiles);
            if (flushAllImmediately)
            {
                var ctrl = MainGameController.Instance;
                if (ctrl?.Colony != null)
                {
                    LitTiles(ctrl.Colony, tiles);
                    MainGameSearchedTiles.Instance?.PaintTrailTiles(tiles, immediateGpu: true);
                    MainGameSearchedTiles.Instance?.RefreshForTiles(tiles);
                }
                return;
            }

            for (int i = 0; i < tiles.Count; i++)
                litVisualQueue.Add(tiles[i]);
            if (litSpreadRoutine == null)
                litSpreadRoutine = StartCoroutine(SpreadLitAndTrailVisuals());
        }

        IEnumerator SpreadLitAndTrailVisuals()
        {
            var ctrl = MainGameController.Instance;
            var colony = ctrl?.Colony;
            if (colony == null)
            {
                litVisualQueue.Clear();
                litSpreadRoutine = null;
                yield break;
            }

            int framesLeft = LitVisualSpreadFrames;
            while (litVisualQueue.Count > 0 && framesLeft > 0)
            {
                int chunk = Mathf.Max(LitVisualMinChunk,
                    Mathf.CeilToInt((float)litVisualQueue.Count / framesLeft));
                chunk = Mathf.Min(chunk, litVisualQueue.Count);
                var slice = litVisualQueue.GetRange(0, chunk);
                litVisualQueue.RemoveRange(0, chunk);
                LitTiles(colony, slice);
                MainGameSearchedTiles.Instance?.PaintTrailTiles(slice, immediateGpu: true);
                MainGameSearchedTiles.Instance?.RefreshForTiles(slice);
                framesLeft--;
                if (litVisualQueue.Count > 0)
                    yield return null;
            }

            if (litVisualQueue.Count > 0)
            {
                var tail = new List<int>(litVisualQueue);
                litVisualQueue.Clear();
                LitTiles(colony, tail);
                MainGameSearchedTiles.Instance?.PaintTrailTiles(tail, immediateGpu: true);
                MainGameSearchedTiles.Instance?.RefreshForTiles(tail);
            }

            litSpreadRoutine = null;
        }

        static GameObject BuildMiniDrone(string name)
        {
            var root = new GameObject(name);
            var mat = Unlit(new Color(0.2f, 0.9f, 1f));
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = new Vector3(0.9f, 0.25f, 0.9f);
            Object.Destroy(body.GetComponent<Collider>());
            body.GetComponent<MeshRenderer>().sharedMaterial = mat;

            for (int a = 0; a < 4; a++)
            {
                float x = (a < 2 ? 1f : -1f) * 0.7f;
                float z = (a % 2 == 0 ? 1f : -1f) * 0.7f;
                var rotor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                rotor.name = $"Rotor_{a}";
                rotor.transform.SetParent(root.transform, false);
                rotor.transform.localPosition = new Vector3(x, 0.15f, z);
                rotor.transform.localScale = new Vector3(0.7f, 0.03f, 0.7f);
                Object.Destroy(rotor.GetComponent<Collider>());
                rotor.GetComponent<MeshRenderer>().sharedMaterial = mat;
            }
            return root;
        }

        static GameObject BuildCrewCapsule(string name)
        {
            var root = new GameObject(name);
            var mat = Unlit(new Color(0.95f, 0.85f, 0.55f));
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = new Vector3(0.55f, 0.7f, 0.55f);
            Object.Destroy(body.GetComponent<Collider>());
            body.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return root;
        }

        static Material Unlit(Color c)
        {
            var shader = Shader.Find("HDRP/Unlit")
                         ?? Shader.Find("Unlit/Color")
                         ?? Shader.Find("Standard");
            var m = new Material(shader);
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            m.color = c;
            return m;
        }

        static List<int> RevealIceDepositsNearPath(MainGameController ctrl, List<int> path)
        {
            var toReveal = new HashSet<int>();
            var colony = ctrl?.Colony;
            if (colony == null || path == null || path.Count == 0)
                return new List<int>();

            foreach (int center in path)
            {
                foreach (var t in colony.Board.Tiles)
                {
                    if (t.DepositLeft <= 0) continue;
                    if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                    if (colony.SecondIceSurveyOpen && colony.Board.FirstIceTiles.Contains(t.Index)) continue;
                    if (colony.ShouldHoldSecondaryIce(t.Index)) continue;
                    if (colony.Dist(center, t.Index) > MainGameData.HarvestRange) continue;
                    // Already-revealed leaked pads still need the step-4 find flag.
                    if (!t.Revealed
                        || (colony.SecondIceSurveyOpen
                            && !colony.SecondIceObjectiveFound
                            && !colony.Board.FirstIceTiles.Contains(t.Index)))
                        toReveal.Add(t.Index);
                }
            }

            int markTile = -1;
            if (MainGameIceMarkers.Instance != null
                && MainGameIceMarkers.Instance.TryGetNearestSurveyBoardTile(out markTile, out _))
            {
                foreach (int center in path)
                {
                    if (colony.Dist(center, markTile) <= MainGameData.HarvestRange)
                    {
                        var mt = colony.Board.At(markTile);
                        if (mt.DepositLeft > 0
                            && (mt.Feature == MainGameFeature.Ice || mt.Feature == MainGameFeature.Glacier)
                            && !colony.ShouldHoldSecondaryIce(markTile)
                            && !(colony.SecondIceSurveyOpen && colony.Board.FirstIceTiles.Contains(markTile))
                            && (!mt.Revealed
                                || (colony.SecondIceSurveyOpen && !colony.SecondIceObjectiveFound)))
                            toReveal.Add(markTile);
                        break;
                    }
                }
            }

            var list = new List<int>(toReveal);
            if (list.Count > 0)
                colony.RevealIceTilesForSurvey(list);
            return list;
        }

        void ClearTeam()
        {
            for (int i = 0; i < team.Count; i++)
            {
                if (team[i] != null) Destroy(team[i]);
            }
            team.Clear();
            pathIndex.Clear();
            if (teamRoot != null)
            {
                Destroy(teamRoot);
                teamRoot = null;
            }
        }

        static void LitTiles(MainGameColony colony, IReadOnlyList<int> indices)
        {
            if (colony == null || indices == null) return;
            for (int i = 0; i < indices.Count; i++)
            {
                int idx = indices[i];
                if (idx < 0 || idx >= colony.Board.Tiles.Count) continue;
                colony.Board.At(idx).Lit = true;
            }
        }

        /// <summary>
        /// When a survey cannot start (hunger, rations, etc.), clicking a yellow ? still
        /// tells the player why, instead of doing nothing.
        /// </summary>
        void MaybeExplainBlockedMarkClick()
        {
            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
            if (!PointerOverQuestionMark()) return;
            var colony = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            string why = lastCrewRefusal;
            if (string.IsNullOrEmpty(why) && colony != null)
                colony.TryExplainSurveyTeamBlock(DefaultDays, out why);
            if (string.IsNullOrEmpty(why)) return;
            ShowHint(why);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(colony);
        }

        static bool PointerOverQuestionMark()
        {
            var cam = Camera.main;
            var mouse = Mouse.current;
            if (cam == null || mouse == null) return false;
            Vector2 sp = mouse.position.ReadValue();
            foreach (var label in Object.FindObjectsByType<MainGameWorldQuestionLabel>(FindObjectsSortMode.None))
            {
                if (label == null || !label.isActiveAndEnabled) continue;
                var tmp = label.GetComponent<TMPro.TextMeshProUGUI>();
                if (tmp == null || tmp.text.Trim() != "?") continue;
                Vector3 wp = cam.WorldToScreenPoint(label.transform.position);
                if (wp.z < 0f) continue;
                if ((new Vector2(wp.x, wp.y) - sp).sqrMagnitude <= 48f * 48f) return true;
            }
            return false;
        }

        static void ShowHint(string msg)
        {
            GameDevTV.RTS.UI.MainGameHUD.Instance?.ShowNote(new List<string> { msg });
        }
    }
}
