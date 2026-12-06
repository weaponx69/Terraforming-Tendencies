using System.Collections;
using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using UnityEngine;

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
        // colonist walk speed on the colony clock, scans each trail tile for ScanSeconds, and walks home.
        // A tile, its deposits and ghosts (and ice within HarvestRange) are found only when that scan ends. ──

        /// <summary>Scaled seconds a surveyor stands and scans at each trail tile (the scanner sweep).</summary>
        public const float ScanSeconds = 4f;
        /// <summary>Side-by-side spacing of the two surveyors (game units, either side of the trail line).</summary>
        public const float SurveyorLaneOffset = 0.22f;
        /// <summary>Walk speed on the colony clock: the colonists' low-g walk (t62u), game units per scaled second.</summary>
        public const float WalkSpeed = MainGameColonistDots.VisualWalkSpeed;

        public static float SecondsPerColonyDay => MainGameTimeLapse.SecondsPerWeekNormal / MainGameColonyTime.DaysPerWeek;

        /// <summary>
        /// Set by an automatic week roll (the week bar filling, a day step): time really passed, so the survey keeps
        /// walking. A direct End Week (diagnostics, the hidden End Shift button) still finishes the survey at once.
        /// </summary>
        public static bool AutoWeekRoll;

        public enum FootPhase { WalkingOut, Scanning, WalkingHome, Home }

        /// <summary>The on-foot timeline: door → each trail tile (walk, then scan) → door. Seconds are colony-clock (scaled) seconds.</summary>
        public sealed class FootPlan
        {
            public Vector3 Door;
            public readonly List<Vector3> Trail = new();
            public readonly List<float> ArriveAt = new();
            public readonly List<float> ScanEndAt = new();
            public float HomeAt;
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        public static FootPlan BuildFootPlan(Vector3 door, IList<Vector3> trail, float walkSpeed, float scanSeconds)
        {
            var p = new FootPlan { Door = door };
            float v = Mathf.Max(0.01f, walkSpeed);
            float t = 0f;
            Vector3 at = door;
            if (trail != null)
            {
                for (int i = 0; i < trail.Count; i++)
                {
                    t += Flat(at, trail[i]) / v;
                    p.Trail.Add(trail[i]);
                    p.ArriveAt.Add(t);
                    t += Mathf.Max(0f, scanSeconds);
                    p.ScanEndAt.Add(t);
                    at = trail[i];
                }
            }
            t += Flat(at, door) / v;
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
            for (int i = 0; i < p.Trail.Count; i++)
            {
                if (t < p.ArriveAt[i])
                {
                    float u = p.ArriveAt[i] > prevT ? Mathf.Clamp01((t - prevT) / (p.ArriveAt[i] - prevT)) : 1f;
                    pos = Vector3.Lerp(prev, p.Trail[i], u);
                    dir = p.Trail[i] - prev;
                    tile = i;
                    return FootPhase.WalkingOut;
                }
                if (t < p.ScanEndAt[i])
                {
                    pos = p.Trail[i];
                    dir = p.Trail[i] - prev;
                    tile = i;
                    scanT = t - p.ArriveAt[i];
                    return FootPhase.Scanning;
                }
                if (Flat(prev, p.Trail[i]) > 0.001f) dir = p.Trail[i] - prev;
                prev = p.Trail[i];
                prevT = p.ScanEndAt[i];
            }
            dir = p.Door - prev;
            if (t < p.HomeAt)
            {
                float u = p.HomeAt > prevT ? Mathf.Clamp01((t - prevT) / (p.HomeAt - prevT)) : 1f;
                pos = Vector3.Lerp(prev, p.Door, u);
                return FootPhase.WalkingHome;
            }
            pos = p.Door;
            return FootPhase.Home;
        }

        /// <summary>Colony days for a <paramref name="tiles"/>-hex trail walked straight out from camp and back, scanning each hex.</summary>
        public static float EstimateTripDays(int tiles)
        {
            tiles = Mathf.Max(1, tiles);
            float hex = ColonyTileGrid.TileSize * Mathf.Sqrt(3f);
            float seconds = 2f * tiles * hex / Mathf.Max(0.01f, WalkSpeed) + tiles * ScanSeconds;
            return seconds / SecondsPerColonyDay;
        }

        /// <summary>"about 8 weeks" / "about 9 days".</summary>
        public static string TripLengthText(float days)
        {
            if (days < 14f) return $"about {Mathf.Max(1, Mathf.RoundToInt(days))} day{(Mathf.RoundToInt(days) == 1 ? "" : "s")}";
            return $"about {Mathf.RoundToInt(days / MainGameColonyTime.DaysPerWeek)} weeks";
        }

        FootPlan plan;
        readonly List<int> planPathIndex = new();
        int scansDone;
        int stepAtStart = -1;

        public bool IsSearching { get; private set; }
        public float DaysRequired { get; private set; }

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
                ShowHint(crewWhy);
                GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(colony);
                return;
            }
            var scan = MainGameDroneScan.Instance
                       ?? new GameObject("MainGameDroneScan").AddComponent<MainGameDroneScan>();
            scan.ArmSurveyFromCard(TileBudget, days);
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

            searchPath.Clear();
            searchPath.AddRange(path);
            if (days <= 0)
                days = Mathf.CeilToInt(SearchDaysForPath(path.Count, TileBudget > 0 ? TileBudget : DefaultTileBudget, DefaultDays));
            DaysRequired = Mathf.Max(1f, days);
            DaysElapsed = 0f;
            dayAccum = 0f;
            revealedThrough = -1;
            scansDone = 0;
            IsSearching = true;

            BuildWaypoints();
            // PK 31 (A): the volunteers walk the trail on foot; the mission length is the real walk + scans + walk home,
            // and nothing is revealed on [OK] (no FlushSurveyConfirmImmediate burst, no tile underfoot).
            BuildPlan();
            if (plan != null && plan.Trail.Count > 0)
                DaysRequired = Mathf.Max(0.1f, plan.HomeAt / SecondsPerColonyDay);
            var ctrl = MainGameController.Instance;
            stepAtStart = ctrl != null && ctrl.Colony != null ? ctrl.Colony.MainGameStep : -1;
            // Volunteers head out (never blocks the search).
            MainGameController.Instance?.Colony?.BeginReservedSurvey(Mathf.CeilToInt(DaysRequired));
            CardDeckController.Instance?.ConsumeMainGameSurveyCard();
            // The Survey ✓ is a normal play (Brian t654u): it never starts the clock. The search days only
            // move when time does (Space / speed buttons / the third-play day step).
            MainGameTimeLapse.RecordPlay();
            string searchHint =
                $"Survey Team heading out on foot ({searchPath.Count} tiles) — {DaysRequired:0} colony days there and back ({TripLengthText(DaysRequired)}). Finds show as they scan each tile.";
            string holdWarn = MainGameGuidance.SurveyTeamHoldWarning(ctrl != null ? ctrl.Colony : null);
            if (!string.IsNullOrEmpty(holdWarn))
                searchHint = searchHint + " " + holdWarn;
            ShowHint(searchHint);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(
                MainGameController.Instance != null ? MainGameController.Instance.Colony : null);
            return true;
        }

        void Update()
        {
            if (MainGameController.IsActive && !IsSearching)
                ReleaseCrewIfPickCancelled();
            if (!MainGameController.IsActive || !IsSearching) return;

            // Colony days share Time.timeScale with the rest of the game: pause freezes the team, 2x/4x speed it up.
            if (Time.timeScale <= 0.01f) return;
            AdvanceClock(Time.deltaTime);
        }

        /// <summary>Move the team <paramref name="scaledSeconds"/> along the on-foot timeline: scans that finish reveal, home ends the mission.</summary>
        public void AdvanceClock(float scaledSeconds)
        {
            if (!IsSearching || scaledSeconds <= 0f) return;
            if (plan == null) BuildPlan();
            dayAccum += scaledSeconds;
            DaysElapsed = dayAccum / SecondsPerColonyDay;
            if (plan == null || plan.Trail.Count == 0)
            {
                if (DaysElapsed >= DaysRequired) CompleteSearch();
                return;
            }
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
            var one = new List<int> { searchPath[pi] };
            MainGameResourceFog.RevealAlongSurveyPath(ctrl, one);
            MainGameResourceFog.FinishSurveyPathDismissals(ctrl, one);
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
                ShowHint($"Survey Team found ice while scanning tile {k + 1} of {plan.Trail.Count}! They keep scanning, then walk home (about day {DaysRequired:0}).");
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
            plan = BuildFootPlan(door, waypoints, WalkSpeed, ScanSeconds);
        }

        /// <summary>Surveyor <paramref name="lane"/> (0 or 1) on the timeline now. False when no team is out.</summary>
        public bool TryGetSurveyorPose(int lane, out Vector3 pos, out bool scanning, out float scanT)
        {
            pos = default;
            scanning = false;
            scanT = 0f;
            if (!IsSearching) return false;
            if (plan == null) BuildPlan();
            if (plan == null) return false;
            var phase = PoseAt(plan, dayAccum, out pos, out Vector3 dir, out _, out scanT);
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f) dir = Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, dir.normalized);
            pos += side * ((lane % 2 == 0 ? -1f : 1f) * SurveyorLaneOffset);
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
        public int ScansDone => scansDone;

        /// <summary>True once the step the team went out for has moved on (e.g. the ice was found on the way).</summary>
        public bool StepAdvancedSinceStart(MainGameColony colony) =>
            IsSearching && colony != null && stepAtStart >= 0 && colony.MainGameStep > stepAtStart;

        /// <summary>Yellow hint line: "Survey Team walking to tile 2 of 5 — day 14 of 54".</summary>
        public string ProgressLine()
        {
            if (!IsSearching) return "";
            int total = Mathf.Max(1, Mathf.CeilToInt(DaysRequired));
            int day = Mathf.Clamp(Mathf.FloorToInt(DaysElapsed) + 1, 1, total);
            var phase = CurrentPhase(out int k);
            int n = PlanTileCount;
            return phase switch
            {
                FootPhase.WalkingOut => $"Survey Team walking to tile {k + 1} of {n} — day {day} of {total}",
                FootPhase.Scanning => $"Survey Team scanning tile {k + 1} of {n} — day {day} of {total}",
                FootPhase.WalkingHome => $"Survey Team walking home ({scansDone} of {n} tiles scanned) — day {day} of {total}",
                _ => $"Survey Team arriving home — day {day} of {total}"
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
            float secondsPerDay = MainGameTimeLapse.SecondsPerWeekNormal / MainGameColonyTime.DaysPerWeek;
            DaysElapsed = secondsPerDay > 0f ? dayAccum / secondsPerDay : 0f;
            revealedThrough = Mathf.Clamp(through, -1, searchPath.Count - 1);
            if (budget > 0) TileBudget = budget;
            IsSearching = true;
            BuildWaypoints();
            BuildPlan();
            if (plan != null && plan.Trail.Count > 0)
                DaysRequired = Mathf.Max(0.1f, plan.HomeAt / SecondsPerColonyDay);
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
            MainGameRevealGhosts.RefreshIceGhostsForRevealedPads();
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
            var ctrl = MainGameController.Instance;
            ClearTeam();
            ctrl?.Colony?.ReleaseSurveyTeam();

            if (ctrl?.Colony != null && searchPath.Count > 0)
            {
                ctrl.Colony.RevealTiles(searchPath);
                MainGameVisionThrottle.QueueSurveyFog(ctrl, searchPath);

            EnqueueLitAndTrailVisuals(searchPath, flushAllImmediately: true);

            ctrl.RefreshHandUnlocks();
                GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(ctrl.Colony);
                foreach (int tile in searchPath)
                    MainGameIceMarkers.Instance?.OnTileRevealed(tile);
                MainGameResourceFog.RevealAlongSurveyPath(ctrl, searchPath);
                MainGameResourceFog.FinishSurveyPathDismissals(ctrl, searchPath);
                foreach (int tile in RevealIceDepositsNearPath(ctrl, searchPath))
                    MainGameIceMarkers.Instance?.OnTileRevealed(tile);
                MainGameRevealGhosts.RefreshIceGhostsForRevealedPads();
                MainGameIceMarkers.Instance?.EnsureMarkersForActiveObjectives();
                MainGameVisionThrottle.PumpPendingUntilIdle(64);

                if (ctrl.Colony.HasSurveyedIce())
                    DiscoverySystem.MarkTypeKnownWithoutMassReveal("Ice");

                ctrl.Colony.ObjectiveText(out _, out bool wantMore);
                ShowHint("The Survey Team is back inside. " + MainGameGuidance.SurveyCompleteHint(ctrl.Colony, wantMore));
            }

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
            var shader = Shader.Find("Universal Render Pipeline/Unlit")
                         ?? Shader.Find("Unlit/Color")
                         ?? Shader.Find("Standard");
            var m = new Material(shader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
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
                    if (colony.MainGameStep >= 4 && colony.Board.FirstIceTiles.Contains(t.Index)) continue;
                    if (colony.ShouldHoldSecondaryIce(t.Index)) continue;
                    if (colony.Dist(center, t.Index) > MainGameData.HarvestRange) continue;
                    // Already-revealed leaked pads still need the step-4 find flag.
                    if (!t.Revealed
                        || (colony.MainGameStep >= 4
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
                            && !(colony.MainGameStep >= 4 && colony.Board.FirstIceTiles.Contains(markTile))
                            && (!mt.Revealed
                                || (colony.MainGameStep >= 4 && !colony.SecondIceObjectiveFound)))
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

        static void ShowHint(string msg)
        {
            GameDevTV.RTS.UI.MainGameHUD.Instance?.ShowNote(new List<string> { msg });
        }
    }
}
