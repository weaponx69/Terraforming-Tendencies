using System.Collections.Generic;
using GameDevTV.RTS.UI;
using GameDevTV.RTS.Units;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using PlayerInput = GameDevTV.RTS.Player.PlayerInput;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK item 28 step (a), APPROVED 2026-12-05 (Brian t49u): ride along with a colonist (spectate).
    /// Tab enters on a colonist at this camp; Tab / Shift+Tab cycles; Esc returns to the tactical camera.
    /// The camera is a damped third-person follow of that colonist's map dot (<see cref="MainGameColonistDots"/>
    /// child "ColonistDot_{id}", whatever it renders: sphere or people model). When the dot is hidden inside a
    /// building the camera holds outside that building ("door cam"), except Starship / Command Post interiors:
    /// Tab opens the Enter Ship cutaway and highlights their bay (2026-12-07). View only: jobs, staffing and the
    /// clock rules are untouched. Number keys 1–4 set 1x / 10x / 100x / 1000x in MainGame (also outside the mode).
    /// Cheap by design: no Find or allocation per frame — the dot, its renderers and the nameplate are cached
    /// and re-resolved only on enter, cycle, a roster change, or a 0.5 s check; label text rebuilds only on change.
    /// </summary>
    [DefaultExecutionOrder(1000)] // after the dots move this frame, before PlayerInput.LateUpdate poses the camera
    public sealed class MainGameSpectate : MonoBehaviour
    {
        public static MainGameSpectate Instance { get; private set; }
        /// <summary>True while the camera rides along with a colonist.</summary>
        public static bool IsActive { get; private set; }
        /// <summary>Roster id of the colonist being followed, or -1.</summary>
        public static int ColonistId { get; private set; } = -1;
        /// <summary>Step (d): the player is walking the followed colonist (F). Time runs only while they move.</summary>
        public static bool IsControlling { get; private set; }

        /// <summary>Orbit slant range while riding along (tactical opening is far wider).</summary>
        public const float FollowZoom = 9f;
        /// <summary>Camera focus smoothing (1/s, unscaled so it settles while paused).</summary>
        const float FollowSharpness = 7f;
        /// <summary>Door cam: how far in front of the building centre the focus sits, toward the camera.</summary>
        const float DoorOffset = 2.2f;
        /// <summary>Dot lift above ground (MainGameColonistDots.DotLift).</summary>
        const float DotGroundLift = 0.45f;
        const float ValidateSeconds = 0.5f;

        /// <summary>
        /// While a building ghost is armed the camera glides out to at least this zoom (the tactical opening zoom is about 127).
        /// At <see cref="FollowZoom"/> the camera is at eye level, so a mouse near the horizon aims the ghost kilometres away.
        /// </summary>
        public const float PlacementMinZoom = 110f;

        /// <summary>Zoom to frame a building ghost from: the player's own tactical zoom when it is already wide enough.</summary>
        public static float PlacementZoomFor(float tacticalZoom) => Mathf.Max(tacticalZoom, PlacementMinZoom);

        /// <summary>True when the placement framing should hand the zoom back: the player has not scrolled since it set it.</summary>
        public static bool ShouldRestoreZoom(float currentTarget, float appliedTarget) => Mathf.Abs(currentTarget - appliedTarget) < 1.5f;

        /// <summary>
        /// The door cam at <see cref="FollowZoom"/> sits against the hull and shows only a wall. This zoom stands
        /// in the yard and shows the crew lift.
        /// </summary>
        public const float DoorCamMinZoom = 55f;

        /// <summary>Zoom to frame the crew-lift door from: keep a wider zoom the player already chose.</summary>
        public static float DoorCamZoomFor(float currentZoom) => Mathf.Max(currentZoom, DoorCamMinZoom);

        // Mouselook (Brian t57u): hold right mouse + move to orbit the followed colonist.
        /// <summary>Lowest camera elevation above the horizon while orbiting (never under the ground).</summary>
        public const float PitchMinDeg = 4f;
        /// <summary>Highest elevation (near top-down, never flips over the pole).</summary>
        public const float PitchMaxDeg = 80f;
        const float LookDegPerPixel = 0.15f;
        /// <summary>Item 28 (e): right-mouse movement past this (pixels) is a look-around drag, not a placement cancel.</summary>
        public const float LookDragThresholdPx = 5f;
        const float PivotLift = 1.2f;
        const float MinOrbitRadius = 1.2f;
        const float MaxOrbitRadius = 200f;
        const float GroundClearance = 0.6f;

        // Step (d) take control (Brian t59u).
        /// <summary>Walking pace while controlled (map units per real second). A calm walk, a bit quicker than the AI glide so the 45-unit leash stays playable.</summary>
        const float ControlWalkSpeed = 0.7f;
        /// <summary>A controlled colonist can wander this far (flat) from where control started.</summary>
        const float ControlRange = 45f;
        const float CpHullRadiusLocal = 0.95f;
        const float InsideProbeRadius = 0.25f;

        // Cached state (refreshed on change only).
        MainGameColony colony;
        MainGameColonist followed;
        Transform dotsRoot;
        Transform dot;
        readonly List<Renderer> dotRenderers = new(8);
        Vector3 focus;
        bool focusPlaced;
        float nextValidate;
        float savedZoom = -1f;
        Vector3 savedFocus;
        bool hasSavedFocus;

        // Placement framing (a building ghost is armed while riding along).
        bool placeFramed;
        float placeZoomBefore = -1f;
        float placeZoomApplied;

        // Door cam framing (inside the true-scale Command Post hull).
        bool doorFramed;
        float doorZoomBefore = -1f;
        float doorZoomApplied;

        bool inside;
        Vector3 insideCenter;
        Vector3 doorPoint;
        bool lookEngaged, lookDragging, cursorLocked;
        float lookDragAccum;
        bool lookPressOnUi;
        ClockGate gate;
        int controlledId = -1;
        bool ctlIndoor; // PK 42D: possessed aboard the Starship, walking the 3D deck
        bool shipLowerLatch; // followed colonist counted as on the lower deck (hysteresis on the stair)
        bool shipFramed; // PK 42D: camera raised over the open cutaway
        float shipZoomBefore = -1f;
        Vector3 ctlOrigin;
        float lookYaw, lookPitch, lookRadius, lookZoomRef;
        string insideName = "";
        static readonly Collider[] overlapHits = new Collider[16];
        Transform commandPost;

        // Nameplate.
        GameObject plateRoot;
        TextMeshProUGUI plateText;
        int shownState = -999, shownJob = -999, shownId = -999;
        bool shownInside, shownControl, shownPlacing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            IsActive = false;
            ColonistId = -1;
            Instance = null;
            IsControlling = false;
            MainGameColonistDots.ControlledId = -1;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (GameDevTV.RTS.Utilities.TTFastBoot.InBootScene) return; // web fast boot: the Boot title scene runs no game helpers (replayed when MainGame loads)
            if (Instance != null) return;
            var go = new GameObject("MainGameSpectate");
            DontDestroyOnLoad(go);
            go.AddComponent<MainGameSpectate>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ── Pure helpers (EditMode tests) ─────────────────────────────────────────────

        /// <summary>Next (dir = +1) or previous (dir = -1) roster id after <paramref name="currentId"/>, wrapping. -1 when the roster is empty.</summary>
        public static int NextColonistId(IReadOnlyList<MainGameColonist> roster, int currentId, int dir)
        {
            if (roster == null || roster.Count == 0) return -1;
            int idx = -1;
            for (int i = 0; i < roster.Count; i++)
                if (roster[i] != null && roster[i].Id == currentId) { idx = i; break; }
            if (idx < 0) return dir < 0 ? roster[roster.Count - 1].Id : roster[0].Id;
            int n = roster.Count;
            int next = ((idx + (dir < 0 ? -1 : 1)) % n + n) % n;
            return roster[next].Id;
        }

        /// <summary>Number-row speed keys: 1 = 1x (real time), 2 = 10x, 3 = 100x, 4 = 1000x. Null for any other digit.</summary>
        public static MainGameTimeLapse.Speed? SpeedForDigit(int digit) => digit switch
        {
            1 => MainGameTimeLapse.Speed.Normal,
            2 => MainGameTimeLapse.Speed.Fast,
            3 => MainGameTimeLapse.Speed.Faster,
            4 => MainGameTimeLapse.Speed.Fastest,
            _ => null
        };

        /// <summary>Apply a speed digit as a jog begin (same path as holding a HUD speed button). False if nothing changed.</summary>
        public static bool TryApplySpeedDigit(MainGameTimeLapse clock, int digit)
        {
            var speed = SpeedForDigit(digit);
            if (clock == null || speed == null || clock.RunEnded) return false;
            clock.BeginJog(speed.Value, fromPointer: false);
            return true;
        }

        /// <summary>Start riding along with roster id <paramref name="colonistId"/>.</summary>
        public static void Enter(int colonistId)
        {
            if (colonistId < 0) return;
            bool was = IsActive;
            IsActive = true;
            ColonistId = colonistId;
            if (Instance != null) Instance.OnEntered(!was);
        }

        /// <summary>Leave ride-along. <paramref name="restoreCamera"/> puts the tactical focus and zoom back.</summary>
        public static void Exit(bool restoreCamera = true)
        {
            if (!IsActive) return;
            IsActive = false;
            ColonistId = -1;
            if (Instance != null) Instance.OnExited(restoreCamera);
        }

        /// <summary>Esc while riding along (pause menu closed): leave the mode instead of opening the menu.</summary>
        public static bool ConsumeEscape()
        {
            if (!IsActive || PauseMenuUI.IsOpen) return false;
            if (IsControlling)
            {
                // First Esc lets go of the colonist; the next one leaves ride-along.
                if (Instance != null) Instance.ReleaseControl(true); else IsControlling = false;
                return true;
            }
            Exit();
            return true;
        }

        /// <summary>What the nameplate says the colonist is doing.</summary>
        public static string JobLabel(MainGameColony colony, MainGameColonist c)
        {
            if (c == null) return "";
            switch (c.State)
            {
                case ColonistState.Building:
                    if (colony != null && colony.IsCableCrew(c)) return "Laying cable";
                    if (colony != null)
                        foreach (var s in colony.Board.Sites)
                            if (s.Tile == c.JobTile) return "Building " + MainGameData.Get(s.Id).DisplayName;
                    return "Building";
                case ColonistState.Operating:
                    if (colony != null && c.JobTile >= 0 && c.JobTile < colony.Board.Tiles.Count)
                        return "On shift · " + MainGameData.Get(colony.Board.Tiles[c.JobTile].Building).DisplayName;
                    return "On shift";
                case ColonistState.Researching: return "Research";
                case ColonistState.SuitingUp: return "Suiting up for the Survey Team";
                case ColonistState.Surveying: return "Survey Team";
                case ColonistState.Resting: return "Resting";
                case ColonistState.Sick: return "Sick";
                default: return "Idle";
            }
        }

        public const string HintLine = "Tab next · Shift+Tab previous · F take control · click a card to build · hold right mouse to look · Esc back to map · hold Space / 1–4 to jog time";
        public const string ControlHintLine = "WASD walk · time runs only while you move · click a card to build · hold Space / 1–4 to jog time · hold right mouse to look · F / Tab / Esc let go";

        public const string PlacingHintLine = "Click a hex to build · right-click or Esc cancels · hold right mouse to look · the view is raised while you place";

        public static string NameplateText(MainGameColony colony, MainGameColonist c, bool insideBuilding, string buildingName, bool controlling = false, bool placing = false)
        {
            if (c == null) return "";
            // Brian t284u follow-up: the Command Post is drawn as the Starship, so the ride-along plate says "Starship".
            string shownBuilding = buildingName == "Command Post" && GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship
                ? "Starship" : buildingName;
            string doing = insideBuilding
                ? $"{c.FirstName} is inside the {(string.IsNullOrEmpty(shownBuilding) ? "building" : shownBuilding)}"
                    + (c.State == ColonistState.Idle ? " (waiting for work)"
                        : (c.State == ColonistState.Building || c.State == ColonistState.Operating) && MainGameWorkday.OffDuty ? " (off shift)" : "")
                : JobLabel(colony, c);
            string head = controlling ? "You control " : "Riding with ";
            return $"<b>{head}{c.Name}</b>  ·  {doing}\n<size=13><color=#9FB3C8>{(placing ? PlacingHintLine : controlling ? ControlHintLine : HintLine)}</color></size>";
        }

        // ── Runtime ───────────────────────────────────────────────────────────────────

        void Update()
        {
            if (!MainGameController.IsActive)
            {
                if (IsActive) Exit(false);
                return;
            }
            var kb = Keyboard.current;
            if (kb != null) HandleKeys(kb);
            if (!IsActive) return;

            if (MustLeave()) { Exit(restoreCamera: !CardPlacementActive()); return; }

            if (Time.unscaledTime >= nextValidate)
            {
                nextValidate = Time.unscaledTime + ValidateSeconds;
                if (!ValidateFollowed()) return;
            }
            if (dot == null && !ResolveDot()) return;
            if (IsControlling && kb != null) TickControl(kb);
            TickPlacementFraming();

            bool hidden = DotHidden();
            if (hidden != inside) SetInside(hidden);
            var shipDots = MainGameColonistDots.Instance;
            ApplyShipCutawayZoom(!inside && MainGameStarshipInterior.IsOpen && shipDots != null && shipDots.IsInShip(ColonistId));
            // PK 42D v2: following someone on the lower deck, the upper deck lifts away so the view is not a ceiling.
            Vector3 shipAt = Vector3.zero;
            bool onShip = false;
            if (MainGameStarshipInterior.IsOpen && shipDots != null) onShip = shipDots.TryShipSpot(ColonistId, out shipAt, out _);
            if (onShip) shipLowerLatch = LowerDeckLatch(shipLowerLatch, shipAt.y);
            MainGameStarshipInterior.ShowUpperDeck(!(onShip && shipLowerLatch));
            Vector3 target = inside ? doorPoint : DotGroundPoint();
            float k = focusPlaced ? 1f - Mathf.Exp(-FollowSharpness * Time.unscaledDeltaTime) : 1f;
            focus = Vector3.Lerp(focus, target, k);
            focusPlaced = true;
            PlayerInput.Instance?.SpectateSetFocus(focus);
            RefreshPlate(false);
        }

        /// <summary>
        /// Building ghost armed while riding along: raise the camera so the ground is a usable target, and hand the zoom
        /// back when placement ends (unless the player scrolled in between). One float compare per frame, no allocation.
        /// </summary>
        void TickPlacementFraming()
        {
            var pi = PlayerInput.Instance;
            if (pi == null) return;
            bool placing = PlayerInput.PlacementGhostActive;
            if (placing == placeFramed) return;
            if (placing)
            {
                placeFramed = true;
                placeZoomBefore = -1f;
                float want = PlacementZoomFor(savedZoom > 0f ? savedZoom : PlacementMinZoom);
                if (pi.MainGameTargetZoom < want - 5f)
                {
                    placeZoomBefore = pi.MainGameTargetZoom;
                    placeZoomApplied = want;
                    pi.SpectateGlideZoom(want);
                }
            }
            else
            {
                placeFramed = false;
                if (placeZoomBefore > 0f && ShouldRestoreZoom(pi.MainGameTargetZoom, placeZoomApplied))
                    pi.SpectateGlideZoom(placeZoomBefore);
                placeZoomBefore = -1f;
            }
            RefreshPlate(true);
        }

        // ── Mouselook ─────────────────────────────────────────────────────────────────

        /// <summary>Half-width (ship metres) of the dead band around the stair midpoint before the deck counts as changed.</summary>
        public const float DeckLatchHysteresis = 0.35f;

        /// <summary>Lower-deck latch with hysteresis: flips to lower only below the stair midpoint minus the band, back to upper only above it plus the band.</summary>
        public static bool LowerDeckLatch(bool wasLower, float shipY)
        {
            float mid = (StarshipInteriorDeck.LowerY + StarshipInteriorDeck.UpperY) * 0.5f;
            if (wasLower) return shipY <= mid + DeckLatchHysteresis;
            return shipY < mid - DeckLatchHysteresis;
        }

        /// <summary>
        /// Indoor F-control camera: keeps the camera on the open cutaway side of the hull. camShipZ / focusShipZ are
        /// interior-local z (ship metres); the open side is the one the cutaway faces (z * far < 0).
        /// Returns the camera z pushed out to at least <paramref name="margin"/> from the focus on the open side.
        /// </summary>
        public static float KeepCameraOnOpenSide(float camShipZ, float focusShipZ, float far, float margin)
        {
            float side = far >= 0f ? -1f : 1f; // open side sign in interior-local z
            float limit = focusShipZ + side * margin;
            return side < 0f ? Mathf.Min(camShipZ, limit) : Mathf.Max(camShipZ, limit);
        }

        /// <summary>Pitch kept between <see cref="PitchMinDeg"/> and <see cref="PitchMaxDeg"/>.</summary>
        public static float ClampPitch(float pitchDeg) => Mathf.Clamp(pitchDeg, PitchMinDeg, PitchMaxDeg);

        /// <summary>True once right-mouse movement counts as a look-around drag rather than a click-to-cancel.</summary>
        public static bool IsLookDrag(float accumPx) => accumPx >= LookDragThresholdPx;

        /// <summary>Item 28 (e): the main menu or an armed Survey Team leaves ride-along; a building card does not.</summary>
        public static bool ShouldLeaveFor(bool mainMenu, bool surveyArmed) => mainMenu || surveyArmed;

        /// <summary>Camera offset from the pivot for a yaw (around Y, 0 = +Z), elevation and radius.</summary>
        public static Vector3 OrbitOffset(float yawDeg, float pitchDeg, float radius)
        {
            float y = yawDeg * Mathf.Deg2Rad, p = pitchDeg * Mathf.Deg2Rad;
            float c = Mathf.Cos(p);
            return new Vector3(Mathf.Sin(y) * c, Mathf.Sin(p), Mathf.Cos(y) * c) * radius;
        }

        /// <summary>After PlayerInput.LateUpdate (order 0) has posed the camera, re-pose it when the player is looking around.</summary>
        void LateUpdate()
        {
            if (!IsActive || !MainGameController.IsActive) { StopLook(); return; }
            var pi = PlayerInput.Instance;
            var cam = pi != null ? pi.GameplayCamera : null;
            var mouse = Mouse.current;
            if (cam == null || mouse == null) { SetCursorLock(false); return; }

            if (lookDragging)
            {
                if (!mouse.rightButton.isPressed || LookBlocked())
                {
                    // Item 28 (e): a right-mouse tap (no drag) cancels placement; a drag keeps looking around.
                    bool tap = !lookEngaged && !IsLookDrag(lookDragAccum);
                    lookDragging = false;
                    SetCursorLock(false);
                    if (tap && !lookPressOnUi && CardPlacementActive())
                        pi.PlaytestCancelPlacement();
                }
            }
            else if (mouse.rightButton.wasPressedThisFrame && !LookBlocked())
            {
                lookPressOnUi = PointerOverUi();
                if (!lookPressOnUi)
                {
                    lookDragging = true;
                    lookDragAccum = 0f;
                }
            }
            SetCursorLock(lookDragging && lookEngaged);

            if (lookDragging)
            {
                Vector2 d = mouse.delta.ReadValue();
                lookDragAccum += d.magnitude;
                if (!lookEngaged && IsLookDrag(lookDragAccum)) EngageLook(pi, cam);
                if (lookEngaged)
                {
                    lookYaw = Mathf.Repeat(lookYaw + d.x * LookDegPerPixel, 360f);
                    lookPitch = ClampPitch(lookPitch - d.y * LookDegPerPixel);
                }
            }
            if (lookEngaged) ApplyLook(pi, cam);
            KeepIndoorCameraOnOpenSide(cam);
        }

        /// <summary>
        /// Walking aboard with the cutaway open (follow or F): if mouselook swung the camera round to the closed
        /// side of the hull, ease it back onto the open cutaway side instead of letting it look through the shell.
        /// Only acts once the camera has crossed past the followed colonist, so normal views are untouched.
        /// </summary>
        void KeepIndoorCameraOnOpenSide(Camera cam)
        {
            var inside = MainGameStarshipInterior.Current;
            var dots = MainGameColonistDots.Instance;
            if (inside == null || !MainGameStarshipInterior.IsOpen || dots == null || !dots.IsInShip(ColonistId)) { indoorCamFix = false; return; }
            Vector3 c = inside.ToShip(cam.transform.position);
            Vector3 f = inside.ToShip(PlayerInput.GetCameraFocusPosition());
            float fixedZ = KeepCameraOnOpenSide(c.z, f.z, inside.Far, 1.5f);
            if (Mathf.Approximately(fixedZ, c.z)) { indoorCamFix = false; return; }
            float k = indoorCamFix ? 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime) : 0f;
            indoorCamFix = true;
            c.z = Mathf.Lerp(c.z, fixedZ, Mathf.Max(k, 0.08f));
            Vector3 pos = inside.ToWorld(c);
            Vector3 look = PlayerInput.GetCameraFocusPosition() + Vector3.up * PivotLift - pos;
            if (look.sqrMagnitude < 0.0001f) return;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look, Vector3.up));
        }
        bool indoorCamFix;

        static bool LookBlocked()
        {
            if (PauseMenuUI.IsOpen || MainMenuUI.IsOpen) return true;
            var hud = MainGameHUD.Instance;
            return hud != null && hud.BriefingBlocksClicks;
        }

        static bool PointerOverUi()
        {
            var es = EventSystem.current;
            return es != null && es.IsPointerOverGameObject();
        }

        /// <summary>Start from the pose PlayerInput just built, so the view does not jump when the player first looks.</summary>
        void EngageLook(PlayerInput pi, Camera cam)
        {
            Vector3 pivot = PlayerInput.GetCameraFocusPosition() + Vector3.up * PivotLift;
            Vector3 v = cam.transform.position - pivot;
            float r = v.magnitude;
            if (r < MinOrbitRadius) { v = -cam.transform.forward * MinOrbitRadius; r = MinOrbitRadius; }
            lookYaw = Mathf.Repeat(Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg, 360f);
            lookPitch = ClampPitch(Mathf.Asin(Mathf.Clamp(v.y / r, -1f, 1f)) * Mathf.Rad2Deg);
            lookRadius = r;
            lookZoomRef = Mathf.Max(0.01f, pi.MainGameSlantZoom);
            lookEngaged = true;
        }

        /// <summary>Orbit radius follows the normal scroll zoom (PlayerInput clamps it to the existing limits).</summary>
        void ApplyLook(PlayerInput pi, Camera cam)
        {
            float r = Mathf.Clamp(lookRadius * pi.MainGameSlantZoom / lookZoomRef, MinOrbitRadius, MaxOrbitRadius);
            Vector3 pivot = PlayerInput.GetCameraFocusPosition() + Vector3.up * PivotLift;
            Vector3 pos = pivot + OrbitOffset(lookYaw, lookPitch, r);
            float floor = GameDevTV.RTS.Player.ColonyTileGrid.SampleGroundY(pos) + GroundClearance;
            if (pos.y < floor) pos.y = floor;
            Vector3 look = pivot - pos;
            if (look.sqrMagnitude < 0.0001f) return;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look, Vector3.up));
        }

        void SetCursorLock(bool on)
        {
            if (cursorLocked == on) return;
            cursorLocked = on;
            Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
        }

        void StopLook()
        {
            lookDragging = false;
            lookEngaged = false;
            lookDragAccum = 0f;
            SetCursorLock(false);
        }

        void OnDisable()
        {
            StopLook();
            ReleaseControl(true);
        }

        // ── Step (d): take control ────────────────────────────────────────────────────

        /// <summary>
        /// Decides the clock speed while the player walks a colonist. Moving runs the speed the player chose (1–4);
        /// standing still holds 0. Space or a shift-report pause wins until the clock is resumed. Pure, so it is tested.
        /// </summary>
        public struct ClockGate
        {
            public MainGameTimeLapse.Speed Chosen, Applied, Entry;
            public bool UserPaused, Changed;

            public void Begin(MainGameTimeLapse.Speed current)
            {
                Entry = current;
                Applied = current;
                Chosen = current != MainGameTimeLapse.Speed.Pause ? current : MainGameTimeLapse.Speed.Normal;
                UserPaused = false;
                Changed = false;
            }

            /// <summary><paramref name="current"/> is what the clock says now (someone else may have changed it).</summary>
            public MainGameTimeLapse.Speed Tick(MainGameTimeLapse.Speed current, bool moving)
            {
                if (current != Applied)
                {
                    if (current == MainGameTimeLapse.Speed.Pause)
                    {
                        if (Applied != MainGameTimeLapse.Speed.Pause) { UserPaused = true; Changed = true; }
                    }
                    else { UserPaused = false; Chosen = current; Changed = true; }
                    Applied = current;
                }
                var want = moving && !UserPaused ? Chosen : MainGameTimeLapse.Speed.Pause;
                Applied = want;
                return want;
            }

            /// <summary>Clock speed to leave behind when control ends: untouched = what it was; otherwise what the player chose.</summary>
            public MainGameTimeLapse.Speed ReleaseSpeed() =>
                !Changed ? Entry : UserPaused ? MainGameTimeLapse.Speed.Pause : Chosen;
        }

        void BeginControl()
        {
            var dots = MainGameColonistDots.Instance;
            var clock = MainGameTimeLapse.Instance;
            if (!IsActive || IsControlling || dots == null || dot == null || followed == null
                || clock == null || clock.RunEnded || SurveyArmed()) return;
            // PK 42D: someone aboard stays aboard: the cutaway opens and they walk the deck where they stand.
            bool aboard = dots.IsInShip(ColonistId) && MainGameStarshipInterior.OpenCutaway(true);
            Vector3 p = aboard || !inside ? dot.position : doorPoint;
            if (aboard) p = MainGameStarshipInterior.Current.ClampDotWorld(p, DotGroundLift);
            else p.y = GroundY(p, dot.position.y - DotGroundLift) + DotGroundLift;
            if (commandPost == null)
            {
                commandPost = GameDevTV.RTS.Units.StarshipCommandPostMesh.FindCommandPost(); // once, on a key press (t70u: by type; renamed in play)
            }
            if (!dots.BeginControl(ColonistId, p)) return;
            controlledId = ColonistId;
            ctlOrigin = p;
            ctlIndoor = aboard;
            gate.Begin(clock.CurrentSpeed);
            IsControlling = true;
            RefreshPlate(true);
        }

        void ReleaseControl(bool restoreClock)
        {
            if (!IsControlling) return;
            IsControlling = false;
            var dots = MainGameColonistDots.Instance;
            if (dots != null) dots.EndControl(controlledId); else MainGameColonistDots.ControlledId = -1;
            controlledId = -1;
            var clock = MainGameTimeLapse.Instance;
            if (restoreClock && clock != null && !clock.RunEnded && !LookBlocked())
            {
                var want = gate.ReleaseSpeed();
                if (clock.CurrentSpeed != want) clock.SetSpeed(want);
            }
            if (IsActive) RefreshPlate(true);
        }

        /// <summary>Walk the dot, then set the clock: running only while moving.</summary>
        void TickControl(Keyboard kb)
        {
            var clock = MainGameTimeLapse.Instance;
            var dots = MainGameColonistDots.Instance;
            if (clock == null || dots == null || clock.RunEnded) { ReleaseControl(true); return; }
            if (LookBlocked()) return; // pause menu, main menu or a shift report owns the clock
            bool moving = false;
            Vector2 input = ReadMove(kb);
            if (input.sqrMagnitude > 0.01f) moving = StepControlled(input, dots);
            var want = gate.Tick(clock.CurrentSpeed, moving);
            if (want != clock.CurrentSpeed) clock.SetSpeed(want);
        }

        static Vector2 ReadMove(Keyboard kb)
        {
            Vector2 m = Vector2.zero;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) m.y += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) m.y -= 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) m.x -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) m.x += 1f;
            return m;
        }

        static float GroundY(Vector3 p, float fallback)
        {
            float g = GameDevTV.RTS.Player.ColonyTileGrid.SampleGroundY(p);
            return Mathf.Abs(g - fallback) > 1.5f ? fallback : g;
        }

        bool StepControlled(Vector2 input, MainGameColonistDots dots)
        {
            var pi = PlayerInput.Instance;
            var cam = pi != null ? pi.GameplayCamera : null;
            if (cam == null) return false;
            Vector3 f = cam.transform.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 0.0001f) f = Vector3.forward; else f.Normalize();
            Vector3 r = new Vector3(f.z, 0f, -f.x);
            Vector3 dir = f * input.y + r * input.x;
            if (dir.sqrMagnitude > 1f) dir.Normalize();
            Vector3 np = dot.position + dir * (ControlWalkSpeed * Time.unscaledDeltaTime);
            var ship = MainGameStarshipInterior.Current;
            if (ctlIndoor && ship != null)
            {
                if (!MainGameStarshipInterior.IsOpen) MainGameStarshipInterior.OpenCutaway(true);
                dots.MoveControlled(controlledId, ship.ClampStepWorld(dot.position, np, DotGroundLift), true); // clamped to the deck
                return true;
            }
            Vector3 off = np - ctlOrigin;
            off.y = 0f;
            if (off.sqrMagnitude > ControlRange * ControlRange)
            {
                off = off.normalized * ControlRange;
                np = new Vector3(ctlOrigin.x + off.x, np.y, ctlOrigin.z + off.z);
            }
            np.y = GroundY(np, dot.position.y - DotGroundLift) + DotGroundLift;
            dots.MoveControlled(controlledId, np, !InsideBuildingAt(np)); // item 27: walking into a building hides them; door cam follows
            return true;
        }

        bool InsideBuildingAt(Vector3 p)
        {
            if (commandPost != null && GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship)
            {
                if (GameDevTV.RTS.Units.StarshipCommandPostMesh.InsideHull(commandPost, p, InsideProbeRadius)) return true; // t70u: the long hull
            }
            else if (commandPost != null)
            {
                float rr = CpHullRadiusLocal * Mathf.Max(0.05f, commandPost.lossyScale.x) + InsideProbeRadius;
                float dx = p.x - commandPost.position.x, dz = p.z - commandPost.position.z;
                if (dx * dx + dz * dz < rr * rr) return true;
            }
            int n = Physics.OverlapSphereNonAlloc(p, InsideProbeRadius, overlapHits, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
                if (overlapHits[i] != null && overlapHits[i].GetComponentInParent<BaseBuilding>() != null) return true;
            return false;
        }

        void HandleKeys(Keyboard kb)
        {
            bool tab = kb.tabKey.wasPressedThisFrame;
            int digit = 0;
            if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) digit = 1;
            else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) digit = 2;
            else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) digit = 3;
            else if (kb.digit4Key.wasPressedThisFrame || kb.numpad4Key.wasPressedThisFrame) digit = 4;
            bool take = kb.fKey.wasPressedThisFrame;
            if (!tab && !take && digit == 0) return;
            if (PauseMenuUI.IsOpen || MainMenuUI.IsOpen || TypingInField()) return;
            var hud = MainGameHUD.Instance;
            if (hud != null && hud.BriefingBlocksClicks) return;

            // Digits 1–4 / Space jog are owned by MainGameTimeLapse.HandleJogInput (hold-to-run).

            if (take && IsActive)
            {
                if (IsControlling) ReleaseControl(true); else BeginControl();
            }

            if (tab)
            {
                var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
                if (col == null || col.Roster.Count == 0 || SurveyArmed()) return;
                int dir = kb.shiftKey.isPressed ? -1 : 1;
                int id = IsActive ? NextColonistId(col.Roster, ColonistId, dir) : FirstOutdoorColonistId(col);
                if (IsControlling) ReleaseControl(true); // Tab lets go, then moves on to the next person
                Enter(id);
            }
        }

        static bool TypingInField()
        {
            var es = EventSystem.current;
            var sel = es != null ? es.currentSelectedGameObject : null;
            return sel != null && (sel.GetComponent<TMP_InputField>() != null || sel.GetComponent<InputField>() != null);
        }

        static bool CardPlacementActive() => PlayerInput.PlacementGhostActive || PlayerInput.PickedHandIndex >= 0;

        static bool SurveyArmed()
        {
            var scan = MainGameDroneScan.Instance;
            return scan != null && (scan.AwaitingMarkPick || scan.ScanMode);
        }

        bool MustLeave()
        {
            if (ShouldLeaveFor(MainMenuUI.IsOpen, SurveyArmed())) return true;
            var ctrl = MainGameController.Instance;
            return ctrl == null || !ReferenceEquals(ctrl.Colony, colony);
        }

        /// <summary>Prefer someone outside on a job so the first view shows a person, not a hull.</summary>
        int FirstOutdoorColonistId(MainGameColony col)
        {
            CacheDotsRoot();
            if (dotsRoot != null)
            {
                for (int i = 0; i < col.Roster.Count; i++)
                {
                    var c = col.Roster[i];
                    var t = dotsRoot.Find("ColonistDot_" + c.Id); // key press only
                    if (t != null && t.gameObject.activeInHierarchy && AnyRendererOn(t)) return c.Id;
                }
            }
            return col.Roster[0].Id;
        }

        static readonly List<Renderer> scratchRenderers = new(8);

        static bool AnyRendererOn(Transform t)
        {
            t.GetComponentsInChildren(false, scratchRenderers);
            for (int i = 0; i < scratchRenderers.Count; i++)
                if (scratchRenderers[i] != null && scratchRenderers[i].enabled) return true;
            return false;
        }

        void OnEntered(bool fresh)
        {
            if (IsControlling && controlledId != ColonistId) ReleaseControl(true);
            if (!IsControlling) ctlIndoor = false;
            var ctrl = MainGameController.Instance;
            colony = ctrl != null ? ctrl.Colony : null;
            followed = null;
            if (colony != null)
                foreach (var c in colony.Roster)
                    if (c.Id == ColonistId) { followed = c; break; }
            dot = null;
            if (inside) SetInside(false);
            inside = false;
            insideName = "";
            placeFramed = false;
            placeZoomBefore = -1f;
            doorFramed = false;
            doorZoomBefore = -1f;
            nextValidate = Time.unscaledTime + ValidateSeconds;
            var pi = PlayerInput.Instance;
            if (fresh && pi != null)
            {
                savedZoom = pi.MainGameSlantZoom;
                savedFocus = PlayerInput.GetCameraFocusPosition();
                hasSavedFocus = true;
                focus = savedFocus;
                focusPlaced = true; // glide from the tactical focus to the colonist
                pi.PlaytestSetZoomDistance(FollowZoom);
            }
            ResolveDot();
            bool shipCutaway = SyncShipCutaway(followed);
            // Ship people use the Enter Ship panel; door-cam is for Habitat / other hulls only.
            if (!shipCutaway && dot != null && DotHidden()) SetInside(true);
            ShowPlate(true);
            RefreshPlate(true);
        }

        /// <summary>
        /// Tab onto a Starship-interior colonist: open the cutaway and highlight their bay.
        /// Tab onto anyone else: close a cutaway that ride-along opened.
        /// </summary>
        bool SyncShipCutaway(MainGameColonist c)
        {
            if (colony != null && colony.TryShipInteriorBayFor(c, out int bay))
            {
                // PK 42D: the 3D living deck, cut open; the 2D bay panel stays as the fallback without a Starship.
                if (!MainGameStarshipInterior.OpenCutaway(true)) MainGameStarshipInteriorUI.OpenForSpectate(bay);
                return true;
            }
            if (MainGameStarshipInterior.IsOpen && MainGameStarshipInterior.OpenedBySpectate) MainGameStarshipInterior.CloseCutaway();
            if (MainGameStarshipInteriorUI.IsOpen && MainGameStarshipInteriorUI.OpenedFromSpectate)
                MainGameStarshipInteriorUI.Close();
            return false;
        }

        void OnExited(bool restoreCamera)
        {
            StopLook(); // the tactical camera pose is rebuilt by PlayerInput next frame
            ReleaseControl(true);
            ctlIndoor = false;
            shipFramed = false;
            MainGameStarshipInterior.ShowUpperDeck(true);
            shipZoomBefore = -1f;
            if (MainGameStarshipInterior.IsOpen && MainGameStarshipInterior.OpenedBySpectate) MainGameStarshipInterior.CloseCutaway();
            if (MainGameStarshipInteriorUI.IsOpen && MainGameStarshipInteriorUI.OpenedFromSpectate)
                MainGameStarshipInteriorUI.Close();
            var pi = PlayerInput.Instance;
            if (pi != null && savedZoom > 0f) pi.PlaytestSetZoomDistance(savedZoom);
            if (restoreCamera && pi != null && hasSavedFocus) pi.SpectateSetFocus(savedFocus);
            savedZoom = -1f;
            hasSavedFocus = false;
            followed = null;
            dot = null;
            colony = null;
            inside = false;
            focusPlaced = false;
            placeFramed = false;
            placeZoomBefore = -1f;
            doorFramed = false;
            doorZoomBefore = -1f;
            ShowPlate(false);
        }

        /// <summary>Still on the roster? If not (moved camp), ride along with the next person.</summary>
        bool ValidateFollowed()
        {
            if (colony == null) { Exit(false); return false; }
            if (followed != null && colony.Roster.Contains(followed)) return true;
            if (colony.Roster.Count == 0) { Exit(); return false; }
            Enter(NextColonistId(colony.Roster, ColonistId, 1));
            return IsActive;
        }

        void CacheDotsRoot()
        {
            if (dotsRoot != null) return;
            var dots = MainGameColonistDots.Instance;
            if (dots != null) dotsRoot = dots.transform.Find("Dots");
        }

        bool ResolveDot()
        {
            CacheDotsRoot();
            dot = dotsRoot != null ? dotsRoot.Find("ColonistDot_" + ColonistId) : null; // enter / cycle / rebuild only
            dotRenderers.Clear();
            if (dot == null) return false;
            dot.GetComponentsInChildren(true, dotRenderers);
            return true;
        }

        bool DotHidden()
        {
            if (!dot.gameObject.activeInHierarchy) return true;
            for (int i = 0; i < dotRenderers.Count; i++)
            {
                var r = dotRenderers[i];
                if (r != null && r.enabled && r.gameObject.activeInHierarchy) return false;
            }
            // A people model may swap renderers at runtime: re-read once before calling the colonist "inside".
            int before = dotRenderers.Count;
            dot.GetComponentsInChildren(true, dotRenderers);
            if (dotRenderers.Count != before)
                for (int i = 0; i < dotRenderers.Count; i++)
                    if (dotRenderers[i] != null && dotRenderers[i].enabled && dotRenderers[i].gameObject.activeInHierarchy) return false;
            return true;
        }

        Vector3 DotGroundPoint()
        {
            Vector3 p = dot.position;
            p.y -= DotGroundLift;
            return p;
        }

        void SetInside(bool now)
        {
            inside = now;
            if (!now) { insideName = ""; ApplyDoorCamZoom(false); return; }
            // One overlap query on the transition only (not per frame).
            Vector3 p = dot.position;
            insideCenter = p;
            insideName = "";
            float best = float.MaxValue;
            int n = Physics.OverlapSphereNonAlloc(p, 3.5f, overlapHits, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                var b = overlapHits[i] != null ? overlapHits[i].GetComponentInParent<BaseBuilding>() : null;
                if (b == null) continue;
                float d = (b.transform.position - p).sqrMagnitude;
                if (d >= best) continue;
                best = d;
                insideCenter = b.transform.position;
                insideName = b.BuildingSO != null ? b.BuildingSO.Name : "";
            }
            if (insideName.Length == 0)
            {
                if (commandPost == null)
                {
                    commandPost = GameDevTV.RTS.Units.StarshipCommandPostMesh.FindCommandPost(); // transition only, cached (t70u: by type)
                }
                if (commandPost != null && (commandPost.position - p).sqrMagnitude < 36f)
                {
                    insideCenter = commandPost.position;
                    insideName = "Command Post";
                }
            }
            doorPoint = DoorFocus(); // fixed for this stay, so mouselook orbits a steady door point
            ApplyDoorCamZoom(true);
        }

        Vector3 DoorFocus()
        {
            // The Starship is a true-scale hull now: "centre minus 2.2" is inside it, and the camera saw only a white wall.
            // Colonists leave by the crew lift, so the door cam waits on the ground in front of it.
            if (insideName == "Command Post" && commandPost == null)
                commandPost = GameDevTV.RTS.Units.StarshipCommandPostMesh.FindCommandPost(); // transition only, cached
            if (insideName == "Command Post" && commandPost != null && GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship)
            {
                Vector3 door = GameDevTV.RTS.Units.StarshipCommandPostMesh.DoorSpot(commandPost, 0);
                if (!float.IsNaN(door.x) && !float.IsNaN(door.z)) return door;
            }
            var cam = PlayerInput.Instance != null ? PlayerInput.Instance.GameplayCamera : null;
            Vector3 fwd = cam != null ? cam.transform.forward : Vector3.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward; else fwd.Normalize();
            Vector3 c = insideCenter;
            return c - fwd * DoorOffset;
        }

        /// <summary>
        /// Raise the camera to <see cref="DoorCamMinZoom"/> while the door cam is up, and hand the follow zoom back
        /// when the colonist leaves (unless the player scrolled, or a placement frame is in charge).
        /// </summary>
        /// <summary>PK 42D: following someone on the open deck: lift the camera over the cut so it looks into the rooms, not at the hull wall.</summary>
        void ApplyShipCutawayZoom(bool want)
        {
            var pi = PlayerInput.Instance;
            if (pi == null || want == shipFramed) return;
            shipFramed = want;
            if (want)
            {
                float z = DoorCamZoomFor(pi.MainGameTargetZoom);
                if (pi.MainGameTargetZoom < z - 1f) { shipZoomBefore = pi.MainGameTargetZoom; pi.SpectateGlideZoom(z); }
            }
            else if (shipZoomBefore > 0f)
            {
                pi.SpectateGlideZoom(shipZoomBefore);
                shipZoomBefore = -1f;
            }
        }

        void ApplyDoorCamZoom(bool want)
        {
            var pi = PlayerInput.Instance;
            if (pi == null) return;
            want = want && insideName == "Command Post" && commandPost != null && GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship;
            if (want == doorFramed) return;
            if (want)
            {
                if (placeFramed) return;
                doorFramed = true;
                float z = DoorCamZoomFor(pi.MainGameTargetZoom);
                if (pi.MainGameTargetZoom < z - 5f)
                {
                    doorZoomBefore = pi.MainGameTargetZoom;
                    doorZoomApplied = z;
                    pi.SpectateGlideZoom(z);
                }
            }
            else
            {
                doorFramed = false;
                if (!placeFramed && doorZoomBefore > 0f && ShouldRestoreZoom(pi.MainGameTargetZoom, doorZoomApplied))
                    pi.SpectateGlideZoom(doorZoomBefore);
                doorZoomBefore = -1f;
            }
        }

        // ── Nameplate ─────────────────────────────────────────────────────────────────

        void ShowPlate(bool on)
        {
            if (on) EnsurePlate();
            if (plateRoot != null && plateRoot.activeSelf != on) plateRoot.SetActive(on);
            if (!on) shownId = -999;
        }

        void RefreshPlate(bool force)
        {
            if (plateText == null || followed == null) return;
            int st = (int)followed.State, job = followed.JobTile;
            if (!force && st == shownState && job == shownJob && inside == shownInside && ColonistId == shownId && IsControlling == shownControl && placeFramed == shownPlacing) return;
            shownState = st; shownJob = job; shownInside = inside; shownId = ColonistId; shownControl = IsControlling; shownPlacing = placeFramed;
            plateText.text = NameplateText(colony, followed, inside, insideName, IsControlling, placeFramed);
        }

        void EnsurePlate()
        {
            if (plateRoot != null) return;
            plateRoot = new GameObject("SpectateNameplate", typeof(RectTransform));
            DontDestroyOnLoad(plateRoot);
            var canvas = plateRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var scaler = plateRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var panel = new GameObject("Plate", typeof(RectTransform));
            panel.transform.SetParent(plateRoot.transform, false);
            var bg = panel.AddComponent<Image>();
            bg.color = new Color(0.04f, 0.07f, 0.16f, 0.82f);
            bg.raycastTarget = false;
            var rt = bg.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -(MainGameUiLayout.BannerHeight + 14f));
            rt.sizeDelta = new Vector2(960f, 62f);

            var textGo = new GameObject("Text", typeof(RectTransform));
            textGo.transform.SetParent(panel.transform, false);
            plateText = textGo.AddComponent<TextMeshProUGUI>();
            plateText.fontSize = 20f;
            plateText.alignment = TextAlignmentOptions.Center;
            plateText.color = Color.white;
            plateText.raycastTarget = false;
            plateText.richText = true;
            var trt = plateText.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(12f, 4f);
            trt.offsetMax = new Vector2(-12f, -4f);
            plateRoot.SetActive(false);
        }
    }
}
