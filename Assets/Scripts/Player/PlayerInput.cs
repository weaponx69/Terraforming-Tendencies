using System.Collections;
using System.Collections.Generic;
using GameDevTV.RTS.EventBus;
using GameDevTV.RTS.Events;
using GameDevTV.RTS.Units;
using GameDevTV.RTS.Commands;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Audio;
using Unity.Cinemachine;
using Unity.Cinemachine.TargetTracking;
using UnityEngine;
using UnityEngine.InputSystem;
using System.Linq;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.LowLevel;
using GameDevTV.RTS.Utilities;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.UI;
using GameDevTV.RTS.UI.Containers;
using GameDevTV.RTS.MainGame;
using TMPro;

namespace GameDevTV.RTS.Player
{
    public class PlayerInput : MonoBehaviour
    {
        [SerializeField] private Transform cameraTarget;
        [SerializeField] private CinemachineCamera cinemachineCamera;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private CameraConfig cameraConfig;
        [SerializeField] private LayerMask selectableUnitsLayers;
        [SerializeField] private LayerMask interactableLayers;
        [SerializeField] private LayerMask floorLayers;
        [SerializeField] private bool highlightTrace;
        [SerializeField] private RectTransform selectionBox;
        [SerializeField] [ColorUsage(showAlpha: true, hdr: true)]
        private Color errorTintColor = Color.red;
        [SerializeField] [ColorUsage(showAlpha: true, hdr: true)]
        private Color errorFresnelColor = new (4, 1.7f, 0, 2);
        [SerializeField] [ColorUsage(showAlpha: true, hdr: true)]
        private Color availableToPlaceTintColor = new (0.2f, 0.65f, 1, 2);
        [SerializeField] [ColorUsage(showAlpha: true, hdr: true)]
        private Color availableToPlaceFresnelColor = new(4, 1.7f, 0, 2);
        [SerializeField] [ColorUsage(showAlpha: true, hdr: true)]
        private Color joinedTileTintColor = new (0.15f, 1.1f, 0.35f, 2);
        [SerializeField] [ColorUsage(showAlpha: true, hdr: true)]
        private Color joinedTileFresnelColor = new (0.4f, 4f, 1.2f, 2);

        private Vector2 startingMousePosition;
        // World XZ velocity left over from a middle-mouse flick (globe spin).
        private Vector3 globeSpinVelocity;

        private BaseCommand activeCommand;
        private List<ISelectable> commandTargetUnits = new(12);
        private GameObject ghostInstance;
        private Renderer ghostRenderer;
        private GameObject tileFootprint;
        private readonly List<LineRenderer> joinLines = new();
        // PK 32 (b): reactor exclusion (red) and caution (amber) rings while placing a reactor, or a home near one.
        private readonly List<LineRenderer> reactorRingLines = new();
        private bool reactorRingsWanted;
        private readonly List<BaseBuilding> joinNeighbors = new();
        private readonly List<MeshRenderer> comboHaloQuads = new();
        private readonly List<TextMeshProUGUI> comboLinkLabels = new();
        private readonly List<Vector3> comboLinkWorldPos = new();
        private readonly List<Vector2Int> comboNeighborCells = new();
        private Canvas comboOverlayCanvas;
        private TextMeshProUGUI comboSummaryLabel;
        private Vector3 comboSummaryWorldPos;
        private Vector2Int? lastComboPreviewCell;
        private BuildingSO lastComboPreviewBuilding;
        private Vector2Int? tileGhostStickyCell;
        string placementCaption;
        private int lastJoinCount = -1;
        private bool lastGhostRestrictionsPass = true;
        private int restrictionAgreeFrames;
        private bool displayedRestrictionsPass = true;
        private Material tileFootprintMaterial;
        private static readonly int TINT = Shader.PropertyToID("_Tint");
        private static readonly int FRESNEL = Shader.PropertyToID("_FresnelColor");
        private static readonly RaycastHit[] ghostRayHits = new RaycastHit[24];
        private const int RestrictionHysteresisFrames = 4;
        private bool wasMouseDownOnUI;
        private CinemachineFollow cinemachineFollow;
        private float zoomStartTime;
        private float rotationStartTime;
        private Vector3 startingFollowOffset;
        private float targetZoomDistance;
        /// <summary>Smoothed altitude for MainGame zoom + tilt (scroll only moves <see cref="targetZoomDistance"/>).</summary>
        float smoothedZoomDistance;
        Vector3 mainGameOrbitBack = new(0f, 0f, -1f);

        // Hold-right-mouse mouse look in the tactical MainGame view (Brian 2026-12-09).
        /// <summary>Right-mouse movement past this (pixels, at 96 dpi) is a look drag, not a right-click. Spectate uses 5.</summary>
        public const float RightLookDragThresholdPx = 6f;
        const float RightLookDegPerPixel = 0.15f; // same as the spectate mouselook
        bool rightLookPressed;
        bool rightLookEngaged;
        Vector2 rightLookSamplePos;
        bool rightLookSuppressRelease;
        bool rightLookCursorLocked;
        Vector2 rightLookPressPos;
        float rightLookPitchOffsetDeg;
        private float maxRotationAmount;
        private HashSet<AbstractUnit> aliveUnits = new(100);
        private HashSet<AbstractUnit> addedUnits = new(24);
        private List<ISelectable> selectedUnits = new(12);

        private bool hasMouseMoved;
        private Vector2 lastMousePosition;
        private int currentSectorIndex = -1;
        private GlobalCommander globalCommander;
        private GameDevTV.RTS.Environment.HexGridManager.HexTile currentHex;
        private GameDevTV.RTS.Environment.HexGridManager.HexTile hoveredHex;

        public static PlayerInput Instance { get; private set; }

        /// <summary>
        /// MainGame.unity is intentionally minimal; ensure gameplay input + Cinemachine on the main camera.
        /// </summary>
        /// <summary>Default Unity camera pose when Cinemachine never took over.</summary>
        public static bool IsGameplayCameraAtDefaultPose()
        {
            var cam = Instance != null ? Instance.GameplayCamera : Camera.main;
            if (cam == null) return true;
            Vector3 p = cam.transform.position;
            return p.x * p.x + (p.z + 10f) * (p.z + 10f) < 4f && p.y < 2.5f;
        }

        /// <summary>Split CM stack and wire follow — no recenter (safe every frame).</summary>
        public static void EnsureMainGameCameraRigOnly()
        {
            if (!Application.isPlaying) return;
            EnsureOnMainCameraForSlice();
        }

        public static void EnsureOnMainCameraForSlice()
        {
            if (!Application.isPlaying) return;

            Camera cam = Camera.main;
            if (cam == null)
            {
                foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
                {
                    if (c != null && c.CompareTag("MainCamera"))
                    {
                        cam = c;
                        break;
                    }
                }
            }

            if (cam == null) return;

            if (cam.GetComponent<PlayerInput>() == null)
            {
                cam.gameObject.AddComponent<PlayerInput>();
                Debug.LogWarning("[PlayerInput] MainGame slice: added PlayerInput to Main Camera (save MainGame.unity to persist).");
            }

            if (!cam.TryGetComponent<CinemachineBrain>(out _))
                cam.gameObject.AddComponent<CinemachineBrain>();

            SplitVirtualCameraOffOutputCamera(cam);
        }

        /// <summary>After planet boot when PlayerInput was created late or scene camera was never centered.</summary>
        bool mainGameOpeningCameraReady;
        /// <summary>Scroll, look, or pan already happened. Opening framing must not snap the camera back.</summary>
        bool mainGamePlayerMovedCamera;

        public void RefreshMainGameCameraAfterPlanet()
        {
            if (mainGameOpeningCameraReady) return;
            Camera output = playerCamera != null ? playerCamera : Camera.main;
            if (output != null)
            {
                if (!output.TryGetComponent<CinemachineBrain>(out _))
                    output.gameObject.AddComponent<CinemachineBrain>();
                SplitVirtualCameraOffOutputCamera(output);
            }

            EnsureCinemachineCameraReference();
            EnsureCameraTargetExists();
            EnsureCinemachineFollowComponent();
            EnsureCinemachineAimComponent();
            WireCinemachineTargets();
            ApplyInitialFollowOffset();
            bool mainGameSlice = MainGameController.IsActive || MainGameController.IsMainGamePlayScene();
            if (!mainGameSlice)
            {
                hasCameraBeenFocused = false;
                CenterCameraOnMap();
            }
            if (mainGameSlice)
            {
                ApplyMainGameDefaultZoom();
                if (!mainGamePlayerMovedCamera)
                    mainGameOrbitBack = Vector3.back;
                RefreshMainGameOrbitHeadingFromCamera();
                SyncMainGameClipPlanes();
            }
            mainGameOpeningCameraReady = true;
        }

        /// <summary>True while a building card ghost is on the map. Escape cancels it instead of opening pause.</summary>
        public static bool PlacementGhostActive { get; private set; }

        private Vector2Int? hoveredZonedPadCell;

        /// <summary>Item 50: world position of the building placement ghost (drives the square grid overlay).</summary>
        public static bool TryGetPlacementGhostPosition(out Vector3 position)
        {
            position = default;
            if (!PlacementGhostActive || Instance == null || Instance.ghostInstance == null) return false;
            position = Instance.ghostInstance.transform.position;
            return true;
        }

        /// <summary>Building card currently armed for placement in the player hand.</summary>
        public static bool TryGetActivePlacementCard(out BuildingSO building)
        {
            building = null;
            if (!PlacementGhostActive || Instance == null) return false;
            if (Instance.activeCommand is BuildBuildingCommand bbc && bbc.HandIndex >= 0 && bbc.Building != null)
            {
                building = bbc.Building;
                return true;
            }
            return false;
        }

        /// <summary>Predetermined zoned pad cell currently hovered by the placement ghost.</summary>
        public static bool TryGetHoveredZonedPad(out Vector2Int cell)
        {
            cell = default;
            if (!PlacementGhostActive || Instance == null || !Instance.hoveredZonedPadCell.HasValue) return false;
            cell = Instance.hoveredZonedPadCell.Value;
            return true;
        }

        /// <summary>Hand slot armed for placement, or -1 when no card is picked.</summary>
        public static int PickedHandIndex
        {
            get
            {
                if (Instance == null) return -1;
                if (Instance.activeCommand is BuildBuildingCommand building && building.HandIndex >= 0)
                    return building.HandIndex;
                if (Instance.activeCommand is PlayCardCommand play && play.HandIndex >= 0)
                    return play.HandIndex;
                return -1;
            }
        }

        /// <summary>The camera the player looks through. Camera.main can be the fog camera.</summary>
        public Camera GameplayCamera => playerCamera;

        /// <summary>Pan the follow target over a world point (keeps current camera height).</summary>
        public static void FocusCameraOnWorldPosition(Vector3 worldPosition)
        {
            if (Instance == null || Instance.cameraTarget == null) return;
            worldPosition.y = Instance.cameraTarget.position.y;
            Instance.cameraTarget.position = worldPosition;
            Instance.FinishCameraFocus(worldPosition);
        }

        /// <summary>Opening / camp reset — pan focus to the Command Post pad and snap tactical view.</summary>
        public void FrameMainGameStartOnCamp(Vector3 campWorld)
        {
            // A failed boot used to call this every frame and put the zoom back, so the wheel looked dead.
            if (mainGamePlayerMovedCamera) return;
            if (cameraTarget == null)
                EnsureCameraTargetExists();
            Vector3 framePoint = campWorld;
            framePoint.y = ColonyTileGrid.SampleGroundY(campWorld) + 2.8f;
            SetCameraFocusWorldPosition(campWorld);
            hasCameraBeenFocused = true;
            mainGameOrbitBack = Vector3.back;
            ApplyMainGameDefaultZoom();
            float minZ = MainGameMinZoomDistance();
            float openZoom = minZ + (ResolveMaxZoomDistance() - minZ) * 0.28f;
            targetZoomDistance = Mathf.Clamp(openZoom, minZ, PlaytestMaxZoom);
            smoothedZoomDistance = targetZoomDistance;
            mainGameBootCampFrameUntil = Time.unscaledTime + 20f;
            mainGameBootCampWorld = framePoint;
            mainGameHandCardFrameUntil = 0f;
            if (MainGameDirectCamera)
            {
                SyncMainGameDirectCameraPose();
                NudgeWorldPointToScreenCenter(framePoint, maxPasses: 8, placementFraming: true);
            }
        }

        /// <summary>Hand card armed — pan focus and keep the play site in the visible frame (MainGame).</summary>
        public static void FlyHandCardToPlaySite(Vector3 world, float durationSeconds = 1.15f)
        {
            if (Instance == null) return;
            // PK item 28 (e): keep the ride-along camera; the ghost is aimed with this camera instead.
            if (GameDevTV.RTS.MainGame.MainGameSpectate.IsActive) return;
            Instance.mainGameBootCampFrameUntil = 0f;
            Instance.mainGameHandCardFrameWorld = world;
            Instance.mainGameHandCardFrameUntil = Time.unscaledTime + durationSeconds + 45f;
            float minZ = Instance.MainGameMinZoomDistance();
            float placementZoom = minZ + (Instance.ResolveMaxZoomDistance() - minZ) * 0.32f;
            if (Instance.smoothedZoomDistance > placementZoom + 2f)
            {
                Instance.targetZoomDistance = placementZoom;
                Instance.smoothedZoomDistance = placementZoom;
            }

            FlyCameraToWorldPosition(world, durationSeconds);
        }

        /// <summary>Iteratively pan until <paramref name="world"/> sits near screen center (boot / card fly).</summary>
        void NudgeWorldPointToScreenCenter(Vector3 world, int maxPasses = 3, bool placementFraming = false)
        {
            if (playerCamera == null || cameraTarget == null) return;
            float panScale = MiddleMousePanScale();
            float pixelGain = placementFraming ? 0.0038f : 0.0018f;
            float settle = placementFraming ? 18f : 12f;
            // Adaptive gain: the fixed gain closed the last ~100 px at a fraction of a pixel per pass, so the view crept for
            // many seconds after arriving. Double the gain while the error is not shrinking, halve it if it overshoots.
            float gainMul = 1f;
            float prevErr = float.MaxValue;
            for (int i = 0; i < maxPasses; i++)
            {
                SyncMainGameDirectCameraPose();
                Vector3 screen = playerCamera.WorldToScreenPoint(world);
                if (screen.z < 0.5f) break;
                float dx = Screen.width * 0.5f - screen.x;
                float dy = Screen.height * 0.5f - screen.y;
                if (Mathf.Abs(dx) < settle && Mathf.Abs(dy) < settle) break;
                float err = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy));
                if (placementFraming && prevErr < float.MaxValue)
                {
                    if (err > prevErr * 1.1f) gainMul = Mathf.Max(1f, gainMul * 0.5f);
                    else if (err > prevErr * 0.8f) gainMul = Mathf.Min(64f, gainMul * 2f);
                }
                prevErr = err;
                Vector2 pan = new Vector2(dx, dy);
                if (pan.sqrMagnitude > 1f)
                {
                    float urgency = placementFraming
                        ? Mathf.Clamp(err / 180f, 1f, 3.5f)
                        : 1f;
                    Vector3 delta = GlobePanAxes(pan, panScale * pixelGain * urgency * gainMul);
                    PanCameraFocus(delta);
                }
            }

            SyncMainGameDirectCameraPose();
        }

        float mainGameBootCampFrameUntil;
        Vector3 mainGameBootCampWorld;
        float mainGameHandCardFrameUntil;
        Vector3 mainGameHandCardFrameWorld;

        /// <summary>Smooth pan the gameplay camera toward a world XZ point (MainGame survey / scan objectives).</summary>
        /// <summary>HGW-34: next <see cref="FlyCameraToWorldPosition"/> holds this many unscaled seconds after arriving.</summary>
        public static float NextCameraFlyHoldSeconds;

        public static void FlyCameraToWorldPosition(Vector3 worldPosition, float durationSeconds = 1.35f)
        {
            if (Instance == null || Instance.cameraTarget == null) return;
            float hold = NextCameraFlyHoldSeconds;
            NextCameraFlyHoldSeconds = 0f;
            Instance.BeginCameraFly(worldPosition, durationSeconds, hold);
        }

        /// <summary>How many tile-snap ticks the placement ghost has played (playtest / test probe).</summary>
        public static int TileSnapTicks;

        /// <summary>The snap tick plays only when the ghost's final cell this frame differs from last frame's final cell.</summary>
        public static bool SnapTickDue(Vector2Int? finalCellLastFrame, Vector2Int? finalCellNow) =>
            finalCellNow.HasValue && (!finalCellLastFrame.HasValue || finalCellLastFrame.Value != finalCellNow.Value);

        Coroutine activeCameraFly;

        void BeginCameraFly(Vector3 worldPosition, float durationSeconds, float holdSeconds = 0f)
        {
            if (activeCameraFly != null)
                StopCoroutine(activeCameraFly);
            activeCameraFly = StartCoroutine(CameraFlyRoutine(worldPosition, durationSeconds, holdSeconds));
        }

        IEnumerator CameraFlyRoutine(Vector3 targetWorld, float durationSeconds, float holdSeconds = 0f)
        {
            Vector3 start = cameraTarget.position;
            // Frame the real point (ground height), not the camera target's height: centring the flattened point left the
            // pad ~120 px off centre, which the old per-frame nudge then crept out for seconds after arriving.
            Vector3 frameWorld = targetWorld;
            targetWorld.y = start.y;
            durationSeconds = Mathf.Max(0.08f, durationSeconds);
            float elapsed = 0f;
            while (elapsed < durationSeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / durationSeconds);
                float eased = t * t * (3f - 2f * t);
                cameraTarget.position = Vector3.Lerp(start, targetWorld, eased);
                yield return null;
            }

            cameraTarget.position = targetWorld;
            FinishCameraFocus(targetWorld);
            if (MainGameDirectCamera)
            {
                SyncMainGameDirectCameraPose();
                NudgeWorldPointToScreenCenter(frameWorld, maxPasses: 48, placementFraming: true);
            }

            float held = 0f;
            while (held < holdSeconds)
            {
                held += Time.unscaledDeltaTime;
                cameraTarget.position = targetWorld;
                yield return null;
            }

            activeCameraFly = null;
        }

        void FinishCameraFocus(Vector3 worldPosition)
        {
            currentHex?.SetHighlighted(false);
            currentHex = HexGridManager.Instance?.GetHexForHover(worldPosition);
            if (!GameDevTV.RTS.MainGame.MainGameController.IsActive)
                currentHex?.SetHighlighted(true);
        }

        /// <summary>
        /// PK item 28 ride-along: put the follow focus on a world point every frame.
        /// No hex lookup, no fly, no allocation; stops the opening / card framing from pulling the view back.
        /// </summary>
        public void SpectateSetFocus(Vector3 worldPosition)
        {
            var t = GetCameraFollowTransform();
            if (t == null) return;
            mainGameBootCampFrameUntil = 0f;
            mainGameHandCardFrameUntil = 0f;
            globeSpinVelocity = Vector3.zero;
            if (activeCameraFly != null)
            {
                StopCoroutine(activeCameraFly);
                activeCameraFly = null;
            }
            t.position = worldPosition;
        }

        /// <summary>Current camera follow target on the map (XZ focus point).</summary>
        public static Vector3 GetCameraFocusPosition()
        {
            if (Instance?.cameraTarget != null) return Instance.cameraTarget.position;
            return Vector3.zero;
        }

        public float PlaytestZoomDistance =>
            cinemachineFollow != null ? cinemachineFollow.FollowOffset.y : targetZoomDistance;

        public float PlaytestMinZoom =>
            MainGameController.IsActive || MainGameController.IsMainGamePlayScene()
                ? MainGameMinZoomDistance()
                : cameraConfig != null ? cameraConfig.MinZoomDistance : 7.5f;

        public float PlaytestMaxZoom => ResolveMaxZoomDistance();

        bool followOffsetInitialized;

        static bool MainGameDirectCamera =>
            MainGameController.IsActive || MainGameController.IsMainGamePlayScene();

        float MainGameZoomIn01()
        {
            float minY = MainGameMinZoomDistance();
            float maxY = PlaytestMaxZoom;
            float h = Mathf.Clamp(smoothedZoomDistance, minY, maxY);
            return 1f - Mathf.InverseLerp(minY, maxY, h);
        }

        /// <summary>
        /// MainGame orbit: camera sits <paramref name="slantRange"/> from focus on a ray tilted from world-up.
        /// Zoomed out: higher isometric tilt. Zoomed in: lower but still oblique so the horizon stays in frame.
        /// </summary>
        void MainGameOrbitBasis(float slantRange, out float lift, out float pullBack, out float tiltFromNadirDeg)
        {
            float minY = MainGameMinZoomDistance();
            float maxY = PlaytestMaxZoom;
            float dist = Mathf.Clamp(slantRange, minY, maxY);
            float zoomIn01 = 1f - Mathf.InverseLerp(minY, maxY, dist);
            // Brian 2026-12-27: take out the curve in the zoom. The tilt used to swing with zoom (48 deg from nadir
            // zoomed out to 16 deg zoomed in, plus a close-up pull toward eye height), so scrolling swooped the camera
            // along an arc. Keep the old slant distance so zoom range and steps feel the same, but hold one fixed
            // elevation: the angle the default opening zoom already had. Hold-right mouse tilt still adjusts pitch.
            const float tiltFarDeg = 48f;
            const float tiltNearDeg = 16f;
            float legacyTilt = Mathf.Lerp(tiltFarDeg, tiltNearDeg, zoomIn01) * Mathf.Deg2Rad;
            float closeMul = Mathf.Lerp(1f, 0.38f, zoomIn01);
            float liftSlant = dist * Mathf.Cos(legacyTilt) * closeMul;
            float pullSlant = dist * Mathf.Sin(legacyTilt) * closeMul;
            float eyeBlend = Mathf.SmoothStep(0f, 1f, (zoomIn01 - 0.08f) / 0.92f);
            float legacyLift = Mathf.Lerp(liftSlant, MainGameMinEyeHeightMeters, eyeBlend);
            if (eyeBlend > 0.92f)
                pullSlant = Mathf.Lerp(pullSlant, 0.35f, (eyeBlend - 0.92f) / 0.08f);
            float radius = Mathf.Sqrt(legacyLift * legacyLift + pullSlant * pullSlant);
            tiltFromNadirDeg = 90f - MainGameFixedZoomElevationDeg;
            float rad = MainGameFixedZoomElevationDeg * Mathf.Deg2Rad;
            lift = radius * Mathf.Sin(rad);
            pullBack = radius * Mathf.Cos(rad);
        }

        /// <summary>Fixed camera elevation above the horizon while scroll-zooming (the opening zoom's old angle).</summary>
        const float MainGameFixedZoomElevationDeg = 26.7f;

        void MainGameOrbitBasis(out float lift, out float pullBack, out float tiltFromNadirDeg) =>
            MainGameOrbitBasis(smoothedZoomDistance, out lift, out pullBack, out tiltFromNadirDeg);

        Vector3 ComputeMainGameZoomFollowOffset(float height)
        {
            MainGameOrbitBasis(height, out float lift, out float pull, out _);
            float zSign = startingFollowOffset.z < -0.01f ? -1f : 1f;
            if (Mathf.Abs(startingFollowOffset.z) < 0.01f) zSign = -1f;
            return new Vector3(0f, lift, zSign * pull);
        }

        /// <summary>Scroll floor in main game — pairs with <see cref="MainGameMinEyeHeightMeters"/> at full zoom-in.</summary>
        const float MainGameMinEyeHeightMeters = 1f;
        const float MainGameSlantZoomFloor = 1f;

        float MainGameMinZoomDistance()
        {
            float cfg = cameraConfig != null ? cameraConfig.MinZoomDistance : 7.5f;
            if (!MainGameController.IsActive && !MainGameController.IsMainGamePlayScene()) return cfg;
            return Mathf.Min(cfg, MainGameSlantZoomFloor);
        }

        /// <summary>MainGame orbit slant range (scroll zoom).</summary>
        public float MainGameSlantZoom => smoothedZoomDistance;

        /// <summary>Where the scroll zoom is heading (the smoothed value follows it).</summary>
        public float MainGameTargetZoom => targetZoomDistance;

        /// <summary>
        /// Ride-along placement framing: glide the zoom toward <paramref name="y"/> the way a scroll would
        /// (the smoothed zoom follows), instead of jumping like <see cref="PlaytestSetZoomDistance"/>.
        /// </summary>
        public void SpectateGlideZoom(float y)
        {
            float minZ = MainGameDirectCamera
                ? MainGameMinZoomDistance()
                : cameraConfig != null ? cameraConfig.MinZoomDistance : 7.5f;
            targetZoomDistance = Mathf.Clamp(y, minZ, PlaytestMaxZoom);
        }

        /// <summary>
        /// Tactical zoom: near clip must shrink when close or the ground plane is culled (clear color = "white void").
        /// Cinemachine Brain copies <see cref="CinemachineCamera.Lens"/> every frame — set the vcam, not only the output Camera.
        /// </summary>
        void SyncMainGameClipPlanes()
        {
            if (!MainGameController.IsActive && !MainGameController.IsMainGamePlayScene()) return;

            float alt = Mathf.Max(smoothedZoomDistance, targetZoomDistance, PlaytestZoomDistance);
            float minZ = MainGameMinZoomDistance();
            float maxZ = Mathf.Max(minZ + 1f, PlaytestMaxZoom);
            float zoomIn01 = 1f - Mathf.InverseLerp(minZ, maxZ, alt);

            // Never pin near clip at 0.02 when zoomed out — that was washing the whole frame.
            float near = Mathf.Lerp(0.85f, 0.01f, zoomIn01);
            const float far = 6000f;

            if (cinemachineCamera != null)
            {
                var lens = cinemachineCamera.Lens;
                lens.NearClipPlane = near;
                lens.FarClipPlane = far;
                cinemachineCamera.Lens = lens;
            }

            Camera cam = playerCamera != null ? playerCamera : Camera.main;
            if (cam == null) return;

            cam.nearClipPlane = near;
            cam.farClipPlane = far;
            // Sky pass: keep the fallback clear colour in step with the runtime sky (was a fixed grey 0.48, 0.42, 0.36 every frame).
            cam.backgroundColor = GameDevTV.RTS.Environment.ClimateVisualStages.LastSkyZenith;
        }

        void LateUpdate()
        {
            SyncMainGameDirectCameraMode();
            if (MainGameDirectCamera)
            {
                SyncMainGameDirectCameraPose();
                if (mainGameBootCampFrameUntil > Time.unscaledTime && mainGameBootCampWorld != default)
                    NudgeWorldPointToScreenCenter(mainGameBootCampWorld, maxPasses: 2, placementFraming: true);
                // Hand-card framing is done once, when the fly arrives (CameraFlyRoutine). It used to keep nudging every frame
                // while the ghost was up, which crept the view for seconds after arriving and pulled it back whenever the
                // player panned or zoomed near the ghost (Brian t467u).
            }
            SyncMainGameClipPlanes();
        }

        void SyncMainGameDirectCameraMode()
        {
            if (playerCamera == null) return;
            bool direct = MainGameDirectCamera;
            if (playerCamera.TryGetComponent<CinemachineBrain>(out var brain))
                brain.enabled = !direct;
            if (cinemachineCamera != null)
                cinemachineCamera.enabled = !direct;
        }

        /// <summary>Minimum height of the MainGame camera above the terrain under it.</summary>
        const float MainGameCameraGroundClearance = 0.45f;
        /// <summary>Vertical follow rate (1/s) of the focus height toward the terrain while panning.</summary>
        const float MainGameFocusTerrainFollowRate = 6f;
        /// <summary>Focus moves farther than this in one frame (focus / fly arrival / camp switch) snap the height.</summary>
        const float MainGameFocusSnapJumpMeters = 12f;
        bool mainGameFocusTerrainInit;
        Vector3 mainGameFocusLastXZ;
        bool mainGameFocusWasFlying;

        /// <summary>
        /// Brian 2026-12-28: the camera focus used to keep one fixed height, so zooming in over lower valleys stopped
        /// high above the ground and over hills it could sink in. Keep the focus on the terrain under it: smooth while
        /// panning, snapping on the first frame, after a focus jump or fly arrival, and while the opening camp framing runs.
        /// </summary>
        void TrackMainGameFocusToTerrain()
        {
            if (cameraTarget == null) return;
            Vector3 p = cameraTarget.position;
            float ground = ColonyTileGrid.SampleGroundY(p);
            bool flying = activeCameraFly != null;
            float dx = p.x - mainGameFocusLastXZ.x;
            float dz = p.z - mainGameFocusLastXZ.z;
            bool snap = !mainGameFocusTerrainInit
                || dx * dx + dz * dz > MainGameFocusSnapJumpMeters * MainGameFocusSnapJumpMeters
                || (mainGameFocusWasFlying && !flying)
                || mainGameBootCampFrameUntil > Time.unscaledTime;
            float y = snap
                ? ground
                : Mathf.Lerp(p.y, ground, 1f - Mathf.Exp(-MainGameFocusTerrainFollowRate * Time.unscaledDeltaTime));
            mainGameFocusTerrainInit = true;
            mainGameFocusWasFlying = flying;
            mainGameFocusLastXZ = new Vector3(p.x, 0f, p.z);
            if (!Mathf.Approximately(p.y, y))
            {
                p.y = y;
                cameraTarget.position = p;
            }
        }

        void SyncMainGameDirectCameraPose()
        {
            if (GameDevTV.RTS.UI.BuildingInteriorView.DirectInteriorCameraActive || GameDevTV.RTS.UI.MainGameShipView3D.DirectInteriorCameraActive) return;
            if (playerCamera == null || cameraTarget == null) return;

            MainGameOrbitBasis(out float lift, out float pull, out _);

            Vector3 back = mainGameOrbitBack;
            back.y = 0f;
            if (back.sqrMagnitude < 0.0001f)
                back = Vector3.back;
            else
                back.Normalize();

            // Brian 2026-12-28: zoom all the way to the ground everywhere — the focus height follows the terrain.
            TrackMainGameFocusToTerrain();
            Vector3 anchor = cameraTarget.position;
            // Free camera keeps the same pad-centered framing as the opening / placement view
            // until the player zooms right in; only then does it ease toward the horizon look.
            // Before, the pose snapped to the horizon look the moment the boot window or a
            // placement ended, so the board slid off the bottom of the screen (Brian t607u).
            // Brian 2026-12-27: no curve in the zoom — zooming right in no longer swings the look toward the horizon.
            Vector3 camPos = anchor + Vector3.up * lift - back * pull;
            // Hold-right mouse look pitch (Brian 2026-12-09): tilt the camera up/down around the anchor,
            // keeping the slant distance, within the spectate elevation limits (4-80 deg).
            if (!Mathf.Approximately(rightLookPitchOffsetDeg, 0f))
            {
                float vert = lift;
                float radius = Mathf.Sqrt(vert * vert + pull * pull);
                if (radius > 0.01f)
                {
                    float baseElev = Mathf.Atan2(vert, pull) * Mathf.Rad2Deg;
                    float elev = RightLookElevationDeg(baseElev, rightLookPitchOffsetDeg);
                    rightLookPitchOffsetDeg = elev - baseElev;
                    float rad = elev * Mathf.Deg2Rad;
                    camPos = anchor + Vector3.up * (radius * Mathf.Sin(rad)) - back * (radius * Mathf.Cos(rad));
                }
            }
            // Look straight at the anchor so the view angle stays equal to the fixed elevation at every zoom
            // (aiming 0.75 m above it tipped the view upward once the camera got close).
            Vector3 padLook = anchor;
            Vector3 lookAt = padLook;
            GameDevTV.RTS.MainGame.MainGameOrganicDistrictVisuals.ClampCameraOutOfDistricts(ref camPos);
            // Ground clearance everywhere (also with manual tilt): never let the camera sink into a hillside.
            float camFloor = ColonyTileGrid.SampleGroundY(camPos) + MainGameCameraGroundClearance;
            if (camPos.y < camFloor) camPos.y = camFloor;
            Vector3 look = lookAt - camPos;
            if (look.sqrMagnitude < 0.0001f)
                look = -back + Vector3.down * 0.12f;
            playerCamera.transform.SetPositionAndRotation(
                camPos,
                Quaternion.LookRotation(look, Vector3.up));

            if (cinemachineFollow != null)
                cinemachineFollow.FollowOffset = new Vector3(0f, lift, -pull);
        }

        /// <summary>
        /// The player moved the camera: stop the 20 s opening camp framing from pulling the view back
        /// (it re-centered the camp every frame and fought the first pans of a run).
        /// </summary>
        void ReleaseMainGameBootFraming()
        {
            mainGamePlayerMovedCamera = true;
            if (mainGameBootCampFrameUntil > 0f) mainGameBootCampFrameUntil = 0f;
            // Player camera input always wins over an automatic fly (it used to fight the fly's lerp every frame).
            if (activeCameraFly != null)
            {
                StopCoroutine(activeCameraFly);
                activeCameraFly = null;
            }
        }


        /// <summary>Opening tactical zoom (same as <see cref="FrameMainGameStartOnCamp"/>).</summary>
        float MainGameOpeningZoom()
        {
            float minZ = MainGameMinZoomDistance();
            float openZoom = minZ + (ResolveMaxZoomDistance() - minZ) * 0.28f;
            return Mathf.Clamp(openZoom, minZ, PlaytestMaxZoom);
        }

        void RefreshMainGameOrbitHeadingFromCamera()
        {
            if (playerCamera == null) return;
            Vector3 f = playerCamera.transform.forward;
            f.y = 0f;
            if (f.sqrMagnitude > 0.01f)
                mainGameOrbitBack = f.normalized;
        }

        public void PlaytestSetZoomDistance(float y)
        {
            float minZ = MainGameDirectCamera
                ? MainGameMinZoomDistance()
                : cameraConfig != null ? cameraConfig.MinZoomDistance : 7.5f;
            targetZoomDistance = Mathf.Clamp(y, minZ, PlaytestMaxZoom);
            smoothedZoomDistance = targetZoomDistance;
            if (MainGameDirectCamera)
                SyncMainGameDirectCameraPose();
            else if (cinemachineFollow != null)
                cinemachineFollow.FollowOffset = new Vector3(
                    cinemachineFollow.FollowOffset.x,
                    targetZoomDistance,
                    cinemachineFollow.FollowOffset.z);
        }

        /// <summary>Camera pose snapshot (focus, zoom, heading) so a temporary view can hand the colony view back (t559u).</summary>
        public struct MainGameCameraPose { public bool Valid; public Vector3 Focus; public float Zoom; public Vector3 OrbitBack; public float LookPitch; }

        public MainGameCameraPose CaptureMainGameCameraPose()
        {
            var t = GetCameraFollowTransform();
            return new MainGameCameraPose
            {
                Valid = t != null,
                Focus = t != null ? t.position : Vector3.zero,
                Zoom = targetZoomDistance,
                OrbitBack = mainGameOrbitBack,
                LookPitch = rightLookPitchOffsetDeg,
            };
        }

        /// <summary>Put the camera back exactly where <see cref="CaptureMainGameCameraPose"/> saw it (no fly, no camp re-frame).</summary>
        public void RestoreMainGameCameraPose(MainGameCameraPose pose)
        {
            if (!pose.Valid) return;
            SpectateSetFocus(pose.Focus);
            if (pose.OrbitBack.sqrMagnitude > 0.01f) mainGameOrbitBack = pose.OrbitBack;
            rightLookPitchOffsetDeg = pose.LookPitch;
            PlaytestSetZoomDistance(pose.Zoom);
        }

        /// <summary>
        /// Ship cutaway framing (Brian t651u): focus a world point at a slant zoom, and optionally a low side-on elevation
        /// (deg above the horizon; negative keeps the default tilt) so the under-deck hold shows beneath the deck edge.
        /// </summary>
        /// <summary>Back to the default tilt after <see cref="FrameMainGameShipView"/> framed the hold low.</summary>
        public void ClearMainGameLookPitch()
        {
            rightLookPitchOffsetDeg = 0f;
            if (MainGameDirectCamera) SyncMainGameDirectCameraPose();
        }

        public void FrameMainGameShipView(Vector3 focusWorld, float zoomDistance, float elevationDeg, Vector3 sideHeading, bool keepSideSign = false)
        {
            SpectateSetFocus(focusWorld);
            sideHeading.y = 0f;
            if (sideHeading.sqrMagnitude > 0.01f)
            {
                // Side-on to the hull (it lands at any yaw): look along the across-ship axis, from whichever side the camera is already on.
                sideHeading.Normalize();
                mainGameOrbitBack = keepSideSign || Vector3.Dot(sideHeading, mainGameOrbitBack) >= 0f ? sideHeading : -sideHeading;
            }
            float minZ = MainGameMinZoomDistance();
            targetZoomDistance = Mathf.Clamp(zoomDistance, minZ, PlaytestMaxZoom);
            smoothedZoomDistance = targetZoomDistance;
            rightLookPitchOffsetDeg = 0f;
            if (elevationDeg >= 0f)
            {
                MainGameOrbitBasis(smoothedZoomDistance, out float lift, out float pull, out _);
                rightLookPitchOffsetDeg = elevationDeg - Mathf.Atan2(lift, pull) * Mathf.Rad2Deg;
            }
            if (MainGameDirectCamera) SyncMainGameDirectCameraPose();
        }

        /// <summary>
        /// HGW-168 building cutaway framing: focus a world point and zoom until the eye sits about <paramref name="eyeDistance"/>
        /// world units away, keeping the player's heading and the default tilt.
        /// </summary>
        public void FrameMainGameInterior(Vector3 focusWorld, float eyeDistance)
        {
            SpectateSetFocus(focusWorld);
            float lo = MainGameMinZoomDistance(), hi = Mathf.Max(lo, PlaytestMaxZoom);
            for (int i = 0; i < 28; i++)
            {
                float mid = (lo + hi) * 0.5f;
                MainGameOrbitBasis(mid, out float lift, out float pull, out _);
                if (Mathf.Sqrt(lift * lift + pull * pull) < eyeDistance) lo = mid; else hi = mid;
            }
            targetZoomDistance = Mathf.Clamp((lo + hi) * 0.5f, MainGameMinZoomDistance(), PlaytestMaxZoom);
            smoothedZoomDistance = targetZoomDistance;
            rightLookPitchOffsetDeg = 0f;
            if (MainGameDirectCamera) SyncMainGameDirectCameraPose();
        }

        /// <summary>Playtest / CLI: frame a map point without fly tweens so UI marks land on-screen.</summary>
        public void FrameWorldPointForPlaytest(Vector3 world, float zoomDistance = 0f)
        {
            if (zoomDistance <= 0f)
            {
                float minZ = MainGameMinZoomDistance();
                zoomDistance = minZ + (ResolveMaxZoomDistance() - minZ) * 0.32f;
            }

            PlaytestSetZoomDistance(zoomDistance);
            Vector3 focus = world;
            focus.y = ColonyTileGrid.SampleGroundY(world);
            SetCameraFocusWorldPosition(focus);
            hasCameraBeenFocused = true;
            if (!MainGameDirectCamera) return;
            SyncMainGameDirectCameraPose();
            NudgeWorldPointToScreenCenter(world + Vector3.up * 7f, maxPasses: 8, placementFraming: true);
            SyncMainGameDirectCameraPose();
        }

        public void ApplyMainGameDefaultZoom()
        {
            if (cinemachineFollow == null) return;
            if (mainGamePlayerMovedCamera) return;
            float factor = MainGameDefaultZoomFactor();
            targetZoomDistance = startingFollowOffset.y * factor;
            // In a live MainGame that factor lands near the ground (~16 m slant) and reads as a
            // horizon shot; use the opening camp zoom instead (new-run bootstrap path).
            if (MainGameController.IsActive)
                targetZoomDistance = MainGameOpeningZoom();
            smoothedZoomDistance = targetZoomDistance;
            cinemachineFollow.FollowOffset = ComputeMainGameZoomFollowOffset(targetZoomDistance);
        }

        static float PlanetPatchScale()
        {
            const float baselinePatch = 1024f;
            var config = GameDevTV.RTS.Environment.PlanetGenerator.Instance?.Config;
            if (config == null || config.PlanetPatchDiameter < 1f) return 1f;
            return Mathf.Max(1f, config.PlanetPatchDiameter / baselinePatch);
        }

        float MainGameDefaultZoomFactor()
        {
            const float baseFactor = 0.62f;
            float scale = PlanetPatchScale();
            return baseFactor * Mathf.Lerp(1f, 1.15f, scale - 1f);
        }

        float ResolveMaxZoomDistance()
        {
            float sceneMax = startingFollowOffset.y > 0.01f ? startingFollowOffset.y * 4f : 120f;
            if (!GameDevTV.RTS.MainGame.MainGameController.IsActive) return sceneMax;
            var config = GameDevTV.RTS.Environment.PlanetGenerator.Instance?.Config;
            if (config != null && config.PlanetPatchDiameter > 1f)
            {
                float patch = config.PlanetPatchDiameter;
                // Tactical cap: ~half the patch — see several sectors, not the whole torus tile.
                float tacticalMax = patch * 0.56f;
                float floor = Mathf.Max(sceneMax, patch * 0.22f);
                return Mathf.Clamp(Mathf.Max(sceneMax, floor), PlaytestMinZoom + 2f, tacticalMax);
            }
            return sceneMax;
        }

        private void Awake()
        {
            Instance = this;

            // Scene-serialized true floods the console; keep hover/selection visuals, drop log spam.
            highlightTrace = false;
            HexGridManager.SetHighlightTrace(highlightTrace);

            if (playerCamera == null)
                playerCamera = GetComponent<Camera>();

            if (playerCamera != null && !playerCamera.TryGetComponent<CinemachineBrain>(out _))
                playerCamera.gameObject.AddComponent<CinemachineBrain>();
            if (playerCamera != null)
                SplitVirtualCameraOffOutputCamera(playerCamera);

            EnsureCinemachineCameraReference();

            if (cameraTarget != null)
            {
                var rb = cameraTarget.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.isKinematic = true;
                }
            }

            lastMousePosition = Mouse.current.position.ReadValue();
            hasMouseMoved = false;

            EnsureCinemachineFollowComponent();
            EnsureCinemachineAimComponent();
            ApplyInitialFollowOffset();

            Bus<UnitSelectedEvent>.OnEvent[Owner.Player1] += HandleUnitSelected;
            Bus<UnitDeselectedEvent>.OnEvent[Owner.Player1] += HandleUnitDeselected;
            Bus<UnitSpawnEvent>.OnEvent[Owner.Player1] += HandleUnitSpawn;
            Bus<BuildingSpawnEvent>.OnEvent[Owner.Player1] += HandleBuildingSpawn;
            Bus<CommandSelectedEvent>.OnEvent[Owner.Player1] += HandleActionSelected;
            Bus<UnitDeathEvent>.OnEvent[Owner.Player1] += HandleUnitDeath;

            GameDevTV.RTS.Environment.PlanetGenerator.OnPlanetGenerated += CenterCameraOnMap;
            HexGridManager.OnStartingAreaRevealed += HandleStartingAreaRevealed;
        }

        private void Start()
        {
            if (playerCamera != null)
                SplitVirtualCameraOffOutputCamera(playerCamera);
            EnsureCinemachineCameraReference();
            EnsureCameraTargetExists();

            // FORCE re-find the Camera Target to overwrite any corrupted serialization
            // caused by changing the variable type from Rigidbody to Transform!
            var camTargetObj = FindCameraTargetObject();
            if (camTargetObj != null)
            {
                cameraTarget = camTargetObj.transform;
                Debug.Log($"[PlayerInput] Found Camera Target: {cameraTarget.name} at position {cameraTarget.position}");
                
                // Ensure the Camera Target's Rigidbody is kinematic so panning works
                var rb = cameraTarget.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.isKinematic = true;
                    Debug.Log($"[PlayerInput] Set Rigidbody isKinematic=true, was: false");
                }
                else
                {
                    Debug.Log("[PlayerInput] No Rigidbody found on Camera Target");
                }

                // Keep the follow target out of gameplay raycasts.
                foreach (var col in camTargetObj.GetComponentsInChildren<Collider>(true))
                {
                    col.enabled = false;
                }
            }
            else if (cinemachineCamera != null && cinemachineCamera.Follow != null)
            {
                cameraTarget = cinemachineCamera.Follow;
                Debug.Log($"[PlayerInput] Using Cinemachine Follow as camera target: {cameraTarget.name}");
            }
            else
            {
                Debug.LogError("[PlayerInput] 'Camera Target' GameObject could not be found! Panning will not work!");
                GameObject fallbackTarget = new GameObject("Camera Target (Runtime)");
                fallbackTarget.transform.position = new Vector3(0, 10, 0);
                cameraTarget = fallbackTarget.transform;
                Debug.Log($"[PlayerInput] Created fallback Camera Target at position {cameraTarget.position}");
                
                // Ensure the fallback Camera Target's Rigidbody is kinematic
                var rb = cameraTarget.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.isKinematic = true;
                    Debug.Log($"[PlayerInput] Set fallback Rigidbody isKinematic=true");
                }
                else
                {
                    Debug.Log("[PlayerInput] No Rigidbody found on fallback Camera Target");
                }
            }

            if (PlanetGenerator.Instance != null && PlanetGenerator.Instance.HasGenerated)
            {
                CenterCameraOnMap();
            }
            
            // Critical Failsafe 1: Ensure Main Camera has a CinemachineBrain!
            if (playerCamera != null)
            {
                if (!playerCamera.TryGetComponent<Unity.Cinemachine.CinemachineBrain>(out _))
                {
                    playerCamera.gameObject.AddComponent<Unity.Cinemachine.CinemachineBrain>();
                    Debug.LogWarning("[PlayerInput] Repaired missing CinemachineBrain on Main Camera!");
                }
            }

            EnsureCinemachineFollowComponent();
            EnsureCinemachineAimComponent();
            ApplyInitialFollowOffset();

            // Critical Failsafe 2: Ensure the Cinemachine Camera is actually following the Camera Target!
            if (cinemachineCamera != null && cameraTarget != null)
            {
                Debug.Log($"[PlayerInput] CinemachineCamera: {cinemachineCamera}, cameraTarget: {cameraTarget}");
                Debug.Log($"[PlayerInput] CinemachineCamera.Follow: {cinemachineCamera.Follow}, cameraTarget.name: {cameraTarget.name}");
                
                if (cinemachineCamera.Follow != cameraTarget)
                {
                    WireCinemachineTargets();
                    Debug.LogWarning("[PlayerInput] Wired Cinemachine Follow + LookAt to Camera Target.");
                }
                else
                {
                    Debug.Log($"[PlayerInput] Cinemachine Camera is correctly following Camera Target: {cinemachineCamera.Follow.name}");
                }
            }
            else
            {
                Debug.LogError($"[PlayerInput] Cannot setup Cinemachine follow. cinemachineCamera: {cinemachineCamera}, cameraTarget: {cameraTarget}");
            }

            // Ensure CameraConfig is initialized
            if (cameraConfig == null)
            {
                cameraConfig = new CameraConfig();
                Debug.LogWarning("[PlayerInput] CameraConfig was null, created default instance");
            }
            else
            {
                Debug.Log($"[PlayerInput] CameraConfig initialized with MousePanSpeed={cameraConfig.MousePanSpeed}, KeyboardPanSpeed={cameraConfig.KeyboardPanSpeed}, ZoomSpeed={cameraConfig.ZoomSpeed}");
            }

            CoalesceCameraTargets();
            SyncCinemachineFollowTarget();

            globalCommander = FindAnyObjectByType<GlobalCommander>();
            Debug.Log($"[PlayerInput] Start() completed. cameraTarget={cameraTarget}, cameraConfig={cameraConfig}, cinemachineCamera={cinemachineCamera}");
        }

        private GlobalCommander GetGlobalCommander()
        {
            if (globalCommander == null)
            {
                globalCommander = FindAnyObjectByType<GlobalCommander>();
                
                // Ensure CameraConfig is initialized
                if (cameraConfig == null)
                {
                    cameraConfig = new CameraConfig();
                    Debug.LogWarning("[PlayerInput] CameraConfig was null, created default instance");
                }
            }
            return globalCommander;
        }

        private bool hasCameraBeenFocused = false;
        private bool hasCameraSnappedToCommandPost = false;

        static GameObject FindCameraTargetObject()
        {
            var named = GameObject.Find("Camera Target");
            if (named != null) return named;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            {
                if (t.name == "Camera Target") return t.gameObject;
            }
            return null;
        }

        void CoalesceCameraTargets()
        {
            Transform keep = cameraTarget;
            if (cinemachineCamera != null && cinemachineCamera.Follow != null)
                keep = cinemachineCamera.Follow;
            if (keep == null) return;

            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            {
                if (t == keep) continue;
                if (t.name != "Camera Target" && t.name != "Camera Target (Runtime)") continue;
                if (Application.isPlaying)
                    Destroy(t.gameObject);
                else
                    DestroyImmediate(t.gameObject);
            }

            cameraTarget = keep;
        }

        void EnsureCinemachineCameraReference()
        {
            if (cinemachineCamera != null)
            {
                if (cinemachineCamera.gameObject.TryGetComponent<Camera>(out _))
                {
                    cinemachineCamera = null;
                    if (playerCamera != null)
                        SplitVirtualCameraOffOutputCamera(playerCamera);
                    else if (Camera.main != null)
                        SplitVirtualCameraOffOutputCamera(Camera.main);
                }
                else
                    return;
            }

            cinemachineCamera = null;
            foreach (var v in Object.FindObjectsByType<CinemachineCamera>(FindObjectsInactive.Include))
            {
                if (v == null || v.gameObject.TryGetComponent<Camera>(out _)) continue;
                cinemachineCamera = v;
                return;
            }
        }

        /// <summary>
        /// CM3: output Camera + Brain only. Virtual camera components on the same GO can blank the Game view.
        /// </summary>
        static void SplitVirtualCameraOffOutputCamera(Camera output)
        {
            if (output == null) return;
            if (!output.TryGetComponent<CinemachineCamera>(out var stackedVcam)) return;

            Transform follow = stackedVcam.Follow;
            Transform lookAt = stackedVcam.LookAt;
            var followOnOutput = output.GetComponent<CinemachineFollow>();
            Vector3 followOffset = followOnOutput != null
                ? followOnOutput.FollowOffset
                : new Vector3(0f, 22f, -26f);

            var vcamGo = GameObject.Find("MainGame Virtual Camera");
            if (vcamGo == null)
            {
                vcamGo = new GameObject("MainGame Virtual Camera");
                vcamGo.transform.SetParent(output.transform.parent, false);
            }

            if (vcamGo.GetComponent<Camera>() != null)
            {
                Debug.LogError("[PlayerInput] MainGame Virtual Camera must not host a Camera component.");
                return;
            }

            var vcam = vcamGo.GetComponent<CinemachineCamera>();
            if (vcam == null) vcam = vcamGo.AddComponent<CinemachineCamera>();
            vcam.Follow = follow;
            vcam.LookAt = lookAt;

            var followComp = vcamGo.GetComponent<CinemachineFollow>();
            if (followComp == null) followComp = vcamGo.AddComponent<CinemachineFollow>();
            followComp.FollowOffset = followOffset;
            followComp.TrackerSettings.BindingMode = BindingMode.LockToTargetWithWorldUp;
            followComp.TrackerSettings.PositionDamping = Vector3.zero;

            if (!vcamGo.TryGetComponent<CinemachineHardLookAt>(out _))
                vcamGo.AddComponent<CinemachineHardLookAt>();

            Object.Destroy(stackedVcam);
            if (followOnOutput != null) Object.Destroy(followOnOutput);
            var aimOnOutput = output.GetComponent<CinemachineHardLookAt>();
            if (aimOnOutput != null) Object.Destroy(aimOnOutput);

            if (Instance != null)
            {
                Instance.cinemachineCamera = vcam;
                Instance.cinemachineFollow = followComp;
            }

            Debug.LogWarning("[PlayerInput] Moved Cinemachine virtual camera off Main Camera (Brain stays on output).");
        }

        void WireCinemachineTargets()
        {
            if (cinemachineCamera == null || cameraTarget == null) return;
            cinemachineCamera.Follow = cameraTarget;
            cinemachineCamera.LookAt = cameraTarget;
        }

        void SyncCinemachineFollowTarget() => WireCinemachineTargets();

        Transform GetCameraFollowTransform()
        {
            if (cameraTarget != null)
                return cameraTarget;
            if (cinemachineCamera != null && cinemachineCamera.Follow != null)
            {
                cameraTarget = cinemachineCamera.Follow;
                return cinemachineCamera.Follow;
            }
            return null;
        }

        void SetCameraFocusWorldPosition(Vector3 worldPosition)
        {
            var t = GetCameraFollowTransform();
            if (t == null) return;
            if (t.TryGetComponent<Rigidbody>(out var rb))
            {
                rb.isKinematic = true;
                rb.position = worldPosition;
            }
            t.position = worldPosition;
            SyncCinemachineFollowTarget();
        }

        void PanCameraFocus(Vector3 worldDelta)
        {
            // PK item 28: riding along with a colonist owns the focus (WASD / drag / scroll pan do nothing).
            if (GameDevTV.RTS.MainGame.MainGameSpectate.IsActive || GameDevTV.RTS.UI.BuildingInteriorView.DirectInteriorCameraActive || GameDevTV.RTS.UI.MainGameShipView3D.DirectInteriorCameraActive) return;
            var t = GetCameraFollowTransform();
            if (t == null) return;
            Vector3 pos = t.position + worldDelta;
            pos.y = t.position.y;
            SetCameraFocusWorldPosition(WrapCameraOnPlanet(pos));
            if (MainGameDirectCamera)
                RefreshMainGameOrbitHeadingFromCamera();
        }

        void EnsureCameraTargetExists()
        {
            var existing = FindCameraTargetObject();
            if (existing != null)
            {
                cameraTarget = existing.transform;
                return;
            }

            Vector3 pos = new Vector3(0f, 2f, 0f);
            var planet = PlanetGenerator.Instance;
            if (planet != null)
            {
                if (planet.HasGenerated)
                    pos = planet.StartingAreaCenter;
                else if (planet.TryGetPatchWorldSize(out float w, out float h))
                    pos = new Vector3(w * 0.5f, 2f, h * 0.5f);
            }

            pos.y = Mathf.Max(1.5f, pos.y);
            var go = new GameObject("Camera Target");
            go.transform.position = pos;
            cameraTarget = go.transform;
            Debug.LogWarning($"[PlayerInput] Created scene Camera Target at {pos} (save MainGame.unity to keep it).");
        }

        void EnsureCinemachineFollowComponent()
        {
            if (cinemachineCamera == null) return;
            if (!cinemachineCamera.TryGetComponent(out cinemachineFollow))
            {
                cinemachineFollow = cinemachineCamera.gameObject.AddComponent<CinemachineFollow>();
                Debug.LogWarning("[PlayerInput] Added missing CinemachineFollow on Main Camera — zoom/pan restored.");
            }

            cinemachineFollow.TrackerSettings.BindingMode = BindingMode.LockToTargetWithWorldUp;
            cinemachineFollow.TrackerSettings.PositionDamping = Vector3.zero;
        }

        void EnsureCinemachineAimComponent()
        {
            if (cinemachineCamera == null) return;
            if (!cinemachineCamera.TryGetComponent<CinemachineHardLookAt>(out _))
                cinemachineCamera.gameObject.AddComponent<CinemachineHardLookAt>();
        }

        void ApplyInitialFollowOffset()
        {
            if (cinemachineFollow == null || followOffsetInitialized) return;
            if (startingFollowOffset.sqrMagnitude < 0.01f)
            {
                startingFollowOffset = cinemachineFollow.FollowOffset;
                if (startingFollowOffset.sqrMagnitude < 0.01f)
                    startingFollowOffset = new Vector3(0f, 22f, -26f);
            }

            bool mainGameTilt = MainGameController.IsActive || MainGameController.IsMainGamePlayScene();
            float startZoomOutFactor = mainGameTilt ? MainGameDefaultZoomFactor() : 1.75f;
            targetZoomDistance = startingFollowOffset.y * startZoomOutFactor;
            smoothedZoomDistance = targetZoomDistance;
            cinemachineFollow.FollowOffset = mainGameTilt
                ? ComputeMainGameZoomFollowOffset(targetZoomDistance)
                : new Vector3(
                    startingFollowOffset.x,
                    targetZoomDistance,
                    startingFollowOffset.z * startZoomOutFactor);
            maxRotationAmount = Mathf.Max(Mathf.Abs(cinemachineFollow.FollowOffset.z), 8f);
            followOffsetInitialized = true;
        }

        private void CenterCameraOnMap()
        {
            if (cameraTarget == null) return;
            if (hasCameraBeenFocused) return;
            
            // PlanetGenerator owns the generated starting-sector position.
            var planetGenerator = PlanetGenerator.Instance;
            if (planetGenerator != null && planetGenerator.HasGenerated)
            {
                Vector3 startingPosition = planetGenerator.StartingAreaCenter;
                if ((MainGameController.IsActive || MainGameController.IsMainGamePlayScene())
                    && GameDevTV.RTS.MainGame.LandingSiteResourceLayout.TryGetActiveLandingWorld(out Vector3 landing))
                {
                    startingPosition = landing;
                }
                else if (MainGameController.IsActive
                    && startingPosition.sqrMagnitude < 64f
                    && planetGenerator.TryGetPatchWorldSize(out float patchW, out float patchH))
                {
                    startingPosition = new Vector3(patchW * 0.5f, 0f, patchH * 0.5f);
                }
                MoveToStartingHex(startingPosition);
                hasCameraBeenFocused = true;
                return;
            }

            // Prioritize centering on the base if one exists
            var baseBuilding = BaseBuilding.ActiveBuildings.FirstOrDefault(b => b.Owner == Owner.Player1);
            if (baseBuilding != null)
            {
                Vector3 basePos = baseBuilding.transform.position;
                basePos.y = cameraTarget.position.y;
                cameraTarget.position = basePos;
                hasCameraBeenFocused = true;
                return;
            }

            // Fallback: Center on the map
            if (GameDevTV.RTS.Environment.PlanetGenerator.Instance != null && GameDevTV.RTS.Environment.PlanetGenerator.Instance.Config != null)
            {
                float mapWidth = GameDevTV.RTS.Environment.PlanetGenerator.Instance.Config.MapWidth * GameDevTV.RTS.Environment.PlanetGenerator.Instance.CellSize;
                float mapHeight = GameDevTV.RTS.Environment.PlanetGenerator.Instance.Config.MapHeight * GameDevTV.RTS.Environment.PlanetGenerator.Instance.CellSize;
                
                Vector3 pos = cameraTarget.position;
                pos.x = mapWidth / 2f;
                pos.z = mapHeight / 2f;
                cameraTarget.position = pos;
            }
        }

        private void MoveToStartingHex(Vector3 targetPosition)
        {
            if (cameraTarget == null) return;

            targetPosition.y = cameraTarget.position.y;
            cameraTarget.position = targetPosition;
            currentHex?.SetHighlighted(false);
            currentHex = HexGridManager.Instance?.GetHexForHover(cameraTarget.position);
            if (!GameDevTV.RTS.MainGame.MainGameController.IsActive)
                currentHex?.SetHighlighted(true);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (rightLookCursorLocked) SetRightLookCursorLock(false);
            Bus<UnitSelectedEvent>.OnEvent[Owner.Player1] -= HandleUnitSelected;
            Bus<UnitDeselectedEvent>.OnEvent[Owner.Player1] -= HandleUnitDeselected;
            Bus<UnitSpawnEvent>.OnEvent[Owner.Player1] -= HandleUnitSpawn;
            Bus<CommandSelectedEvent>.OnEvent[Owner.Player1] -= HandleActionSelected;
            Bus<UnitDeathEvent>.OnEvent[Owner.Player1] -= HandleUnitDeath;
            
            GameDevTV.RTS.Environment.PlanetGenerator.OnPlanetGenerated -= CenterCameraOnMap;
            HexGridManager.OnStartingAreaRevealed -= HandleStartingAreaRevealed;
        }

        private void HandleStartingAreaRevealed()
        {
            currentHex = null;
            hoveredHex = null;
            InitializeCurrentHex();
        }

        private void HandleUnitSelected(UnitSelectedEvent evt)
        {
            if (!selectedUnits.Contains(evt.Unit))
            {
                selectedUnits.Add(evt.Unit);
            }
        }
        private void HandleUnitDeselected(UnitDeselectedEvent evt)
        {
            selectedUnits.Remove(evt.Unit);
        }


        private void HandleUnitSpawn(UnitSpawnEvent evt) => aliveUnits.Add(evt.Unit);


        // Maybe I don't want to automatically snap the first command post.
        private void HandleBuildingSpawn(BuildingSpawnEvent evt)
        {
            // Auto-snap to the first Command building that appears for the player (e.g. initial base)
            if (!hasCameraSnappedToCommandPost && evt.Building != null && evt.Building.BuildingSO != null 
                && evt.Building.BuildingSO.Name.Contains("Command", System.StringComparison.OrdinalIgnoreCase))
            {
                if (cameraTarget != null)
                {
                    Vector3 targetPos = evt.Building.transform.position;
                    targetPos.y = cameraTarget.position.y;
                    cameraTarget.position = targetPos;
                    hasCameraSnappedToCommandPost = true;
                }
            }
        }


        private void HandleUnitDeath(UnitDeathEvent evt)
        {
            aliveUnits.Remove(evt.Unit);
            selectedUnits.Remove(evt.Unit);
        }

        private void HandleActionSelected(CommandSelectedEvent evt)
        {
            // PK item 30 (a): no outdoor placement while the Starship cutaway is open (cards stay visible).
            if ((GameDevTV.RTS.UI.MainGameStarshipInteriorUI.IsOpen || GameDevTV.RTS.UI.MainGameShipView3D.IsOpen) && evt.Command != null && evt.Command.RequiresClickToActivate)
            {
                GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(GameDevTV.RTS.UI.MainGameStarshipInteriorUI.RefuseCardNote);
                return;
            }
            // HGW-168: same inside a building cutaway.
            if (GameDevTV.RTS.UI.BuildingInteriorView.IsOpen && evt.Command != null && evt.Command.RequiresClickToActivate)
            {
                GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(GameDevTV.RTS.UI.BuildingInteriorView.RefuseCardNote);
                return;
            }
            ClearGhostVisuals();
            activeCommand = evt.Command;
            commandTargetUnits = new List<ISelectable>(selectedUnits);

            // Arming a hand card never starts or resumes the shift clock. The player runs it (Space / speed buttons).

            // Legacy: Command Post select used to pan to the nearest empty sector center.
            // That pulled the first CP far from a Solar the player had just placed.
            // Card plays (HandIndex >= 0) keep the camera where the player is looking.
            if (activeCommand is BuildBuildingCommand commandPostBbc
                && commandPostBbc.HandIndex < 0
                && commandPostBbc.Building != null
                && commandPostBbc.Building.Name.Contains("Command", System.StringComparison.OrdinalIgnoreCase))
            {
                var sectorManager = SectorManager.Instance;
                if (sectorManager != null)
                {
                    // Ensure sectors are ready even at the very start of the game
                    if (sectorManager.Sectors.Count == 0) sectorManager.InitializeSectors();

                    if (sectorManager.Sectors.Count > 0)
                    {
                        // Use the current selection as the reference point for expansion. 
                        // If nothing is selected, fall back to the camera center or starting base.
                        Vector3 refPos = cameraTarget != null ? cameraTarget.position : Vector3.zero;
                        
                        AbstractCommandable firstSelected = selectedUnits.FirstOrDefault() as AbstractCommandable;
                        if (firstSelected != null)
                        {
                            refPos = firstSelected.transform.position;
                        }
                        else
                        {
                            GlobalCommander commander = GetGlobalCommander();
                            if (commander != null) refPos = commander.transform.position;
                        }

                        var nearestUnoccupied = sectorManager.Sectors
                            .Where(s => !s.IsOccupied && !s.IsLocked)
                            .OrderBy(s => Vector3.Distance(refPos, s.Center))
                            .FirstOrDefault();

                        if (nearestUnoccupied != null && cameraTarget != null)
                        {
                            Vector3 targetCameraPos = nearestUnoccupied.Center;
                            targetCameraPos.y = cameraTarget.position.y;
                            cameraTarget.position = targetCameraPos;
                            hasCameraBeenFocused = true;
                        }
                    }
                }
            }

            if (CardPlayCameraGuide.TryFlyToHandCardPlaySite(evt.Command))
                hasCameraBeenFocused = true;

            // if this thing does not require a click to activate...
            // Should probably say requires placement click to activate
            if (!activeCommand.RequiresClickToActivate)
            {
                ActivateAction(new RaycastHit());
            }
            else
            {
                GameObject prefabToInstantiate = activeCommand.GhostPrefab;

                // Fall back to the solid building prefab only if no custom ghost prefab was specified
                if (prefabToInstantiate == null && activeCommand is BuildBuildingCommand bbc && bbc.Building != null && bbc.Building.Prefab !=null)
                {
                    prefabToInstantiate = bbc.Building.Prefab;
                }

                if (prefabToInstantiate != null)
                {
                    ghostInstance = Instantiate(prefabToInstantiate);
                    ghostInstance.name = "Ghost_" + prefabToInstantiate.name;
                    PlacementGhostActive = true;
                    foreach (var indicator in ghostInstance.GetComponentsInChildren<Transform>(true))
                    {
                        if (indicator != null
                            && indicator.name.IndexOf("Selection Indicator", System.StringComparison.OrdinalIgnoreCase) >= 0)
                            indicator.gameObject.SetActive(false);
                    }

                    if (ghostInstance.TryGetComponent(out BaseBuilding bb))
                    {
                        // Pass PlacementMaterial so InitializeAsGhost can swap to the ghost
                        // material even if GhostPrefab points to the solid building prefab.
                        Material ghostMat = activeCommand is BuildBuildingCommand bbc2 && bbc2.Building != null
                            ? bbc2.Building.PlacementMaterial
                            : null;
                        bb.InitializeAsGhost(ghostMat, Owner.Player1);
                        // Must leave ActiveBuildings — otherwise the ghost occupies its own
                        // tile cell and snap thrash-loops between neighbors every frame.
                        bb.enabled = false;
                    }

                    ghostRenderer = ghostInstance.GetComponentInChildren<Renderer>();
                    if (ghostRenderer != null && ghostRenderer.material != null)
                    {
                        ghostRenderer.material.SetColor(TINT, availableToPlaceTintColor);
                        ghostRenderer.material.SetColor(FRESNEL, availableToPlaceFresnelColor);
                    }
                    
                    // We only want the visuals for the ghost, so strip any colliders/navmesh obstacles
                    // to prevent it from interfering with the game while dragging!
                    foreach (var col in ghostInstance.GetComponentsInChildren<Collider>()) Destroy(col);
                    foreach (var nav in ghostInstance.GetComponentsInChildren<UnityEngine.AI.NavMeshObstacle>()) Destroy(nav);

                    // Kill leftover animation / VFX scripts that can strobe translucent mats.
                    foreach (var mb in ghostInstance.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        if (mb == null) continue;
                        mb.enabled = false;
                    }
                }
            }
        }

        private void Update()
        {
            // Stop everything if focus is lost. This prevents the camera from scrolling
            // forever if the user alt-tabs or clicks away while moving.
            if (!Application.isFocused) 
            {
                // Optional: hasMouseMoved = false; // Could reset this if desired
                // return; // COMMENTED OUT FOR TESTING: Never block input!
            }

            // Mouse.current is null until an Input System mouse device exists (and briefly after
            // domain reload). Dereferencing it here used to NRE every frame and kill ALL input,
            // including keyboard pan and hotkeys that run later in this Update.
            if (Mouse.current != null)
            {
                Vector2 currentMousePos = Mouse.current.position.ReadValue();
                if (!hasMouseMoved && (currentMousePos - lastMousePosition).sqrMagnitude > 100f)
                    hasMouseMoved = true;
                lastMousePosition = currentMousePos;
            }

            BuildingSiteSelectionController.ActivatePendingMarkersIfNeeded();
            HandleSiteSelectionCancel();

            SyncCinemachineFollowTarget();
            InitializeCurrentHex();
            HandlePanning();
            HandleBasePaging();
            HandleDemolishHotkey();
            HandleMainGameChromeHotkey();
            HandleCheats();
            // WebGL often has no Input System mouse yet; zoom and right-look still read the browser.
            HandleZooming();
            TickRightMouseLook();
            if (Mouse.current == null) return;
            HandleHexHover();
            HandleMainGameScrollPan();
            HandleRotation();
            HandleGhost();
            HandleRightClick();
            HandleDragSelect();
        }

        void HandleMainGameChromeHotkey()
        {
            if (!MainGameController.IsActive || Keyboard.current == null) return;
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null) return;
            if (!Keyboard.current.hKey.wasPressedThisFrame) return;
            MainGameHUD.Instance?.ToggleChromeRetracted();
        }

        /// <summary>Select a building, then Delete/Backspace to scrap it for Materials refund.</summary>
        private void HandleDemolishHotkey()
        {
            if (Keyboard.current == null) return;
            if (Time.timeScale <= 0.01f && !MainGameController.IsActive) return;
            bool pressed = Keyboard.current.deleteKey.wasPressedThisFrame
                || Keyboard.current.backspaceKey.wasPressedThisFrame;
            if (!pressed) return;

            for (int i = 0; i < selectedUnits.Count; i++)
            {
                if (selectedUnits[i] is not BaseBuilding building) continue;
                if (building.Owner != Owner.Player1) continue;
                building.TryDemolish(refund: true);
                return;
            }
        }



        private void HandleBasePaging()
        {
            if (Keyboard.current == null) return;

            if (Keyboard.current.qKey.wasPressedThisFrame)
            {
                if (BuildingSiteSelectionController.IsSelecting)
                {
                    BuildingSiteSelectionController.CycleFocus(-1);
                    return;
                }
                PageSectors(-1);
            }
            else if (Keyboard.current.eKey.wasPressedThisFrame)
            {
                if (BuildingSiteSelectionController.IsSelecting)
                {
                    BuildingSiteSelectionController.CycleFocus(1);
                    return;
                }
                PageSectors(1);
            }
        }

        private void HandleCheats()
        {
            if (Keyboard.current == null) return;

            if (Keyboard.current.kKey.wasPressedThisFrame && GenerationManager.Instance != null)
            {
                if (Keyboard.current.shiftKey.isPressed)
                {
                    GenerationManager.Instance.CheatSkipToExpansion();
                }
                else
                {
                    GenerationManager.Instance.CheatCompleteGeneration();
                }
            }

            if (Keyboard.current.tKey.wasPressedThisFrame)
            {
                float currentVal = Supplies.Temperature.TryGetValue(Owner.Player1, out float val) ? val : -60f;
                float change = Keyboard.current.shiftKey.isPressed ? -5f : 5f;
                Supplies.UpdateTemperature(Owner.Player1, currentVal + change);
            }

            if (Keyboard.current.yKey.wasPressedThisFrame)
            {
                float currentVal = Supplies.Atmosphere.TryGetValue(Owner.Player1, out float val) ? val : 0.01f;
                float change = Keyboard.current.shiftKey.isPressed ? -0.05f : 0.05f;
                Supplies.UpdateAtmosphere(Owner.Player1, Mathf.Max(0.01f, currentVal + change));
            }

            if (Keyboard.current.uKey.wasPressedThisFrame)
            {
                float currentVal = Supplies.Water.TryGetValue(Owner.Player1, out float val) ? val : 0f;
                float change = Keyboard.current.shiftKey.isPressed ? -5f : 5f;
                Supplies.UpdateWater(Owner.Player1, Mathf.Clamp(currentVal + change, 0f, 100f));
            }
        }

        /// <summary>
        /// Q/E page the planet sector list. Focuses that sector's Command Post if present,
        /// otherwise the sector center. Unclaimed sectors stay in the cycle.
        /// </summary>
        public void PageSectors(int direction)
        {
            // With the Planet Map open, Q/E walk the map's sectors (the ones you can found camps in).
            if (GameDevTV.RTS.UI.MainGamePlanetMapUI.TryPage(direction)) return;
            var sm = SectorManager.Instance;
            if (sm?.Sectors == null || sm.Sectors.Count == 0) return;

            int count = sm.Sectors.Count;
            if (currentSectorIndex < 0)
            {
                // Start from sector nearest the camera.
                var nearest = sm.GetNearestSector(GetCameraFocusPosition());
                currentSectorIndex = nearest != null ? sm.Sectors.IndexOf(nearest) : 0;
            }

            currentSectorIndex = (currentSectorIndex + direction) % count;
            if (currentSectorIndex < 0) currentSectorIndex += count;

            var sector = sm.Sectors[currentSectorIndex];
            sm.ActiveSector = sector;
            SectorColonization.FocusCameraOnSector(currentSectorIndex);

            // Select CP when present (same feel as old base paging).
            if (sector?.OccupyingBuilding != null
                && sector.OccupyingBuilding is AbstractCommandable commandable
                && sector.OccupyingBuilding.Progress.State == BuildingProgress.BuildingState.Completed)
            {
                DeselectAllUnits();
                commandable.Select();
            }
        }

        private void PageBases(int direction) => PageSectors(direction);

        private void HandleSiteSelectionCancel()
        {
            if (!BuildingSiteSelectionController.IsSelecting || Keyboard.current == null) return;

            if (Keyboard.current.escapeKey.wasReleasedThisFrame)
            {
                BuildingSiteSelectionController.Cancel();
            }
        }

        static bool IsTerrainWrapCopyCollider(Collider collider)
        {
            if (collider == null) return false;
            Transform t = collider.transform;
            while (t != null)
            {
                string n = t.name;
                if (n.StartsWith("Terrain Ghost", System.StringComparison.Ordinal)
                    || n.StartsWith("BakeMesh", System.StringComparison.Ordinal))
                    return true;
                t = t.parent;
            }
            return false;
        }

        private static bool ShouldIgnoreSelectionHit(Collider collider)
        {
            if (collider == null) return true;
            if (collider.gameObject.name == "Selection Indicator") return true;
            if (collider.gameObject.name == "Camera Target") return true;
            if (collider.gameObject.layer == 12) return true; // World Bounds
            if (collider.GetComponentInParent<BuildingSiteMarker>() != null) return true;
            if (collider.gameObject.name.Contains("GhostPreview", System.StringComparison.OrdinalIgnoreCase)) return true;
            // Invisible UCC stand-in must never block unit/building clicks.
            if (collider.GetComponentInParent<GlobalCommander>() != null) return true;
            // Disabled building components on site ghosts must never steal unit selection.
            var building = collider.GetComponentInParent<BaseBuilding>();
            if (building != null && (!building.enabled || !BuildingSiteSlot.IsValidOccupant(building))) return true;
            return false;
        }

        private void HandleGhost()
        {
            if (ghostInstance == null || ghostRenderer == null) return;

            if (Keyboard.current.escapeKey.wasReleasedThisFrame)
            {
                CancelPlacement();
                return;
            }

            bool cardTilePlace = activeCommand is BuildBuildingCommand cardBbc && cardBbc.HandIndex >= 0;
            Vector3? hitPos = cardTilePlace
                ? RaycastGroundForTileGhost()
                : RaycastGhostPoint();

            if (!hitPos.HasValue)
            {
                // Keep last ghost pose — don't thrash visuals when the ray misses a frame.
                return;
            }

            int joinCount = 0;
            // Last frame's FINAL ghost cell: the snap tick compares against this, after every override below has run.
            Vector2Int? stickyAtFrameStart = tileGhostStickyCell;

            bool isCommandPostGhost = activeCommand is BuildBuildingCommand cpGhostBbc
                && BuildingSiteRegistry.IsCommandPostBuilding(cpGhostBbc.Building);

            if (isCommandPostGhost && activeCommand is BuildBuildingCommand bbc)
            {
                // Claim the focused sector pad — do not grid-snap back toward the start colony.
                hitPos = bbc.SnapToNearestSector(hitPos.Value);
                tileGhostStickyCell = ColonyTileGrid.WorldToCell(hitPos.Value);
            }
            else if (cardTilePlace)
            {
                // Mines lock to the deposit under the cursor before occupied-cell push.
                // The push was kicking the laser off the ghost's pad, then the short snap
                // could not reach back, so every click said it could not be placed.
                Vector3 mineSnap = hitPos.Value;
                Vector2Int mineCell = default;
                bool mineLocked = false;
                if (activeCommand is BuildBuildingCommand mineBbc
                    && BuildingSiteRegistry.IsMineBuilding(mineBbc.Building))
                {
                    mineLocked = DiscoverySystem.TrySnapToMineDeposit(
                        mineBbc.Building, hitPos.Value, out mineSnap, out mineCell);
                    if (!mineLocked)
                    {
                        Vector3? aimed = RaycastActionPoint();
                        if (aimed.HasValue)
                        {
                            mineLocked = DiscoverySystem.TrySnapToMineDeposit(
                                mineBbc.Building, aimed.Value, out mineSnap, out mineCell);
                        }
                    }
                }
                if (mineLocked)
                {
                    hitPos = mineSnap;
                    tileGhostStickyCell = mineCell;
                    joinCount = ColonyTileGrid.CountOrthogonalNeighbors(mineCell, Owner.Player1);
                }
                else
                {
                    hitPos = ColonyTileGrid.SnapForPlacement(
                        hitPos.Value, Owner.Player1, ref tileGhostStickyCell, out joinCount);
                }

                // Aquifers / feature tiles: soft-snap toward their geology sector when nearby.
                // MainGame places by ice range instead — do not yank the ghost to a WaterDeposit sector.
                if (!mineLocked
                    && !MainGameController.IsActive
                    && activeCommand is BuildBuildingCommand featureBbc
                    && DiscoverySystem.TryGetRequiredSectorFeature(featureBbc.Building, out _)
                    && !DiscoverySystem.IsOnRequiredSectorFeature(featureBbc.Building, hitPos.Value)
                    && DiscoverySystem.TryGetAutoFeaturePlacement(
                        featureBbc.Building, out Vector3 featureSnap, out _))
                {
                    float dist = Mathf.Sqrt(ColonyTileGrid.HorizontalDistSq(hitPos.Value, featureSnap));
                    if (dist <= ColonyTileGrid.TileSize * 4f)
                    {
                        hitPos = featureSnap;
                        tileGhostStickyCell = ColonyTileGrid.WorldToCell(featureSnap);
                        joinCount = ColonyTileGrid.CountOrthogonalNeighbors(
                            tileGhostStickyCell.Value, Owner.Player1);
                    }
                }
            }

            Vector3 snapTarget = ColonyTileGrid.ApplyGroundY(hitPos.Value);
            bool zonedCardActive = false;
            bool onLitZonedPad = false;
            PlacementZone activeZonedPadZone = PlacementZone.None;
            float zonedFacingYaw = 0f;
            BuildBuildingCommand zonedBbc = activeCommand as BuildBuildingCommand;
            if (MainGameController.IsActive
                && cardTilePlace
                && zonedBbc != null
                && zonedBbc.Building != null
                && MainGameZonedPlacementPads.IsZonedCard(zonedBbc.Building, out activeZonedPadZone, out _))
            {
                zonedCardActive = true;
                if (MainGameZonedPlacementPads.TryFindHoveredPad(
                        zonedBbc.Building, hitPos.Value, stickyAtFrameStart, out ZonedPad hoveredPad))
                {
                    onLitZonedPad = true;
                    hoveredZonedPadCell = hoveredPad.Cell;
                    tileGhostStickyCell = hoveredPad.Cell;
                    snapTarget = hoveredPad.WorldPos;
                    zonedFacingYaw = hoveredPad.FacingYaw;
                    joinCount = ColonyTileGrid.CountOrthogonalNeighbors(hoveredPad.Cell, Owner.Player1);
                }
                else
                {
                    hoveredZonedPadCell = null;
                    tileGhostStickyCell = null;
                    snapTarget = ColonyTileGrid.ApplyGroundY(hitPos.Value);
                }
            }
            else
            {
                hoveredZonedPadCell = null;
            }

            if (!zonedCardActive
                && MainGameController.IsActive
                && cardTilePlace
                && activeCommand is BuildBuildingCommand prologueSnapBbc
                && prologueSnapBbc.Building != null
                && MainGameController.Instance != null
                && MainGameController.Instance.Colony is { } prologueColony
                && MainGameCardMap.TryGetMainGameId(prologueSnapBbc.Building, out var prologueSnapId)
                && prologueSnapId != MainGameBuildingId.CommandPost)
            {
                float snapRadius = ColonyTileGrid.TileSize * 1.85f;
                // Hysteresis (Brian t467u/t468u): a ghost already sitting on a suggest pad lets go only past a wider ring, so a
                // pointer hovering on the edge of the catch ring cannot flip the ghost between the pad and the cursor cell.
                bool heldPad = false;
                int suggestPad = -1;
                Vector2Int suggestCell = default;
                if (stickyAtFrameStart.HasValue
                    && MainGameRevealGhostPad.TryGetPadNear(snapTarget, snapRadius * 1.4f, out int widePad, out _, prologueSnapBbc.Building.Name)
                    && prologueColony.Preview(widePad, prologueSnapId, out _)
                    && MainGameController.Instance.TryGetCell(widePad, out Vector2Int wideCell)
                    && wideCell == stickyAtFrameStart.Value)
                {
                    heldPad = true;
                    suggestPad = widePad;
                    suggestCell = wideCell;
                }
                if (heldPad
                    || (MainGameRevealGhostPad.TryGetPadNear(snapTarget, snapRadius, out suggestPad, out _, prologueSnapBbc.Building.Name)
                        && prologueColony.Preview(suggestPad, prologueSnapId, out _)
                        && MainGameController.Instance.TryGetCell(suggestPad, out suggestCell)))
                {
                    tileGhostStickyCell = suggestCell;
                    snapTarget = ColonyTileGrid.CellToWorldOnHighestGround(suggestCell);
                    joinCount = ColonyTileGrid.CountOrthogonalNeighbors(suggestCell, Owner.Player1);
                }
            }

            if (!zonedCardActive
                && MainGameController.IsActive
                && cardTilePlace
                && activeCommand is BuildBuildingCommand aquiferBbc
                && aquiferBbc.Building != null
                && aquiferBbc.Building.Name.IndexOf("Aquifer", System.StringComparison.OrdinalIgnoreCase) >= 0
                && MainGameController.Instance != null
                && MainGameController.Instance.Colony is { } aquiferColony
                && MainGameCardMap.TryGetMainGameId(aquiferBbc.Building, out var aquiferId)
                && aquiferId == MainGameBuildingId.Aquifer)
            {
                if (MainGameController.Instance.TryGetTileIndex(snapTarget, out int aquiferSnapTile))
                {
                    var snapPad = aquiferColony.Board.At(aquiferSnapTile);
                    bool onIceHex = snapPad.Feature == MainGameFeature.Ice || snapPad.Feature == MainGameFeature.Glacier;
                    bool legalHere = !onIceHex && aquiferColony.CanPlaceAquiferPad(aquiferSnapTile)
                        && aquiferColony.Preview(aquiferSnapTile, MainGameBuildingId.Aquifer, out _);
                    if (!legalHere)
                    {
                        int iceAnchor = onIceHex
                            ? aquiferSnapTile
                            : aquiferColony.NearestRevealedIceTile(aquiferSnapTile);
                        // Step 4: the second aquifer belongs beside the NEW ice. The nearest revealed ice can be the first
                        // deposit, which can never accept it, so the ghost stayed on a hex that refused to build (Brian t466u).
                        if (!onIceHex && aquiferColony.SecondIceSurveyOpen && aquiferColony.SecondIceObjectiveFound
                            && !aquiferColony.SecondIceDrill())
                        {
                            int newIce = aquiferColony.SecondIceTargetTile();
                            if (newIce >= 0 && aquiferColony.Board.At(newIce).Revealed)
                                iceAnchor = newIce;
                        }
                        if (iceAnchor >= 0
                            && aquiferColony.TryFindAquiferPadNearIce(iceAnchor, out int padTile)
                            && MainGameController.Instance.TryGetCell(padTile, out Vector2Int padCell))
                        {
                            snapTarget = ColonyTileGrid.CellToWorldOnHighestGround(padCell);
                            tileGhostStickyCell = padCell;
                            joinCount = ColonyTileGrid.CountOrthogonalNeighbors(padCell, Owner.Player1);
                        }
                    }
                }
            }

            // Tick once, when the ghost's FINAL cell differs from last frame's final cell (louder when joining a neighbor).
            // It used to tick before the ghost-pad / aquifer overrides ran: the raw snap left the pad's cell every frame while
            // the pointer sat near a ghost, then the override put it back, so the tick fired every frame (Brian t467u).
            // No ticks while the camera flies: the ground sweeps under a parked pointer, which is not the player moving the ghost.
            if (cardTilePlace && !isCommandPostGhost && activeCameraFly == null
                && SnapTickDue(stickyAtFrameStart, tileGhostStickyCell))
            {
                TileSnapTicks++;
                AudioManager.Instance.PlayTileSnapSound(joining: joinCount > 0);
            }

            if (MainGameController.IsActive && tileGhostStickyCell.HasValue)
                snapTarget = ColonyTileGrid.CellToWorldOnHighestGround(tileGhostStickyCell.Value);

            // Hard snap to the cell — lerp made occupancy thrash look like a strobing animation.
            ghostInstance.transform.position = snapTarget;
            if (zonedCardActive && onLitZonedPad)
                ghostInstance.transform.rotation = Quaternion.Euler(0f, zonedFacingYaw, 0f);
            GameDevTV.RTS.Utilities.ReservedSiteBuildUtility.SeatVisualsOnGround(ghostInstance, 0.04f);
            UpdateTileFootprint(snapTarget, cardTilePlace, joinCount);
            UpdateMultiHexFootprintPreview(snapTarget, cardTilePlace);

            bool allRestrictionsPass;
            if (cardTilePlace && activeCommand is BuildBuildingCommand restrictBbc)
                allRestrictionsPass = restrictBbc.AllRestrictionsPass(snapTarget, Owner.Player1, requireWorker: false);
            else
                allRestrictionsPass = activeCommand.AllRestrictionsPass(snapTarget);
            bool colonyActs = ColonyActManager.Instance != null;
            if (!MainGameController.IsActive
                && cardTilePlace && !colonyActs && activeCommand is BuildBuildingCommand powerBbc
                && !PowerGridManager.CanPlayBuildingForPower(powerBbc.Building, Owner.Player1))
            {
                allRestrictionsPass = false;
            }
            if (cardTilePlace && activeCommand is BuildBuildingCommand weekBbc
                && ColonyActManager.Instance != null
                && CardDeckController.GetWeekCost(weekBbc.Building) > ColonyActManager.Instance.WeeksRemaining)
            {
                allRestrictionsPass = false;
            }
            if (cardTilePlace && activeCommand is BuildBuildingCommand cpBbc
                && BuildingSiteRegistry.IsCommandPostBuilding(cpBbc.Building)
                && SectorColonization.GetNextFreeSectorIndex() < 0)
            {
                allRestrictionsPass = false;
            }
            if (cardTilePlace && activeCommand is BuildBuildingCommand mineGateBbc
                && BuildingSiteRegistry.IsMineBuilding(mineGateBbc.Building)
                && !DiscoverySystem.IsOnDiscoveredMineDeposit(mineGateBbc.Building, snapTarget))
            {
                allRestrictionsPass = false;
            }
            // MainGame: ice-range / Preview owns placement — do not apply Acts deposit / geology gates.
            bool prologueGates = MainGameController.IsActive;
            if (!prologueGates
                && cardTilePlace && activeCommand is BuildBuildingCommand depositReserveBbc
                && !BuildingSiteRegistry.IsMineBuilding(depositReserveBbc.Building)
                && !BuildingSiteRegistry.IsCommandPostBuilding(depositReserveBbc.Building)
                && DiscoverySystem.IsOnAnyMineableDeposit(snapTarget))
            {
                allRestrictionsPass = false;
            }
            if (cardTilePlace && activeCommand is BuildBuildingCommand centerReserveBbc
                && !BuildingSiteRegistry.IsCommandPostBuilding(centerReserveBbc.Building)
                && !(prologueGates && BuildingSiteRegistry.IsMineBuilding(centerReserveBbc.Building))
                && SectorColonization.IsReservedCommandPostTile(snapTarget))
            {
                allRestrictionsPass = false;
            }
            if (!prologueGates
                && cardTilePlace && activeCommand is BuildBuildingCommand featureGateBbc
                && DiscoverySystem.TryGetRequiredSectorFeature(featureGateBbc.Building, out _)
                && !DiscoverySystem.IsOnRequiredSectorFeature(featureGateBbc.Building, snapTarget))
            {
                allRestrictionsPass = false;
            }
            if (!MainGameController.IsActive
                && cardTilePlace && activeCommand is BuildBuildingCommand matBbc
                && matBbc.Building != null)
            {
                int need = ReservedSiteBuildUtility.GetMaterialsCost(matBbc.Building);
                int have = Supplies.Materials != null && Supplies.Materials.TryGetValue(Owner.Player1, out int m) ? m : 0;
                if (need > 0 && have < need)
                    allRestrictionsPass = false;
            }

            reactorRingsWanted = false;
            // MainGame: Unreal placement rules replace Acts geology / materials gates.
            if (MainGameController.IsActive
                && cardTilePlace
                && activeCommand is BuildBuildingCommand prologueBbc
                && MainGameController.Instance != null)
            {
                var colony = MainGameController.Instance.Colony;
                if (BuildingSiteRegistry.IsMineBuilding(prologueBbc.Building))
                {
                    bool onPad = DiscoverySystem.IsOnDiscoveredMineDeposit(prologueBbc.Building, snapTarget);
                    if (onPad
                        && MainGameController.Instance.TryGetTileIndex(snapTarget, out int mineTile)
                        && colony.IsUnsurveyedPadOrDeposit(mineTile))
                        onPad = false;
                    bool paid = colony.GetStock(MainGameResourceId.Minerals) >= MainGameData.MineMineralCost;
                    allRestrictionsPass = onPad && paid;
                }
                else if (MainGameCardMap.TryGetMainGameId(prologueBbc.Building, out var prologueId)
                         && prologueId != MainGameBuildingId.CommandPost
                         && MainGameController.Instance.TryGetTileIndex(snapTarget, out int prologueTile))
                {
                    allRestrictionsPass = colony.Preview(prologueTile, prologueId, out _);
                    // HGW-397: the reactor halo belongs around the reactor ghost itself. Centre it on the ghost's
                    // world position (the snapped Reactor Safety Zone pad while zoned pads are active), and show no
                    // placement halo while the ghost is off the lit pads or hidden, so the rings never sit on the
                    // Starship or camp under the raw cursor.
                    if (MainGameColony.IsReactor(prologueId)
                        && ((zonedCardActive && !onLitZonedPad)
                            || ghostInstance == null || !ghostInstance.activeInHierarchy))
                    {
                        reactorRingsWanted = false;
                    }
                    else
                    {
                        Vector3 ringCenter = ghostInstance != null ? ghostInstance.transform.position : snapTarget;
                        reactorRingsWanted = UpdateReactorRings(colony, prologueId, ringCenter);
                    }
                }
                placementCaption = MainGamePlacementCaption(prologueBbc, snapTarget, allRestrictionsPass);
                if (MainGameCardMap.TryGetMainGameId(prologueBbc.Building, out var noteId)
                    && MainGameController.Instance.TryGetTileIndex(snapTarget, out int noteTile))
                {
                    string ringNote = colony.ReactorPlacementNote(noteTile, noteId);
                    if (!string.IsNullOrEmpty(ringNote))
                        placementCaption = string.IsNullOrEmpty(placementCaption) ? ringNote : placementCaption + "\n" + ringNote;
                }
                if (zonedCardActive)
                {
                    string zoneLabel = MainGameZonedPlacementPads.ZoneDisplayName(activeZonedPadZone);
                    if (!onLitZonedPad)
                    {
                        allRestrictionsPass = false;
                        var validPads = MainGameZonedPlacementPads.GetValidPads(prologueBbc.Building);
                        if (validPads == null || validPads.Count == 0)
                        {
                            if (MainGameCardMap.TryGetMainGameId(prologueBbc.Building, out var zid)
                                && MainGameController.Instance.TryGetTileIndex(snapTarget, out int ztile)
                                && !colony.Preview(ztile, zid, out string zReason)
                                && !string.IsNullOrEmpty(zReason))
                                placementCaption = zReason;
                            else if (activeZonedPadZone == PlacementZone.LivingCivic)
                                placementCaption = $"No free {zoneLabel} pads — open another District (OPEN DISTRICT) or clear space outside reactor rings.";
                            else
                                placementCaption = $"No free {zoneLabel} pads available here.";
                        }
                        else
                        {
                            placementCaption = $"Click a lit {zoneLabel} pad to build.";
                            // Approved 2026-12-31 5:01 PM ET: a multi-hex building refused for its footprint says why.
                            if (MainGameCardMap.TryGetMainGameId(prologueBbc.Building, out var fid)
                                && MainGameColony.IsMultiHexBuilding(fid)
                                && MainGameController.Instance.TryGetTileIndex(snapTarget, out int ftile)
                                && !colony.Preview(ftile, fid, out string fReason)
                                && !string.IsNullOrEmpty(fReason)
                                )
                                placementCaption = fReason;
                            else if (MainGameController.Instance.TryGetTileIndex(snapTarget, out int ctile)
                                && colony.IsFootprintClaimed(ctile))
                                placementCaption = "That ground is under another building's footprint.";
                        }
                    }
                    else if (allRestrictionsPass)
                    {
                        string padHint = $"{zoneLabel} pad";
                        placementCaption = string.IsNullOrEmpty(placementCaption)
                            ? padHint
                            : $"{padHint} · {placementCaption}";
                    }
                }
                if (allRestrictionsPass)
                {
                    string risk = MainGameRiskCaption(prologueBbc);
                    if (!string.IsNullOrEmpty(risk)) placementCaption = placementCaption + " " + risk;
                }
            }

            // MainGame copy has to match the click on this frame. Acts overlap can still wait a few frames.
            if (MainGameController.IsActive)
            {
                displayedRestrictionsPass = allRestrictionsPass;
                restrictionAgreeFrames = 0;
            }
            else if (allRestrictionsPass == displayedRestrictionsPass)
            {
                restrictionAgreeFrames = RestrictionHysteresisFrames;
            }
            else
            {
                restrictionAgreeFrames++;
                if (restrictionAgreeFrames >= RestrictionHysteresisFrames)
                {
                    displayedRestrictionsPass = allRestrictionsPass;
                    restrictionAgreeFrames = 0;
                }
            }

            if (ghostRenderer != null && ghostRenderer.material != null
                && (displayedRestrictionsPass != lastGhostRestrictionsPass || !cardTilePlace))
            {
                // Join feedback stays on the footprint / lines — not the mesh tint —
                // so the translucent fresnel shader does not strobe green.
                Color tint = displayedRestrictionsPass ? availableToPlaceTintColor : errorTintColor;
                Color fresnel = displayedRestrictionsPass ? availableToPlaceFresnelColor : errorFresnelColor;
                ghostRenderer.material.SetColor(TINT, tint);
                ghostRenderer.material.SetColor(FRESNEL, fresnel);
                lastGhostRestrictionsPass = displayedRestrictionsPass;
            }

            if (cardTilePlace && joinCount > 0)
                UpdateJoinLines(snapTarget, snapTarget);
            else
                ClearJoinLines();
            if (!(cardTilePlace && reactorRingsWanted))
                HideReactorRings();

            if (cardTilePlace && activeCommand is BuildBuildingCommand haloBbc
                && ColonyActManager.Instance != null)
                UpdateComboHalo(haloBbc.Building, snapTarget, displayedRestrictionsPass);
            else
                ClearComboHalo();
        }

        private Vector3? RaycastGhostPoint()
        {
            Ray cameraRay = playerCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (Physics.Raycast(cameraRay, out RaycastHit hit, float.MaxValue, floorLayers))
                return hit.point;
            if (Physics.Raycast(cameraRay, out hit, float.MaxValue))
                return hit.point;
            return null;
        }

        /// <summary>The same first hit the click uses, so a mine aimed at its deposit ghost snaps to that pad.</summary>
        private Vector3? RaycastActionPoint()
        {
            if (playerCamera == null) return null;
            Ray cameraRay = playerCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (Physics.Raycast(cameraRay, out RaycastHit hit, float.MaxValue, interactableLayers | floorLayers))
                return hit.point;
            return null;
        }

        /// <summary>Card hazards: the CardRarity of the hand card being placed (0 Common when unknown).</summary>
        static int MainGameCardRarity(BuildBuildingCommand bbc)
        {
            var deck = CardDeckController.Instance;
            if (deck == null || bbc == null) return 0;
            var hand = deck.Hand;
            if (bbc.HandIndex >= 0 && bbc.HandIndex < hand.Count && hand[bbc.HandIndex] != null)
                return (int)hand[bbc.HandIndex].Rarity;
            return 0;
        }

        /// <summary>Card hazards: the risk line shown while aiming a card (empty before the prologue is complete).</summary>
        public static string MainGameRiskCaption(BuildBuildingCommand bbc)
        {
            var colony = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (colony == null || bbc == null || bbc.Building == null) return "";
            int rarity = MainGameCardRarity(bbc);
            if (BuildingSiteRegistry.IsMineBuilding(bbc.Building)) return colony.MineRiskText(rarity);
            return MainGameCardMap.TryGetMainGameId(bbc.Building, out var id) ? colony.CardRiskText(id, rarity) : "";
        }

        string MainGamePlacementCaption(BuildBuildingCommand bbc, Vector3 snap, bool legal)
        {
            var colony = MainGameController.Instance?.Colony;
            if (colony == null || bbc?.Building == null)
                return legal ? "Can build." : "Can't place here.";

            int have = colony.GetStock(MainGameResourceId.Minerals);
            if (BuildingSiteRegistry.IsMineBuilding(bbc.Building))
            {
                DiscoverySystem.TryGetMineResourceType(bbc.Building, out string type);
                string kind = string.IsNullOrEmpty(type) ? "resource" : type;
                int cost = MainGameData.MineMineralCost;
                if (MainGameController.Instance.TryGetTileIndex(snap, out int aimTile)
                    && colony.IsUnsurveyedPadOrDeposit(aimTile))
                    return "Survey this spot first.";
                if (!DiscoverySystem.HasDiscoveredMineDeposit(bbc.Building))
                    return "Survey this spot first.";
                if (!DiscoverySystem.IsOnDiscoveredMineDeposit(bbc.Building, snap))
                    return "Survey this spot first.";
                if (have < cost)
                    return $"Need {cost} materials (have {have}).";
                return $"Can build · {cost} materials (have {have}).";
            }

            if (MainGameCardMap.TryGetMainGameId(bbc.Building, out var id)
                && id != MainGameBuildingId.CommandPost
                && MainGameController.Instance.TryGetTileIndex(snap, out int tile))
            {
                if (!colony.Preview(tile, id, out string reason))
                {
                    if (id == MainGameBuildingId.Aquifer
                        && colony.Board.At(tile).Feature is MainGameFeature.Ice or MainGameFeature.Glacier)
                        return "Drill goes on the flat hex beside the ice — follow the blue build ghost.";
                    return string.IsNullOrEmpty(reason) ? "Can't place here." : reason;
                }
                int cost = colony.PlacementCost(id);
                float crewHours = colony.CrewHoursForJob(id);
                string time = MainGameData.BuildTimeText(crewHours, colony.BuildCrewSizeForPlacement(id)); // HGW-233
                string reserve = colony.MaterialsReserveNote(cost);
                string cargo = colony.PlacementCostText(id);
                if (cost <= 0)
                    return (crewHours > 0f ? $"Can build · {time}." : "Can build.") + (cargo.Length > 0 ? $" {cargo}." : "");
                string line = cargo.StartsWith("Corp drop", System.StringComparison.Ordinal)
                    ? $"Can build · corporation drop, {cost} materials (have {have}) · {time}."
                    : $"Can build · {cost} materials (have {have}) · {time}.";
                return string.IsNullOrEmpty(reserve) ? line : line + " " + reserve;
            }

            return legal ? "Can build." : "Can't place here.";
        }

        /// <summary>Ground under cursor — same ray path for hover, ghost, and placement.</summary>
        bool TryRaycastGroundUnderCursor(out Vector3 ground)
        {
            ground = default;
            if (playerCamera == null || Mouse.current == null) return false;

            Ray cameraRay = playerCamera.ScreenPointToRay(Mouse.current.position.ReadValue());

            if (Physics.Raycast(cameraRay, out RaycastHit floorHit, float.MaxValue, floorLayers, QueryTriggerInteraction.Ignore))
            {
                ground = floorHit.point;
                return true;
            }

            int count = Physics.RaycastNonAlloc(cameraRay, ghostRayHits, float.MaxValue, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            Vector3? best = null;
            for (int i = 0; i < count; i++)
            {
                var h = ghostRayHits[i];
                if (h.collider == null) continue;
                if (ShouldIgnoreSelectionHit(h.collider)) continue;
                if (IsTerrainWrapCopyCollider(h.collider)) continue;
                if (h.collider.GetComponentInParent<BaseBuilding>() != null) continue;
                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    best = h.point;
                }
            }

            if (best.HasValue)
            {
                ground = best.Value;
                return true;
            }

            float y = ghostInstance != null ? ghostInstance.transform.position.y : GetCameraFocusPosition().y;
            var plane = new Plane(Vector3.up, new Vector3(0f, y, 0f));
            if (plane.Raycast(cameraRay, out float enter))
            {
                ground = cameraRay.GetPoint(enter);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Ground pick that ignores buildings so hovering near existing tiles does not thrash the snap cell.
        /// </summary>
        private Vector3? RaycastGroundForTileGhost()
        {
            if (TryRaycastGroundUnderCursor(out Vector3 ground))
                return ground;
            return null;
        }


        // Approved 2026-12-31 5:01 PM ET: the ghost of a multi-hex building shows every hex its true footprint claims.
        readonly System.Collections.Generic.List<GameObject> multiHexFootprintQuads = new();
        readonly System.Collections.Generic.List<int> multiHexFootprintTiles = new();
        Material multiHexFootprintMaterial;

        void UpdateMultiHexFootprintPreview(Vector3 snapTarget, bool show)
        {
            var ctrl = MainGameController.Instance;
            bool wanted = false;
            MainGameBuildingId id = MainGameBuildingId.None;
            int tile = -1;
            if (show && MainGameController.IsActive && ctrl != null && ctrl.Colony != null
                && activeCommand is BuildBuildingCommand bbc && bbc.Building != null
                && MainGameCardMap.TryGetMainGameId(bbc.Building, out id)
                && MainGameColony.IsMultiHexBuilding(id)
                && ctrl.TryGetTileIndex(snapTarget, out tile))
                wanted = true;

            if (!wanted)
            {
                for (int i = 0; i < multiHexFootprintQuads.Count; i++)
                    if (multiHexFootprintQuads[i] != null) multiHexFootprintQuads[i].SetActive(false);
                return;
            }

            float yaw = ctrl.Colony.FootprintYawFor(tile, id);
            ctrl.Colony.GetFootprintTiles(tile, id, yaw, multiHexFootprintTiles);
            bool ok = ctrl.Colony.Preview(tile, id, out _);

            if (multiHexFootprintMaterial == null)
            {
                var shader = Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default");
                multiHexFootprintMaterial = new Material(shader);
            }
            Color c = ok ? new Color(0.2f, 0.85f, 1f, 0.42f) : new Color(1f, 0.28f, 0.18f, 0.48f);
            if (multiHexFootprintMaterial.HasProperty("_UnlitColor")) multiHexFootprintMaterial.SetColor("_UnlitColor", c);
            else if (multiHexFootprintMaterial.HasProperty("_BaseColor")) multiHexFootprintMaterial.SetColor("_BaseColor", c);
            else multiHexFootprintMaterial.color = c;

            Vector2 half = ColonyTileGrid.CellHalfExtents;
            while (multiHexFootprintQuads.Count < multiHexFootprintTiles.Count)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                go.name = "MultiHexFootprint";
                Object.Destroy(go.GetComponent<Collider>());
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = multiHexFootprintMaterial;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                multiHexFootprintQuads.Add(go);
            }
            for (int i = 0; i < multiHexFootprintQuads.Count; i++)
            {
                var go = multiHexFootprintQuads[i];
                if (go == null) continue;
                if (i >= multiHexFootprintTiles.Count || !ctrl.TryGetCell(multiHexFootprintTiles[i], out var cell))
                {
                    go.SetActive(false);
                    continue;
                }
                Vector3 w = ColonyTileGrid.CellToWorldOnHighestGround(cell);
                go.SetActive(true);
                go.transform.position = w + Vector3.up * 0.14f;
                go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                go.transform.localScale = new Vector3(half.x * 1.85f, half.y * 1.85f, 1f);
            }
        }

        private void UpdateTileFootprint(Vector3 center, bool show, int joinCount)
        {
            if (!show)
            {
                if (tileFootprint != null) tileFootprint.SetActive(false);
                return;
            }

            if (tileFootprint == null)
            {
                tileFootprint = GameObject.CreatePrimitive(PrimitiveType.Quad);
                tileFootprint.name = "ColonyTileFootprint";
                Object.Destroy(tileFootprint.GetComponent<Collider>());
                var mr = tileFootprint.GetComponent<MeshRenderer>();
                var shader = Shader.Find("HDRP/Unlit")
                    ?? Shader.Find("Unlit/Color")
                    ?? Shader.Find("Sprites/Default");
                tileFootprintMaterial = new Material(shader);
                mr.material = tileFootprintMaterial;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            tileFootprint.SetActive(true);
            // Ghost footprint ≈ one hex (slightly under width so joins read clearly).
            float s = ColonyTileGrid.HexWidth * 0.92f;
            tileFootprint.transform.position = center + Vector3.up * 0.12f;
            tileFootprint.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            tileFootprint.transform.localScale = new Vector3(s, s, 1f);

            if (tileFootprintMaterial != null
                && (joinCount != lastJoinCount || !tileFootprint.activeSelf))
            {
                Color c = joinCount > 0
                    ? new Color(0.15f, 1f, 0.4f, 0.55f)
                    : new Color(0.25f, 0.75f, 1f, 0.5f);
                if (tileFootprintMaterial.HasProperty("_UnlitColor")) tileFootprintMaterial.SetColor("_UnlitColor", c);
                else if (tileFootprintMaterial.HasProperty("_BaseColor")) tileFootprintMaterial.SetColor("_BaseColor", c);
                else if (tileFootprintMaterial.HasProperty("_Color")) tileFootprintMaterial.SetColor("_Color", c);
                else tileFootprintMaterial.color = c;
                lastJoinCount = joinCount;
            }
        }

        private void UpdateJoinLines(Vector3 snapPos, Vector3 ghostVisualPos)
        {
            ColonyTileGrid.CollectOrthogonalNeighborBuildings(
                ColonyTileGrid.WorldToCell(snapPos), Owner.Player1, joinNeighbors);

            while (joinLines.Count < joinNeighbors.Count)
            {
                var go = new GameObject("TileJoinLine");
                var lr = go.AddComponent<LineRenderer>();
                lr.positionCount = 2;
                lr.startWidth = 0.35f;
                lr.endWidth = 0.35f;
                lr.material = new Material(Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color"));
                lr.startColor = new Color(0.3f, 1f, 0.5f, 0.9f);
                lr.endColor = new Color(0.3f, 1f, 0.5f, 0.9f);
                lr.useWorldSpace = true;
                joinLines.Add(lr);
            }

            for (int i = 0; i < joinLines.Count; i++)
            {
                if (i < joinNeighbors.Count && joinNeighbors[i] != null)
                {
                    joinLines[i].gameObject.SetActive(true);
                    Vector3 a = ghostVisualPos + Vector3.up * 1.5f;
                    Vector3 b = joinNeighbors[i].transform.position + Vector3.up * 1.5f;
                    joinLines[i].SetPosition(0, a);
                    joinLines[i].SetPosition(1, b);
                }
                else
                {
                    joinLines[i].gameObject.SetActive(false);
                }
            }
        }

        /// <summary>
        /// PK 32 (b): hex rings on the ground. Placing a reactor shows its own exclusion (red, tiles closer than the minimum)
        /// and caution ring (amber). Placing a home or a powered building shows the rings of reactors already on the map.
        /// Returns true when any ring is shown.
        /// </summary>
        private bool UpdateReactorRings(MainGameColony colony, MainGameBuildingId id, Vector3 snap)
        {
            var rings = new List<(Vector3 center, float radius, Color color)>();
            float step = ColonyTileGrid.HexHeight; // center-to-center between edge neighbours
            Color red = new Color(1f, 0.22f, 0.18f, 0.95f);
            Color amber = new Color(1f, 0.72f, 0.15f, 0.9f);
            if (MainGameColony.IsReactor(id))
            {
                Vector3 c = ColonyTileGrid.CellToWorld(ColonyTileGrid.WorldToCell(snap), 0f);
                rings.Add((c, (MainGameColony.ReactorExclusionTiles(id) - 0.5f) * step, red));
                rings.Add((c, (MainGameColony.ReactorCautionTiles(id) + 0.5f) * step, amber));
            }
            else if (colony != null && MainGameController.Instance != null
                     && (id == MainGameBuildingId.Habitat || id == MainGameBuildingId.Commons || MainGameData.Get(id).NeedsPower))
            {
                for (int i = 0; i < colony.Board.Tiles.Count; i++)
                {
                    var b = colony.Board.At(i).Building;
                    if (!MainGameColony.IsReactor(b)) continue;
                    if (!MainGameController.Instance.TryGetCell(i, out var cell)) continue;
                    Vector3 c = ColonyTileGrid.CellToWorld(cell, 0f);
                    rings.Add((c, (MainGameColony.ReactorExclusionTiles(b) - 0.5f) * step, red));
                    rings.Add((c, (MainGameColony.ReactorCautionTiles(b) + 0.5f) * step, amber));
                }
            }

            while (reactorRingLines.Count < rings.Count)
            {
                var go = new GameObject("ReactorRingLine");
                var lr = go.AddComponent<LineRenderer>();
                lr.loop = true;
                lr.useWorldSpace = true;
                lr.startWidth = 0.32f;
                lr.endWidth = 0.32f;
                lr.numCornerVertices = 2;
                lr.material = new Material(Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color"));
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                reactorRingLines.Add(lr);
            }

            const int perEdge = 10;
            for (int i = 0; i < reactorRingLines.Count; i++)
            {
                var lr = reactorRingLines[i];
                if (lr == null) continue;
                if (i >= rings.Count)
                {
                    lr.gameObject.SetActive(false);
                    continue;
                }
                var (center, radius, color) = rings[i];
                lr.gameObject.SetActive(true);
                lr.startColor = color;
                lr.endColor = color;
                lr.positionCount = 6 * perEdge;
                // Flat-topped grid: the cells at a fixed hex distance form a hexagon with corners at 30° + 60°k.
                for (int k = 0; k < 6; k++)
                {
                    float a0 = Mathf.Deg2Rad * (30f + 60f * k);
                    float a1 = Mathf.Deg2Rad * (30f + 60f * (k + 1));
                    Vector3 p0 = center + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * radius;
                    Vector3 p1 = center + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * radius;
                    for (int j = 0; j < perEdge; j++)
                    {
                        Vector3 p = Vector3.Lerp(p0, p1, j / (float)perEdge);
                        p.y = ColonyTileGrid.SampleGroundY(p) + 0.35f;
                        lr.SetPosition(k * perEdge + j, p);
                    }
                }
            }
            return rings.Count > 0;
        }

        private void HideReactorRings()
        {
            for (int i = 0; i < reactorRingLines.Count; i++)
                if (reactorRingLines[i] != null)
                    reactorRingLines[i].gameObject.SetActive(false);
        }

        private void ClearJoinLines()
        {
            for (int i = 0; i < joinLines.Count; i++)
            {
                if (joinLines[i] != null)
                    joinLines[i].gameObject.SetActive(false);
            }
        }

        private void UpdateComboHalo(BuildingSO building, Vector3 snapPos, bool legal)
        {
            if (building == null || ColonyActManager.Instance == null)
            {
                ClearComboHalo();
                return;
            }

            Vector2Int cell = ColonyTileGrid.WorldToCell(snapPos);
            // Rebuild when cell or card changes — keep pose updates cheap.
            bool same = lastComboPreviewCell.HasValue
                && lastComboPreviewCell.Value == cell
                && lastComboPreviewBuilding == building
                && comboSummaryLabel != null
                && comboSummaryLabel.gameObject.activeInHierarchy;

            PlacementComboPreview preview = ColonyActManager.Instance.PreviewPlacement(building, snapPos);

            if (!same)
            {
                lastComboPreviewCell = cell;
                lastComboPreviewBuilding = building;
                RebuildComboHaloVisuals(preview, snapPos, legal);
            }
            else
            {
                // Refresh summary color/legal + hover positions.
                ApplyComboSummary(preview, snapPos, legal);
                Color ghostRing = legal
                    ? new Color(0.95f, 0.92f, 0.35f, 0.45f)
                    : new Color(1f, 0.35f, 0.25f, 0.5f);
                for (int i = comboHaloQuads.Count - 1; i >= 0; i--)
                {
                    if (comboHaloQuads[i] != null && comboHaloQuads[i].gameObject.activeSelf)
                    {
                        var mat = comboHaloQuads[i].material;
                        if (comboHaloQuads[i].transform.localScale.x
                            >= ColonyTileGrid.HexWidth * 1.1f)
                        {
                            if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", ghostRing);
                            else if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", ghostRing);
                            else if (mat.HasProperty("_Color")) mat.SetColor("_Color", ghostRing);
                            else mat.color = ghostRing;
                            break;
                        }
                    }
                }
                for (int i = 0; i < comboLinkLabels.Count && i < preview.Links.Count; i++)
                {
                    var link = preview.Links[i];
                    Vector3 pos = link.Building != null
                        ? link.Building.transform.position
                        : snapPos;
                    if (i < comboLinkWorldPos.Count)
                        comboLinkWorldPos[i] = pos + Vector3.up * 3.2f;
                    if (comboLinkLabels[i] != null)
                    {
                        StyleComboLinkLabel(comboLinkLabels[i]);
                        comboLinkLabels[i].text = ShortenComboLabel(link.Label);
                    }
                }
                UpdateComboLabelScreens();
            }

            // Color join lines by strongest combo role on that neighbor.
            ColorJoinLinesFromPreview(preview);
        }

        private void RebuildComboHaloVisuals(PlacementComboPreview preview, Vector3 snapPos, bool legal)
        {
            EnsureComboHaloCapacity(6 + preview.Links.Count + 1);
            HideAllComboHalos();

            float y = snapPos.y;
            ColonyTileGrid.CollectOrthogonalNeighborCells(preview.Cell, comboNeighborCells);
            var occupied = new HashSet<Vector2Int>();
            foreach (var b in BaseBuilding.ActiveBuildings)
            {
                if (b == null || b.Owner != Owner.Player1) continue;
                if (b.name.StartsWith("Ghost_", System.StringComparison.Ordinal)) continue;
                occupied.Add(ColonyTileGrid.WorldToCell(b.transform.position));
            }

            int haloIdx = 0;
            // Blue adjacency ring on empty edge cells.
            Color adjColor = new Color(0.35f, 0.75f, 1f, 0.32f);
            for (int i = 0; i < comboNeighborCells.Count; i++)
            {
                Vector2Int n = comboNeighborCells[i];
                if (occupied.Contains(n)) continue;
                PlaceHaloQuad(haloIdx++, ColonyTileGrid.CellToWorld(n, y), adjColor, 0.88f);
            }

            // Role-colored partner discs under combo neighbors.
            for (int i = 0; i < preview.Links.Count; i++)
            {
                var link = preview.Links[i];
                if (link.Building == null) continue;
                Color c = PlacementComboPreview.ColorFor(link.Kind);
                PlaceHaloQuad(haloIdx++, link.Building.transform.position, c, 1.02f);
            }

            // Ghost outer ring.
            Color ghostRing = legal
                ? new Color(0.95f, 0.92f, 0.35f, 0.45f)
                : new Color(1f, 0.35f, 0.25f, 0.5f);
            PlaceHaloQuad(haloIdx++, snapPos, ghostRing, 1.18f);

            // Floating link labels (screen-space — compact so they don't crowd the ghost).
            EnsureComboLabelCapacity(preview.Links.Count);
            comboLinkWorldPos.Clear();
            for (int i = 0; i < comboLinkLabels.Count; i++)
            {
                if (i >= preview.Links.Count || comboLinkLabels[i] == null)
                {
                    if (comboLinkLabels[i] != null)
                        comboLinkLabels[i].gameObject.SetActive(false);
                    continue;
                }

                var link = preview.Links[i];
                Vector3 pos = link.Building != null
                    ? link.Building.transform.position
                    : snapPos;
                var tmp = comboLinkLabels[i];
                tmp.gameObject.SetActive(true);
                StyleComboLinkLabel(tmp);
                tmp.text = ShortenComboLabel(link.Label);
                Color lc = PlacementComboPreview.ColorFor(link.Kind);
                lc.a = 0.92f;
                tmp.color = Color.Lerp(lc, Color.white, 0.45f);
                // Slightly lower than summary so summary owns the ghost space.
                comboLinkWorldPos.Add(pos + Vector3.up * 3.2f);
            }

            ApplyComboSummary(preview, snapPos, legal);
            UpdateComboLabelScreens();
        }

        private void EnsureComboOverlayCanvas()
        {
            if (comboOverlayCanvas != null) return;
            var go = new GameObject("ComboHaloOverlay");
            go.transform.SetParent(transform, false);
            comboOverlayCanvas = go.AddComponent<Canvas>();
            comboOverlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            comboOverlayCanvas.sortingOrder = 4600;
            var scaler = go.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            go.AddComponent<UnityEngine.UI.GraphicRaycaster>().enabled = false;
        }

        private static void StyleComboSummaryLabel(TextMeshProUGUI tmp)
        {
            if (tmp == null) return;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontStyle = FontStyles.Normal;
            tmp.fontSize = 18f;
            tmp.fontWeight = FontWeight.Regular;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.lineSpacing = 2f;
            tmp.characterSpacing = 0f;
            tmp.raycastTarget = false;
            tmp.outlineWidth = 0f;
            tmp.outlineColor = new Color(0f, 0f, 0f, 0f);
        }

        private static void StyleComboLinkLabel(TextMeshProUGUI tmp)
        {
            if (tmp == null) return;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontStyle = FontStyles.Normal;
            tmp.fontSize = 18f;
            tmp.fontWeight = FontWeight.Regular;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            tmp.outlineWidth = 0f;
            tmp.outlineColor = new Color(0f, 0f, 0f, 0f);
        }

        private static string ShortenComboLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return label;
            // Keep the score/role token; drop long partner prose.
            if (label.Length <= 18) return label;
            int plus = label.LastIndexOf('+');
            if (plus > 0 && plus < label.Length - 1)
                return label.Substring(plus).Trim();
            return label.Length > 16 ? label.Substring(0, 14) + "…" : label;
        }

        private void ApplyComboSummary(PlacementComboPreview preview, Vector3 snapPos, bool legal)
        {
            EnsureComboOverlayCanvas();
            if (comboSummaryLabel == null)
            {
                var chipGo = new GameObject("ComboPlacementSummaryChip");
                chipGo.transform.SetParent(comboOverlayCanvas.transform, false);
                var chipRt = chipGo.AddComponent<RectTransform>();
                chipRt.sizeDelta = new Vector2(300f, 64f);
                var img = chipGo.AddComponent<UnityEngine.UI.Image>();
                img.color = new Color(0.02f, 0.05f, 0.08f, 0.75f);
                img.raycastTarget = false;

                var textGo = new GameObject("ComboPlacementSummary");
                textGo.transform.SetParent(chipGo.transform, false);
                var rt = textGo.AddComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = new Vector2(6f, 2f);
                rt.offsetMax = new Vector2(-6f, -2f);
                comboSummaryLabel = textGo.AddComponent<TextMeshProUGUI>();
                CopyTmpFont(comboSummaryLabel);
            }
            // Recreate chip if an older play session left a bare label without parent chip.
            if (comboSummaryLabel.transform.parent == comboOverlayCanvas.transform)
            {
                Destroy(comboSummaryLabel.gameObject);
                comboSummaryLabel = null;
                ApplyComboSummary(preview, snapPos, legal);
                return;
            }
            StyleComboSummaryLabel(comboSummaryLabel);
            comboSummaryLabel.transform.parent.gameObject.SetActive(true);

            comboSummaryLabel.gameObject.SetActive(true);
            // Sit above the ghost; link chips sit lower on neighbors.
            comboSummaryWorldPos = snapPos + Vector3.up * 5.5f;
            if (MainGameController.IsActive && !string.IsNullOrEmpty(placementCaption))
            {
                // Never overlap placement tooltips on top of any open modal or full-screen overlay.
                bool modalBlocking = GameDevTV.RTS.UI.MainGameDecisionWindowUI.IsOpen
                    || GameDevTV.RTS.UI.PauseMenuUI.IsOpen
                    || GameDevTV.RTS.UI.MainGameHUD.UpgradeScreenOpen
                    || GameDevTV.RTS.UI.MainGameResearchPickerUI.IsOpen
                    || GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing;
                // HGW-407: while the guide already says "Click a lit pad", don't stack a second "Click a lit ... pad" banner on it.
                bool guideSaysLitPad = GameDevTV.RTS.UI.MainGameGuideSpotlight.CurrentCalloutCue == "Click a lit pad";
                comboSummaryLabel.text = placementCaption;
                if (modalBlocking || (guideSaysLitPad && placementCaption.StartsWith("Click a lit ", System.StringComparison.Ordinal)))
                {
                    comboSummaryLabel.text = "";
                    comboSummaryLabel.gameObject.SetActive(false);
                    if (comboSummaryLabel.transform.parent != null) comboSummaryLabel.transform.parent.gameObject.SetActive(false);
                    return;
                }
                comboSummaryLabel.color = legal
                    ? new Color(0.75f, 1f, 0.82f, 1f)
                    : new Color(1f, 0.55f, 0.45f, 1f);
                FitComboSummaryChip(); // long lines (reactor rings, storm notes) no longer spill out of the chip
                UpdateComboLabelScreens();
                return;
            }
            if (!legal)
            {
                comboSummaryLabel.text = "Can't place";
                comboSummaryLabel.color = new Color(1f, 0.55f, 0.45f, 1f);
                UpdateComboLabelScreens();
                return;
            }

            string climate = PlacementComboPreview.FormatClimateTriplet(
                preview.TempRatePerSec, preview.AtmosRatePerSec, preview.WaterRatePerSec, perWeek: true);
            string pulse = PlacementComboPreview.FormatClimateTriplet(
                preview.InstantTemp, preview.InstantAtmos, preview.InstantWater, perWeek: false);

            var main = new List<string>(3);
            if (!string.IsNullOrEmpty(climate))
            {
                string powerNote = preview.WillBePowered ? "" : " 20%";
                string mult = preview.ClimateRateMult > 1.01f
                    ? $" ×{preview.ClimateRateMult:0.#}"
                    : "";
                main.Add($"{climate}{mult}{powerNote}");
            }
            if (preview.EstimatedTotal > 0) main.Add($"+{preview.EstimatedTotal}");
            if (!string.IsNullOrEmpty(pulse)) main.Add($"place {pulse}");

            string line1 = main.Count > 0 ? string.Join(" · ", main) : "no combo";
            string budget = preview.ClimateBudgetLine;
            string line2 = null;
            if (!string.IsNullOrEmpty(budget) && budget != "sector climate full")
                line2 = budget;
            else if (budget == "sector climate full")
                line2 = "climate full";

            comboSummaryLabel.text = string.IsNullOrEmpty(line2) ? line1 : $"{line1}\n{line2}";
            comboSummaryLabel.color = preview.HasTerraformRates || preview.HasInstantTerraform
                ? new Color(0.88f, 1f, 0.94f, 1f)
                : new Color(1f, 0.96f, 0.82f, 1f);
            UpdateComboLabelScreens();
        }

        /// <summary>Placement caption chip: as tall as its text needs (it used to be a fixed 64 px, so a third line spilled out over the map).</summary>
        private void FitComboSummaryChip()
        {
            var chip = comboSummaryLabel != null ? comboSummaryLabel.transform.parent as RectTransform : null;
            if (chip == null) return;
            const float chipWidth = 340f;
            const float padX = 6f, padY = 2f;
            Vector2 pref = comboSummaryLabel.GetPreferredValues(comboSummaryLabel.text, chipWidth - padX * 2f, 0f);
            chip.sizeDelta = new Vector2(chipWidth, Mathf.Max(40f, pref.y + padY * 2f + 6f));
        }

        /// <summary>Keep a placement chip on screen and out from under the top banner and the card dock (screen px, canvas reference 1920x1080).</summary>
        private static Vector2 ClampChipToViewport(Vector2 screen, RectTransform rt)
        {
            float scale = Mathf.Max(0.3f, Screen.height / 1080f);
            Vector2 size = rt != null ? Vector2.Scale(rt.rect.size, rt.lossyScale) : new Vector2(300f, 64f);
            float halfW = size.x * 0.5f + 6f, halfH = size.y * 0.5f;
            float minY = (GameDevTV.RTS.UI.MainGameUiLayout.AboveCardDockY + 34f) * scale + halfH;
            float maxY = Screen.height - (GameDevTV.RTS.UI.MainGameUiLayout.BannerHeight + 12f) * scale - halfH;
            if (maxY < minY) maxY = minY;
            screen.x = Mathf.Clamp(screen.x, halfW, Mathf.Max(halfW, Screen.width - halfW));
            screen.y = Mathf.Clamp(screen.y, minY, maxY);
            return screen;
        }

        private void UpdateComboLabelScreens()
        {
            Camera cam = playerCamera != null ? playerCamera : Camera.main;
            if (cam == null) return;

            var screens = new List<Vector2>(comboLinkLabels.Count + 1);
            var active = new List<RectTransform>(comboLinkLabels.Count + 1);
            RectTransform summaryRt = null;

            // HGW-195: while the red placement toast shows the same reason, hide the cursor chip (no duplicate message).
            if (comboSummaryLabel != null && GameDevTV.RTS.UI.PlacementErrorUI.IsShowing)
            {
                var chipHide = comboSummaryLabel.transform.parent != null ? comboSummaryLabel.transform.parent.gameObject : comboSummaryLabel.gameObject;
                if (chipHide.activeSelf) chipHide.SetActive(false);
            }
            else if (comboSummaryLabel != null && comboSummaryLabel.gameObject.activeSelf)
            {
                summaryRt = comboSummaryLabel.transform.parent as RectTransform;
                if (summaryRt == null) summaryRt = comboSummaryLabel.rectTransform;
                Vector3 screen = cam.WorldToScreenPoint(comboSummaryWorldPos);
                if (screen.z > 0f)
                {
                    screens.Add(new Vector2(screen.x, screen.y + 20f));
                    active.Add(summaryRt);
                    summaryRt.gameObject.SetActive(true);
                }
                else
                {
                    summaryRt.gameObject.SetActive(false);
                }
            }

            for (int i = 0; i < comboLinkLabels.Count; i++)
            {
                var tmp = comboLinkLabels[i];
                if (tmp == null || !tmp.gameObject.activeSelf) continue;
                if (i >= comboLinkWorldPos.Count) continue;
                Vector3 screen = cam.WorldToScreenPoint(comboLinkWorldPos[i]);
                if (screen.z > 0f)
                {
                    screens.Add(new Vector2(screen.x, screen.y));
                    active.Add(tmp.rectTransform);
                }
                else
                {
                    tmp.gameObject.SetActive(false);
                }
            }

            const float minDist = 38f;
            for (int pass = 0; pass < 5; pass++)
            {
                for (int i = 0; i < screens.Count; i++)
                {
                    for (int j = i + 1; j < screens.Count; j++)
                    {
                        Vector2 delta = screens[j] - screens[i];
                        float dist = delta.magnitude;
                        if (dist < 0.01f)
                        {
                            screens[j] = screens[i] + new Vector2(0f, minDist * (j - i));
                            continue;
                        }
                        if (dist >= minDist) continue;
                        Vector2 push = delta.normalized * ((minDist - dist) * 0.5f);
                        bool iIsSummary = summaryRt != null && active[i] == summaryRt;
                        bool jIsSummary = summaryRt != null && active[j] == summaryRt;
                        if (iIsSummary) screens[j] += push * 2f;
                        else if (jIsSummary) screens[i] -= push * 2f;
                        else
                        {
                            screens[i] -= push;
                            screens[j] += push;
                        }
                    }
                }
            }

            for (int i = 0; i < active.Count; i++)
            {
                Vector2 at = screens[i];
                if (summaryRt != null && active[i] == summaryRt && MainGameController.IsActive)
                    at = ClampChipToViewport(at, summaryRt);
                active[i].position = at;
            }
        }

        private void ColorJoinLinesFromPreview(PlacementComboPreview preview)
        {
            if (preview == null) return;
            for (int i = 0; i < joinLines.Count && i < joinNeighbors.Count; i++)
            {
                if (joinLines[i] == null || joinNeighbors[i] == null) continue;
                PlacementLinkKind kind = PlacementLinkKind.Neighbor;
                for (int j = 0; j < preview.Links.Count; j++)
                {
                    if (preview.Links[j].Building == joinNeighbors[i])
                    {
                        kind = preview.Links[j].Kind;
                        break;
                    }
                }
                Color c = PlacementComboPreview.ColorFor(kind);
                c.a = 0.95f;
                joinLines[i].startColor = c;
                joinLines[i].endColor = c;
            }
        }

        private void PlaceHaloQuad(int index, Vector3 worldPos, Color color, float scaleMul)
        {
            EnsureComboHaloCapacity(index + 1);
            var mr = comboHaloQuads[index];
            if (mr == null) return;
            mr.gameObject.SetActive(true);
            float s = ColonyTileGrid.HexWidth * scaleMul;
            mr.transform.position = worldPos + Vector3.up * 0.08f;
            mr.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            mr.transform.localScale = new Vector3(s, s, 1f);
            var mat = mr.material;
            if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", color);
            else if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            else mat.color = color;
        }

        private void EnsureComboHaloCapacity(int count)
        {
            while (comboHaloQuads.Count < count)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                go.name = "ComboHaloQuad";
                Object.Destroy(go.GetComponent<Collider>());
                var mr = go.GetComponent<MeshRenderer>();
                var shader = Shader.Find("HDRP/Unlit")
                    ?? Shader.Find("Unlit/Color")
                    ?? Shader.Find("Sprites/Default");
                var mat = new Material(shader);
                mr.material = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);
                comboHaloQuads.Add(mr);
            }
        }

        private void EnsureComboLabelCapacity(int count)
        {
            EnsureComboOverlayCanvas();
            while (comboLinkLabels.Count < count)
            {
                var textGo = new GameObject("ComboLinkLabel");
                textGo.transform.SetParent(comboOverlayCanvas.transform, false);
                var rt = textGo.AddComponent<RectTransform>();
                rt.sizeDelta = new Vector2(180f, 36f);
                var tmp = textGo.AddComponent<TextMeshProUGUI>();
                StyleComboLinkLabel(tmp);
                CopyTmpFont(tmp);
                textGo.SetActive(false);
                comboLinkLabels.Add(tmp);
            }
        }

        private static void CopyTmpFont(TMP_Text dest)
        {
            if (dest == null) return;
            foreach (var tmp in Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include))
            {
                if (tmp != null && tmp.font != null)
                {
                    dest.font = tmp.font;
                    return;
                }
            }
        }

        private void HideAllComboHalos()
        {
            for (int i = 0; i < comboHaloQuads.Count; i++)
            {
                if (comboHaloQuads[i] != null)
                    comboHaloQuads[i].gameObject.SetActive(false);
            }
            for (int i = 0; i < comboLinkLabels.Count; i++)
            {
                if (comboLinkLabels[i] != null)
                    comboLinkLabels[i].gameObject.SetActive(false);
            }
        }

        private void ClearComboHalo()
        {
            HideAllComboHalos();
            if (comboSummaryLabel != null)
            {
                var parent = comboSummaryLabel.transform.parent;
                if (parent != null && parent != transform && parent.name.Contains("Chip"))
                    parent.gameObject.SetActive(false);
                else
                    comboSummaryLabel.gameObject.SetActive(false);
            }
            comboLinkWorldPos.Clear();
            lastComboPreviewCell = null;
            lastComboPreviewBuilding = null;
        }

        private void ClearGhostVisuals()
        {
            if (ghostInstance != null)
            {
                Destroy(ghostInstance);
                ghostInstance = null;
            }
            ghostRenderer = null;
            if (tileFootprint != null) tileFootprint.SetActive(false);
            ClearJoinLines();
            HideReactorRings();
            ClearComboHalo();
            tileGhostStickyCell = null;
            hoveredZonedPadCell = null;
            placementCaption = null;
            lastJoinCount = -1;
            restrictionAgreeFrames = 0;
            displayedRestrictionsPass = true;
            lastGhostRestrictionsPass = true;
            PlacementGhostActive = false;
            mainGameHandCardFrameUntil = 0f;
        }

        private void CancelPlacement()
        {
            ClearGhostVisuals();
            activeCommand = null;
            commandTargetUnits.Clear();
        }

        /// <summary>PK item 30 (a): drop any armed card / building ghost (the Starship cutaway opened).</summary>
        public static void CancelActivePlacement()
        {
            if (Instance == null) return;
            if (Instance.activeCommand != null || PlacementGhostActive || Instance.ghostInstance != null)
                Instance.CancelPlacement();
        }

        private void HandleDragSelect()
        {
            if (MainGameController.IsActive
                && !PlacementGhostActive
                && MainGameDroneScan.Instance != null
                && !MainGameDroneScan.Instance.IsFlying
                && (MainGameDroneScan.Instance.ScanMode || MainGameDroneScan.Instance.AwaitingMarkPick))
            {
                return;
            }

            // HGW-358: the Camp Paths tool owns world clicks while it is active.
            if (GameDevTV.RTS.MainGame.MainGameCampPathToolUI.ModeActive) return;
            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                HandleMouseDown();
            }
            else if (Mouse.current.leftButton.isPressed && !Mouse.current.leftButton.wasPressedThisFrame)
            {
                HandleMouseDrag();
            }
            else if (Mouse.current.leftButton.wasReleasedThisFrame)
            {
                HandleMouseUp();
            }
        }

        /// <summary>HGW-363: pointer drift (px) still treated as a stationary click.</summary>
        static float ClickSlopPx() => 8f * Mathf.Clamp(Screen.height / 1080f, 0.6f, 2.5f);

        private void HandleMouseUp()
        {
            if (BuildingSiteSelectionController.IsSelecting)
            {
                HandleLeftClick();
                if (selectionBox != null)
                {
                    selectionBox.gameObject.SetActive(false);
                }
                return;
            }

            // Don't steal the selection when the press started on UI (e.g. playing a building card).
            if (wasMouseDownOnUI)
            {
                if (selectionBox != null)
                {
                    selectionBox.gameObject.SetActive(false);
                }
                return;
            }

            if (activeCommand == null && !Keyboard.current.shiftKey.isPressed)
            {
                DeselectAllUnits();
            }

            HandleLeftClick();
            foreach (AbstractUnit unit in addedUnits)
            {
                unit.Select();
            }
            if (selectionBox != null)
            {
                selectionBox.gameObject.SetActive(false);
            }
        }

        private void HandleMouseDrag()
        {
            if (activeCommand != null || wasMouseDownOnUI) return;

            Bounds selectionBoxBounds = ResizeSelectionBox();
            foreach (AbstractUnit unit in aliveUnits.Where(aliveUnits => aliveUnits.gameObject.activeInHierarchy))
            {
                Vector2 unitPosition = playerCamera.WorldToScreenPoint(unit.transform.position);

                if (selectionBoxBounds.Contains(unitPosition))
                {
                    addedUnits.Add(unit);
                }
            }
        }

        private void HandleMouseDown()
        {
            if (selectionBox != null)
            {
                selectionBox.sizeDelta = Vector2.zero;
                selectionBox.gameObject.SetActive(true);
            }
            startingMousePosition = Mouse.current.position.ReadValue();
            addedUnits.Clear();
            wasMouseDownOnUI = UiPlaythroughUtil.PointerBlocksWorldInteraction();
        }

        private void DeselectAllUnits()
        {
            ISelectable[] currentlySelectedUnits = selectedUnits.ToArray();
            foreach(ISelectable selectable in currentlySelectedUnits)
            {
                selectable.Deselect();
            }
        }

        private Bounds ResizeSelectionBox()
        {
            Vector2 mousePosition = Mouse.current.position.ReadValue();

            float width = mousePosition.x - startingMousePosition.x;
            float height = mousePosition.y - startingMousePosition.y;

            Vector2 anchoredPos = startingMousePosition + new Vector2(width / 2, height / 2);
            Vector2 sizeDelta = new Vector2(Mathf.Abs(width), Mathf.Abs(height));

            if (selectionBox != null)
            {
                selectionBox.anchoredPosition = anchoredPos;
                selectionBox.sizeDelta = sizeDelta;
            }

            return new Bounds(anchoredPos, sizeDelta);
        }

        /// <summary>Drag threshold in pixels, scaled by screen DPI (96 dpi = 1x), clamped to 0.75x-2.5x.</summary>
        public static float RightLookThresholdPx(float dpi)
        {
            if (dpi <= 1f || float.IsNaN(dpi)) return RightLookDragThresholdPx;
            return RightLookDragThresholdPx * Mathf.Clamp(dpi / 96f, 0.75f, 2.5f);
        }

        /// <summary>True once the pointer has moved far enough from the right-press point to count as a look drag.</summary>
        public static bool IsRightLookDrag(float movedPx, float dpi) => movedPx >= RightLookThresholdPx(dpi);

        /// <summary>Camera elevation (deg above the horizon) after a look offset, kept inside the spectate limits (4-80).</summary>
        public static float RightLookElevationDeg(float baseElevationDeg, float offsetDeg)
        {
            float lo = MainGameSpectate.PitchMinDeg;
            float hi = MainGameSpectate.PitchMaxDeg;
            float e = Mathf.Clamp(baseElevationDeg + offsetDeg, lo, hi);
            // A base pose already outside the limits is not pushed further out.
            if (baseElevationDeg < lo) e = Mathf.Clamp(baseElevationDeg + offsetDeg, baseElevationDeg, lo);
            if (baseElevationDeg > hi) e = Mathf.Clamp(baseElevationDeg + offsetDeg, hi, baseElevationDeg);
            return e;
        }

        bool RightLookBlocked()
        {
            if (!MainGameDirectCamera) return true;
            if (MainGameSpectate.IsActive || GameDevTV.RTS.UI.BuildingInteriorView.DirectInteriorCameraActive || GameDevTV.RTS.UI.MainGameShipView3D.DirectInteriorCameraActive) return true; // ride-along & enclosed room have their own right-mouse mouselook
            if (PauseMenuUI.IsOpen || MainMenuUI.IsOpen) return true;
            var hud = MainGameHUD.Instance;
            if (hud != null && hud.BriefingBlocksClicks) return true;
            var scan = MainGameDroneScan.Instance;
            if (scan != null && (scan.ScanMode || scan.AwaitingMarkPick)) return true; // right-click undoes a Survey trail point
            return false;
        }

        void SetRightLookCursorLock(bool on)
        {
            if (rightLookCursorLocked == on) return;
            rightLookCursorLocked = on;
            Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !on;
        }

        /// <summary>
        /// Hold right mouse and move past the threshold: orbit the tactical camera (yaw + pitch).
        /// A quick right press and release stays a normal right-click. Runs before HandleRightClick.
        /// </summary>
        void TickRightMouseLook()
        {
            var mouse = Mouse.current;
            var web = GameDevTV.RTS.Utilities.TTWebWheel.Read();
            // WebGL: the Input System often never sets the right button or mouse.delta.
            // The page records the right button and pointer movement.
            bool rightDown = (mouse != null && mouse.rightButton.wasPressedThisFrame)
                || web.RightDown;
            bool rightHeld = (mouse != null && mouse.rightButton.isPressed)
                || web.Right;
            Vector2 pos = mouse != null ? mouse.position.ReadValue() : Vector2.zero;

            // The card hand does not use the right button. Blocking look there made orbit die
            // whenever the cursor rested on a card.
            if (!rightLookPressed && rightDown
                && !RightLookBlocked() && !BriefingPointerUnderCursor())
            {
                rightLookPressed = true;
                rightLookEngaged = false;
                rightLookPressPos = pos;
                rightLookSamplePos = pos;
            }

            if (!rightLookPressed)
            {
                if (rightLookCursorLocked) SetRightLookCursorLock(false);
                return;
            }

            if (RightLookBlocked())
            {
                rightLookPressed = false;
                rightLookEngaged = false;
                SetRightLookCursorLock(false);
                return;
            }

            if (!rightHeld)
            {
                // Release after a look drag: swallow this release so no context menu / cancel / move order fires.
                if (rightLookEngaged) rightLookSuppressRelease = true;
                rightLookPressed = false;
                rightLookEngaged = false;
                SetRightLookCursorLock(false);
                return;
            }

            if (!rightLookEngaged)
            {
                float moved = Vector2.Distance(pos, rightLookPressPos);
                if (web.Right && (web.Dx != 0 || web.Dy != 0)) moved = Mathf.Max(moved, 8f);
                if (IsRightLookDrag(moved, Screen.dpi))
                {
                    rightLookEngaged = true;
                    rightLookSamplePos = pos;
                    // Pointer lock in the browser rejects the gesture and then reports no movement.
                    if (Application.platform != RuntimePlatform.WebGLPlayer)
                        SetRightLookCursorLock(true);
                    GameDevTV.RTS.UI.MainGameCameraTeach.NoteRightLook(); // first-run camera teaching (Brian t406u)
                }
            }

            if (rightLookEngaged)
            {
                Vector2 d = mouse != null ? mouse.delta.ReadValue() : Vector2.zero;
                Vector2 step = pos - rightLookSamplePos;
                rightLookSamplePos = pos;
                if (step.sqrMagnitude > d.sqrMagnitude) d = step;
                // Browser movementY is positive downward. Unity's mouse delta y is positive upward.
                if (web.Dx != 0 || web.Dy != 0)
                    d = new Vector2(web.Dx, -web.Dy);
                if (d.sqrMagnitude > 0.0001f)
                {
                    Vector3 back = mainGameOrbitBack;
                    back.y = 0f;
                    if (back.sqrMagnitude < 0.0001f) back = Vector3.back;
                    back = Quaternion.Euler(0f, d.x * RightLookDegPerPixel, 0f) * back.normalized;
                    mainGameOrbitBack = back.normalized;
                    rightLookPitchOffsetDeg -= d.y * RightLookDegPerPixel;
                    ReleaseMainGameBootFraming();
                }
            }
        }

        private void HandleRightClick()
        {
            // HGW-358: right-click removes paths / leaves path mode (handled by the Camp Paths tool).
            if (GameDevTV.RTS.MainGame.MainGameCampPathToolUI.ModeActive) return;
            // PK item 28: right mouse is mouselook while riding along (no building menu / move order on release).
            // A tap that cancels placement is handled in MainGameSpectate (drag vs click).
            if (GameDevTV.RTS.MainGame.MainGameSpectate.IsActive || GameDevTV.RTS.UI.BuildingInteriorView.DirectInteriorCameraActive || GameDevTV.RTS.UI.MainGameShipView3D.DirectInteriorCameraActive) return;
            // Hold-right look drag: the release is not a right-click (no menu, no placement cancel, no move order).
            if (rightLookSuppressRelease)
            {
                rightLookSuppressRelease = false;
                if (Mouse.current.rightButton.wasReleasedThisFrame) return;
            }
            if (Mouse.current.rightButton.wasReleasedThisFrame && (ghostInstance != null || PlacementGhostActive))
            {
                CancelPlacement();
                return;
            }

            if (Mouse.current.rightButton.wasReleasedThisFrame)
            {
                // Draft / pause overlays use full-screen raycast blockers. Without this check,
                // right-clicks pass through UI, issue Move while Time.timeScale==0, and units
                // appear "stuck" (green status, zero deltaTime movement).
                if (UiPlaythroughUtil.PointerBlocksWorldInteraction())
                {
                    return;
                }

                if (Time.timeScale <= 0.01f)
                {
                    // t111u: the building context menu still opens while paused (Connect Power, Enter Ship, Demolish).
                    // Unit move commands stay blocked. Left-click Enter Ship is unchanged.
                    if (TryOpenBuildingContextMenuFromCursor())
                        return;
                    if (MainGameController.IsActive)
                        return;
                    Debug.LogWarning("[PlayerInput] Right-click ignored — game is paused (Time.timeScale=0). Dismiss any draft/summary overlay first.");
                    return;
                }

                Vector2 rightScreen = Mouse.current.position.ReadValue();
                Ray vetoRay = playerCamera.ScreenPointToRay(rightScreen);
                // HGW-363: building under / nearest the cursor, ignoring invisible Power Cable boxes in front of it.
                BaseBuilding pickedBuilding = WorldPointerPicker.PickBuilding(playerCamera, rightScreen);
                bool vetoHasHit = Physics.Raycast(vetoRay, out RaycastHit vetoHit, float.MaxValue, ~0, QueryTriggerInteraction.Collide);
                if (vetoHasHit || pickedBuilding != null)
                {
                    // Right-clicking an active expansion (its pipeline segments or the ghost
                    // command post) cycles through Pause -> Resume -> Cancel.
                    EnergyPipelineManager pipelineMgr = null;
                    if (vetoHasHit && vetoHit.collider.TryGetComponent<PipelineSegment>(out var seg))
                    {
                        pipelineMgr = seg.Manager;
                    }
                    if (vetoHasHit && pipelineMgr == null)
                    {
                        pipelineMgr = vetoHit.collider.GetComponentInParent<EnergyPipelineManager>();
                    }
                    if (pipelineMgr != null)
                    {
                        pipelineMgr.CycleRightClick();
                        return;
                    }

                    BaseBuilding clickedBuilding = pickedBuilding != null
                        ? pickedBuilding
                        : (vetoHasHit ? vetoHit.collider.GetComponentInParent<BaseBuilding>() : null);
                    if (clickedBuilding != null
                        && clickedBuilding.Owner == Owner.Player1)
                    {
                        // Select the building so Delete still works, then open context menu.
                        if (!selectedUnits.Contains(clickedBuilding))
                        {
                            DeselectAllUnits();
                            clickedBuilding.Select();
                        }
                        BuildingContextMenuUI.Instance?.Show(
                            clickedBuilding, Mouse.current.position.ReadValue());
                        return;
                    }

                    if (vetoHasHit && vetoHit.collider.TryGetComponent<GameDevTV.RTS.Environment.ExplorableNode>(out var explorableNode))
                    {
                        explorableNode.TryExplore();
                        return;
                    }
                }
            }

            if (selectedUnits.Count == 0) { return; }
            if (!Mouse.current.rightButton.wasReleasedThisFrame) { return; }

            Ray cameraRay = playerCamera.ScreenPointToRay(Mouse.current.position.ReadValue());

            // Prefer configured masks, but fall back to any collider (PlanetManager is often not on floorLayers).
            if (!Physics.Raycast(cameraRay, out RaycastHit hit, float.MaxValue, interactableLayers | floorLayers)
                && !Physics.Raycast(cameraRay, out hit, float.MaxValue))
            {
                Debug.LogWarning("[PlayerInput] Right-click move raycast missed everything.");
                return;
            }

            Debug.Log($"[PlayerInput] Right-click hit {hit.collider?.name} at {hit.point} with {selectedUnits.Count} selected.");

            List<AbstractUnit> abstractUnits = new(selectedUnits.Count);
            foreach (ISelectable selectable in selectedUnits)
            {
                if (selectable is AbstractUnit unit)
                {
                    abstractUnits.Add(unit);
                }
            }

            if (abstractUnits.Count == 0)
            {
                Debug.LogWarning("[PlayerInput] Right-click had selection but no AbstractUnit targets.");
                return;
            }

            for (int i = 0; i < abstractUnits.Count; i++)
            {
                CommandContext context = new(abstractUnits[i], hit, i, MouseButton.Right);
                bool handled = false;

                foreach (ICommand command in GetAvailableCommands(abstractUnits[i]))
                {
                    if (command.CanHandle(context))
                    {
                        Debug.Log($"[PlayerInput] Issuing {command.GetType().Name} for {abstractUnits[i].name} -> {hit.point}");
                        command.Handle(context);
                        handled = true;
                        if (command.IsSingleUnitCommand)
                        {
                            return;
                        }
                        break;
                    }
                }

                if (!handled)
                {
                    Debug.LogWarning($"[PlayerInput] No right-click command handled for {abstractUnits[i].name}.");
                }
            }
        }

        private List<BaseCommand> GetAvailableCommands(AbstractUnit unit)
        {
            OverrideCommandsCommand[] overrideCommandsCommands = unit.AvailableCommands
                .Where(command => command is OverrideCommandsCommand)
                .Cast<OverrideCommandsCommand>()
                .ToArray();

            List<BaseCommand> allAvailableCommands = new();
            foreach(OverrideCommandsCommand overrideCommand in overrideCommandsCommands)
            {
                allAvailableCommands.AddRange(overrideCommand.Commands
                    .Where(command => command is not OverrideCommandsCommand)
                );
            }

            allAvailableCommands.AddRange(unit.AvailableCommands
                .Where(command => command is not OverrideCommandsCommand)
            );

            return allAvailableCommands;
        }

        internal static bool IsMainGameStarship(BaseBuilding building)
        {
            if (!MainGameController.IsActive || building == null) return false;
            if (BuildingSiteRegistry.IsCommandPostBuilding(building.ResolvedBuildingSO)) return true;
            return building.name != null
                && building.name.IndexOf("Command Post", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static bool TryOpenMainGameStarshipMenu(BaseBuilding building, Vector2 screenPosition)
        {
            if (!IsMainGameStarship(building)) return false;
            if (BuildingContextMenuUI.Instance == null) return false;
            BuildingContextMenuUI.Instance.Show(building, screenPosition);
            return true;
        }

        bool TryOpenMainGameStarshipMenuFromCursor()
        {
            if (playerCamera == null || Mouse.current == null) return false;
            if (UiPlaythroughUtil.PointerBlocksWorldInteraction()) return false;
            Vector2 cursor = Mouse.current.position.ReadValue();
            var building = WorldPointerPicker.PickBuilding(playerCamera, cursor);
            if (building == null) return false;
            if (!selectedUnits.Contains(building))
            {
                DeselectAllUnits();
                building.Select();
            }
            return TryOpenMainGameStarshipMenu(building, Mouse.current.position.ReadValue());
        }

        bool TryOpenBuildingContextMenuFromCursor()
        {
            if (playerCamera == null || Mouse.current == null) return false;
            return TryOpenBuildingContextMenuAt(Mouse.current.position.ReadValue());
        }

        /// <summary>t111u: open the right-click building menu at a screen point, including while paused.</summary>
        public bool TryOpenBuildingContextMenuAt(Vector2 screenPosition)
        {
            if (playerCamera == null) return false;
            var building = WorldPointerPicker.PickBuilding(playerCamera, screenPosition);
            if (building == null) return false;
            if (GameDevTV.RTS.UI.Containers.BuildingContextMenuUI.Instance == null) return false;
            if (!selectedUnits.Contains(building))
            {
                DeselectAllUnits();
                building.Select();
            }
            GameDevTV.RTS.UI.Containers.BuildingContextMenuUI.Instance.Show(building, screenPosition);
            return true;
        }

        private void HandleLeftClick()
        {
            if (playerCamera == null) { return ; }


            // HGW-363: a click that drifts a few pixels uses the press point, so slight movement can't slide it off the target.
            Vector2 clickScreen = Mouse.current.position.ReadValue();
            if ((clickScreen - startingMousePosition).sqrMagnitude <= ClickSlopPx() * ClickSlopPx())
                clickScreen = startingMousePosition;
            Ray cameraRay = playerCamera.ScreenPointToRay(clickScreen);

            if (BuildingSiteSelectionController.IsSelecting)
            {
                if (Time.frameCount <= BuildingSiteSelectionController.AcceptClicksAfterFrame)
                {
                    return;
                }

                RaycastHit[] selectionHits = Physics.RaycastAll(
                    cameraRay, float.MaxValue, ~0, QueryTriggerInteraction.Collide);
                foreach (RaycastHit hit in selectionHits.OrderBy(h => h.distance))
                {
                    if (BuildingSiteSelectionController.TryHandleClick(hit))
                    {
                        return;
                    }
                }

                BuildingSiteSelectionController.NotifyMissedClick();
                return;
            }

            if (UiPlaythroughUtil.PointerBlocksWorldInteraction()) return;

            if (activeCommand == null)
            {
                // HGW-363: forgiving pick — prefers the visible building/unit under or nearest the cursor over
                // invisible Power Cable boxes and neighbour colliders in front, and catches slightly off-center clicks.
                ISelectable best = WorldPointerPicker.PickSelectable(playerCamera, clickScreen);

                if (best != null)
                {
                    if (!Keyboard.current.shiftKey.isPressed)
                    {
                        DeselectAllUnits();
                    }

                    best.Select();
                    GameDevTV.RTS.UI.MainGameCameraTeach.NoteSelect(); // first-run teaching (Brian t410u)
                    // HGW-34 (t99u): "Click the Starship" — left-click opens Enter Ship, including while paused.
                    if (best is BaseBuilding starship
                        && Mouse.current != null
                        && (Mouse.current.position.ReadValue() - startingMousePosition).sqrMagnitude <= 16f * 16f)
                    {
                        // PK 42D v4 (Brian t550u): left-click enters enterable buildings (Starship 3D cutaway or
                        // enclosed building interiors). Right-click (HandleRightClick) owns BuildingContextMenuUI;
                        // left-click must never pop open the right-click context menu.
                        if (IsMainGameStarship(starship) && GameDevTV.RTS.MainGame.MainGameOutpostHub.IsOutpost)
                        {
                            if (GameDevTV.RTS.UI.BuildingInteriorView.CanEnter(starship))
                                GameDevTV.RTS.UI.BuildingInteriorView.TryOpen(starship);
                        }
                        else if (!IsMainGameStarship(starship))
                        {
                            GameDevTV.RTS.UI.BuildingInteriorView.TryOpen(starship);
                        }
                        else
                        {
                            GameDevTV.RTS.UI.MainGameShipView3D.TryOpen();
                        }
                    }
                }
            }
            else if (activeCommand != null
                && !UiPlaythroughUtil.PointerBlocksWorldInteraction())
            {
                if (Physics.Raycast(cameraRay, out RaycastHit hitAction, float.MaxValue, interactableLayers | floorLayers))
                {
                    ActivateAction(hitAction);
                }
                // Fallback: If the user forgot to set their floorLayers mask, try to place it on literally anything
                else if (Physics.Raycast(cameraRay, out RaycastHit hitAny, float.MaxValue))
                {
                    ActivateAction(hitAny);
                }
                else if (activeCommand is BuildBuildingCommand missBbc && missBbc.HandIndex >= 0)
                {
                    ExplorationManager.NotifyPlacementFailed(
                        "Click the ground to place this tile.",
                        missBbc.Building != null
                            ? Camera.main != null
                                ? Camera.main.transform.position + Camera.main.transform.forward * 20f
                                : Vector3.zero
                            : Vector3.zero);
                }
            }
        }

        /// <summary>True when a placement runs owner-scoped (pays and records on the MainGame board) rather than per selected unit.</summary>
        public static bool UseOwnerScopedPlacement(int selectedCommandables, bool cardTilePlace, bool mainGameActive) =>
            selectedCommandables == 0 || (cardTilePlace && mainGameActive);

        private void ActivateAction(RaycastHit hit)
        {
            var prologue = MainGameController.Instance;
            if (prologue != null && prologue.Colony != null && prologue.Colony.ContractCancelled)
            {
                ExplorationManager.NotifyPlacementFailed(
                    "The corporation cancelled the contract. The mission is over.",
                    hit.point);
                return;
            }

            // MainGame boots paused (timeScale=0). Survey + MainGame hand tile places must still work.
            bool prologueHandPlace = MainGameController.IsActive
                && activeCommand is BuildBuildingCommand prologueBbc
                && prologueBbc.HandIndex >= 0;
            bool allowWhilePaused = prologueHandPlace
                                    || activeCommand is PlayCardCommand
                                    || (activeCommand != null && !activeCommand.RequiresClickToActivate
                                        && activeCommand is not BuildBuildingCommand);
            if (Time.timeScale <= 0.01f && !allowWhilePaused)
            {
                if (activeCommand is BuildBuildingCommand pausedBbc && pausedBbc.HandIndex >= 0)
                {
                    ExplorationManager.NotifyPlacementFailed(
                        "Game is paused — hit 1x (or Space) before placing tiles.",
                        hit.point);
                }
                else
                {
                    Debug.LogWarning("[PlayerInput] Command ignored — game is paused (Time.timeScale=0). Hit 1x or Space first.");
                }
                return;
            }

            // Commit the cell the ghost/footprint was showing — not a fresh noisy ray hit.
            bool cardTilePlace = activeCommand is BuildBuildingCommand placeCmd && placeCmd.HandIndex >= 0;
            if (cardTilePlace && MainGameController.IsActive && !displayedRestrictionsPass)
            {
                ExplorationManager.NotifyPlacementFailed(
                    string.IsNullOrEmpty(placementCaption) ? "Can't place here." : placementCaption,
                    hit.point);
                return;
            }
            if (cardTilePlace)
            {
                var placeBbc = (BuildBuildingCommand)activeCommand;
                Vector3 placePoint;

                // Command Posts: commit the focused sector pad (ignore start-colony tile sticky).
                if (BuildingSiteRegistry.IsCommandPostBuilding(placeBbc.Building))
                {
                    Vector3 hint = GetCameraFocusPosition();
                    if (!SectorColonization.TryResolveCommandPostTargetSector(hint, out var cpSector, out string cpFail)
                        || !SectorColonization.TryGetCommandPostFocusPosition(cpSector, out placePoint))
                    {
                        ExplorationManager.NotifyPlacementFailed(
                            cpFail ?? "Q/E to an unclaimed sector, then place the Command Post there.",
                            hint);
                        ClearGhostVisuals();
                        activeCommand = null;
                        commandTargetUnits.Clear();
                        return;
                    }
                }
                else if (tileGhostStickyCell.HasValue)
                {
                    placePoint = ColonyTileGrid.CellToWorld(tileGhostStickyCell.Value, hit.point.y);
                }
                else
                {
                    placePoint = RaycastGroundForTileGhost() ?? hit.point;
                    placePoint = ColonyTileGrid.SnapForPlacement(placePoint, Owner.Player1, out _);
                }

                UnityEngine.AI.NavMeshQueryFilter filter = new UnityEngine.AI.NavMeshQueryFilter
                {
                    agentTypeID = 0,
                    areaMask = UnityEngine.AI.NavMesh.AllAreas
                };
                if (UnityEngine.AI.NavMesh.SamplePosition(placePoint, out UnityEngine.AI.NavMeshHit navHit, 20f, filter))
                    placePoint = new Vector3(placePoint.x, navHit.position.y, placePoint.z);

                hit.point = placePoint;
            }

            ClearGhostVisuals();

            // Snap camera to the build site for building commands
            if (activeCommand is BuildBuildingCommand && hit.point != Vector3.zero)
            {
                if (cameraTarget != null)
                {
                    Vector3 targetCameraPos = hit.point;
                    targetCameraPos.y = cameraTarget.position.y;
                    cameraTarget.position = targetCameraPos;
                    hasCameraBeenFocused = true;
                }
            }

            List<AbstractCommandable> abstractCommandables = GetCommandTargets()
                .Where(unit => unit is AbstractCommandable)
                .Cast<AbstractCommandable>()
                .ToList();

            if (abstractCommandables.Count == 0 && activeCommand is MoveCommand)
            {
                Debug.LogWarning("[PlayerInput] Select a unit before issuing a move order.");
                activeCommand = null;
                commandTargetUnits.Clear();
                return;
            }

            // Colony Acts: no UCC hub. Owner-scoped commands (card place, etc.) run without a selected unit.
            // MainGame card placement always takes this path: with a unit or the Command Post selected it used to go to the
            // unit loop below, which spawned the building but never told the colony board (Brian t259u: mine cards hidden).
            if (UseOwnerScopedPlacement(abstractCommandables.Count, cardTilePlace, MainGameController.IsActive))
            {
                CommandContext ownerContext = new(Owner.Player1, null, hit);
                // Validate before committing MainGame sim occupancy (avoids stuck pads).
                if (!activeCommand.CanHandle(ownerContext))
                {
                    if (activeCommand is BuildBuildingCommand failedPlace)
                    {
                        string reason = failedPlace.ExplainCardPlacementFailure(hit.point, Owner.Player1)
                            ?? $"Can't place {failedPlace.Building?.Name ?? "this tile"} here.";
                        ExplorationManager.NotifyPlacementFailed(reason, hit.point);
                    }
                    else
                    {
                        Debug.LogWarning(
                            $"[PlayerInput] Command '{activeCommand.name}' cannot run (no unit selected / invalid target).");
                    }
                    activeCommand = null;
                    commandTargetUnits.Clear();
                    return;
                }

                // MainGame sim: pay minerals + queue build weeks before the Unity spawn.
                if (MainGameController.IsActive
                    && activeCommand is BuildBuildingCommand prologuePlace
                    && MainGameController.Instance != null)
                {
                    var colony = MainGameController.Instance.Colony;
                    if (BuildingSiteRegistry.IsMineBuilding(prologuePlace.Building))
                    {
                        if (!colony.TrySpendStock(MainGameResourceId.Minerals, MainGameData.MineMineralCost))
                        {
                            ExplorationManager.NotifyPlacementFailed(
                                $"Need {MainGameData.MineMineralCost} materials to place {prologuePlace.Building.Name} " +
                                $"(have {colony.GetStock(MainGameResourceId.Minerals)}).",
                                hit.point);
                            activeCommand = null;
                            commandTargetUnits.Clear();
                            return;
                        }
                        if (DiscoverySystem.TryGetMineResourceType(prologuePlace.Building, out string placedType)
                            && MainGameResourceIdUtil.TryParse(placedType, out var placedId))
                            colony.NotifyMineConstructionStarted(placedId);
                        // Card hazards (PK Card disasters): a mine card can bring a cave-in.
                        string mineHazard = colony.RollCardRisk(MainGameBuildingId.None, MainGameCardRarity(prologuePlace),
                            prologuePlace.Building.Name, mine: true);
                        if (!string.IsNullOrEmpty(mineHazard))
                            GameDevTV.RTS.UI.MainGameHUD.Instance?.ShowNote(new System.Collections.Generic.List<string> { mineHazard });
                    }
                    else if (MainGameCardMap.TryGetMainGameId(prologuePlace.Building, out var placeId)
                             && placeId != MainGameBuildingId.CommandPost
                             && MainGameController.Instance.TryGetTileIndex(hit.point, out int placeTile))
                    {
                        if (!colony.TryPlace(placeTile, placeId, out string prologueReason))
                        {
                            ExplorationManager.NotifyPlacementFailed(
                                string.IsNullOrEmpty(prologueReason)
                                    ? "MainGame: can't place here."
                                    : prologueReason,
                                hit.point);
                            activeCommand = null;
                            commandTargetUnits.Clear();
                            return;
                        }
                        MainGameController.Instance.RefreshHandUnlocks();
                        // Card hazards (PK Card disasters): roll this card's risk after it is placed.
                        string placeHazard = colony.RollCardRisk(placeId, MainGameCardRarity(prologuePlace), prologuePlace.Building.Name);
                        // Who started the build, or why it waits for a crew.
                        var placeNotes = new System.Collections.Generic.List<string>();
                        if (!string.IsNullOrEmpty(colony.LastPlacementNote)) placeNotes.Add(colony.LastPlacementNote);
                        if (!string.IsNullOrEmpty(placeHazard)) placeNotes.Add(placeHazard);
                        if (placeNotes.Count > 0)
                            GameDevTV.RTS.UI.MainGameHUD.Instance?.ShowNote(placeNotes);
                    }
                }

                if (activeCommand is BuildBuildingCommand) GameDevTV.RTS.UI.MainGameCameraTeach.NoteBuildPlaced(); // first-run teaching (Brian t410u)
                activeCommand.Handle(ownerContext);
                AudioManager.Instance?.PlayPlaceClickSound();

                activeCommand = null;
                commandTargetUnits.Clear();
                return;
            }

            bool handled = false;
            for (int i = 0; i < abstractCommandables.Count; i++)
            {
                CommandContext context = new(abstractCommandables[i], hit, i);
                if (activeCommand.CanHandle(context))
                {
                    activeCommand.Handle(context);
                    handled = true;
                    if (activeCommand.IsSingleUnitCommand)
                    {
                        break;
                    }
                }
            }

            if (handled && cardTilePlace)
                AudioManager.Instance.PlayPlaceClickSound();
            else if (!handled && cardTilePlace && activeCommand is BuildBuildingCommand failedCard)
            {
                Vector3 hint = hit.point;
                if (ghostInstance != null) hint = ghostInstance.transform.position;
                string reason = failedCard.ExplainCardPlacementFailure(hint, Owner.Player1)
                    ?? "Can't place this card here.";
                ExplorationManager.NotifyPlacementFailed(reason, hint);
            }


            if (activeCommand != null && !activeCommand.StaysActive)
            {
                activeCommand = null;
            }

            commandTargetUnits.Clear();
        }

        private IEnumerable<ISelectable> GetCommandTargets()
        {
            if (selectedUnits.Count > 0)
            {
                return selectedUnits;
            }

            return commandTargetUnits.Count > 0 ? commandTargetUnits : selectedUnits;
        }

        private void HandleRotation()
        {
            // Middle-mouse drag grabs the ground. Releasing a flick keeps the view coasting
            // like spinning a globe, then friction settles it.
            if (cameraTarget != null && Mouse.current != null)
            {
                float dt = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
                bool globePanAllowed = !GameDevTV.RTS.MainGame.MainGameController.IsActive
                    || !PointerOverGameplayHud();
                if (Mouse.current.middleButton.wasPressedThisFrame)
                    globeSpinVelocity = Vector3.zero;

                if (globePanAllowed && Mouse.current.middleButton.isPressed)
                {
                    Vector2 delta = Mouse.current.delta.ReadValue();
                    if (delta.sqrMagnitude > 0.0001f)
                    {
                        GameDevTV.RTS.UI.MainGameCameraTeach.NoteMiddleDrag(delta.magnitude); // first-run camera teaching (Brian t406u)
                        float panScale = MiddleMousePanScale();
                        Vector3 move = GlobePanAxes(delta, panScale);
                        ReleaseMainGameBootFraming();
                        PanCameraFocus(move);
                        Vector3 instant = move / dt;
                        const float maxSpin = 110f;
                        if (instant.sqrMagnitude > maxSpin * maxSpin)
                            instant = instant.normalized * maxSpin;
                        globeSpinVelocity = Vector3.Lerp(globeSpinVelocity, instant, 0.58f);
                    }
                    else
                    {
                        globeSpinVelocity = Vector3.Lerp(globeSpinVelocity, Vector3.zero, 0.2f);
                    }
                }
                else if (globeSpinVelocity.sqrMagnitude > 0.02f)
                {
                    PanCameraFocus(globeSpinVelocity * dt);
                    globeSpinVelocity *= Mathf.Exp(-1.55f * dt);
                }
                else
                {
                    globeSpinVelocity = Vector3.zero;
                }
            }

            if (cinemachineFollow == null) return;

            // MainGame zoom owns FollowOffset (height + tilt). Legacy page-up/down slerp was snapping Z every frame.
            if (MainGameController.IsActive || MainGameController.IsMainGamePlayScene())
                return;

            if (ShouldSetRotationStartTime())
            {
                rotationStartTime = Time.time;
            }

            float rotationTime = Mathf.Clamp01((Time.time - rotationStartTime) * cameraConfig.RotationSpeed);

            Vector3 targetFollowOffset;

            if (Keyboard.current.pageDownKey.isPressed)
            {
                targetFollowOffset = new Vector3(
                    maxRotationAmount,
                    cinemachineFollow.FollowOffset.y,
                    0
                );
            }
            else if (Keyboard.current.pageUpKey.isPressed)
            {
                targetFollowOffset = new Vector3(
                    -maxRotationAmount,
                    cinemachineFollow.FollowOffset.y,
                    0
                );
            }
            else
            {
                targetFollowOffset = new Vector3(
                    startingFollowOffset.x,
                    cinemachineFollow.FollowOffset.y,
                    startingFollowOffset.z
                );
            }

            cinemachineFollow.FollowOffset = Vector3.Slerp(
                cinemachineFollow.FollowOffset,
                targetFollowOffset,
                rotationTime
            );
        }

        /// <summary>Pixels → world units for middle-mouse grab pan; scales with zoom so tiny drags nudge the view.</summary>
        float MiddleMousePanScale()
        {
            float zoom = cinemachineFollow != null ? cinemachineFollow.FollowOffset.y : 40f;
            float maxZoomFactor = 1.15f;
            if (GameDevTV.RTS.MainGame.MainGameController.IsActive)
            {
                var planet = GameDevTV.RTS.Environment.PlanetGenerator.Instance;
                if (planet != null && planet.TryGetPatchWorldSize(out float patchW, out _)
                    && patchW > 256f)
                    maxZoomFactor = Mathf.Clamp(Mathf.Sqrt(patchW / 512f) * 2.2f, 1.15f, 5.5f);
            }

            float zoomFactor = Mathf.Clamp(zoom / 38f, 0.4f, maxZoomFactor);
            float config = Mathf.Max(0.05f, cameraConfig != null ? cameraConfig.MousePanSpeed : 5f);
            const float basePerPixel = 0.024f;
            if (GameDevTV.RTS.MainGame.MainGameController.IsActive)
                return basePerPixel * zoomFactor * 1.55f;
            return basePerPixel * zoomFactor * Mathf.Clamp(config / 5f, 0.5f, 1.25f);
        }

        /// <summary>Wrap focus on the repeating planet so fling pan does not run into void at map edges.</summary>
        Vector3 WrapCameraOnPlanet(Vector3 worldPos)
        {
            var planet = GameDevTV.RTS.Environment.PlanetGenerator.Instance;
            return planet != null ? planet.WrapWorldOnPatch(worldPos) : worldPos;
        }

        Vector3 GlobePanAxes(Vector2 delta, float panScale)
        {
            Transform basis = playerCamera != null ? playerCamera.transform : cameraTarget;
            Vector3 right = basis.right;
            right.y = 0f;
            if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
            else right.Normalize();
            Vector3 forward = basis.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            else forward.Normalize();
            // Invert so dragging feels like grabbing the ground.
            return (-right * delta.x - forward * delta.y) * panScale;
        }

        private bool ShouldSetRotationStartTime()
        {
            return Keyboard.current.pageUpKey.wasPressedThisFrame
                || Keyboard.current.pageDownKey.wasPressedThisFrame
                || Keyboard.current.pageUpKey.wasReleasedThisFrame
                || Keyboard.current.pageDownKey.wasReleasedThisFrame;
        }

        private void HandleZooming()
        {
            bool mainGameZoom = MainGameController.IsActive || MainGameController.IsMainGamePlayScene();
            if (cinemachineFollow == null && !mainGameZoom) return;

            float minZoom = MainGameController.IsActive ? MainGameMinZoomDistance() : cameraConfig.MinZoomDistance;

            // The hand owns the wheel only while it has cards past the edge. A short hand used to
            // swallow zoom (and feel like the wheel died) whenever the cursor crossed a card.
            bool uiOwnsWheel = BottomBarActionsUI.HandWantsWheel
                || ActiveObjectivesUI.IsPointerOverActsPanel
                || PointerOverScrollableUi();

            // Mouse scroll zoom (vertical only — horizontal / Shift+vertical pan in HandleMainGameScrollPan).
            // Editor: Input System scroll, positive = up = zoom in.
            // WebGL: that value stays 0. The page stores wheel deltaY (positive = down) and the old
            // wheel is read from the page instead (TTWebWheel).
            float scroll = Mouse.current != null ? Mouse.current.scroll.y.ReadValue() : 0f;
            int browserWheel = GameDevTV.RTS.Utilities.TTWebWheel.TakeNotches();
            if (browserWheel != 0) scroll = -Mathf.Sign(browserWheel);
            bool shiftScrollPan = Keyboard.current != null && Keyboard.current.shiftKey.isPressed
                && Mathf.Abs(scroll) > 0.01f;
            // 2026-12-20 (Brian t1396u): inside an enclosed building room (e.g. the Tharsis Command Center) scrolling must not
            // zoom the colony camera out of the building.
            bool insideEnclosedRoom = GameDevTV.RTS.MainGame.MainGameSpectate.IsInsideEnclosedInterior;
            if (!uiOwnsWheel && !shiftScrollPan && !insideEnclosedRoom && Mathf.Abs(scroll) > 0.01f)
            {
                // Normalize scroll to get consistent zoom speeds across all operating systems and mice
                float scrollSign = Mathf.Sign(scroll);
                
                // Invert scroll so scrolling up zooms in. A fixed step of 2.0 units per notch times ZoomSpeed
                targetZoomDistance -= scrollSign * cameraConfig.ZoomSpeed * 2.0f;
                GameDevTV.RTS.UI.MainGameCameraTeach.NoteZoomScroll(); // first-run teaching (Brian t410u)
                ReleaseMainGameBootFraming();
            }
            
            // Keyboard zoom (Page Up/Page Down) for CLI testing
            if (Keyboard.current != null && Keyboard.current.pageUpKey.isPressed)
            {
                targetZoomDistance -= cameraConfig.ZoomSpeed * Time.deltaTime * 10f;
            }
            else if (Keyboard.current != null && Keyboard.current.pageDownKey.isPressed)
            {
                targetZoomDistance += cameraConfig.ZoomSpeed * Time.deltaTime * 10f;
            }
            
            targetZoomDistance = Mathf.Clamp(targetZoomDistance, minZoom, ResolveMaxZoomDistance());

            if (mainGameZoom)
            {
                const float zoomSmooth = 10f;
                smoothedZoomDistance = Mathf.Lerp(
                    smoothedZoomDistance,
                    targetZoomDistance,
                    Time.unscaledDeltaTime * zoomSmooth);
            }
            else
            {
                smoothedZoomDistance = targetZoomDistance;
                Vector3 targetFollowOffset = new Vector3(
                    cinemachineFollow.FollowOffset.x,
                    targetZoomDistance,
                    cinemachineFollow.FollowOffset.z);
                cinemachineFollow.FollowOffset = Vector3.Lerp(
                    cinemachineFollow.FollowOffset,
                    targetFollowOffset,
                    Time.unscaledDeltaTime * 10f);
            }
        }

        private bool ShouldSetZoomStartTime()
        {
            // Now handled entirely by continuous scrolling
            return false;
        }

        private void HandlePanning()
        {
            if (MainGameController.IsActive)
            {
                if (cameraTarget == null)
                    EnsureCameraTargetExists();
                WireCinemachineTargets();
            }

            if (GetCameraFollowTransform() == null) return;

            if (GameDevTV.RTS.MainGame.MainGameController.IsActive)
            {
                HandleMainGameContinuousPan();
                return;
            }

            if (HexGridManager.Instance == null)
            {
                if (highlightTrace) Debug.LogWarning($"[HexHighlight] Keyboard update skipped: cameraTarget={cameraTarget}, grid={HexGridManager.Instance}");
                return;
            }

            InitializeCurrentHex();
            if (currentHex == null) return;

            Vector2Int direction = Vector2Int.zero;
            if (Keyboard.current.wKey.wasPressedThisFrame || Keyboard.current.upArrowKey.wasPressedThisFrame) direction = Vector2Int.up;
            else if (Keyboard.current.sKey.wasPressedThisFrame || Keyboard.current.downArrowKey.wasPressedThisFrame) direction = Vector2Int.down;
            else if (Keyboard.current.aKey.wasPressedThisFrame || Keyboard.current.leftArrowKey.wasPressedThisFrame) direction = Vector2Int.left;
            else if (Keyboard.current.dKey.wasPressedThisFrame || Keyboard.current.rightArrowKey.wasPressedThisFrame) direction = Vector2Int.right;

            if (direction == Vector2Int.zero) return;

            var destination = HexGridManager.Instance.GetNeighborInDirection(currentHex, direction);
            if (destination == null)
            {
                if (highlightTrace) Debug.Log($"[HexHighlight] No keyboard neighbor from {currentHex.HexCoordinates} in {direction}");
                return;
            }

            currentHex.SetHighlighted(false);
            currentHex = destination;
            currentHex.SetHighlighted(true);

            Vector3 destinationPosition = currentHex.WorldPosition;
            destinationPosition.y = cameraTarget.position.y;
            cameraTarget.position = WrapCameraOnPlanet(destinationPosition);
            AudioManager.Instance.PlayHexHoverSound();
            if (highlightTrace) Debug.Log($"[HexHighlight] Keyboard moved {direction}: {currentHex.HexCoordinates} at {destinationPosition}");
        }

        static readonly List<RaycastResult> wheelUiHits = new();
        static int wheelUiFrame = -1;
        static bool wheelUiOver;

        /// <summary>
        /// The mouse wheel belongs to a scrolling UI panel (the colony status panel, any ScrollRect) while the pointer is
        /// over it, so the camera must not zoom or pan (Brian t660u). One UI raycast per frame, only when the wheel moved.
        /// </summary>
        static bool PointerOverScrollableUi()
        {
            if (Mouse.current == null || EventSystem.current == null) return false;
            if (Mouse.current.scroll.ReadValue().sqrMagnitude < 0.0001f) return false;
            if (wheelUiFrame == Time.frameCount) return wheelUiOver;
            wheelUiFrame = Time.frameCount;
            wheelUiOver = false;
            var data = new PointerEventData(EventSystem.current) { position = Mouse.current.position.ReadValue() };
            wheelUiHits.Clear();
            EventSystem.current.RaycastAll(data, wheelUiHits);
            foreach (var hit in wheelUiHits)
            {
                if (hit.gameObject == null) continue;
                if (hit.gameObject.GetComponentInParent<UnityEngine.UI.ScrollRect>() != null)
                {
                    wheelUiOver = true;
                    break;
                }
            }
            wheelUiHits.Clear();
            return wheelUiOver;
        }

        static bool BriefingPointerUnderCursor() =>
            MainGameHUD.Instance != null && MainGameHUD.Instance.BriefingPointerBlocksWorldAtPointer();

        static bool PointerOverGameplayHud()
        {
            if (BottomBarActionsUI.IsPointerOverHandStrip) return true;
            // Only freeze pan while the pointer is on the briefing card — not for the whole modal.
            // (A stuck StandaloneInputModule used to make Continue unclickable and this blanket block
            // then left the camera dead too.)
            if (MainGameHUD.Instance != null && MainGameHUD.Instance.BriefingPointerBlocksWorldAtPointer())
                return true;
            if (EventSystem.current == null || Mouse.current == null) return false;
            // WebGL: IsPointerOverGameObject() stays true over empty ground, and a broad raycast
            // was still treating the view as HUD, so hold-right look never started.
#if UNITY_WEBGL && !UNITY_EDITOR
            return false;
#else
            return EventSystem.current.IsPointerOverGameObject();
#endif
        }

        /// <summary>Hold WASD / arrows — smooth pan across the full torus patch (MainGame).</summary>
        const float StrategyCameraSpeedBoost = 2f; // faster camera (Brian t392u)
        const float StrategyCameraFastBoost = 3f; // Shift held while panning with the keys

        void HandleMainGameContinuousPan()
        {
            if (GetCameraFollowTransform() == null) return;
            if (PointerOverGameplayHud()) return;

            Vector2 move = Vector2.zero;
            if (Keyboard.current != null)
                move += GetKeyboardMoveAmount();
            // MainGame: edge-pan off — EdgePanSize (550px) swallows the hand strip and feels like "mouse pans the map".
            if (move.sqrMagnitude < 0.0001f) return;

            // Faster camera (Skillendary feedback, Brian t392u 2026-12-10): keyboard pan 2x, or 3x while Shift is held.
            bool fastBoost = Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
            float scale = MiddleMousePanScale() * Time.unscaledDeltaTime * 16f * (fastBoost ? StrategyCameraFastBoost : StrategyCameraSpeedBoost);
            // Brian t389u (2026-12-10): keys move the view, not the ground. GlobePanAxes is built for the
            // middle-mouse grab (drag the ground), so W used to pull the strategy camera back; flip the keys only.
            Vector3 delta = GlobePanAxes(-move, scale);
            ReleaseMainGameBootFraming();
            PanCameraFocus(delta);
        }

        /// <summary>Trackpad horizontal scroll + Shift+vertical scroll pan (MainGame), same torus wrap as middle-mouse.</summary>
        void HandleMainGameScrollPan()
        {
            if (!GameDevTV.RTS.MainGame.MainGameController.IsActive || cameraTarget == null || Mouse.current == null)
                return;

            bool uiOwnsWheel = BottomBarActionsUI.IsPointerOverHandStrip
                || ActiveObjectivesUI.IsPointerOverActsPanel;
            if (uiOwnsWheel) return;

            Vector2 scroll = Mouse.current.scroll.ReadValue();
            int browserWheel = GameDevTV.RTS.Utilities.TTWebWheel.TakeNotches();
            if (browserWheel != 0) scroll.y = -Mathf.Sign(browserWheel);
            if (scroll.sqrMagnitude < 0.01f) return;
            if (PointerOverScrollableUi()) return;

            Vector2 pan = Vector2.zero;
            if (Mathf.Abs(scroll.x) > 0.01f)
                pan.x += scroll.x;
            if (Keyboard.current != null && Keyboard.current.shiftKey.isPressed && Mathf.Abs(scroll.y) > 0.01f)
                pan.y += scroll.y;

            if (pan.sqrMagnitude < 0.0001f) return;

            float scale = MiddleMousePanScale() * 0.42f;
            Vector3 delta = GlobePanAxes(pan, scale);
            ReleaseMainGameBootFraming();
            PanCameraFocus(delta);
        }

        private void HandleHexHover()
        {
            if (playerCamera == null || HexGridManager.Instance == null || Mouse.current == null) return;

            // While grabbing or coasting the globe, skip hover rays — pan should stay cheap.
            if (Mouse.current.middleButton.isPressed || globeSpinVelocity.sqrMagnitude > 1.5f)
            {
                if (hoveredHex != null)
                {
                    hoveredHex.SetHovered(false);
                    hoveredHex = null;
                }
                return;
            }

            // Ground pick is one Physics ray + O(1) cell lookup — skip when the mouse did not move.
            Vector2 mouseDelta = Mouse.current.delta.ReadValue();
            if (hoveredHex != null && mouseDelta.sqrMagnitude < 0.25f)
                return;

            HexGridManager.HexTile nextHoveredHex = null;
            if (TryRaycastGroundUnderCursor(out Vector3 ground))
            {
                Vector2 screen = Mouse.current.position.ReadValue();
                nextHoveredHex = HexGridManager.Instance.GetHexForHover(ground, playerCamera, screen);
            }

            if (nextHoveredHex == hoveredHex) return;

            if (highlightTrace) Debug.Log($"[HexHighlight] Hover changed: {hoveredHex?.HexCoordinates.ToString() ?? "NULL"} -> {nextHoveredHex?.HexCoordinates.ToString() ?? "NULL"}");
            hoveredHex?.SetHovered(false);
            hoveredHex = nextHoveredHex;
            hoveredHex?.SetHovered(true);
        }

        private void InitializeCurrentHex()
        {
            if (currentHex != null || cameraTarget == null || HexGridManager.Instance == null) return;

            currentHex = HexGridManager.Instance.GetHexForHover(cameraTarget.position);
            if (highlightTrace) Debug.Log($"[HexHighlight] Current tile initialized at camera {cameraTarget.position}: {currentHex?.HexCoordinates.ToString() ?? "NULL"}");
            // MainGame: hex outlines only appear under the cursor — don't pin a permanent selection ring.
            if (GameDevTV.RTS.MainGame.MainGameController.IsActive)
            {
                currentHex?.SetHighlighted(false);
                HexGridManager.Instance.RefreshAllOutlineVisibility();
                return;
            }
            currentHex?.SetHighlighted(true);
        }


        private Vector2 GetRawWasd()
        {
            Vector2 move = Vector2.zero;

            // COMMENTED OUT FOR FIXING CAMERA PAN ISSUES:
            // The Application.isFocused check was blocking keyboard input when the Unity Editor window wasn't focused
            // if (!Application.isFocused) return move;

            if (Keyboard.current.upArrowKey.isPressed || Keyboard.current.wKey.isPressed) move.y += 1f;
            if (Keyboard.current.downArrowKey.isPressed || Keyboard.current.sKey.isPressed) move.y -= 1f;
            if (Keyboard.current.leftArrowKey.isPressed || Keyboard.current.aKey.isPressed) move.x -= 1f;
            if (Keyboard.current.rightArrowKey.isPressed || Keyboard.current.dKey.isPressed) move.x += 1f;

            return move;
        }

        private Vector2 GetMouseMoveAmount()
        {
            Vector2 moveAmount = Vector2.zero;

            if (GameDevTV.RTS.MainGame.MainGameController.IsActive
                || GameDevTV.RTS.MainGame.MainGameController.IsMainGamePlayScene())
                return moveAmount;

            if (!Application.isFocused)
            {
                return moveAmount;
            }
            
            // Add debug logging for mouse edge detection
            Vector2 mousePosition = Mouse.current.position.ReadValue();
            int screenWidth = Screen.width;
            int screenHeight = Screen.height;

            if (mousePosition.x < 0f || mousePosition.x > screenWidth
                || mousePosition.y < 0f || mousePosition.y > screenHeight)
            {
                return moveAmount;
            }
            
            if (mousePosition.x <= cameraConfig.EdgePanSize)
                moveAmount.x -= cameraConfig.MousePanSpeed;
            else if (mousePosition.x >= screenWidth - cameraConfig.EdgePanSize)
                moveAmount.x += cameraConfig.MousePanSpeed;

            if (mousePosition.y >= screenHeight - cameraConfig.EdgePanSize)
                moveAmount.y += cameraConfig.MousePanSpeed;
            else if (mousePosition.y <= cameraConfig.EdgePanSize)
                moveAmount.y -= cameraConfig.MousePanSpeed;
            
            return moveAmount;
        }

        private Vector2 GetKeyboardMoveAmount()
        {
            Vector2 moveAmount = Vector2.zero;
            
            if (Keyboard.current.upArrowKey.isPressed || Keyboard.current.wKey.isPressed)
            {
                moveAmount.y += cameraConfig.KeyboardPanSpeed;
            }
            if (Keyboard.current.leftArrowKey.isPressed || Keyboard.current.aKey.isPressed)
            {
                moveAmount.x -= cameraConfig.KeyboardPanSpeed;
            }
            if (Keyboard.current.downArrowKey.isPressed || Keyboard.current.sKey.isPressed)
            {
                moveAmount.y -= cameraConfig.KeyboardPanSpeed;
            }
            if (Keyboard.current.rightArrowKey.isPressed || Keyboard.current.dKey.isPressed)
            {
                moveAmount.x += cameraConfig.KeyboardPanSpeed;
            }
            
            return moveAmount;
        }

        public void PlaytestCancelPlacement() => CancelPlacement(); // used by MainGameSpectate in player builds too
#if UNITY_EDITOR

        /// <summary>CLI playthrough: place the active card ghost at a board tile (mines need deposit pads).</summary>
        public bool EditorPlaytestPlaceAtTile(int tileIndex)
        {
            if (!PlacementGhostActive || activeCommand == null) return false;
            var ctrl = GameDevTV.RTS.MainGame.MainGameController.Instance;
            if (ctrl == null || !ctrl.TryGetCell(tileIndex, out Vector2Int cell)) return false;
            // Match human play: commit the cell the ghost shows, not a re-snap from raw world pos.
            tileGhostStickyCell = cell;
            Vector3 world = ColonyTileGrid.CellToWorldOnGround(cell);
            world = ColonyTileGrid.ApplyGroundY(world);
            // Bot does not run ghost tint each frame — refresh MainGame Preview so ActivateAction can commit.
            if (activeCommand is BuildBuildingCommand playBbc)
            {
                var colony = ctrl.Colony;
                if (BuildingSiteRegistry.IsMineBuilding(playBbc.Building))
                {
                    bool onPad = DiscoverySystem.IsOnDiscoveredMineDeposit(playBbc.Building, world);
                    bool paid = colony.GetStock(MainGameResourceId.Minerals) >= MainGameData.MineMineralCost;
                    displayedRestrictionsPass = onPad && paid;
                }
                else if (MainGameCardMap.TryGetMainGameId(playBbc.Building, out var playId)
                         && playId != MainGameBuildingId.CommandPost
                         && ctrl.TryGetTileIndex(world, out int playTile))
                {
                    displayedRestrictionsPass = colony.Preview(playTile, playId, out string reason);
                    placementCaption = displayedRestrictionsPass ? MainGameRiskCaption(playBbc) : reason;
                }
                restrictionAgreeFrames = RestrictionHysteresisFrames;
            }
            var hit = new RaycastHit
            {
                point = world,
                normal = Vector3.up,
                distance = 0f
            };
            ActivateAction(hit);
            return !PlacementGhostActive;
        }

        /// <summary>CLI playthrough: place the active card ghost at a Game-view screen point.</summary>
        public bool EditorPlaytestPlaceAtScreen(Vector2 screenBottomLeft)
        {
            if (!PlacementGhostActive || activeCommand == null || playerCamera == null) return false;
            if (TryGetPlaytestPlacementTile(out int tile) && EditorPlaytestPlaceAtTile(tile))
                return !PlacementGhostActive;
            Ray ray = playerCamera.ScreenPointToRay(new Vector3(screenBottomLeft.x, screenBottomLeft.y, 0f));
            if (Physics.Raycast(ray, out RaycastHit hit, float.MaxValue, interactableLayers | floorLayers))
            {
                ActivateAction(hit);
                return true;
            }

            if (Physics.Raycast(ray, out hit, float.MaxValue))
            {
                ActivateAction(hit);
                return true;
            }

            return false;
        }

        public static bool TryGetPlaytestPlacementTile(out int tileIndex)
        {
            tileIndex = -1;
            if (Instance?.activeCommand is not BuildBuildingCommand bbc || bbc.Building == null)
                return false;
            return CardPlayCameraGuide.TryGetMainGamePlacementTile(bbc.Building, out tileIndex);
        }
#endif
    }
}

namespace GameDevTV.RTS.Player
{
    /// <summary>
    /// HGW-363: forgiving 3D world picking. Exact rays miss slightly off-center clicks on undersized
    /// building colliders, and invisible Power Cable boxes (legacy mesh hidden, 4 m box left in place)
    /// or a neighbour's collider in front steal clicks meant for the building the player sees.
    /// Picks the clickable whose visible shape is under / nearest the cursor on screen.
    /// </summary>
    public static class WorldPointerPicker
    {
        /// <summary>Screen pixels (at 1080p) a click may land outside a clickable's visible shape and still pick it.</summary>
        public const float FallbackPixels = 14f;
        const float CableFallbackPixels = 10f;

        static readonly RaycastHit[] hitBuf = new RaycastHit[64];
        static readonly List<Candidate> candidates = new(64);
        static readonly List<BaseBuilding> buildingBuf = new(64);
        static float nextBuildingScan;
        static BaseBuilding[] buildingCache = System.Array.Empty<BaseBuilding>();

        struct Candidate
        {
            public Collider Collider;
            public Component Target;
            public float ScreenDist;
            public float CenterDist;
            public float RayDist;
            public bool Direct;
            public bool Cable;
            public int Priority; // lower wins: 0 unit, 1 building/marker, 3 invisible cable
        }

        public static bool IsInvisiblePowerCable(BaseBuilding b)
        {
            if (b == null) return false;
            string n = b.name ?? "";
            if (n.IndexOf("Power Cable", System.StringComparison.OrdinalIgnoreCase) < 0) return false;
            foreach (var r in b.GetComponentsInChildren<Renderer>(false))
            {
                if (r == null || !r.enabled) continue;
                string rn = r.gameObject.name ?? "";
                if (rn.IndexOf("Selection", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (r is ParticleSystemRenderer) continue;
                return false;
            }
            return true;
        }

        static bool Ignored(Collider c)
        {
            if (c == null) return true;
            string n = c.gameObject.name;
            if (n == "Selection Indicator" || n == "Camera Target") return true;
            if (c.gameObject.layer == 12 || c.gameObject.layer == 2) return true;
            if (c.GetComponentInParent<BuildingSiteMarker>() != null) return true;
            if (n.Contains("GhostPreview", System.StringComparison.OrdinalIgnoreCase)) return true;
            if (c.GetComponentInParent<GlobalCommander>() != null) return true;
            var b = c.GetComponentInParent<BaseBuilding>();
            if (b != null && (!b.enabled || !BuildingSiteSlot.IsValidOccupant(b))) return true;
            return false;
        }

        static Component ClickableOf(Collider c, out int priority, out bool cable)
        {
            priority = 1; cable = false;
            var unit = c.GetComponentInParent<AbstractUnit>();
            if (unit != null) { priority = 0; return unit; }
            var b = c.GetComponentInParent<BaseBuilding>();
            if (b != null)
            {
                cable = IsInvisiblePowerCable(b);
                priority = cable ? 3 : 1;
                return b;
            }
            var sel = c.GetComponentInParent<ISelectable>() as Component;
            if (sel != null) return sel;
            if (c.GetComponentInParent<GameDevTV.RTS.MainGame.MainGameIceMarkerClick>() != null) return c.GetComponentInParent<GameDevTV.RTS.MainGame.MainGameIceMarkerClick>();
            if (c.GetComponentInParent<GameDevTV.RTS.MainGame.MainGameDepositMark>() != null) return c.GetComponentInParent<GameDevTV.RTS.MainGame.MainGameDepositMark>();
            if (c.GetComponentInParent<ExplorableNode>() != null) return c.GetComponentInParent<ExplorableNode>();
            return null;
        }

        static float DpiScale => Mathf.Clamp(Screen.height / 1080f, 0.5f, 2.5f);

        /// <summary>Screen-space distance from the cursor to the target's visible shape (0 = cursor is on it).</summary>
        static float ScreenDistanceToShape(Camera cam, Component target, Collider col, Vector2 cursor)
        {
            bool any = false;
            Rect rect = default;
            var rends = target.GetComponentsInChildren<Renderer>(false);
            foreach (var r in rends)
            {
                if (r == null || !r.enabled || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                string rn = r.gameObject.name ?? "";
                if (rn.IndexOf("Selection", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (r.GetComponentInParent<Canvas>() != null) continue;
                EncapsulateBounds(cam, r.bounds, ref rect, ref any);
            }
            if (!any && col != null) EncapsulateBounds(cam, col.bounds, ref rect, ref any);
            if (!any) return float.MaxValue;
            float dx = Mathf.Max(rect.xMin - cursor.x, 0f, cursor.x - rect.xMax);
            float dy = Mathf.Max(rect.yMin - cursor.y, 0f, cursor.y - rect.yMax);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Screen distance from the cursor to the target's pivot (its tile position).</summary>
        static float PivotScreenDistance(Camera cam, Component target, Vector2 cursor)
        {
            Vector3 sp = cam.WorldToScreenPoint(target.transform.position);
            if (sp.z <= 0f) return float.MaxValue;
            return Vector2.Distance(new Vector2(sp.x, sp.y), cursor);
        }

        static float ScreenCenterDistance(Camera cam, Component target, Collider col, Vector2 cursor)
        {
            Vector3 world = col != null ? col.bounds.center : target.transform.position;
            var rends = target.GetComponentsInChildren<Renderer>(false);
            bool any = false; Bounds rb = default;
            foreach (var r in rends)
            {
                if (r == null || !r.enabled || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                string rn = r.gameObject.name ?? "";
                if (rn.IndexOf("Selection", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (r.GetComponentInParent<Canvas>() != null) continue;
                if (!any) { rb = r.bounds; any = true; } else rb.Encapsulate(r.bounds);
            }
            if (any) world = rb.center;
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z <= 0f) return float.MaxValue;
            return Vector2.Distance(new Vector2(sp.x, sp.y), cursor);
        }

        /// <summary>
        /// Screen distance from the cursor to the target's collider footprint, expanded by PickExpand so slightly
        /// off-center clicks on undersized boxes still land. Renderer bounds are not used: they include tall
        /// nameplates / FX and made the "shape" far bigger than the visible building.
        /// </summary>
        const float PickExpand = 1.35f;
        static float ScreenDistanceToColliders(Camera cam, Component target, Collider col, Vector2 cursor)
        {
            bool any = false;
            Rect rect = default;
            foreach (var c in target.GetComponentsInChildren<Collider>(false))
            {
                if (c == null || !c.enabled || c.isTrigger) continue;
                string n = c.gameObject.name ?? "";
                if (n == "Selection Indicator" || n.IndexOf("Vision", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                Bounds b = c.bounds;
                b.Expand(b.size * (PickExpand - 1f));
                EncapsulateBounds(cam, b, ref rect, ref any);
            }
            if (!any && col != null)
            {
                Bounds b = col.bounds;
                b.Expand(b.size * (PickExpand - 1f));
                EncapsulateBounds(cam, b, ref rect, ref any);
            }
            if (!any) return float.MaxValue;
            float dx = Mathf.Max(rect.xMin - cursor.x, 0f, cursor.x - rect.xMax);
            float dy = Mathf.Max(rect.yMin - cursor.y, 0f, cursor.y - rect.yMax);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        static void EncapsulateBounds(Camera cam, Bounds b, ref Rect rect, ref bool any)
        {
            Vector3 c = b.center, e = b.extents;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                Vector3 s = cam.WorldToScreenPoint(p);
                if (s.z <= 0f) continue;
                if (!any) { rect = new Rect(s.x, s.y, 0f, 0f); any = true; }
                else
                {
                    float xMin = Mathf.Min(rect.xMin, s.x), xMax = Mathf.Max(rect.xMax, s.x);
                    float yMin = Mathf.Min(rect.yMin, s.y), yMax = Mathf.Max(rect.yMax, s.y);
                    rect = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
                }
            }
        }

        static void AddCandidate(Camera cam, Vector2 cursor, Collider col, float rayDist, bool direct)
        {
            if (Ignored(col)) return;
            Component target = ClickableOf(col, out int prio, out bool cable);
            if (target == null) return;
            for (int i = 0; i < candidates.Count; i++)
                if (candidates[i].Target == target) return;
            float sd = ScreenDistanceToColliders(cam, target, col, cursor);
            candidates.Add(new Candidate { Collider = col, Target = target, ScreenDist = sd, CenterDist = PivotScreenDistance(cam, target, cursor), RayDist = rayDist, Direct = direct, Cable = cable, Priority = prio });
        }

        static void Gather(Camera cam, Vector2 cursor)
        {
            candidates.Clear();
            Ray ray = cam.ScreenPointToRay(cursor);
            int n = Physics.RaycastNonAlloc(ray, hitBuf, 5000f, ~0, QueryTriggerInteraction.Collide);
            System.Array.Sort(hitBuf, 0, n, HitComparer.Instance);
            float firstDist = n > 0 ? hitBuf[0].distance : 0f;
            for (int i = 0; i < n; i++) AddCandidate(cam, cursor, hitBuf[i].collider, hitBuf[i].distance, true);

            // Sphere cast: catches thin / small colliders the exact ray slips past.
            float depth = n > 0 ? hitBuf[n - 1].distance : 200f;
            float worldPerPixel = WorldPerPixel(cam, depth > 1f ? Mathf.Min(depth, 80f) : 30f);
            float radius = Mathf.Clamp(worldPerPixel * FallbackPixels * DpiScale, 0.15f, 2.5f);
            int m = Physics.SphereCastNonAlloc(ray, radius, hitBuf, 5000f, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < m; i++) AddCandidate(cam, cursor, hitBuf[i].collider, hitBuf[i].distance, false);

            // Screen-space fallback: visible buildings whose shape is under / near the cursor even if no
            // collider was touched (undersized colliders, e.g. Science Lab 3.3 x 2.1 x 1.7 m box).
            if (Time.unscaledTime >= nextBuildingScan || buildingCache.Length == 0)
            {
                buildingCache = Object.FindObjectsByType<BaseBuilding>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                nextBuildingScan = Time.unscaledTime + 1f;
            }
            float limit = FallbackPixels * DpiScale;
            foreach (var b in buildingCache)
            {
                if (b == null || !b.enabled || !b.gameObject.activeInHierarchy) continue;
                bool known = false;
                for (int i = 0; i < candidates.Count; i++) if (candidates[i].Target == b) { known = true; break; }
                if (known) continue;
                var col = b.GetComponentInChildren<Collider>();
                if (col == null || Ignored(col)) continue;
                if (!BuildingSiteSlot.IsValidOccupant(b)) continue;
                bool cable = IsInvisiblePowerCable(b);
                float sd = ScreenDistanceToColliders(cam, b, col, cursor);
                if (sd > (cable ? CableFallbackPixels * DpiScale : limit)) continue;
                Vector3 sp = cam.WorldToScreenPoint(b.transform.position);
                if (sp.z <= 0f) continue;
                candidates.Add(new Candidate { Collider = col, Target = b, ScreenDist = sd, CenterDist = PivotScreenDistance(cam, b, cursor), RayDist = sp.z, Direct = false, Cable = cable, Priority = cable ? 3 : 1 });
            }
        }

        sealed class HitComparer : IComparer<RaycastHit>
        {
            public static readonly HitComparer Instance = new();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }

        static float WorldPerPixel(Camera cam, float dist)
        {
            if (cam.orthographic) return cam.orthographicSize * 2f / Mathf.Max(1, Screen.height);
            return 2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
        }

        /// <summary>
        /// Best clickable under the cursor. Direct hits on a visible shape win; otherwise the nearest visible
        /// shape within the fallback radius. Invisible power-cable boxes only win when nothing visible is there.
        /// </summary>
        static bool Pick(Camera cam, Vector2 cursor, System.Func<Component, bool> accept, out Component target, out RaycastHit hit)
        {
            target = null; hit = default;
            if (cam == null) return false;
            Gather(cam, cursor);
            float limit = FallbackPixels * DpiScale;
            // Pass 1: clickables the exact ray actually hit (visible ones). Pass 2 (only if none): forgiving
            // sphere-cast / screen-space candidates near the cursor. Within a pass the pivot nearest the cursor wins.
            int best = -1;
            for (int pass = 0; pass < 2 && best < 0; pass++)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    var c = candidates[i];
                    if (accept != null && !accept(c.Target)) continue;
                    if (pass == 0 && !c.Direct) continue;
                    float lim = c.Cable ? CableFallbackPixels * DpiScale : limit;
                    bool onShape = c.ScreenDist <= lim || (c.Direct && !c.Cable);
                    if (!onShape) continue;
                    if (best < 0) { best = i; continue; }
                    var b = candidates[best];
                    if (c.Cable != b.Cable) { if (!c.Cable) best = i; continue; }
                    if (c.Priority != b.Priority && (c.Priority == 0 || b.Priority == 0)) { if (c.Priority < b.Priority) best = i; continue; }
                    // HGW-413 Pass 3: Starship click priority — the 50m Starship hull's pivot can be far from its
                    // nose/tail, so when the exact ray directly hits the Starship hull, compare by RayDist (with a
                    // slight Starship preference) instead of letting an adjacent building/pad steal the click via CenterDist.
                    if (c.Direct && b.Direct)
                    {
                        bool cShip = c.Target is BaseBuilding cb && PlayerInput.IsMainGameStarship(cb);
                        bool bShip = b.Target is BaseBuilding bb && PlayerInput.IsMainGameStarship(bb);
                        if (cShip != bShip)
                        {
                            float cEff = cShip ? c.RayDist - 1.25f : c.RayDist;
                            float bEff = bShip ? b.RayDist - 1.25f : b.RayDist;
                            if (cEff < bEff) best = i;
                            continue;
                        }
                    }
                    if (c.CenterDist < b.CenterDist - 0.5f) { best = i; continue; }
                    if (Mathf.Abs(c.CenterDist - b.CenterDist) <= 0.5f && c.RayDist < b.RayDist) best = i;
                }
            }
            if (best < 0) return false;
            target = candidates[best].Target;
            var col = candidates[best].Collider;
            Ray ray = cam.ScreenPointToRay(cursor);
            if (col != null && col.Raycast(ray, out hit, 5000f)) return true;
            hit = new RaycastHit { point = col != null ? col.bounds.center : target.transform.position, distance = candidates[best].RayDist };
            return true;
        }

        /// <summary>Selectable (building / unit) under or nearest the cursor, or null.</summary>
        public static ISelectable PickSelectable(Camera cam, Vector2 cursor)
        {
            if (!Pick(cam, cursor, t => t is ISelectable, out var target, out _)) return null;
            return target as ISelectable;
        }

        /// <summary>Player building under or nearest the cursor (right-click context menu), or null.</summary>
        public static BaseBuilding PickBuilding(Camera cam, Vector2 cursor)
        {
            if (!Pick(cam, cursor, t => t is BaseBuilding bb && bb.Owner == Owner.Player1, out var target, out _)) return null;
            return target as BaseBuilding;
        }

        /// <summary>Collider of the picked clickable, for callers that inspect the hit (pipeline segments, nodes).</summary>
        public static bool TryPickHit(Camera cam, Vector2 cursor, out RaycastHit hit)
        {
            hit = default;
            if (cam == null) return false;
            Ray ray = cam.ScreenPointToRay(cursor);
            if (Pick(cam, cursor, null, out var target, out var picked))
            {
                hit = picked;
                return true;
            }
            return Physics.Raycast(ray, out hit, 5000f, ~0, QueryTriggerInteraction.Collide);
        }
    }
}

