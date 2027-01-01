using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.UI;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Default run owner: Unreal-style MainGame. When present and enabled, Colony Acts must not BeginRun.
    /// </summary>
    public class MainGameController : MonoBehaviour
    {
        public static MainGameController Instance { get; private set; }

        public static bool IsMainGamePlayScene()
        {
            string name = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            return name.IndexOf("MainGame", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsActive => Instance != null && Instance.isActiveAndEnabled;

        public MainGameColony Colony { get; private set; }

        /// <summary>Maps MainGameBoardState tile index → axial hex cell.</summary>
        readonly List<Vector2Int> indexToCell = new();

        readonly Dictionary<Vector2Int, int> cellToIndex = new();

        bool syncedFromPlanet;
        bool handSeeded;
        bool openingBriefingShown;
        bool refreshingHand;
        bool prologueVictoryCelebrated;
        bool contractGameOverShown;
        float nextAutosaveAt = 300f;
        GameObject commandPostVisual;

        /// <summary>The seated Starship Command Post in the camp view (null before it is seated). Read by the supply-drop pod.</summary>
        public GameObject CommandPostObject => commandPostVisual;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureExists()
        {
            if (GameDevTV.RTS.Utilities.TTFastBoot.InBootScene) return; // web fast boot: the Boot title scene runs no game helpers (replayed when MainGame loads)
            if (Object.FindAnyObjectByType<MainGameController>() != null) return;
            var go = new GameObject("MainGameController");
            go.AddComponent<MainGameController>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            Colony ??= MainGameColony.CreateLanding();
            MainGameHorizontalSlice.RequestFromEnvironment();
        }

        void OnEnable()
        {
            PlanetGenerator.OnPlanetGenerated += HandlePlanetGenerated;
            CardDeckController.OnHandChanged += HandleDeckChanged;
            if (Application.isPlaying)
            {
                MainGameHandStripBootstrap.EnsureExists();
                MainGamePauseMenuBootstrap.EnsureExists();
                PlayerInput.EnsureOnMainCameraForSlice();
                MainGamePerformanceBudget.ApplyIfNeeded();
            }
        }

        void OnDisable()
        {
            PlanetGenerator.OnPlanetGenerated -= HandlePlanetGenerated;
            CardDeckController.OnHandChanged -= HandleDeckChanged;
        }

        void Start()
        {
            Colony ??= MainGameColony.CreateLanding();
            MainGameGameOverBootstrap.EnsurePresent();
            TrySyncWhenReady();
        }

        void Update()
        {
            TrySyncWhenReady();
            TryApplyPendingLoad();
            TrySeedHand();
            TryOpeningBriefing();
            TryShowSlotNotice();
            if (IsActive && Colony != null && !Colony.ContractCancelled && Time.unscaledTime >= nextAutosaveAt)
            {
                nextAutosaveAt = Time.unscaledTime + 300f;
                MainGameSaveSlots.SaveAutosave("5-min autosave", showToast: true);
            }
#if UNITY_EDITOR
            if (MainGameHorizontalSlice.TourActive
                && UnityEngine.InputSystem.Keyboard.current != null
                && UnityEngine.InputSystem.Keyboard.current.f10Key.wasPressedThisFrame)
                MainGameHorizontalSlice.AdvanceChapter(this);
#endif
        }

        internal void SuppressOpeningBriefingForTour() => openingBriefingShown = true;

        /// <summary>Continue from the main menu: say plainly that a saved slot does not restore the colony yet.</summary>
        void TryShowSlotNotice()
        {
            if (string.IsNullOrEmpty(MainGameSaveSlots.PendingNotice) || !openingBriefingShown) return;
            var hud = GameDevTV.RTS.UI.MainGameHUD.Instance;
            if (hud == null || hud.BriefingBlocksClicks) return;
            string notice = MainGameSaveSlots.PendingNotice;
            MainGameSaveSlots.PendingNotice = null;
            hud.ShowNote(new System.Collections.Generic.List<string> { notice });
        }

        void TryOpeningBriefing()
        {
            if (openingBriefingShown || !syncedFromPlanet || Colony == null) return;
            // Main menu boots the scene under it; wait until LAND / Continue so Mara does not speak on the title screen.
            if (GameDevTV.RTS.UI.MainMenuUI.IsOpen) return;
            if (GameDevTV.RTS.UI.MainGameHUD.Instance == null) return;
            openingBriefingShown = true;
            GameDevTV.RTS.UI.MainGameHUD.Instance.ShowOpeningBriefing();
        }

        void HandleDeckChanged()
        {
            // BlueprintDraftUI / Acts seating may refill after us — reclaim MainGame hand.
            if (refreshingHand || ignoreNextDeckChanged || !IsActive || !syncedFromPlanet || Colony == null)
                return;
            if (!HandLooksWrongForMainGame()) return;
            RefreshHandUnlocks();
        }

        /// <summary>Set while our own RebuildMainGameHand fires OnHandChanged (avoid feedback loops).</summary>
        internal static bool ignoreNextDeckChanged;

        bool HandLooksWrongForMainGame()
        {
            var deck = CardDeckController.Instance;
            if (deck?.Hand == null || Colony == null) return true;

            bool hasSurvey = false;
            // Survey + Orbital Scan + Research are seated outside unlock/mine lists.
            int maxAllowed = Colony.Unlocked.Count + Colony.KnownResources.Count + 3 + MainGameColony.ProjectCardsInHand + 1; // +1 Outbreak Protocol
            if (deck.Hand.Count > maxAllowed) return true;
            if (deck.Hand.Count == 0)
            {
                Colony.ObjectiveText(out _, out bool wantSurveyEmpty);
                if (wantSurveyEmpty) return true;
            }

            bool surveying = MainGameSurveyMission.Instance != null
                && MainGameSurveyMission.Instance.IsSearching;

            foreach (var card in deck.Hand)
            {
                if (card == null) continue;
                if (card is ScoutingCardSO scout
                    && scout.scoutingType == ScoutingCardSO.ScoutingType.SurveyDrone)
                {
                    hasSurvey = true;
                    continue;
                }
                if (card is ScoutingCardSO orbital
                    && orbital.scoutingType == ScoutingCardSO.ScoutingType.OrbitalScan)
                    continue;
                if (card is ResearchCardSO || card is PlanetProjectCardSO || card is OutbreakProtocolCardSO)
                    continue;
                if (MainGameCardMap.TryGetMainGameId(card, out var id)
                    && (Colony.Unlocked.Contains(id) || id == MainGameBuildingId.CommandPost))
                    continue;
                // Mine cards for Survey-uncovered typed deposits.
                if (card is UnlockBuildingCardSO unlock
                    && unlock.buildingToUnlock != null
                    && DiscoverySystem.TryGetMineResourceType(unlock.buildingToUnlock, out string mineType)
                    && MainGameResourceIdUtil.TryParse(mineType, out var resId)
                    && Colony.KnowsResource(resId))
                    continue;
                return true; // foreign Acts card
            }

            if (!hasSurvey && !surveying)
            {
                Colony.ObjectiveText(out _, out bool wantSurvey);
                if (wantSurvey) return true;
            }
            return false;
        }

        void TrySyncWhenReady()
        {
            if (syncedFromPlanet) return;
            if (PlanetGenerator.Instance == null) return;
            if (SectorManager.Instance == null || SectorManager.Instance.Sectors == null
                || SectorManager.Instance.Sectors.Count == 0)
                return;
            try
            {
                HandlePlanetGenerated();
            }
            catch (System.Exception ex)
            {
                Debug.LogError("[MainGameController] Boot step failed: " + ex.Message);
                if (Colony != null && Colony.Board.Tiles.Count > 16)
                    syncedFromPlanet = true;
            }
        }

        float nextHandAuditTime;
        int lastHandUnlockSig;

        int HandUnlockSignature()
        {
            unchecked
            {
                int h = Colony.MainGameStep * 31 + Colony.Unlocked.Count;
                h = h * 31 + Colony.KnownResources.Count;
                h = h * 31 + (Colony.SecondIceObjectiveFound ? 1 : 0);
                h = h * 31 + (Colony.HasSurveyedMineralsDeposit() ? 1 : 0);
                return h;
            }
        }

        void TrySeedHand()
        {
            if (!syncedFromPlanet || Colony == null) return;
            var deck = CardDeckController.Instance;
            if (deck == null || deck.MasterDeck == null || deck.MasterDeck.Count == 0) return;
            if (handSeeded)
            {
                if (Time.unscaledTime < nextHandAuditTime) return;
                nextHandAuditTime = Time.unscaledTime + 0.5f;
                // HGW-407: a find made mid-survey (ice, Minerals) seats its card right away instead of at the next refresh.
                int sig = HandUnlockSignature();
                if (sig != lastHandUnlockSig)
                {
                    lastHandUnlockSig = sig;
                    RefreshHandUnlocks();
                    lastHandUnlockSig = HandUnlockSignature();
                    return;
                }
                if (!HandLooksWrongForMainGame()) return;
                // Wrong hand usually means Acts deck wiring caught up once — not every frame.
                if (Time.frameCount == lastHandWrongFrame) return;
                lastHandWrongFrame = Time.frameCount;
            }
            RefreshHandUnlocks();
            handSeeded = true;
        }

        int lastHandWrongFrame = -1;

        void OnApplicationQuit()
        {
            if (IsActive && Colony != null && !Colony.ContractCancelled)
                MainGameSaveSlots.SaveAutosave("quit", showToast: false);
        }

        void OnDestroy()
        {
            MainGameOrganicDistrictVisuals.Clear();
            if (Instance == this) Instance = null;
        }

        void HandlePlanetGenerated()
        {
            SectorManager.EnsureExists();
            PlanetGenerator.Instance?.EnsureSectorResourceNodesPlaced();
            LandingSiteResourceLayout.EnsureMainGameLandingChosen();
            PlanetGenerator.Instance?.ApplyMainGameTerrainReliefAfterLanding();
            try
            {
            MainGameHandStripBootstrap.EnsureExists();
            MainGamePauseMenuBootstrap.EnsureExists();
            if (Application.isPlaying && IsMainGamePlayScene())
                GameDevTV.RTS.UI.MainGamePlanetMapUI.Ensure(); // Planet Map button (PK item 18 phase 1)
            PlayerInput.EnsureOnMainCameraForSlice();
            PlanetGenerator.Instance?.ApplyAuthoredOrGradientSurface();
            MainGamePlanetSurfaceBaseline.AssertOnMainGameBoot(PlanetGenerator.Instance);
            PlayerInput.Instance?.RefreshMainGameCameraAfterPlanet();
            SyncBoardFromPlanet();
            var homeCell = ResolveHomeCell();
            int hexRadius = ComputePatchHexRadiusClamped(homeCell, maxVisualRadius: 32, minVisualRadius: 22);
            HexGridManager.Instance?.GenerateLocalHexDisk(homeCell, hexRadius);
            Colony.StartMainGame();
            string ledgerNote = Colony.ApplyPendingLedgerPerks();
            if (ledgerNote.Length > 0) MainGameSaveSlots.PendingNotice = ledgerNote;
            syncedFromPlanet = Colony.Board.Tiles.Count > 16;
            handSeeded = false;
            if (MainGameDroneScan.Instance == null)
                new GameObject("MainGameDroneScan").AddComponent<MainGameDroneScan>();
            if (MainGameTimeLapse.Instance == null)
                gameObject.AddComponent<MainGameTimeLapse>();
            TrySeedHand();
            MainGamePerformanceBudget.RefreshPlanetRendering();
            GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(Colony);
            Object.FindAnyObjectByType<GameDevTV.RTS.UI.Containers.BottomBarActionsUI>()
                ?.ApplyMainGameCompactLayout();
            HexGridManager.Instance?.RefreshAllOutlineVisibility();
            // Floating "?" over unrevealed ice — without these the objective text is meaningless.
            if (MainGameIceMarkers.Instance == null)
                new GameObject("MainGameIceMarkers").AddComponent<MainGameIceMarkers>();
            if (MainGameSearchedTiles.Instance == null)
                new GameObject("MainGameSearchedTiles").AddComponent<MainGameSearchedTiles>();
            // One dot per colonist, at their job (not walking avatars).
            if (MainGameColonistDots.Instance == null)
                new GameObject("MainGameColonistDots").AddComponent<MainGameColonistDots>();
            ApplySliceRenderingPerformanceDefaults();
            PlanetGenerator.Instance?.ApplyAuthoredOrGradientSurface();
            MainGameSearchedTiles.Instance?.Clear();
            MainGameRevealGhosts.ResetSession();
            MainGameBuildingRegistry.Invalidate();
            MainGameIceMarkers.Instance.RebuildAll();
            MainGameWorldQuestionLabel.UpgradeAllSectorQuestionMarks();
            MainGameIceMarkers.Instance.EnsureMarkersForActiveObjectives();
            MainGameSearchedTiles.Instance.RefreshAll();
            ArmResourceFogReapply(4f);
            // MainGame: Command Post only — despawn Acts free gather drones.
            DespawnAutoGatherDronesNearHome();
            // No wall-clock meteor waves during MainGame.
            GameDevTV.RTS.Environment.NaturalEventManager.StopAssaultIfAny();
            GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
            Debug.Log($"[MainGameController] MainGame started (tiles={Colony.Board.Tiles.Count}, Acts archived).");
            bool horizontalSlice = MainGameHorizontalSlice.ShouldApply;
            if (!horizontalSlice && !MainGamePerfScenario.ShouldApply)
            {
                GameDevTV.RTS.UI.MainGameHUD.Instance?.ShowNote(new System.Collections.Generic.List<string>
                {
                    LandingSiteResourceLayout.LandingFlavorLine
                });
            }
            if (MainGamePerfScenario.ShouldApply)
                MainGamePerfScenario.Apply(this);
            else if (horizontalSlice)
                MainGameHorizontalSlice.Apply(this);
            FrameCameraOnCommandPost();
            }
            finally
            {
                PlanetGenerator.Instance?.ApplyMainGameRockScatterAfterCampReady();
                RefreshMainGameGroundAlignedVisuals();
            }
        }

        /// <summary>Deposit marks and path overlay Y after terrain relief (safe if called multiple times).</summary>
        void RefreshMainGameGroundAlignedVisuals()
        {
            PlanetGenerator.Instance?.RefreshMainGameGroundAlignedVisuals();
            MainGamePathGroundOverlay.Instance?.RefreshQuadGroundHeight();
            MainGameRevealGhosts.ReseatAllOnTerrain(); // Fix #2: pad ghosts stay above the upgraded relief after camp load
        }

        public void BeginHorizontalSliceChapter(MainGameHorizontalSlice.Chapter chapter)
        {
            MainGameHorizontalSlice.PersistChapterForNextPlay(chapter);
            BeginNewMainGameRunForPlaytest();
        }

        /// <summary>World point the opening camera should center (seated mesh, not sector centroid).</summary>
        public Vector3 CampCameraWorld()
        {
            if (commandPostVisual != null)
                return commandPostVisual.transform.position + Vector3.up * 2.5f;
            return ResolveHomeWorld();
        }

        public void FrameCameraOnCommandPost()
        {
            Vector3 camp = CampCameraWorld();
            if (PlayerInput.Instance != null)
                PlayerInput.Instance.FrameMainGameStartOnCamp(camp);
            else
                PlayerInput.FocusCameraOnWorldPosition(camp);
        }

        /// <summary>Baked survey trails, full-mesh reveal ghosts, overlay fit — default for the vertical slice.</summary>
        static void ApplySliceRenderingPerformanceDefaults()
        {
            // Survey trails: one transparent ground quad + per-hex brown tint — not DirtRoad_* cube meshes.
            MainGamePathGroundOverlay.SetEnabled(true);
            MainGameSearchedTiles.UseBakedPathOverlay = true;
            MainGameSearchedTiles.TileTintOnly = true;
            MainGameSearchedTiles.UseCubeRoadMeshes = false;
            MainGameRevealGhosts.SilhouetteFootprintsOnly = false;
            MainGameRevealGhosts.FrustumCullRevealGhosts = false;
            MainGameRevealGhosts.ShowWorldLabels = false;
            MainGameRevealGhosts.ForceResyncMeshes();
            MainGameRevealGhosts.SuppressRedundantWorldLabels();
            MainGameDroneScan.EnableRubberBandPreview = false;
            if (Instance != null)
                MainGamePathGroundOverlay.Instance?.FitBoard(Instance);
        }

        /// <summary>Perf soak: surveyed path, baked dirt overlay, finished buildings (vertical slice).</summary>
        public void BeginFilledPerfRun()
        {
            MainGamePerfScenario.RequestFilledRun = true;
            BeginNewMainGameRunForPlaytest();
        }

        static void DespawnAutoGatherDronesNearHome()
        {
            Vector3 home = ResolveHomeWorld();
            foreach (var worker in Object.FindObjectsByType<GameDevTV.RTS.Units.Worker>(FindObjectsInactive.Exclude))
            {
                if (worker == null) continue;
                if (worker.Owner != GameDevTV.RTS.Units.Owner.Player1) continue;
                // Survey drone instantiates MiningDroneMesh under MainGameSurveyDrone — do not kill it.
                if (worker.GetComponentInParent<MainGameDroneScan>() != null) continue;
                Transform root = worker.transform.root;
                if (root != null && root.name == "MainGameSurveyDrone") continue;
                if (worker.transform.IsChildOf(root) && root.name.StartsWith("MainGameSurvey")) continue;

                if (Vector3.Distance(worker.transform.position, home) > 60f) continue;
                string n = worker.gameObject.name;
                if (n.IndexOf("Mining", System.StringComparison.OrdinalIgnoreCase) < 0
                    && n.IndexOf("Drone", System.StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                Object.Destroy(worker.gameObject);
            }
        }

        public         Vector2Int ResolveHomeCell()
        {
            Vector3 home = ResolveHomeWorld();
            return ColonyTileGrid.WorldToCell(home);
        }

        void SyncBoardFromPlanet()
        {
            Colony ??= MainGameColony.CreateLanding();
            Colony.Board.Tiles.Clear();
            Colony.Board.Sites.Clear();
            Colony.Board.FirstIceTiles.Clear();
            Colony.Board.SecondIceTiles.Clear();
            indexToCell.Clear();
            cellToIndex.Clear();

            Vector3 home = ResolveHomeWorld();
            Vector2Int homeCell = LandingSiteResourceLayout.ActiveLandingCell != default
                ? LandingSiteResourceLayout.ActiveLandingCell
                : ColonyTileGrid.WorldToCell(home);

            RegisterBoardCell(homeCell, MainGameBuildingId.CommandPost);
            RegisterPatchAnchorCells(homeCell);
            var landingLayout = LandingSiteResourceLayout.ForHomeCell(homeCell);
            landingLayout.RegisterBasinOnBoard(cell => RegisterBoardCell(cell, MainGameBuildingId.None));
            MainGameSectorDepositBootstrap.EnsureSectorNodesOnBoard(this);

            Colony.SetBreakdownCellFns(
                i => TryGetCell(i, out var bc) ? bc : (Vector2Int?)null,
                c => cellToIndex.TryGetValue(c, out int bi) ? bi : -1);
            Colony.SetDistanceFn((a, b) =>
            {
                if (a < 0 || b < 0 || a >= indexToCell.Count || b >= indexToCell.Count) return 99;
                return ColonyTileGrid.HexDistance(indexToCell[a], indexToCell[b]);
            });
            Colony.SetSupplyDistanceFn(MainGameHaul.HexesFromNearestSupply);
            MainGameConnectPowerVisuals.Hook(this);
            // HGW-39: builders walk to a site before its timer ticks.
            Colony.BuilderTravelEnabled = true;
            Colony.RealtimeClock = true; // PK item 37: hourly life support and work-hour builds
            MainGameBuilderSites.Hook(this);

            try { SeedIceFromSectors(home); }
            catch (System.Exception ex)
            {
                Debug.LogError("[MainGameController] Ice seed failed: " + ex.Message);
            }
            try { EnsureCommandPostVisual(home); }
            catch (System.Exception ex)
            {
                Debug.LogError("[MainGameController] Command Post visual failed: " + ex.Message);
                ForceStarshipMesh(home);
            }
            RefreshHullTiles();
            ArmResourceFogReapply(4f);
            int patchHex = ComputePatchHexRadius(homeCell);
            Debug.Log($"[MainGameController] Synced {Colony.Board.Tiles.Count} board cells (patch ~{patchHex} hex from camp); full torus play via lazy tiles.");
        }

        // t73s409: the tiles under the Starship Command Post's hull cannot be built on. Derived here from the seated
        // ship (not saved), so a loaded or old save gets the same blocking. Never blocks a tile that has a deposit /
        // ice feature, or that the prologue ice sets contain.
        readonly HashSet<Vector2Int> hullCells = new();

        /// <summary>Board tile indexes currently blocked by the ship's hull (diagnostics and tests).</summary>
        public List<int> HullBlockedTiles()
        {
            var list = new List<int>();
            for (int i = 0; i < indexToCell.Count; i++)
                if (IsHullBlocked(i)) list.Add(i);
            return list;
        }

        bool IsHullBlocked(int tile)
        {
            if (hullCells.Count == 0 || tile <= 0 || tile >= indexToCell.Count || Colony == null) return false;
            if (!hullCells.Contains(indexToCell[tile])) return false;
            var t = Colony.Board.At(tile);
            if (t.Feature != MainGameFeature.None || t.Building == MainGameBuildingId.CommandPost) return false;
            return !Colony.Board.FirstIceTiles.Contains(tile) && !Colony.Board.SecondIceTiles.Contains(tile);
        }

        void RefreshHullTiles()
        {
            hullCells.Clear();
            if (Colony == null) return;
            Colony.HullBlocked = null;
            if (!GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship) return;
            Colony.StarshipBuildingClearanceBlocked = IsStarshipBuildingClearanceBlocked;
            var cp = GameDevTV.RTS.Units.StarshipCommandPostMesh.FindCommandPost();
            if (cp == null) return;
            GameDevTV.RTS.Units.StarshipCommandPostMesh.CollectHullCells(cp, hullCells);
            if (hullCells.Count > 0) Colony.HullBlocked = IsHullBlocked;
            RefreshStarshipClearanceTiles();
        }

        // Brian t549u: tiles beside the Starship where a new building (finished footprint or construction scaffold, plus a
        // margin) would overlap the ship's visual footprint. Derived from the seated ship, never saved.
        readonly HashSet<Vector2Int> starshipClearanceCells = new();

        bool IsStarshipClearanceBlocked(int tile)
        {
            if (starshipClearanceCells.Count == 0 || tile <= 0 || tile >= indexToCell.Count || Colony == null) return false;
            // Deposit / ice tiles inside the Starship clearance ring stay unbuildable too, so a mine or pad
            // can never be placed where its mesh would clip the hull, fins, or boarding gantry.
            return starshipClearanceCells.Contains(indexToCell[tile]);
        }

        Transform clearanceCommandPost;

        public bool IsTooCloseToStarshipForPowerDistrict(Vector3 world)
        {
            if (!GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship || Colony == null) return false;
            Transform cp = CurrentClearanceCommandPost();
            return cp != null && GameDevTV.RTS.Units.StarshipCommandPostMesh.PowerDistrictTooClose(cp, world);
        }

        Transform CurrentClearanceCommandPost()
        {
            Transform cp = commandPostVisual != null ? commandPostVisual.transform : clearanceCommandPost;
            if (cp == null || !GameDevTV.RTS.Units.StarshipCommandPostMesh.HasSeatedShip(cp))
            {
                if (clearanceCommandPost != null && GameDevTV.RTS.Units.StarshipCommandPostMesh.HasSeatedShip(clearanceCommandPost))
                    return clearanceCommandPost;
                return null;
            }
            return cp;
        }

        /// <summary>Live Starship clearance for a world position; follows the ship if it is rebuilt or reseated.</summary>
        public bool IsTooCloseToStarship(Vector3 world, bool windTurbine)
        {
            if (!GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship || Colony == null) return false;
            Transform cp = commandPostVisual != null ? commandPostVisual.transform : clearanceCommandPost;
            if (cp == null || !GameDevTV.RTS.Units.StarshipCommandPostMesh.HasSeatedShip(cp))
            {
                if (clearanceCommandPost != null && GameDevTV.RTS.Units.StarshipCommandPostMesh.HasSeatedShip(clearanceCommandPost))
                    cp = clearanceCommandPost;
                else return false;
            }
            return GameDevTV.RTS.Units.StarshipCommandPostMesh.FullFootprintOverlapsShip(cp, world, windTurbine);
        }

        bool IsStarshipBuildingClearanceBlocked(int tile, MainGameBuildingId id)
        {
            if (tile <= 0 || tile >= indexToCell.Count || Colony == null) return false;
            if (id == MainGameBuildingId.PowerCable || id == MainGameBuildingId.CommandPost) return false;
            Vector3 world = ColonyTileGrid.CellToWorld(indexToCell[tile], 0f);
            return IsTooCloseToStarship(world, id == MainGameBuildingId.WindTurbine);
        }

        void RefreshStarshipClearanceTiles()
        {
            starshipClearanceCells.Clear();
            if (Colony == null) return;
            Colony.StarshipClearanceBlocked = null;
            Colony.StarshipBuildingClearanceBlocked = null;
            if (!GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship) return;
            Colony.StarshipBuildingClearanceBlocked = IsStarshipBuildingClearanceBlocked;
            var cp = GameDevTV.RTS.Units.StarshipCommandPostMesh.FindCommandPost();
            clearanceCommandPost = cp;
            if (cp == null) return;
            GameDevTV.RTS.Units.StarshipCommandPostMesh.CollectBuildClearanceCells(cp, starshipClearanceCells);
            if (starshipClearanceCells.Count > 0) Colony.StarshipClearanceBlocked = IsStarshipClearanceBlocked;
        }

        /// <summary>Hex steps from camp to farthest patch corner (matches planet wrap period).</summary>
        public int ComputePatchHexRadius(Vector2Int homeCell)
        {
            var planet = PlanetGenerator.Instance;
            if (planet == null || !planet.TryGetPatchWorldSize(out float mapW, out float mapH))
                return 8;

            int max = 0;
            for (int q = 0; q <= 1; q++)
            {
                for (int z = 0; z <= 1; z++)
                {
                    var world = planet.transform.TransformPoint(new Vector3(q * mapW, 0f, z * mapH));
                    var cornerCell = ColonyTileGrid.WorldToCell(world);
                    max = Mathf.Max(max, ColonyTileGrid.HexDistance(homeCell, cornerCell));
                }
            }

            for (int m = 0; m <= 1; m++)
            {
                var world = planet.transform.TransformPoint(new Vector3(m * mapW, 0f, 0.5f * mapH));
                max = Mathf.Max(max, ColonyTileGrid.HexDistance(homeCell, ColonyTileGrid.WorldToCell(world)));
                world = planet.transform.TransformPoint(new Vector3(0.5f * mapW, 0f, m * mapH));
                max = Mathf.Max(max, ColonyTileGrid.HexDistance(homeCell, ColonyTileGrid.WorldToCell(world)));
            }

            return Mathf.Max(8, max + 1);
        }

        static int ComputePatchHexRadiusClamped(Vector2Int homeCell, int maxVisualRadius, int minVisualRadius)
        {
            var ctrl = Instance;
            int patch = ctrl != null ? ctrl.ComputePatchHexRadius(homeCell) : minVisualRadius;
            return Mathf.Clamp(patch, minVisualRadius, maxVisualRadius);
        }

        void RegisterPatchAnchorCells(Vector2Int homeCell)
        {
            var planet = PlanetGenerator.Instance;
            if (planet == null || !planet.TryGetPatchWorldSize(out float mapW, out float mapH)) return;

            for (int q = 0; q <= 1; q++)
            {
                for (int z = 0; z <= 1; z++)
                {
                    var world = planet.transform.TransformPoint(new Vector3(q * mapW, 0f, z * mapH));
                    RegisterBoardCell(ColonyTileGrid.WorldToCell(world), MainGameBuildingId.None);
                }
            }
        }

        int RegisterBoardCell(Vector2Int cell, MainGameBuildingId building)
        {
            if (cellToIndex.TryGetValue(cell, out int existing))
                return existing;

            int index = Colony.Board.Tiles.Count;
            Colony.Board.Tiles.Add(new MainGameTile
            {
                Index = index,
                Lit = false,
                Revealed = false,
                Building = building
            });
            indexToCell.Add(cell);
            cellToIndex[cell] = index;
            return index;
        }

        /// <summary>
        /// MainGame data marks the home tile as Command Post, but nothing was spawned in-world.
        /// Place the real Command Post on the reserved Command Post pad (not sector center).
        /// </summary>
        void EnsureCommandPostVisual(Vector3 homeWorld)
        {
            BuildingSiteSlot pad = FindStartingCommandPad();
            // Seat the building on the hex center. Navmesh XZ sits off that pad.
            Vector3 padPos = pad != null
                ? ColonyTileGrid.CellToWorldOnGround(ColonyTileGrid.WorldToCell(pad.Position))
                : ColonyTileGrid.CellToWorldOnGround(ColonyTileGrid.WorldToCell(homeWorld));

            if (pad != null)
            {
                pad.Position = padPos;
                if (pad.MarkerGO != null)
                    pad.MarkerGO.transform.position = padPos;
            }

            BaseBuilding seated = null;
            foreach (var b in BaseBuilding.ActiveBuildings)
            {
                if (b == null || b.BuildingSO == null) continue;
                if (b.BuildingSO.Name.IndexOf("Command", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (Vector3.Distance(b.transform.position, padPos) < 80f)
                {
                    seated = b;
                    break;
                }
            }

            if (seated == null && commandPostVisual != null)
            {
                bool stale = commandPostVisual == null
                             || Vector3.Distance(commandPostVisual.transform.position, padPos) > 12f;
                if (!stale)
                {
                    FrameCameraOnCommandPost();
                    return;
                }

                commandPostVisual = null;
            }

            if (seated != null && Vector3.Distance(seated.transform.position, padPos) > 12f)
            {
                seated.transform.position = padPos;
                GameDevTV.RTS.Utilities.ReservedSiteBuildUtility.GroundBuilding(seated);
            }

            if (seated == null)
            {
                var def = Resources.Load<BuildingSO>("Buildings/Command Post/Command Post");
                if (def == null || def.Prefab == null)
                {
                    Debug.LogWarning("[MainGameController] Command Post BuildingSO/prefab missing — placing the Starship mesh directly.");
                    ForceStarshipMesh(padPos);
                    return;
                }

                var go = Object.Instantiate(def.Prefab, padPos, Quaternion.identity);
                go.name = "MainGameCommandPost";
                if (!go.TryGetComponent(out seated))
                {
                    commandPostVisual = go;
                    ForceStarshipMesh(padPos);
                    return;
                }

                seated.CompleteInstantCardPlace(Owner.Player1, def);
            }

            // GroundBuilding nav-snaps XZ off the hex. Put the mesh back on the disc.
            seated.transform.position = padPos;
            GameDevTV.RTS.Utilities.ReservedSiteBuildUtility.GroundBuilding(seated);
            const float commandPostScale = 1.42f;
            seated.transform.localScale = Vector3.one * commandPostScale;
            commandPostVisual = seated.gameObject;
            ColonyGroundMesh.Apply(seated.gameObject);
            MainGamePerformanceBudget.ApplyBuildingVisuals(seated.gameObject);
            MainGamePerformanceBudget.SuppressSightVisionMeshes();
            if (pad != null)
            {
                pad.SetOccupied(seated);
                pad.MarkerGO?.GetComponent<BuildingSiteMarker>()?.RefreshVisibility();
            }
            else
            {
                BuildingSiteRegistry.RegisterOccupancy(seated);
            }

            FrameCameraOnCommandPost();
            MainGameCampLights.RebuildFromBoard(this);
            MainGameOrganicDistrictVisuals.RebuildNow();
            Debug.Log($"[MainGameController] Command Post seated on pad hex at {padPos}");
            var seatedMesh = commandPostVisual != null
                ? commandPostVisual.GetComponentInChildren<MeshFilter>(true)
                : null;
            if (seatedMesh == null || seatedMesh.sharedMesh == null)
                ForceStarshipMesh(padPos);
        }

        /// <summary>
        /// The Command Post prefab's materials abort the spawn on WebGL (null material clone).
        /// Put the Starship mesh on a plain renderer so the hull is in the camp view anyway.
        /// </summary>
        void ForceStarshipMesh(Vector3 padPos)
        {
            var go = commandPostVisual != null ? commandPostVisual : GameObject.Find("MainGameCommandPost");
            if (go == null)
            {
                go = new GameObject("MainGameCommandPost");
                go.transform.position = padPos;
                go.transform.localScale = Vector3.one * 1.42f;
            }
            var rend = go.GetComponentInChildren<MeshRenderer>(true);
            if (rend == null)
            {
                var child = new GameObject("Site Mesh");
                child.transform.SetParent(go.transform, false);
                child.AddComponent<MeshFilter>();
                rend = child.AddComponent<MeshRenderer>();
            }
            var filter = rend.GetComponent<MeshFilter>();
            Mesh mesh = null;
            Material[] mats = null;
            try
            {
                mesh = StarshipCommandPostMesh.Mesh;
                mats = StarshipCommandPostMesh.Materials;
            }
            catch (System.Exception ex)
            {
                Debug.LogError("[MainGameController] Starship mesh build failed: " + ex.Message);
            }
            if (filter != null && mesh != null) filter.sharedMesh = mesh;
            Material one = null;
            if (mats != null)
            {
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null) { one = mats[i]; break; }
            }
            if (one == null)
                one = GameDevTV.RTS.Utilities.TTShader.CreateLit("StarshipFallback");
            if (one != null)
            {
                one.enableInstancing = false;
                if (mats != null && mats.Length > 1 && mats[0] != null)
                    rend.sharedMaterials = mats;
                else
                    rend.sharedMaterial = one;
            }
            rend.enabled = true;
            go.SetActive(true);
            commandPostVisual = go;
            FrameCameraOnCommandPost();
        }

        static BuildingSiteSlot FindStartingCommandPad()
        {
            if (SectorManager.Instance == null || SectorManager.Instance.Sectors.Count == 0)
                return null;

            var sector = SectorManager.Instance.Sectors[0];
            if (sector?.BuildingSites == null) return null;
            foreach (var site in sector.BuildingSites)
            {
                if (site != null && site.Kind == BuildingSiteKind.CommandPost)
                    return site;
            }

            return null;
        }

        /// <summary>Home = orbital landing pad when set, then sector 0 Command Post site, else sector center.</summary>
        static Vector3 ResolveHomeWorld()
        {
            if (LandingSiteResourceLayout.TryGetActiveLandingWorld(out Vector3 landingPad))
                return landingPad;

            if (SectorManager.Instance != null && SectorManager.Instance.Sectors.Count > 0)
            {
                var s0 = SectorManager.Instance.Sectors[0];
                if (s0?.BuildingSites != null)
                {
                    foreach (var site in s0.BuildingSites)
                    {
                        if (site != null && site.Kind == BuildingSiteKind.CommandPost)
                            return site.Position;
                    }
                }
                if (s0 != null) return s0.Center;
            }
            if (PlanetGenerator.Instance != null && PlanetGenerator.Instance.Config != null)
            {
                float w = PlanetGenerator.Instance.Config.MapWidth * PlanetGenerator.Instance.CellSize;
                float h = PlanetGenerator.Instance.Config.MapHeight * PlanetGenerator.Instance.CellSize;
                return new Vector3(w * 0.5f, 0f, h * 0.5f);
            }
            return Vector3.zero;
        }

        void SeedIceFromSectors(Vector3 home)
        {
            if (SectorManager.Instance == null) return;
            // PK 26: no ice pads at all on a map whose latitude has no near-surface ice (Equatorial Belt, Tharsis plains).
            if (!MainGameCampFlavor.AllowsIce)
            {
                Debug.Log($"[MainGameController] {MainGameCampFlavor.Current}: no near-surface water ice here, no ice pads seeded.");
                MainGameSectorDepositBootstrap.BootstrapSectorZero(this, Colony);
                MainGameSectorDepositBootstrap.BootstrapDistantSectors(this, Colony);
                return;
            }

            foreach (var sector in SectorManager.Instance.Sectors)
            {
                if (sector == null || sector.Nodes == null) continue;
                int sectorIndex = SectorManager.Instance.Sectors.IndexOf(sector);
                if (sectorIndex == 0)
                {
                    // Sector 0 ice pads come from the pre-survey landing hydrology cluster, not sector-center scatter.
                    continue;
                }

                bool sectorIsIce = sector.Feature == SectorManager.SectorFeature.WaterDeposit
                    || sector.Feature == SectorManager.SectorFeature.Glacier;

                foreach (var node in sector.Nodes)
                {
                    bool isIceNode = node.type == SectorNode.NodeType.Feature && sectorIsIce;
                    if (!isIceNode && node.type != SectorNode.NodeType.Feature) continue;
                    if (!sectorIsIce) continue;

                    Vector2Int cell = ColonyTileGrid.WorldToCell(node.position);
                    if (!cellToIndex.TryGetValue(cell, out int index))
                        index = RegisterBoardCell(cell, MainGameBuildingId.None);

                    var tile = Colony.Board.At(index);
                    tile.Feature = sector.Feature == SectorManager.SectorFeature.Glacier
                        ? MainGameFeature.Glacier
                        : MainGameFeature.Ice;
                    tile.DepositLeft = sector.Feature == SectorManager.SectorFeature.Glacier
                        ? 900
                        : 300;
                    // Stay hidden until drone reveal (except we don't reveal feature here).
                }

                // Also mark feature center if no nodes mapped
                if (sectorIsIce)
                {
                    Vector2Int centerCell = ColonyTileGrid.WorldToCell(sector.Center);
                    if (!cellToIndex.TryGetValue(centerCell, out int centerIdx))
                        centerIdx = RegisterBoardCell(centerCell, MainGameBuildingId.None);
                    if (centerIdx >= 0)
                    {
                        var t = Colony.Board.At(centerIdx);
                        if (t.Feature == MainGameFeature.None)
                        {
                            t.Feature = sector.Feature == SectorManager.SectorFeature.Glacier
                                ? MainGameFeature.Glacier
                                : MainGameFeature.Ice;
                            t.DepositLeft = 300;
                        }
                    }
                }
            }

            // Guarantee at least TWO ice deposits so step 4 (second drill) is playable.
            EnsureMinimumIceDeposits(2);
            MainGameSectorDepositBootstrap.BootstrapSectorZero(this, Colony);
            MainGameSectorDepositBootstrap.BootstrapDistantSectors(this, Colony);
            int homeTile = -1;
            for (int i = 0; i < Colony.Board.Tiles.Count; i++)
                if (Colony.Board.At(i).Building == MainGameBuildingId.CommandPost) homeTile = i;
            if (homeTile >= 0)
                EnforceOpeningIceInCorridor(homeTile, new System.Collections.Generic.List<int>());
        }

        /// <summary>
        /// Plant unrevealed ice pads away from the Command Post until <paramref name="minCount"/> exist.
        /// </summary>
        public void EnsureMinimumIceDeposits(int minCount)
        {
            if (Colony == null || Colony.Board.Tiles.Count == 0) return;
            if (!MainGameCampFlavor.AllowsIce) return; // PK 26: dry sector, nothing to plant

            int homeIndex = -1;
            var iceTiles = new System.Collections.Generic.List<int>();
            for (int i = 0; i < Colony.Board.Tiles.Count; i++)
            {
                var t = Colony.Board.At(i);
                if (t.Building == MainGameBuildingId.CommandPost) homeIndex = t.Index;
                if ((t.Feature == MainGameFeature.Ice || t.Feature == MainGameFeature.Glacier) && t.DepositLeft > 0)
                    iceTiles.Add(i);
            }
            if (homeIndex < 0) homeIndex = 0;

            int need = minCount - iceTiles.Count;
            if (need > 0 && TryGetCell(homeIndex, out Vector2Int homeCell))
            {
                var layout = LandingSiteResourceLayout.ForHomeCell(homeCell);
                layout.RegisterBasinOnBoard(cell => RegisterBoardCell(cell, MainGameBuildingId.None));
                layout.ApplyIcePads(Colony, iceTiles, minCount);
                need = minCount - iceTiles.Count;
            }

            if (need <= 0)
            {
                EnforceOpeningIceInCorridor(homeIndex, iceTiles);
                Colony?.RefreshSecondIceTiles();
                MainGameIceMarkers.Instance?.Refresh();
                return;
            }

            int maxIceRing = TryGetCell(homeIndex, out Vector2Int homeCellForIce)
                ? LandingSiteResourceLayout.ForHomeCell(homeCellForIce).FarthestResourceHex() + 2
                : LandingSiteResourceLayout.SurveyCorridorMaxHex;
            for (int n = 0; n < need; n++)
            {
                bool firstPad = iceTiles.Count == 0;
                int ringCap = firstPad
                    ? LandingSiteResourceLayout.FirstObjectiveIceMaxHex
                    : maxIceRing;
                int targetDist = firstPad ? 5 : 6;
                int best = -1;
                int bestScore = int.MinValue;
                for (int i = 0; i < Colony.Board.Tiles.Count; i++)
                {
                    var t = Colony.Board.At(i);
                    if (t.Building != MainGameBuildingId.None) continue;
                    if (t.Feature == MainGameFeature.Ice || t.Feature == MainGameFeature.Glacier) continue;
                    int dHome = Colony.Dist(homeIndex, i);
                    if (dHome < MainGameSectorDepositBootstrap.MinHexDistFromCamp || dHome > ringCap) continue;

                    int minIce = 99;
                    foreach (int ice in iceTiles)
                        minIce = Mathf.Min(minIce, Colony.Dist(ice, i));
                    // First objective ice stays inside the landing survey corridor; second pad spreads out.
                    int score = minIce * 10 - Mathf.Abs(dHome - targetDist);
                    if (!firstPad && Colony.TryFindAquiferPadNearIceForGhost(i, out _))
                        score += 80;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = i;
                    }
                }
                if (best < 0)
                {
                    for (int i = 0; i < Colony.Board.Tiles.Count; i++)
                    {
                        var t = Colony.Board.At(i);
                        if (t.Building != MainGameBuildingId.None) continue;
                        if (t.Feature == MainGameFeature.Ice || t.Feature == MainGameFeature.Glacier) continue;
                        int dHome = Colony.Dist(homeIndex, i);
                        if (dHome < 3 || dHome > maxIceRing) continue;
                        best = i;
                        break;
                    }
                }
                if (best < 0) break;

                var pad = Colony.Board.At(best);
                pad.Feature = MainGameFeature.Ice;
                pad.DepositLeft = 300;
                pad.Revealed = false;
                iceTiles.Add(best);
                Debug.Log($"[MainGameController] Seeded MainGame ice deposit at tile {best}.");
            }

            EnforceOpeningIceInCorridor(homeIndex, iceTiles);
            Colony?.RefreshSecondIceTiles();
            MainGameIceMarkers.Instance?.Refresh();
        }

        /// <summary>
        /// After the Atmosphere Processor: make sure a Minerals pad is within survey
        /// range of camp with a yellow ?. Does not touch ice or the second-ice hold.
        /// </summary>
        public void EnsureMaterialsSurveyTarget()
        {
            if (Colony == null || !Colony.AsksForMaterialsMine()) return;
            if (Colony.HasFinishedMaterialsMine()) return;
            if (DiscoverySystem.HasDiscoveredDepositOfType("Minerals"))
            {
                Colony.MarkResourceKnown(MainGameResourceId.Minerals);
                return;
            }
            if (Colony.KnowsResource(MainGameResourceId.Minerals)) return;

            int homeIndex = -1;
            for (int i = 0; i < Colony.Board.Tiles.Count; i++)
            {
                if (Colony.Board.At(i).Building == MainGameBuildingId.CommandPost)
                {
                    homeIndex = i;
                    break;
                }
            }
            if (homeIndex < 0) homeIndex = 0;

            int reach = MainGameColony.SecondIceSurveyReachHex;
            var sectors = SectorManager.Instance?.Sectors;
            if (sectors == null || sectors.Count == 0) return;

            SectorNode best = null;
            int bestDist = int.MaxValue;
            foreach (var node in sectors[0].Nodes)
            {
                if (node == null || node.type != SectorNode.NodeType.Minerals) continue;
                if (!TryGetTileIndex(node.position, out int tile)) continue;
                int d = Colony.Dist(homeIndex, tile);
                if (d < 0 || d > reach) continue;
                if (d >= bestDist) continue;
                bestDist = d;
                best = node;
            }
            if (best == null) return;
            if (best.questionMarkGO != null && !best.questionMarkGO.activeSelf)
                best.questionMarkGO.SetActive(true);
        }

        /// <summary>
        /// Step 4: make sure Survey Team has a hidden, reachable non-first ice pad
        /// with a yellow ?. Re-hides a pad that leaked Revealed without the find flag.
        /// </summary>
        public void EnsureSecondIceSurveyTarget()
        {
            if (Colony == null || !Colony.SecondIceSurveyOpen || Colony.SecondIceDrill())
                return;
            if (Colony.SecondIceObjectiveFound)
                return;
            if (!MainGameCampFlavor.AllowsIce) return; // PK 26: no ice to hunt on a dry map

            bool needsSeed = Colony.PrepareSecondIceForSurvey();
            if (needsSeed)
                PlantReachableSecondIce();

            Colony.RefreshSecondIceTiles();
            MainGameIceMarkers.Instance?.EnsureMarkersForActiveObjectives();
            int hidden = Colony.NewIceTile();
            if (hidden >= 0)
                MainGameIceMarkers.Instance?.EnsureMarker(hidden);
        }

        void PlantReachableSecondIce()
        {
            if (Colony == null || Colony.Board.Tiles.Count == 0) return;

            int homeIndex = -1;
            for (int i = 0; i < Colony.Board.Tiles.Count; i++)
            {
                if (Colony.Board.At(i).Building == MainGameBuildingId.CommandPost)
                {
                    homeIndex = i;
                    break;
                }
            }
            if (homeIndex < 0) homeIndex = 0;

            int reachCap = MainGameColony.SecondIceSurveyReachHex;
            int minRing = MainGameSectorDepositBootstrap.MinHexDistFromCamp;

            int best = -1;
            int bestScore = int.MinValue;
            for (int i = 0; i < Colony.Board.Tiles.Count; i++)
            {
                var t = Colony.Board.At(i);
                if (t.Building != MainGameBuildingId.None) continue;
                if (Colony.Board.FirstIceTiles.Contains(i)) continue;
                if (t.Feature == MainGameFeature.Ice || t.Feature == MainGameFeature.Glacier) continue;
                int dHome = Colony.Dist(homeIndex, i);
                if (dHome < minRing || dHome > reachCap) continue;

                int minIce = 99;
                foreach (int first in Colony.Board.FirstIceTiles)
                    minIce = Mathf.Min(minIce, Colony.Dist(first, i));
                int score = minIce * 10 - Mathf.Abs(dHome - 5);
                if (t.Feature == MainGameFeature.None)
                    score += 20;
                if (Colony.TryFindAquiferPadNearIceForGhost(i, out _))
                    score += 80;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = i;
                }
            }

            if (best < 0)
            {
                for (int i = 0; i < Colony.Board.Tiles.Count; i++)
                {
                    var t = Colony.Board.At(i);
                    if (t.Building != MainGameBuildingId.None) continue;
                    if (Colony.Board.FirstIceTiles.Contains(i)) continue;
                    if (t.Feature == MainGameFeature.Ice || t.Feature == MainGameFeature.Glacier) continue;
                    int dHome = Colony.Dist(homeIndex, i);
                    if (dHome < minRing || dHome > reachCap) continue;
                    best = i;
                    break;
                }
            }

            if (best < 0 && TryGetCell(homeIndex, out Vector2Int homeCell))
            {
                var layout = LandingSiteResourceLayout.ForHomeCell(homeCell);
                int laid = RegisterBoardCell(layout.IceSecondary, MainGameBuildingId.None);
                if (laid >= 0
                    && !Colony.Board.FirstIceTiles.Contains(laid)
                    && Colony.Board.At(laid).Building == MainGameBuildingId.None)
                    best = laid;
            }

            if (best < 0) return;

            int far = Colony.NewIceTile();
            if (far >= 0 && far != best && Colony.Dist(homeIndex, far) > reachCap)
            {
                var old = Colony.Board.At(far);
                if (!old.Revealed)
                {
                    old.Feature = MainGameFeature.None;
                    old.DepositLeft = 0;
                }
            }

            var pad = Colony.Board.At(best);
            pad.Feature = MainGameFeature.Ice;
            pad.DepositLeft = 300;
            pad.Revealed = false;
            pad.Lit = false;
            Debug.Log($"[MainGameController] Seeded MainGame ice deposit at tile {best}.");
        }

        /// <summary>True only for a layout ice pad the player has not uncovered yet; an uncovered pad is never re-hidden or refilled.</summary>
        public static bool OpeningIcePadMayBeSeeded(MainGameTile pad) => pad != null && !pad.Revealed;

        /// <summary>Step-0 ice must live on the landing hydrology cell, not scatter fallbacks far from camp.</summary>
        void EnforceOpeningIceInCorridor(int homeIndex, System.Collections.Generic.List<int> iceTiles)
        {
            if (homeIndex < 0 || Colony == null || !TryGetCell(homeIndex, out Vector2Int homeCell))
                return;
            if (!MainGameCampFlavor.AllowsIce) return; // PK 26
            var layout = LandingSiteResourceLayout.ForHomeCell(homeCell);
            layout.RegisterBasinOnBoard(cell => RegisterBoardCell(cell, MainGameBuildingId.None));

            for (int i = 0; i < Colony.Board.Tiles.Count; i++)
            {
                var t = Colony.Board.At(i);
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                if (t.Revealed || t.Building != MainGameBuildingId.None) continue;
                if (!TryGetCell(i, out Vector2Int c)) continue;
                if (c == layout.IcePrimary || c == layout.IceSecondary) continue;
                if (layout.IsLandingBasinCell(c)
                    && Colony.Dist(homeIndex, i) <= LandingSiteResourceLayout.FirstObjectiveIceMaxHex + 1)
                    continue;
                t.Feature = MainGameFeature.None;
                t.DepositLeft = 0;
                iceTiles.Remove(i);
            }

            iceTiles.Clear();
            for (int i = 0; i < Colony.Board.Tiles.Count; i++)
            {
                var t = Colony.Board.At(i);
                if ((t.Feature == MainGameFeature.Ice || t.Feature == MainGameFeature.Glacier) && t.DepositLeft > 0)
                    iceTiles.Add(i);
            }

            layout.ApplyIcePads(Colony, iceTiles, 2);

            int primaryIndex = RegisterBoardCell(layout.IcePrimary, MainGameBuildingId.None);
            var primaryPad = Colony.Board.At(primaryIndex);
            // Brian t466u: this runs again every time the hand is rebuilt at step 4 (Orbital Scan card -> EnsureMinimumIceDeposits).
            // Resetting a pad the survey had already uncovered hid the freshly found second ice again (and refilled a
            // tapped first ice), so its ghost stayed up while every hex beside it failed "within 3 tiles of revealed ice".
            if (OpeningIcePadMayBeSeeded(primaryPad))
            {
                primaryPad.Feature = MainGameFeature.Ice;
                primaryPad.DepositLeft = 300;
                primaryPad.Revealed = false;
            }
            int secondaryIndex = RegisterBoardCell(layout.IceSecondary, MainGameBuildingId.None);
            var secondaryPad = Colony.Board.At(secondaryIndex);
            if (secondaryPad.Feature != MainGameFeature.Ice
                && secondaryPad.Feature != MainGameFeature.Glacier)
            {
                secondaryPad.Feature = MainGameFeature.Ice;
                secondaryPad.DepositLeft = 300;
                secondaryPad.Revealed = false;
            }
            else if (secondaryPad.DepositLeft <= 0)
            {
                secondaryPad.DepositLeft = 300;
                if (!secondaryPad.Revealed)
                    secondaryPad.Revealed = false;
            }

            int nearestDist = int.MaxValue;
            for (int i = 0; i < Colony.Board.Tiles.Count; i++)
            {
                var t = Colony.Board.At(i);
                if (t.DepositLeft <= 0) continue;
                if (t.Feature != MainGameFeature.Ice && t.Feature != MainGameFeature.Glacier) continue;
                // Revealed ice counts too: after the surveys find both pads, this re-runs on every step-4 hand rebuild and
                // used to log "2147483647 hex" thousands of times (blind playtest 2026-12-15). Diagnostic only.
                nearestDist = Mathf.Min(nearestDist, Colony.Dist(homeIndex, i));
            }

            if (nearestDist > LandingSiteResourceLayout.FirstObjectiveIceMaxHex)
            {
                Debug.LogError(
                    $"[MainGameController] Nearest ice still {nearestDist} hex from camp after layout seat " +
                    $"(cap {LandingSiteResourceLayout.FirstObjectiveIceMaxHex}).");
            }
        }

        public bool TryGetTileIndex(Vector3 world, out int index)
        {
            Vector2Int cell = ColonyTileGrid.WorldToCell(world);
            if (cellToIndex.TryGetValue(cell, out index))
                return true;
            if (PlanetGenerator.Instance == null)
                return false;
            index = RegisterBoardCell(cell, MainGameBuildingId.None);
            return true;
        }

        /// <summary>
        /// Board tile for a placed world building. Mesh pivots can sit off the registered cell
        /// (tall Atmosphere Processor / reactor models), and <see cref="TryGetTileIndex"/> will
        /// happily mint an empty neighbor — so Connect Power / demolish must fall back to the
        /// nearest tile whose finished building or site matches the SO.
        /// </summary>
        public bool TryResolveBuildingTile(BaseBuilding building, out int tile)
        {
            tile = -1;
            if (building == null || Colony == null) return false;

            MainGameBuildingId want = MainGameBuildingId.None;
            if (building.ResolvedBuildingSO != null)
                MainGameCardMap.TryGetMainGameId(building.ResolvedBuildingSO, out want);

            int raw = -1;
            bool hasRaw = TryGetTileIndex(building.transform.position, out raw);
            if (hasRaw && TileMatchesResolvedBuilding(raw, want))
            {
                tile = raw;
                return true;
            }

            Vector3 pos = building.transform.position;
            float best = float.MaxValue;
            int bestTile = -1;
            for (int i = 0; i < Colony.Board.Tiles.Count; i++)
            {
                if (!TileMatchesResolvedBuilding(i, want)) continue;
                if (!TryGetCell(i, out Vector2Int cell)) continue;
                float d = ColonyTileGrid.HorizontalDistSq(pos, ColonyTileGrid.CellToWorldOnGround(cell));
                if (d >= best) continue;
                best = d;
                bestTile = i;
            }
            if (bestTile >= 0)
            {
                tile = bestTile;
                return true;
            }

            if (hasRaw && Colony.Board.At(raw).Building != MainGameBuildingId.None)
            {
                tile = raw;
                return true;
            }
            return false;
        }

        bool TileMatchesResolvedBuilding(int tile, MainGameBuildingId want)
        {
            if (tile < 0 || tile >= Colony.Board.Tiles.Count) return false;
            if (want == MainGameBuildingId.None)
                return Colony.Board.At(tile).Building != MainGameBuildingId.None;
            if (Colony.Board.At(tile).Building == want) return true;
            for (int i = 0; i < Colony.Board.Sites.Count; i++)
                if (Colony.Board.Sites[i].Tile == tile && Colony.Board.Sites[i].Id == want)
                    return true;
            return false;
        }

        // ── Full save and load, phase 1 (PK item 16, approved Brian t659u) ─────────────────────────────────────

        /// <summary>Snapshot of the colony, the clock and the player's world buildings. False before the board is ready.</summary>
        public bool TryCaptureSnapshot(out MainGameGameSnapshot snapshot)
        {
            snapshot = null;
            if (Colony == null || !syncedFromPlanet) return false;
            snapshot = new MainGameGameSnapshot
            {
                colony = Colony.CaptureSnapshot(i => TryGetCell(i, out var c) ? c : (Vector2Int?)null),
                openingBriefingShown = openingBriefingShown,
                prologueVictoryCelebrated = prologueVictoryCelebrated
            };
            var clock = MainGameTimeLapse.Instance;
            if (clock != null)
            {
                snapshot.playsLeft = clock.PlaysLeft;
                snapshot.weekAccum = clock.SavedWeekAccum;
            }
            Vector2Int land = LandingSiteResourceLayout.ActiveLandingCell;
            snapshot.hasLandingCell = land != default;
            snapshot.landingCellX = land.x;
            snapshot.landingCellY = land.y;
            CaptureWorldBuildings(snapshot.buildings);
            snapshot.depositSeed = MainGameDepositSeed.Current;
            CaptureWorld(snapshot.world);
            return true;
        }

        // ── Full save and load, phase 2 (PK item 16): deposits, "?" marks, discoveries, a search in progress ─────

        void CaptureWorld(MainGameWorldSnapshot w)
        {
            foreach (var gs in Object.FindObjectsByType<GatherableSupply>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (gs == null) continue;
                Vector3 p = gs.transform.position;
                bool hasHidden = gs.TryGetComponent(out HiddenResource hr);
                w.deposits.Add(new MainGameDepositSave
                {
                    supply = gs.Supply != null ? gs.Supply.name : "",
                    x = p.x, y = p.y, z = p.z,
                    amount = gs.Amount,
                    hasHidden = hasHidden,
                    discovered = hasHidden && hr.IsDiscovered
                });
            }

            var sm = SectorManager.Instance;
            if (sm?.Sectors != null)
            {
                for (int s = 0; s < sm.Sectors.Count; s++)
                {
                    var sector = sm.Sectors[s];
                    if (sector == null) continue;
                    w.sectors.Add(new MainGameSectorSave
                    {
                        sector = s,
                        locked = sector.IsLocked,
                        explored = sector.IsExplored,
                        discovered = sector.IsDiscovered
                    });
                    if (sector.Nodes == null) continue;
                    for (int n = 0; n < sector.Nodes.Count; n++)
                    {
                        var node = sector.Nodes[n];
                        if (node == null) continue;
                        w.nodes.Add(new MainGameNodeSave
                        {
                            sector = s,
                            node = n,
                            type = (int)node.type,
                            x = node.position.x,
                            z = node.position.z,
                            explored = node.isExplored,
                            discovered = node.isDiscovered,
                            hasVisual = node.visualGO != null,
                            visualActive = node.visualGO != null && node.visualGO.activeSelf
                        });
                    }
                }
            }

            foreach (var mark in Object.FindObjectsByType<MainGameDepositMark>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mark == null || mark.gameObject.activeSelf) continue;
                w.clearedMarks.Add(new MainGameDepositSave { x = mark.GroundPoint.x, y = mark.GroundPoint.y, z = mark.GroundPoint.z });
            }

            w.discoveredTypes.AddRange(DiscoverySystem.GetDiscoveredTypes());
            foreach (var f in DiscoverySystem.GetDiscoveredFeatures())
                w.discoveredFeatures.Add((int)f);

            var mission = MainGameSurveyMission.Instance;
            if (mission != null && mission.TryCaptureSearch(out var path, out float days, out float accum, out int through, out int budget))
            {
                w.survey.searching = true;
                foreach (int tile in path)
                {
                    if (!TryGetCell(tile, out Vector2Int c)) continue;
                    w.survey.path.Add(new MainGameCellSave { x = c.x, y = c.y });
                }
                w.survey.daysRequired = days;
                w.survey.dayAccum = accum;
                w.survey.revealedThrough = through;
                w.survey.tileBudget = budget;
            }
        }

        static float FlatDistSq(Vector3 a, float x, float z)
        {
            float dx = a.x - x, dz = a.z - z;
            return dx * dx + dz * dz;
        }

        /// <summary>Node flags, pad fog and cleared "?" marks. Positions only match when the deposit seed matched.</summary>
        void RestoreWorldFog(MainGameWorldSnapshot w)
        {
            var sm = SectorManager.Instance;
            if (sm?.Sectors != null)
            {
                foreach (var ss in w.sectors)
                {
                    if (ss.sector < 0 || ss.sector >= sm.Sectors.Count || sm.Sectors[ss.sector] == null) continue;
                    var sector = sm.Sectors[ss.sector];
                    sector.IsLocked = ss.locked;
                    sector.IsExplored = ss.explored;
                    sector.IsDiscovered = ss.discovered;
                }
                foreach (var ns in w.nodes)
                {
                    if (ns.sector < 0 || ns.sector >= sm.Sectors.Count) continue;
                    var nodes = sm.Sectors[ns.sector]?.Nodes;
                    if (nodes == null || ns.node < 0 || ns.node >= nodes.Count) continue;
                    var node = nodes[ns.node];
                    if (node == null || (int)node.type != ns.type || FlatDistSq(node.position, ns.x, ns.z) > 1f) continue;
                    node.isExplored = ns.explored;
                    node.isDiscovered = ns.discovered;
                    if (ns.explored)
                    {
                        node.SetQuestionMarkVisible(false);
                        if (node.questionMarkGO != null) node.questionMarkGO.SetActive(false);
                    }
                    if (ns.hasVisual && node.visualGO != null && node.visualGO.activeSelf != ns.visualActive)
                        node.visualGO.SetActive(ns.visualActive);
                }
            }

            if (w.deposits.Count > 0)
            {
                foreach (var hr in Object.FindObjectsByType<HiddenResource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (hr == null || hr.IsDiscovered) continue;
                    Vector3 p = hr.transform.position;
                    foreach (var d in w.deposits)
                    {
                        if (!d.discovered || FlatDistSq(p, d.x, d.z) > 1f) continue;
                        hr.ForceDiscover();
                        break;
                    }
                }
            }

            if (w.clearedMarks.Count > 0)
            {
                foreach (var mark in Object.FindObjectsByType<MainGameDepositMark>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (mark == null) continue;
                    foreach (var cm in w.clearedMarks)
                    {
                        if (FlatDistSq(mark.GroundPoint, cm.x, cm.z) > 1f) continue;
                        mark.gameObject.SetActive(false);
                        break;
                    }
                }
            }
        }

        /// <summary>Amount left in each pad. Runs after the buildings so a restored mine's attach can't reset it.</summary>
        static int RestoreDepositAmounts(MainGameWorldSnapshot w)
        {
            if (w.deposits.Count == 0) return 0;
            int restored = 0;
            var used = new HashSet<int>();
            foreach (var gs in Object.FindObjectsByType<GatherableSupply>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (gs == null) continue;
                string supply = gs.Supply != null ? gs.Supply.name : "";
                Vector3 p = gs.transform.position;
                int best = -1;
                float bestD = 2.25f;
                for (int i = 0; i < w.deposits.Count; i++)
                {
                    if (used.Contains(i) || w.deposits[i].supply != supply) continue;
                    float d = FlatDistSq(p, w.deposits[i].x, w.deposits[i].z);
                    if (d > bestD) continue;
                    bestD = d;
                    best = i;
                }
                if (best < 0) continue;
                used.Add(best);
                gs.Amount = w.deposits[best].amount;
                restored++;
            }
            return restored;
        }

        List<string> loadedDiscoveredTypes;
        List<int> loadedDiscoveredFeatures;

        /// <summary>The boot fog pass resets discoveries; put the saved ones back after each pass.</summary>
        void ReapplyLoadedDiscoveries()
        {
            if (loadedDiscoveredTypes == null && loadedDiscoveredFeatures == null) return;
            DiscoverySystem.RestoreFromSave(loadedDiscoveredTypes, loadedDiscoveredFeatures);
        }

        void RestoreSurveyInProgress(MainGameSurveySave s)
        {
            var mission = MainGameSurveyMission.Instance;
            if (mission == null) return;
            if (s == null || !s.searching || s.path == null || s.path.Count == 0)
            {
                if (mission.IsSearching) mission.AbortForPlaytest();
                return;
            }
            var path = new List<int>(s.path.Count);
            foreach (var c in s.path)
            {
                int tile = RegisterBoardCell(new Vector2Int(c.x, c.y), MainGameBuildingId.None);
                if (tile >= 0) path.Add(tile);
            }
            mission.RestoreSearchFromSave(path, s.daysRequired, s.dayAccum, s.revealedThrough, s.tileBudget);
        }

        void CaptureWorldBuildings(List<MainGameWorldBuildingSave> list)
        {
            var all = new List<BaseBuilding>(BaseBuilding.ActiveBuildings);
            foreach (var u in MainGameConstruction.UnfinishedBuildings())
                if (!all.Contains(u)) all.Add(u);
            foreach (var b in all)
            {
                if (b == null || b.Owner != Owner.Player1) continue;
                if (commandPostVisual != null && b.gameObject == commandPostVisual) continue;
                BuildingSO def = b.ResolvedBuildingSO;
                if (def == null) continue;
                string key = DefinitionKey(def);
                // The Command Post is re-seated by EnsureCommandPostVisual on every boot.
                if (key.IndexOf("Command", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                var job = b.GetComponent<MainGameConstruction>();
                Vector3 p = b.transform.position;
                list.Add(new MainGameWorldBuildingSave
                {
                    definition = key,
                    x = p.x,
                    y = p.y,
                    z = p.z,
                    rotationY = b.transform.eulerAngles.y,
                    finished = job == null || job.IsFinished,
                    localWeeks = job != null ? job.SavedLocalWeeks : 0
                });
            }
        }

        static string DefinitionKey(BuildingSO def)
        {
            string key = !string.IsNullOrEmpty(def.Name) ? def.Name : def.name;
            return (key ?? "").Replace("(Clone)", "").Trim();
        }

        static Dictionary<string, BuildingSO> CollectBuildingDefinitions()
        {
            var defs = new Dictionary<string, BuildingSO>();
            void Add(BuildingSO d)
            {
                if (d == null || d.Prefab == null) return;
                string key = DefinitionKey(d);
                if (key.Length > 0 && !defs.ContainsKey(key)) defs[key] = d;
            }
            var deck = CardDeckController.Instance;
            if (deck != null && deck.MasterDeck != null)
                foreach (var card in deck.MasterDeck)
                    if (card is UnlockBuildingCardSO unlock) Add(unlock.buildingToUnlock);
            foreach (var d in Resources.LoadAll<BuildingSO>("Buildings")) Add(d);
            foreach (var d in Resources.FindObjectsOfTypeAll<BuildingSO>()) Add(d);
            // Load Resources/Cards unlock cards too so every building definition (Aquifer, Waste Recycler, etc.) is always resolvable on camp switch / save load.
            foreach (var card in Resources.LoadAll<GameDevTV.RTS.Player.UnlockBuildingCardSO>("Cards"))
                if (card != null) Add(card.buildingToUnlock);
            var wasteCard = Resources.Load<GameDevTV.RTS.Player.UnlockBuildingCardSO>("Cards/WasteRecyclerCard");
            if (wasteCard != null) Add(wasteCard.buildingToUnlock);
            var aquiferCard = Resources.Load<GameDevTV.RTS.Player.UnlockBuildingCardSO>("Cards/WaterIceAquiferCard");
            if (aquiferCard != null) Add(aquiferCard.buildingToUnlock);
            var heaterCard = MainGameExploitBuildings.CardFor(MainGameBuildingId.ModerateHeater);
            if (heaterCard != null) Add(heaterCard.buildingToUnlock);
            var pumpCard = MainGameExploitBuildings.CardFor(MainGameBuildingId.WaterPump);
            if (pumpCard != null) Add(pumpCard.buildingToUnlock);
            var farmCard = MainGameExploitBuildings.CardFor(MainGameBuildingId.OutdoorFarm);
            if (farmCard != null) Add(farmCard.buildingToUnlock);
            var hydroCard = MainGameExploitBuildings.CardFor(MainGameBuildingId.Hydroponics);
            if (hydroCard != null) Add(hydroCard.buildingToUnlock);
            var qrfCard = MainGameExploitBuildings.CardFor(MainGameBuildingId.QrfStation);
            if (qrfCard != null) Add(qrfCard.buildingToUnlock);
            var foundryCard = MainGameExploitBuildings.CardFor(MainGameBuildingId.Foundry);
            if (foundryCard != null) Add(foundryCard.buildingToUnlock);
            return defs;
        }

        void RestoreWorldBuildings(List<MainGameWorldBuildingSave> list)
        {
            if (list == null || list.Count == 0)
            {
                if (Colony != null && Colony.Board.Sites.Count > 0) RestoreMissingSiteVisuals(CollectBuildingDefinitions());
                return;
            }
            var defs = CollectBuildingDefinitions();
            foreach (var w in list)
            {
                if (w == null || string.IsNullOrEmpty(w.definition)) continue;
                if (!defs.TryGetValue(w.definition, out BuildingSO def))
                {
                    Debug.LogWarning($"[MainGameController] Load: no building definition named '{w.definition}'.");
                    continue;
                }
                // Item 50: loaded buildings snap to their aligned grid cell and a square heading too.
                var pos = ColonyTileGrid.SnapToCellCenterXZ(new Vector3(w.x, w.y, w.z));
                if (HasPlayerBuildingNear(w.definition, pos)) continue;
                // HGW-423: Power Cables are rendered as lightweight combined meshes by MainGamePowerCableVisuals, not per-tile BaseBuildings.
                if (MainGameCardMap.TryGetMainGameId(def, out var loadId) && loadId == MainGameBuildingId.PowerCable) continue;
                if (!w.finished && loadId != MainGameBuildingId.None
                    && TryGetTileIndex(pos, out int pendingTile) && !HasSiteOrBuilding(pendingTile)) continue;
                float loadYaw = Mathf.Round(w.rotationY / 90f) * 90f;
                var go = Object.Instantiate(def.Prefab, pos, Quaternion.Euler(0f, loadYaw, 0f));
                if (!go.TryGetComponent(out BaseBuilding building))
                {
                    Destroy(go);
                    continue;
                }
                building.BindBuildingDefinition(def);
                int weeks = 1;
                if (MainGameCardMap.TryGetMainGameId(def, out var buildId))
                    weeks = Mathf.Max(1, MainGameData.Get(buildId).BuildWeeks);
                var job = go.AddComponent<MainGameConstruction>();
                job.Begin(Owner.Player1, weeks);
                job.RestoreFromSave(w.finished, w.localWeeks);
                BlueprintDraftManager.LockBuilding(def.Name);
            }
            ReconcileMissingTileBuildingVisuals(defs);
            RestoreMissingSiteVisuals(defs);
            MainGameConstruction.ReconcileActiveJobs();
            MainGameBuildingRegistry.Invalidate();
            MainGamePowerCableVisuals.Refresh(this);
            RefreshBuildingEraVisuals();
        }

        /// <summary>HGW-341: apply subtle era architecture & aging visual styling to all placed colony buildings.</summary>
        public void RefreshBuildingEraVisuals()
        {
            if (Colony == null || Colony.Board == null) return;
            foreach (var b in BaseBuilding.ActiveBuildings)
            {
                if (b == null) continue;
                if (!TryResolveBuildingTile(b, out int tileIdx)) continue;
                if (tileIdx < 0 || tileIdx >= Colony.Board.Tiles.Count) continue;
                MainGameEraVisuals.ApplyToBuilding(b.gameObject, Colony, Colony.Board.At(tileIdx));
            }
        }

        /// <summary>
        /// Ensure every finished non-cable/non-CommandPost building on Colony.Board.Tiles has a live world visual.
        /// Heals camps (e.g. Hellas Lowlands Ice Aquifers) whose tile state recorded a finished building that was
        /// missing from snapshot.buildings on camp switch or save load.
        /// </summary>
        void ReconcileMissingTileBuildingVisuals(Dictionary<string, BuildingSO> defs)
        {
            if (Colony == null || Colony.Board == null || defs == null) return;
            var byId = new Dictionary<MainGameBuildingId, BuildingSO>();
            foreach (var kv in defs)
            {
                if (kv.Value == null) continue;
                if (MainGameCardMap.TryGetMainGameId(kv.Value, out var bid) && !byId.ContainsKey(bid))
                    byId[bid] = kv.Value;
            }
            foreach (var t in Colony.Board.Tiles)
            {
                if (t == null || t.Building == MainGameBuildingId.None
                    || t.Building == MainGameBuildingId.CommandPost
                    || t.Building == MainGameBuildingId.PowerCable)
                    continue;
                if (!TryGetCell(t.Index, out var cell)) continue;
                Vector3 pos = ColonyTileGrid.SnapToCellCenterXZ(ColonyTileGrid.CellToWorldOnGround(cell));
                if (!byId.TryGetValue(t.Building, out var def) || def == null || def.Prefab == null) continue;
                string key = DefinitionKey(def);
                if (HasPlayerBuildingNear(key, pos)) continue;
                var go = Object.Instantiate(def.Prefab, pos, Quaternion.identity);
                if (!go.TryGetComponent(out BaseBuilding building))
                {
                    Destroy(go);
                    continue;
                }
                building.BindBuildingDefinition(def);
                int weeks = Mathf.Max(1, MainGameData.Get(t.Building).BuildWeeks);
                var job = go.AddComponent<MainGameConstruction>();
                job.Begin(Owner.Player1, weeks);
                job.RestoreFromSave(true, weeks);
                BlueprintDraftManager.LockBuilding(def.Name);
            }
        }

        static bool HasPlayerBuildingNear(string key, Vector3 pos)
        {
            foreach (var b in BaseBuilding.ActiveBuildings)
            {
                if (b == null || b.Owner != Owner.Player1 || b.ResolvedBuildingSO == null) continue;
                if (DefinitionKey(b.ResolvedBuildingSO) != key) continue;
                if ((b.transform.position - pos).sqrMagnitude < 4f) return true;
            }
            foreach (var b in MainGameConstruction.UnfinishedBuildings())
            {
                if (b == null || b.Owner != Owner.Player1 || b.ResolvedBuildingSO == null) continue;
                if (DefinitionKey(b.ResolvedBuildingSO) != key) continue;
                if ((b.transform.position - pos).sqrMagnitude < 4f) return true;
            }
            return false;
        }

        bool HasSiteOrBuilding(int tile)
        {
            if (Colony == null || tile < 0 || tile >= Colony.Board.Tiles.Count) return false;
            if (Colony.Board.At(tile).Building != MainGameBuildingId.None) return true;
            foreach (var s in Colony.Board.Sites) if (s.Tile == tile) return true;
            return false;
        }

        /// <summary>HGW-407 pass 4: older saves lost unfinished sites' scaffolds; put one back per site.</summary>
        void RestoreMissingSiteVisuals(Dictionary<string, BuildingSO> defs)
        {
            if (Colony == null || defs == null) return;
            foreach (var s in Colony.Board.Sites)
            {
                if (s == null || s.Id == MainGameBuildingId.None || s.Id == MainGameBuildingId.CommandPost || s.Id == MainGameBuildingId.PowerCable) continue;
                if (!TryGetCell(s.Tile, out var cell)) continue;
                bool have = false;
                foreach (var b in MainGameConstruction.UnfinishedBuildings())
                    if (b != null && TryGetTileIndex(b.transform.position, out int ti) && ti == s.Tile) { have = true; break; }
                if (have) continue;
                BuildingSO def = null;
                foreach (var kv in defs)
                    if (kv.Value != null && kv.Value.Prefab != null && MainGameCardMap.TryGetMainGameId(kv.Value, out var bid) && bid == s.Id) { def = kv.Value; break; }
                if (def == null) continue;
                Vector3 pos = ColonyTileGrid.SnapToCellCenterXZ(ColonyTileGrid.CellToWorldOnGround(cell));
                if (HasPlayerBuildingNear(DefinitionKey(def), pos)) continue;
                var go = Object.Instantiate(def.Prefab, pos, Quaternion.identity);
                if (!go.TryGetComponent(out BaseBuilding building)) { Destroy(go); continue; }
                building.BindBuildingDefinition(def);
                var job = go.AddComponent<MainGameConstruction>();
                job.Begin(Owner.Player1, Mathf.Max(1, MainGameData.Get(s.Id).BuildWeeks));
                job.RestoreFromSave(false, 0);
                BlueprintDraftManager.LockBuilding(def.Name);
            }
        }

        /// <summary>HGW-407 pass 4: a save that says the Deep-Core is being built but has no such job gets its cost back.</summary>
        void RecoverLostMaterialsMine()
        {
            if (Colony == null || !Colony.MaterialsMineUnderConstruction) return;
            foreach (var b in MainGameConstruction.UnfinishedBuildings())
            {
                if (b == null || b.ResolvedBuildingSO == null) continue;
                if (DiscoverySystem.TryGetMineResourceType(b.ResolvedBuildingSO, out string type)
                    && MainGameResourceIdUtil.NamesMatch(MainGameResourceId.Minerals, type)) return;
            }
            Colony.RecoverLostMaterialsMine();
            Debug.Log("[MainGameController] Load: the Deep-Core Mining Laser site was missing; refunded its cost.");
        }

        /// <summary>Continue from a slot with a snapshot: restore once the board exists, then leave the clock paused.</summary>
        void TryApplyPendingLoad()
        {
            var snap = MainGameSaveSlots.PendingLoad;
            if (snap == null || !syncedFromPlanet || Colony == null) return;
            // Continue on another seed reloads the scene. This scene has one frame left: applying here used to null the
            // pending load, so the reloaded scene started a fresh run and the next autosave replaced the slot (Brian t259u).
            if (!MainGameSaveSlots.LoadMayApplyNow) return;
            MainGameSaveSlots.PendingLoad = null;
            // HGW-205: restoring saved buildings runs their normal Finish(), which radios
            // "<building> is complete and coming online." Saved buildings are not new completions, so the
            // build-online radio line (text and voice) is short-circuited for the whole load.
            MainGameSaveSlots.ApplyingSnapshot = true;
            try
            {
                ApplyLoadedSnapshot(snap);
                MainGameSaveSlots.MarkLoadApplied();
                MainGameRevealGhosts.RefreshIceGhostsForRevealedPads(); // ghosts follow the loaded board: covered or still-hidden ice keeps none
                if (PlanetGenerator.Instance != null)
                {
                    MartianSurfaceRockScatter.Rebuild(PlanetGenerator.Instance);
                    PlanetGenerator.Instance.ApplyMainGameRockScatterAfterCampReady();
                    RefreshMainGameGroundAlignedVisuals();
                }
                // HGW-252: explored Minerals/Iron/Regolith deposits get their reveal ghosts back after the terrain settles.
                MainGameRevealGhosts.RefreshDepositGhostsForExploredNodes();
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[MainGameController] Load failed: {e}");
                MainGameSaveSlots.PendingNotice = "Part of that save couldn't be loaded, so the colony may be missing something. Autosave is off for this run so the slot keeps its save. The Console has the details.";
            }
            finally
            {
                MainGameSaveSlots.ApplyingSnapshot = false;
                // HGW-403: if the load failed before the rock rebuild, still make sure the deferred scatter exists.
                if (PlanetGenerator.Instance != null
                    && PlanetGenerator.Instance.transform.Find(MartianSurfaceRockScatter.RootName) == null)
                    PlanetGenerator.Instance.ApplyMainGameRockScatterAfterCampReady();
            }
        }

        void ApplyLoadedSnapshot(MainGameGameSnapshot snap)
        {
            if (snap.colony == null) return;
            if (snap.hasLandingCell
                && LandingSiteResourceLayout.ActiveLandingCell != new Vector2Int(snap.landingCellX, snap.landingCellY))
                Debug.LogWarning("[MainGameController] Load: the landing site differs from the save; tiles map by cell.");

            int TileFor(MainGameTileSave t)
            {
                if (t.hasCell) return RegisterBoardCell(new Vector2Int(t.cellX, t.cellY), MainGameBuildingId.None);
                return t.index >= 0 && t.index < Colony.Board.Tiles.Count ? t.index : -1;
            }

            var world = snap.world ?? new MainGameWorldSnapshot();
            bool sameLayout = snap.depositSeed != 0 && snap.depositSeed == MainGameDepositSeed.Current;
            if (snap.depositSeed != 0 && !sameLayout)
                Debug.LogWarning("[MainGameController] Load: deposits were placed with a different seed; pads and \"?\" marks keep this scene's layout.");

            Colony.ApplySnapshot(snap.colony, TileFor);
            // PK 25 (b): built Gas Wells from older saves are refunded at the demolish rate (Mars has no gas).
            int gasRefund = MainGameMarsResources.RemoveGasWells(snap.buildings, out int gasWells);
            if (gasWells > 0)
            {
                Colony.AddStock(MainGameResourceId.Minerals, gasRefund);
                Debug.Log($"[MainGameController] Load: refunded {gasWells} Gas Well(s) for {gasRefund} Materials (PK 25 b).");
            }
            if (sameLayout) RestoreWorldFog(world);
            RestoreWorldBuildings(snap.buildings);
            int padsRestored = sameLayout ? RestoreDepositAmounts(world) : 0;

            // Redraw earlier surveys from the restored board: fog, dirt trails, cleared "?" marks, ice markers.
            var revealedTiles = new List<int>();
            for (int i = 0; i < Colony.Board.Tiles.Count; i++)
                if (Colony.Board.At(i).Revealed) revealedTiles.Add(i);
            MainGameSurveyMission.RestoreSurveyedVisuals(this, revealedTiles, new List<int>(Colony.SurveyTrailTiles));

            // Finishing restored buildings can touch colony state (mine discovery, ice checks). Put the save back on top.
            Colony.ApplySnapshot(snap.colony, TileFor);
            RecoverLostMaterialsMine();
            RestoreSurveyInProgress(world.survey);
            loadedDiscoveredTypes = new List<string>(world.discoveredTypes ?? new List<string>());
            loadedDiscoveredFeatures = new List<int>(world.discoveredFeatures ?? new List<int>());
            ReapplyLoadedDiscoveries();
            Colony.AuditFootprintClaimsAfterLoad();

            // Briefings already seen are skipped; the clock stays paused (Brian t659u defaults).
            openingBriefingShown = true;
            // A colony saved on the Prologue Complete screen (not yet continued) gets that choice again.
            prologueVictoryCelebrated = snap.prologueVictoryCelebrated && Colony.TerraformChapterActive;
            contractGameOverShown = false;
            var hud = GameDevTV.RTS.UI.MainGameHUD.Instance;
            hud?.DismissBriefingForLoad();
            GameDevTV.RTS.UI.MainGamePlanetMapUI.Instance?.HideForLoad();
            MainGameTimeLapse.Instance?.RestoreFromSave(snap.playsLeft, snap.weekAccum, Colony.ContractCancelled);
            // HGW-372 (Brian 2026-12-27: "It also started at night."): a Continue that lands in the dark (the Age starter
            // saves sit at 00:00, 04:03 and 18:05) moves the clock to mid-morning of the same colony day, so the colony is
            // visible. Same day = no date, week or year change, and the hours are not simulated.
            bool continueLoadIn = MainGameSaveSlots.ContinueLoadIn;
            MainGameSaveSlots.ContinueLoadIn = false;
            if (continueLoadIn && !Colony.ContractCancelled)
                MainGameTimeLapse.Instance?.MoveLoadedNightToMorning();

            MainGameConstruction.ReconcileActiveJobs();
            MainGameBuildingRegistry.Invalidate();
            RefreshHandUnlocks();
            handSeeded = true;
            MainGameIceMarkers.Instance?.RebuildAll();
            MainGameIceMarkers.Instance?.EnsureMarkersForActiveObjectives();
            MainGameSearchedTiles.Instance?.RefreshAll();
            HexGridManager.Instance?.RefreshAllOutlineVisibility();
            ArmResourceFogReapply(4f);
            if (sameLayout) RestoreWorldFog(world);
            Colony.RestoreTerraformWorld();
            Colony.ApplyPendingGeoscapeUnlocksOnActiveBoard(this); // HGW-398
            if (Colony.TakeFreshCampPending()) LayCampFlavorIce();
            MainGameCampLights.RebuildFromBoard(this);
            MainGameOrganicDistrictVisuals.RebuildNow();
            hud?.Refresh(Colony);
            hud?.RefreshTimeControls();
            FrameCameraOnCommandPost();
            // Screens that were up when the game saved come back: defeat, a waiting Upgrade screen, Prologue Complete.
            if (Colony.ContractCancelled)
                TryTriggerMainGameContractGameOver();
            else
            {
                hud?.PresentExploreDilemmaIfPending(Colony);
                hud?.PresentUpgradeIfPending();
                TryCelebrateMainGameVictory();
            }
            Debug.Log($"[MainGameController] Loaded slot {MainGameSaveSlots.ActiveSlot + 1}: week {Colony.Week}, step {Colony.MainGameStep}, " +
                      $"crew {Colony.Roster.Count}, buildings {snap.buildings.Count}, seed match {sameLayout}, pads {padsRestored}, " +
                      $"trail {Colony.SurveyTrailTiles.Count}, survey out {MainGameSurveyMission.Instance != null && MainGameSurveyMission.Instance.IsSearching}.");
        }

        /// <summary>
        /// Planet map (PK item 18): store this camp and load another one. Same path as Continue: the scene reloads on the
        /// other camp's deposit seed and the controller applies its snapshot once the board is ready.
        /// </summary>
        public bool SwitchToCamp(int index, out string why)
        {
            why = "";
            Colony?.OnBeforeCampSwitch();
            if (Colony == null || !TryCaptureSnapshot(out var current)) { why = "The camp isn't ready yet."; return false; }
            var next = Colony.PrepareCampSwitch(index, current, out int seed, out why);
            if (next == null) return false;
            var name = MainGamePlanetData.Sectors[index].Name;
            MainGameCampFlavor.Current = MainGamePlanetData.Sectors[index].Specialty;
            MainGameDepositSeed.PendingSeed = seed;
            MainGameSaveSlots.PendingLoad = next;
            MainGameSaveSlots.ContinueLoadIn = false; // HGW-372: a camp switch is not a fresh load-in
            MainGameSaveSlots.PendingNotice = $"You are at the {name} camp. The clock runs at 1x (Space pauses); the other camps keep working on their own.";
            Debug.Log($"[MainGameController] Camp switch to {name} (seed {seed}, fresh {next.colony.freshCampPending}).");
            // Fix #3: leave no Starship cutaway / ride-along state behind from the camp being left.
            if (GameDevTV.RTS.UI.MainGameStarshipInteriorUI.IsOpen || GameDevTV.RTS.UI.MainGameShipView3D.IsOpen)
                GameDevTV.RTS.UI.MainGameStarshipInteriorUI.Close();
            if (MainGameStarshipInterior.IsOpen) MainGameStarshipInterior.CloseCutaway();
            if (MainGameSpectate.IsActive) MainGameSpectate.Exit(restoreCamera: false);
            GameDevTV.RTS.UI.MainMenuUI.ReloadForCampSwitch();
            return true;
        }

        /// <summary>A newly founded outpost's flavor: extra ice pads on polar and lowland maps, 3–6 hexes from the camp.</summary>
        void LayCampFlavorIce()
        {
            int want = MainGameCampFlavor.ExtraIcePads(Colony.ActiveCamp.Def.Specialty);
            if (want <= 0) return;
            int home = -1;
            for (int i = 0; i < Colony.Board.Tiles.Count; i++)
                if (Colony.Board.At(i).Building == MainGameBuildingId.CommandPost) { home = i; break; }
            if (home < 0 || !TryGetCell(home, out var homeCell)) return;
            var picks = new List<(int dist, int tile)>();
            for (int i = 0; i < Colony.Board.Tiles.Count && i < indexToCell.Count; i++)
            {
                var t = Colony.Board.At(i);
                if (t.Building != MainGameBuildingId.None || t.Feature != MainGameFeature.None || Colony.Board.Sites.Exists(s => s.Tile == i)) continue;
                int d = ColonyTileGrid.HexDistance(homeCell, indexToCell[i]);
                if (d < 3 || d > 6) continue;
                picks.Add((d, i));
            }
            picks.Sort((a, b) => a.dist != b.dist ? a.dist.CompareTo(b.dist) : a.tile.CompareTo(b.tile));
            int laid = 0, last = -99;
            foreach (var p in picks)
            {
                if (laid >= want) break;
                if (laid > 0 && ColonyTileGrid.HexDistance(indexToCell[p.tile], indexToCell[last]) < 2) continue;
                var t = Colony.Board.At(p.tile);
                t.Feature = MainGameFeature.Ice;
                t.DepositLeft = 300;
                t.Revealed = false;
                last = p.tile;
                laid++;
            }
            Debug.Log($"[MainGameController] {Colony.ActiveCamp.Def.Name}: laid {laid} extra ice pads.");
        }

        /// <summary>HGW-358: board tile already registered for a cell (never mints a new tile).</summary>
        public bool TryGetExistingTileAtCell(Vector2Int cell, out int index) => cellToIndex.TryGetValue(cell, out index);

        /// <summary>HGW-358: board tile under a world point, only if that cell is already on the board.</summary>
        public bool TryGetExistingTileIndex(Vector3 world, out int index) =>
            cellToIndex.TryGetValue(ColonyTileGrid.WorldToCell(world), out index);

        public bool TryGetCell(int index, out Vector2Int cell)
        {
            if (index < 0 || index >= indexToCell.Count)
            {
                cell = default;
                return false;
            }
            cell = indexToCell[index];
            return true;
        }

        public void EndWeek()
        {
            if (Colony == null) return;
            if (Colony.ContractCancelled)
            {
                MainGameTimeLapse.Instance?.EndRun();
                TryTriggerMainGameContractGameOver();
                return;
            }
            bool alreadyComplete = Colony.MainGameStep >= MainGameData.MainGameSteps;
            MainGameSurveyMission.Instance?.FinishOnEndWeek();
            MainGameTimeLapse.Instance?.NotifyManualEndWeek();
            var log = Colony.EndWeek();
            MainGameConstruction.NotifyWeekAdvanced();
            foreach (string line in log)
                Debug.Log($"[MainGame Week {Colony.Week}] {line}");
            if (Colony.ContractCancelled)
                MainGameTimeLapse.Instance?.EndRun();
            var hud = GameDevTV.RTS.UI.MainGameHUD.Instance;
            if (alreadyComplete && !Colony.TerraformChapterActive)
                hud?.ShowNote(log);
            else
                hud?.ShowWeekReport(log);
            // Forced: the throttled refresh could skip it, leaving the banner one shift behind the open report (GB-46).
            GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(Colony, true);
            RefreshHandUnlocks();
            MainGameIceMarkers.Instance?.Refresh();
            // Autosave at shift end (PK item 16). Falls back to the metadata line when there is nothing to snapshot.
            if (!MainGameSaveSlots.SaveNow("week end"))
                MainGameSaveSlots.RecordProgress(Colony.MainGameStep, Colony.Week, Colony.TerraformChapterActive, Colony.ContractCancelled);

            if (Colony.ContractCancelled)
                TryTriggerMainGameContractGameOver();
            else
                TryCelebrateMainGameVictory();
        }

        /// <summary>Corporation pulled the contract — full-screen game over (same overlay path as Acts defeat).</summary>
        public void TryTriggerMainGameContractGameOver()
        {
            if (contractGameOverShown || Colony == null || !Colony.ContractCancelled)
                return;

            contractGameOverShown = true;
            MainGameTimeLapse.Instance?.EndRun();
            MainGameSurveyMission.Instance?.AbortForPlaytest();
            MainGameDroneScan.Instance?.CancelPaint();
            MainGameDroneScan.Instance?.SetScanMode(false);

            GameOverManager.LastOutcomeDetail = string.IsNullOrEmpty(Colony.ContractMessage)
                ? "The corporation cancelled the contract. The mission is over."
                : Colony.ContractMessage;

            GameDevTV.RTS.UI.MainGameHUD.Instance?.HideBriefingForGameOver();
            MainGameGameOverBootstrap.EnsurePresent();
            GameOverUI.EnsureAllSubscribed();
            if (GameOverManager.Instance != null)
                GameOverManager.Instance.TriggerGameOver(GameOverManager.GameOverReason.MainGameContractCancelled);
            else
                Debug.LogError("[MainGameController] GameOverManager missing — cannot show contract game over.");
        }

        /// <summary>Step 6 reached — show the same victory overlay as Colony Acts (once per run).</summary>
        public void TryCelebrateMainGameVictory()
        {
            TryCelebrateLivingPlanet();
            if (prologueVictoryCelebrated || Colony == null || Colony.ContractCancelled) return;
            if (Colony.MainGameStep < MainGameData.MainGameSteps) return;
            if (Colony.TerraformChapterActive) return;
            if (Colony.HasPendingUpgradeJuncture) return;
            var hud = GameDevTV.RTS.UI.MainGameHUD.Instance;
            if (hud != null && hud.BriefingBlocksClicks) return;

            prologueVictoryCelebrated = true;
            MainGameTimeLapse.Instance?.EndRun();
            // Same as the contract-cancelled path: no briefing card under the victory overlay.
            GameDevTV.RTS.UI.MainGameHUD.Instance?.HideBriefingForGameOver();
            MainGameGameOverBootstrap.EnsurePresent();
            GameOverManager.LastOutcomeDetail =
                "Corporation contract held — ice, air, housing, and the dust storm. The opening mission is complete.";
            GameOverUI.EnsureAllSubscribed();
            if (GameOverManager.Instance != null)
                GameOverManager.Instance.TriggerVictory();
            else
                Debug.LogError("[MainGameController] GameOverManager missing — cannot show prologue victory.");
        }

        /// <summary>The living-planet win (PK item 18, breathable-oxygen line approved Brian t680s2531). Shown once per run.</summary>
        public void TryCelebrateLivingPlanet()
        {
            if (Colony == null || Colony.ContractCancelled || !Colony.LivingPlanetWon || Colony.LivingPlanetCelebrated) return;
            if (Colony.HasPendingUpgradeJuncture) return;
            var hud = GameDevTV.RTS.UI.MainGameHUD.Instance;
            if (hud != null && hud.BriefingBlocksClicks) return;
            Colony.MarkLivingPlanetCelebrated();
            MainGameTimeLapse.Instance?.EndRun();
            hud?.HideBriefingForGameOver();
            MainGameGameOverBootstrap.EnsurePresent();
            GameOverManager.LastOutcomeDetail = Colony.LivingPlanetSummary();
            GameDevTV.RTS.UI.GameOverUI.NextVictoryHeadline = "A LIVING PLANET";
            GameOverUI.EnsureAllSubscribed();
            if (GameOverManager.Instance != null)
                GameOverManager.Instance.TriggerVictory();
            else
                Debug.LogError("[MainGameController] GameOverManager missing — cannot show the living-planet win.");
        }

        /// <summary>Dismiss the contract win screen and start the post-contract terraform chapter.</summary>
        public void ContinueTerraformChapter()
        {
            if (Colony == null || Colony.ContractCancelled) return;
            if (Colony.MainGameStep < MainGameData.MainGameSteps) return;
            GameDevTV.RTS.UI.GameOverUI.HideAllForNewRun();
            Time.timeScale = 1f;
            MainGameTimeLapse.Instance?.ResumeAfterContractVictory();
            Colony.BeginTerraformChapter();
            GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(Colony);
            var log = new System.Collections.Generic.List<string>();
            log.Add(Colony.LastTerraformNote);
            log.Add(Colony.ContinueTeachingNote()); // Brian t719u-t720u
            GameDevTV.RTS.UI.MainGameHUD.Instance?.ShowNote(log);
            // PK item 18 phase 1 (Brian t678s2514): the planet map opens so the player can found a second camp.
            GameDevTV.RTS.UI.MainGamePlanetMapUI.Open();
        }

        /// <summary>
        /// Run story checks and show any step-advance narration (Deep-Core finishing used to
        /// swallow the Habitat Dome instruction because the log was discarded).
        /// </summary>
        public void StoryCheckAndAnnounce()
        {
            if (Colony == null) return;
            var log = new List<string>();
            Colony.StoryCheck(log);
            if (log.Count > 0)
                GameDevTV.RTS.UI.MainGameHUD.Instance?.ShowNote(log);
            else
                GameDevTV.RTS.UI.MainGameHUD.Instance?.PresentUpgradeIfPending();
        }

        bool skipStoryMineRebind;
        internal bool SkipStoryMineRebind => skipStoryMineRebind;

        public void RefreshHandUnlocks()
        {
            var deck = CardDeckController.Instance;
            if (deck == null || refreshingHand) return;
            refreshingHand = true;
            ignoreNextDeckChanged = true;
            try
            {
                if (Colony != null && Colony.MainGameStep >= 2)
                {
                    MainGameMineExtractor.RebindFinishedMines();
                    skipStoryMineRebind = true;
                    try { StoryCheckAndAnnounce(); }
                    finally { skipStoryMineRebind = false; }
                }
                if (Colony != null && Colony.AsksForMaterialsMine())
                    EnsureMaterialsSurveyTarget();
                if (Colony != null && Colony.SecondIceSurveyOpen && !Colony.SecondIceDrill())
                    EnsureSecondIceSurveyTarget();
                // Second-ice aquifer ghost: re-seat when the find flag is set (mesh-pivot AquiferCovers used to skip it).
                if (Colony != null && Colony.SecondIceSurveyOpen && Colony.SecondIceObjectiveFound
                    && !Colony.SecondIceDrill())
                {
                    // Found-but-still-hidden ice pad (Brian t466u): uncover it so the ghost's hexes pass the ice-range rule.
                    int healedIce = Colony.HealFoundSecondIce();
                    if (healedIce >= 0)
                    {
                        MainGameVisionThrottle.QueueSurveyFog(this, new List<int> { healedIce });
                        MainGameIceMarkers.Instance?.OnTileRevealed(healedIce);
                    }
                    MainGameRevealGhosts.RefreshIceGhostsForRevealedPads();
                }
                if (!deck.RebuildMainGameHand(Colony))
                    return;
                GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(Colony);
            }
            finally
            {
                ignoreNextDeckChanged = false;
                refreshingHand = false;
            }
        }

        float fogReapplyUntil;

        void LateUpdate()
        {
            if (!IsActive || Colony == null) return;

            MainGameGroundVisualTuning.Tick();
            MainGameDayNight.Tick();
            MainGameDustStormVisuals.Tick();
            MainGamePowerCableVisuals.Tick(this);
            MainGamePressurizedCorridors.Tick();   // Item 50: right-angle connector tubes between pressurized buildings
            MainGameOrganicDistrictVisuals.Tick(); // Visual perimeter organic residential & civic districts
            MainGameZonedPlacementPads.Tick();     // FP2-style predetermined zoned placement pads
            MainGamePlacementGridOverlay.Tick();   // Item 50: faint square grid while a building ghost is out

            // Stacking risk: a play or a quiet shift changed the strain, so hand cards show the new chance.
            if (Colony.ConsumeStrainDirty()) RefreshHandUnlocks();

            // Planet gen / Acts bootstrap can re-show deposits after the first fog pass.
            if (Time.unscaledTime < fogReapplyUntil && Time.frameCount % 15 == 0)
            {
                MainGameResourceFog.ApplyHiddenState();
                ReapplyLoadedDiscoveries();
            }
        }

        public void ArmResourceFogReapply(float seconds = 3f)
        {
            fogReapplyUntil = Mathf.Max(fogReapplyUntil, Time.unscaledTime + seconds);
            MainGameResourceFog.ApplyHiddenState();
            ReapplyLoadedDiscoveries();
        }

        /// <summary>
        /// Fresh prologue run for player-style playtests: board sync, deposit bootstrap, fog, ice markers.
        /// </summary>
        public void BeginNewMainGameRunForPlaytest()
        {
            MainGameHorizontalSlice.CancelTourForFullRun();
            ResetProloguePlanetVisuals();
            loadedDiscoveredTypes = null;
            loadedDiscoveredFeatures = null;
            MainGameSurveyMission.Instance?.AbortForPlaytest();
            MainGameDroneScan.Instance?.SetScanMode(false);
            Colony = MainGameColony.CreateLanding();
            syncedFromPlanet = false;
            handSeeded = false;
            openingBriefingShown = false;
            prologueVictoryCelebrated = false;
            contractGameOverShown = false;
            // Clear the previous run's Game Over / victory overlay and ended-run clock.
            GameOverManager.Instance?.ResetForNewRun();
            GameOverUI.HideAllForNewRun();
            MainGameTimeLapse.Instance?.ResetForNewRun();
            MainGameUiPlaythrough.ResetSession();
            MainGameUiPlaythrough.BlindBoardOnly = false;
            MainGameOrganicDistrictVisuals.Clear();
            MainGameIceMarkers.Instance?.ClearAllMarkers();
            MainGameWorldQuestionLabel.UpgradeAllSectorQuestionMarks();
            if (PlanetGenerator.Instance != null)
                HandlePlanetGenerated();
            else
                TrySyncWhenReady();
            PlayerInput.Instance?.ApplyMainGameDefaultZoom();
            var hand = Object.FindAnyObjectByType<GameDevTV.RTS.UI.Containers.BottomBarActionsUI>();
            hand?.ApplyMainGameCompactLayout();
            Debug.Log("[MainGameController] BeginNewMainGameRunForPlaytest — bootstrap applied.");
        }

        static void ResetProloguePlanetVisuals()
        {
            if (!Application.isPlaying) return;
            var plants = GameObject.Find("Outdoor Plants");
            if (plants != null)
                Object.Destroy(plants);
            GameDevTV.RTS.Environment.ClimateVisualStages.PlanetLookOverride = -1f;
            MainGamePlanetLookFx.TintGround(Color.white);
            MainGamePlanetLookFx.Apply(0f, 0f);
            GameDevTV.RTS.Environment.ClimateVisualStages.Instance?.RecalculateTarget();
            MainGamePerformanceBudget.ApplyIfNeeded();
        }
    }
}
