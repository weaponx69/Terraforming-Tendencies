using System.Text;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.Diagnostics
{
    /// <summary>Play Mode QC: stress colony, sample FPS, set min/max zoom for ground sharpness checks.</summary>
    public static class MainGameGroundVisualQc
    {
        public const int HeavyBuildingTarget = 200;
        public const int MinAcceptableFps = MainGamePerformanceBudget.MinimumAcceptableFps;

        public static string PrepareHeavyLoad()
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null || !MainGameController.IsActive || ctrl.Colony == null)
                return "error:not_in_prologue";

            if (!Application.isPlaying)
                return "error:not_playing";

            MainGamePerformanceBudget.ApplyIfNeeded();
            var planetCfg = PlanetGenerator.Instance != null
                ? PlanetGenerator.Instance.Config
                : Resources.Load<PlanetConfig>(MainGamePlanetSurfaceBaseline.ResourcePath);
            if (!MainGamePlanetSurfaceBaseline.Validate(planetCfg, out string baselineDrift))
                return $"error:baseline_drift:{baselineDrift}";
            RevealAllTiles(ctrl.Colony);
            ClickOrderDiagnosticWarmup.UnlockWarmupBuildings(ctrl.Colony);
            MainGameGroundVisualTuning.SharpenPlanetTextures(16);

            var path = new System.Collections.Generic.List<int>();
            int home = HomeTile(ctrl.Colony);
            if (home >= 0) path.Add(home);
            int boardSpawned = ClickOrderDiagnosticWarmup.SpawnBuildingClusterPublic(
                ctrl, path, HeavyBuildingTarget, out _);

            int meshSpawned = StressFillWorldMeshes(ctrl, HeavyBuildingTarget);

            for (int i = 0; i < 6; i++)
                MainGameGroundVisualTuning.Tick();
            MainGameGroundVisualTuning.ForceHighQualityForSampling();

            return $"prepared buildings={BaseBuilding.ActiveBuildings.Count} board={boardSpawned} mesh={meshSpawned} " +
                   MainGameGroundVisualTuning.DiagnosticsLine();
        }

        static void RevealAllTiles(MainGameColony colony)
        {
            if (colony == null) return;
            for (int i = 0; i < colony.Board.Tiles.Count; i++)
            {
                var t = colony.Board.At(i);
                t.Revealed = true;
                t.Lit = true;
            }
            MainGameSearchedTiles.Instance?.RefreshAll();
        }

        static int HomeTile(MainGameColony colony)
        {
            for (int i = 0; i < colony.Board.Tiles.Count; i++)
                if (colony.Board.At(i).Building == MainGameBuildingId.CommandPost)
                    return i;
            return colony.Board.Tiles.Count > 0 ? 0 : -1;
        }

        /// <summary>World mesh load independent of hex occupancy (perf QC only).</summary>
        static int StressFillWorldMeshes(MainGameController ctrl, int target)
        {
            var hab = BlueprintDraftManager.GetBuildingSOByName("Habitat");
            if (hab?.Prefab == null) return 0;
            int home = HomeTile(ctrl.Colony);
            if (home < 0 || !ctrl.TryGetCell(home, out var homeCell)) return 0;

            int added = 0;
            for (int ring = 1; BaseBuilding.ActiveBuildings.Count < target && ring < 48; ring++)
            {
                for (int dx = -ring; dx <= ring && BaseBuilding.ActiveBuildings.Count < target; dx++)
                {
                    for (int dz = -ring; dz <= ring && BaseBuilding.ActiveBuildings.Count < target; dz++)
                    {
                        if (Mathf.Abs(dx) != ring && Mathf.Abs(dz) != ring) continue;
                        var cell = new Vector2Int(homeCell.x + dx * 2, homeCell.y + dz * 2);
                        var world = ColonyTileGrid.CellToWorldOnGround(cell);
                        var go = Object.Instantiate(hab.Prefab, world, Quaternion.identity);
                        go.name = $"GroundQcStress_{cell.x}_{cell.y}";
                        if (!go.TryGetComponent(out BaseBuilding building))
                        {
                            Object.Destroy(go);
                            continue;
                        }
                        building.CompleteInstantCardPlace(Owner.Player1, hab);
                        ColonyGroundMesh.Apply(go);
                        MainGamePerformanceBudget.ApplyBuildingVisuals(go);
                        added++;
                    }
                }
            }
            return added;
        }

        public static string SetZoomAndSample(string label)
        {
            var input = GameDevTV.RTS.Player.PlayerInput.Instance;
            if (input == null) return $"{{\"label\":\"{label}\",\"error\":\"no_input\"}}";

            float zoom = label switch
            {
                "close" => input.PlaytestMinZoom,
                "far" => input.PlaytestMaxZoom,
                "mid" => (input.PlaytestMinZoom + input.PlaytestMaxZoom) * 0.5f,
                _ => input.PlaytestZoomDistance
            };
            input.PlaytestSetZoomDistance(zoom);
            var ctrl = MainGameController.Instance;
            if (label == "close" && ctrl != null && ctrl.TryGetCell(HomeTile(ctrl.Colony), out var homeCell))
                GameDevTV.RTS.Player.PlayerInput.FocusCameraOnWorldPosition(ColonyTileGrid.CellToWorldOnHighestGround(homeCell));
            MainGameGroundVisualTuning.ForceHighQualityForSampling();
            for (int i = 0; i < 8; i++)
                MainGameGroundVisualTuning.Tick();

            int fps = MainGameFpsMonitor.LastSecondFps;
            if (fps <= 0)
                fps = Mathf.RoundToInt(1f / Mathf.Max(Time.unscaledDeltaTime, 0.0001f));

            var sb = new StringBuilder();
            sb.Append("{\"label\":\"").Append(label).Append('\"');
            sb.Append(",\"zoom\":").Append(zoom.ToString("0.##"));
            sb.Append(",\"fps\":").Append(fps);
            sb.Append(",\"buildings\":").Append(BaseBuilding.ActiveBuildings.Count);
            sb.Append(",\"tuningLevel\":").Append(MainGameGroundVisualTuning.CurrentLevel);
            sb.Append(",\"diag\":\"").Append(Escape(MainGameGroundVisualTuning.DiagnosticsLine())).Append('"');
            sb.Append('}');
            return sb.ToString();
        }

        static string Escape(string s) => s?.Replace("\\", "\\\\").Replace("\"", "\\\"") ?? "";

        public static string OpeningSnapshot()
        {
            var ctrl = MainGameController.Instance;
            var colony = ctrl?.Colony;
            if (ctrl == null || !MainGameController.IsActive || colony == null)
                return "{\"ok\":false,\"error\":\"not_main_game\"}";

            int home = -1;
            int nearestIce = -1;
            int nearestIceDist = -1;
            for (int i = 0; i < colony.Board.Tiles.Count; i++)
            {
                var t = colony.Board.At(i);
                if (t.Building == MainGameBuildingId.CommandPost) home = i;
                if (t.DepositLeft > 0
                    && (t.Feature == MainGameFeature.Ice || t.Feature == MainGameFeature.Glacier)
                    && !t.Revealed)
                {
                    if (home < 0) continue;
                    int d = colony.Dist(home, i);
                    if (nearestIce < 0 || d < nearestIceDist)
                    {
                        nearestIce = i;
                        nearestIceDist = d;
                    }
                }
            }

            var layout = LandingSiteResourceLayout.ForHomeCell(ctrl.ResolveHomeCell());
            string homeCell = ctrl.TryGetCell(home, out Vector2Int hc)
                ? $"{hc.x},{hc.y}"
                : "?";
            bool contract = colony.ContractCancelled;
            float screenDx = 0f;
            float screenDy = 0f;
            float zoom = 0f;
            var input = GameDevTV.RTS.Player.PlayerInput.Instance;
            var cam = input != null ? input.GameplayCamera : Camera.main;
            if (cam != null)
            {
                Vector3 cpWorld = ctrl.CampCameraWorld();
                if (cpWorld.sqrMagnitude < 0.01f && home >= 0 && ctrl.TryGetCell(home, out Vector2Int homeC))
                    cpWorld = ColonyTileGrid.CellToWorldOnHighestGround(homeC) + Vector3.up * 2.5f;
                Vector3 screen = cam.WorldToScreenPoint(cpWorld);
                screenDx = screen.x - Screen.width * 0.5f;
                screenDy = screen.y - Screen.height * 0.5f;
            }

            if (input != null)
                zoom = MainGameController.IsActive ? input.MainGameSlantZoom : input.PlaytestZoomDistance;
            return "{" +
                   $"\"ok\":true,\"home\":{home},\"homeCell\":\"{homeCell}\",\"nearestIce\":{nearestIce},\"iceDist\":{nearestIceDist}," +
                   $"\"layoutIce\":{layout.PrimaryIceHexDist()}," +
                   $"\"landing\":\"{LandingSiteResourceLayout.ActiveLandingCell.x},{LandingSiteResourceLayout.ActiveLandingCell.y}\"," +
                   $"\"faith\":{colony.Faith},\"week\":{colony.Week},\"cancelled\":{(contract ? "true" : "false")}," +
                   $"\"campScreenDx\":{screenDx:0.#},\"campScreenDy\":{screenDy:0.#},\"zoom\":{zoom:0.##}" +
                   "}";
        }

        public static string RunOrbitalSurveyProbe()
        {
            var colony = MainGameController.Instance?.Colony;
            if (colony == null) return "{\"error\":\"no_colony\"}";
            int faith0 = colony.Faith;
            int week0 = colony.Week;
            string ping = MainGameIceMarkers.Instance?.PingNearestTarget() ?? "no ping";
            MainGameDroneScan.Instance?.AutomationPreparePaintMission();
            if (MainGameIceMarkers.Instance != null
                && MainGameIceMarkers.Instance.TryGetNearestSurveyBoardTile(out int tile, out _))
                MainGameDroneScan.Instance?.AutomationOrderMarkTile(tile);
            return $"{{\"ping\":\"{Escape(ping)}\",\"faithBefore\":{faith0},\"weekBefore\":{week0},\"after\":{OpeningSnapshot()}}}";
        }

        /// <summary>CLI probe: paint to nearest deposit ?, confirm, finish survey, reapply fog — assert "?" stays dismissed.</summary>
        public static string RunSurveyMysteryDismissProbe()
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null || !MainGameController.IsActive || ctrl.Colony == null)
                return "{\"ok\":false,\"error\":\"not_main_game\"}";

            if (!ResolveNearestActiveDepositProbe(ctrl, out int markTile, out SectorNode targetNode, out string nodeType))
                return "{\"ok\":false,\"error\":\"no_active_deposit_mark\"}";

            bool qmBefore = targetNode.questionMarkGO != null && targetNode.questionMarkGO.activeSelf;
            int activeBefore = CountActiveMysteryTargets(ctrl);

            var scan = MainGameDroneScan.Instance
                       ?? new GameObject("MainGameDroneScan_DismissProbe").AddComponent<MainGameDroneScan>();
            bool prevSync = MainGameDroneScan.DiagnosticForceSynchronousMarkPath;
            MainGameDroneScan.DiagnosticForceSynchronousMarkPath = true;
            string error = null;
            bool painted = false;
            bool confirmed = false;
            try
            {
                if (MainGameSurveyMission.Instance != null && MainGameSurveyMission.Instance.IsSearching)
                    MainGameSurveyMission.Instance.AbortForPlaytest();

                scan.AutomationPreparePaintMission();
                painted = scan.AutomationOrderMarkTile(markTile);
                DrainMarkPathQueue(scan);

                if (!painted || scan.PaintCount < MainGameDroneScan.MinConfirmTiles)
                {
                    error = !painted ? "paint_route_failed" : "insufficient_paint_tiles";
                }
                else
                {
                    confirmed = scan.ConfirmPaint();
                    if (!confirmed)
                        error = "confirm_rejected";
                    else
                    {
                        var mission = MainGameSurveyMission.Instance;
                        if (mission != null && mission.IsSearching)
                            mission.FinishOnEndWeek();
                        for (int i = 0; i < 48; i++)
                            MainGameVisionThrottle.TickOneSliceMs();
                        ctrl.ArmResourceFogReapply(2f);
                    }
                }
            }
            finally
            {
                MainGameDroneScan.DiagnosticForceSynchronousMarkPath = prevSync;
            }

            if (error != null)
            {
                return "{" +
                       $"\"ok\":false,\"error\":\"{Escape(error)}\",\"markTile\":{markTile},\"nodeType\":\"{Escape(nodeType)}\"," +
                       $"\"paintCount\":{scan.PaintCount},\"painted\":{(painted ? "true" : "false")}" +
                       "}";
            }

            bool qmAfter = targetNode.questionMarkGO != null && targetNode.questionMarkGO.activeInHierarchy;
            bool explored = targetNode.isExplored;
            bool stillTarget = MainGameResourceFog.IsActiveMysteryTarget(ctrl, targetNode);
            int activeAfter = CountActiveMysteryTargets(ctrl);
            bool pass = explored && !qmAfter && !stillTarget;

            return "{" +
                   $"\"ok\":true,\"pass\":{(pass ? "true" : "false")},\"markTile\":{markTile},\"nodeType\":\"{Escape(nodeType)}\"," +
                   $"\"qmBefore\":{(qmBefore ? "true" : "false")},\"qmAfter\":{(qmAfter ? "true" : "false")}," +
                   $"\"explored\":{(explored ? "true" : "false")},\"stillOrbitalTarget\":{(stillTarget ? "true" : "false")}," +
                   $"\"activeMysteryBefore\":{activeBefore},\"activeMysteryAfter\":{activeAfter}," +
                   $"\"paintCount\":{scan.PaintCount},\"confirmed\":{(confirmed ? "true" : "false")}" +
                   "}";
        }

        static bool ResolveNearestActiveDepositProbe(
            MainGameController ctrl, out int markTile, out SectorNode targetNode, out string nodeType)
        {
            markTile = -1;
            targetNode = null;
            nodeType = "?";
            var colony = ctrl.Colony;
            if (colony == null || SectorManager.Instance?.Sectors == null || SectorManager.Instance.Sectors.Count == 0)
                return false;

            int home = HomeTile(colony);
            int best = -1;
            int bestD = int.MaxValue;
            SectorNode bestNode = null;

            foreach (var node in SectorManager.Instance.Sectors[0].Nodes)
            {
                if (node == null) continue;
                if (!MainGameResourceFog.IsActiveMysteryTarget(ctrl, node)) continue;
                if (!ctrl.TryGetTileIndex(node.position, out int tile)) continue;
                int d = home >= 0 ? colony.Dist(home, tile) : 0;
                if (d >= bestD) continue;
                bestD = d;
                best = tile;
                bestNode = node;
            }

            if (best < 0 || bestNode == null) return false;
            markTile = best;
            targetNode = bestNode;
            nodeType = bestNode.type.ToString();
            return true;
        }

        static int CountActiveMysteryTargets(MainGameController ctrl)
        {
            if (SectorManager.Instance?.Sectors == null) return 0;
            int n = 0;
            foreach (var sector in SectorManager.Instance.Sectors)
            {
                if (sector?.Nodes == null) continue;
                foreach (var node in sector.Nodes)
                {
                    if (MainGameResourceFog.IsActiveMysteryTarget(ctrl, node))
                        n++;
                }
            }

            return n;
        }

        static void DrainMarkPathQueue(MainGameDroneScan scan)
        {
            var pathQueue = MainGameHexPathQueue.Instance
                            ?? new GameObject("MainGameHexPathQueue_Probe").AddComponent<MainGameHexPathQueue>();

            var watchdog = System.Diagnostics.Stopwatch.StartNew();
            while ((scan.IsRoutingMark || pathQueue.HasPendingJobs) && watchdog.ElapsedMilliseconds < 15_000)
                pathQueue.Pump(MainGameHexPathQueue.ExpansionsPerFrame * 8);
        }

        /// <summary>CLI: force contract cancel via End Week, expect GAME OVER overlay.</summary>
        public static string RunContractGameOverProbe()
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null || !MainGameController.IsActive || ctrl.Colony == null)
                return "{\"ok\":false,\"error\":\"not_main_game\"}";

            MainGameGameOverBootstrap.EnsurePresent();
            var colony = ctrl.Colony;
            colony.DebugCancelContract("Playtest: corporation cancelled the contract.");
            ctrl.TryTriggerMainGameContractGameOver();

            bool cancelled = colony.ContractCancelled;
            bool overlay = false;
            var uis = UnityEngine.Object.FindObjectsByType<GameDevTV.RTS.UI.GameOverUI>(FindObjectsInactive.Include);
            for (int i = 0; i < uis.Length; i++)
            {
                if (uis[i] != null && uis[i].IsVisible)
                {
                    overlay = true;
                    break;
                }
            }

            bool pass = cancelled && overlay;
            return "{" +
                   $"\"ok\":true,\"pass\":{(pass ? "true" : "false")},\"contractCancelled\":{(cancelled ? "true" : "false")}," +
                   $"\"gameOverOverlay\":{(overlay ? "true" : "false")}," +
                   $"\"message\":\"{Escape(colony.ContractMessage)}\"" +
                   "}";
        }

        /// <summary>Step 4: second ice target, aquifer ghost after synthetic reveal, ice marker counts.</summary>
        public static string RunStep4IceSurveyAudit()
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null || !MainGameController.IsActive || ctrl.Colony == null)
                return "{\"ok\":false,\"error\":\"not_main_game\"}";

            var colony = ctrl.Colony;
            ctrl.EnsureMinimumIceDeposits(2);
            colony.DebugSetProgress(4, 12);
            colony.RefreshSecondIceTiles();

            int target = colony.SecondIceTargetTile();
            bool targetRevealed = target >= 0 && colony.Board.At(target).Revealed;
            int ghostPad = -1;
            bool padForGhost = target >= 0 && colony.TryFindAquiferPadNearIceForGhost(target, out ghostPad);
            int ghostsBefore = MainGameRevealGhosts.Instance?.ActiveGhostCount ?? 0;
            int iceMarkers = CountIceMarkerObjects();
            int activeMystery = CountActiveMysteryTargets(ctrl);

            if (target >= 0 && !targetRevealed)
            {
                colony.RevealIceTilesForSurvey(new System.Collections.Generic.List<int> { target });
                MainGameIceMarkers.Instance?.OnTileRevealed(target);
                MainGameRevealGhosts.RefreshIceGhostsForRevealedPads();
            }

            int ghostsAfter = MainGameRevealGhosts.Instance?.ActiveGhostCount ?? 0;
            iceMarkers = CountIceMarkerObjects();
            targetRevealed = target >= 0 && colony.Board.At(target).Revealed;
            bool aquiferGhostOk = ghostsAfter > ghostsBefore || (target >= 0 && padForGhost && ghostsAfter > 0);

            return "{" +
                   $"\"ok\":true,\"pass\":{(aquiferGhostOk ? "true" : "false")}," +
                   $"\"step\":{colony.MainGameStep},\"targetIce\":{target},\"targetRevealed\":{(targetRevealed ? "true" : "false")}," +
                   $"\"padForGhost\":{(padForGhost ? "true" : "false")},\"ghostPad\":{ghostPad}," +
                   $"\"ghostsBefore\":{ghostsBefore},\"ghostsAfter\":{ghostsAfter}," +
                   $"\"iceMarkers\":{iceMarkers},\"activeMysteryMarks\":{activeMystery}," +
                   $"\"secondIcePads\":{colony.Board.SecondIceTiles.Count}" +
                   "}";
        }

        static int CountIceMarkerObjects()
        {
            int n = 0;
            var all = UnityEngine.Object.FindObjectsByType<MainGameIceMarkerClick>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].TileIndex >= 0) n++;
            }
            return n;
        }

        /// <summary>Focus camp + close zoom so ? marks and screenshots are on the game board.</summary>
        public static string SurveyCursorSnapProbePrepareView()
        {
            if (!Application.isPlaying || !MainGameController.IsActive)
                return "{\"ok\":false,\"error\":\"not_main_game\"}";

            var ctrl = MainGameController.Instance;
            MainGameDroneScan.PlaytestCursorScreenPx = null;
            MainGameIceMarkers.Instance?.EnsureMarkersForActiveObjectives();

            int objectiveTile = -1;
            Vector3 frameWorld = default;
            bool hasObjective = MainGameIceMarkers.Instance != null
                                && MainGameIceMarkers.Instance.TryGetNearestSurveyBoardTile(out objectiveTile, out frameWorld);
            if (!hasObjective && ctrl != null && ctrl.TryGetCell(HomeTile(ctrl.Colony), out Vector2Int homeCell))
                frameWorld = ColonyTileGrid.CellToWorldOnHighestGround(homeCell);

            var input = GameDevTV.RTS.Player.PlayerInput.Instance;
            if (input != null && frameWorld.sqrMagnitude > 0.01f)
                input.FrameWorldPointForPlaytest(frameWorld);
            input?.GameplayCamera?.Render();

            MainGameGroundVisualTuning.ForceHighQualityForSampling();
            for (int i = 0; i < 12; i++)
                MainGameGroundVisualTuning.Tick();

            var scan = MainGameDroneScan.Instance;
            Vector2 markScreen = default;
            bool hasMark = scan != null && scan.TryGetNearestSurveyMarkScreenPoint(out markScreen);
            return "{" +
                   $"\"ok\":true,\"objectiveTile\":{objectiveTile},\"hasMarkOnScreen\":{(hasMark ? "true" : "false")}," +
                   $"\"markX\":{(hasMark ? markScreen.x.ToString("0.#") : "0")}," +
                   $"\"markY\":{(hasMark ? markScreen.y.ToString("0.#") : "0")}," +
                   $"\"iceClicks\":{MainGameInteractableIndex.IceClicks.Count}," +
                   $"\"zoom\":{(input != null ? input.PlaytestZoomDistance.ToString("0.##") : "0")}" +
                   "}";
        }

        /// <summary>Place hardware cursor just inside snap range of the nearest ? (for CLI screenshots).</summary>
        public static string SurveyCursorSnapProbePlaceNear(float offsetPx = 95f)
        {
            if (!Application.isPlaying || !MainGameController.IsActive)
                return "{\"ok\":false,\"error\":\"not_main_game\"}";

            var scan = MainGameDroneScan.Instance
                       ?? new GameObject("MainGameDroneScan_SnapProbe").AddComponent<MainGameDroneScan>();
            MainGameIceMarkers.Instance?.EnsureMarkersForActiveObjectives();

            if (!scan.TryGetNearestSurveyMarkScreenPoint(out Vector2 mark))
                return "{\"ok\":false,\"error\":\"no_survey_mark_on_screen\"}";

            float off = Mathf.Clamp(offsetPx, 40f, 130f);
            Vector2 place = mark + new Vector2(off * 0.65f, off * 0.55f);
            place.x = Mathf.Clamp(place.x, 0f, Screen.width - 1f);
            place.y = Mathf.Clamp(place.y, 0f, Screen.height - 1f);
            if (UnityEngine.InputSystem.Mouse.current == null)
                return "{\"ok\":false,\"error\":\"no_mouse_device\"}";
            UnityEngine.InputSystem.Mouse.current.WarpCursorPosition(place);
            MainGameDroneScan.PlaytestCursorScreenPx = place;

            float dist = Vector2.Distance(place, mark);
            int clicks = MainGameInteractableIndex.IceClicks.Count;
            return "{" +
                   $"\"ok\":true,\"markX\":{mark.x:0.#},\"markY\":{mark.y:0.#}," +
                   $"\"placeX\":{place.x:0.#},\"placeY\":{place.y:0.#},\"distToMarkPx\":{dist:0.#}," +
                   $"\"iceClicks\":{clicks},\"offsetRequested\":{off:0.#}" +
                   "}";
        }

        /// <summary>Play Survey Team card (same path as the hand) after optional reset.</summary>
        public static string SurveyCursorSnapProbeArmCard()
        {
            if (!Application.isPlaying || !MainGameController.IsActive)
                return "{\"ok\":false,\"error\":\"not_main_game\"}";

            var scan = MainGameDroneScan.Instance;
            if (scan == null)
                return "{\"ok\":false,\"error\":\"no_drone_scan\"}";

            scan.SetScanMode(false);
            if (MainGameSurveyMission.Instance != null && MainGameSurveyMission.Instance.IsSearching)
                MainGameSurveyMission.Instance.AbortForPlaytest();

            Vector2 before = scan.GetCursorScreenPxForPlaytest();
            scan.TryGetNearestSurveyMarkScreenPoint(out Vector2 mark);

            var mission = MainGameSurveyMission.Instance
                          ?? new GameObject("MainGameSurveyMission_SnapProbe").AddComponent<MainGameSurveyMission>();
            mission.BeginFromCard(MainGameSurveyMission.DefaultTileBudget, MainGameSurveyMission.DefaultDays);
            while (scan != null && scan.PendingSurveySnapFramesForDiagnostics > 0)
                scan.FlushSurveySnapForDiagnostics();

            return "{" +
                   $"\"ok\":true,\"awaitingMark\":{(scan.AwaitingMarkPick ? "true" : "false")}," +
                   $"\"mouseBeforeX\":{before.x:0.#},\"mouseBeforeY\":{before.y:0.#}," +
                   $"\"markX\":{mark.x:0.#},\"markY\":{mark.y:0.#}" +
                   "}";
        }

        /// <summary>Let deferred snap retries run (2 frames) then return measurements.</summary>
        public static string SurveyCursorSnapProbeMeasureAfterFrames()
        {
            if (!Application.isPlaying || !MainGameController.IsActive)
                return "{\"ok\":false,\"error\":\"not_main_game\"}";

            MainGameDroneScan.Instance?.FlushSurveySnapForDiagnostics();

            var snap = MainGameDroneScan.LastSnapProbe;
            Vector2 mouseNow = snap.Warped
                ? snap.MouseAfter
                : (MainGameDroneScan.Instance != null
                    ? MainGameDroneScan.Instance.GetCursorScreenPxForPlaytest()
                    : snap.MouseAfter);
            float distNow = snap.MarkScreen != default
                ? Vector2.Distance(mouseNow, snap.MarkScreen)
                : snap.CursorDistToMarkAfterPx;

            bool nearPass = snap.Warped && distNow <= 56f;
            return "{" +
                   $"\"ok\":true,\"passNear\":{(nearPass ? "true" : "false")},\"warped\":{(snap.Warped ? "true" : "false")}," +
                   $"\"distBeforePx\":{snap.CursorDistToMarkBeforePx:0.#},\"distAfterPx\":{distNow:0.#}," +
                   $"\"mouseAfterX\":{mouseNow.x:0.#},\"mouseAfterY\":{mouseNow.y:0.#}," +
                   $"\"markX\":{snap.MarkScreen.x:0.#},\"markY\":{snap.MarkScreen.y:0.#}," +
                   $"\"awaitingMark\":{(MainGameDroneScan.Instance != null && MainGameDroneScan.Instance.AwaitingMarkPick ? "true" : "false")}" +
                   "}";
        }

        public static string SurveyCursorSnapProbePlaceFar(float farPx = 420f)
        {
            if (!Application.isPlaying || !MainGameController.IsActive)
                return "{\"ok\":false,\"error\":\"not_main_game\"}";

            var scan = MainGameDroneScan.Instance;
            if (scan == null || UnityEngine.InputSystem.Mouse.current == null)
                return "{\"ok\":false,\"error\":\"no_scan_or_mouse\"}";

            scan.SetScanMode(false);
            MainGameIceMarkers.Instance?.EnsureMarkersForActiveObjectives();
            if (!scan.TryGetNearestSurveyMarkScreenPoint(out Vector2 mark))
                return "{\"ok\":false,\"error\":\"no_mark\"}";

            float off = Mathf.Max(200f, farPx);
            Vector2 place = mark + new Vector2(off, off * 0.35f);
            place.x = Mathf.Clamp(place.x, 0f, Screen.width - 1f);
            place.y = Mathf.Clamp(place.y, 0f, Screen.height - 1f);
            UnityEngine.InputSystem.Mouse.current.WarpCursorPosition(place);
            MainGameDroneScan.PlaytestCursorScreenPx = place;
            float dist = Vector2.Distance(place, mark);

            return "{" +
                   $"\"ok\":true,\"placeX\":{place.x:0.#},\"placeY\":{place.y:0.#},\"distToMarkPx\":{dist:0.#}" +
                   "}";
        }

        /// <summary>Far from ? but still arms Survey — should snap onto the mark (hand-click path).</summary>
        public static string SurveyCursorSnapProbeMeasureFar()
        {
            var snap = MainGameDroneScan.LastSnapProbe;
            bool passFar = snap.Warped && snap.CursorDistToMarkAfterPx <= 56f;
            return "{" +
                $"\"ok\":true,\"passFar\":{(passFar ? "true" : "false")},\"warped\":{(snap.Warped ? "true" : "false")}," +
                $"\"distBeforePx\":{snap.CursorDistToMarkBeforePx:0.#},\"distAfterPx\":{snap.CursorDistToMarkAfterPx:0.#}" +
                "}";
        }

        /// <summary>Place cursor on the hand bar like a real Survey Team click.</summary>
        public static string SurveyCursorSnapProbePlaceHandBar()
        {
            if (!Application.isPlaying || !MainGameController.IsActive)
                return "{\"ok\":false,\"error\":\"not_main_game\"}";

            Vector2 place = new Vector2(Screen.width * 0.42f, Screen.height * 0.12f);
            if (UnityEngine.InputSystem.Mouse.current == null)
                return "{\"ok\":false,\"error\":\"no_mouse\"}";
            UnityEngine.InputSystem.Mouse.current.WarpCursorPosition(place);
            MainGameDroneScan.PlaytestCursorScreenPx = place;
            return "{" +
                   $"\"ok\":true,\"placeX\":{place.x:0.#},\"placeY\":{place.y:0.#},\"handBar\":true" +
                   "}";
        }

        public static string SurveyCursorSnapProbeMeasureHandBar()
        {
            var snap = MainGameDroneScan.LastSnapProbe;
            float dist = snap.CursorDistToMarkAfterPx;
            bool passHand = snap.Warped && dist <= 56f && snap.CursorDistToMarkBeforePx > 80f;
            return "{" +
                   $"\"ok\":true,\"passHand\":{(passHand ? "true" : "false")},\"warped\":{(snap.Warped ? "true" : "false")}," +
                   $"\"distBeforePx\":{snap.CursorDistToMarkBeforePx:0.#},\"distAfterPx\":{dist:0.#}" +
                   "}";
        }

        /// <summary>Play Survey Team from the hand (same as bottom-bar click).</summary>
        public static string SurveySnapPlayTeamCardFromHand()
        {
            if (!Application.isPlaying || !MainGameController.IsActive)
                return "{\"ok\":false,\"error\":\"not_main_game\"}";

            var deck = CardDeckController.Instance;
            if (deck == null)
                return "{\"ok\":false,\"error\":\"no_deck\"}";

            MainGameDroneScan.PlaytestCursorScreenPx = null;
            for (int i = 0; i < deck.Hand.Count; i++)
            {
                if (deck.Hand[i] is ScoutingCardSO scout
                    && scout.scoutingType == ScoutingCardSO.ScoutingType.SurveyDrone)
                {
                    deck.PlayCard(i);
                    bool armed = MainGameDroneScan.Instance != null
                                 && MainGameDroneScan.Instance.AwaitingMarkPick;
                    return $"{{\"ok\":true,\"handIndex\":{i},\"awaitingMark\":{(armed ? "true" : "false")}}}";
                }
            }

            return "{\"ok\":false,\"error\":\"no_survey_card_in_hand\"}";
        }

        /// <summary>Hardware / xdotool pointer vs nearest survey mark (no fake playtest cursor).</summary>
        public static string SurveySnapPointerStateProbe()
        {
            if (!Application.isPlaying || !MainGameController.IsActive)
                return "{\"ok\":false,\"error\":\"not_main_game\"}";

            var scan = MainGameDroneScan.Instance;
            if (scan == null)
                return "{\"ok\":false,\"error\":\"no_scan\"}";

            if (UnityEngine.InputSystem.Mouse.current == null)
                return "{\"ok\":false,\"error\":\"no_mouse\"}";

            UnityEngine.InputSystem.InputSystem.Update();
            Vector2 mouse = UnityEngine.InputSystem.Mouse.current.position.ReadValue();
            bool hasMark = scan.TryGetActiveSurveyMarkScreen(out Vector2 mark);
            float dist = hasMark ? Vector2.Distance(mouse, mark) : float.MaxValue;
            var snap = MainGameDroneScan.LastSnapProbe;
            float snapDist = snap.CursorDistToMarkAfterPx;
            bool onMark = hasMark && (dist <= 8f || (snap.Warped && snapDist <= 8f));
            return "{" +
                   $"\"ok\":true,\"awaitingMark\":{(scan.AwaitingMarkPick ? "true" : "false")}," +
                   $"\"hasMark\":{(hasMark ? "true" : "false")},\"onMark\":{(onMark ? "true" : "false")}," +
                   $"\"mouseX\":{mouse.x:0.#},\"mouseY\":{mouse.y:0.#}," +
                   $"\"markX\":{(hasMark ? mark.x.ToString("0.#") : "0")}," +
                   $"\"markY\":{(hasMark ? mark.y.ToString("0.#") : "0")},\"distPx\":{dist:0.#}," +
                   $"\"snapWarped\":{(snap.Warped ? "true" : "false")},\"snapDistPx\":{snapDist:0.#}" +
                   "}";
        }

        /// <summary>After xdotool / OS pointer move — flush snap ticks (CLI has no Update between evals).</summary>
        public static string SurveySnapFlushAfterPointerMove(int frames = 8)
        {
            if (!Application.isPlaying || !MainGameController.IsActive)
                return "{\"ok\":false,\"error\":\"not_main_game\"}";

            var scan = MainGameDroneScan.Instance;
            if (scan == null)
                return "{\"ok\":false,\"error\":\"no_scan\"}";

            frames = Mathf.Clamp(frames, 1, 30);
            for (int i = 0; i < frames; i++)
                scan.SnapDiagnosticsFlushFrame(i == frames - 1);

            return SurveySnapPointerStateProbe();
        }

        /// <summary>Unity bottom-left screen → xdotool absolute (Play Mode view).</summary>
        public static string SurveySnapUnityScreenToXdotool(float unityX, float unityY)
        {
            int x = Mathf.RoundToInt(unityX);
            int y = Mathf.RoundToInt(Screen.height - unityY);
#if UNITY_EDITOR
            if (MainGameUiPlaythrough.TryPlayViewScreenOrigin(out int ox, out int oy))
            {
                x += ox;
                y += oy;
            }
#endif
            return $"{{\"ok\":true,\"x\":{x},\"y\":{y},\"unityX\":{unityX:0.#},\"unityY\":{unityY:0.#}}}";
        }

        /// <summary>Far corner inside the game view for approach snap test (not on the mark).</summary>
        public static string SurveySnapFarCornerUnityScreen()
        {
            float ux = Screen.width * 0.88f;
            float uy = Screen.height * 0.82f;
            return SurveySnapUnityScreenToXdotool(ux, uy);
        }

        /// <summary>Single JSON summary for the iterate harness.</summary>
        public static string SurveyCursorSnapProbeSummary(string nearJson, string farJson)
        {
            bool nearOk = nearJson != null && nearJson.IndexOf("\"passNear\":true", System.StringComparison.Ordinal) >= 0;
            bool farOk = farJson != null && farJson.IndexOf("\"passFar\":true", System.StringComparison.Ordinal) >= 0;
            return "{" +
                   $"\"ok\":true,\"pass\":{(nearOk && farOk ? "true" : "false")},\"nearOk\":{(nearOk ? "true" : "false")},\"farOk\":{(farOk ? "true" : "false")}" +
                   "}";
        }
    }
}