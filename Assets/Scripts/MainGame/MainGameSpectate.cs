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
        const float ControlWalkSpeed = 2.2f;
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
        bool ctlBuildingRoom; // HGW-186: possessed inside an open BuildingInterior3D room (Commons, Habitat, Empty)
        int ladderEnterDir;
        bool shipLowerLatch; // followed colonist counted as on the lower deck (hysteresis on the stair)
        bool shipFramed; // PK 42D: camera raised over the open cutaway
        float shipZoomBefore = -1f;
        Vector3 ctlOrigin;
        float lookYaw, lookPitch, lookRadius, lookZoomRef;
        string insideName = "";
        static readonly Collider[] overlapHits = new Collider[16];
        Transform commandPost;

        // HGW-182: Tab goes to the colonist wherever they are, including inside colony buildings.
        BaseBuilding roomBuilding;   // cutaway building ride-along opened for the followed colonist
        BaseBuilding indoorBuilding; // the building the followed colonist is inside (hidden dot), or null
        bool roomFramed;
        float roomZoomBefore = -1f;
        float roomCheckAt;
        int insideTile = -1;
        bool insideCommons;

        // HGW-183 (Brian t807u/t809u/t810u): first-person ride-along.
        /// <summary>Tab ride-along starts in first person; V or the follow-bar button switches. Kept for the session.</summary>
        public static bool FirstPersonWanted { get; private set; } = true;
        /// <summary>True while the camera is at the followed colonist's eyes.</summary>
        public static bool FirstPersonEngaged { get; private set; }
        /// <summary>HGW-189: true while the player camera is inside an enclosed 1st-person interior (Starship or building room).</summary>
        public static bool IsInsideEnclosedInterior =>
            (MainGameStarshipInterior.IsOpen && MainGameStarshipInterior.Enclosed)
            || (BuildingInteriorView.IsOpen && BuildingInteriorView.OpenEnclosed);
        const float Wpm = GameDevTV.RTS.Units.StarshipCommandPostMesh.WorldPerMeter;
        public const float FpNearClip = 0.06f, FpFov = 68f, FpPitchMin = -65f, FpPitchMax = 75f, FpDefaultPitch = -6f;
        const float FpEyeAboveHead = 0.09f * Wpm, FpEyeForward = 0.06f * Wpm, FpEyeBelowTop = 0.12f * Wpm, FpStandingEye = 1.62f * Wpm;
        const float FpEyeSharpness = 18f, FpTurnSharpness = 5f, FpDoubleTapSeconds = 0.35f;
        bool fpOn, fpEyeSet, fpBodyYawSet, fpAbsMode;
        float fpSavedNear, fpSavedFov;
        float fpYawOff, fpPitch = FpDefaultPitch, fpBodyYaw, fpAbsYaw;
        float fpLastTapAt = -10f, fpBoneRetryAt, fpCueRetryAt;
        Vector3 fpEye;
        Transform fpHead, fpBody;
        Canvas fpCue;
        readonly List<Renderer> fpHidden = new(16);
        readonly List<bool> fpHiddenWas = new(16);
        readonly List<Renderer> fpScratch = new(16);
        static readonly List<Transform> fpScratchT = new(64);
        TextMeshProUGUI fpButtonText;
        TextMeshProUGUI ctlButtonText;
        const string CtlButtonTake = "[F] Take Control";
        const string CtlButtonDrop = "[F] Let Go";

        // Nameplate.
        GameObject plateRoot;
        RectTransform platePanelRt;
        GameObject cachedTeachBar, cachedBatteryBox;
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
            FirstPersonEngaged = false;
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
            EndFirstPerson(null); // HGW-183: give the colonist's renderers and the camera back
            if (Instance == this) Instance = null;
        }

        // ── Pure helpers (EditMode tests) ─────────────────────────────────────────────

        /// <summary>Next (dir = +1) or previous (dir = -1) roster id after <paramref name="currentId"/>, wrapping. -1 when the roster is empty.</summary>
        readonly List<int> taggedCampIds = new List<int>();

        /// <summary>
        /// 2026-12-20 (Brian t1383u): Tab looks up only colonists. It cycles the colonist dots tagged "Colonist" that belong to
        /// the current camp's roster, in roster order. Falls back to the roster itself until the dots exist.
        /// </summary>
        int NextCampColonistId(MainGameColony col, int currentId, int dir)
        {
            var dots = MainGameColonistDots.Instance;
            if (dots != null) dots.GetTaggedCampColonistIds(col, taggedCampIds);
            else taggedCampIds.Clear();
            if (taggedCampIds.Count == 0)
                return NextColonistId(col.Roster, currentId, dir);
            int n = taggedCampIds.Count;
            int idx = taggedCampIds.IndexOf(currentId);
            if (idx < 0) return dir < 0 ? taggedCampIds[n - 1] : taggedCampIds[0];
            int next = ((idx + (dir < 0 ? -1 : 1)) % n + n) % n;
            return taggedCampIds[next];
        }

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
            TickControlledOutpostHub(); // walking a colonist into the built Outpost Command Center opens its enclosed room
            TickIndoorFollow(hidden); // HGW-182
            var shipDots = MainGameColonistDots.Instance;
            ApplyShipCutawayZoom(!inside && MainGameStarshipInterior.IsOpen && !MainGameStarshipInterior.Enclosed && shipDots != null && shipDots.IsInShip(ColonistId));
            // PK 42D v2: following someone on the lower deck, the upper deck lifts away so the view is not a ceiling.
            Vector3 shipAt = Vector3.zero;
            bool onShip = false;
            if (MainGameStarshipInterior.IsOpen && shipDots != null) onShip = shipDots.TryShipSpot(ColonistId, out shipAt, out _);
            if (onShip) shipLowerLatch = LowerDeckLatch(shipLowerLatch, shipAt.y);
            MainGameStarshipInterior.ShowUpperDeck(!(onShip && shipLowerLatch) || MainGameStarshipInterior.Enclosed); // HGW-183: closed for first person, the upper deck is the ceiling
            Vector3 target = inside && !RoomOpenForFollowed() ? doorPoint : DotGroundPoint();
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
            if (!IsActive || !MainGameController.IsActive) { StopLook(); EndFirstPerson(null); return; }
            var pi = PlayerInput.Instance;
            var cam = pi != null ? pi.GameplayCamera : null;
            var mouse = Mouse.current;
            if (cam == null || mouse == null) { SetCursorLock(false); EndFirstPerson(cam); return; }
            // HGW-183: first person at the colonist's eyes whenever there is a place to stand; otherwise the third-person follow below.
            if (FirstPersonWanted && FirstPersonPossible())
            {
                TickFirstPersonLook(mouse);
                ApplyFirstPerson(cam);
                return;
            }
            if (fpOn) { EndFirstPerson(cam); lookDragging = false; }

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
            KeepThirdPersonCameraInsideEnclosedShip(cam);
            KeepThirdPersonCameraInsideEnclosedBuilding(cam);
        }

        /// <summary>HGW-386: 3rd-person ride-along inside an enclosed building keeps the camera inside the room walls.</summary>
        void KeepThirdPersonCameraInsideEnclosedBuilding(Camera cam)
        {
            if (cam == null || FirstPersonEngaged || !RoomOpenForFollowed() || !BuildingInteriorView.OpenEnclosed) return;
            var interior = BuildingInterior3D.Open;
            if (interior == null) return;
            Vector3 targetW = dot != null ? dot.position : PlayerInput.GetCameraFocusPosition();
            Vector3 localDot = interior.ToLocal(targetW);
            Vector3 horiz = new Vector3(-localDot.x, 0f, -localDot.z);
            if (horiz.sqrMagnitude < 0.04f) horiz = new Vector3(0f, 0f, -1f);
            horiz.Normalize();
            Vector3 desiredLocal = localDot + horiz * 1.85f + Vector3.up * 0.95f;
            Vector3 desiredW = interior.ToWorld(desiredLocal);
            Vector3 clampedW = interior.ClampDotWorld(desiredW, 0.95f);
            Vector3 lookTarget = targetW + Vector3.up * 0.45f;
            Vector3 look = lookTarget - clampedW;
            if (look.sqrMagnitude < 0.01f)
            {
                clampedW = interior.ClampDotWorld(interior.ToWorld(Vector3.up * 1.35f), 1.25f);
                look = lookTarget - clampedW;
            }
            if (look.sqrMagnitude >= 0.0001f)
                cam.transform.SetPositionAndRotation(clampedW, Quaternion.LookRotation(look, Vector3.up));
        }

        /// <summary>HGW-329: 3rd-person ride-along aboard the now always-enclosed Starship keeps the camera inside the cabin.</summary>
        void KeepThirdPersonCameraInsideEnclosedShip(Camera cam)
        {
            var ship = MainGameStarshipInterior.Current;
            var dots = MainGameColonistDots.Instance;
            if (cam == null || ship == null || !MainGameStarshipInterior.IsOpen || !MainGameStarshipInterior.Enclosed) return;
            if (dots == null || !dots.IsInShip(ColonistId)) return;
            // Frame from behind the followed colonist along the corridor, on the same level, so the chase view shows them.
            Vector3 d = ship.ToShip(dot != null ? dot.position : PlayerInput.GetCameraFocusPosition());
            float backX = d.x - 2.6f >= -19.5f ? -2.6f : 2.6f;
            Vector3 eye = d + new Vector3(backX, 0.9f, -0.6f * ship.Far);
            Vector3 pos = ship.ClampCameraInsideWorld(ship.ToWorld(eye));
            Vector3 look = (dot != null ? dot.position : PlayerInput.GetCameraFocusPosition() + Vector3.up * DotGroundLift) + Vector3.up * 0.3f - pos;
            if (look.sqrMagnitude < 0.0001f) { cam.transform.position = pos; return; }
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look, Vector3.up));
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
            if (inside == null || !MainGameStarshipInterior.IsOpen || MainGameStarshipInterior.Enclosed || dots == null || !dots.IsInShip(ColonistId)) { indoorCamFix = false; return; }
            Vector3 c = inside.ToShip(cam.transform.position);
            Vector3 f = inside.ToShip(PlayerInput.GetCameraFocusPosition());
            float fixedZ = KeepCameraOnOpenSide(c.z, f.z, inside.Far, 1.5f);
            if (Mathf.Approximately(fixedZ, c.z)) { indoorCamFix = false; return; }
            float k = indoorCamFix ? 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime) : 0f;
            indoorCamFix = true;
            c.z = Mathf.Lerp(c.z, fixedZ, Mathf.Max(k, 0.08f));
            Vector3 pos = inside.ToWorld(c);
            Vector3 look = (dot != null ? dot.position : PlayerInput.GetCameraFocusPosition() + Vector3.up * DotGroundLift) + Vector3.up * 0.3f - pos;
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
            EndFirstPerson(null);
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

        public void ToggleControl()
        {
            if (!IsActive) return;
            if (IsControlling) ReleaseControl(true); else BeginControl();
        }

        void BeginControl()
        {
            var dots = MainGameColonistDots.Instance;
            var clock = MainGameTimeLapse.Instance;
            if (dot == null && IsActive) ResolveDot();
            if (!IsActive || IsControlling || dots == null || dot == null || followed == null
                || clock == null || clock.RunEnded || SurveyArmed()) return;
            // PK 42D: someone aboard stays aboard: the cutaway opens and they walk the deck where they stand.
            // Brian t811u: F keeps the view ride-along had: whole hull in first person, cutaway only in third person.
            if (dots.IsInShip(ColonistId) && (!MainGameStarshipInterior.IsOpen || MainGameStarshipInterior.OpenedBySpectate))
                MainGameStarshipInterior.SetEnclosed(FirstPersonWanted);
            bool aboard = dots.IsInShip(ColonistId) && MainGameStarshipInterior.OpenCutaway(true);
            // HGW-186 (Brian t816u): someone inside an open building interior stays on its floor instead of snapping outside.
            bool inRoom = !aboard && BuildingInteriorView.IsOpen && BuildingInterior3D.Open != null
                && (dots.IsInBuildingInterior(ColonistId) || RoomOpenForFollowed());
            Vector3 p = aboard || inRoom || !inside ? dot.position : doorPoint;
            // HGW-189: if taking control of a seated/lying colonist, step them onto clear floor in front of the seat.
            if ((aboard || inRoom) && dots.TryStandClearWorld(ColonistId, out Vector3 clearPos)) p = clearPos;
            if (aboard) p = MainGameStarshipInterior.Current.ClampDotWorld(p, DotGroundLift);
            else if (inRoom) p = BuildingInterior3D.Open.ClampDotWorld(p, DotGroundLift);
            else p.y = GroundY(p, dot.position.y - DotGroundLift) + DotGroundLift;
            if (commandPost == null)
            {
                commandPost = GameDevTV.RTS.Units.StarshipCommandPostMesh.FindCommandPost(); // once, on a key press (t70u: by type; renamed in play)
            }
            if (!dots.BeginControl(ColonistId, p, inRoom)) return;
            controlledId = ColonistId;
            ctlOrigin = p;
            ctlIndoor = aboard;
            ctlBuildingRoom = inRoom;
            if (inRoom && inside) { inside = false; ApplyDoorCamZoom(false); }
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
            ctlIndoor = false;
            ctlBuildingRoom = false;
            ladderEnterDir = 0;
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
            else ladderEnterDir = 0;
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
                Vector3 fromShip = ship.ToShip(dot.position - Vector3.up * DotGroundLift);
                bool wasOnLadder = StarshipInteriorDeck.OnLadder(fromShip, ship.Far);
                bool wasInHold = fromShip.y < StarshipInteriorDeck.LowerY - 0.5f;
                if (wasOnLadder)
                {
                    // HGW-191: keep climbing smoothly in the entered direction while W is held, or follow look pitch / facing.
                    float climb;
                    if (Mathf.Abs(input.y) > 0.1f)
                    {
                        if (ladderEnterDir != 0) climb = input.y * ladderEnterDir;
                        else if (FirstPersonEngaged && cam.transform.forward.y < -0.18f) climb = -input.y;
                        else if (FirstPersonEngaged && cam.transform.forward.y > 0.15f) climb = input.y;
                        else climb = Vector3.Dot(ship.Root.InverseTransformDirection(dir), Vector3.forward * ship.Far);
                    }
                    else
                    {
                        ladderEnterDir = 0;
                        climb = Vector3.Dot(ship.Root.InverseTransformDirection(dir), Vector3.forward * ship.Far);
                    }
                    float stepDist = ControlWalkSpeed * Time.unscaledDeltaTime * Mathf.Clamp(climb, -1f, 1f);
                    Vector3 toShip = new Vector3(StarshipInteriorDeck.HatchX, fromShip.y, fromShip.z + stepDist * ship.Far);
                    Vector3 nextWorld = ship.ToWorld(StarshipInteriorDeck.Clamp(fromShip, toShip, ship.Far)) + Vector3.up * DotGroundLift;
                    dots.MoveControlled(controlledId, nextWorld, true);
                    if (!StarshipInteriorDeck.OnLadder(ship.ToShip(nextWorld - Vector3.up * DotGroundLift), ship.Far))
                        ladderEnterDir = 0;
                    return true;
                }
                ladderEnterDir = 0;
                Vector3 movedWorld = ship.ClampStepWorld(dot.position, np, DotGroundLift);
                Vector3 afterShip = ship.ToShip(movedWorld - Vector3.up * DotGroundLift);
                if (StarshipInteriorDeck.OnLadder(afterShip, ship.Far))
                    ladderEnterDir = wasInHold ? 1 : -1;
                dots.MoveControlled(controlledId, movedWorld, true); // clamped to the deck
                return true;
            }
            if (ctlBuildingRoom)
            {
                var room = BuildingInterior3D.Open;
                if (room == null || !room.IsShown) { ReleaseControl(true); return false; }
                dots.MoveControlled(controlledId, room.ClampStepWorld(dot.position, np, DotGroundLift), true); // HGW-186: clamped to room floor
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
            if (InsideBuildingAt(np) && !InsideBuildingAt(dot.position))
            {
                // Slide along building exterior instead of hiding the colonist and snapping the camera into the foundation.
                Vector3 tryX = new Vector3(np.x, dot.position.y, dot.position.z);
                tryX.y = GroundY(tryX, dot.position.y - DotGroundLift) + DotGroundLift;
                Vector3 tryZ = new Vector3(dot.position.x, dot.position.y, np.z);
                tryZ.y = GroundY(tryZ, dot.position.y - DotGroundLift) + DotGroundLift;
                if (!InsideBuildingAt(tryX)) np = tryX;
                else if (!InsideBuildingAt(tryZ)) np = tryZ;
                else np = dot.position;
            }
            dots.MoveControlled(controlledId, np, true);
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
            bool view = kb.vKey.wasPressedThisFrame; // HGW-183: first / third person
            if (!tab && !take && !view && digit == 0) return;
            if (PauseMenuUI.IsOpen || MainMenuUI.IsOpen || TypingInField()) return;
            var hud = MainGameHUD.Instance;
            if (hud != null && hud.BriefingBlocksClicks) return;

            // Digits 1–4 / Space jog are owned by MainGameTimeLapse.HandleJogInput (hold-to-run).

            if (take && IsActive)
            {
                if (IsControlling) ReleaseControl(true); else BeginControl();
            }

            if (view && IsActive) ToggleFirstPerson();

            if (tab)
            {
                var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
                if (col == null || col.Roster.Count == 0 || SurveyArmed()) return;
                int dir = kb.shiftKey.isPressed ? -1 : 1;
                int id = IsActive ? NextCampColonistId(col, ColonistId, dir) : FirstOutdoorColonistId(col);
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
            // HGW-183: the last colonist gets their body back; Tab also looks straight ahead again.
            RestoreFollowedRenderers();
            fpEyeSet = false;
            fpBodyYawSet = false;
            RecenterFirstPerson();
            if (IsControlling && controlledId != ColonistId) ReleaseControl(true);
            if (!IsControlling) { ctlIndoor = false; ctlBuildingRoom = false; }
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
            roomCheckAt = 0f;
            TickIndoorFollow(!shipCutaway && dot != null && DotHidden()); // HGW-182
            // Brian 2026-12-20 (t1405u): a room the player opened by left-click keeps its EXIT box. If Tab moves to a colonist
            // who is not in that room, leave it so the box goes away with the interior.
            if (BuildingInteriorView.IsOpen && !BuildingInteriorView.OpenedBySpectate
                && !(roomBuilding != null && roomBuilding == BuildingInteriorView.OpenBuilding))
                BuildingInteriorView.Close(restoreCamera: false);
            ShowPlate(true);
            RefreshPlate(true);
        }

        /// <summary>
        /// Tab onto a Starship-interior colonist: open the cutaway and highlight their bay.
        /// Tab onto anyone else: close a cutaway that ride-along opened.
        /// </summary>
        // Fix #3: at an outpost, drop any Starship cutaway (3D or 2D) left open, e.g. carried over from Home Base.
        static void CloseStarshipViewsAtOutpost()
        {
            if (MainGameStarshipInterior.IsOpen) MainGameStarshipInterior.CloseCutaway();
            if (MainGameShipView3D.IsOpen || MainGameStarshipInteriorUI.IsOpen) MainGameStarshipInteriorUI.Close();
        }

        bool SyncShipCutaway(MainGameColonist c)
        {
            var shipDots = MainGameColonistDots.Instance;
            // Fix #3: outpost camps have no Starship. Crew resting in the outpost hub count as "ship interior" by tile, and the
            // 3D cutaway refuses to open there, which fell back to the 2D Starship cutaway. Never open it at an outpost.
            if (MainGameOutpostHub.IsOutpost)
            {
                CloseStarshipViewsAtOutpost();
                return false;
            }
            bool aboardShip = shipDots != null && shipDots.IsInShip(ColonistId); // Brian t812u: anyone drawn on the deck counts, bay or not
            if ((colony != null && colony.TryShipInteriorBayFor(c, out int bay)) || aboardShip)
            {
                int bayIndex = colony != null && colony.TryShipInteriorBayFor(c, out int bb) ? bb : 0;
                // PK 42D: the 3D living deck, cut open; the 2D bay panel stays as the fallback without a Starship.
                // HGW-183: first person goes aboard with the hull whole (no cutaway); third person keeps the cut-open deck.
                if (!MainGameStarshipInterior.IsOpen || MainGameStarshipInterior.OpenedBySpectate) MainGameStarshipInterior.SetEnclosed(FirstPersonWanted);
                if (!MainGameStarshipInterior.OpenCutaway(true)) MainGameStarshipInteriorUI.OpenForSpectate(bayIndex);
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
            EndFirstPerson(null); // HGW-183: renderers, near clip and FOV back
            ReleaseControl(true);
            ctlIndoor = false;
            ctlBuildingRoom = false;
            shipFramed = false;
            MainGameStarshipInterior.ShowUpperDeck(true);
            shipZoomBefore = -1f;
            if (MainGameStarshipInterior.IsOpen && MainGameStarshipInterior.OpenedBySpectate) MainGameStarshipInterior.CloseCutaway();
            if (MainGameStarshipInteriorUI.IsOpen && MainGameStarshipInteriorUI.OpenedFromSpectate)
                MainGameStarshipInteriorUI.Close();
            CloseRoomForFollow(false); // HGW-182
            indoorBuilding = null;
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
            Enter(NextCampColonistId(colony, ColonistId, 1));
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
            ResolveFirstPersonBones();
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

        // ── HGW-182: follow indoor colonists ──────────────────────────────────────────

        bool RoomOpenForFollowed() =>
            roomBuilding != null && BuildingInteriorView.IsOpen && BuildingInteriorView.OpenedBySpectate
            && BuildingInteriorView.OpenBuilding == roomBuilding;

        static string BuildingLabel(BaseBuilding b)
        {
            var layout = b != null ? BuildingInteriorView.LayoutFor(b) : null;
            if (layout != null) return layout.DisplayName;
            if (b == null) return "building";
            string n = b.ResolvedBuildingSO != null ? b.ResolvedBuildingSO.Name : b.name;
            return n == "Command Post" && GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship ? "Starship" : n;
        }

        /// <summary>
        /// Followed colonist hidden inside a colony building: open that building's cutaway (Habitat, Urban Green Commons) and
        /// ride along with them inside; a building without a cutaway (Greenhouse, Science Lab, ...) gets the camera framed on it
        /// and the plate names it. Leaving for outdoors or the Starship closes a cutaway ride-along opened.
        /// </summary>
        void TickIndoorFollow(bool hidden)
        {
            if (IsControlling && ctlBuildingRoom)
            {
                // HGW-186: keep the open building room while walking a colonist inside it (V still switches whole / cutaway).
                if (roomBuilding != null && RoomOpenForFollowed() && !BuildingInteriorView.OpenEnclosed)
                    BuildingInteriorView.TryOpen(roomBuilding, true, true);
                if (inside) { inside = false; ApplyDoorCamZoom(false); }
                return;
            }
            var dots = MainGameColonistDots.Instance;
            bool outpostHub = MainGameOutpostHub.IsOutpost && MainGameOutpostHub.CommandCenterBuilt;
            bool shipHere = !MainGameOutpostHub.IsOutpost && dots != null && (dots.IsInShip(ColonistId)
                || (colony != null && colony.TryShipInteriorBayFor(followed, out _)));
            // Once ride-along opened the room the colonist is drawn (not hidden) inside it, so "hidden" is not required.
            int tile = -1;
            bool commons = false;
            bool settledInside = !shipHere && dots != null && dots.TryIndoorSpot(ColonistId, colony, out tile, out commons);
            // Hub crew at an outpost may be hidden inside the hub without an indoor spot or a ship bay: if the followed
            // colonist is hidden and stands within the built Command Center footprint, open its enclosed room.
            if (!settledInside && outpostHub && hidden && dot != null && colony != null
                && MainGameOutpostHub.TryGetHubFootprint(out Vector3 hubC, out _, out float hubR))
            {
                Vector3 dd = dot.position - hubC; dd.y = 0f;
                if (dd.sqrMagnitude <= (hubR + 0.6f) * (hubR + 0.6f))
                {
                    var tiles = colony.Board.Tiles;
                    for (int ti = 0; ti < tiles.Count; ti++)
                        if (tiles[ti] != null && tiles[ti].Building == MainGameBuildingId.CommandPost) { tile = ti; settledInside = true; break; }
                }
            }
            if (!settledInside && outpostHub && colony != null && colony.TryShipInteriorBayFor(followed, out _))
            {
                // Crew resting/working in the Outpost Inflatable Command Center open its enclosed 3D interior.
                var tiles = colony.Board.Tiles;
                for (int ti = 0; ti < tiles.Count; ti++)
                {
                    if (tiles[ti] != null && tiles[ti].Building == MainGameBuildingId.CommandPost) { tile = ti; settledInside = true; break; }
                }
            }
            // 2026-12-20 (Brian t1381u): at an outpost the hub crew are put on the Starship deck (InShip) and it is closed there, so
            // the checks above can miss them. Anyone drawn aboard, or hidden on the Command Post tile, is inside the built
            // Command Center: open its enclosed room.
            if (!settledInside && outpostHub && dots != null && colony != null
                && (dots.IsInShip(ColonistId) || (hidden && IsHubTileColonist(dots))))
            {
                var hubTiles = colony.Board.Tiles;
                for (int ti = 0; ti < hubTiles.Count; ti++)
                    if (hubTiles[ti] != null && hubTiles[ti].Building == MainGameBuildingId.CommandPost) { tile = ti; settledInside = true; commons = false; break; }
            }
            if (!settledInside)
            {
                if (roomBuilding != null || indoorBuilding != null) { CloseRoomForFollow(true); indoorBuilding = null; }
                return;
            }
            if (tile == insideTile && commons == insideCommons && indoorBuilding != null
                && (roomBuilding == null || (RoomOpenForFollowed() && BuildingInteriorView.OpenEnclosed))
                && Time.unscaledTime < roomCheckAt) return;
            roomCheckAt = Time.unscaledTime + ValidateSeconds;
            insideTile = tile;
            insideCommons = commons;

            BaseBuilding b = FindBuildingForIndoor(dots, tile, commons);
            // 2026-12-20 (Brian t1381u): the Command Post tile's room is the Command Post itself. The nearest-building search
            // could land on a neighbouring Power Cable (5.7 m away at Tharsis), which has no interior, and ride-along then
            // framed the outside instead of opening the Command Center.
            if (outpostHub && !commons && colony != null && tile >= 0 && tile < colony.Board.Tiles.Count
                && colony.Board.Tiles[tile] != null && colony.Board.Tiles[tile].Building == MainGameBuildingId.CommandPost)
            {
                var cpT = GameDevTV.RTS.Units.StarshipCommandPostMesh.FindCommandPost();
                var cpB = cpT != null ? cpT.GetComponent<BaseBuilding>() : null;
                if (cpB != null && BuildingInteriorView.CanEnter(cpB)) b = cpB;
            }
            indoorBuilding = b;
            if (b != null && BuildingInteriorView.CanEnter(b))
            {
                if (roomBuilding != b || !RoomOpenForFollowed() || !BuildingInteriorView.OpenEnclosed)
                {
                    if (BuildingInteriorView.IsOpen && BuildingInteriorView.OpenBuilding != b) BuildingInteriorView.Close(restoreCamera: false);
                    var pi = PlayerInput.Instance;
                    if (pi != null && !roomFramed) { roomZoomBefore = pi.MainGameTargetZoom; roomFramed = true; }
                    roomBuilding = BuildingInteriorView.TryOpen(b, true, true) ? b : null; // Always enclosed (NO cutaways)
                }
                if (roomBuilding != null && inside) { inside = false; ApplyDoorCamZoom(false); }
                RefreshPlate(true);
                return;
            }
            CloseRoomForFollow(true);
            // No cutaway: frame the building itself (closer than the tactical view, wide enough to see the whole hull).
            var pip = PlayerInput.Instance;
            if (pip != null && !placeFramed)
            {
                if (dots.TryTileCenter(tile, out Vector3 c)) { insideCenter = c; doorPoint = DoorFocus(); }
                float z = DoorCamZoomFor(pip.MainGameTargetZoom);
                if (pip.MainGameTargetZoom < z - 5f)
                {
                    if (!roomFramed) { roomZoomBefore = pip.MainGameTargetZoom; roomFramed = true; }
                    pip.SpectateGlideZoom(z);
                }
            }
            RefreshPlate(true);
        }

        /// <summary>True when the followed colonist's dot is placed indoors on the Command Post tile.</summary>
        bool IsHubTileColonist(MainGameColonistDots dots)
        {
            if (dots == null || colony == null) return false;
            if (!dots.TryIndoorSpot(ColonistId, colony, out int t, out _)) return false;
            return t >= 0 && t < colony.Board.Tiles.Count && colony.Board.Tiles[t] != null
                && colony.Board.Tiles[t].Building == MainGameBuildingId.CommandPost;
        }

        /// <summary>Scene building on the indoor tile (or the finished Commons for a Commons day off).</summary>
        BaseBuilding FindBuildingForIndoor(MainGameColonistDots dots, int tile, bool commons)
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null || colony == null) return null;
            int want = tile;
            if (commons)
            {
                var tiles = colony.Board.Tiles;
                for (int i = 0; i < tiles.Count; i++)
                    if (tiles[i] != null && tiles[i].Building == MainGameBuildingId.Commons && !tiles[i].Broken) { want = i; break; }
            }
            if (want < 0 || want >= colony.Board.Tiles.Count) return null;
            var bt = colony.Board.Tiles[want];
            if (bt == null) return null;
            // HGW-185: mines and other site buildings may not carry a board id; still look for the building on the tile.
            if (bt.Building == MainGameBuildingId.None && !commons)
            {
                if (!dots.TryTileCenter(want, out Vector3 mc)) return null;
                BaseBuilding near = null; float nearSq = 9f;
                foreach (var nb in FindObjectsByType<BaseBuilding>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (nb == null || !BuildingInteriorView.CanEnter(nb)) continue;
                    Vector3 nd = nb.transform.position - mc;
                    float nsq = nd.x * nd.x + nd.z * nd.z;
                    if (nsq < nearSq) { nearSq = nsq; near = nb; }
                }
                return near;
            }
            if (!dots.TryTileCenter(want, out Vector3 c)) return null;
            // Brian t812u: hexes are about 4.3 m apart, so the plain nearest building could be a neighbour on the next hex
            // (a Greenhouse beside the Habitat), and ride-along then framed the outside instead of opening the room.
            // Prefer the building that matches the tile's own building.
            string wantName = MainGameData.Get(bt.Building).DisplayName;
            var wantLayout = BuildingInteriorLayouts.For(bt.Building);
            BaseBuilding bestMatch = null;
            float bestMatchSq = 36f;
            foreach (var b in FindObjectsByType<BaseBuilding>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (b == null) continue;
                var so = b.ResolvedBuildingSO;
                bool match = so != null && (string.Equals(so.Name, wantName, System.StringComparison.OrdinalIgnoreCase)
                    || (wantLayout != null && BuildingInteriorView.LayoutFor(b) == wantLayout)
                    // HGW-185: empty-room buildings whose scene name differs from the board name (e.g. Wind Turbine / Windmill).
                    || (wantLayout == null && MainGameCardMap.TryGetMainGameId(so, out var bid) && bid == bt.Building));
                if (match)
                {
                    Vector3 dm = b.transform.position - c;
                    float sqm = dm.x * dm.x + dm.z * dm.z;
                    if (sqm < bestMatchSq) { bestMatchSq = sqm; bestMatch = b; }
                }
            }
            // 2026-12-20 (Brian t1383u): the lookup follows the colonist's own indoor tile, so never fall back to the nearest
            // unrelated building (a Power Cable, ...) when no building matches that tile.
            return bestMatch;
        }

        /// <summary>
        /// A player-controlled colonist who walks into the built Outpost Command Center enters its enclosed 3D interior
        /// (instead of being hidden with the outside door camera). Walking back out past the hub edge leaves the room.
        /// </summary>
        void TickControlledOutpostHub()
        {
            if (!IsControlling || dot == null) return;
            if (!MainGameOutpostHub.IsOutpost || !MainGameOutpostHub.CommandCenterBuilt) return;
            if (!MainGameOutpostHub.TryGetHubFootprint(out Vector3 hubC, out _, out float hubR)) return;
            Vector3 dd = dot.position - hubC; dd.y = 0f;
            float dSq = dd.sqrMagnitude;
            if (ctlBuildingRoom)
            {
                var open = BuildingInterior3D.Open;
                if (open != null && open.Layout is CommandCenterInteriorLayout && dSq > (hubR + 1.2f) * (hubR + 1.2f))
                {
                    // Stepped out of the hub: leave the room and put the colonist just outside the hub edge.
                    ctlBuildingRoom = false;
                    if (BuildingInteriorView.IsOpen && BuildingInteriorView.OpenedBySpectate) BuildingInteriorView.Close(restoreCamera: false);
                    roomBuilding = null;
                    Vector3 outp = hubC + (dSq > 1e-6f ? dd.normalized : Vector3.back) * (hubR + 0.8f);
                    outp.y = GameDevTV.RTS.Player.ColonyTileGrid.SampleTerrainY(outp) + DotGroundLift;
                    MainGameColonistDots.Instance?.MoveControlled(controlledId, outp, true);
                }
                return;
            }
            if (ctlIndoor || dSq > hubR * hubR) return;
            var cp = GameDevTV.RTS.Units.StarshipCommandPostMesh.FindCommandPost();
            var hub = cp != null ? cp.GetComponent<BaseBuilding>() : null;
            if (hub == null || !BuildingInteriorView.CanEnter(hub)) return;
            if (BuildingInteriorView.IsOpen && BuildingInteriorView.OpenBuilding != hub) BuildingInteriorView.Close(restoreCamera: false);
            if (!BuildingInteriorView.TryOpen(hub, true, true)) return;
            roomBuilding = hub;
            var room = BuildingInterior3D.Open;
            if (room == null) return;
            ctlBuildingRoom = true;
            if (inside) { inside = false; ApplyDoorCamZoom(false); }
            Vector3 stand = room.ToWorld(room.Layout.ClampWalk(new Vector3(0f, room.Layout.FloorY, -1.6f)));
            MainGameColonistDots.Instance?.BeginControl(controlledId, stand + Vector3.up * DotGroundLift, true); // jumpsuit, kept in room
            MainGameColonistDots.Instance?.MoveControlled(controlledId, stand + Vector3.up * DotGroundLift, true);
        }

        void CloseRoomForFollow(bool restoreZoom)
        {
            if (roomBuilding != null && BuildingInteriorView.IsOpen && BuildingInteriorView.OpenedBySpectate)
                BuildingInteriorView.Close(restoreCamera: false);
            roomBuilding = null;
            if (roomFramed)
            {
                var pi = PlayerInput.Instance;
                if (restoreZoom && pi != null && roomZoomBefore > 0f && !placeFramed) pi.SpectateGlideZoom(roomZoomBefore);
                roomFramed = false;
                roomZoomBefore = -1f;
            }
        }

        // ── Nameplate ─────────────────────────────────────────────────────────────────

        // ── HGW-183: first-person ride-along ──────────────────────────────────────────

        public const string FpButtonTo3rd = "[V] 3rd Person", FpButtonTo1st = "[V] 1st Person";

        /// <summary>V / the follow-bar button: switch first and third person while riding along (kept for the session).</summary>
        public static void ToggleFirstPerson() => SetFirstPerson(!FirstPersonWanted);

        public static void SetFirstPerson(bool on)
        {
            FirstPersonWanted = on;
            var me = Instance;
            if (me == null || !IsActive) return;
            me.RecenterFirstPerson();
            me.roomCheckAt = 0f; // a Habitat / Commons room switches whole (first person) or cut open (third person) next frame
            if (MainGameStarshipInterior.IsOpen && MainGameStarshipInterior.OpenedBySpectate) MainGameStarshipInterior.SetEnclosed(on);
            me.RefreshPlate(true);
        }

        /// <summary>Pure: first-person pitch limits (degrees, + = up).</summary>
        public static float ClampFpPitch(float pitchDeg) => Mathf.Clamp(pitchDeg, FpPitchMin, FpPitchMax);

        /// <summary>
        /// First person needs somewhere to stand: outdoors, aboard the live Starship deck, or inside a Habitat / Commons room.
        /// Inside a building with no room yet (Greenhouse, Science Lab, ...), a hull door cam, or while placing a building, it stays third person.
        /// </summary>
        bool FirstPersonPossible()
        {
            if (dot == null || followed == null || !dot.gameObject.activeInHierarchy) return false;
            if (CardPlacementActive() || placeFramed) return false;
            if (indoorBuilding != null && !RoomOpenForFollowed()) return false;
            if (inside && !RoomOpenForFollowed()) return false;
            var dots = MainGameColonistDots.Instance;
            // 2026-12-20 (Brian t1396u): at an outpost the Command Center crew count as aboard (InShip) but there is no Starship,
            // so this kept first person off and left the high third-person camera. Inside the open Command Center room, use
            // first person at eye level, like the greenhouse.
            if (dots != null && dots.IsInShip(ColonistId) && !OutpostCommandCenterRoomOpenForFollowed())
                return MainGameStarshipInterior.IsOpen; // 2D bay panel fallback; aboard crew are drawn once it is open
            // Brian t812u: inside an open room, go first person even if this colonist is not drawn there (more crew than spots).
            if (RoomOpenForFollowed()) return true;
            return !DotHidden();
        }

        /// <summary>True while ride-along has the outpost Command Center's enclosed room open for the followed colonist.</summary>
        bool OutpostCommandCenterRoomOpenForFollowed()
        {
            if (!RoomOpenForFollowed() || !BuildingInteriorView.OpenEnclosed) return false;
            var room = BuildingInterior3D.Open;
            return room != null && room.Layout is CommandCenterInteriorLayout && MainGameOutpostHub.IsOutpost;
        }

        /// <summary>HGW-390: first person outdoors (not aboard the Starship, not inside an opened room).</summary>
        bool OutdoorFirstPerson()
        {
            if (inside || indoorBuilding != null || RoomOpenForFollowed()) return false;
            if (MainGameStarshipInterior.IsOpen) return false;
            var dots = MainGameColonistDots.Instance;
            if (dots != null && dots.IsInShip(ColonistId)) return false;
            return true;
        }

        const float OutdoorEyeClearance = 0.6f; // world units (~1.5 m) outside a building footprint

        static bool OutdoorObstacle(Renderer r)
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return false;
            if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) return false;
            if (r.GetComponentInParent<Canvas>() != null) return false;
            if (r.transform.name == "Vision") return false;
            if (r.GetComponent<TMPro.TMP_Text>() != null) return false;
            if (r.bounds.size.y < 0.35f) return false; // flat pads, berms, cables: walkable, not view blockers
            return r.GetComponentInParent<BaseBuilding>() != null
                || r.transform.root.name.Contains("Starship") || r.transform.root.name.Contains("Command Post");
        }

        /// <summary>HGW-390: move an outdoor first-person eye to the nearest spot clear of every building footprint.</summary>
        Vector3 KeepOutdoorEyeClearOfBuildings(Vector3 eye)
        {
            outdoorObstacles.Clear();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!OutdoorObstacle(r)) continue;
                Bounds b = r.bounds;
                if (eye.y > b.max.y + 0.1f) continue;
                outdoorObstacles.Add(b);
            }
            Vector3 result = eye;
            if (!OutdoorSpotClear(eye))
            {
                bool found = false;
                for (float rad = 0.2f; rad <= 6f && !found; rad += 0.2f)
                {
                    int steps = Mathf.Max(16, Mathf.CeilToInt(rad * 24f));
                    float bestScore = float.MaxValue;
                    for (int i = 0; i < steps; i++)
                    {
                        float a = i * Mathf.PI * 2f / steps;
                        Vector3 c = eye + new Vector3(Mathf.Cos(a) * rad, 0f, Mathf.Sin(a) * rad);
                        if (!OutdoorSpotClear(c)) continue;
                        // Prefer the nearest clear spot; tie-break toward open ground (more clearance around it).
                        float score = rad - 0.05f * OutdoorSurroundClearance(c);
                        if (score < bestScore) { bestScore = score; result = c; found = true; }
                    }
                }
            }
            float floor = GameDevTV.RTS.Player.ColonyTileGrid.SampleGroundY(result) + FpStandingEye * 0.8f;
            if (result.y < floor) result.y = floor;
            return result;
        }

        readonly System.Collections.Generic.List<Bounds> outdoorObstacles = new();

        bool OutdoorSpotClear(Vector3 p)
        {
            for (int i = 0; i < outdoorObstacles.Count; i++)
            {
                Bounds b = outdoorObstacles[i];
                if (p.x > b.min.x - OutdoorEyeClearance && p.x < b.max.x + OutdoorEyeClearance
                    && p.z > b.min.z - OutdoorEyeClearance && p.z < b.max.z + OutdoorEyeClearance) return false;
            }
            return true;
        }

        float OutdoorSurroundClearance(Vector3 p)
        {
            float best = 8f;
            for (int i = 0; i < outdoorObstacles.Count; i++)
            {
                Bounds b = outdoorObstacles[i];
                float dx = Mathf.Max(0f, Mathf.Max(b.min.x - p.x, p.x - b.max.x));
                float dz = Mathf.Max(0f, Mathf.Max(b.min.z - p.z, p.z - b.max.z));
                best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dz * dz));
            }
            return best;
        }

        /// <summary>HGW-390: if the current outdoor view runs straight into a building within ~4 m, turn to the clearest heading.</summary>
        float OutdoorClearYaw(Vector3 eye, float yaw)
        {
            float current = OutdoorViewDistance(eye, yaw);
            if (current >= 4f) return yaw;
            float bestYaw = yaw, best = current;
            for (int i = 1; i <= 16; i++)
            {
                float off = 22.5f * ((i + 1) / 2) * (i % 2 == 1 ? 1f : -1f);
                float d = OutdoorViewDistance(eye, yaw + off);
                if (d > best + 0.5f) { best = d; bestYaw = yaw + off; }
                if (best >= 12f) break;
            }
            if (!Mathf.Approximately(bestYaw, yaw))
            {
                if (fpAbsMode) fpAbsYaw = bestYaw; else fpYawOff = Mathf.DeltaAngle(fpBodyYaw, bestYaw);
            }
            return bestYaw;
        }
        bool outdoorYawPending;

        float OutdoorViewDistance(Vector3 eye, float yaw)
        {
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            float best = 30f;
            foreach (var h in Physics.RaycastAll(eye, dir, 30f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider == null) continue;
                if (h.collider.GetComponentInParent<BaseBuilding>() == null) continue;
                if (h.distance < best) best = h.distance;
            }
            return best;
        }

        /// <summary>
        /// Keep a first-person eye inside the open enclosed Command Center room: within its walls and between its floor and dome.
        /// Returns the eye unchanged for any other room.
        /// </summary>
        Vector3 KeepEyeInsideCommandCenter(Vector3 eye)
        {
            var room = BuildingInterior3D.Open;
            if (room == null || !room.IsShown || !(room.Layout is CommandCenterInteriorLayout) || !MainGameOutpostHub.IsOutpost) return eye;
            Vector3 m = room.ToLocal(eye);
            m = room.Layout.ClampWalk(m);
            float floor = room.Layout.FloorY;
            m.y = Mathf.Clamp(m.y, floor + 0.9f, floor + 2.6f);
            return room.ToWorld(m);
        }

        void RecenterFirstPerson()
        {
            fpYawOff = 0f;
            fpPitch = FpDefaultPitch;
            fpAbsYaw = fpBodyYaw;
        }

        void BeginFirstPerson(Camera cam)
        {
            fpOn = true;
            FirstPersonEngaged = true;
            fpSavedNear = cam.nearClipPlane;
            fpSavedFov = cam.fieldOfView;
            fpEyeSet = false;
            fpBodyYawSet = false;
            fpAbsMode = false;
            outdoorYawPending = true; // HGW-390: pick an unobstructed outdoor heading once on entry
            lookEngaged = false; // third-person orbit starts fresh when it comes back
        }

        /// <summary>Leave first person: colonist renderers, near clip and FOV back (PlayerInput re-poses the rig every LateUpdate).</summary>
        void EndFirstPerson(Camera cam)
        {
            RestoreFollowedRenderers();
            if (!fpOn) return;
            fpOn = false;
            FirstPersonEngaged = false;
            if (cam == null && PlayerInput.Instance != null) cam = PlayerInput.Instance.GameplayCamera;
            if (cam != null)
            {
                cam.nearClipPlane = fpSavedNear;
                cam.fieldOfView = fpSavedFov;
            }
            SetCursorLock(false);
            if (IsActive && !FirstPersonWanted && PlayerInput.Instance != null)
                PlayerInput.Instance.PlaytestSetZoomDistance(Mathf.Max(FollowZoom, 7.5f));
        }

        /// <summary>Hold right mouse to look around (clamped pitch); double right-click looks straight ahead again.</summary>
        void TickFirstPersonLook(Mouse mouse)
        {
            lookEngaged = false; // the orbit look is third person only
            if (lookDragging)
            {
                if (!mouse.rightButton.isPressed || LookBlocked())
                {
                    bool tap = !IsLookDrag(lookDragAccum) && !lookPressOnUi;
                    lookDragging = false;
                    if (tap)
                    {
                        if (Time.unscaledTime - fpLastTapAt < FpDoubleTapSeconds) { RecenterFirstPerson(); fpLastTapAt = -10f; }
                        else fpLastTapAt = Time.unscaledTime;
                    }
                }
            }
            else if (mouse.rightButton.wasPressedThisFrame && !LookBlocked())
            {
                lookPressOnUi = PointerOverUi();
                if (!lookPressOnUi) { lookDragging = true; lookDragAccum = 0f; }
            }
            if (lookDragging)
            {
                Vector2 d = mouse.delta.ReadValue();
                lookDragAccum += d.magnitude;
                if (IsLookDrag(lookDragAccum))
                {
                    float dyaw = d.x * LookDegPerPixel;
                    if (fpAbsMode) fpAbsYaw = Mathf.Repeat(fpAbsYaw + dyaw, 360f);
                    else fpYawOff = Mathf.DeltaAngle(0f, fpYawOff + dyaw);
                    fpPitch = ClampFpPitch(fpPitch + d.y * LookDegPerPixel); // Brian t811u: inverted up/down look
                }
            }
            SetCursorLock(lookDragging && IsLookDrag(lookDragAccum));
        }

        void ApplyFirstPerson(Camera cam)
        {
            if (!fpOn) BeginFirstPerson(cam);
            if (fpBody == null && Time.unscaledTime >= fpBoneRetryAt) { fpBoneRetryAt = Time.unscaledTime + ValidateSeconds; ResolveFirstPersonBones(); }
            HideFollowedRenderers();
            float dt = Time.unscaledDeltaTime;
            Vector3 eye = FirstPersonEyePoint();
            fpEye = fpEyeSet && (eye - fpEye).sqrMagnitude < 1f ? Vector3.Lerp(fpEye, eye, 1f - Mathf.Exp(-FpEyeSharpness * dt)) : eye;
            fpEyeSet = true;
            float body = FollowedFacingYaw();
            if (!float.IsNaN(body))
            {
                if (!fpBodyYawSet) { fpBodyYaw = body; fpAbsYaw = body; fpBodyYawSet = true; }
                else fpBodyYaw = Mathf.LerpAngle(fpBodyYaw, body, 1f - Mathf.Exp(-FpTurnSharpness * dt));
            }
            // Walking them (F): the view is the player's (WASD goes where you look), so it stops turning with the body.
            if (IsControlling != fpAbsMode)
            {
                if (IsControlling) fpAbsYaw = fpBodyYaw + fpYawOff;
                else fpYawOff = Mathf.DeltaAngle(fpBodyYaw, fpAbsYaw);
                fpAbsMode = IsControlling;
            }
            float yaw = fpAbsMode ? fpAbsYaw : fpBodyYaw + fpYawOff;
            fpEye = KeepEyeInsideCommandCenter(fpEye);
            // HGW-390: outdoors, keep the eye clear of building footprints / burial mounds and look into open ground.
            if (OutdoorFirstPerson())
            {
                fpEye = KeepOutdoorEyeClearOfBuildings(fpEye);
                if (outdoorYawPending) { yaw = OutdoorClearYaw(fpEye, yaw); outdoorYawPending = false; }
            }
            cam.transform.SetPositionAndRotation(fpEye, Quaternion.Euler(-fpPitch, yaw, 0f));
            cam.nearClipPlane = FpNearClip;
            cam.fieldOfView = FpFov;
        }

        /// <summary>Eye point: just above the model's head bone; otherwise near the top of what the dot draws.</summary>
        Vector3 FirstPersonEyePoint()
        {
            if (fpHead != null && fpHead.gameObject.activeInHierarchy)
            {
                Vector3 fwd = fpBody != null ? fpBody.forward : dot.forward;
                fwd.y = 0f;
                fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.zero;
                return fpHead.position + Vector3.up * FpEyeAboveHead + fwd * FpEyeForward;
            }
            bool any = false;
            Bounds bb = default;
            for (int i = 0; i < dotRenderers.Count; i++)
            {
                var r = dotRenderers[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (!any) { bb = r.bounds; any = true; } else bb.Encapsulate(r.bounds);
            }
            if (any) return new Vector3(bb.center.x, bb.max.y - FpEyeBelowTop, bb.center.z);
            return dot.position + Vector3.up * (FpStandingEye - DotGroundLift);
        }

        /// <summary>World yaw the followed colonist faces, or NaN when it cannot be read (lying down).</summary>
        float FollowedFacingYaw()
        {
            Transform t = fpBody != null ? fpBody : dot;
            if (t == null) return float.NaN;
            Vector3 f = t.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 0.04f) return float.NaN;
            return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
        }

        /// <summary>The people model ("Body") and its head bone; enter / cycle / rebuild only.</summary>
        void ResolveFirstPersonBones()
        {
            fpBody = dot != null ? dot.Find("Body") : null;
            fpHead = null;
            if (fpBody == null) return;
            Transform endsHead = null;
            fpBody.GetComponentsInChildren(true, fpScratchT);
            for (int i = 0; i < fpScratchT.Count; i++)
            {
                string key = LettersLower(fpScratchT[i].name);
                if (key == "head") { fpHead = fpScratchT[i]; break; }
                if (endsHead == null && key.EndsWith("head", System.StringComparison.Ordinal)) endsHead = fpScratchT[i];
            }
            if (fpHead == null) fpHead = endsHead;
            fpScratchT.Clear();
        }

        static string LettersLower(string s)
        {
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (char ch in s) if (char.IsLetter(ch)) sb.Append(char.ToLowerInvariant(ch));
            return sb.ToString();
        }

        /// <summary>Hide the followed colonist (body, tools, chat cue) so nothing clips the eye; their own enabled state is untouched.</summary>
        void HideFollowedRenderers()
        {
            if (dot == null) return;
            dot.GetComponentsInChildren(true, fpScratch);
            for (int i = 0; i < fpScratch.Count; i++)
            {
                var r = fpScratch[i];
                if (r == null) continue;
                if (!fpHidden.Contains(r)) { fpHidden.Add(r); fpHiddenWas.Add(r.forceRenderingOff); }
                r.forceRenderingOff = true;
            }
            fpScratch.Clear();
            if (fpCue == null && dotsRoot != null && Time.unscaledTime >= fpCueRetryAt)
            {
                fpCueRetryAt = Time.unscaledTime + ValidateSeconds;
                var t = dotsRoot.Find("ColonistCue_" + ColonistId);
                fpCue = t != null ? t.GetComponent<Canvas>() : null;
            }
            if (fpCue != null && fpCue.enabled) fpCue.enabled = false;
        }

        void RestoreFollowedRenderers()
        {
            for (int i = 0; i < fpHidden.Count; i++)
                if (fpHidden[i] != null) fpHidden[i].forceRenderingOff = fpHiddenWas[i];
            fpHidden.Clear();
            fpHiddenWas.Clear();
            if (fpCue != null) fpCue.enabled = true;
            fpCue = null;
            fpCueRetryAt = 0f;
        }

        void ShowPlate(bool on)
        {
            if (on) { EnsurePlate(); UpdatePlatePosition(); }
            if (plateRoot != null && plateRoot.activeSelf != on) plateRoot.SetActive(on);
            if (!on) shownId = -999;
        }

        /// <summary>HGW-189: keep the follow bar cleanly below ShipBatteryReadout and CameraTeachBar so they never overlap.</summary>
        void UpdatePlatePosition()
        {
            if (platePanelRt == null) return;
            if (cachedTeachBar == null) cachedTeachBar = GameObject.Find("CameraTeachBar");
            if (cachedBatteryBox == null) cachedBatteryBox = GameObject.Find("ShipBatteryReadout");
            float yOff;
            if (cachedTeachBar != null && cachedTeachBar.activeInHierarchy) yOff = MainGameUiLayout.BannerHeight + 76f;
            else if (cachedBatteryBox != null && cachedBatteryBox.activeInHierarchy)
            {
                // The battery readout grows with its lines (grid supply/use, scram alert), so measure its real bottom
                // instead of a fixed offset that let a two-line readout cover the follow bar.
                yOff = MainGameUiLayout.BannerHeight + 58f;
                var brt = cachedBatteryBox.transform as RectTransform;
                var prt = plateRoot != null ? plateRoot.transform as RectTransform : null;
                if (brt != null && prt != null && prt.rect.height > 1f)
                {
                    brt.GetWorldCorners(cornerBuf);
                    float batteryBottom = prt.InverseTransformPoint(cornerBuf[0]).y; // from the canvas centre
                    float fromTop = prt.rect.yMax - batteryBottom;
                    yOff = Mathf.Max(yOff, fromTop + 8f);
                }
            }
            else yOff = MainGameUiLayout.BannerHeight + 14f;
            if (!Mathf.Approximately(platePanelRt.anchoredPosition.y, -yOff))
                platePanelRt.anchoredPosition = new Vector2(0f, -yOff);
        }

        static readonly Vector3[] cornerBuf = new Vector3[4];

        void RefreshPlate(bool force)
        {
            UpdatePlatePosition();
            if (fpButtonText != null) fpButtonText.text = FirstPersonWanted ? FpButtonTo3rd : FpButtonTo1st;
            if (ctlButtonText != null) ctlButtonText.text = IsControlling ? CtlButtonDrop : CtlButtonTake;
            if (plateText == null || followed == null) return;
            int st = (int)followed.State, job = followed.JobTile;
            if (!force && st == shownState && job == shownJob && inside == shownInside && ColonistId == shownId && IsControlling == shownControl && placeFramed == shownPlacing) return;
            shownState = st; shownJob = job; shownInside = inside; shownId = ColonistId; shownControl = IsControlling; shownPlacing = placeFramed;
            if (!IsControlling && inside && indoorBuilding != null && !RoomOpenForFollowed())
            {
                // HGW-182: name the building a hidden indoor colonist is in.
                string bn = BuildingLabel(indoorBuilding);
                plateText.text = $"<b>{followed.Name} — inside {bn}</b>  ·  {JobLabel(colony, followed)}\n<size=13><color=#9FB3C8>{HintLine}</color></size>";
            }
            else plateText.text = NameplateText(colony, followed, inside, insideName, IsControlling, placeFramed);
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
            platePanelRt = rt;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -(MainGameUiLayout.BannerHeight + 58f));
            rt.sizeDelta = new Vector2(1100f, 62f);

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
            trt.offsetMax = new Vector2(-334f, -4f);
            // HGW-183: compact first / third person switch on the follow bar (V does the same).
            plateRoot.AddComponent<GraphicRaycaster>();
            var btnGo = new GameObject("Btn_FirstPerson", typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(panel.transform, false);
            var brt = (RectTransform)btnGo.transform;
            brt.anchorMin = brt.anchorMax = new Vector2(1f, 0.5f);
            brt.pivot = new Vector2(1f, 0.5f);
            brt.anchoredPosition = new Vector2(-10f, 0f);
            brt.sizeDelta = new Vector2(148f, 36f);
            var bimg = btnGo.GetComponent<Image>();
            bimg.color = new Color(0.07f, 0.16f, 0.36f, 1f);
            var btn = btnGo.GetComponent<Button>();
            btn.targetGraphic = bimg;
            btn.onClick.AddListener(ToggleFirstPerson);
            var blGo = new GameObject("Label", typeof(RectTransform));
            blGo.transform.SetParent(btnGo.transform, false);
            fpButtonText = blGo.AddComponent<TextMeshProUGUI>();
            fpButtonText.fontSize = 16f;
            fpButtonText.fontStyle = FontStyles.Bold;
            fpButtonText.alignment = TextAlignmentOptions.Center;
            fpButtonText.color = new Color(0f, 0.76f, 1f, 1f);
            fpButtonText.raycastTarget = false;
            var blrt = fpButtonText.rectTransform;
            blrt.anchorMin = Vector2.zero;
            blrt.anchorMax = Vector2.one;
            blrt.offsetMin = Vector2.zero;
            blrt.offsetMax = Vector2.zero;
            fpButtonText.text = FirstPersonWanted ? FpButtonTo3rd : FpButtonTo1st;

            var ctlGo = new GameObject("Btn_TakeControl", typeof(RectTransform), typeof(Image), typeof(Button));
            ctlGo.transform.SetParent(panel.transform, false);
            var crt = (RectTransform)ctlGo.transform;
            crt.anchorMin = crt.anchorMax = new Vector2(1f, 0.5f);
            crt.pivot = new Vector2(1f, 0.5f);
            crt.anchoredPosition = new Vector2(-166f, 0f);
            crt.sizeDelta = new Vector2(158f, 36f);
            var cimg = ctlGo.GetComponent<Image>();
            cimg.color = new Color(0.11f, 0.24f, 0.44f, 1f);
            var cbtn = ctlGo.GetComponent<Button>();
            cbtn.targetGraphic = cimg;
            cbtn.onClick.AddListener(ToggleControl);
            var clGo = new GameObject("Label", typeof(RectTransform));
            clGo.transform.SetParent(ctlGo.transform, false);
            ctlButtonText = clGo.AddComponent<TextMeshProUGUI>();
            ctlButtonText.fontSize = 15f;
            ctlButtonText.fontStyle = FontStyles.Bold;
            ctlButtonText.alignment = TextAlignmentOptions.Center;
            ctlButtonText.color = new Color(1f, 0.84f, 0.36f, 1f);
            ctlButtonText.raycastTarget = false;
            var clrt = ctlButtonText.rectTransform;
            clrt.anchorMin = Vector2.zero;
            clrt.anchorMax = Vector2.one;
            clrt.offsetMin = Vector2.zero;
            clrt.offsetMax = Vector2.zero;
            ctlButtonText.text = IsControlling ? CtlButtonDrop : CtlButtonTake;
            plateRoot.SetActive(false);
        }
    }
}
