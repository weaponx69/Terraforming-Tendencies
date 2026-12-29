using System.Collections;
using System.Collections.Generic;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Survey Team paint mode: play the Survey card, paint up to the card's tile budget,
    /// click ✓ — then <see cref="MainGameSurveyMission"/> runs colony days + team animation.
    /// </summary>
    public class MainGameDroneScan : MonoBehaviour
    {
        public static MainGameDroneScan Instance { get; private set; }

        /// <summary>Off in slice perf defaults — rubber-band BFS + raycasts each frame cost FPS in paint mode.</summary>
        public static bool EnableRubberBandPreview;

        /// <summary>Diagnostics only: run full hex BFS + RebuildMarks on the click frame (pre-queue behaviour).</summary>
        public static bool DiagnosticForceSynchronousMarkPath;

        /// <summary>Yellow cylinder per painted hex — off by default; use HUD tile count instead.</summary>
        public static bool ShowPaintMarkMeshes;

        public bool ScanMode { get; private set; }
        /// <summary>Survey Team card played — waiting for the player to click a ? before paint mode.</summary>
        public bool AwaitingMarkPick { get; private set; }
        /// <summary>True while the survey team is in the field (days ticking).</summary>
        public bool IsFlying => MainGameSurveyMission.Instance != null && MainGameSurveyMission.Instance.IsSearching;
        public bool HasPaint => route.Count > 0;
        public int PaintCount => route.Count;
        public int LastPaintedTileIndex => route.Count > 0 ? route[route.Count - 1] : -1;

        public bool CanAcceptPaint(int tileIndex)
        {
            if (!ScanMode || IsFlying) return false;
            var colony = MainGameController.Instance?.Colony;
            if (colony == null) return false;
            return string.IsNullOrEmpty(PaintRefusal(colony, tileIndex));
        }

        public const int MinConfirmTiles = 2;

        int maxPaintTiles = MainGameSurveyMission.DefaultTileBudget;
        int missionDays = MainGameSurveyMission.DefaultDays;

        readonly List<int> route = new();
        readonly List<GameObject> marks = new();

        GameObject checkmarkGo;
        int droneTile = -1;
        bool paintStrokeActive;

        LineRenderer paintPreviewLine;
        const int RubberBandSegments = 20;
        const float PreviewRefreshSec = 1f / 15f;
        const float PaintDragIntervalSec = 1f / 20f;
        /// <summary>Pointer must sit on a ? screen point — not between marks.</summary>
        const float SurveySnapSettlePx = 2.5f;
        /// <summary>Min hardware mouse delta before re-picking nearest mark (perf).</summary>
        const float SurveySnapMoveMinPx = 3f;
        const float SurveyObjectiveMarkHeight = 7f;
        const int SurveySnapRetryFrames = 4;
        int pendingSurveySnapFrames;
        Coroutine pendingCursorWarp;
        Vector2 lastSurveySnapPickMouse = new(float.NaN, float.NaN);
        float nextPreviewAt;
        float nextPaintDragAt;
        Vector2 lastPreviewMouse = new(float.NaN, float.NaN);
        float nextBillboardAt;
        int routingMarkTarget = -1;
        int selectedMarkGoal = -1;
        /// <summary>Last Survey Team card-snap target, so the next card click cycles to another unrevealed ?.</summary>
        int lastCardSnapMark = -1;
        /// <summary>Card-initiated route: preview line stays pinned to the chosen ?, not the free mouse.</summary>
        bool pinSurveyPreviewToSelectedMark;
        /// <summary>Owner 2026-11-30: a click while snapped selects that ? and locks it. Does not enter paint.</summary>
        bool surveyMarkLocked;
        /// <summary>Owner 2026-11-30 7:30 AM: after that click, start the Survey Team once the camp-to-? path is applied.</summary>
        bool pendingStartSearchOnSelectedMark;
        int paintHitsFrame = -1;
        Vector2Int paintHitCellCache;
        bool paintHitCellValid;
        static readonly RaycastHit[] paintRayHits = new RaycastHit[24];

        public bool IsRoutingMark => routingMarkTarget >= 0;

        public int PendingSurveySnapFramesForDiagnostics => pendingSurveySnapFrames;

        public struct SurveySnapProbeData
        {
            public bool Attempted;
            public bool Warped;
            public float CursorDistToMarkBeforePx;
            public float CursorDistToMarkAfterPx;
            public Vector2 MouseBefore;
            public Vector2 MouseAfter;
            public Vector2 MarkScreen;
        }

        public static SurveySnapProbeData LastSnapProbe { get; private set; }

        /// <summary>Unity CLI eval resets hardware mouse between calls; playtest probes set this between steps.</summary>
        public static Vector2? PlaytestCursorScreenPx { get; set; }
        static readonly Color PreviewOk = new(1f, 0.88f, 0.22f, 0.92f);
        static readonly Color PreviewBad = new(1f, 0.38f, 0.28f, 0.75f);
        static readonly Color PreviewOverBudget = new(1f, 0.45f, 0.12f, 0.9f);

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            ClearMarks();
            if (paintPreviewLine != null)
                Destroy(paintPreviewLine.gameObject);
        }

        /// <summary>HUD / legacy entry — starts a default Survey Team paint mission.</summary>
        public void SetScanMode(bool on)
        {
            if (!on)
            {
                CancelPaint();
                ScanMode = false;
                AwaitingMarkPick = false;
                selectedMarkGoal = -1;
                pinSurveyPreviewToSelectedMark = false;
                surveyMarkLocked = false;
                pendingStartSearchOnSelectedMark = false;
                SetSurveyPaintVisuals(false);
                return;
            }
            BeginPaintMission(MainGameSurveyMission.DefaultTileBudget, MainGameSurveyMission.DefaultDays);
        }

        /// <summary>Survey Team card — fresh route to the next unrevealed ?, or arm for a manual pick if none remain.</summary>
        public void ArmSurveyFromCard(int tileBudget, int days)
        {
            if (MainGameSurveyMission.Instance != null && MainGameSurveyMission.Instance.IsSearching)
            {
                ShowHint("Wait for the current Survey Team to finish.");
                return;
            }

            maxPaintTiles = Mathf.Max(MinConfirmTiles, tileBudget);
            missionDays = Mathf.Max(1, days);
            AwaitingMarkPick = true;
            selectedMarkGoal = -1;
            ScanMode = false;
            pinSurveyPreviewToSelectedMark = false;
            surveyMarkLocked = false;
            pendingStartSearchOnSelectedMark = false;
            CancelPaint();

            PlaytestCursorScreenPx = null;
            MainGameIceMarkers.Instance?.EnsureMarkersForActiveObjectives();
            lastSurveySnapPickMouse = new(float.NaN, float.NaN);

            // lastCardSnapMark must not be cleared here or cycling breaks.
            MainGameIceMarkers.Instance?.PulseAllUnrevealedSurveyMarks();
            MainGameIceMarkers.Instance?.PulseActiveSurveyObjectives();
            pendingSurveySnapFrames = 0;

            // Hover preview only. Do not commit a route and do not warp on the card click.
            if (TryHoverSnapSurveyTile(out int nearest))
            {
                selectedMarkGoal = nearest;
                pinSurveyPreviewToSelectedMark = true;
                DrawPinnedSurveyTargetLine();
            }
            var colony = MainGameController.Instance?.Colony;
            float dayCost = colony?.Research?.SurveyOverageDaysPerHex() ?? 1f;
            if (MainGamePrologueGlobe.GlobeOpen) return;
            ShowHint(
                "Survey Team ready — click a yellow ? to send the team out (near the on-screen icon if a hill blocks the ray). " +
                $"Up to {maxPaintTiles} hexes are included; extra hexes cost {dayCost:0.##} colony day{(dayCost == 1f ? "" : "s")} each." +
                (colony != null && colony.WantsOrbitalScanCard() ? " Play Orbital Scan to find or pan to a target." : ""));
        }

        /// <summary>Enter paint mode with the card's tile budget and day cost (playtests / legacy).</summary>
        public void BeginPaintMission(int tileBudget, int days)
        {
            if (MainGameSurveyMission.Instance != null && MainGameSurveyMission.Instance.IsSearching)
            {
                ShowHint("Wait for the current Survey Team to finish.");
                return;
            }

            maxPaintTiles = Mathf.Max(MinConfirmTiles, tileBudget);
            missionDays = Mathf.Max(1, days);
            AwaitingMarkPick = false;
            selectedMarkGoal = -1;
            surveyMarkLocked = false;
            pendingStartSearchOnSelectedMark = false;
            CancelPaint();
            ScanMode = true;
            SetSurveyPaintVisuals(true);
            nextPreviewAt = 0f;
            lastPreviewMouse = new Vector2(float.NaN, float.NaN);
            var ctrl = MainGameController.Instance;
            droneTile = ctrl?.Colony != null ? FindHomeLit(ctrl.Colony) : -1;
            if (ctrl != null)
                MainGameSearchedTiles.Instance?.EnsureOverlayReadyPublic(ctrl);
            ShowHint(
                $"Survey Team ready — paint from camp toward a yellow ? (up to {maxPaintTiles} tiles), then click [OK]. " +
                $"~{missionDays} days for a {maxPaintTiles}-hex trail (longer paths take proportionally longer after ✓).");
        }

        void BeginPaintTowardMark(int markTile)
        {
            if (markTile < 0) return;
            int priorGoal = selectedMarkGoal;
            bool switchingTarget = ScanMode && priorGoal >= 0 && priorGoal != markTile;

            AwaitingMarkPick = false;
            selectedMarkGoal = markTile;
            pinSurveyPreviewToSelectedMark = true;
            surveyMarkLocked = true;

            CancelPaint();
            ScanMode = true;
            SetSurveyPaintVisuals(true);
            nextPreviewAt = 0f;
            lastPreviewMouse = new Vector2(float.NaN, float.NaN);

            var ctrl = MainGameController.Instance;
            droneTile = ctrl?.Colony != null ? FindHomeLit(ctrl.Colony) : -1;
            if (ctrl != null)
            {
                MainGameSearchedTiles.Instance?.EnsureOverlayReadyPublic(ctrl);
                MainGamePathGroundOverlay.Instance?.FitBoardIfNeeded(ctrl);
            }

            MainGameIceMarkers.Instance?.PulseTileForSurvey(markTile);

            string change = switchingTarget ? "New target — " : "";
            var colony = ctrl?.Colony;
            float dayCost = colony?.Research?.SurveyOverageDaysPerHex() ?? 1f;
            ShowHint(
                $"{change}Routing trail to the ? — {maxPaintTiles} included; +{dayCost:0.##} day/hex over. Drag to adjust, then [OK] (search time scales with trail length).");
            TrySendTeamToMark(markTile);
            if (pinSurveyPreviewToSelectedMark && selectedMarkGoal >= 0)
                DrawPinnedSurveyTargetLine();
        }

        static void SetSurveyPaintVisuals(bool active)
        {
            EnableRubberBandPreview = active;
            ShowPaintMarkMeshes = active;
        }

        public void NotifySearchFinished()
        {
            ScanMode = false;
            AwaitingMarkPick = false;
            selectedMarkGoal = -1;
            pinSurveyPreviewToSelectedMark = false;
            surveyMarkLocked = false;
            pendingStartSearchOnSelectedMark = false;
            SetSurveyPaintVisuals(false);
            CancelPaint();
        }

        /// <summary>Ice-marker / legacy: add one tile to the paint trail (does not search yet).</summary>
        public void SendDroneToTile(int goalTile) => TryAddPaint(goalTile);

        /// <summary>Confirm paint → Survey Team starts colony-day search on the path.</summary>
        public bool ConfirmPaint() => ConfirmPaint(MinConfirmTiles);

        bool ConfirmPaint(int minimumTiles)
        {
            if (MainGameSurveyMission.Instance != null && MainGameSurveyMission.Instance.IsSearching)
                return false;
            if (route.Count < minimumTiles)
            {
                ShowHint($"Paint at least {minimumTiles} tiles, then click the green [OK].");
                return false;
            }

            var path = new List<int>(route);
            int days = Mathf.CeilToInt(MainGameSurveyMission.SearchDaysForPath(path.Count, maxPaintTiles, missionDays));
            MainGameSearchedTiles.Instance?.PaintTrailTiles(path, immediateGpu: true);
            AwaitingMarkPick = false;
            selectedMarkGoal = -1;
            pinSurveyPreviewToSelectedMark = false;
            surveyMarkLocked = false;
            pendingStartSearchOnSelectedMark = false;
            SetSurveyPaintVisuals(false);
            CancelPaint();
            ScanMode = false;

            var mission = MainGameSurveyMission.Instance
                          ?? new GameObject("MainGameSurveyMission").AddComponent<MainGameSurveyMission>();
            return mission.StartSearch(path, days);
        }

        void ChargeOverBudgetPaintTime(MainGameColony colony)
        {
            float days = colony?.Research?.SurveyOverageDaysPerHex() ?? 1f;
            MainGameTimeLapse.Instance?.AdvanceColonyDays(days);
        }

        /// <summary>Auto-route to ?: advance the day clock once, at most one End Week per click (contract-safe).</summary>
        void ChargeMarkPathOverage(MainGameColony colony, int extraHexes)
        {
            if (extraHexes <= 0) return;
            float dayCost = colony?.Research?.SurveyOverageDaysPerHex() ?? 1f;
            float total = dayCost * extraHexes;
            MainGameTimeLapse.Instance?.AdvanceColonyDays(total, maxEndWeeksThisCall: 1);
        }

        void ShowTrailHint()
        {
            var colony = MainGameController.Instance?.Colony;
            float dayCost = colony?.Research?.SurveyOverageDaysPerHex() ?? 1f;
            int n = route.Count;
            if (n > maxPaintTiles)
            {
                int extra = n - maxPaintTiles;
                ShowHint(n >= MinConfirmTiles
                    ? $"Trail {n} ({maxPaintTiles} included, {extra} over) — {dayCost:0.##} day/hex over. Click [OK] ({MainGameSurveyMission.TripSummary(n)})."
                    : $"Trail {n} ({maxPaintTiles} included) — paint at least {MinConfirmTiles - n} more for [OK]; overage {dayCost:0.##} day/hex.");
                return;
            }

            ShowHint(n >= MinConfirmTiles
                ? $"Trail {n}/{maxPaintTiles} — keep painting, or click the green [OK] to search."
                : $"Trail {n}/{maxPaintTiles} — paint one more touching tile for [OK].");
        }

        public void CancelPaint()
        {
            route.Clear();
            paintStrokeActive = false;
            ClearMarks();
            HidePaintPreview();
        }

        void LateUpdate()
        {
            bool snapLine = pinSurveyPreviewToSelectedMark && selectedMarkGoal >= 0 && !IsFlying
                            && (ScanMode || AwaitingMarkPick);
            if (!MainGameController.IsActive || IsFlying || (!snapLine && (!ScanMode || !EnableRubberBandPreview)))
            {
                HidePaintPreview();
                return;
            }

            bool due = Time.unscaledTime >= nextPreviewAt;
            if (pinSurveyPreviewToSelectedMark)
                due = true;
            if (!due && !MouseMovedSinceLastPreview())
                return;
            nextPreviewAt = Time.unscaledTime + PreviewRefreshSec;
            UpdatePaintPreview();
        }

        bool MouseMovedSinceLastPreview()
        {
            if (Mouse.current == null) return false;
            Vector2 mouse = Mouse.current.position.ReadValue();
            if (float.IsNaN(lastPreviewMouse.x))
                return true;
            return Vector2.SqrMagnitude(mouse - lastPreviewMouse) > 36f;
        }

        void Update()
        {
            if (!MainGameController.IsActive) return;
            if (Mouse.current == null) return;
            if (IsFlying) return;

            if (AwaitingMarkPick)
            {
                // Hover may retarget only until the player has selected the snapped ?.
                if (!surveyMarkLocked
                    && TryHoverSnapSurveyTile(out int hover) && hover != selectedMarkGoal)
                {
                    selectedMarkGoal = hover;
                    pinSurveyPreviewToSelectedMark = true;
                    MainGameIceMarkers.Instance?.PulseTileForSurvey(hover);
                }

                if (Mouse.current.leftButton.wasPressedThisFrame)
                {
                    int pick = -1;
                    if (selectedMarkGoal >= 0)
                        pick = selectedMarkGoal;
                    else if (!(TryHoverQuestionMarkTile(out pick)
                          || TryClickDeposit(out pick)
                          || TryClickIceMarker(out pick)))
                        pick = selectedMarkGoal;

                    if (pick >= 0)
                    {
                        // Owner 2026-11-30 7:30 AM: one click selects the snapped ? and
                        // starts the Survey Team on the trail to it. Do not enter paint
                        // mode, do not warp the mouse, and do not let a later click add
                        // another trail lag.
                        lastCardSnapMark = pick;
                        selectedMarkGoal = pick;
                        pinSurveyPreviewToSelectedMark = true;
                        surveyMarkLocked = true;
                        pendingSurveySnapFrames = 0;
                        pendingStartSearchOnSelectedMark = true;
                        MainGameIceMarkers.Instance?.PulseTileForSurvey(pick);
                        DrawPinnedSurveyTargetLine();

                        var ctrl = MainGameController.Instance;
                        droneTile = ctrl?.Colony != null ? FindHomeLit(ctrl.Colony) : -1;
                        if (ctrl != null)
                            MainGameSearchedTiles.Instance?.EnsureOverlayReadyPublic(ctrl);

                        if (!TrySendTeamToMark(pick))
                        {
                            pendingStartSearchOnSelectedMark = false;
                            ShowHint("Can't send the Survey Team to that ?.");
                        }
                        else if (pendingStartSearchOnSelectedMark && routingMarkTarget < 0)
                        {
                            // Path applied synchronously, but search did not start.
                            pendingStartSearchOnSelectedMark = false;
                            if (route.Count >= 1 && route.Contains(pick))
                                ConfirmPaint(1);
                            else
                            {
                                surveyMarkLocked = false;
                                ShowHint("Can't reach that ? from camp.");
                            }
                        }
                    }

                    else if (!PointerBlocksWorldClick())
                    {
                        ShowHint("Move toward a yellow ? to point the line at it, then click to select that ?.");
                    }
                }
                return;
            }

            if (!ScanMode) return;

            if (Time.unscaledTime >= nextBillboardAt)
            {
                nextBillboardAt = Time.unscaledTime + 0.08f;
                BillboardCheckmark();
            }

            if (Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame)
            {
                ConfirmPaint();
                return;
            }

            if (Mouse.current.rightButton.wasPressedThisFrame)
            {
                if (route.Count > 0)
                {
                    route.RemoveAt(route.Count - 1);
                    RebuildMarks();
                    ShowHint(route.Count == 0
                        ? "Trail cleared — click or drag from the camp or a surveyed path to start again."
                        : route.Count >= MinConfirmTiles
                            ? $"Trail {route.Count}/{maxPaintTiles} — keep painting, or click the green [OK] to search."
                            : $"Trail {route.Count}/{maxPaintTiles} — paint one more tile for [OK].");
                }
                else
                {
                    ShowHint("No trail yet — click or drag from lit ground toward a yellow ?.");
                }
                return;
            }

            if (PointerBlocksWorldClick()) return;

            bool pressed = Mouse.current.leftButton.wasPressedThisFrame;
            bool held = Mouse.current.leftButton.isPressed;
            bool released = Mouse.current.leftButton.wasReleasedThisFrame;

            if (pressed)
            {
                if (TryClickCheckmark())
                {
                    paintStrokeActive = false;
                    ConfirmPaint();
                    return;
                }

                if (TryClickIceMarker(out int iceTile))
                {
                    if (iceTile != selectedMarkGoal || !ScanMode)
                        BeginPaintTowardMark(iceTile);
                    else
                    {
                        paintStrokeActive = true;
                        TryPaintUnderCursor(allowIceMarker: false);
                    }
                    return;
                }

                if (TryClickDeposit(out int depositTile))
                {
                    if (depositTile != selectedMarkGoal || !ScanMode)
                        BeginPaintTowardMark(depositTile);
                    else
                    {
                        paintStrokeActive = true;
                        TryPaintUnderCursor(allowIceMarker: false);
                    }
                    return;
                }

                if (TryResolvePaintTile(allowIceMarker: false, out int paintTile)
                    && !route.Contains(paintTile)
                    && string.IsNullOrEmpty(PaintRefusal(MainGameController.Instance.Colony, paintTile)))
                {
                    paintStrokeActive = true;
                    TryAddPaint(paintTile);
                    return;
                }

                paintStrokeActive = true;
                TryPaintUnderCursor(allowIceMarker: false);
            }
            else if (held && paintStrokeActive)
            {
                if (Time.unscaledTime >= nextPaintDragAt)
                {
                    nextPaintDragAt = Time.unscaledTime + PaintDragIntervalSec;
                    TryPaintUnderCursor(allowIceMarker: false);
                }
            }
            else if (released)
            {
                paintStrokeActive = false;
                FlushPaintOverlayGpu();
                if (route.Count >= MinConfirmTiles)
                    ShowHint(
                        $"Trail {route.Count}/{maxPaintTiles} — keep painting, or click [OK] ({MainGameSurveyMission.TripSummary(route.Count)}).");
                else if (route.Count > 0)
                    ShowHint($"Trail {route.Count}/{maxPaintTiles} — paint at least {MinConfirmTiles} tiles for [OK].");
            }
        }

        void TryPaintUnderCursor(bool allowIceMarker)
        {
            if (TryResolvePaintTile(allowIceMarker, out int tile))
                TryAddPaint(tile);
        }

        bool TryResolvePaintTile(bool allowIceMarker, out int tile)
        {
            tile = -1;
            if (allowIceMarker && TryClickIceMarker(out int markerTile))
            {
                tile = markerTile;
                return true;
            }
            if (TryPickBestPaintTile(out tile))
                return true;
            return false;
        }

        /// <summary>
        /// Combine plane picks, terrain hits, and screen-nearest valid neighbor so uphill paths do not stall at 2 hexes.
        /// </summary>
        bool TryPickBestPaintTile(out int tileIndex)
        {
            tileIndex = -1;
            var ctrl = MainGameController.Instance;
            var colony = ctrl?.Colony;
            Camera cam = ViewCamera();
            if (ctrl == null || colony == null || cam == null || Mouse.current == null)
                return false;

            if (TryPickPaintCell(out Vector2Int underCursor)
                && ctrl.TryGetTileIndex(ColonyTileGrid.CellToWorldOnGround(underCursor), out int direct)
                && string.IsNullOrEmpty(PaintRefusal(colony, direct)))
            {
                tileIndex = direct;
                return true;
            }

            var candidates = new HashSet<Vector2Int>();
            if (TryPickPaintCell(out Vector2Int onCampPlane))
                candidates.Add(onCampPlane);

            if (route.Count > 0 && ctrl.TryGetCell(route[route.Count - 1], out Vector2Int lastCell))
            {
                float trailY = ColonyTileGrid.SampleGroundY(ColonyTileGrid.CellToWorldOnGround(lastCell));
                if (TryPickPaintCellOnPlane(trailY, out Vector2Int onTrailPlane))
                    candidates.Add(onTrailPlane);

                var neighbors = new List<Vector2Int>(6);
                ColonyTileGrid.CollectOrthogonalNeighborCells(lastCell, neighbors);
                for (int i = 0; i < neighbors.Count; i++)
                    candidates.Add(neighbors[i]);
            }
            else if (droneTile >= 0 && ctrl.TryGetCell(droneTile, out Vector2Int homeCell))
            {
                var neighbors = new List<Vector2Int>(6);
                ColonyTileGrid.CollectOrthogonalNeighborCells(homeCell, neighbors);
                for (int i = 0; i < neighbors.Count; i++)
                    candidates.Add(neighbors[i]);
            }

            Vector2 mouse = Mouse.current.position.ReadValue();
            bool haveNear = false;
            foreach (var cell in candidates)
            {
                if (!ctrl.TryGetTileIndex(ColonyTileGrid.CellToWorldOnGround(cell), out int probe)) continue;
                Vector3 w = ColonyTileGrid.CellToWorldOnGround(cell);
                Vector3 sc = cam.WorldToScreenPoint(w + Vector3.up * 0.5f);
                if (sc.z < 0f) continue;
                if (Vector2.Distance(new Vector2(sc.x, sc.y), mouse) <= 96f)
                {
                    haveNear = true;
                    break;
                }
            }

            if (!haveNear && TryPickPaintCell(out Vector2Int planeCell))
                candidates.Add(planeCell);
            float bestPx = float.MaxValue;
            int best = -1;
            foreach (var cell in candidates)
            {
                if (!ctrl.TryGetTileIndex(ColonyTileGrid.CellToWorldOnGround(cell), out int idx)) continue;
                if (!string.IsNullOrEmpty(PaintRefusal(colony, idx))) continue;

                Vector3 world = ColonyTileGrid.CellToWorldOnGround(cell);
                Vector3 screen = cam.WorldToScreenPoint(world + Vector3.up * 0.5f);
                if (screen.z < 0f) continue;
                float px = Vector2.Distance(new Vector2(screen.x, screen.y), mouse);
                if (px >= bestPx) continue;
                bestPx = px;
                best = idx;
            }

            if (best < 0) return false;
            tileIndex = best;
            return true;
        }

        bool TryAddPaint(int tile)
        {
            var ctrl = MainGameController.Instance;
            if (ctrl?.Colony == null || IsFlying) return false;

            string why = PaintRefusal(ctrl.Colony, tile);
            if (!string.IsNullOrEmpty(why))
            {
                bool quiet = why == "Already painted"
                             || (Mouse.current != null && Mouse.current.leftButton.isPressed
                                 && !Mouse.current.leftButton.wasPressedThisFrame);
                if (!quiet)
                    ShowHint(why);
                return false;
            }

            route.Add(tile);
            if (route.Count > maxPaintTiles)
                ChargeOverBudgetPaintTime(ctrl.Colony);
            RebuildMarks();
            var searched = MainGameSearchedTiles.Instance;
            searched?.EnsureOverlayReadyPublic(ctrl);
            searched?.PaintTrailTiles(new[] { tile }, immediateGpu: true);

            ShowTrailHint();
            return true;
        }

        string PaintRefusal(MainGameColony colony, int tile)
        {
            if (tile < 0 || tile >= colony.Board.Tiles.Count)
                return "Off the map.";
            if (route.Contains(tile))
                return "Already painted";

            if (route.Count == 0)
            {
                bool nearHome = droneTile >= 0 && (tile == droneTile || colony.Dist(droneTile, tile) == 1);
                if (!TouchesSurveyed(colony, tile) && !nearHome)
                    return "Start on the camp or on a path you already surveyed.";
                return string.Empty;
            }

            if (colony.Dist(route[route.Count - 1], tile) != 1)
                return "Paint the next tile beside the last one.";

            return string.Empty;
        }

        static bool TouchesSurveyed(MainGameColony colony, int tile)
        {
            if (IsSurveyed(colony, tile)) return true;
            var ctrl = MainGameController.Instance;
            if (ctrl == null || !ctrl.TryGetCell(tile, out Vector2Int cell)) return false;

            var neighbors = new List<Vector2Int>(6);
            ColonyTileGrid.CollectOrthogonalNeighborCells(cell, neighbors);
            for (int i = 0; i < neighbors.Count; i++)
            {
                if (!ctrl.TryGetTileIndex(ColonyTileGrid.CellToWorldOnGround(neighbors[i]), out int n)) continue;
                if (IsSurveyed(colony, n)) return true;
            }
            return false;
        }

        static bool IsSurveyed(MainGameColony colony, int index)
        {
            var t = colony.Board.At(index);
            return t.Lit || t.Revealed || t.Building == MainGameBuildingId.CommandPost;
        }

        void RebuildMarks()
        {
            ClearMarks();
            var ctrl = MainGameController.Instance;
            if (ctrl == null) return;

            if (ShowPaintMarkMeshes)
            {
                var mat = MarkMaterial(new Color(1f, 0.75f, 0.25f, 1f));
                for (int i = 0; i < route.Count; i++)
                {
                    if (!ctrl.TryGetCell(route[i], out Vector2Int cell)) continue;
                    Vector3 pos = ColonyTileGrid.CellToWorldOnGround(cell);
                    pos.y += 0.35f;

                    var mark = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    mark.name = $"SurveyPaint_{route[i]}";
                    mark.transform.position = pos;
                    mark.transform.localScale = new Vector3(3.2f, 0.08f, 3.2f);
                    Object.Destroy(mark.GetComponent<Collider>());
                    mark.GetComponent<MeshRenderer>().sharedMaterial = mat;
                    marks.Add(mark);
                }
            }

            if (route.Count >= MinConfirmTiles)
                SpawnCheckmarkOnLast(ctrl);
        }

        void SpawnCheckmarkOnLast(MainGameController ctrl)
        {
            int last = route[route.Count - 1];
            if (!ctrl.TryGetCell(last, out Vector2Int cell)) return;
            Vector3 pos = ColonyTileGrid.CellToWorldOnGround(cell);
            pos.y += 4.85f;

            checkmarkGo = new GameObject("SurveyCheckmark");
            checkmarkGo.transform.position = pos;
            checkmarkGo.AddComponent<MainGameSurveyCheckClick>();

            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "Pole";
            pole.transform.SetParent(checkmarkGo.transform, false);
            pole.transform.localPosition = new Vector3(0f, -0.75f, 0f);
            pole.transform.localScale = new Vector3(0.08f, 0.65f, 0.08f);
            Object.Destroy(pole.GetComponent<Collider>());
            pole.GetComponent<MeshRenderer>().sharedMaterial = MarkMaterial(new Color(0.1f, 0.45f, 0.2f, 1f));

            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "Disc";
            disc.transform.SetParent(checkmarkGo.transform, false);
            disc.transform.localPosition = Vector3.zero;
            disc.transform.localScale = new Vector3(0.95f, 0.06f, 0.95f);
            Object.Destroy(disc.GetComponent<Collider>());
            disc.GetComponent<MeshRenderer>().sharedMaterial = MarkMaterial(new Color(0.12f, 0.78f, 0.32f, 1f));

            MainGameWorldQuestionLabel.CreateLabel(
                checkmarkGo.transform,
                "OK",
                fontSize: MainGameIceMarkers.MarkerFontSize + 2f,
                color: Color.white,
                childName: "CheckLabel",
                canvasScale: 0.078f,
                localPosition: new Vector3(0f, 0.32f, 0f));

            var clickVol = new GameObject("CheckClick");
            clickVol.transform.SetParent(checkmarkGo.transform, false);
            clickVol.transform.localPosition = Vector3.zero;
            var cap = clickVol.AddComponent<CapsuleCollider>();
            cap.direction = 1;
            cap.radius = 1.15f;
            cap.height = 5.5f;
            cap.center = new Vector3(0f, -2.1f, 0f);

            // No point light — extra pixel pass per frame on the dense planet mesh.
        }

        void ClearMarks()
        {
            for (int i = 0; i < marks.Count; i++)
            {
                if (marks[i] != null) Destroy(marks[i]);
            }
            marks.Clear();
            if (checkmarkGo != null)
            {
                Destroy(checkmarkGo);
                checkmarkGo = null;
            }
        }

        void BillboardCheckmark()
        {
            if (checkmarkGo == null) return;
            var ctrl = MainGameController.Instance;
            if (ctrl != null && route.Count > 0)
            {
                int last = route[route.Count - 1];
                if (ctrl.TryGetCell(last, out Vector2Int cell))
                {
                    Vector3 ground = ColonyTileGrid.CellToWorldOnGround(cell);
                    checkmarkGo.transform.position = ground + Vector3.up * 4.85f;
                }
            }

        }

        static Material paintTrailMat;
        static Material checkPoleMat;
        static Material checkDiscMat;

        static Material MarkMaterial(Color c)
        {
            if (Mathf.Approximately(c.r, 1f) && Mathf.Approximately(c.g, 0.75f))
            {
                if (paintTrailMat != null) return paintTrailMat;
                paintTrailMat = CreateUnlit(c);
                return paintTrailMat;
            }

            if (Mathf.Approximately(c.g, 0.78f))
            {
                if (checkDiscMat != null) return checkDiscMat;
                checkDiscMat = CreateUnlit(c);
                return checkDiscMat;
            }

            if (checkPoleMat != null) return checkPoleMat;
            checkPoleMat = CreateUnlit(c);
            return checkPoleMat;
        }

        static Material CreateUnlit(Color c)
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

        static void ShowHint(string msg)
        {
            GameDevTV.RTS.UI.MainGameHUD.Instance?.ShowNote(new List<string> { msg });
        }

        static bool PointerBlocksWorldClick() => GameDevTV.RTS.UI.UiPlaythroughUtil.PointerBlocksWorldInteraction();

        bool TryClickCheckmark()
        {
            if (checkmarkGo == null || route.Count < MinConfirmTiles) return false;
            return IsMouseNearCheckmark();
        }

        bool IsMouseNearCheckmark()
        {
            Camera cam = ViewCamera();
            if (cam == null || checkmarkGo == null || Mouse.current == null) return false;
            Vector3 world = checkmarkGo.transform.position + Vector3.up * 0.45f;
            Vector3 screen = cam.WorldToScreenPoint(world);
            if (screen.z < 0f) return false;
            Vector2 mouse = Mouse.current.position.ReadValue();
            const float pickPx = 56f;
            return Vector2.Distance(new Vector2(screen.x, screen.y), mouse) <= pickPx;
        }

        bool TryClickIceMarker(out int tileIndex) =>
            TryPickIceTileFromRaycast(out tileIndex) || TryPickIceTileNearCursor(out tileIndex);

        bool TryClickDeposit(out int tileIndex) =>
            TryPickDepositFromRaycast(out tileIndex) || TryPickDepositTileNearCursor(out tileIndex);

        bool TryPickIceTileFromRaycast(out int tileIndex)
        {
            tileIndex = -1;
            Camera cam = ViewCamera();
            if (cam == null || Mouse.current == null) return false;
            Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (!Physics.Raycast(ray, out RaycastHit hit, 1200f, ~0, QueryTriggerInteraction.Ignore))
                return false;
            var ice = hit.collider.GetComponentInParent<MainGameIceMarkerClick>();
            if (ice == null || ice.TileIndex < 0) return false;
            tileIndex = ice.TileIndex;
            return true;
        }

        bool TryPickDepositFromRaycast(out int tileIndex)
        {
            tileIndex = -1;
            var ctrl = MainGameController.Instance;
            Camera cam = ViewCamera();
            if (ctrl == null || cam == null || Mouse.current == null) return false;
            Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (!Physics.Raycast(ray, out RaycastHit hit, 1200f, ~0, QueryTriggerInteraction.Ignore))
                return false;
            var mark = hit.collider.GetComponentInParent<MainGameDepositMark>();
            if (mark == null || !TryTileForSurveyMark(ctrl, mark.GroundPoint, out int tile)) return false;
            tileIndex = tile;
            return true;
        }

        static bool IsSurveyMarkOnScreen(Vector3 screen, Camera cam = null)
        {
            if (screen.z < 0.01f) return false;
            Rect r = cam != null ? cam.pixelRect : new Rect(0f, 0f, Screen.width, Screen.height);
            const float pad = 64f;
            return screen.x >= r.xMin - pad && screen.x <= r.xMax + pad
                   && screen.y >= r.yMin - pad && screen.y <= r.yMax + pad;
        }

        /// <summary>Playtest / CLI probes (hardware mouse often reads 0,0 between eval calls).</summary>
        public Vector2 GetCursorScreenPxForPlaytest() => SurveyCursorScreenPosition();

        Vector2 SurveyCursorScreenPosition()
        {
            if (PlaytestCursorScreenPx.HasValue)
                return PlaytestCursorScreenPx.Value;
            if (Mouse.current != null)
            {
                Vector2 p = Mouse.current.position.ReadValue();
                if (p.sqrMagnitude > 4f)
                    return p;
            }

            return new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        }

        public bool TryGetActiveSurveyMarkScreen(out Vector2 markScreen)
        {
            Vector2 pick = Mouse.current != null
                ? SurveyCardSnapPickReference(Mouse.current.position.ReadValue())
                : new Vector2(Screen.width * 0.5f, Screen.height * 0.55f);
            return TryGetSurveyCardSnapMarkScreen(pick, out markScreen);
        }

        bool TryGetSurveyCardSnapMarkScreen(Vector2 pickReference, out Vector2 markScreen)
        {
            markScreen = default;
            Camera cam = ViewCamera();
            if (cam == null) return false;

            if (MainGameIceMarkers.Instance != null
                && MainGameIceMarkers.Instance.TryGetNearestSurveyBoardTile(out _, out Vector3 world))
            {
                Vector3 screen = cam.WorldToScreenPoint(world + Vector3.up * SurveyObjectiveMarkHeight);
                if (IsSurveyMarkOnScreen(screen, cam))
                {
                    markScreen = new Vector2(screen.x, screen.y);
                    return true;
                }
            }

            if (TryFindNearestQuestionMarkScreenPoint(float.MaxValue, pickReference, out markScreen))
                return true;

            return TryGetPrimaryObjectiveMarkScreen(pickReference, out markScreen);
        }

        bool TryGetSurveyMarkScreenPoint(int tileIndex, out Vector2 screenPoint)
        {
            screenPoint = default;
            Camera cam = ViewCamera();
            if (cam == null || MainGameIceMarkers.Instance == null) return false;
            if (!MainGameIceMarkers.Instance.TryGetSurveyMarkWorld(tileIndex, out Vector3 world)) return false;
            Vector3 screen = cam.WorldToScreenPoint(world);
            if (!IsSurveyMarkOnScreen(screen, cam)) return false;
            screenPoint = new Vector2(screen.x, screen.y);
            return true;
        }

        bool TryHoverSnapSurveyTile(out int tile)
        {
            tile = -1;
            if (MainGameIceMarkers.Instance == null || ViewCamera() == null) return false;
            Vector2 screen = SurveyCursorScreenPosition();
            if (MainGameIceMarkers.Instance.TryGetNearestUnrevealedSurveyTileToScreen(screen, ViewCamera(), out tile))
                return true;
            return MainGameIceMarkers.Instance.TryGetNearestSurveyBoardTile(out tile, out _);
        }

        void WarpGameplayCursorTo(Vector2 screenPt)
        {
            if (Mouse.current != null)
                Mouse.current.WarpCursorPosition(screenPt);
            if (pendingCursorWarp != null)
                StopCoroutine(pendingCursorWarp);
            pendingCursorWarp = StartCoroutine(ConfirmCursorWarp(screenPt));
        }

        IEnumerator ConfirmCursorWarp(Vector2 target)
        {
            for (int i = 0; i < 3; i++)
            {
                yield return null;
                if (Mouse.current != null)
                    Mouse.current.WarpCursorPosition(target);
            }

            pendingCursorWarp = null;
        }

        /// <summary>While Survey Team is armed: hardware mouse picks the nearest ?, pointer stays on ? pixels only.</summary>
        /// <summary>CLI / xdotool harness: run snap ticks without waiting on Unity Updates.</summary>
        public void SnapDiagnosticsFlushFrame(bool force = false)
        {
            UnityEngine.InputSystem.InputSystem.Update();
            TickSurveyMarkPointerSnap(force);
        }

        void TickSurveyMarkPointerSnap(bool force = false, int preferTile = -1)
        {
            UnityEngine.InputSystem.InputSystem.Update();
            if (Mouse.current == null && !PlaytestCursorScreenPx.HasValue) return;

            Vector2 hardware = SurveyCursorScreenPosition();
            if (!force && !float.IsNaN(lastSurveySnapPickMouse.x)
                && Vector2.Distance(hardware, lastSurveySnapPickMouse) < SurveySnapMoveMinPx)
            {
                // Mouse has not moved. Do not re-warp just because the last warp did not settle.
                return;
            }

            lastSurveySnapPickMouse = hardware;
            Vector2 pickRef = SurveyCardSnapPickReference(hardware);
            bool hasMark = preferTile >= 0 && TryGetSurveyMarkScreenPoint(preferTile, out Vector2 markScreen)
                           || TryGetSurveyCardSnapMarkScreen(pickRef, out markScreen);
            float distBefore = hasMark ? Vector2.Distance(hardware, markScreen) : float.MaxValue;

            var probe = new SurveySnapProbeData
            {
                Attempted = true,
                Warped = LastSnapProbe.Warped,
                CursorDistToMarkBeforePx = distBefore,
                CursorDistToMarkAfterPx = distBefore,
                MouseBefore = hardware,
                MouseAfter = hardware,
                MarkScreen = markScreen
            };

            if (!hasMark)
            {
                LastSnapProbe = probe;
                return;
            }

            if (!force && distBefore <= SurveySnapSettlePx)
            {
                probe.Warped = true;
                probe.MouseAfter = markScreen;
                probe.CursorDistToMarkAfterPx = 0f;
                LastSnapProbe = probe;
                return;
            }

            WarpGameplayCursorTo(markScreen);
            Vector2 after = Mouse.current != null ? Mouse.current.position.ReadValue() : markScreen;
            float distAfter = Vector2.Distance(after, markScreen);
            probe.MouseAfter = after;
            probe.CursorDistToMarkAfterPx = distAfter;
            probe.Warped = distAfter <= SurveySnapSettlePx;
            LastSnapProbe = probe;
        }

        /// <summary>Diagnostics / eval harness flush.</summary>
        internal void SnapCursorToQuestionMarkOnCardArm() => TickSurveyMarkPointerSnap(force: true);

        /// <summary>Hand card click leaves the pointer on the bottom bar — pick ? in the play view, not the UI.</summary>
        static Vector2 SurveyCardSnapPickReference(Vector2 cursor)
        {
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                return new Vector2(Screen.width * 0.5f, Screen.height * 0.55f);
            if (cursor.y < Screen.height * 0.32f)
                return new Vector2(Screen.width * 0.5f, Screen.height * 0.55f);
            return cursor;
        }

        /// <summary>CLI / QC: on-screen ? for snap probes (nearest objective).</summary>
        public bool TryGetNearestSurveyMarkScreenPoint(out Vector2 screenPoint)
        {
            screenPoint = default;
            if (TryFindNearestQuestionMarkScreenPoint(float.MaxValue, out Vector2 picked))
            {
                screenPoint = picked;
                return true;
            }

            return TryGetPrimaryObjectiveMarkScreen(out screenPoint);
        }

        /// <summary>Eval harness: run deferred snap retries without waiting on Unity Updates.</summary>
        public void FlushSurveySnapForDiagnostics()
        {
            const int maxSnapAttempts = 32;
            for (int i = 0; i < maxSnapAttempts && pendingSurveySnapFrames > 0; i++)
            {
                TickSurveyMarkPointerSnap(force: true);
                if (LastSnapProbe.Warped)
                    pendingSurveySnapFrames = 0;
            }
        }

        bool TryGetPrimaryObjectiveMarkScreen(out Vector2 screen)
            => TryGetPrimaryObjectiveMarkScreen(SurveyCursorScreenPosition(), out screen);

        bool TryGetPrimaryObjectiveMarkScreen(Vector2 reference, out Vector2 screen)
        {
            screen = default;
            var cam = ViewCamera();
            if (cam == null) return false;

            var iceClicks = MainGameInteractableIndex.IceClicks;
            float bestPx = float.MaxValue;
            Vector2 best = default;
            bool found = false;
            Vector2 mouse = reference;
            for (int c = 0; c < iceClicks.Count; c++)
            {
                var click = iceClicks[c];
                if (click == null || !click.isActiveAndEnabled) continue;
                var colony = MainGameController.Instance?.Colony;
                if (colony != null && !IsUnrevealedQuestionMarkTarget(colony, click.TileIndex)) continue;
                Vector3 clickWorld = click.transform.position;
                Vector3 scr = cam.WorldToScreenPoint(clickWorld);
                if (!IsSurveyMarkOnScreen(scr, cam)) continue;
                float px = Vector2.Distance(new Vector2(scr.x, scr.y), mouse);
                if (px >= bestPx) continue;
                bestPx = px;
                best = new Vector2(scr.x, scr.y);
                found = true;
            }

            if (found)
            {
                screen = best;
                return true;
            }

            if (MainGameIceMarkers.Instance == null
                || !MainGameIceMarkers.Instance.TryGetNearestSurveyBoardTile(out _, out Vector3 objectiveWorld))
                return false;

            objectiveWorld.y += SurveyObjectiveMarkHeight;
            Vector3 screen3 = cam.WorldToScreenPoint(objectiveWorld);
            if (!IsSurveyMarkOnScreen(screen3, cam)) return false;
            screen = new Vector2(screen3.x, screen3.y);
            return true;
        }

        bool TryFindNearestQuestionMarkScreenPoint(float maxPx, out Vector2 screenPoint)
            => TryFindNearestQuestionMarkScreenPoint(maxPx, SurveyCursorScreenPosition(), out screenPoint);

        bool TryFindNearestQuestionMarkScreenPoint(float maxPx, Vector2 referencePoint, out Vector2 screenPoint)
        {
            screenPoint = default;
            var ctrl = MainGameController.Instance;
            Camera cam = ViewCamera();
            if (ctrl == null || cam == null) return false;
            if (Mouse.current == null && !PlaytestCursorScreenPx.HasValue) return false;

            var colony = ctrl.Colony;
            Vector2 mouse = referencePoint;
            float bestPx = float.MaxValue;
            Vector2 bestScreen = default;
            bool found = false;

            var depositMarks = MainGameInteractableIndex.DepositMarks;
            for (int m = 0; m < depositMarks.Count; m++)
            {
                var mark = depositMarks[m];
                if (mark == null || !mark.isActiveAndEnabled) continue;
                if (!TryTileForSurveyMark(ctrl, mark.GroundPoint, out int tile)) continue;
                if (!IsUnrevealedQuestionMarkTarget(colony, tile)) continue;
                Vector3 screen = cam.WorldToScreenPoint(mark.transform.position);
                if (!IsSurveyMarkOnScreen(screen, cam)) continue;
                float px = Vector2.Distance(new Vector2(screen.x, screen.y), mouse);
                if (px > maxPx || px >= bestPx) continue;
                bestPx = px;
                bestScreen = new Vector2(screen.x, screen.y);
                found = true;
            }

            var iceClicks = MainGameInteractableIndex.IceClicks;
            for (int c = 0; c < iceClicks.Count; c++)
            {
                var click = iceClicks[c];
                if (click == null || !click.isActiveAndEnabled) continue;
                int tile = click.TileIndex;
                if (!IsUnrevealedQuestionMarkTarget(colony, tile)) continue;
                Vector3 screen = cam.WorldToScreenPoint(click.transform.position);
                if (!IsSurveyMarkOnScreen(screen, cam)) continue;
                float px = Vector2.Distance(new Vector2(screen.x, screen.y), mouse);
                if (px > maxPx || px >= bestPx) continue;
                bestPx = px;
                bestScreen = new Vector2(screen.x, screen.y);
                found = true;
            }

            if (!found && TryGetPrimaryObjectiveMarkScreen(referencePoint, out Vector2 objective))
            {
                float px = Vector2.Distance(objective, mouse);
                if (px <= maxPx)
                {
                    bestScreen = objective;
                    found = true;
                }
            }

            if (!found) return false;
            screenPoint = bestScreen;
            return true;
        }

        static bool IsUnrevealedQuestionMarkTarget(MainGameColony colony, int tile)
        {
            if (colony == null || tile < 0 || tile >= colony.Board.Tiles.Count) return true;
            var t = colony.Board.At(tile);
            if (t.Feature == MainGameFeature.Ice || t.Feature == MainGameFeature.Glacier)
                return t.DepositLeft > 0 && !t.Revealed;
            return true;
        }

        bool TryPickDepositTileNearCursor(out int tileIndex)
        {
            tileIndex = -1;
            var ctrl = MainGameController.Instance;
            Camera cam = ViewCamera();
            if (ctrl == null || cam == null || Mouse.current == null) return false;

            const float pickPx = 72f;
            float bestPx = float.MaxValue;
            int best = -1;
            Vector2 mouse = Mouse.current.position.ReadValue();
            var depositMarks = MainGameInteractableIndex.DepositMarks;
            for (int m = 0; m < depositMarks.Count; m++)
            {
                var mark = depositMarks[m];
                if (mark == null) continue;
                if (!TryTileForSurveyMark(ctrl, mark.GroundPoint, out int tile)) continue;
                Vector3 screen = cam.WorldToScreenPoint(mark.transform.position);
                if (screen.z < 0f) continue;
                float px = Vector2.Distance(new Vector2(screen.x, screen.y), mouse);
                if (px > pickPx || px >= bestPx) continue;
                bestPx = px;
                best = tile;
            }

            if (best < 0) return false;
            tileIndex = best;
            return true;
        }

        bool TrySendTeamToMark(int target)
        {
            var ctrl = MainGameController.Instance;
            var colony = ctrl?.Colony;
            if (colony == null) return false;

            int start = route.Count > 0 ? route[route.Count - 1] : droneTile;
            if (start < 0) start = FindHomeLit(colony);
            if (start < 0 || target < 0) return false;
            if (target == start || route.Contains(target))
            {
                ShowHint("That ? is already on the trail.");
                return true;
            }

            if (routingMarkTarget == target)
                return true;

            routingMarkTarget = target;
            if (MainGameHexPathQueue.TryFindPathNow(ctrl, colony, start, target, out var syncPath, tryAltGoals: true))
            {
                ApplyMarkPath(target, syncPath, true);
                return true;
            }

            if (DiagnosticForceSynchronousMarkPath)
            {
                ApplyMarkPath(target, null, false);
                return true;
            }

            var queue = MainGameHexPathQueue.Instance
                          ?? new GameObject("MainGameHexPathQueue").AddComponent<MainGameHexPathQueue>();
            queue.RequestMarkPath(this, ctrl, colony, start, target);
            ShowHint("Painting route…");
            return true;
        }

        /// <summary>CLI / diagnostic: order survey team toward a deposit or ice ? tile (real paint pipeline).</summary>
        public bool AutomationOrderMarkTile(int targetTile) => TrySendTeamToMark(targetTile);

        /// <summary>Reset paint mode for repeatable matrix runs.</summary>
        public void AutomationPreparePaintMission()
        {
            if (MainGameSurveyMission.Instance != null && MainGameSurveyMission.Instance.IsSearching)
                MainGameSurveyMission.Instance.AbortForPlaytest();
            CancelPaint();
            BeginPaintMission(MainGameSurveyMission.DefaultTileBudget, MainGameSurveyMission.DefaultDays);
        }

        /// <summary>Diagnostics: preload a multi-segment paint trail without running confirm.</summary>
        public void AutomationSeedPaintRoute(IReadOnlyList<int> tilePath)
        {
            CancelPaint();
            BeginPaintMission(MainGameSurveyMission.DefaultTileBudget, MainGameSurveyMission.DefaultDays);
            if (tilePath == null) return;
            var colony = MainGameController.Instance?.Colony;
            if (colony == null) return;

            for (int i = 0; i < tilePath.Count; i++)
            {
                int tile = tilePath[i];
                if (tile < 0 || route.Contains(tile)) continue;
                if (!string.IsNullOrEmpty(PaintRefusal(colony, tile)))
                {
                    if (route.Count == 0)
                        route.Add(tile);
                    continue;
                }

                route.Add(tile);
            }

            if (route.Count > 0)
            {
                RebuildMarks();
                MainGameSearchedTiles.Instance?.PaintTrailTiles(route, immediateGpu: true);
            }
        }

        /// <summary>Called from <see cref="MainGameHexPathQueue"/> when mark routing finishes.</summary>
        public void ApplyMarkPath(int target, List<int> path, bool ok)
        {
            routingMarkTarget = -1;
            var ctrl = MainGameController.Instance;
            var colony = ctrl?.Colony;
            if (colony == null) return;

            if (!ok || path == null || path.Count < 2)
            {
                if (pendingStartSearchOnSelectedMark)
                {
                    pendingStartSearchOnSelectedMark = false;
                    surveyMarkLocked = false;
                    ShowHint("Can't reach that ? from camp — move toward another ?, then click to select it.");
                }
                else
                {
                    ShowHint("Can't reach that ? from camp — paint closer, then click the ? again.");
                }
                return;
            }

            var painted = new List<int>();
            int overBudget = 0;
            for (int i = 1; i < path.Count; i++)
            {
                int tile = path[i];
                if (route.Contains(tile)) continue;
                if (!string.IsNullOrEmpty(PaintRefusal(colony, tile)))
                    break;
                route.Add(tile);
                if (route.Count > maxPaintTiles)
                    overBudget++;
                painted.Add(tile);
            }

            if (overBudget > 0)
                ChargeMarkPathOverage(colony, overBudget);

            if (painted.Count > 0)
            {
                MainGameSearchedTiles.Instance?.EnsureOverlayReadyPublic(ctrl);
                MainGameSearchedTiles.Instance?.PaintTrailTiles(painted, immediateGpu: true);
            }

            paintStrokeActive = false;
            RebuildMarks();

            if (pendingStartSearchOnSelectedMark)
            {
                pendingStartSearchOnSelectedMark = false;
                if (ok && path != null && route.Count >= 1 && route.Contains(target))
                {
                    ConfirmPaint(1);
                    return;
                }

                surveyMarkLocked = false;
                ShowHint("Can't reach that ? from camp — move toward another ?, then click to select it.");
                if (pinSurveyPreviewToSelectedMark && selectedMarkGoal >= 0)
                    DrawPinnedSurveyTargetLine();
                else
                    HidePaintPreview();
                return;
            }

            ShowTrailHint();
            if (pinSurveyPreviewToSelectedMark && selectedMarkGoal >= 0)
                DrawPinnedSurveyTargetLine();
            else
                HidePaintPreview();
        }

        static bool TryTileForSurveyMark(MainGameController ctrl, Vector3 ground, out int tileIndex)
        {
            tileIndex = -1;
            if (ctrl == null) return false;
            ground.y = ColonyTileGrid.SampleGroundY(ground);
            if (ctrl.TryGetTileIndex(ground, out tileIndex))
                return true;

            Vector2Int cell = ColonyTileGrid.WorldToCell(ground);
            if (ctrl.TryGetTileIndex(ColonyTileGrid.CellToWorldOnGround(cell), out tileIndex))
                return true;

            var colony = ctrl.Colony;
            if (colony == null) return false;

            int best = -1;
            int bestD = int.MaxValue;
            for (int i = 0; i < colony.Board.Tiles.Count; i++)
            {
                if (!ctrl.TryGetCell(i, out Vector2Int c)) continue;
                int d = ColonyTileGrid.HexDistance(cell, c);
                if (d >= bestD) continue;
                bestD = d;
                best = i;
            }
            if (best < 0 || bestD > 2) return false;
            tileIndex = best;
            return true;
        }

        static bool TryHexPathToGoal(MainGameController ctrl, MainGameColony colony, int start, int goal, out List<int> path) =>
            MainGameHexPathQueue.TryFindPathNow(ctrl, colony, start, goal, out path, tryAltGoals: true);

        static int FindHomeLit(MainGameColony c)
        {
            for (int i = 0; i < c.Board.Tiles.Count; i++)
            {
                var t = c.Board.At(i);
                if (t.Building == MainGameBuildingId.CommandPost) return i;
            }
            for (int i = 0; i < c.Board.Tiles.Count; i++)
                if (c.Board.At(i).Lit) return i;
            return c.Board.Tiles.Count > 0 ? 0 : -1;
        }

        static Camera ViewCamera()
        {
            var cam = GameDevTV.RTS.Player.PlayerInput.Instance != null
                ? GameDevTV.RTS.Player.PlayerInput.Instance.GameplayCamera
                : null;
            if (cam != null && cam.enabled) return cam;
            return Camera.main;
        }

        /// <summary>
        /// Hex under cursor: terrain raycast first, then trail/camp plane fallback for flat areas.
        /// </summary>
        bool TryPickPaintCell(out Vector2Int cell)
        {
            if (paintHitsFrame == Time.frameCount && paintHitCellValid)
            {
                cell = paintHitCellCache;
                return true;
            }

            var ctrl = MainGameController.Instance;
            Camera cam = ViewCamera();

            if (TryRaycastPaintGround(cam, out Vector3 ground)
                && ctrl != null
                && TryTileForSurveyMark(ctrl, ground, out int fromTerrain)
                && ctrl.TryGetCell(fromTerrain, out Vector2Int terrainCell))
            {
                cell = terrainCell;
                paintHitsFrame = Time.frameCount;
                paintHitCellCache = cell;
                paintHitCellValid = true;
                return true;
            }

            if (route.Count > 0 && ctrl != null && ctrl.TryGetCell(route[route.Count - 1], out Vector2Int lastCell))
            {
                float trailY = ColonyTileGrid.SampleGroundY(ColonyTileGrid.CellToWorldOnGround(lastCell));
                if (TryPickPaintCellOnPlane(trailY, out cell))
                {
                    paintHitsFrame = Time.frameCount;
                    paintHitCellCache = cell;
                    paintHitCellValid = true;
                    return true;
                }
            }

            if (!TryPickPaintCellOnPlane(PaintPlaneY(), out cell))
            {
                paintHitCellValid = false;
                return false;
            }

            paintHitsFrame = Time.frameCount;
            paintHitCellCache = cell;
            paintHitCellValid = true;
            return true;
        }

        static bool TryRaycastPaintGround(Camera cam, out Vector3 ground)
        {
            ground = default;
            if (cam == null || Mouse.current == null) return false;

            Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
            int count = Physics.RaycastNonAlloc(
                ray, paintRayHits, 800f, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var hit = paintRayHits[i];
                if (hit.collider == null) continue;
                var t = hit.collider.transform;
                if (IsTerrainWrapCopyCollider(hit.collider)) continue;
                if (t.GetComponentInParent<MainGameSurveyCheckClick>() != null) continue;
                if (t.GetComponentInParent<MainGameIceMarkerClick>() != null) continue;
                if (t.GetComponentInParent<BaseBuilding>() != null) continue;
                if (t.GetComponentInParent<LineRenderer>() != null
                    && t.name.IndexOf("Survey", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                if (hit.distance >= bestDist) continue;
                bestDist = hit.distance;
                ground = hit.point;
            }

            return bestDist < float.MaxValue;
        }

        static bool IsTerrainWrapCopyCollider(Collider collider)
        {
            if (collider == null) return false;
            for (Transform t = collider.transform; t != null; t = t.parent)
            {
                string n = t.name;
                if (n.StartsWith("Terrain Ghost", System.StringComparison.Ordinal)
                    || n.StartsWith("BakeMesh", System.StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        static bool TryPickPaintCellOnPlane(float planeY, out Vector2Int cell)
        {
            cell = default;
            Camera cam = ViewCamera();
            if (cam == null || Mouse.current == null) return false;

            var plane = new Plane(Vector3.up, new Vector3(0f, planeY, 0f));
            Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (!plane.Raycast(ray, out float enter)) return false;

            cell = ColonyTileGrid.WorldToCell(ray.GetPoint(enter));
            return true;
        }

        static void FlushPaintOverlayGpu() =>
            MainGamePathGroundOverlay.Instance?.ApplyImmediate();

        float PaintPlaneY()
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null) return 0f;
            int anchor = droneTile >= 0 ? droneTile : FindHomeLit(ctrl.Colony);
            if (anchor < 0 || !ctrl.TryGetCell(anchor, out Vector2Int home)) return 0f;
            Vector3 w = ColonyTileGrid.CellToWorld(home, 0f);
            return ColonyTileGrid.SampleGroundY(w);
        }

        void EnsurePaintPreviewLine()
        {
            if (paintPreviewLine != null) return;
            var go = new GameObject("SurveyRubberBandPreview");
            go.transform.SetParent(transform, false);
            paintPreviewLine = go.AddComponent<LineRenderer>();
            paintPreviewLine.useWorldSpace = true;
            paintPreviewLine.shadowCastingMode = ShadowCastingMode.Off;
            paintPreviewLine.receiveShadows = false;
            paintPreviewLine.numCapVertices = 6;
            paintPreviewLine.numCornerVertices = 4;
            paintPreviewLine.textureMode = LineTextureMode.Stretch;
            var shader = Shader.Find("HDRP/Unlit")
                         ?? Shader.Find("Unlit/Color")
                         ?? Shader.Find("Sprites/Default");
            var mat = new Material(shader);
            if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", PreviewOk);
            else if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", PreviewOk);
            paintPreviewLine.material = mat;
            paintPreviewLine.positionCount = 0;
        }

        void HidePaintPreview()
        {
            if (paintPreviewLine != null)
                paintPreviewLine.positionCount = 0;
            MainGameIceMarkers.Instance?.HideSurveySnapGround();
        }

        void UpdatePaintPreview()
        {
            if (Mouse.current != null)
                lastPreviewMouse = Mouse.current.position.ReadValue();

            if (pinSurveyPreviewToSelectedMark && selectedMarkGoal >= 0)
            {
                DrawPinnedSurveyTargetLine();
                return;
            }

            if (PointerBlocksWorldClick())
            {
                HidePaintPreview();
                return;
            }

            var ctrl = MainGameController.Instance;
            var colony = ctrl?.Colony;
            if (ctrl == null || colony == null)
            {
                HidePaintPreview();
                return;
            }

            int start = route.Count > 0 ? route[route.Count - 1] : droneTile;
            if (start < 0) start = FindHomeLit(colony);
            if (start < 0 || !ctrl.TryGetCell(start, out Vector2Int startCell))
            {
                HidePaintPreview();
                return;
            }

            Vector3 startPos = TileBandPoint(startCell);
            int goalTile = selectedMarkGoal >= 0 ? selectedMarkGoal : -1;
            if (goalTile < 0 && TryHoverQuestionMarkTile(out int markTile))
                goalTile = markTile;
            else if (goalTile < 0 && TryPickBestPaintTile(out int pickTile))
                goalTile = pickTile;
            else if (TryPickPaintCell(out Vector2Int hoverCell)
                     && ctrl.TryGetTileIndex(ColonyTileGrid.CellToWorldOnGround(hoverCell), out int hoverIdx))
                goalTile = hoverIdx;

            Vector3 cursorPos = TryGetMouseBandPoint(out Vector3 raw) ? raw : startPos;

            var stroke = new List<Vector3>(64) { startPos };
            Color color = PreviewBad;
            List<int> path = null;
            bool viable = false;
            if (goalTile >= 0 && goalTile != start)
            {
                var pathQueue = MainGameHexPathQueue.Instance
                                ?? new GameObject("MainGameHexPathQueue").AddComponent<MainGameHexPathQueue>();
                pathQueue.RequestPreviewPath(ctrl, colony, start, goalTile);
                viable = pathQueue.TryGetPreviewPath(start, goalTile, out path) && path != null && path.Count > 1;
            }

            if (viable)
            {
                color = PreviewOk;
                int need = path.Count - 1;
                int room = maxPaintTiles - route.Count;
                if (need > room)
                    color = PreviewOverBudget;

                for (int i = 1; i < path.Count; i++)
                {
                    if (!ctrl.TryGetCell(path[i], out Vector2Int c)) continue;
                    stroke.Add(TileBandPoint(c));
                }

                Vector3 anchor = stroke[stroke.Count - 1];
                Vector3 stretchEnd = cursorPos;
                if (TryHoverQuestionMarkTile(out _) && ctrl.TryGetCell(goalTile, out Vector2Int goalCell))
                    stretchEnd = TileBandPoint(goalCell);

                AppendRubberBand(stroke, anchor, stretchEnd);
            }
            else
                AppendRubberBand(stroke, startPos, cursorPos);

            EnsurePaintPreviewLine();
            float pulse = 0.26f + 0.07f * Mathf.Sin(Time.unscaledTime * 11f);
            paintPreviewLine.widthMultiplier = pulse;
            paintPreviewLine.startColor = color;
            paintPreviewLine.endColor = new Color(color.r, color.g, color.b, color.a * 0.65f);
            if (paintPreviewLine.material != null)
                paintPreviewLine.material.color = color;

            paintPreviewLine.positionCount = stroke.Count;
            for (int i = 0; i < stroke.Count; i++)
                paintPreviewLine.SetPosition(i, stroke[i]);
        }

        static Vector3 TileBandPoint(Vector2Int cell)
        {
            Vector3 p = ColonyTileGrid.CellToWorldOnGround(cell);
            return p + Vector3.up * 0.5f;
        }

        void DrawPinnedSurveyTargetLine()
        {
            var ctrl = MainGameController.Instance;
            var colony = ctrl?.Colony;
            if (ctrl == null || colony == null)
            {
                HidePaintPreview();
                return;
            }

            if (MainGameIceMarkers.Instance == null
                || !MainGameIceMarkers.Instance.TryGetSurveyMarkWorld(selectedMarkGoal, out Vector3 markWorld))
            {
                HidePaintPreview();
                return;
            }

            int camp = FindHomeLit(colony);
            if (camp < 0) camp = droneTile;
            if (camp < 0 || !ctrl.TryGetCell(camp, out Vector2Int campCell))
            {
                HidePaintPreview();
                return;
            }

            Vector3 from = TileBandPoint(campCell);
            Color pinColor = new Color(PreviewOk.r, PreviewOk.g, PreviewOk.b, 1f);
            EnsurePaintPreviewLine();
            paintPreviewLine.widthMultiplier = 0.85f;
            paintPreviewLine.startColor = pinColor;
            paintPreviewLine.endColor = pinColor;
            if (paintPreviewLine.material != null)
                paintPreviewLine.material.color = pinColor;
            paintPreviewLine.positionCount = 2;
            paintPreviewLine.SetPosition(0, from);
            paintPreviewLine.SetPosition(1, markWorld);
            MainGameIceMarkers.Instance.ShowSurveySnapGround(selectedMarkGoal);
        }

        static void AppendRubberBand(List<Vector3> stroke, Vector3 from, Vector3 to)
        {
            if (stroke.Count > 0 && Vector3.SqrMagnitude(stroke[stroke.Count - 1] - from) > 0.0001f)
                stroke.Add(from);

            float dist = Vector3.Distance(from, to);
            float sag = Mathf.Clamp(dist * 0.09f, 0.06f, 2.8f);
            float wobble = Mathf.Sin(Time.unscaledTime * 13f) * Mathf.Clamp(dist * 0.015f, 0.02f, 0.35f);

            for (int i = 1; i <= RubberBandSegments; i++)
            {
                float t = i / (float)RubberBandSegments;
                Vector3 p = Vector3.Lerp(from, to, t);
                p.y -= Mathf.Sin(t * Mathf.PI) * (sag + wobble);
                stroke.Add(p);
            }
        }

        bool TryGetMouseBandPoint(out Vector3 point)
        {
            point = default;
            if (TryRaycastPaintGround(ViewCamera(), out Vector3 ground))
            {
                point = ColonyTileGrid.ApplyGroundY(ground) + Vector3.up * 0.5f;
                return true;
            }
            if (TryPickPaintCell(out Vector2Int cell))
            {
                point = ColonyTileGrid.CellToWorldOnGround(cell) + Vector3.up * 0.5f;
                return true;
            }
            return false;
        }

        bool TryPickIceTileNearCursor(out int tileIndex)
        {
            tileIndex = -1;
            var ctrl = MainGameController.Instance;
            Camera cam = ViewCamera();
            if (ctrl == null || cam == null || Mouse.current == null) return false;

            const float pickPx = 112f;
            float bestPx = float.MaxValue;
            int best = -1;
            Vector2 mouse = Mouse.current.position.ReadValue();
            var iceClicks = MainGameInteractableIndex.IceClicks;
            for (int c = 0; c < iceClicks.Count; c++)
            {
                var click = iceClicks[c];
                if (click == null) continue;
                Vector3 screen = cam.WorldToScreenPoint(click.transform.position);
                if (screen.z < 0f) continue;
                float px = Vector2.Distance(new Vector2(screen.x, screen.y), mouse);
                if (px > pickPx || px >= bestPx) continue;
                bestPx = px;
                best = click.TileIndex;
            }

            if (best < 0) return false;
            tileIndex = best;
            return true;
        }

        bool TryHoverQuestionMarkTile(out int tileIndex)
        {
            tileIndex = -1;
            if (TryPickDepositTileNearCursor(out tileIndex))
                return true;

            var ctrl = MainGameController.Instance;
            Camera cam = ViewCamera();
            if (ctrl == null || cam == null || Mouse.current == null) return false;

            const float pickPx = 112f;
            float bestPx = float.MaxValue;
            int best = -1;
            Vector2 mouse = Mouse.current.position.ReadValue();
            var iceClicks = MainGameInteractableIndex.IceClicks;
            for (int c = 0; c < iceClicks.Count; c++)
            {
                var click = iceClicks[c];
                if (click == null) continue;
                Vector3 screen = cam.WorldToScreenPoint(click.transform.position);
                if (screen.z < 0f) continue;
                float px = Vector2.Distance(new Vector2(screen.x, screen.y), mouse);
                if (px > pickPx || px >= bestPx) continue;
                bestPx = px;
                best = click.TileIndex;
            }

            if (best < 0) return false;
            tileIndex = best;
            return true;
        }

        /// <summary>Ui playthrough: trail touches ice (within one hex of a deposit).</summary>
        public bool PathReachesIceDeposit()
        {
            var colony = MainGameController.Instance?.Colony;
            if (colony == null || route.Count < MinConfirmTiles) return false;
            if (colony.SecondIceSurveyOpen && colony.SecondIceTargetTile() >= 0)
                return colony.ReachesNewIce(route[route.Count - 1]);
            int goal = FindNearestIceGoal(colony);
            if (goal < 0) return false;
            return colony.Dist(route[route.Count - 1], goal) <= 1;
        }

        public bool TryPlaytestNextPaintTowardIce(out int tileIndex)
        {
            tileIndex = -1;
            var ctrl = MainGameController.Instance;
            var colony = ctrl?.Colony;
            if (ctrl == null || colony == null || !ScanMode || IsFlying) return false;

            int start = route.Count > 0 ? route[route.Count - 1] : droneTile >= 0 ? droneTile : FindHomeLit(colony);
            if (start < 0) return false;

            int goal = FindNearestIceGoal(colony);
            if (goal < 0) return false;
            if (!TryHexPathToGoal(ctrl, colony, start, goal, out var path) || path == null || path.Count < 2)
                return false;

            for (int i = 1; i < path.Count; i++)
            {
                int step = path[i];
                if (route.Contains(step)) continue;
                if (!string.IsNullOrEmpty(PaintRefusal(colony, step))) continue;
                tileIndex = step;
                return true;
            }

            return TryPlaytestGreedyPaintStep(ctrl, colony, start, goal, out tileIndex);
        }

        /// <summary>When BFS path steps are already painted, pick any valid neighbor that moves closer to ice.</summary>
        bool TryPlaytestGreedyPaintStep(MainGameController ctrl, MainGameColony colony, int start, int goal,
            out int tileIndex)
        {
            tileIndex = -1;
            if (!ctrl.TryGetCell(start, out Vector2Int startCell)) return false;
            var neighbors = new List<Vector2Int>(6);
            ColonyTileGrid.CollectOrthogonalNeighborCells(startCell, neighbors);

            int best = -1;
            int bestD = int.MaxValue;
            int startDist = colony.Dist(start, goal);
            foreach (var cell in neighbors)
            {
                if (!ctrl.TryGetTileIndex(ColonyTileGrid.CellToWorldOnGround(cell), out int idx)) continue;
                if (!string.IsNullOrEmpty(PaintRefusal(colony, idx))) continue;
                int d = colony.Dist(idx, goal);
                if (d > startDist) continue;
                if (d >= bestD) continue;
                bestD = d;
                best = idx;
            }

            if (best < 0) return false;
            tileIndex = best;
            return true;
        }

        /// <summary>Async mark routing from <see cref="TrySendTeamToMark"/> (playtest polls wait on this).</summary>
        public bool IsRoutingSurveyMark => routingMarkTarget >= 0;

        /// <summary>Playtest / blind bot: after Survey Team card — pick nearest ice ? without a world click.</summary>
        public bool TryPlaytestPickNearestIceMark() => TryPlaytestCommitSnappedSurveyMark();

        /// <summary>HGW-408: Globe SCAN sends the armed Survey Team to this tile through the same locked flow.</summary>
        public bool SendTeamToGlobeTarget(int tile)
        {
            if (!AwaitingMarkPick || tile < 0) return false;
            selectedMarkGoal = tile;
            return TryPlaytestCommitSnappedSurveyMark();
        }

        /// <summary>
        /// Playtest: commit the snapped survey ? using the locked card flow (TrySendTeamToMark), not paint mode.
        /// </summary>
        public bool TryPlaytestCommitSnappedSurveyMark()
        {
            if (IsFlying) return false;
            var ctrl = MainGameController.Instance;
            var colony = ctrl?.Colony;
            if (colony == null) return false;

            if (ScanMode && !AwaitingMarkPick && !surveyMarkLocked
                && colony.AsksForMaterialsMine() && !colony.HasSurveyedMineralsDeposit())
            {
                CancelPaint();
                ArmSurveyFromCard(maxPaintTiles > 0 ? maxPaintTiles : MainGameSurveyMission.DefaultTileBudget,
                    missionDays > 0 ? missionDays : MainGameSurveyMission.DefaultDays);
            }

            if (!AwaitingMarkPick || surveyMarkLocked) return false;

            int pick = selectedMarkGoal;
            if (pick < 0 && MainGameIceMarkers.Instance != null
                && MainGameIceMarkers.Instance.TryGetNearestSurveyBoardTile(out pick, out _))
            {
                selectedMarkGoal = pick;
                pinSurveyPreviewToSelectedMark = true;
            }

            if (pick < 0 && !TryHoverSnapSurveyTile(out pick))
                return false;

            lastCardSnapMark = pick;
            selectedMarkGoal = pick;
            pinSurveyPreviewToSelectedMark = true;
            surveyMarkLocked = true;
            pendingStartSearchOnSelectedMark = true;
            pendingSurveySnapFrames = 0;
            MainGameIceMarkers.Instance?.PulseTileForSurvey(pick);
            DrawPinnedSurveyTargetLine();

            droneTile = ctrl.Colony != null ? FindHomeLit(ctrl.Colony) : -1;
            MainGameSearchedTiles.Instance?.EnsureOverlayReadyPublic(ctrl);

            if (!TrySendTeamToMark(pick))
            {
                pendingStartSearchOnSelectedMark = false;
                surveyMarkLocked = false;
                return false;
            }

            if (pendingStartSearchOnSelectedMark && routingMarkTarget < 0)
            {
                pendingStartSearchOnSelectedMark = false;
                if (route.Count >= 1 && route.Contains(pick))
                    ConfirmPaint(1);
            }

            return true;
        }

        /// <summary>Paint a full valid path toward the nearest ice "?" when the budget allows.</summary>
        public bool TryPlaytestRouteToNearestIceMark()
        {
            var ctrl = MainGameController.Instance;
            var colony = ctrl?.Colony;
            if (ctrl == null || colony == null || !ScanMode || IsFlying) return false;

            int home = FindHomeLit(colony);
            if (home < 0) return false;

            int bestTile = -1;
            int bestD = int.MaxValue;
            int newIce = colony.SecondIceSurveyOpen ? colony.SecondIceTargetTile() : -1;
            var depositMarks = MainGameInteractableIndex.DepositMarks;
            for (int m = 0; m < depositMarks.Count; m++)
            {
                var mark = depositMarks[m];
                if (mark == null) continue;
                if (!TryTileForSurveyMark(ctrl, mark.GroundPoint, out int tile)) continue;
                if (newIce >= 0 && tile != newIce) continue;
                var t = colony.Board.At(tile);
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                int d = colony.Dist(home, tile);
                if (d >= bestD) continue;
                bestD = d;
                bestTile = tile;
            }

            if (bestTile < 0) return false;
            return TrySendTeamToMark(bestTile);
        }

        static int FindNearestIceGoal(MainGameColony colony)
        {
            if (colony.SecondIceSurveyOpen)
            {
                int nu = colony.SecondIceTargetTile();
                if (nu >= 0) return nu;
            }

            int home = FindHomeLit(colony);
            if (home < 0) return -1;
            int best = -1;
            int bestD = int.MaxValue;
            for (int i = 0; i < colony.Board.Tiles.Count; i++)
            {
                var t = colony.Board.At(i);
                if (t.DepositLeft <= 0) continue;
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                if (colony.SecondIceSurveyOpen && colony.Board.FirstIceTiles.Contains(i)) continue;
                int d = colony.Dist(home, i);
                if (d >= bestD) continue;
                bestD = d;
                best = i;
            }
            return best;
        }
    }
}
