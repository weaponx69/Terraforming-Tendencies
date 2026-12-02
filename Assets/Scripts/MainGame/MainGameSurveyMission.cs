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
            IsSearching = true;

            BuildWaypoints();
            // Crew and drones stay off. The search still takes its colony days,
            // then the road and the reveal land together.
            // SpawnSearchTeam();
            // First tile is underfoot at spawn.
            RevealPathThrough(0);
            var ctrl = MainGameController.Instance;
            if (ctrl != null)
                MainGameVisionThrottle.FlushSurveyConfirmImmediate(ctrl, searchPath);
            // Volunteers head out (never blocks the search).
            MainGameController.Instance?.Colony?.BeginReservedSurvey(Mathf.CeilToInt(DaysRequired));
            CardDeckController.Instance?.ConsumeMainGameSurveyCard();
            // The Survey ✓ is a normal play (Brian t654u): it never starts the clock. The search days only
            // move when time does (Space / speed buttons / the third-play day step).
            MainGameTimeLapse.RecordPlay();
            string searchHint =
                $"Survey Team searching ({searchPath.Count} tiles) — {DaysRequired:0.#} colony day{(DaysRequired == 1f ? "" : "s")}.";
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

            if (team.Count > 0)
                AnimateTeam();

            // Colony days share Time.timeScale with the rest of the game.
            if (Time.timeScale <= 0.01f) return;

            float secondsPerDay = MainGameTimeLapse.SecondsPerWeekNormal / MainGameColonyTime.DaysPerWeek;
            dayAccum += Time.deltaTime;
            DaysElapsed = dayAccum / secondsPerDay;

            if (searchPath.Count > 0 && DaysRequired > 0f)
            {
                float t = Mathf.Clamp01(DaysElapsed / DaysRequired);
                int lead = Mathf.Clamp(Mathf.CeilToInt(t * searchPath.Count) - 1, 0, searchPath.Count - 1);
                if (revealedThrough >= 0)
                    lead = Mathf.Min(lead, revealedThrough + MaxRevealTilesPerFrame);
                RevealPathThrough(lead);
            }

            if (DaysElapsed >= DaysRequired)
                CompleteSearch();
        }

        /// <summary>
        /// Trail tile the Survey Team has reached on the colony-day clock (same pace as the reveal), or -1.
        /// Read by the colonist map dots.
        /// </summary>
        public int CurrentTrailTile
        {
            get
            {
                if (!IsSearching || searchPath.Count == 0 || DaysRequired <= 0f) return -1;
                float t = Mathf.Clamp01(DaysElapsed / DaysRequired);
                int i = Mathf.Clamp(Mathf.CeilToInt(t * searchPath.Count) - 1, 0, searchPath.Count - 1);
                return searchPath[i];
            }
        }

        /// <summary>End Week skips remaining colony-day timer — survey finishes immediately.</summary>
        public void FinishOnEndWeek()
        {
            if (!IsSearching) return;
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
                ShowHint(MainGameGuidance.SurveyCompleteHint(ctrl.Colony, wantMore));
            }

            searchPath.Clear();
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
            var ctrl = MainGameController.Instance;
            if (ctrl == null) return;
            foreach (int tile in searchPath)
            {
                if (!ctrl.TryGetCell(tile, out Vector2Int cell)) continue;
                Vector3 p = ColonyTileGrid.CellToWorldOnGround(cell);
                p.y += 0.2f;
                waypoints.Add(p);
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
