using System.Collections.Generic;
using GameDevTV.RTS.Player;
using UnityEngine;
using UnityEngine.Rendering;
using GameDevTV.RTS.UI;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// One small dot per colonist on the roster, placed where that person is working right now:
    /// the build pad, the building they run, along the Survey Team trail, a bed (resting), or their
    /// home — a finished Habitat Domes, or the Command Post if none are finished (idle, research, sick).
    /// Item 27 (2026-12-05): Mars has no breathable air, so a dot is drawn only while its colonist is on
    /// EVA (suiting up at the door, a build or repair pad, the Survey Team trail, an outdoor plant:
    /// <see cref="MainGameColony.DotIsOutdoors"/>). Everyone else is inside a pressurized building (Command
    /// Post, Habitat Domes, Greenhouse, Commons, Science Lab): the renderer is off but the transform stays
    /// at that building, so a camera can still follow it. Dots appear at the door, walk out, and disappear
    /// on arrival back inside; a move between two indoor tiles is not drawn. There is no habitat wander.
    /// Dots glide between tiles on the colony clock (Time.deltaTime, so pause freezes them and 2x/4x
    /// speed them up) and jump on End Week. Visual pace (t62u) is a calm low-g walk, not a sim timer.
    /// Walk animation (2026-12-05, t61u; gait t62u): the suit model's bones are posed in code, no Animator. Legs, arms, spine and head
    /// swing at a stride matched to the dot's real speed (feet planted, hips ride the legs, a small mid-step hang),
    /// blend to a breathing idle, and run only when the dot really sprints. Survey Team colonists carry a handheld
    /// scanner and, standing still, sweep it, crouch and point it at the ground, and look around. All visual: no
    /// sim value is read or changed.
    /// Not walking avatars: no NavMesh, no pathfinding, no labels, no colliders, no lights.
    /// Hidden while the Survey Team card is armed so they can't be mistaken for a ? or the snap.
    /// </summary>
    public sealed partial class MainGameColonistDots : MonoBehaviour
    {
        public static MainGameColonistDots Instance { get; private set; }

        /// <summary>Item 28 step (d): roster id whose dot the player is walking. The dot code leaves it alone. -1 = none.</summary>
        public static int ControlledId = -1;

        const float DotScale = 0.42f;
        const float DotLift = 0.45f;
        // Tighter rings so a home of ~10 plus a 0.4-0.6 wander stays inside the hex
        // (inradius = HexHeight/2 ≈ 2.17).
        const float RingRadius = 1.05f;
        const float RingStep = 0.4f;
        const int PerRing = 10;
        const float HexMargin = 0.25f;
        // ColonyGroundMesh.PostMesh hull cylinder radius 0.95, times the seated root scale (1.42).
        // Stay-at-camp dots sit at floor level inside this hull and are not drawn until they walk out.
        const float CpHullRadiusLocal = 0.95f;
        const float CpDefaultRootScale = 1.42f;
        const int CpPackRings = 2;
        // t66u: the Command Post model is a lander on legs over a raised pad. Standing spots sit just outside its belly,
        // nobody is drawn under it, and feet use the pad surface (the terrain sample is up to ~0.4 lower there).
        const float CpDoorClear = 0.95f;      // door ring: hull radius + this (was 0.5, which is under the lander belly)
        const float CpHideExtra = 0.45f;      // a walking dot is not drawn closer to the post than hull radius + this
        const float CpPadExtra = 2.0f;        // pad surface under the feet out to hull radius + this, then it fades to terrain
        const float CpPadFade = 0.6f;
        // Item 27: hidden indoor spot inside a Habitat Domes / other pressurized tile (never drawn).
        const float DomeInteriorR = 0.5f;
        const int IndoorPackSlots = 12;
        /// <summary>
        /// Walk pace (PK item 36): game units per second, 1 m/s (0.4 u/s) on the 1.8 m suit, real time
        /// Survey and builder walks use it too (MainGameWalk); week jumps still snap,
        /// and 2x/4x still scale the glide through Time.deltaTime.
        /// </summary>
        public const float VisualWalkSpeed = MainGameWalk.WalkUnitsPerSecond; // 1 m/s (PK item 36)
        const float TargetRefreshSeconds = 0.25f;

        // ── Procedural walk and survey scan (visual only). Lengths are model metres (1.8 m suit model). ──
        const float LegThigh = ColonistPoseMath.LegThigh;
        const float LegShin = ColonistPoseMath.LegShin;
        const float PhasePerMetre = 1.366f;        // radians of gait per model metre at sin(amplitude) = 1: stance feet stay planted
        const float MaxCadence = 3.4f;             // cycles per real second; faster (4x clock) trades planting for no strobing
        const float LowGHang = 0.10f;              // extra model-metre lift at mid-step (floaty low-g bob)
        const float AnimMidSqr = 35f * 35f;        // beyond this from the camera, pose every other frame
        const float AnimFarSqr = 85f * 85f;        // beyond this, keep the last pose
        const float ScanCycle = 11f;               // seconds: sweep, crouch and point, look around
        const float ShapeNorm = 0.856f;            // 1 / asin(0.92)
        const int BoneCount = 10;
        const int BSpine = 0, BHead = 1, BThighA = 2, BShinA = 3, BThighB = 4, BShinB = 5, BArmA = 6, BForeA = 7, BArmB = 8, BForeB = 9;
        static readonly int EmissionId = Shader.PropertyToID("_EmissiveColor");

        sealed class Dot
        {
            public Transform T;
            public Renderer R;
            // Suited-colonist look (visual only; null when the model is missing and the sphere is used).
            public Transform Body;
            public Animator Anim;
            public Vector3 LastPos;
            public bool HasLast;
            public bool Walking;
            public bool AnimSeeded;
            public Vector3 From;
            public Vector3 To;
            public float Progress = 1f;
            public float Duration = 0.01f;
            public int Tile = int.MinValue;
            public int Slot = -1;
            public Vector3 TileCenter;
            public float WanderPhase;
            public float WanderMaxR;
            public int ColonistId;
            public ColonistState State = (ColonistState)(-1);
            public bool Placed;
            /// <summary>Placed straight aboard (new run, loaded game, time jump): take the seat at once instead of walking in from the hatch.</summary>
            public bool SpawnAboard;
            /// <summary>Item 27: target is inside a pressurized building (renderer off, transform kept there).</summary>
            public bool Indoor;
            // Procedural rig (null Bones = Animator fallback).
            public Transform[] Bones;
            public Renderer Scanner;
            public float Phase, MoveW, SpeedSm, AnimT, BodyOff, GroundY;
            // Individual look (Brian t495u): every colonist gets their own cadence, sway and scanner-sweep seeds so a pair
            // never moves in lockstep. Cadence is the stride-frequency multiplier (about 0.90-0.94 or 1.06-1.10).
            public float Cadence = 1f, SwayMul = 1f, SweepFreq = 1f, SeedA, SeedB, ScanOff, FaceYaw;
            public int Lane = -1;
            public bool ScanSeen, FaceSeen;
            public bool HasGround;
            // Volunteer build loop (t64u, visual only): build at the pad, walk to the pile, carry a load back.
            public Vector3 WorkHome;
            public int HaulLeg;            // 0 at the pad, 1 walking to the pile, 2 carrying back
            public float WorkTimer = 3f;
            public bool Working, Carrying;
            public Renderer ToolR, SparkR, CarryR;
            // PK 42A crew lift: -1 none, 0 leaving the ship (hatch → bridge → cage → ground), 1 boarding (ground → cage → hatch).
            public int LiftWay = -1;
            public bool Elevated;        // on the bridge or the cage: feet follow the deck, not the Mars ground
            public bool PendingEnter;    // walking to the line at the tower base to board
            public bool AfterLiftCp;     // after the ride: hidden inside the Starship (else walk to AfterLift)
            public bool SurveyExitDone;  // Survey Team: already came down the lift for this walk
            public Vector3 AfterLift, LiftFrom, LiftLand;
            // PK 42B: steered walk (route round the ship's footprint, look-ahead probes, personal space).
            public readonly List<Vector3> Via = new List<Vector3>();
            public int ViaAt, SteerSide = 1;
            public Vector3 RouteTo;
            public float SteerT;
            public bool Steering, SteerGiveUp;
            // PK 42C: this colonist's own brain output (visual only) and their idle habits.
            public float BrainPace = 1f, Slouch, GlanceEvery = 8f, GlanceT = -1f, GlanceYaw, GlanceTarget;
            public bool Chatty, HasBrain;
            public ColonistBehaviour Behaviour;
            // PK 42D: aboard the Starship, on the 3D living deck (ship metres).
            public bool InShip;
            public Vector3 ShipPos;
            public StarshipRoom ShipRoom;
            public int ShipSlot = -1;
            public int HoldVer = -1;
            public int ShipVer;
            public bool ShipFaced;
            public List<Renderer> SuitParts;     // PK 42D v2: indoor jumpsuit / colony workwear parts on the bones
            public bool JumpsuitOn;
            public List<Renderer> BreatherParts; // HGW-340: Stage 1 compact breather mask & slim rebreather pack
            public bool BreatherOn;
            public AtmosphereSuitStage OutdoorSuitStage;
            // HGW-168: drawn inside an open building cutaway (interior spot index, and which opening it was picked for).
            public bool InHab;
            public int HabSpot = -1, HabSerial = -1;
            // PK 42D v3: sit and lie-down poses on the Starship furniture (visual only).
            public bool SeatValid;
            public StarshipSeat Seat;
            // HGW-413 Pass 3: ambient indoor patrol timer so awake idle colonists walk between rooms/consoles instead of freezing.
            public float NextIndoorRoamAt;
            public int IndoorRoamStep;
            public SeatPose PoseWant, PoseShown;   // wanted now / the one still drawn while it blends out
            public float PoseW;                    // 0 standing / walking .. 1 fully seated or lying
            public ColonistPoseMath.Pose PoseVals;
            public float PoseYaw;
            public Vector3 LieOffsetW;             // world offset from the dot root to where the lying body's soles go
            public Quaternion LieRotW = Quaternion.identity, StandRot = Quaternion.identity;
            public bool LieOverride;
            public readonly List<Vector3> ShipPath = new List<Vector3>();
            public int ChatWith = -1;
            public float ChatUntil, ChatCooldown;
            public GameObject CueRoot;
            public TMPro.TextMeshProUGUI CueText;
            public UnityEngine.UI.Image CuePlate;
            public string CueShown;
        }

        // ── PK 42A (Brian t495u-t507u): the upper airlock hatch and the crew lift are the only way off and back onto the ship. ──
        readonly StarshipCrewLift lift = new();
        float airlockDoorOpen;
        /// <summary>The crew lift state machine (cage height and the ride queue).</summary>
        public StarshipCrewLift CrewLift => lift;
        int liftQueueNext;
        float lastCageT = -1f;
        Transform lastCageCp;

        readonly Dictionary<int, Dot> dots = new();
        readonly Dictionary<int, Vector3> tileWorld = new();
        readonly Dictionary<int, int> slotCounter = new();
        readonly HashSet<int> alive = new();
        readonly List<int> removeScratch = new();
        Material[] stateMats;
        Mesh sphereMesh;
        // Blender colonist (Assets/Models/Colonists/Colonist). Falls back to the sphere dots if missing.
        public const string ColonistModelPath = "MainGameModels/Colonist Model";
        const float ModelScale = 0.4f;        // 1.8 m suit model -> 0.72 game units tall
        const float ModelWalkSpeed = 0.32f;   // game units per second the walk clip covers at speed 1 (matches VisualWalkSpeed)
        GameObject colonistModel;
        bool colonistModelLooked;
        Material[] bandMats;
        Material[][] modelMatSets;
        // Rig data shared by every dot (the prefab is the same): bone paths and rest-pose axes, built from the first dot.
        bool rigBuilt;
        bool rigOk;
        int[][] bonePath;
        Quaternion[] restLocal;
        Vector3[] axR, axU, axF;
        float frontSign = 1f;   // +1 when the model faces +Z in its root (pitch signs flip when it does not)
        bool rightIsL;
        Quaternion scannerLocalRot;
        Vector3 scannerLocalPos;
        float scannerLocalScale = 1f;
        Mesh scannerMesh;
        Mesh toolMesh;
        Material[] scannerMats;
        Color scannerGlow;
        Transform animCam;
        float nextCamLook;
        float nextCpLook;
        Transform dotsRoot;
        int lastWeek = int.MinValue;
        int lastDotCamp = int.MinValue; // HGW-419
        MainGameColony lastColony;
        float nextTargetRefresh;
        Transform commandPostVisual;
        float commandPostScale = CpDefaultRootScale;
        bool quitting;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            MainGameColonistHoverTooltip.EnsureExists(); // item 57
            MainGameColonistNameplates.EnsureExists(); // overhead name + activity plates (2026-12-18)
            var root = new GameObject("Dots");
            root.transform.SetParent(transform, false);
            dotsRoot = root.transform;
        }

        // ── Item 57: hover readout for visible colonist dots (dots stay collider-free) ──

        const float HoverPickPixels = 26f;

        /// <summary>
        /// Item 57: the visible colonist dot nearest the mouse (screen-space proximity, within ~26 px of the dot's body),
        /// with its two tooltip lines. Read-only; no colliders, no allocation unless a colonist is actually hovered.
        /// </summary>
        public bool TryGetHoveredColonist(Vector2 mouseScreenPos, out int colonistId, out string title, out string activity)
        {
            colonistId = -1; title = null; activity = null;
            var cam = Camera.main;
            var colony = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (cam == null || colony == null || dotsRoot == null || !dotsRoot.gameObject.activeInHierarchy) return false;
            float scale = Screen.height / 1080f;
            float best = HoverPickPixels * HoverPickPixels * scale * scale;
            Dot hit = null;
            foreach (var d in dots.Values)
            {
                if (d.T == null || !d.T.gameObject.activeInHierarchy || !DotVisibleForHover(d)) continue;
                Vector3 body = d.T.position + Vector3.up * 0.8f;
                Vector3 sp = cam.WorldToScreenPoint(body);
                if (sp.z <= 0f) continue;
                float dx = sp.x - mouseScreenPos.x, dy = sp.y - mouseScreenPos.y;
                float d2 = dx * dx + dy * dy;
                if (d2 <= best) { best = d2; hit = d; }
            }
            if (hit == null) return false;
            MainGameColonist c = null;
            var roster = colony.Roster;
            for (int i = 0; i < roster.Count; i++)
                if (roster[i].Id == hit.ColonistId) { c = roster[i]; break; }
            if (c == null) return false;
            colonistId = c.Id;
            title = c.Name + "  |  " + MainGameColony.SkillTitle(c.Skill);
            activity = colony.ColonistActivityText(c);
            return true;
        }

        static bool DotVisibleForHover(Dot d)
        {
            if (d.R != null && d.R.enabled) return true;
            if (d.SuitParts != null)
                for (int i = 0; i < d.SuitParts.Count; i++)
                    if (d.SuitParts[i] != null && d.SuitParts[i].enabled) return true;
            return false;
        }

        void OnApplicationQuit() => quitting = true;

        /// <summary>Destroy in Play, DestroyImmediate in EditMode tests (Destroy is refused there).</summary>
        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        // ── Item 28 step (d): the player walks one colonist's dot. Visual only; the sim is untouched. ──

        /// <summary>Put the colonist's dot at <paramref name="position"/> (shown) and stop the AI walk.</summary>
        public bool BeginControl(int id, Vector3 position, bool inBuildingRoom = false)
        {
            if (!dots.TryGetValue(id, out var d) || d.T == null) return false;
            ControlledId = id;
            if (!d.T.gameObject.activeSelf) d.T.gameObject.SetActive(true);
            if (inBuildingRoom)
            {
                // HGW-186: keep the colonist inside the open building room, standing in their indoor jumpsuit.
                d.InHab = true;
                d.Elevated = true;
                if (d.LieOverride && d.Body != null) { d.Body.rotation = d.StandRot; d.LieOverride = false; }
                ClearPose(d);
                SetJumpsuit(d, true);
            }
            d.T.position = position;
            d.From = d.To = position;
            d.Progress = 1f;
            d.Placed = true;
            SetDotShown(d, true);
            if (inBuildingRoom && d.SuitParts != null) ColonistJumpsuit.Apply(d.R, d.SuitParts, d.R.enabled, d.JumpsuitOn);
            return true;
        }

        /// <summary>Move the controlled dot; <paramref name="shown"/> false while it is inside a building.</summary>
        public void MoveControlled(int id, Vector3 position, bool shown)
        {
            if (id != ControlledId || !dots.TryGetValue(id, out var d) || d.T == null) return;
            d.T.position = position;
            SetDotShown(d, shown);
        }

        /// <summary>Hand the colonist back: the next target refresh walks them from here to where the AI says.</summary>
        public void EndControl(int id)
        {
            if (ControlledId == id) ControlledId = -1;
            if (!dots.TryGetValue(id, out var d) || d.T == null) return;
            if (d.InShip)
            {
                // PK 42D: let go aboard: they stay on the deck and walk back to the room their brain picks.
                d.From = d.To = d.T.position;
                d.Progress = 1f;
                d.ShipSlot = -1;
                return;
            }
            if (d.InHab)
            {
                // HGW-186: let go inside an open building room: stay inside instead of teleporting outside.
                d.From = d.To = d.T.position;
                d.Progress = 1f;
                return;
            }
            d.From = d.To = d.T.position;
            d.Progress = 1f;
            d.Tile = int.MinValue;
            d.Indoor = false;
            SetDotShown(d, true);
        }

        void OnKill()
        {
            if (Instance == this) { Instance = null; ControlledId = -1; }
            foreach (var d in dots.Values)
                if (d.T != null) Kill(d.T.gameObject);
            dots.Clear();
            if (stateMats != null)
                foreach (var m in stateMats)
                    if (m != null) Kill(m);
            stateMats = null;
            if (sphereMesh != null) Kill(sphereMesh);
            sphereMesh = null;
            if (bandMats != null)
                foreach (var m in bandMats)
                    if (m != null) Kill(m);
            bandMats = null;
            modelMatSets = null;
            if (scannerMats != null)
                foreach (var m in scannerMats)
                    if (m != null) Kill(m);
            scannerMats = null;
            if (scannerMesh != null) Kill(scannerMesh);
            scannerMesh = null;
            if (toolMesh != null) Kill(toolMesh);
            toolMesh = null;
        }

        /// <summary>Not yellow (the ?) and not the snap-disc blue.</summary>
        public static Color StateColor(ColonistState s) => s switch
        {
            ColonistState.Building => new Color(1f, 0.45f, 0.08f),
            ColonistState.Operating => new Color(0.1f, 0.9f, 0.8f),
            ColonistState.SuitingUp => new Color(0.68f, 0.38f, 1f),
            ColonistState.Surveying => new Color(0.68f, 0.38f, 1f),
            ColonistState.Researching => new Color(0.55f, 1f, 0.3f),
            ColonistState.Resting => new Color(0.5f, 0.52f, 0.6f),
            ColonistState.Sick => new Color(0.95f, 0.12f, 0.12f),
            _ => new Color(0.96f, 0.96f, 0.96f)
        };

        void Update()
        {
            if (quitting || dotsRoot == null) return;
            var ctrl = MainGameController.Instance;
            var colony = MainGameController.IsActive && ctrl != null ? ctrl.Colony : null;
            var scan = MainGameDroneScan.Instance;
            bool armed = scan != null && (scan.AwaitingMarkPick || scan.ScanMode);
            bool show = colony != null && !armed && colony.Roster.Count > 0;
            if (dotsRoot.gameObject.activeSelf != show)
                dotsRoot.gameObject.SetActive(show);
            if (colony == null) return;

            // HGW-419: switching camps re-places every dot, so outpost crew walk out of the hub instead of appearing mid-field.
            if (colony.ActiveCampIndex != lastDotCamp)
            {
                if (lastDotCamp != int.MinValue)
                    foreach (var d in dots.Values) d.Placed = false;
                lastDotCamp = colony.ActiveCampIndex;
            }
            if (!ReferenceEquals(colony, lastColony) || colony.Week < lastWeek)
            {
                // New run or new board: tile positions may have moved.
                tileWorld.Clear();
                commandPostVisual = null;
                commandPostScale = CpDefaultRootScale;
                foreach (var d in dots.Values) d.Placed = false;
                lastColony = colony;
            }
            bool weekJump = colony.Week != lastWeek;
            if (weekJump || Time.unscaledTime >= nextTargetRefresh)
            {
                nextTargetRefresh = Time.unscaledTime + TargetRefreshSeconds;
                // PK item 37: at 100x/1000x the sim outpaces the capped visuals, so walkers snap to where the clock has them.
                bool outpaced = MainGameTimeLapse.Instance != null && MainGameTimeLapse.Instance.SimOutpacesVisuals;
                RefreshTargets(ctrl, colony, snap: weekJump || outpaced);
                lastWeek = colony.Week;
            }

            float dt = Time.deltaTime; // scaled: 0 while paused, faster at 2x/4x
            if (dt > 0f) UpdateLift(dt);
            SyncSurveyTeam(colony);
            TickBrains(colony);
            UpdateShipInterior(dt);
            UpdateBuildingInterior(dt); // HGW-168
            SyncAtmosphereSuits(colony); // HGW-340: gradual 3-stage outdoor suit transition
            if (dt <= 0f) return;
            PrepareSteering();
            // Only walking dots need per-frame work; settled dots keep the position and visibility RefreshTargets gave them.
            foreach (var d in dots.Values)
            {
                if (d.Progress >= 1f || d.LiftWay >= 0) continue;
                if (!SteerWalk(d, dt, out Vector3 p))
                {
                    d.Progress = Mathf.Min(1f, d.Progress + dt / d.Duration * MainGameCampPathVisuals.SpeedMultiplierAt(d.T.position)); // HGW-358
                    p = Vector3.Lerp(d.From, d.To, d.Progress);
                }
                d.T.position = p;
                SetDotShown(d, !InsideCommandPost(p));
                if (d.Progress >= 1f)
                {
                    SetDotShown(d, !d.Indoor);
                    if (d.PendingEnter) ArrivedAtLiftLine(d);
                }
            }
            UpdateWork(dt);
            UpdatePodCrew(ctrl, colony);
        }

        // ── PK 42C: each colonist's own brain (visual layer: reads stats, never writes them) ──

        readonly MainGameColonistBrain brain = new MainGameColonistBrain();
        /// <summary>The per-colonist brain (3 Hz staggered decisions).</summary>
        public MainGameColonistBrain Brain => brain;
        const float SocialScanSeconds = 0.5f;
        const float ChatRangeUnits = 2.2f;   // about 5.5 m
        const float CueCanvasScale = 0.0042f;
        float nextSocialScan;
        readonly List<Dot> socialScratch = new List<Dot>();

        /// <summary>Colonist ids chatting right now (pairs), for tests and diagnostics.</summary>
        public int ChatPartner(int colonistId) => dots.TryGetValue(colonistId, out var d) ? d.ChatWith : -1;

        void TickBrains(MainGameColony colony)
        {
            float now = Time.unscaledTime;
            brain.Tick(colony.Roster, now, MainGameWorkday.OffDuty);
            var ids = brain.DecidedThisTick;
            for (int i = 0; i < ids.Count; i++)
            {
                if (!dots.TryGetValue(ids[i], out var d) || !brain.TryGet(ids[i], out var b)) continue;
                d.Behaviour = b;
                d.HasBrain = true;
                d.BrainPace = b.Pace;
                d.Slouch = b.Slouch;
                d.GlanceEvery = b.GlanceEvery;
                d.Chatty = b.Chatty;
            }
            bool outpaced = Outpaced();
            if (!outpaced && now >= nextSocialScan)
            {
                nextSocialScan = now + SocialScanSeconds;
                UpdateChats(now);
            }
            UpdateCues(outpaced);
        }

        // ── PK 42D: aboard colonists on the 3D living deck (visual only) ──

        int lastCpTile = int.MinValue;
        readonly int[] roomFill = new int[8];

        /// <summary>True while this colonist stands on the Starship's 3D deck.</summary>
        public bool IsInShip(int colonistId) => dots.TryGetValue(colonistId, out var d) && d.InShip;

        /// <summary>Ship-metre deck position of an aboard colonist (tests and diagnostics).</summary>
        public bool TryShipSpot(int colonistId, out Vector3 shipPos, out StarshipRoom room)
        {
            shipPos = default; room = StarshipRoom.Airlock;
            if (!dots.TryGetValue(colonistId, out var d) || !d.InShip) return false;
            shipPos = d.ShipPos; room = d.ShipRoom;
            return true;
        }

        static bool ColonistIsGrower(int colonistId)
        {
            var roster = MainGameController.Instance?.Colony?.Roster;
            if (roster == null) return false;
            for (int i = 0; i < roster.Count; i++)
                if (roster[i].Id == colonistId) return roster[i].Has(ColonistTrait.Grower);
            return false;
        }

        void UpdateShipInterior(float dt)
        {
            var inside = MainGameStarshipInterior.Ensure();
            if (inside == null)
            {
                foreach (var d in dots.Values)
                    if (d.InShip) { d.InShip = false; d.Elevated = false; d.ShipPath.Clear(); SetJumpsuit(d, false); ClearPose(d); }
                return;
            }
            System.Array.Clear(roomFill, 0, roomFill.Length);
            StarshipFurniture.SetHoldQuarters(lastColony);
            bool open = MainGameStarshipInterior.IsOpen;
            float far = inside.Far;
            int ver = inside.Version;
            float step = dt * VisualWalkSpeed / GameDevTV.RTS.Units.StarshipCommandPostMesh.WorldPerMeter;
            foreach (var d in dots.Values)
            {
                if (d.T == null) continue;
                if (d.ColonistId == ControlledId)
                {
                    if (!d.InShip) continue;
                    Vector3 m = inside.ToShip(d.T.position - Vector3.up * DotLift);
                    d.ShipPos = m;
                    SetJumpsuit(d, true);
                    d.ShipPath.Clear();
                    d.ShipSlot = -1;
                    d.Elevated = true;
                    d.SeatValid = false;
                    d.PoseWant = SeatPose.None; // the player took over: stand up at once (fades out in AnimateDot)
                    continue;
                }
                bool aboard = d.Placed && d.Indoor && d.Tile == lastCpTile && d.LiftWay < 0 && !d.PendingEnter && d.Progress >= 1f;
                if (!aboard)
                {
                    d.SpawnAboard = false;
                    if (d.InShip) { d.InShip = false; d.Elevated = false; d.ShipPath.Clear(); }
                    if (d.InHab) continue; // HGW-168: shown inside an open building cutaway (UpdateBuildingInterior owns them)
                    if (d.JumpsuitOn) SetJumpsuit(d, false);
                    ClearPose(d); // left the ship: no furniture pose follows them out
                    continue;
                }
                if (d.InHab) continue; // HGW-168: on a Commons day off, drawn in the open Commons cutaway (UpdateBuildingInterior owns them)
                var want = StarshipInteriorDeck.LivingRoom(
                    d.HasBrain ? d.Behaviour.Aboard : ColonistAboardSpot.Lounge,
                    d.ColonistId,
                    ColonistIsGrower(d.ColonistId));
                // Item 59: sick crew always quarantine in the Rest & Med Bay (cots first, then overflow floor spots).
                if (d.State == ColonistState.Sick) want = StarshipRoom.RestBay;
                int slot = roomFill[(int)want]++;
                if (!d.InShip || d.ShipVer != ver)
                {
                    EnterShip(d, want, slot, far, ver);
                }
                if (want != d.ShipRoom || slot != d.ShipSlot || (want == StarshipRoom.Bunks && d.HoldVer != StarshipFurniture.HoldVersion))
                {
                    d.HoldVer = StarshipFurniture.HoldVersion;
                    d.ShipRoom = want;
                    d.ShipSlot = slot;
                    if (d.ChatWith >= 0) EndChat(d, Time.unscaledTime);
                    // HGW-189: step cleanly in front of the old seat before walking away so legs never clip through it.
                    if (d.SeatValid && d.Seat.Pose == SeatPose.Sit)
                        d.ShipPos = StarshipInteriorDeck.Clamp(d.ShipPos + d.Seat.Facing * 0.55f, far);
                    StarshipInteriorDeck.PathTo(d.ShipPos, AssignSeat(d, want, slot, far), far, d.ShipPath);
                    d.ShipFaced = false;
                }
                // HGW-413 Pass 3: ambient indoor movement for awake, healthy idle colonists aboard the Starship.
                if (open && dt > 0f && d.ShipPath.Count == 0 && d.State != ColonistState.Sick && d.ChatWith < 0)
                {
                    var clk = MainGameTimeLapse.Instance;
                    bool sleeping = clk != null && (clk.HourOfDay < MainGameWorkday.StartHour || clk.HourOfDay >= 21f) && d.ShipRoom == StarshipRoom.Bunks;
                    if (!sleeping)
                    {
                        float now = Time.unscaledTime;
                        if (d.NextIndoorRoamAt <= 0f)
                            d.NextIndoorRoamAt = now + 5f + (Mathf.Abs(d.ColonistId * 7 + 3) % 8);
                        else if (now >= d.NextIndoorRoamAt)
                        {
                            d.NextIndoorRoamAt = now + 8f + (Mathf.Abs(d.ColonistId * 11 + d.IndoorRoamStep * 5) % 9);
                            d.IndoorRoamStep++;
                            var roamRooms = new[] { StarshipRoom.Lounge, StarshipRoom.Galley, StarshipRoom.Hydroponics, StarshipRoom.Bunks, StarshipRoom.Airlock };
                            var destRoom = (d.IndoorRoamStep % 2 == 1)
                                ? roamRooms[Mathf.Abs(d.ColonistId + d.IndoorRoamStep) % roamRooms.Length]
                                : want;
                            int destSlot = destRoom == want ? slot : (Mathf.Abs(d.ColonistId + d.IndoorRoamStep) % 3);
                            if (d.SeatValid && d.Seat.Pose == SeatPose.Sit)
                                d.ShipPos = StarshipInteriorDeck.Clamp(d.ShipPos + d.Seat.Facing * 0.55f, far);
                            Vector3 dest = AssignSeat(d, destRoom, destSlot, far);
                            // HGW-419: the step out of the seat is 0.55 m (0.30 sq), so the old 0.35 threshold skipped the walk back
                            // and left seated crew sitting 0.55 m forward, inside the mess table. Walk back whenever not at the seat.
                            if ((dest - d.ShipPos).sqrMagnitude > 0.01f)
                            {
                                d.ShipRoom = destRoom;
                                StarshipInteriorDeck.PathTo(d.ShipPos, dest, far, d.ShipPath);
                                d.ShipFaced = false;
                            }
                        }
                    }
                }
                if (d.ShipPath.Count > 0 && dt > 0f)
                {
                    float s = step * Mathf.Clamp(d.HasBrain ? d.BrainPace : 1f, 0.5f, 1f);
                    while (s > 0f && d.ShipPath.Count > 0)
                    {
                        Vector3 dv = d.ShipPath[0] - d.ShipPos;
                        float len = dv.magnitude;
                        if (len <= s) { d.ShipPos = d.ShipPath[0]; d.ShipPath.RemoveAt(0); s -= len; }
                        else { d.ShipPos += dv / len * s; s = 0f; }
                    }
                }
                SetJumpsuit(d, true);
                Vector3 w = inside.ToWorld(d.ShipPos) + Vector3.up * DotLift;
                d.T.position = w;
                d.From = d.To = w;
                d.Elevated = true;
                if (!d.ShipFaced && d.ShipPath.Count == 0)
                {
                    // Arrived: turn to the room's table / sofa / cots (the idle pose then glances from there).
                    Vector3 wl = inside.Root.TransformDirection(d.SeatValid ? d.Seat.Facing : StarshipInteriorDeck.FacePoint(d.ShipRoom, far) - d.ShipPos);
                    wl.y = 0f;
                    if (wl.sqrMagnitude > 1e-8f) { d.FaceYaw = Quaternion.LookRotation(wl.normalized, Vector3.up).eulerAngles.y; d.FaceSeen = true; }
                    d.ShipFaced = true;
                }
                UpdatePose(d, inside.Root);
                SetDotShown(d, open && (MainGameStarshipInterior.UpperDeckShown || StarshipInteriorDeck.DeckAtY(d.ShipPos.y) == 0));
                if (d.SuitParts != null) ColonistJumpsuit.Apply(d.R, d.SuitParts, d.R.enabled, d.JumpsuitOn);
            }
        }

        /// <summary>
        /// Put a colonist on the 3D deck. In through the hatch when they arrive during play; a new run, a loaded game,
        /// a cutaway side flip or a time jump seats them straight at their own spot (no one queues at the hatch on frame 0).
        /// </summary>
        void EnterShip(Dot d, StarshipRoom want, int slot, float far, int ver)
        {
            bool fresh = !d.InShip && !d.SpawnAboard && !Outpaced();
            d.SpawnAboard = false;
            d.InShip = true;
            d.ShipVer = ver;
            d.ShipPath.Clear();
            Vector3 seatSpot = AssignSeat(d, want, slot, far);
            d.ShipPos = fresh ? StarshipInteriorDeck.Entry(far) : seatSpot;
            d.ShipRoom = fresh ? StarshipRoom.Airlock : want;
            d.ShipSlot = fresh ? -1 : slot;
            // HGW-189: crew placed straight onto a seat start already seated (no standing-through-seat frames).
            if (!fresh && d.SeatValid)
            {
                d.ShipFaced = true;
                d.PoseWant = d.Seat.Pose;
                d.PoseShown = d.Seat.Pose;
                d.PoseW = 1f;
            }
            else d.ShipFaced = false;
        }

        /// <summary>
        /// PK 42D v3: give this colonist the seat or bed of their slot in the room (or none when the room has no more).
        /// Returns the spot to walk to. The pose itself starts only once they have arrived and are not chatting.
        /// </summary>
        Vector3 AssignSeat(Dot d, StarshipRoom room, int slot, float far)
        {
            Vector3 spot = StarshipFurniture.Target(room, slot, far, out bool has, out StarshipSeat seat);
            d.SeatValid = has;
            d.Seat = seat;
            if (has) d.PoseVals = seat.Pose == SeatPose.Lie ? ColonistPoseMath.Lie(seat) : ColonistPoseMath.Sit(seat);
            else d.PoseWant = SeatPose.None;
            return spot;
        }

        /// <summary>Arrived at the seat, not walking, not possessed: sit or lie down (seated crew stay seated while chatting so legs never clip the chair).</summary>
        static void UpdatePose(Dot d, Transform shipRoot)
        {
            bool settled = d.SeatValid && d.ShipFaced && d.ShipPath.Count == 0 && d.ColonistId != ControlledId
                && (d.ChatWith < 0 || d.Seat.Pose == SeatPose.Sit);
            d.PoseWant = settled ? d.Seat.Pose : SeatPose.None;
            if (!settled) return;
            Vector3 fw = shipRoot.TransformDirection(d.Seat.Facing);
            Vector3 flat = new Vector3(fw.x, 0f, fw.z);
            if (flat.sqrMagnitude > 1e-8f) d.PoseYaw = Quaternion.LookRotation(flat.normalized, Vector3.up).eulerAngles.y;
            if (d.Seat.Pose == SeatPose.Lie)
            {
                // Body root (the soles) so the head rests on the pillow, chest up, head toward the pillow.
                d.LieOffsetW = shipRoot.TransformPoint(ColonistPoseMath.LieOrigin(d.Seat)) - d.T.position;
                d.LieRotW = Quaternion.LookRotation(Vector3.up, fw.normalized);
            }
        }

        /// <summary>Drop any furniture pose at once (left the ship, jumped in time).</summary>
        static void ClearPose(Dot d)
        {
            d.SeatValid = false;
            d.PoseWant = SeatPose.None;
            d.PoseShown = SeatPose.None;
            d.PoseW = 0f;
        }

        // ── HGW-168: crew at home inside an open building cutaway (visual only: who lives where is unchanged) ──

        readonly HashSet<int> habTaken = new HashSet<int>();

        /// <summary>True while this colonist is drawn inside the open building cutaway.</summary>
        public bool IsInBuildingInterior(int colonistId) => dots.TryGetValue(colonistId, out var d) && d.InHab;

        /// <summary>
        /// HGW-182: where a settled indoor colonist is. <paramref name="tile"/> is their dot tile; <paramref name="commonsDayOff"/>
        /// when the dots would draw them in the Commons cutaway (Commons day off, same rule as <see cref="ShowsIn"/>).
        /// False outdoors, walking, on the lift, or controlled by the player.
        /// </summary>
        public bool TryIndoorSpot(int colonistId, MainGameColony colony, out int tile, out bool commonsDayOff)
        {
            tile = -1;
            commonsDayOff = false;
            if (!dots.TryGetValue(colonistId, out var d) || d.T == null || (d.ColonistId == ControlledId && !d.InHab)) return false;
            if (!d.Placed || !d.Indoor || d.LiftWay >= 0 || d.PendingEnter || d.Progress < 1f) return false;
            tile = d.Tile;
            if (colony != null && !d.InShip && d.State != ColonistState.Resting && d.State != ColonistState.Sick
                && (d.State != ColonistState.Operating || MainGameWorkday.OffDuty))
                foreach (var c in colony.Roster)
                    if (c.Id == colonistId) { commonsDayOff = c.CommonsDayOff; break; }
            return true;
        }

        /// <summary>World position of the tile centre (cached), for framing the building a hidden indoor colonist is in.</summary>
        public bool TryTileCenter(int tile, out Vector3 world) => TryTileWorld(MainGameController.Instance, tile, out world);

        /// <summary>Interior spot index of a colonist drawn inside the open building (tests and diagnostics), or -1.</summary>
        public int BuildingInteriorSpot(int colonistId) => dots.TryGetValue(colonistId, out var d) && d.InHab ? d.HabSpot : -1;

        /// <summary>HGW-189: if this colonist is seated/lying on furniture, return a clear standing position in front of it.</summary>
        public bool TryStandClearWorld(int colonistId, out Vector3 clearWorldPos)
        {
            clearWorldPos = default;
            if (!dots.TryGetValue(colonistId, out var d) || d.T == null || !d.SeatValid || d.Seat.Pose == SeatPose.None) return false;
            Transform root = d.InShip ? MainGameStarshipInterior.Current?.Root : (d.InHab ? BuildingInterior3D.Open?.Root : null);
            Vector3 fwd = root != null ? root.TransformDirection(d.Seat.Facing) : d.T.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-6f) fwd = d.T.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-6f) return false;
            float stepOut = d.Seat.Pose == SeatPose.Lie ? 0.75f : 0.65f;
            clearWorldPos = d.T.position + fwd.normalized * stepOut;
            return true;
        }

        readonly HashSet<int> dayOffIds = new HashSet<int>();

        /// <summary>Is this settled indoor dot drawn inside the open cutaway? Habitat: housed on its tile. Commons: on their Commons
        /// day off this shift (item 14), from wherever indoors they are (aboard too), unless resting, sick or on a shift in work hours.</summary>
        bool ShowsIn(Dot d, BuildingInterior3D room)
        {
            if (d.T == null || d.ColonistId == ControlledId || !d.Placed || !d.Indoor || d.LiftWay >= 0 || d.PendingEnter || d.Progress < 1f) return false;
            // Outpost Command Center: hub crew count as "aboard" (InShip) by tile, but there is no Starship there, so show them in its room.
            if (room.Layout is CommandCenterInteriorLayout && MainGameOutpostHub.IsOutpost)
                return d.Tile == room.Tile || d.Tile == lastCpTile || d.InShip;
            if (room.Layout.Crew == InteriorCrew.Residents) return d.Tile == room.Tile && !d.InShip;
            if (!dayOffIds.Contains(d.ColonistId)) return false;
            if (d.State == ColonistState.Resting || d.State == ColonistState.Sick) return false;
            return d.State != ColonistState.Operating || MainGameWorkday.OffDuty;
        }

        /// <summary>
        /// While a building cutaway is open, the colonists housed there (indoor, settled, on its tile) leave their hidden spot and
        /// show inside in the indoor jumpsuit, each on their own berth, stool or floor spot (kept until they leave or the view
        /// reopens). Closing the view, or a colonist heading out, puts things back exactly as before.
        /// </summary>
        void UpdateBuildingInterior(float dt)
        {
            var room = BuildingInterior3D.Open;
            bool cmdRoom = room != null && room.Layout is CommandCenterInteriorLayout && MainGameOutpostHub.IsOutpost;
            // 2026-12-20 (Brian t1381u): the outpost Command Center room can show with no board tile; its crew are matched by the
            // Command Post tile instead, so do not require room.Tile there.
            bool live = room != null && room.IsShown && (room.Tile >= 0 || cmdRoom) && room.Layout != null;
            habTaken.Clear();
            dayOffIds.Clear();
            if (live && room.Layout.Crew == InteriorCrew.CommonsDayOff && lastColony != null)
                foreach (var c in lastColony.Roster) if (c.CommonsDayOff) dayOffIds.Add(c.Id);
            if (live)
                foreach (var d in dots.Values)
                    if (d.InHab && d.HabSerial == room.Serial && d.HabSpot >= 0 && (ShowsIn(d, room) || d.ColonistId == ControlledId)) habTaken.Add(d.HabSpot);
            foreach (var d in dots.Values)
            {
                if (d.T == null) continue;
                if (d.ColonistId == ControlledId && d.InHab && live) continue; // HGW-186: player is walking this colonist inside the open room
                if (!live || !ShowsIn(d, room)) { if (d.InHab) LeaveBuilding(d); continue; }
                if (!d.InHab || d.HabSerial != room.Serial || d.HabSpot < 0)
                {
                    int spot = PickSpot(d, room.Layout, dt > 0f);
                    if (spot < 0) { if (d.InHab) LeaveBuilding(d); continue; } // more crew than places: stays out of sight
                    habTaken.Add(spot);
                    d.HabSpot = spot;
                    d.HabSerial = room.Serial;
                    d.InHab = true;
                    ClearPose(d);
                }
                PlaceInBuilding(d, room, dt);
            }
        }

        int PickSpot(Dot d, IBuildingInteriorLayout layout, bool clockRunning)
        {
            bool bed = d.State == ColonistState.Resting || d.State == ColonistState.Sick
                || (d.HasBrain && (d.Behaviour.Aboard == ColonistAboardSpot.Bunks || d.Behaviour.Aboard == ColonistAboardSpot.RestBay));
            foreach (int i in layout.SpotOrder(bed, clockRunning))
                if (!habTaken.Contains(i)) return i;
            return -1;
        }

        void PlaceInBuilding(Dot d, BuildingInterior3D room, float dt)
        {
            var spot = room.Layout.Spot(d.HabSpot);
            Transform root = room.Root;
            d.Elevated = true;
            SetJumpsuit(d, true);
            d.T.position = root.TransformPoint(spot.Pos) + Vector3.up * DotLift;
            d.ShipPath.Clear();
            d.ShipFaced = true;
            if (spot.IsSeat)
            {
                if (!d.SeatValid || d.Seat.Index != d.HabSpot || d.Seat.Pose != spot.Pose)
                {
                    d.Seat = spot.ToSeat(d.HabSpot);
                    d.SeatValid = true;
                    d.PoseVals = spot.Pose == SeatPose.Lie ? ColonistPoseMath.Lie(d.Seat) : ColonistPoseMath.Sit(d.Seat);
                }
                UpdatePose(d, root);
                if (d.PoseWant == spot.Pose && (d.PoseShown != spot.Pose || dt <= 0f))
                {
                    // HGW-189: start already seated/lying on furniture instead of standing up through the chair/bunk.
                    d.PoseShown = spot.Pose;
                    d.PoseW = 1f;
                    if (d.Body != null)
                    {
                        if (spot.Pose == SeatPose.Lie)
                        {
                            d.StandRot = Quaternion.Euler(0f, d.PoseYaw, 0f);
                            d.Body.position = d.T.position + d.LieOffsetW;
                            d.Body.rotation = d.LieRotW;
                            d.LieOverride = true;
                        }
                        else
                        {
                            d.Body.rotation = Quaternion.Euler(0f, d.PoseYaw, 0f);
                            d.BodyOff = d.PoseVals.BodyOff;
                            d.FaceYaw = d.PoseYaw;
                            d.FaceSeen = true;
                        }
                    }
                }
            }
            else
            {
                d.SeatValid = false;
                d.PoseWant = SeatPose.None;
                Vector3 fw = root.TransformDirection(spot.Facing);
                fw.y = 0f;
                if (fw.sqrMagnitude > 1e-8f)
                {
                    d.FaceYaw = Quaternion.LookRotation(fw.normalized, Vector3.up).eulerAngles.y;
                    d.FaceSeen = true;
                    if (dt <= 0f && d.Body != null) d.Body.rotation = Quaternion.Euler(0f, d.FaceYaw, 0f);
                }
            }
            SetDotShown(d, true);
            if (d.SuitParts != null) ColonistJumpsuit.Apply(d.R, d.SuitParts, d.R.enabled, d.JumpsuitOn);
        }

        void LeaveBuilding(Dot d)
        {
            d.InHab = false;
            d.HabSpot = -1;
            d.HabSerial = -1;
            if (d.InShip)
            {
                // Aboard the Starship (moved there, or shown in the Commons from aboard): its deck code re-seats them next frame.
                if (d.LieOverride && d.Body != null) { d.Body.rotation = d.StandRot; d.LieOverride = false; }
                ClearPose(d);
                d.ShipVer = int.MinValue;
                return;
            }
            d.Elevated = false;
            if (d.LieOverride && d.Body != null) { d.Body.rotation = d.StandRot; d.LieOverride = false; }
            ClearPose(d);
            if (d.JumpsuitOn) SetJumpsuit(d, false);
            // Still at home: back to the hidden indoor spot, out of sight as before the view opened.
            if (d.Progress >= 1f && d.Indoor && d.LiftWay < 0 && !d.PendingEnter)
            {
                d.T.position = d.To;
                SetDotShown(d, false);
            }
        }


        /// <summary>
        /// PK 42D v2 + HGW-340: fitted jumpsuit indoors, and progressive 3-stage outdoor transition
        /// (Stage 0 Full EVA -> Stage 1 Light Thermal Workwear + Breather Mask -> Stage 2 Shirtsleeve).
        /// </summary>
        static void SetJumpsuit(Dot d, bool on)
        {
            if (d.Body == null || d.R == null) return;
            bool wantJumpsuit = on
                ? ColonistJumpsuit.WearsJumpsuitForAtmosphere(d.InShip, d.InHab, d.OutdoorSuitStage)
                : ColonistJumpsuit.WearsJumpsuitForAtmosphere(false, false, d.OutdoorSuitStage);
            bool wantBreather = ColonistJumpsuit.WearsBreatherMask(d.InShip, d.InHab, d.OutdoorSuitStage);
            var baseMat = d.R.sharedMaterials.Length > 0 ? d.R.sharedMaterials[0] : null;
            if (wantJumpsuit && d.SuitParts == null)
                d.SuitParts = ColonistJumpsuit.Build(d.Body, d.ColonistId, baseMat);
            if (wantBreather && d.BreatherParts == null)
                d.BreatherParts = ColonistJumpsuit.BuildBreatherGear(d.Body, baseMat);

            bool suitSynced = wantJumpsuit == d.JumpsuitOn
                && (d.SuitParts == null || d.SuitParts.Count == 0 || d.SuitParts[0] == null || d.SuitParts[0].enabled == (wantJumpsuit && d.R.enabled));
            bool breatherSynced = wantBreather == d.BreatherOn
                && (d.BreatherParts == null || d.BreatherParts.Count == 0 || d.BreatherParts[0] == null || d.BreatherParts[0].enabled == (wantBreather && d.R.enabled));
            if (suitSynced && breatherSynced) return;

            d.JumpsuitOn = wantJumpsuit;
            d.BreatherOn = wantBreather;
            ColonistJumpsuit.Apply(d.R, d.SuitParts, d.R.enabled, wantJumpsuit);
            ColonistJumpsuit.ApplyBreatherGear(d.BreatherParts, d.R.enabled, wantBreather);
        }

        void SyncAtmosphereSuits(MainGameColony colony)
        {
            if (colony == null) return;
            foreach (var d in dots.Values)
            {
                if (d.Body == null || d.R == null) continue;
                var stage = colony.EffectiveSuitStageForColonist(d.ColonistId);
                d.OutdoorSuitStage = stage;
                bool wantJumpsuit = ColonistJumpsuit.WearsJumpsuitForAtmosphere(d.InShip, d.InHab, stage);
                bool wantBreather = ColonistJumpsuit.WearsBreatherMask(d.InShip, d.InHab, stage);
                if (wantJumpsuit != d.JumpsuitOn || wantBreather != d.BreatherOn)
                    SetJumpsuit(d, wantJumpsuit);
            }
        }

        /// <summary>Wearing the indoor jumpsuit right now (tests and diagnostics).</summary>
        public bool WearsJumpsuit(int colonistId) => dots.TryGetValue(colonistId, out var d) && d.JumpsuitOn;

        bool CanChat(Dot d) =>
            d.T != null && d.R != null && d.R.enabled && d.HasBrain && d.Progress >= 1f && d.LiftWay < 0 && !d.PendingEnter
            && !d.Working && !d.Carrying && (!d.Elevated || d.InShip) && d.State != ColonistState.Surveying && d.State != ColonistState.Building
            && d.ColonistId != ControlledId && d.PoseWant != SeatPose.Lie;   // nobody chats from their bunk

        void EndChat(Dot d, float now)
        {
            if (d.ChatWith < 0) return;
            float r = Frac(d.ColonistId * 0.31f + now * 0.013f);
            d.ChatCooldown = now + Mathf.Lerp(25f, 45f, r);
            d.ChatWith = -1;
        }

        void UpdateChats(float now)
        {
            socialScratch.Clear();
            foreach (var d in dots.Values)
            {
                if (d.ChatWith >= 0)
                {
                    bool keep = now < d.ChatUntil && CanChat(d) && dots.TryGetValue(d.ChatWith, out var m) && m.ChatWith == d.ColonistId && CanChat(m);
                    if (!keep) EndChat(d, now);
                    continue;
                }
                if (CanChat(d) && d.Chatty && now >= d.ChatCooldown) socialScratch.Add(d);
            }
            for (int i = 0; i < socialScratch.Count; i++)
            {
                var a = socialScratch[i];
                if (a.ChatWith >= 0) continue;
                for (int j = i + 1; j < socialScratch.Count; j++)
                {
                    var b = socialScratch[j];
                    if (b.ChatWith >= 0 || !MainGameColonistBrain.WantsChat(a.Behaviour, b.Behaviour)) continue;
                    Vector3 off = a.T.position - b.T.position;
                    off.y = 0f;
                    if (off.sqrMagnitude > ChatRangeUnits * ChatRangeUnits) continue;
                    float len = Mathf.Lerp(4f, 8f, Frac((a.ColonistId * 7 + b.ColonistId * 3) * 0.137f + now * 0.01f));
                    a.ChatWith = b.ColonistId; b.ChatWith = a.ColonistId;
                    a.ChatUntil = b.ChatUntil = now + len;
                    break;
                }
            }
        }

        void UpdateCues(bool outpaced)
        {
            var cam = PlayerInput.Instance != null && PlayerInput.Instance.GameplayCamera != null ? PlayerInput.Instance.GameplayCamera : Camera.main;
            foreach (var d in dots.Values)
            {
                string want = null;
                bool chat = false;
                if (!outpaced && d.HasBrain && d.T != null && d.R != null && d.R.enabled && d.Body != null)
                {
                    want = MainGameColonistBrain.CueText(d.Behaviour, d.PendingEnter || d.LiftWay == 1);
                    if (want == null && d.ChatWith >= 0) { want = MainGameColonistBrain.ChatCue; chat = true; }
                }
                if (want == null)
                {
                    if (d.CueRoot != null && d.CueRoot.activeSelf) d.CueRoot.SetActive(false);
                    continue;
                }
                if (d.CueRoot == null) CreateCue(d);
                if (!d.CueRoot.activeSelf) d.CueRoot.SetActive(true);
                if (d.CueShown != want)
                {
                    d.CueShown = want;
                    d.CueText.text = want;
                    d.CueText.color = chat ? new Color(0.12f, 0.16f, 0.24f, 1f) : new Color(1f, 0.86f, 0.2f, 1f);
                    d.CuePlate.color = chat ? new Color(0.92f, 0.95f, 1f, 0.9f) : new Color(0.16f, 0.03f, 0.02f, 0.88f);
                    d.CueRoot.GetComponent<RectTransform>().sizeDelta = new Vector2(Mathf.Max(70f, 17f * want.Length + 26f), 34f);
                }
                Vector3 head = d.Body.position + Vector3.up * 0.98f;
                d.CueRoot.transform.position = head;
                if (cam != null)
                {
                    d.CueRoot.transform.rotation = cam.transform.rotation;
                    float dist = Vector3.Distance(cam.transform.position, head);
                    d.CueRoot.transform.localScale = Vector3.one * (CueCanvasScale * Mathf.Clamp(dist / 6f, 0.8f, 6f));
                }
                KeepCueInsideHull(d);
            }
        }

        /// <summary>Brian (2026-12-15): on the raised flight deck the chat bubble above a colonist's head stuck out through the hull in the All Decks view.
        /// While the ship cutaway is open, a cue of someone aboard that would poke out is shrunk and set forward of the crew, over the cockpit windows,
        /// so it stays inside the hull and does not cover the people.</summary>
        static readonly Vector3[] cueCorners = new Vector3[4];
        const float CueBesideScale = 0.42f;
        const float CueBesideX = 8.55f;
        const float CueBesideY = 7.35f;
        static void KeepCueInsideHull(Dot d)
        {
            var inside = MainGameStarshipInterior.Current;
            if (inside == null || !MainGameStarshipInterior.IsOpen || !d.InShip) return;
            var rt = d.CueRoot.GetComponent<RectTransform>();
            rt.GetWorldCorners(cueCorners);
            float top = cueCorners[0].y;
            for (int i = 1; i < 4; i++) top = Mathf.Max(top, cueCorners[i].y);
            Vector3 ship = inside.ToShip(d.CueRoot.transform.position);
            float rim = GameDevTV.RTS.Units.StarshipCommandPostMesh.AxisY + GameDevTV.RTS.Units.StarshipCommandPostMesh.RadiusAt(ship.x) * Mathf.Sin(52f * Mathf.Deg2Rad) - 0.08f;
            float rimWorldY = inside.ToWorld(new Vector3(ship.x, rim, ship.z)).y;
            if (top <= rimWorldY) return;
            d.CueRoot.transform.localScale *= CueBesideScale;
            var cam = Camera.main;
            float side = cam != null && inside.ToShip(cam.transform.position).z > 0f ? 1f : -1f;
            d.CueRoot.transform.position = inside.ToWorld(new Vector3(CueBesideX, CueBesideY, side * 3.2f));
        }

        void CreateCue(Dot d)
        {
            var root = new GameObject("ColonistCue_" + d.ColonistId);
            root.transform.SetParent(dotsRoot, false);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 40;
            root.GetComponent<RectTransform>().sizeDelta = new Vector2(120f, 34f);
            root.transform.localScale = Vector3.one * CueCanvasScale;
            var plateGo = new GameObject("Plate");
            plateGo.transform.SetParent(root.transform, false);
            var plate = plateGo.AddComponent<UnityEngine.UI.Image>();
            plate.raycastTarget = false;
            var prt = plate.rectTransform;
            prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one; prt.offsetMin = Vector2.zero; prt.offsetMax = Vector2.zero;
            var textGo = new GameObject("Text");
            textGo.transform.SetParent(root.transform, false);
            var tmp = textGo.AddComponent<TMPro.TextMeshProUGUI>();
            tmp.fontSize = 24f;
            tmp.fontStyle = TMPro.FontStyles.Bold;
            tmp.alignment = TMPro.TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            var font = Resources.Load<TMPro.TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
            if (font != null) tmp.font = font;
            var trt = tmp.rectTransform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;
            d.CueRoot = root;
            d.CueText = tmp;
            d.CuePlate = plate;
            d.CueShown = null;
        }

        // ── PK 42B: real floor, slope and obstacle sensing for outdoor walkers (visual layer; sim timing untouched) ──

        /// <summary>Kill switch for the steered walk (false = the old straight glide).</summary>
        public static bool SteerEnabled = true;
        /// <summary>Starship footprint margin for the look-ahead probes (world units, ~0.25 m).</summary>
        const float SteerHullMargin = 0.1f;
        const float FootprintRefreshSeconds = 2f;
        readonly List<WalkFootprint> footprints = new List<WalkFootprint>();
        readonly List<(int id, Vector3 pos)> steerPeople = new List<(int, Vector3)>();
        readonly List<Vector3> steerOthers = new List<Vector3>();
        float nextFootprintRefresh;
        Transform steerCp;
        MainGameWalkSteering.GroundFn steerGround;
        MainGameWalkSteering.BlockedFn steerHull;

        /// <summary>Finished-building footprints the walkers steer round (read-only copy for tests and diagnostics).</summary>
        public IReadOnlyList<WalkFootprint> WalkFootprints => footprints;

        void PrepareSteering()
        {
            if (!SteerEnabled) return;
            steerGround ??= p => PadGround(p, ColonyTileGrid.SampleGroundY(p));
            steerHull ??= p => steerCp != null && GameDevTV.RTS.Units.StarshipCommandPostMesh.InsideVisualFootprint(steerCp, p, SteerHullMargin);
            var cp = CpVisual();
            steerCp = cp != null && GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship ? cp : null;
            if (Time.unscaledTime >= nextFootprintRefresh)
            {
                nextFootprintRefresh = Time.unscaledTime + FootprintRefreshSeconds;
                RefreshFootprints(cp);
            }
            steerPeople.Clear();
            foreach (var d in dots.Values)
                if (d.T != null && d.R != null && d.R.enabled && !d.Indoor && !d.Elevated && d.LiftWay < 0)
                    steerPeople.Add((d.ColonistId, d.T.position));
        }

        static readonly List<MeshRenderer> footprintRendererScratch = new();

        void RefreshFootprints(Transform cp)
        {
            footprints.Clear();
            var activeBuildings = GameDevTV.RTS.Units.BaseBuilding.ActiveBuildings;
            for (int bi = 0; bi < activeBuildings.Count; bi++)
            {
                var bb = activeBuildings[bi];
                if (bb == null || !bb.isActiveAndEnabled) continue;
                if (cp != null && (bb.transform == cp || cp.IsChildOf(bb.transform) || bb.transform.IsChildOf(cp))) continue;
                if (bb.BuildingSO != null && bb.BuildingSO.Name.IndexOf("Command Post", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                // PK 56: under-construction sites count too (their meshes are hidden until built, builders walk in because
                // a goal inside a footprint is allowed to enter it).
                bool building = bb.TryGetComponent<MainGameConstruction>(out var job) && !job.IsFinished;
                float baseY = bb.transform.position.y;
                bool any = false;
                Bounds b = default;
                footprintRendererScratch.Clear();
                bb.GetComponentsInChildren(false, footprintRendererScratch);
                for (int ri = 0; ri < footprintRendererScratch.Count; ri++)
                {
                    var r = footprintRendererScratch[ri];
                    if (r == null || (!r.enabled && !building)) continue;
                    var rb = r.bounds;
                    string rn = r.gameObject.name;
                    bool moundPart = rn == MainGameRegolithBurialVisuals.MoundName;
                    if (!moundPart && rb.min.y > baseY + 1.2f) continue; // floating labels, markers
                    // HGW-417: an active regolith burial mound is solid ground colonists walk round, whatever its height.
                    if (!moundPart && rn.IndexOf("label", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || rn.IndexOf("canvas", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || rn.IndexOf("marker", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || rn.IndexOf("cable", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || rn.IndexOf("selection", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    // PK 56: large buildings (wider than 12 units) are kept; only long thin strips (cables, tubes) are skipped.
                    if ((rb.size.x > 12f || rb.size.z > 12f) && Mathf.Min(rb.size.x, rb.size.z) < 1.5f) continue;
                    if (!any) { b = rb; any = true; } else b.Encapsulate(rb);
                }
                if (!any) continue;
                EncapsulateBurialMound(bb.transform, ref b);
                // PK 56: the whole building footprint (was clamped to 2.4 half-extents, 4.8 x 4.8). Walkers keep their body
                // radius clear of it, and a goal inside it (the building's own door / work spot) may still enter.
                footprints.Add(new WalkFootprint(b.center, b.extents.x, b.extents.z));
            }
            // HGW-417: the Starship's full-coverage burial mound (and its airlock tunnel) is an obstacle too.
            if (cp != null)
            {
                var sm = FindBurialMound(cp);
                if (sm != null && TryRendererBounds(sm, out Bounds sb))
                    footprints.Add(new WalkFootprint(sb.center, sb.extents.x, sb.extents.z));
            }
        }

        static Transform FindBurialMound(Transform root)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                var c = root.GetChild(i);
                if (c.name == MainGameRegolithBurialVisuals.MoundName && c.gameObject.activeInHierarchy) return c;
            }
            return null;
        }

        static bool TryRendererBounds(Transform t, out Bounds b)
        {
            b = default;
            bool any = false;
            footprintRendererScratch.Clear();
            t.GetComponentsInChildren(false, footprintRendererScratch);
            for (int i = 0; i < footprintRendererScratch.Count; i++)
            {
                var r = footprintRendererScratch[i];
                if (r == null || !r.enabled || r is ParticleSystemRenderer) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any;
        }

        static void EncapsulateBurialMound(Transform root, ref Bounds b)
        {
            var m = FindBurialMound(root);
            if (m != null && TryRendererBounds(m, out Bounds mb)) b.Encapsulate(mb);
        }

        // ── HGW-417 (Brian 2026-12-30): operating colonists stood inside building walls (Kenji Sato in the Atmosphere
        // Processor). Outdoor standing spots are pushed out past the building's real XZ bounds, including its active
        // regolith burial mound, with clear space around the colonist. ──

        /// <summary>Clearance from a building / mound edge to the colonist's centre (~0.75 m).</summary>
        const float StandClearUnits = 0.30f;

        bool InsideSolid(Vector3 p, float clear)
        {
            for (int i = 0; i < footprints.Count; i++)
                if (footprints[i].Contains(p, clear)) return true;
            return steerCp != null && GameDevTV.RTS.Units.StarshipCommandPostMesh.InsideVisualFootprint(steerCp, p, clear);
        }

        Vector3 PushOutsideSolids(Vector3 p)
        {
            float g = StandClearUnits;
            if (!InsideSolid(p, g)) return p;
            // Neighbouring buildings can overlap once clearance is added (Atmosphere Processor beside a Habitat), so
            // pushing out of one footprint can land inside the next. Pick the nearest candidate exit (a side of any
            // nearby footprint, or a ring sample) that is clear of every solid.
            Vector3 best = p;
            float bestD = float.MaxValue;
            bool found = false;
            const float eps = 0.02f;
            for (int i = 0; i < footprints.Count; i++)
            {
                var f = footprints[i];
                if (!f.Contains(p, g + 3f)) continue;
                for (int side = 0; side < 4; side++)
                {
                    Vector3 c = p;
                    if (side == 0) c.x = f.MinX - g - eps;
                    else if (side == 1) c.x = f.MaxX + g + eps;
                    else if (side == 2) c.z = f.MinZ - g - eps;
                    else c.z = f.MaxZ + g + eps;
                    ConsiderExit(p, c, g, ref best, ref bestD, ref found);
                }
            }
            if (steerCp != null)
            {
                Vector3 dir = p - steerCp.position;
                dir.y = 0f;
                dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward;
                Vector3 c = p;
                for (int k = 0; k < 80 && InsideSolid(c, g); k++) c += dir * 0.1f;
                ConsiderExit(p, c, g, ref best, ref bestD, ref found);
            }
            for (float r = 0.25f; r <= 6f && (!found || r < bestD); r += 0.25f)
            {
                for (int k = 0; k < 24; k++)
                {
                    float a = k * Mathf.PI * 2f / 24f;
                    Vector3 c = p + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    ConsiderExit(p, c, g, ref best, ref bestD, ref found);
                }
            }
            return found ? best : p;
        }

        void ConsiderExit(Vector3 from, Vector3 c, float g, ref Vector3 best, ref float bestD, ref bool found)
        {
            if (InsideSolid(c, g)) return;
            float dx = c.x - from.x, dz = c.z - from.z;
            float d = dx * dx + dz * dz;
            if (d < bestD) { bestD = d; best = c; found = true; }
        }

        void RefreshSolidsForStanding()
        {
            var cp = CpVisual();
            steerCp = cp != null && GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship ? cp : null;
            if (Time.unscaledTime >= nextFootprintRefresh || footprints.Count == 0)
            {
                nextFootprintRefresh = Time.unscaledTime + FootprintRefreshSeconds;
                RefreshFootprints(cp);
            }
        }

        /// <summary>Settled outdoor colonists (placed by a snap / load, or left inside when a mound grew) step out of solids.</summary>
        void PushSettledOutOfSolids()
        {
            if (footprints.Count == 0 && steerCp == null) return;
            foreach (var d in dots.Values)
            {
                if (d.T == null || !d.Placed || d.Indoor || d.Progress < 1f || d.LiftWay >= 0 || d.PendingEnter || d.Elevated) continue;
                if (d.ColonistId == ControlledId) continue;
                if (d.R != null && !d.R.enabled) continue;
                Vector3 p = d.T.position;
                if (!InsideSolid(p, StandClearUnits * 0.5f)) continue;
                Vector3 q = PushOutsideSolids(p);
                q.y = PadGround(q, ColonyTileGrid.SampleGroundY(q)) + DotLift;
                d.T.position = q;
                d.From = d.To = q;
            }
        }

        void PlanRoute(Dot d)
        {
            d.Via.Clear();
            d.ViaAt = 0;
            d.RouteTo = d.To;
            Vector3 from = d.T != null ? d.T.position : d.From;
            if (steerCp != null)
                GameDevTV.RTS.Units.StarshipCommandPostMesh.RouteAroundHull(steerCp, from, d.To, d.Via,
                    GameDevTV.RTS.Units.StarshipCommandPostMesh.RouteClearWorld, visualFootprint: true);
            RouteAroundBuildings(from, d.To, d.Via); // PK 56: detour round building footprints too, not just the hull
            if (PreferCampPaths(from, d.To, d.Via)) RouteAroundBuildings(from, d.To, d.Via); // HGW-358: colonists prefer built camp paths
            // Walk time matches the detour (PK 41/42B), not the straight chord — otherwise SteerGiveUp cuts through the ship.
            float pace = d.PendingEnter ? Mathf.Clamp(d.BrainPace, 0.5f, 1f) : 1f;
            float remain = RouteFlatLength(from, d.Via, d.To) / (VisualWalkSpeed * pace);
            d.Duration = Mathf.Max(0.4f, d.SteerT + remain);
        }

        /// <summary>
        /// HGW-358: path preference. If built camp paths near the start and the goal are joined by a path chain, and
        /// walking start → path → goal is no more than 45% longer than the planned route, route along the paths.
        /// </summary>
        bool PreferCampPaths(Vector3 from, Vector3 to, List<Vector3> via)
        {
            var ctrl = MainGameController.Instance;
            var col = ctrl != null ? ctrl.Colony : null;
            if (col == null || col.BuiltCampPathCount() == 0) return false;
            if (!ctrl.TryGetExistingTileIndex(from, out int a) || !ctrl.TryGetExistingTileIndex(to, out int b) || a == b) return false;
            int entry = NearestPathTile(ctrl, col, a, 2);
            int exit = NearestPathTile(ctrl, col, b, 2);
            if (entry < 0 || exit < 0) return false;
            var chain = PathChain(col, entry, exit);
            if (chain == null || chain.Count == 0) return false;
            var cand = new List<Vector3>();
            foreach (int t in chain)
                if (MainGameCampPathVisuals.TryTileCenter(ctrl, t, out Vector3 c)) { c.y = from.y; cand.Add(c); }
            if (cand.Count == 0) return false;
            float planned = RouteFlatLength(from, via, to);
            float routed = RouteFlatLength(from, cand, to);
            if (routed > planned * 1.45f + 0.5f) return false;
            via.Clear();
            via.AddRange(cand);
            return true;
        }

        static int NearestPathTile(MainGameController ctrl, MainGameColony col, int tile, int maxDist)
        {
            int best = -1, bestD = int.MaxValue;
            foreach (var t in col.Board.Tiles)
            {
                if (!t.CampPath) continue;
                int dd = col.Dist(tile, t.Index);
                if (dd <= maxDist && dd < bestD) { bestD = dd; best = t.Index; }
            }
            return best;
        }

        static List<int> PathChain(MainGameColony col, int start, int goal)
        {
            var prev = new Dictionary<int, int> { [start] = -1 };
            var q = new Queue<int>();
            q.Enqueue(start);
            var nb = new List<int>();
            while (q.Count > 0)
            {
                int u = q.Dequeue();
                if (u == goal) break;
                col.CampPathNeighbors(u, nb);
                foreach (int v in nb)
                {
                    if (!col.HasCampPath(v) || prev.ContainsKey(v)) continue;
                    prev[v] = u;
                    q.Enqueue(v);
                }
            }
            if (!prev.ContainsKey(goal)) return null;
            var chain = new List<int>();
            for (int c = goal; c >= 0; c = prev[c]) chain.Add(c);
            chain.Reverse();
            return chain;
        }

        const float BuildingClearUnits = MainGameWalkSteering.BodyRadiusUnits + 0.14f;
        readonly List<Vector3> routeScratch = new List<Vector3>();
        readonly List<Vector3> routeOut = new List<Vector3>();

        /// <summary>PK 56: true when the flat segment a→b crosses the footprint grown by <paramref name="grow"/>.</summary>
        static bool SegmentHitsFootprint(Vector3 a, Vector3 b, WalkFootprint f, float grow)
        {
            float minX = f.MinX - grow, maxX = f.MaxX + grow, minZ = f.MinZ - grow, maxZ = f.MaxZ + grow;
            float t0 = 0f, t1 = 1f;
            float dx = b.x - a.x, dz = b.z - a.z;
            if (!ClipSeg(-dx, a.x - minX, ref t0, ref t1)) return false;
            if (!ClipSeg(dx, maxX - a.x, ref t0, ref t1)) return false;
            if (!ClipSeg(-dz, a.z - minZ, ref t0, ref t1)) return false;
            if (!ClipSeg(dz, maxZ - a.z, ref t0, ref t1)) return false;
            return true;
        }

        static bool ClipSeg(float p, float q, ref float t0, ref float t1)
        {
            if (Mathf.Abs(p) < 1e-7f) return q >= 0f;
            float r = q / p;
            if (p < 0f)
            {
                if (r > t1) return false;
                if (r > t0) t0 = r;
            }
            else
            {
                if (r < t0) return false;
                if (r < t1) t1 = r;
            }
            return true;
        }

        bool FootprintBlocks(WalkFootprint f, Vector3 a, Vector3 b, float grow)
        {
            // The building the walker starts in or is going to is not an obstacle for this leg (it exits / enters it).
            if (RouteEndExempt(f, a) || RouteEndExempt(f, b)) return false;
            if (f.Contains(a, MainGameWalkSteering.BodyRadiusUnits) || f.Contains(b, MainGameWalkSteering.BodyRadiusUnits)) return true;
            return SegmentHitsFootprint(a, b, f, grow);
        }

        /// <summary>Index of the first footprint blocking segment a→b, or -1.</summary>
        int FirstBlockingFootprint(Vector3 a, Vector3 b, float grow)
        {
            for (int i = 0; i < footprints.Count; i++)
                if (FootprintBlocks(footprints[i], a, b, grow)) return i;
            return -1;
        }

        Vector3 routeFrom, routeTo;

        /// <summary>An end of a candidate leg that may sit inside a building: the walker's own start or its destination.</summary>
        bool RouteEndExempt(WalkFootprint f, Vector3 p) =>
            (SameFlat(p, routeFrom) || SameFlat(p, routeTo))
            && (f.Contains(routeFrom, MainGameWalkSteering.BodyRadiusUnits) || f.Contains(routeTo, MainGameWalkSteering.BodyRadiusUnits))
            && (f.Contains(p, MainGameWalkSteering.BodyRadiusUnits));

        static bool SameFlat(Vector3 a, Vector3 b) => Mathf.Abs(a.x - b.x) < 1e-4f && Mathf.Abs(a.z - b.z) < 1e-4f;

        bool SegmentClearOfBuildings(Vector3 a, Vector3 b, float grow, int skip = -1)
        {
            for (int i = 0; i < footprints.Count; i++)
            {
                if (i == skip) continue;
                var f = footprints[i];
                // A corner that lands inside another building is never clear.
                if ((f.Contains(a, MainGameWalkSteering.BodyRadiusUnits) && !RouteEndExempt(f, a))
                    || (f.Contains(b, MainGameWalkSteering.BodyRadiusUnits) && !RouteEndExempt(f, b))) return false;
                // Only the walker's own start / destination building may be left or entered.
                if (SegmentHitsFootprint(a, b, f, grow) && !RouteEndExempt(f, a) && !RouteEndExempt(f, b)) return false;
            }
            return steerCp == null || steerHull == null || !SegmentHitsHullSamples(a, b);
        }

        bool SegmentHitsHullSamples(Vector3 a, Vector3 b)
        {
            for (int k = 1; k < 6; k++)
            {
                Vector3 p = Vector3.Lerp(a, b, k / 6f);
                if (steerHull(p)) return true;
            }
            return false;
        }

        /// <summary>
        /// PK 56: inserts corner waypoints so each leg of from → via → to goes round building footprints.
        /// Bounded (at most 6 detours per leg) and only run when a route is planned, not per frame.
        /// </summary>
        void RouteAroundBuildings(Vector3 from, Vector3 to, List<Vector3> via)
        {
            if (footprints.Count == 0) return;
            routeFrom = from;
            routeTo = to;
            routeScratch.Clear();
            routeScratch.Add(from);
            for (int i = 0; i < via.Count; i++) routeScratch.Add(via[i]);
            routeScratch.Add(to);
            routeOut.Clear();
            for (int i = 0; i < routeScratch.Count - 1; i++)
            {
                DetourLeg(routeScratch[i], routeScratch[i + 1], 0);
                if (i + 1 < routeScratch.Count - 1) routeOut.Add(routeScratch[i + 1]);
            }
            via.Clear();
            for (int i = 0; i < routeOut.Count; i++) via.Add(routeOut[i]);
        }

        /// <summary>Appends the waypoints needed to get from a to b round buildings (not b itself) to routeOut.</summary>
        void DetourLeg(Vector3 a, Vector3 b, int depth)
        {
            int hit = FirstBlockingFootprint(a, b, MainGameWalkSteering.BodyRadiusUnits);
            if (hit < 0 || depth >= 4) return;
            var f = footprints[hit];
            float c = BuildingClearUnits;
            float x0 = f.MinX - c, x1 = f.MaxX + c, z0 = f.MinZ - c, z1 = f.MaxZ + c;
            // Two ways round: the low-z side or the high-z side, and the low-x / high-x side. Pick the shortest clear one.
            float bestLen = float.PositiveInfinity;
            int bestKind = -1;
            for (int kind = 0; kind < 4; kind++)
            {
                CornerPair(kind, x0, x1, z0, z1, a.y, out Vector3 c1, out Vector3 c2);
                if (!LegClear(a, c1, hit) || !LegClear(c1, c2, hit) || !LegClear(c2, b, hit)) continue;
                float len = Flat(a, c1) + Flat(c1, c2) + Flat(c2, b);
                if (len < bestLen) { bestLen = len; bestKind = kind; }
            }
            if (bestKind < 0)
            {
                // No clear two-corner way (tight gaps): take the shortest corner pair anyway; steering handles the rest.
                for (int kind = 0; kind < 4; kind++)
                {
                    CornerPair(kind, x0, x1, z0, z1, a.y, out Vector3 c1, out Vector3 c2);
                    float len = Flat(a, c1) + Flat(c1, c2) + Flat(c2, b);
                    if (len < bestLen) { bestLen = len; bestKind = kind; }
                }
            }
            CornerPair(bestKind, x0, x1, z0, z1, a.y, out Vector3 p1, out Vector3 p2);
            bool same = (p1 - p2).sqrMagnitude < 1e-6f;
            DetourLeg(a, p1, depth + 1);
            routeOut.Add(p1);
            if (!same)
            {
                DetourLeg(p1, p2, depth + 1);
                routeOut.Add(p2);
                DetourLeg(p2, b, depth + 1);
            }
            else DetourLeg(p1, b, depth + 1);
        }

        bool LegClear(Vector3 a, Vector3 b, int skip) => SegmentClearOfBuildings(a, b, MainGameWalkSteering.BodyRadiusUnits * 0.5f, skip)
            && !SegmentHitsFootprint(a, b, footprints[skip], MainGameWalkSteering.BodyRadiusUnits * 0.5f);

        static void CornerPair(int kind, float x0, float x1, float z0, float z1, float y, out Vector3 c1, out Vector3 c2)
        {
            switch (kind)
            {
                case 0: c1 = new Vector3(x0, y, z0); c2 = new Vector3(x1, y, z0); break; // south side
                case 1: c1 = new Vector3(x0, y, z1); c2 = new Vector3(x1, y, z1); break; // north side
                case 2: c1 = new Vector3(x0, y, z0); c2 = new Vector3(x0, y, z1); break; // west side
                default: c1 = new Vector3(x1, y, z0); c2 = new Vector3(x1, y, z1); break; // east side
            }
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            float dx = b.x - a.x, dz = b.z - a.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        static float RouteFlatLength(Vector3 from, List<Vector3> via, Vector3 to)
        {
            float len = 0f;
            Vector3 prev = from;
            if (via != null)
                for (int i = 0; i < via.Count; i++)
                {
                    float dx = via[i].x - prev.x, dz = via[i].z - prev.z;
                    len += Mathf.Sqrt(dx * dx + dz * dz);
                    prev = via[i];
                }
            float ex = to.x - prev.x, ez = to.z - prev.z;
            return len + Mathf.Sqrt(ex * ex + ez * ez);
        }

        /// <summary>
        /// PK 56: one steered move, split into sub-steps no longer than half the look-ahead probe so a long frame step
        /// (high sim speed, hitches) cannot hop over a building footprint. No allocations.
        /// </summary>
        Vector3 SteeredStep(Vector3 pos, Vector3 target, float step, List<Vector3> others, ref int side)
        {
            const float maxSub = MainGameWalkSteering.ProbeUnits * 0.5f;
            if (step <= maxSub)
                return MainGameWalkSteering.Step(pos, target, step, steerGround, steerHull, footprints, others, ref side);
            int n = Mathf.Clamp(Mathf.CeilToInt(step / maxSub), 1, 16);
            float sub = step / n;
            Vector3 cur = pos;
            for (int i = 0; i < n; i++)
            {
                Vector3 next = MainGameWalkSteering.Step(cur, target, sub, steerGround, steerHull, footprints, others, ref side);
                bool done = (next - target).sqrMagnitude < 1e-8f;
                cur = next;
                if (done) break;
            }
            return cur;
        }

        /// <summary>
        /// One frame of a steered walk at 1 m/s: follow the footprint route, probe ahead for the ship, buildings, steep
        /// ground and other colonists. False for quick slot shuffles and 100x+ (those keep the straight glide).
        /// </summary>
        bool SteerWalk(Dot d, float dt, out Vector3 p)
        {
            p = default;
            // PK 56: short legs (<= 0.35 s) and 100x+ outpaced walks steer too, so they no longer glide straight through buildings.
            if (!SteerEnabled || d.T == null) { d.Steering = false; return false; }
            if (!d.Steering || d.Progress <= 0f)
            {
                d.Steering = true;
                d.SteerT = 0f;
                d.SteerGiveUp = false;
                PlanRoute(d);
            }
            else if ((d.RouteTo - d.To).sqrMagnitude > 1e-4f) PlanRoute(d);
            d.SteerT += dt;
            // Stuck too long: hurry along the planned via (never a straight cut through the hull / berm).
            if (d.SteerT > d.Duration * 2.5f + 8f) d.SteerGiveUp = true;
            Vector3 pos = d.T.position;
            bool onVia = d.ViaAt < d.Via.Count;
            Vector3 target = onVia ? d.Via[d.ViaAt] : d.To;
            float step = VisualWalkSpeed * dt * (d.PendingEnter ? d.BrainPace : 1f); // PK 42C: own pace on their own walk aboard only
            step *= MainGameCampPathVisuals.SpeedMultiplierAt(pos); // HGW-358: faster on built camp paths
            if (d.SteerGiveUp)
            {
                // PK 56: hurrying still steers round the hull and building footprints (it used to cut straight through buildings).
                p = SteeredStep(pos, target, step * 2f, null, ref d.SteerSide);
            }
            else
            {
                steerOthers.Clear();
                foreach (var o in steerPeople)
                    if (o.id != d.ColonistId && (o.pos - pos).sqrMagnitude < 1.5f) steerOthers.Add(o.pos);
                p = SteeredStep(pos, target, step, steerOthers, ref d.SteerSide);
            }
            float fx = p.x - target.x, fz = p.z - target.z;
            if (onVia && fx * fx + fz * fz < 0.3f * 0.3f) d.ViaAt++;
            float ex = p.x - d.To.x, ez = p.z - d.To.z;
            bool arrived = d.ViaAt >= d.Via.Count && ex * ex + ez * ez < 1e-6f;
            if (arrived) { p = d.To; d.Steering = false; }
            d.Progress = arrived ? 1f : Mathf.Clamp(d.SteerT / Mathf.Max(0.01f, d.Duration), 0.001f, 0.999f);
            return true;
        }

        // ── Volunteer build loop (Brian t64u). Visual only: the colonist's state, tile and the build timing are
        // read, never written. A Building colonist at a pad alternates building (hammer / weld) with hauling a
        // load from the site's material pile (MainGameBuildRiseVisual), at the low-g walk speed. ──

        void UpdateWork(float dt)
        {
            int ctl = ControlledId;
            bool onBreak = MainGameWorkday.OffDuty; // PK item 37: break, evening, night
            foreach (var d in dots.Values)
            {
                if (onBreak) // PK item 37: the crew rests where they stand until the break ends
                {
                    if (d.Working || d.Carrying || d.HaulLeg != 0) StopWork(d);
                    continue;
                }
                if (d.State == ColonistState.Idle && IsPodCrewDot(d)) continue; // PK item 49: UpdatePodCrew drives them
                bool eligible = d.State == ColonistState.Building && d.Placed && !d.Indoor && d.Tile >= 0
                                && d.ColonistId != ctl && d.T != null && d.Body != null;
                if (!eligible)
                {
                    if (d.HaulLeg != 0 && d.ColonistId != ctl && d.T != null && d.Placed && d.Progress < 1f)
                    {
                        // Left the build mid-haul without a new target yet: walk back to the pad spot.
                        Vector3 home = d.WorkHome;
                        StopWork(d);
                        StartLeg(d, home, 0);
                    }
                    else if (d.Working || d.Carrying || d.HaulLeg != 0)
                        StopWork(d);
                    continue;
                }
                if (d.Progress < 1f)
                {
                    if (d.HaulLeg == 0 && d.Working) { d.Working = false; SyncWorkProps(d); }
                    continue;
                }
                // Brian t419u: the cable crew works the cable end, pulls the next length out along the route, and
                // comes back to stake it down, so the player sees colonists laying the line.
                if (IsCableCrewDot(d) && MainGamePowerCableVisuals.TryGetCableWorkSpots(out Vector3 cableTip, out Vector3 cableAhead))
                {
                    UpdateCableWork(d, dt, cableTip, cableAhead);
                    continue;
                }
                switch (d.HaulLeg)
                {
                    case 0:
                        if (!d.Working) { d.Working = true; SyncWorkProps(d); }
                        d.WorkTimer -= dt;
                        if (d.WorkTimer > 0f) break;
                        if (MainGameBuildRiseVisual.TryGetSite(d.Tile, out _, out Vector3 pile))
                        {
                            d.WorkHome = d.T.position;
                            Vector3 toPad = d.WorkHome - pile;
                            toPad.y = 0f;
                            toPad = toPad.sqrMagnitude > 0.0001f ? toPad.normalized : Vector3.forward;
                            Vector3 side = Vector3.Cross(Vector3.up, toPad);
                            Vector3 spot = pile + toPad * 0.32f + side * (((d.ColonistId % 3) - 1) * 0.3f);
                            spot.y = pile.y + DotLift;
                            d.Working = false;
                            SyncWorkProps(d);
                            StartLeg(d, spot, 1);
                        }
                        else d.WorkTimer = 6f; // a repair (no pile): keep working
                        break;
                    case 1: // at the pile: pick the load up
                        d.WorkTimer -= dt;
                        if (d.WorkTimer > 0f) break;
                        d.Carrying = true;
                        SyncWorkProps(d);
                        StartLeg(d, d.WorkHome, 2);
                        break;
                    default: // back at the pad: set it down and build
                        d.Carrying = false;
                        d.HaulLeg = 0;
                        d.WorkTimer = 7f + Frac(d.ColonistId * 0.713f + d.AnimT * 0.05f) * 6f;
                        d.Working = true;
                        SyncWorkProps(d);
                        break;
                }
            }
        }

        static bool IsPodCrewDot(Dot d)
        {
            var ctrl = MainGameController.Instance;
            var col = ctrl != null ? ctrl.Colony : null;
            return col != null && col.IsPodCrewId(d.ColonistId);
        }

        /// <summary>
        /// PK item 49 (visual only, follows the sim's leg): cargo pod haulers walk from the Starship door to the pod, stand at it
        /// while unpacking (or dismantling the empty shell), and carry the crate back to the door. Released haulers go back
        /// aboard through RefreshTargets like any idle crew.
        /// </summary>
        void UpdatePodCrew(MainGameController ctrl, MainGameColony colony)
        {
            if (colony == null || ctrl == null || !colony.SupplyPodActive || !colony.TryGetSupplyPodSpot(out Vector3 pod)) return;
            int ctl = ControlledId;
            foreach (var d in dots.Values)
            {
                if (d.ColonistId == ctl || d.T == null || !d.Placed || d.Indoor || d.LiftWay >= 0 || d.PendingEnter) continue;
                if (!colony.TryGetPodCrewLeg(d.ColonistId, out int leg, out bool salvage)) continue;
                if (!TryTileWorld(ctrl, d.Tile, out Vector3 center)) continue;
                Vector3 door = CommandPostDoor(center, d.Slot < 0 ? 0 : d.Slot, out _);
                Vector3 target;
                if (leg == 2 && !salvage) target = door;
                else
                {
                    Vector3 toShip = door - pod;
                    toShip.y = 0f;
                    toShip = toShip.sqrMagnitude > 1e-4f ? toShip.normalized : Vector3.forward;
                    Vector3 side = Vector3.Cross(Vector3.up, toShip);
                    target = pod + toShip * (MainGameSupplyDropVisual.PodScale * 1.25f) + side * (((d.ColonistId % 3) - 1) * 0.9f);
                    target.y = pod.y + DotLift;
                }
                bool carry = leg == 2 && !salvage;
                if (d.Carrying != carry || d.Working) { d.Carrying = carry; d.Working = false; SyncWorkProps(d); }
                Vector3 off = target - d.T.position;
                off.y = 0f;
                if (off.sqrMagnitude < 0.03f)
                {
                    if (leg != 1) colony.NotePodCrewArrived(d.ColonistId, leg);
                    continue;
                }
                Vector3 toGo = d.To - target;
                toGo.y = 0f;
                if (d.Progress >= 1f || toGo.sqrMagnitude > 0.03f) StartLeg(d, target, 0);
            }
        }

        static bool IsCableCrewDot(Dot d)
        {
            var ctrl = MainGameController.Instance;
            var col = ctrl != null ? ctrl.Colony : null;
            if (col == null || !col.CableJobActive) return false;
            foreach (var c in col.Roster)
                if (c != null && c.Id == d.ColonistId) return col.IsCableCrew(c);
            return false;
        }

        /// <summary>
        /// Visual only, tied to the job's real-time phase (t461u): at a hookup the crew stands at the cable end with the
        /// tool out; while the spool rolls out they walk beside the cable end (one pulling the cable) at the spool speed.
        /// When the job ends they are released and walk back to the ship like any idle crew.
        /// </summary>
        void UpdateCableWork(Dot d, float dt, Vector3 tip, Vector3 ahead)
        {
            var ctrl = MainGameController.Instance;
            var col = ctrl != null ? ctrl.Colony : null;
            if (col == null || !col.TryGetCableLay(out var phase, out _)) return;
            Vector3 fwd = ahead - tip;
            fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, fwd);
            float s = ((d.ColonistId & 1) == 0 ? 1f : -1f) * 0.32f;
            Vector3 spot = tip + side * s - fwd * 0.35f;
            spot.y = tip.y + DotLift;
            Vector3 off = spot - d.T.position;
            off.y = 0f;
            float flat = off.magnitude;
            bool pulling = (d.ColonistId & 1) == 0;
            if (phase == MainGameColony.CableLayPhase.Unspooling)
            {
                if (d.Working || d.Carrying != pulling) { d.Working = false; d.Carrying = pulling; SyncWorkProps(d); }
                float speed = Mathf.Max(MainGameColony.CableSpoolUnitsPerSecond * 1.05f, Mathf.Min(0.9f, flat * 1.5f));
                // PK 56: the cable crew steers round building footprints instead of sliding straight through them.
                if (SteerEnabled && d.T != null && footprints.Count > 0 && flat > 0.05f)
                {
                    Vector3 np = SteeredStep(d.T.position, spot, speed * dt, null, ref d.SteerSide);
                    np.y = spot.y;
                    d.T.position = np;
                }
                else d.T.position = Vector3.MoveTowards(d.T.position, spot, speed * dt);
                d.HaulLeg = 2;
                return;
            }
            // Walking in, or a hookup at either end.
            if (flat > 0.6f)
            {
                if (d.Working || d.Carrying) { d.Working = false; d.Carrying = false; SyncWorkProps(d); }
                StartLeg(d, spot, 2);
                return;
            }
            if (d.Carrying) { d.Carrying = false; SyncWorkProps(d); }
            if (!d.Working && phase != MainGameColony.CableLayPhase.Walking) { d.Working = true; SyncWorkProps(d); }
        }

        static void StartLeg(Dot d, Vector3 to, int leg)
        {
            d.From = d.T.position;
            d.To = to;
            d.Progress = 0f;
            d.Duration = Mathf.Max(0.4f, Vector3.Distance(d.From, to) / VisualWalkSpeed);
            d.HaulLeg = leg;
            if (leg == 1) d.WorkTimer = 1.2f; // pick-up pause once there
            SetDotShown(d, true);
        }

        static void StopWork(Dot d)
        {
            d.Working = false;
            d.Carrying = false;
            d.HaulLeg = 0;
            d.WorkTimer = 3f + Frac(d.ColonistId * 0.37f) * 5f;
            SyncWorkProps(d);
        }

        /// <summary>Torch while building at the pad, the load while carrying; nothing on a hidden dot.</summary>
        static void SyncWorkProps(Dot d)
        {
            bool shown = d.R != null && d.R.enabled;
            bool carry = shown && d.Carrying;
            if (d.CarryR != null && d.CarryR.enabled != carry) d.CarryR.enabled = carry;
            bool tool = shown && d.Working && d.State == ColonistState.Building;
            if (d.ToolR != null && d.ToolR.enabled != tool) d.ToolR.enabled = tool;
            if (!tool && d.SparkR != null && d.SparkR.enabled) d.SparkR.enabled = false;
        }

        /// <summary>Build action: 9 s blocks alternating hammer swings (1.4 s) and a crouched weld; spark on the strike.</summary>
        static void WorkCycle(float t, int id, out float hammerLift, out float weldW, out bool spark)
        {
            float block = (t + id * 3.1f) / 9f;
            float bt = Frac(block) * 9f;
            float env = Env(bt, 0f, 0.8f, 8.2f, 9f);
            bool weld = (((int)Mathf.Floor(block) + id) & 1) == 1;
            if (weld)
            {
                hammerLift = 0f;
                weldW = env;
                spark = env > 0.6f && Frac(t * 7.3f + id * 0.37f) < 0.55f;
            }
            else
            {
                float u = Frac((t + id * 0.29f) / 1.4f);
                float lift = u < 0.7f ? Sm(0f, 0.7f, u) : 1f - Sm(0.7f, 0.8f, u);
                hammerLift = lift * env;
                weldW = 0f;
                spark = env > 0.6f && u >= 0.8f && u < 0.9f;
            }
        }

        /// <summary>t66u: horizontally inside the Command Post's belly (hull + a margin): nobody is drawn walking under it.</summary>
        bool InsideCommandPost(Vector3 p)
        {
            var cp = CpVisual();
            if (cp == null) return false;
            // Fix #6: at an outpost only the drawn hub hides people, not the hidden 50 m Starship hull.
            if (MainGameOutpostHub.IsOutpost && MainGameOutpostHub.TryGetHubFootprint(out Vector3 hubC, out _, out float hubR))
            {
                float hx = p.x - hubC.x, hz = p.z - hubC.z;
                return hx * hx + hz * hz < hubR * hubR;
            }
            if (GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship) return GameDevTV.RTS.Units.StarshipCommandPostMesh.InsideHull(cp, p, 0.12f); // t70u: the long hull
            float dx = p.x - cp.position.x, dz = p.z - cp.position.z;
            float r = CpHullRadiusLocal * commandPostScale + CpHideExtra;
            return dx * dx + dz * dz < r * r;
        }

        Transform CpVisual()
        {
            if (commandPostVisual == null) CacheCommandPost();
            return commandPostVisual;
        }

        /// <summary>t66u: standing height near the Command Post: the raised pad, fading to terrain. Only ever raises the ground.</summary>
        float PadGround(Vector3 p, float ground)
        {
            var cp = CpVisual();
            if (cp == null) return ground;
            if (GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship) return GameDevTV.RTS.Units.StarshipCommandPostMesh.PadGroundY(cp, p, ground); // t70u: Starship dust skirt
            float dx = p.x - cp.position.x, dz = p.z - cp.position.z;
            float full = CpHullRadiusLocal * commandPostScale + CpPadExtra;
            float r2 = dx * dx + dz * dz;
            float outer = full + CpPadFade;
            if (r2 >= outer * outer) return ground;
            float w = 1f - Sm(full, outer, Mathf.Sqrt(r2));
            return Mathf.Max(ground, Mathf.Lerp(ground, cp.position.y, w));
        }

        void RefreshTargets(MainGameController ctrl, MainGameColony colony, bool snap)
        {
            EnsureAssets();
            int rest = colony.DotRestTile();
            var mission = MainGameSurveyMission.Instance;
            int trail = mission != null ? mission.CurrentTrailTile : -1;
            bool surveyOut = mission != null && mission.IsSearching;

            int cpTile = colony.DotHomeTile();
            lastCpTile = cpTile;
            bool offDuty = MainGameWorkday.OffDuty; // break, evening, night: outdoor crew go back aboard
            slotCounter.Clear();
            alive.Clear();
            RefreshSolidsForStanding(); // HGW-417
            colony.SyncColonistLocations(); // Brian t1389u: CurrentLocation follows the roster each colonist is on
            foreach (var c in colony.Roster)
            {
                alive.Add(c.Id);
                if (dots.TryGetValue(c.Id, out var campDot) && campDot.T != null)
                    ColonistCampLocation.Mark(campDot.T.gameObject, c.Id, c); // from the colonist's own CurrentLocation
                int home = colony.DotHomeTile(c);
                // PK "Idle crew go aboard" (t284u): no job, or off shift at an outdoor post: walk to the Starship and go in.
                bool aboard = colony.DotGoesAboard(c, offDuty);
                int tile = aboard ? cpTile : colony.ColonistDotTile(c, home, rest, trail);
                bool outdoors = !aboard && colony.DotIsOutdoors(c);
                bool indoor = !outdoors;
                // Only visible (EVA) dots take a ring slot; hidden indoor ones use a fixed spot from their id.
                int slot = c.Id % IndoorPackSlots;
                if (outdoors)
                {
                    slotCounter.TryGetValue(tile, out slot);
                    slotCounter[tile] = slot + 1;
                }

                if (!dots.TryGetValue(c.Id, out var d))
                {
                    d = CreateDot(c.Id);
                    dots[c.Id] = d;
                }
                if (d.State != c.State)
                {
                    d.State = c.State;
                    ApplyStateLook(d, c.State);
                }
                if (c.Id == ControlledId) continue; // item 28 (d): the player is walking this one
                if (c.State == ColonistState.Deployed) { if (d.T != null && d.T.gameObject.activeSelf) d.T.gameObject.SetActive(false); continue; }
                if (d.T != null && !d.T.gameObject.activeSelf) d.T.gameObject.SetActive(true);
                if (surveyOut && c.State == ColonistState.Surveying) continue; // PK 31: placed by SyncSurveyTeam
                if (c.State != ColonistState.Surveying) d.SurveyExitDone = false;
                // PK item 49: a cargo pod hauler already out of the ship is walked by UpdatePodCrew.
                if (!indoor && d.Placed && !d.Indoor && d.Tile == tile && d.LiftWay < 0 && !d.PendingEnter && colony.IsPodCrew(c)) continue;
                if (d.Placed && d.Tile == tile && d.Indoor == indoor && (indoor || d.Slot == slot)) continue;
                if (!TryTileWorld(ctrl, tile, out Vector3 center)) continue;

                bool isCp = tile == cpTile;
                Vector3 packOrigin = center;
                Vector3 target;
                if (indoor)
                {
                    if (isCp)
                    {
                        target = CommandPostInterior(center, slot, out packOrigin);
                    }
                    else
                    {
                        Vector3 h = PackedDiscOffset(slot, DomeInteriorR);
                        target = new Vector3(center.x + h.x, center.y + DotLift, center.z + h.z);
                    }
                }
                else if (isCp)
                {
                    target = CommandPostDoor(center, slot, out packOrigin);
                }
                else if (IsKilopowerTile(colony, tile))
                {
                    // Brian t1427u (2026-12-20): repair / work crew stand outside the Kilopower's outer rim, not on the 1.05 ring.
                    target = center + KilopowerSlotOffset(slot) + Vector3.up * DotLift;
                }
                else
                {
                    target = center + SlotOffset(slot) + Vector3.up * DotLift;
                }
                if (!indoor && !isCp)
                {
                    // HGW-417: never stand inside a building wall / door or its burial mound.
                    Vector3 pushed = PushOutsideSolids(target);
                    if ((pushed - target).sqrMagnitude > 1e-6f)
                    {
                        pushed.y = PadGround(pushed, ColonyTileGrid.SampleGroundY(pushed)) + DotLift;
                        target = pushed;
                    }
                }
                bool wasCp = d.Tile == cpTile;
                bool wasIndoor = d.Indoor;
                bool tileChanged = d.Tile != tile;
                d.Indoor = indoor;
                d.Tile = tile;
                d.Slot = slot;
                d.TileCenter = packOrigin;
                // HGW-39: a builder still walking out to a site keeps walking through an End Week jump.
                if (!d.Placed || (snap && !colony.IsBuilderEnRoute(c)))
                {
                    if (!d.T.gameObject.activeSelf) d.T.gameObject.SetActive(true);
                    // HGW-419 (Brian 2026-12-30): at an outpost a newly shown outdoor colonist / builder walks out from the
                    // Landing Pad (or Command Center) / parked rover instead of popping in at the work site.
                    Vector3 emerge;
                    if (!d.Placed && outdoors && TryOutpostEmergeSpot(target, out emerge))
                    {
                        d.T.position = emerge;
                        d.From = emerge;
                        d.To = target;
                        d.Progress = 0f;
                        d.Duration = Mathf.Max(0.8f, Vector3.Distance(emerge, target) / VisualWalkSpeed);
                        d.Placed = true;
                        d.SpawnAboard = false;
                        CancelLift(d);
                        SetDotShown(d, true);
                        StopWork(d);
                        continue;
                    }
                    d.T.position = target;
                    d.From = d.To = target;
                    d.Progress = 1f;
                    d.Placed = true;
                    d.SpawnAboard = indoor && isCp; // frame 0: everyone starts at their own seat, not queued at the hatch
                    CancelLift(d);
                    SetDotShown(d, outdoors);
                    StopWork(d);
                    continue;
                }
                // PK 42A: mid-ride or walking to the lift line: finish that first, then go where they are needed now.
                if (d.LiftWay >= 0 || d.PendingEnter)
                {
                    d.AfterLift = target;
                    d.AfterLiftCp = indoor && isCp;
                    continue;
                }
                bool liftOk = LiftReady();
                // Leaving the Starship: out through the upper airlock hatch, across the bridge and down the lift.
                if (liftOk && !indoor && wasIndoor && wasCp)
                {
                    StopWork(d);
                    d.AfterLift = target;
                    d.AfterLiftCp = false;
                    d.LiftLand = GameDevTV.RTS.Units.StarshipCommandPostMesh.LiftQueueSpot(CpVisual(), d.ColonistId & 1);
                    d.LiftWay = 0;
                    lift.Request(d.ColonistId, StarshipCrewLift.Way.Exit);
                    SetDotShown(d, false);
                    continue;
                }
                // Going aboard: walk to the line at the tower base, ride up, cross the bridge and in through the hatch.
                if (liftOk && indoor && isCp && !wasIndoor)
                {
                    StopWork(d);
                    d.AfterLift = target;
                    d.AfterLiftCp = true;
                    BeginLiftLineWalk(d);
                    continue;
                }
                // Indoor to indoor (a new dome changes who lives where): move unseen, no walk across the dirt.
                if (indoor && wasIndoor && d.Progress >= 1f)
                {
                    d.T.position = target;
                    d.From = d.To = target;
                    SetDotShown(d, false);
                    continue;
                }
                // Same destination, only the slot moved while walking: keep walking to the new spot.
                if (d.Progress < 1f && !tileChanged && indoor == wasIndoor)
                {
                    d.To = target;
                    StopWork(d);
                    continue;
                }
                StopWork(d);
                d.From = d.T.position;
                d.To = target;
                d.Progress = 0f;
                SetDotShown(d, true);
                float span = Vector3.Distance(d.From, d.To);
                // Slot shuffles on the same tile stay quick; tile trips use the visual walk speed (not a sim cap).
                d.Duration = tileChanged ? Mathf.Max(0.4f, span / VisualWalkSpeed) : 0.3f;
            }

            PushSettledOutOfSolids(); // HGW-417
            removeScratch.Clear();
            foreach (var id in dots.Keys)
                if (!alive.Contains(id)) removeScratch.Add(id);
            foreach (var id in removeScratch)
            {
                if (dots[id].CueRoot != null) Destroy(dots[id].CueRoot);
                if (dots[id].T != null) Destroy(dots[id].T.gameObject);
                dots.Remove(id);
            }
        }

        void CacheCommandPost()
        {
            if (commandPostVisual != null) return;
            if (Time.unscaledTime < nextCpLook)
            {
                commandPostScale = CpDefaultRootScale;
                return;
            }
            var go = GameObject.Find("MainGameCommandPost");
            if (go == null)
            {
                // t66u: the building is renamed in play ("Command Post #1"), so Find by name misses it.
                foreach (var bb in FindObjectsByType<GameDevTV.RTS.Units.BaseBuilding>(FindObjectsSortMode.None))
                    if (bb != null && bb.BuildingSO != null && bb.BuildingSO.Name.IndexOf("Command Post", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        go = bb.gameObject;
                        break;
                    }
            }
            if (go == null)
            {
                nextCpLook = Time.unscaledTime + 1f;
                commandPostScale = CpDefaultRootScale;
                return;
            }
            commandPostVisual = go.transform;
            commandPostScale = Mathf.Max(0.05f, commandPostVisual.lossyScale.x);
        }

        /// <summary>
        /// Floor-level point inside the Command Post hull (not the dirt apron, not the roof).
        /// Used as the walk-out start and the walk-in end; the renderer is off while they stay here.
        /// </summary>
        Vector3 CommandPostInterior(Vector3 tileCenter, int slot, out Vector3 packOrigin)
        {
            CacheCommandPost();
            float scale = commandPostScale;
            packOrigin = tileCenter;
            if (commandPostVisual != null)
            {
                Vector3 p = commandPostVisual.position;
                packOrigin = new Vector3(p.x, p.y, p.z);
            }
            float packR = Mathf.Max(0.08f, CpHullRadiusLocal * scale * 0.35f);
            Vector3 horiz = PackedDiscOffset(slot, packR);
            return new Vector3(packOrigin.x + horiz.x, packOrigin.y + DotLift, packOrigin.z + horiz.z);
        }

        /// <summary>
        /// Brian t495u: waypoints that carry a walker round the Starship hull (never through it) between a and b;
        /// empty when the straight line is clear.
        /// </summary>
        const float SurveyRouteExtraClearWorld = 0.4f;
        const float SurveyStraightClearWorld = 0.6f;

        public void RouteAroundHull(Vector3 a, Vector3 b, List<Vector3> via)
        {
            via.Clear();
            var cp = CpVisual();
            if (cp == null || !GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship) return;
            if (MainGameOutpostHub.IsOutpost) return; // Fix #6: the Starship hull is hidden at an outpost; walk straight
            // Survey pairs walk 0.22 either side of the route and sway up to 0.37: keep the whole walking line clear of the hull
            // (grazing it hid a surveyor inside the ship), still round the nearer end.
            // 2026-12-16: round the hull, the aft / forward flaps and the crew lift tower (not the removed airbags).
            GameDevTV.RTS.Units.StarshipCommandPostMesh.RouteAroundHullAndLift(cp, a, b, via,
                GameDevTV.RTS.Units.StarshipCommandPostMesh.RouteClearWorld + SurveyRouteExtraClearWorld,
                SurveyStraightClearWorld);
        }

        /// <summary>Clearance (world units) a survey walking point keeps off the hull, flaps and lift tower.</summary>
        public float SurveyClearWorld => GameDevTV.RTS.Units.StarshipCommandPostMesh.RouteClearWorld + SurveyRouteExtraClearWorld;

        /// <summary>
        /// 2026-12-16: a survey walking point that sits under the Starship (hull, flaps or lift tower) moved out to the clear
        /// ground beside it, on the side facing <paramref name="toward"/>; unchanged when it is already clear.
        /// </summary>
        public Vector3 PushSurveySpotClear(Vector3 p, Vector3 toward)
        {
            var cp = CpVisual();
            if (cp == null || !GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship) return p;
            if (MainGameOutpostHub.IsOutpost) return p; // Fix #6: no hidden Starship hull to clear at an outpost
            return GameDevTV.RTS.Units.StarshipCommandPostMesh.PushOutForSurvey(cp, p, toward, SurveyClearWorld);
        }

        /// <summary>HGW-419: start point beside the outpost hub (Landing Pad / Command Center), preferring the parked pressurized rover's side.</summary>
        bool TryOutpostEmergeSpot(Vector3 target, out Vector3 spot)
        {
            spot = default;
            if (!MainGameOutpostHub.IsOutpost) return false;
            if (!MainGameOutpostHub.TryGetHubFootprint(out Vector3 hubC, out float hubY, out float hubR)) return false;
            Vector3 dir = target - hubC;
            dir.y = 0f;
            if (dir.magnitude < hubR + 2.0f) return false; // already beside the hub
            dir.Normalize();
            var cp = GameDevTV.RTS.Units.StarshipCommandPostMesh.FindCommandPost();
            var hubT = cp != null ? cp.Find("OutpostHubVisual") : null;
            Transform rover = hubT != null ? hubT.Find(MainGamePressurizedRoverMesh.ParkedName) : null;
            if (rover != null && rover.gameObject.activeInHierarchy)
            {
                Vector3 rd = rover.position - hubC;
                rd.y = 0f;
                if (rd.sqrMagnitude > 0.04f)
                {
                    // Step off beside the rover, on the side facing the job, so the walk clearly starts at the rover.
                    Vector3 side = rd.normalized;
                    if (Vector3.Dot(side, dir) < 0.2f) side = (side + dir).normalized;
                    if (side.sqrMagnitude < 1e-4f) side = dir;
                    dir = side;
                }
            }
            spot = hubC + dir * (hubR + 1.0f);
            float g = ColonyTileGrid.SampleTerrainY(spot);
            if (float.IsNaN(g)) g = hubY;
            spot.y = Mathf.Max(g, hubY) + DotLift;
            return true;
        }

        /// <summary>PK 31: where the Survey Team leaves from and comes back to (the Command Post door / airlock stair).</summary>
        public bool TryGetSurveyDoor(out Vector3 door)
        {
            door = default;
            var ctrl = MainGameController.Instance;
            var colony = ctrl != null ? ctrl.Colony : null;
            if (colony == null) return false;
            if (!TryTileWorld(ctrl, colony.DotHomeTile(), out Vector3 center)) return false;
            CacheCommandPost();
            // PK 42A fix (Brian t522u): the team's door is where they actually step off the crew lift, so walks start there.
            door = GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship && commandPostVisual != null
                ? GameDevTV.RTS.Units.StarshipCommandPostMesh.GroundExitSpot(commandPostVisual) + Vector3.up * DotLift
                : CommandPostDoor(center, 0, out _);
            // Fix #6 (2026-12-19): at an outpost the Starship (and its crew lift) is hidden and replaced by the hub, so the
            // team leaves from and returns to the drawn hub's edge, standing on bare terrain / the hub base.
            if (MainGameOutpostHub.IsOutpost && MainGameOutpostHub.TryGetHubFootprint(out Vector3 hubC, out float hubY, out float hubR))
            {
                Vector3 out_ = door - hubC;
                out_.y = 0f;
                if (out_.sqrMagnitude < 1e-4f) out_ = Vector3.forward;
                Vector3 edge = hubC + out_.normalized * (hubR + 0.8f);
                edge.y = Mathf.Max(ColonyTileGrid.SampleTerrainY(edge), hubY) + DotLift;
                door = edge;
            }
            return true;
        }

        /// <summary>
        /// PK 31 option A: Survey Team colonists stand exactly where the on-foot timeline puts them, so a tile is
        /// revealed only when someone is on it scanning. Pause freezes them, 2x/4x speed them up (colony clock).
        /// </summary>
        void SyncSurveyTeam(MainGameColony colony)
        {
            var m = MainGameSurveyMission.Instance;
            if (m == null || !m.IsSearching || colony == null) return;
            int lane = 0;
            int ctl = ControlledId;
            foreach (var c in colony.Roster)
            {
                if (c.State != ColonistState.Surveying) continue;
                int myLane = lane++;
                if (c.Id == ctl || !dots.TryGetValue(c.Id, out var d) || d.T == null) continue;
                if (!m.TryGetSurveyorPose(myLane, out Vector3 p, out bool scanning, out float scanT, out bool hidden)) continue;
                if (d.Lane != myLane)
                {
                    SeedIndividual(d, d.ColonistId, myLane); // own gait, cadence sign and scan-sweep offset per surveyor
                    d.ScanSeen = false;
                    d.FaceSeen = false;
                }
                if (SurveyLift(d, myLane, m)) continue; // PK 42A: coming down / going up the crew lift
                p.y += DotLift - 0.2f; // plan points sit 0.2 above the ground; dots ride DotLift above it
                if (!d.T.gameObject.activeSelf) d.T.gameObject.SetActive(true);
                d.T.position = p;
                d.From = d.To = p;
                d.Progress = 1f;
                d.Placed = true;
                d.Indoor = false;
                SetDotShown(d, !hidden && !m.TeamAboard && !InsideCommandPost(p)); // aboard for a break (or not yet out of the airlock): out of sight
                // Start each surveyor's scanner sweep on their own arrival, at their own offset (never one shared clock).
                if (scanning && !d.ScanSeen) { d.AnimT = scanT + d.ScanOff; d.ScanSeen = true; }
                else if (!scanning) d.ScanSeen = false;
            }
        }

        // ── PK 42A: crew lift traversal (visual layer; work, builder and survey timing are not touched) ──

        bool LiftReady()
        {
            var cp = CpVisual();
            return cp != null && GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship
                && GameDevTV.RTS.Units.StarshipCommandPostMesh.EnsureCrewLiftCage(cp) != null;
        }

        static bool Outpaced() => MainGameTimeLapse.Instance != null && MainGameTimeLapse.Instance.SimOutpacesVisuals;

        void CancelLift(Dot d)
        {
            if (d.LiftWay >= 0 || lift.Has(d.ColonistId)) lift.Remove(d.ColonistId);
            d.LiftWay = -1;
            d.Elevated = false;
            d.PendingEnter = false;
        }

        void BeginLiftLineWalk(Dot d)
        {
            var cp = CpVisual();
            Vector3 q = GameDevTV.RTS.Units.StarshipCommandPostMesh.LiftQueueSpot(cp, (liftQueueNext++) % 6) + Vector3.up * DotLift;
            d.PendingEnter = true;
            d.From = d.T.position;
            d.To = q;
            d.Progress = 0f;
            d.Duration = Mathf.Max(0.4f, Vector3.Distance(d.From, q) / (VisualWalkSpeed * Mathf.Clamp(d.BrainPace, 0.5f, 1f)));
            SetDotShown(d, true);
        }

        void ArrivedAtLiftLine(Dot d)
        {
            d.PendingEnter = false;
            if (!d.AfterLiftCp)
            {
                StartWalk(d, d.AfterLift); // called back out before boarding
                return;
            }
            d.LiftFrom = d.T.position - Vector3.up * DotLift;
            d.LiftWay = 1;
            lift.Request(d.ColonistId, StarshipCrewLift.Way.Enter);
        }

        static void StartWalk(Dot d, Vector3 to)
        {
            d.From = d.T.position;
            d.To = to;
            d.Progress = 0f;
            d.Duration = Mathf.Max(0.4f, Vector3.Distance(d.From, to) / VisualWalkSpeed);
            SetDotShown(d, true);
        }

        /// <summary>World pose (dot height) of a rider: hatch, bridge, cage floor (moving), ground. False when not queued.</summary>
        bool LiftPose(Dot d, Transform cp, out Vector3 p, out bool shown, out bool elevated)
        {
            p = d.T.position;
            shown = false;
            elevated = false;
            if (cp == null || !lift.TryGet(d.ColonistId, out var way, out var leg, out float u, out int slot)) return false;
            Vector3 hatch = GameDevTV.RTS.Units.StarshipCommandPostMesh.AirlockHatchSpot(cp);
            Vector3 bridge = GameDevTV.RTS.Units.StarshipCommandPostMesh.BridgeSpot(cp);
            Vector3 top = GameDevTV.RTS.Units.StarshipCommandPostMesh.CageFloorSpot(cp, 1f, slot);
            Vector3 bot = GameDevTV.RTS.Units.StarshipCommandPostMesh.CageFloorSpot(cp, 0f, slot);
            Vector3 cage = GameDevTV.RTS.Units.StarshipCommandPostMesh.CageFloorSpot(cp, lift.Pos, slot);
            if (way == StarshipCrewLift.Way.Exit)
            {
                switch (leg)
                {
                    case StarshipCrewLift.Leg.Waiting: p = hatch; shown = false; elevated = true; break;
                    case StarshipCrewLift.Leg.ToCage:
                        p = u < 0.4f ? Vector3.Lerp(hatch, bridge, u / 0.4f) : Vector3.Lerp(bridge, top, (u - 0.4f) / 0.6f);
                        shown = true; elevated = true; break;
                    case StarshipCrewLift.Leg.OnCage: p = cage; shown = true; elevated = true; break;
                    case StarshipCrewLift.Leg.OffCage: p = Vector3.Lerp(bot, d.LiftLand, u); shown = true; elevated = true; break;
                    default: p = d.LiftLand; shown = true; break;
                }
            }
            else
            {
                switch (leg)
                {
                    case StarshipCrewLift.Leg.Waiting: p = d.LiftFrom; shown = true; break;
                    case StarshipCrewLift.Leg.ToCage: p = Vector3.Lerp(d.LiftFrom, bot, u); shown = true; elevated = true; break;
                    case StarshipCrewLift.Leg.OnCage: p = cage; shown = true; elevated = true; break;
                    case StarshipCrewLift.Leg.OffCage:
                        p = u < 0.6f ? Vector3.Lerp(top, bridge, u / 0.6f) : Vector3.Lerp(bridge, hatch, (u - 0.6f) / 0.4f);
                        shown = u < 0.92f; elevated = true; break;
                    default: p = hatch; shown = false; elevated = true; break;
                }
            }
            p += Vector3.up * DotLift;
            return true;
        }

        void UpdateLift(float dt)
        {
            var cp = CpVisual();
            bool ok = cp != null && GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship;
            if (!ok || Outpaced()) lift.Snap(); // 100x+ or no ship: everyone is already where they were going
            else lift.Tick(dt);
            if (ok && (cp != lastCageCp || Mathf.Abs(lift.Pos - lastCageT) > 1e-4f))
            {
                GameDevTV.RTS.Units.StarshipCommandPostMesh.SetCrewLiftHeight(cp, lift.Pos);
            // HGW-423: slide upper airlock door open whenever a colonist is walking through the hatch/bridge.
            bool doorWanted = false;
            foreach (var kv in dots)
            {
                if (kv.Value == null || !lift.TryGet(kv.Key, out var w, out var lg, out float uu, out _)) continue;
                if ((w == StarshipCrewLift.Way.Exit && lg == StarshipCrewLift.Leg.ToCage && uu < 0.65f)
                    || (w == StarshipCrewLift.Way.Enter && lg == StarshipCrewLift.Leg.OffCage && uu > 0.35f))
                { doorWanted = true; break; }
            }
            airlockDoorOpen = Mathf.MoveTowards(airlockDoorOpen, doorWanted ? 1f : 0f, dt * 3.5f);
            GameDevTV.RTS.Units.StarshipCommandPostMesh.SetUpperAirlockDoorOpen(cp, airlockDoorOpen);
                lastCageT = lift.Pos;
                lastCageCp = cp;
            }
            var m = MainGameSurveyMission.Instance;
            bool surveyOut = m != null && m.IsSearching;
            foreach (var d in dots.Values)
            {
                if (d.LiftWay < 0 || d.T == null) continue;
                if (surveyOut && d.State == ColonistState.Surveying) continue; // SyncSurveyTeam drives the Survey Team
                if (!LiftPose(d, cp, out Vector3 p, out bool shown, out bool elev))
                {
                    d.LiftWay = -1;
                    d.Elevated = false;
                    continue;
                }
                d.T.position = p;
                d.From = d.To = p;
                d.Progress = 1f;
                d.Elevated = elev;
                SetDotShown(d, shown);
                if (!lift.IsDone(d.ColonistId)) continue;
                int way = d.LiftWay;
                lift.Remove(d.ColonistId);
                d.LiftWay = -1;
                d.Elevated = false;
                if (way == 0)
                {
                    if (d.AfterLiftCp) BeginLiftLineWalk(d); // sent back aboard while riding down
                    else StartWalk(d, d.AfterLift);
                }
                else if (d.AfterLiftCp)
                {
                    d.T.position = d.From = d.To = d.AfterLift;
                    SetDotShown(d, false);
                }
                else
                {
                    d.LiftLand = GameDevTV.RTS.Units.StarshipCommandPostMesh.LiftQueueSpot(cp, d.ColonistId & 1);
                    d.LiftWay = 0; // called back out while riding up: straight back down
                    lift.Request(d.ColonistId, StarshipCrewLift.Way.Exit);
                }
            }
        }

        /// <summary>Survey Team lift rides (PK 42A). True while the lift is placing this surveyor.</summary>
        bool SurveyLift(Dot d, int lane, MainGameSurveyMission m)
        {
            var cp = CpVisual();
            // Fix #6: no crew lift at an outpost (hidden with the Starship); surveyors walk out of the hub door instead.
            bool ok = cp != null && GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship && !Outpaced() && LiftReady()
                      && !MainGameOutpostHub.IsOutpost;
            if (!ok)
            {
                if (d.LiftWay >= 0) CancelLift(d);
                d.SurveyExitDone = true;
                return false;
            }
            if (d.LiftWay < 0)
            {
                bool startOut = !m.TeamOnBreak && m.LiftClock < 60f;
                bool backOut = m.TeamComingBack && m.LiftClock < 30f;
                if (!d.SurveyExitDone && !m.TeamAboard && !m.HasLaneLiftLag(lane) && (startOut || backOut))
                {
                    d.LiftLand = GameDevTV.RTS.Units.StarshipCommandPostMesh.GroundExitSpot(cp); // PK 42A fix: step off where the walk starts
                    d.LiftWay = 0;
                    d.SurveyExitDone = true;
                    lift.Request(d.ColonistId, StarshipCrewLift.Way.Exit, (lane & 1) == 1 ? MainGameSurveyMission.SurveyorExitStagger : 0f);
                }
                else if (m.TeamAboard && d.SurveyExitDone && d.R != null && d.R.enabled)
                {
                    d.LiftFrom = d.T.position - Vector3.up * DotLift;
                    d.LiftWay = 1;
                    d.SurveyExitDone = false;
                    lift.Request(d.ColonistId, StarshipCrewLift.Way.Enter);
                }
                else
                {
                    if (!m.TeamAboard) d.SurveyExitDone = true;
                    return false;
                }
            }
            if (!LiftPose(d, cp, out Vector3 p, out bool shown, out bool elev))
            {
                d.LiftWay = -1;
                d.Elevated = false;
                return false;
            }
            if (lift.IsDone(d.ColonistId))
            {
                int way = d.LiftWay;
                lift.Remove(d.ColonistId);
                d.LiftWay = -1;
                d.Elevated = false;
                if (way == 0)
                {
                    m.SetLaneLiftLag(lane, m.LiftClock); // from the next frame the mission pose starts at the door and catches up
                }
            }
            if (!d.T.gameObject.activeSelf) d.T.gameObject.SetActive(true);
            d.T.position = p;
            d.From = d.To = p;
            d.Progress = 1f;
            d.Placed = true;
            d.Indoor = false;
            d.Elevated = d.LiftWay >= 0 && elev;
            SetDotShown(d, shown);
            return true;
        }

        /// <summary>Item 27: a standing spot just outside the Command Post hull (suiting up at the door, or a pad when the camp has no dome).</summary>
        Vector3 CommandPostDoor(Vector3 tileCenter, int slot, out Vector3 packOrigin)
        {
            CacheCommandPost();
            packOrigin = commandPostVisual != null ? commandPostVisual.position : tileCenter;
            // t70u: Starship Command Post: stand by the airlock stair, not on a ring round the hull.
            if (GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship && commandPostVisual != null)
                return GameDevTV.RTS.Units.StarshipCommandPostMesh.DoorSpot(commandPostVisual, slot) + Vector3.up * DotLift;
            int ring = slot / PerRing;
            int k = slot % PerRing;
            float angle = (k + ring * 0.5f) * (Mathf.PI * 2f / PerRing);
            float r = CpHullRadiusLocal * commandPostScale + CpDoorClear + ring * RingStep;
            return new Vector3(packOrigin.x + Mathf.Cos(angle) * r, packOrigin.y + DotLift, packOrigin.z + Mathf.Sin(angle) * r);
        }

        static void SetDotShown(Dot d, bool shown)
        {
            if (d.R != null && d.R.enabled != shown)
            {
                d.R.enabled = shown;
                if (d.SuitParts != null) ColonistJumpsuit.Apply(d.R, d.SuitParts, shown, d.JumpsuitOn);
                if (d.BreatherParts != null) ColonistJumpsuit.ApplyBreatherGear(d.BreatherParts, shown, d.BreatherOn);
                SyncScanner(d);
                SyncWorkProps(d);
            }
        }

        /// <summary>The handheld scanner shows only on a visible Survey Team colonist.</summary>
        static void SyncScanner(Dot d)
        {
            if (d.Scanner == null) return;
            bool want = d.State == ColonistState.Surveying && d.R != null && d.R.enabled;
            if (d.Scanner.enabled != want) d.Scanner.enabled = want;
        }

        static Vector3 PackedDiscOffset(int slot, float maxR)
        {
            if (slot <= 0 || maxR <= 0.01f) return Vector3.zero;
            int ring = 1;
            int first = 1;
            while (true)
            {
                int count = 6 * ring;
                if (slot < first + count)
                {
                    int k = slot - first;
                    int rings = Mathf.Max(CpPackRings, ring);
                    float r = maxR * (ring / (float)rings);
                    float angle = (k + ring * 0.5f) * (Mathf.PI * 2f / count);
                    return new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
                }
                first += count;
                ring++;
            }
        }

        // Brian t1427u (2026-12-20): Kilopower Unit outer rim. Baked mesh Kilopower_Unit: regolith berm ring radius 1.85,
        // square foundation pad half 1.82 (corners 2.57), so the renderer footprint is a 1.85 half-extent square.
        const float KilopowerRimHalf = 1.85f;
        // Working crew face the unit and crouch / lean in (lean up to 0.5 rad), so the suit reaches ~0.4 toward it.
        const float KilopowerLeanReach = 0.40f;
        const float KilopowerStandMargin = 0.12f;

        static bool IsKilopowerTile(MainGameColony colony, int tile)
        {
            var tiles = colony?.Board?.Tiles;
            return tiles != null && tile >= 0 && tile < tiles.Count && tiles[tile] != null
                   && tiles[tile].Building == MainGameBuildingId.Kilopower;
        }

        /// <summary>Stand spot on the ray of the usual ring slot, pushed out past the Kilopower footprint (grown by the suit
        /// half-width, lean reach and a margin), so the colonist stays clear of the rim from every slot angle.</summary>
        static Vector3 KilopowerSlotOffset(int slot)
        {
            int ring = slot / PerRing;
            int k = slot % PerRing;
            float angle = (k + ring * 0.5f) * (Mathf.PI * 2f / PerRing);
            float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
            float half = KilopowerRimHalf + MainGameWalkSteering.BodyRadiusUnits + KilopowerLeanReach + KilopowerStandMargin
                         + ring * RingStep;
            float r = half / Mathf.Max(Mathf.Abs(c), Mathf.Abs(s));
            return new Vector3(c * r, 0f, s * r);
        }

        static Vector3 SlotOffset(int slot)
        {
            int ring = slot / PerRing;
            int k = slot % PerRing;
            float angle = (k + ring * 0.5f) * (Mathf.PI * 2f / PerRing);
            float r = RingRadius + ring * RingStep;
            return new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
        }

        bool TryTileWorld(MainGameController ctrl, int tile, out Vector3 world)
        {
            if (tileWorld.TryGetValue(tile, out world)) return true;
            if (ctrl == null || !ctrl.TryGetCell(tile, out Vector2Int cell)) return false;
            world = ColonyTileGrid.CellToWorldOnGround(cell);
            tileWorld[tile] = world;
            return true;
        }

        /// <summary>Unity tag on every colonist dot (Brian t1383u).</summary>
        public const string ColonistTag = "Colonist";

        /// <summary>
        /// The colonist ids at the current camp whose dot is tagged Colonist, in roster order. The dots are rebuilt from the
        /// loaded camp's roster (dots of crew who left the roster are destroyed), so this is only colonists at the current camp.
        /// </summary>
        public void GetTaggedCampColonistIds(MainGameColony colony, List<int> into)
        {
            into.Clear();
            if (colony == null) return;
            foreach (var c in colony.Roster)
            {
                if (c == null || !dots.TryGetValue(c.Id, out var d) || d.T == null) continue;
                bool tagged;
                try { tagged = d.T.CompareTag(ColonistTag); } catch (UnityException) { tagged = false; }
                if (!tagged) continue;
                // 2026-12-20 (Brian t1386u): also require the colonist's recorded camp location to be the current camp.
                var loc = d.T.GetComponent<ColonistCampLocation>();
                // Travelling colonists (CurrentLocation -2) are never at a camp, so they are not in Tab there.
                if (loc != null && loc.CurrentLocation != -1 && loc.CurrentLocation != colony.ActiveCampIndex) continue;
                into.Add(c.Id);
            }
        }

        Dot CreateDot(int id)
        {
            var go = new GameObject("ColonistDot_" + id);
            // 2026-12-20 (Brian t1383u): colonist dots carry the "Colonist" tag so lookups can pick only colonists.
            try { go.tag = ColonistTag; } catch (UnityException) { }
            // 2026-12-20 (Brian t1386u): also record the camp this colonist belongs to.
            ColonistCampLocation.Mark(go, id, null); // CurrentLocation is set from the colonist's roster on the next refresh
            go.layer = 2; // Ignore Raycast (there is no collider anyway)
            go.transform.SetParent(dotsRoot, false);
            if (colonistModel != null && modelMatSets != null)
                return CreateModelDot(go, id);
            go.transform.localScale = Vector3.one * DotScale;
            go.AddComponent<MeshFilter>().sharedMesh = sphereMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.sharedMaterial = stateMats[0];
            go.SetActive(false); // shown once it has a tile position
            return new Dot
            {
                T = go.transform,
                R = r,
                ColonistId = id,
                WanderPhase = Frac(id * 0.619f) * (Mathf.PI * 2f)
            };
        }

        /// <summary>
        /// Suited colonist instead of a sphere. Same root transform (moved by the dot code above), no colliders,
        /// renderer shown/hidden exactly like the sphere. The Body child only changes how it looks.
        /// </summary>
        Dot CreateModelDot(GameObject go, int id)
        {
            var body = Instantiate(colonistModel, go.transform, false);
            body.name = "Body";
            body.transform.localPosition = new Vector3(0f, -DotLift, 0f);
            body.transform.localRotation = Quaternion.Euler(0f, Frac(id * 0.431f) * 360f, 0f);
            body.transform.localScale = Vector3.one * ModelScale;
            foreach (var t in body.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = 2;
            foreach (var col in body.GetComponentsInChildren<Collider>(true))
                Kill(col);
            var r = body.GetComponentInChildren<SkinnedMeshRenderer>(true);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.sharedMaterials = modelMatSets[0];
            go.SetActive(false); // shown once it has a tile position
            var dot = new Dot
            {
                T = go.transform,
                R = r,
                Body = body.transform,
                Anim = body.GetComponentInChildren<Animator>(true),
                ColonistId = id,
                WanderPhase = Frac(id * 0.619f) * (Mathf.PI * 2f),
                AnimT = Frac(id * 0.37f) * 20f
            };
            SetupRig(dot, body.transform);
            SeedIndividual(dot, id, -1);
            return dot;
        }

        /// <summary>
        /// Brian t495u: give a colonist their own gait. Seeded from the ColonistId (so it is the same every run);
        /// <paramref name="lane"/> 0/1 (Survey Team) forces opposite cadence signs so the two surveyors always differ.
        /// </summary>
        static void SeedIndividual(Dot d, int id, int lane)
        {
            Gait g = GaitFor(id, lane);
            d.Cadence = g.Cadence;
            d.SwayMul = g.SwayMul;
            d.SweepFreq = g.SweepFreq;
            d.SeedA = g.SeedA;
            d.SeedB = g.SeedB;
            d.ScanOff = g.ScanOffset;
            d.Phase = g.Phase;
            d.Lane = lane;
        }

        /// <summary>One colonist's own gait numbers (Brian t495u).</summary>
        public readonly struct Gait
        {
            public readonly float Cadence, SwayMul, SweepFreq, SeedA, SeedB, ScanOffset, Phase;
            public Gait(float cadence, float sway, float sweep, float seedA, float seedB, float scanOff, float phase)
            { Cadence = cadence; SwayMul = sway; SweepFreq = sweep; SeedA = seedA; SeedB = seedB; ScanOffset = scanOff; Phase = phase; }
        }

        /// <summary>Gait for colonist <paramref name="id"/> (Survey Team lane 0/1, or -1): cadence off by 6-10 percent, own sway, head, sweep seeds and scan-cycle offset.</summary>
        public static Gait GaitFor(int id, int lane)
        {
            float r1 = Frac(id * 0.7548777f + 0.21f), r2 = Frac(id * 0.5698403f + 0.67f);
            float r3 = Frac(id * 0.6180340f + 0.11f), r4 = Frac(id * 0.3247180f + 0.43f);
            float sign = lane >= 0 ? (lane % 2 == 0 ? 1f : -1f) : (r1 < 0.5f ? -1f : 1f);
            return new Gait(
                1f + sign * (0.06f + 0.04f * r2),
                0.88f + 0.24f * r2,
                0.9f + 0.2f * r4,
                r3 * 6.2832f,
                r4 * 6.2832f,
                (lane >= 0 && lane % 2 == 1 ? 0.47f * ScanCycle : 0f) + r4 * 2.5f,
                Frac(r1 + (lane >= 0 ? 0.5f * (lane % 2) : 0f)) * 6.2832f);
        }

        void ApplyStateLook(Dot d, ColonistState s)
        {
            int i = StateIndex(s);
            if (d.Body != null && modelMatSets != null)
                d.R.sharedMaterials = modelMatSets[i];
            else
                d.R.sharedMaterial = stateMats[i];
            SyncScanner(d);
            SyncWorkProps(d);
        }

        /// <summary>
        /// Visual only, after the dot code has moved each root: stand the colonist on the ground (no floating, no
        /// trip arc), face the way it is moving, and pose the limbs (walk, run, idle, survey scan). Positions, timing
        /// and states are untouched. The colonist the player walks (item 28) animates on real time.
        /// </summary>
        void LateUpdate()
        {
            if (quitting || colonistModel == null) return;
            AnimateAll(Time.deltaTime, Time.unscaledDeltaTime, Time.frameCount);
        }

        void AnimateAll(float dt, float udt, int frame)
        {
            // dt is 0 while paused: animation and facing freeze with the colony clock.
            int ctl = ControlledId;    // the clock only runs while the player moves, so that colonist uses real time
            if (dt <= 0f && ctl < 0) return;
            if (animCam == null || Time.unscaledTime >= nextCamLook)
            {
                nextCamLook = Time.unscaledTime + 1f;
                var cam = Camera.main;
                animCam = cam != null ? cam.transform : null;
            }
            bool scannerOn = false;
            foreach (var d in dots.Values)
            {
                if (d.Body == null || d.T == null) continue;
                bool isCtl = d.ColonistId == ctl;
                if (dt <= 0f && !isCtl) continue;
                float use = isCtl ? udt : dt;
                if (use <= 0f) continue;
                if (d.LieOverride) { d.Body.rotation = d.StandRot; d.LieOverride = false; } // undo last frame's lying override before turning
                Vector3 pos = d.T.position;
                if (!d.HasLast)
                {
                    d.LastPos = pos;
                    d.HasLast = true;
                }
                Vector3 step = pos - d.LastPos;
                step.y = 0f;
                d.LastPos = pos;
                if (!d.R.enabled || !d.T.gameObject.activeInHierarchy) continue;
                float dist = step.magnitude;
                bool teleport = dist > 2f;
                float speed = teleport ? 0f : dist / use;
                bool walking = speed > 0.05f;
                if (walking)
                {
                    var face = Quaternion.LookRotation(step / dist, Vector3.up);
                    d.Body.rotation = Quaternion.Slerp(d.Body.rotation, face, 1f - Mathf.Exp(-12f * use));
                    d.FaceYaw = face.eulerAngles.y;
                    d.FaceSeen = true;
                }
                else if (d.PoseWant != SeatPose.None)
                {
                    // PK 42D v3: seated or lying on their furniture: turn to face along it, no idle glances.
                    d.Body.rotation = Quaternion.Slerp(d.Body.rotation, Quaternion.Euler(0f, d.PoseYaw, 0f), 1f - Mathf.Exp(-8f * use));
                    d.FaceYaw = d.PoseYaw;
                    d.FaceSeen = true;
                }
                else if (d.State == ColonistState.Surveying && d.FaceSeen)
                {
                    // Brian t495u: at the scan spot each surveyor angles their body differently, not both facing the same way.
                    float yaw = d.FaceYaw + (d.Lane % 2 == 1 ? 1f : -1f) * (16f + 16f * Frac(d.ColonistId * 0.37f));
                    d.Body.rotation = Quaternion.Slerp(d.Body.rotation, Quaternion.Euler(0f, yaw, 0f), 1f - Mathf.Exp(-3f * use));
                }
                else if (d.ChatWith >= 0 && dots.TryGetValue(d.ChatWith, out var mate) && mate.T != null)
                {
                    // PK 42C: chatting crewmates turn to face each other.
                    Vector3 to = mate.T.position - pos;
                    to.y = 0f;
                    if (to.sqrMagnitude > 0.0001f)
                    {
                        var face = Quaternion.LookRotation(to, Vector3.up);
                        d.Body.rotation = Quaternion.Slerp(d.Body.rotation, face, 1f - Mathf.Exp(-5f * use));
                        d.FaceYaw = face.eulerAngles.y;
                        d.FaceSeen = true;
                    }
                }
                else if (!d.Working && d.State != ColonistState.Surveying && d.HasBrain && !Outpaced())
                {
                    // PK 42C: idle glances, each on their own clock (curious colonists look round more often).
                    if (!d.FaceSeen) { d.FaceYaw = d.Body.eulerAngles.y; d.FaceSeen = true; }
                    d.GlanceT -= use;
                    if (d.GlanceT <= 0f)
                    {
                        float r = Frac(Mathf.Sin((d.ColonistId + 1) * 12.9898f + Time.time * 0.37f) * 43758.5453f);
                        if (Mathf.Abs(d.GlanceTarget) < 1f)
                        {
                            d.GlanceTarget = ((r < 0.5f) ? -1f : 1f) * Mathf.Lerp(25f, 70f, Frac(r * 7.1f));
                            d.GlanceT = Mathf.Lerp(1.5f, 3.2f, Frac(r * 3.3f));
                        }
                        else
                        {
                            d.GlanceTarget = 0f;
                            d.GlanceT = d.GlanceEvery * Mathf.Lerp(0.7f, 1.3f, r);
                        }
                    }
                    d.GlanceYaw = Mathf.Lerp(d.GlanceYaw, d.GlanceTarget, 1f - Mathf.Exp(-3f * use));
                    d.Body.rotation = Quaternion.Slerp(d.Body.rotation, Quaternion.Euler(0f, d.FaceYaw + d.GlanceYaw * 0.6f, 0f), 1f - Mathf.Exp(-4f * use));
                }
                else if (d.Working)
                {
                    // t64u: look at the structure while building it.
                    Vector3 to = d.TileCenter - pos;
                    to.y = 0f;
                    if (to.sqrMagnitude > 0.0001f)
                        d.Body.rotation = Quaternion.Slerp(d.Body.rotation, Quaternion.LookRotation(to, Vector3.up), 1f - Mathf.Exp(-6f * use));
                }
                if (d.Bones != null)
                {
                    AnimateDot(d, walking, dist, speed, use, udt, frame);
                }
                else if (d.Anim != null)
                {
                    if (!d.AnimSeeded)
                    {
                        d.Anim.Play("Idle", 0, Frac(d.ColonistId * 0.37f));
                        d.AnimSeeded = true;
                    }
                    if (walking != d.Walking)
                    {
                        d.Anim.CrossFade(walking ? "Walk" : "Idle", 0.15f);
                        d.Walking = walking;
                    }
                    d.Anim.speed = walking ? Mathf.Clamp(speed / ModelWalkSpeed, 0.5f, 2.5f) : 1f;
                }
                // Ground height only changes when the dot moves; re-check a few times a second for the rest.
                if (d.Elevated)
                {
                    d.GroundY = pos.y - DotLift; // PK 42A: feet on the bridge deck / moving cage floor
                    d.HasGround = true;
                }
                else if (dist > 0.00001f || !d.HasGround || ((frame + d.ColonistId) & 31) == 0)
                {
                    float fallback = pos.y - DotLift;
                    float ground = ColonyTileGrid.SampleGroundY(pos);
                    // Grounding fix (Brian t785u, 2026-12-17): the old rule kept the dot's own height whenever the sampled
                    // ground was more than 1.5 units below it. A colonist leaving an open building cutaway (interior floor,
                    // bunks) or the ship deck kept that raised height and walked on air. The sampler reads the visible
                    // terrain mesh (plus the Starship pad), so trust it whenever it is a real number.
                    if (float.IsNaN(ground) || float.IsInfinity(ground)) ground = fallback;
                    ground = PadGround(pos, ground);
                    d.GroundY = ground;
                    d.HasGround = true;
                }
                d.Body.position = new Vector3(pos.x, d.GroundY + d.BodyOff * ModelScale, pos.z);
                if (d.PoseShown == SeatPose.Lie && d.PoseW > 0.001f)
                {
                    // Lying: the whole body goes horizontal onto the mattress, head on the pillow (blended from standing).
                    float lw = Sm(0f, 1f, d.PoseW);
                    d.StandRot = d.Body.rotation;
                    d.Body.position = Vector3.Lerp(d.Body.position, d.T.position + d.LieOffsetW, lw);
                    d.Body.rotation = Quaternion.Slerp(d.StandRot, d.LieRotW, lw);
                    d.LieOverride = true;
                }
                if (d.SparkR != null)
                {
                    bool sp = false;
                    if (d.Working && !walking && d.R.isVisible)
                        WorkCycle(d.AnimT, d.ColonistId, out _, out _, out sp);
                    if (d.SparkR.enabled != sp) d.SparkR.enabled = sp;
                    if (sp)
                        d.SparkR.transform.localScale = Vector3.one * (0.05f + 0.07f * Frac(Mathf.Sin((frame + d.ColonistId * 13) * 12.9898f) * 43758.5453f));
                }
                if (d.Scanner != null && d.Scanner.enabled) scannerOn = true;
            }
            if (scannerOn && scannerMats != null && scannerMats[1] != null)
                scannerMats[1].SetColor(EmissionId, scannerGlow * (0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 5f)));
        }

        // ── Procedural pose ──────────────────────────────────────────────────────────────────────────────────

        static float Sm(float a, float b, float x)
        {
            float u = Mathf.Clamp01((x - a) / (b - a));
            return u * u * (3f - 2f * u);
        }

        /// <summary>Rises over a..b, holds, falls over c..d.</summary>
        static float Env(float t, float a, float b, float c, float d) => Sm(a, b, t) * (1f - Sm(c, d, t));

        /// <summary>Soft triangle wave in -1..1: the foot slides back at a steady pace while it is planted.</summary>
        static float Shape(float ph) => Mathf.Asin(0.92f * Mathf.Sin(ph)) * ShapeNorm;

        /// <summary>
        /// Local rotation of bone <paramref name="i"/> for a pitch, yaw and roll (radians) about the model's own axes
        /// (right, up, forward) as seen from the bone's parent at rest. Pitch is positive when the tip of a
        /// hanging limb swings back, or a standing bone leans forward.
        /// </summary>
        Quaternion Rot(int i, float pitch, float yaw, float roll)
        {
            Quaternion q = restLocal[i];
            if (roll != 0f) q = Quaternion.AngleAxis(roll * Mathf.Rad2Deg, axF[i]) * q;
            if (pitch != 0f) q = Quaternion.AngleAxis(pitch * frontSign * Mathf.Rad2Deg, axR[i]) * q;
            if (yaw != 0f) q = Quaternion.AngleAxis(yaw * Mathf.Rad2Deg, axU[i]) * q;
            return q;
        }

        const float PoseInRate = 3.5f;   // per second: sitting down / lying down takes about 0.3 s
        const float PoseOutRate = 5f;    // standing up when they walk, chat or are possessed: 0.2 s

        /// <summary>
        /// Is this colonist's body on screen? Aboard, the EVA suit mesh is switched off (forceRenderingOff makes its isVisible
        /// always false), so the jumpsuit parts that ride the same bones decide. Reading the hidden suit made every indoor
        /// colonist skip the walk pose (the 2026-12-12 "they never walk" bug).
        /// </summary>
        public static bool AnimVisible(bool suitVisible, bool jumpsuitOn, bool anyPartVisible) => jumpsuitOn ? anyPartVisible : suitVisible;

        /// <summary>EditMode has no camera, so tests turn this on to run the pose code.</summary>
        public static bool ForceAnimVisible;

        static bool AnimVisible(Dot d)
        {
            if (ForceAnimVisible) return true;
            bool anyPart = false;
            if (d.JumpsuitOn && d.SuitParts != null)
                for (int i = 0; i < d.SuitParts.Count && !anyPart; i++)
                    anyPart = d.SuitParts[i] != null && d.SuitParts[i].enabled && d.SuitParts[i].isVisible;
            return AnimVisible(d.R.isVisible, d.JumpsuitOn, anyPart);
        }

        void AnimateDot(Dot d, bool walking, float dist, float speed, float use, float udt, int frame)
        {
            float vm = speed / ModelScale; // model metres per second
            d.SpeedSm += (vm - d.SpeedSm) * (1f - Mathf.Exp(-14f * use));
            d.AnimT += use;
            d.MoveW = Mathf.MoveTowards(d.MoveW, walking ? 1f : 0f, use * 7f);
            float runW = Sm(2.2f, 4.0f, d.SpeedSm); // walk pose below ~2.2 model m/s (a brisk controlled walk stays a walk)
            float spd = Mathf.Clamp01(0.72f + 0.28f * d.SpeedSm / 1.2f); // slow aboard paces still swing the limbs visibly
            float amp = Mathf.Lerp(0.48f, 0.85f, runW) * spd / Mathf.Max(0.5f, d.Cadence); // higher cadence = shorter stride, same planted feet
            if (walking && dist < 2f)
            {
                // Stride matched to the real step length so the planted foot does not slide.
                float adv = dist / ModelScale * (PhasePerMetre / Mathf.Max(0.2f, Mathf.Sin(amp)));
                adv = Mathf.Min(adv, 6.2832f * MaxCadence * udt);
                d.Phase = Mathf.Repeat(d.Phase + adv, 6.2832f);
            }
            // PK 42D v3: sit / lie pose weight (any furniture pose ends at once when they walk or the player takes over).
            bool poseWant = d.PoseWant != SeatPose.None && !walking && d.ColonistId != ControlledId;
            if (poseWant) d.PoseShown = d.PoseWant;
            d.PoseW = Mathf.MoveTowards(d.PoseW, poseWant ? 1f : 0f, use * (poseWant ? PoseInRate : PoseOutRate));
            if (d.PoseW <= 0f && !poseWant) d.PoseShown = SeatPose.None;
            // Off screen or far from the camera: keep the clocks, skip the bone writes.
            if (!AnimVisible(d)) return;
            if (animCam != null)
            {
                float sq = (d.T.position - animCam.position).sqrMagnitude;
                if (sq > AnimFarSqr) return;
                if (sq > AnimMidSqr && ((frame + d.ColonistId) & 1) != 0) return;
            }

            float wm = Sm(0f, 1f, d.MoveW);
            float idleW = 1f - wm;
            float t = d.AnimT;
            float ph = d.Phase;
            bool survey = d.State == ColonistState.Surveying;

            // Survey scan cycle (stationary Survey Team only): sweep, crouch and point at the ground, look around.
            float crouch = 0f, look = 0f, sweepYaw = 0f;
            if (survey)
            {
                float tt = Mathf.Repeat(t, ScanCycle);
                crouch = Env(tt, 4.2f, 5.2f, 7.6f, 8.6f) * idleW;
                look = Env(tt, 8.7f, 9.4f, 10.3f, 11f) * idleW;
                float wide = Env(tt, 0.2f, 1f, 3.8f, 4.4f);
                float ground = Env(tt, 5.2f, 5.7f, 7.2f, 7.7f);
                sweepYaw = ((wide * 0.8f + ground * 0.5f) * idleW + wm * 0.22f) * Mathf.Sin(t * 3f * d.SweepFreq + d.SeedA);
            }

            // Volunteer build (t64u): hammer swings standing, or crouch and weld; the crouch reuses the scan legs.
            bool work = d.Working && !survey;
            float hammerLift = 0f, weldW = 0f;
            if (work)
            {
                WorkCycle(t, d.ColonistId, out hammerLift, out weldW, out _);
                weldW *= idleW;
                crouch = Mathf.Max(crouch, weldW);
            }

            // Legs. Pitch is positive when the foot swings back, so a forward swing is negative.
            float sA = Shape(ph), sB = Shape(ph + Mathf.PI);
            float cs = Mathf.Cos(ph);
            float k0 = Mathf.Lerp(0.12f, 0.35f, runW), k1 = Mathf.Lerp(0.55f, 1.2f, runW);
            float aw = amp * wm;
            float p1A = -aw * sA, p1B = -aw * sB;
            float p2A = p1A + wm * (k0 + k1 * Mathf.Max(0f, cs));
            float p2B = p1B + wm * (k0 + k1 * Mathf.Max(0f, -cs));
            if (crouch > 0f)
            {
                // Thighs forward, shins back by the angle that keeps the feet under the hips.
                p1A = Mathf.Lerp(p1A, -0.85f, crouch); p2A = Mathf.Lerp(p2A, 0.683f, crouch);
                p1B = Mathf.Lerp(p1B, -0.85f, crouch); p2B = Mathf.Lerp(p2B, 0.683f, crouch);
            }
            // The body rides the legs: lower the root so the lower foot stays on the ground (planted feet, hip bob),
            // then add a small mid-step hang so a low-g stride floats before it settles.
            float extA = LegThigh * Mathf.Cos(p1A) + LegShin * Mathf.Cos(p2A);
            float extB = LegThigh * Mathf.Cos(p1B) + LegShin * Mathf.Cos(p2B);
            float hang = wm * (1f - runW) * LowGHang * Mathf.Sqrt(Mathf.Max(0f, Mathf.Abs(Mathf.Sin(ph))));
            d.BodyOff = Mathf.Max(extA, extB) - (LegThigh + LegShin) + hang;

            // Torso and head.
            float breath = Mathf.Sin(t * 1.7f + d.SeedB);
            float lean = Mathf.Lerp(0.05f, 0.30f, runW) * wm + 0.5f * crouch + 0.02f * breath * idleW;
            float twist = (d.Carrying ? 0.04f : 0.14f) * d.SwayMul * Mathf.Sin(ph) * wm + 0.35f * sweepYaw;
            float shift = 0.03f * Mathf.Sin(t * 0.5f + 1.3f + d.SeedB) * idleW;
            float headYaw = 0.35f * Mathf.Sin(t * 0.45f + 0.7f + d.SeedA) * idleW + 0.4f * sweepYaw + 0.9f * look * Mathf.Sin(t * 1.6f + d.SeedA);
            float headPitch = -lean * 0.8f + (work ? 0.35f * idleW : 0f); // building: eyes on the work
            // PK 42C: posture from the colonist's own state (tired / sick / low morale slouch; energetic stands tall).
            lean += d.Slouch * (0.5f - 0.15f * wm);
            headPitch += d.Slouch * 0.55f;
            headYaw += d.GlanceYaw * Mathf.Deg2Rad * 0.4f * idleW;

            // Arms swing against the same-side leg; elbows bend more when running.
            float armAmp = Mathf.Lerp(0.42f, 0.9f, runW) * spd * wm * d.SwayMul * (1f - 0.35f * d.Slouch);
            float elbow = -(Mathf.Lerp(0.3f, 1.35f, runW) * wm + 0.18f * idleW);
            float armAp = armAmp * sA + 0.04f * breath * idleW, armBp = armAmp * sB - 0.04f * breath * idleW;
            float foreA = elbow, foreB = elbow, armAy = 0f;
            if (survey)
            {
                // Right hand holds the scanner out in front; the other arm braces on the knee while crouching.
                armAp = -0.95f + 0.5f * look - 0.15f * crouch + 0.1f * Mathf.Sin(t * 1.7f + d.SeedB) * idleW;
                foreA = -0.55f + 0.3f * look + 0.2f * crouch;
                armAy = sweepYaw;
                armBp = Mathf.Lerp(armBp, -0.5f, crouch);
                foreB = Mathf.Lerp(elbow, -0.9f, crouch);
            }

            if (work)
            {
                float hw = idleW * (1f - weldW); // hammer: raise overhead, strike down; the other hand steadies
                armAp = Mathf.Lerp(armAp, -0.5f - 1.6f * hammerLift, hw);
                foreA = Mathf.Lerp(foreA, -0.4f - 0.8f * hammerLift, hw);
                armBp = Mathf.Lerp(armBp, -0.55f, hw);
                foreB = Mathf.Lerp(foreB, -0.8f, hw);
                armAp = Mathf.Lerp(armAp, -0.95f + 0.05f * Mathf.Sin(t * 9f), weldW); // weld: torch held low and steady
                foreA = Mathf.Lerp(foreA, -0.5f, weldW);
                armBp = Mathf.Lerp(armBp, -0.5f, weldW);
                foreB = Mathf.Lerp(foreB, -0.9f, weldW);
            }
            if (d.Carrying)
            {
                // Both arms forward around the load; no swing.
                armAp = -1.15f; armBp = -1.15f;
                foreA = -0.75f; foreB = -0.75f;
                armAy = 0f;
            }

            if (d.ChatWith >= 0 && !work && !survey && !d.Carrying)
            {
                // PK 42C: chatting: one hand talks, a small nod.
                float g = Mathf.Sin(t * 2.3f + d.SeedA);
                armAp = Mathf.Lerp(armAp, -0.75f + 0.3f * g, idleW);
                foreA = Mathf.Lerp(foreA, -1.15f + 0.2f * g, idleW);
                headPitch += 0.07f * Mathf.Sin(t * 3.1f + d.SeedB) * idleW;
            }

            if (d.PoseW > 0.001f && d.PoseShown != SeatPose.None)
            {
                // Sit: thighs ~85 degrees forward, knees bent, torso upright. Lie: legs straight, arms relaxed. Blended from the walk values.
                float w = Sm(0f, 1f, d.PoseW);
                var pv = d.PoseVals;
                p1A = Mathf.Lerp(p1A, pv.Thigh, w); p1B = Mathf.Lerp(p1B, pv.Thigh, w);
                p2A = Mathf.Lerp(p2A, pv.Shin, w); p2B = Mathf.Lerp(p2B, pv.Shin, w);
                lean = Mathf.Lerp(lean, pv.Lean + 0.015f * breath, w);
                headPitch = Mathf.Lerp(headPitch, pv.Head, w);
                twist = Mathf.Lerp(twist, 0f, w);
                shift = Mathf.Lerp(shift, 0f, w);
                armAp = Mathf.Lerp(armAp, pv.Arm, w); armBp = Mathf.Lerp(armBp, pv.Arm, w);
                foreA = Mathf.Lerp(foreA, pv.Fore, w); foreB = Mathf.Lerp(foreB, pv.Fore, w);
                armAy = Mathf.Lerp(armAy, 0f, w);
                d.BodyOff = Mathf.Lerp(d.BodyOff, pv.BodyOff, w);
            }

            var b = d.Bones;
            b[BSpine].localRotation = Rot(BSpine, lean, twist, shift);
            b[BHead].localRotation = Rot(BHead, headPitch, headYaw, 0f);
            b[BThighA].localRotation = Rot(BThighA, p1A, 0f, 0f);
            b[BShinA].localRotation = Rot(BShinA, p2A - p1A, 0f, 0f);
            b[BThighB].localRotation = Rot(BThighB, p1B, 0f, 0f);
            b[BShinB].localRotation = Rot(BShinB, p2B - p1B, 0f, 0f);
            b[BArmA].localRotation = Rot(BArmA, armAp, armAy, 0f);
            b[BForeA].localRotation = Rot(BForeA, foreA, 0f, 0f);
            b[BArmB].localRotation = Rot(BArmB, armBp, 0f, 0f);
            b[BForeB].localRotation = Rot(BForeB, foreB, 0f, 0f);
        }

        static string BoneKey(string s)
        {
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (char c in s)
                if (char.IsLetter(c)) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }

        /// <summary>First dot only: find the ten bones by name, remember their paths and rest-pose axes.</summary>
        void BuildRigData(Transform body)
        {
            rigBuilt = true;
            rigOk = false;
            var all = body.GetComponentsInChildren<Transform>(true);
            Transform Named(string key)
            {
                foreach (var t in all)
                    if (BoneKey(t.name) == key) return t;
                return null;
            }
            var thL = Named("thighl");
            var thR = Named("thighr");
            if (thL == null || thR == null) return;
            // A = the +X side of the model, B = the other. Only the A hand carries the scanner.
            bool aIsL = body.InverseTransformPoint(thL.position).x >= body.InverseTransformPoint(thR.position).x;
            string a = aIsL ? "l" : "r", bb = aIsL ? "r" : "l";
            var names = new string[BoneCount];
            names[BSpine] = "spine"; names[BHead] = "head";
            names[BThighA] = "thigh" + a; names[BShinA] = "shin" + a;
            names[BThighB] = "thigh" + bb; names[BShinB] = "shin" + bb;
            names[BArmA] = "upperarm" + a; names[BForeA] = "forearm" + a;
            names[BArmB] = "upperarm" + bb; names[BForeB] = "forearm" + bb;
            var bones = new Transform[BoneCount];
            for (int i = 0; i < BoneCount; i++)
            {
                bones[i] = Named(names[i]);
                if (bones[i] == null || bones[i].parent == null) return;
            }
            bonePath = new int[BoneCount][];
            restLocal = new Quaternion[BoneCount];
            axR = new Vector3[BoneCount];
            axU = new Vector3[BoneCount];
            axF = new Vector3[BoneCount];
            Quaternion invBody = Quaternion.Inverse(body.rotation);
            for (int i = 0; i < BoneCount; i++)
            {
                var path = new List<int>();
                for (var t = bones[i]; t != body; t = t.parent)
                {
                    if (t == null) return;
                    path.Insert(0, t.GetSiblingIndex());
                }
                bonePath[i] = path.ToArray();
                restLocal[i] = bones[i].localRotation;
                Quaternion iq = Quaternion.Inverse(invBody * bones[i].parent.rotation);
                axR[i] = iq * Vector3.right;
                axU[i] = iq * Vector3.up;
                axF[i] = iq * Vector3.forward;
            }
            // Which way the model faces: the elbow sits a hair behind the shoulder.
            float dz = body.InverseTransformPoint(bones[BForeA].position).z - body.InverseTransformPoint(bones[BArmA].position).z;
            if (dz > 1e-4f) frontSign = -1f;
            else if (dz > -1e-4f) Debug.LogWarning("[MainGameColonistDots] Cannot tell which way the colonist model faces; assuming +Z.");
            else frontSign = 1f;
            // Scanner in the A hand: oriented forward and 26 degrees down when the arm is in its hold pose.
            Transform fore = bones[BForeA];
            Quaternion foreRest = invBody * fore.rotation;
            Quaternion foreHold = Quaternion.AngleAxis(-1.5f * frontSign * Mathf.Rad2Deg, Vector3.right) * foreRest;
            Quaternion scannerBody = Quaternion.AngleAxis(0.45f * frontSign * Mathf.Rad2Deg, Vector3.right)
                                     * (frontSign < 0f ? Quaternion.AngleAxis(180f, Vector3.up) : Quaternion.identity);
            scannerLocalRot = Quaternion.Inverse(foreHold) * scannerBody;
            Vector3 hand = fore.position + body.rotation * (Vector3.down * (0.27f * ModelScale));
            scannerLocalPos = fore.InverseTransformPoint(hand);
            float ls = fore.lossyScale.x;
            scannerLocalScale = ls > 1e-4f ? ModelScale / ls : 1f;
            rigOk = true;
        }

        /// <summary>Hand each dot its own bone transforms (by stored path), turn the Animator off, add the scanner.</summary>
        void SetupRig(Dot d, Transform body)
        {
            if (!rigBuilt) BuildRigData(body);
            if (!rigOk) return; // old Animator clips keep working
            var bones = new Transform[BoneCount];
            for (int i = 0; i < BoneCount; i++)
            {
                Transform cur = body;
                var path = bonePath[i];
                for (int k = 0; k < path.Length; k++)
                {
                    if (path[k] >= cur.childCount) return;
                    cur = cur.GetChild(path[k]);
                }
                bones[i] = cur;
            }
            d.Bones = bones;
            if (d.Anim != null) d.Anim.enabled = false;
            AddBuildProps(d, body, bones);
            if (scannerMesh == null || scannerMats == null) return;
            var go = new GameObject("Scanner");
            go.layer = 2;
            var tr = go.transform;
            tr.SetParent(bones[BForeA], false);
            tr.localPosition = scannerLocalPos;
            tr.localRotation = scannerLocalRot;
            tr.localScale = Vector3.one * scannerLocalScale;
            go.AddComponent<MeshFilter>().sharedMesh = scannerMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = scannerMats;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.enabled = false; // SyncScanner shows it on a visible Survey Team colonist
            d.Scanner = mr;
        }

        // ── Handheld scanner prop: grip, slab, emissive screen, antenna. Built once, shared by every colonist. ──

        static void AddBox(List<Vector3> v, List<Vector3> n, List<int> tri, Vector3 c, Vector3 half)
        {
            for (int f = 0; f < 6; f++)
            {
                Vector3 nn = f switch { 0 => Vector3.right, 1 => Vector3.left, 2 => Vector3.up, 3 => Vector3.down, 4 => Vector3.forward, _ => Vector3.back };
                Vector3 u = Mathf.Abs(nn.y) > 0.5f ? Vector3.right : Vector3.up;
                Vector3 w = Vector3.Cross(nn, u);
                float hn = Mathf.Abs(nn.x) * half.x + Mathf.Abs(nn.y) * half.y + Mathf.Abs(nn.z) * half.z;
                float hu = Mathf.Abs(u.x) * half.x + Mathf.Abs(u.y) * half.y + Mathf.Abs(u.z) * half.z;
                float hw = Mathf.Abs(w.x) * half.x + Mathf.Abs(w.y) * half.y + Mathf.Abs(w.z) * half.z;
                Vector3 o = c + nn * hn;
                Vector3 p0 = o - u * hu - w * hw, p1 = o + u * hu - w * hw, p2 = o + u * hu + w * hw, p3 = o - u * hu + w * hw;
                if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), nn) < 0f) { var s = p1; p1 = p3; p3 = s; }
                int b = v.Count;
                v.Add(p0); v.Add(p1); v.Add(p2); v.Add(p3);
                for (int k = 0; k < 4; k++) n.Add(nn);
                tri.Add(b); tri.Add(b + 1); tri.Add(b + 2);
                tri.Add(b); tri.Add(b + 2); tri.Add(b + 3);
            }
        }

        Material MakeScannerMat(Material template, string name, Color baseColor, bool glow)
        {
            var m = new Material(template) { name = name, enableInstancing = true };
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", baseColor);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
            if (m.HasProperty("_Color")) m.SetColor("_Color", baseColor);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", glow ? 0f : 0.45f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", glow ? 0.9f : 0.5f);
            if (glow)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor(EmissionId, scannerGlow);
            }
            else
            {
                m.SetColor(EmissionId, Color.black);
            }
            return m;
        }

        void BuildScannerAssets(Material template)
        {
            if (scannerMesh != null || template == null) return;
            const float S = 1.5f; // a little oversized so it reads from the map camera
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var body = new List<int>();
            var screen = new List<int>();
            AddBox(v, n, body, new Vector3(0f, 0f, 0f) * S, new Vector3(0.022f, 0.06f, 0.022f) * S);        // grip
            AddBox(v, n, body, new Vector3(0f, 0.075f, 0.07f) * S, new Vector3(0.07f, 0.015f, 0.11f) * S);  // slab
            AddBox(v, n, body, new Vector3(0f, 0.075f, 0.24f) * S, new Vector3(0.006f, 0.006f, 0.06f) * S); // antenna
            AddBox(v, n, body, new Vector3(0f, 0.075f, 0.31f) * S, new Vector3(0.025f, 0.012f, 0.015f) * S);// sensor tip
            AddBox(v, n, screen, new Vector3(0f, 0.0915f, 0.06f) * S, new Vector3(0.055f, 0.0015f, 0.075f) * S); // screen
            var mesh = new Mesh { name = "ColonistScanner" };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(body, 0);
            mesh.SetTriangles(screen, 1);
            mesh.RecalculateBounds();
            scannerMesh = mesh;
            scannerGlow = new Color(0.2f, 1f, 0.75f) * 1.8f;
            scannerMats = new[]
            {
                MakeScannerMat(template, "ColonistScanner_Body", new Color(0.16f, 0.17f, 0.2f), false),
                MakeScannerMat(template, "ColonistScanner_Screen", new Color(0.04f, 0.14f, 0.12f), true)
            };
        }

        /// <summary>t64u: torch in the A hand (scanner frame) with a spark at the nozzle, and a load held in front.</summary>
        void AddBuildProps(Dot d, Transform body, Transform[] bones)
        {
            if (toolMesh == null) BuildToolMesh();
            var tgo = new GameObject("BuildTool") { layer = 2 };
            var tt = tgo.transform;
            tt.SetParent(bones[BForeA], false);
            tt.localPosition = scannerLocalPos;
            tt.localRotation = scannerLocalRot;
            tt.localScale = Vector3.one * scannerLocalScale;
            tgo.AddComponent<MeshFilter>().sharedMesh = toolMesh;
            d.ToolR = PropRenderer(tgo, new[] { MainGameBuildRiseVisual.ToolMaterial, MainGameBuildRiseVisual.BandMaterial });
            var sgo = new GameObject("Spark") { layer = 2 };
            sgo.transform.SetParent(tt, false);
            sgo.transform.localPosition = new Vector3(0f, 0.09f, 0.39f);
            sgo.transform.localScale = Vector3.one * 0.08f;
            sgo.AddComponent<MeshFilter>().sharedMesh = MainGameBuildRiseVisual.BoxMesh;
            d.SparkR = PropRenderer(sgo, new[] { MainGameBuildRiseVisual.SparkMaterial });
            var cgo = new GameObject("CarryLoad") { layer = 2 };
            var ct = cgo.transform;
            ct.SetParent(body, false); // Body is scaled to the model: these are model metres
            bool panel = d.ColonistId % 3 == 2;
            ct.localPosition = new Vector3(0f, panel ? 1.05f : 1.1f, 0.42f * frontSign);
            ct.localScale = panel ? new Vector3(0.62f, 0.46f, 0.06f) : new Vector3(0.42f, 0.32f, 0.34f);
            cgo.AddComponent<MeshFilter>().sharedMesh = MainGameBuildRiseVisual.BoxMesh;
            d.CarryR = PropRenderer(cgo, new[] { panel ? MainGameBuildRiseVisual.PanelMaterial : MainGameBuildRiseVisual.CrateMaterial });
        }

        static Renderer PropRenderer(GameObject go, Material[] mats)
        {
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.enabled = false; // SyncWorkProps shows them
            return mr;
        }

        /// <summary>Welding torch: grip, barrel, orange nozzle (second submesh). Built once, shared.</summary>
        void BuildToolMesh()
        {
            const float S = 1.5f;
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var bodyTris = new List<int>();
            var tipTris = new List<int>();
            AddBox(v, n, bodyTris, new Vector3(0f, 0f, 0f) * S, new Vector3(0.022f, 0.06f, 0.022f) * S);    // grip
            AddBox(v, n, bodyTris, new Vector3(0f, 0.06f, 0.1f) * S, new Vector3(0.026f, 0.026f, 0.1f) * S);  // barrel
            AddBox(v, n, tipTris, new Vector3(0f, 0.06f, 0.215f) * S, new Vector3(0.014f, 0.014f, 0.02f) * S); // nozzle
            var mesh = new Mesh { name = "ColonistBuildTool" };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(bodyTris, 0);
            mesh.SetTriangles(tipTris, 1);
            mesh.RecalculateBounds();
            toolMesh = mesh;
        }

        static float Frac(float x) => x - Mathf.Floor(x);

        static int StateIndex(ColonistState s)
        {
            int i = (int)s;
            return i >= 0 && i < 8 ? i : 0;
        }

        // ── Test and diagnostics hooks (EditMode tests drive the real pose code through these). ──

        /// <summary>Tests: set the dots up without a running colony. Returns false when the colonist model is missing.</summary>
        public bool DebugInit()
        {
            if (dotsRoot == null)
            {
                var root = new GameObject("Dots");
                root.transform.SetParent(transform, false);
                dotsRoot = root.transform;
            }
            Instance = this;
            EnsureAssets();
            return colonistModel != null && modelMatSets != null;
        }

        /// <summary>Tests: make a shown colonist dot at <paramref name="world"/>; returns false if the model rig did not set up.</summary>
        public bool DebugAddDot(int id, Vector3 world)
        {
            if (!DebugInit()) return false;
            var d = CreateDot(id);
            if (d.Bones == null) return false;
            dots[id] = d;
            d.T.gameObject.SetActive(true);
            d.T.position = world;
            d.R.enabled = true;
            d.Placed = true;
            d.HasLast = false;
            return true;
        }

        /// <summary>Tests: move the dot root (as the AI walk, the ship deck walk and the F key all do).</summary>
        public void DebugMove(int id, Vector3 world) { if (dots.TryGetValue(id, out var d)) d.T.position = world; }

        /// <summary>Tests: run the animation pass for <paramref name="dt"/> seconds (real and game time alike).</summary>
        public void DebugAnimate(float dt) => AnimateAll(dt, dt, Time.frameCount + (++debugFrame));
        int debugFrame;

        public Transform[] DebugBones(int id) => dots.TryGetValue(id, out var d) ? d.Bones : null;
        public Transform DebugBody(int id) => dots.TryGetValue(id, out var d) ? d.Body : null;
        public Transform DebugRoot(int id) => dots.TryGetValue(id, out var d) ? d.T : null;
        public List<Renderer> DebugSuitParts(int id) => dots.TryGetValue(id, out var d) ? d.SuitParts : null;
        public Renderer DebugSuitRenderer(int id) => dots.TryGetValue(id, out var d) ? d.R : null;
        public Quaternion[] DebugRestRotations() => restLocal;

        /// <summary>Tests: put the dot aboard in a jumpsuit (as the ship code does).</summary>
        public void DebugAboard(int id)
        {
            if (!dots.TryGetValue(id, out var d)) return;
            d.InShip = true;
            d.Elevated = true;
            SetJumpsuit(d, true);
        }

        /// <summary>Tests: seat the dot on slot <paramref name="slot"/> of the room and mark it arrived (settled), like UpdateShipInterior does.</summary>
        public bool DebugSeat(int id, StarshipRoom room, int slot, float far, Transform shipRoot)
        {
            if (!dots.TryGetValue(id, out var d)) return false;
            Vector3 spot = AssignSeat(d, room, slot, far);
            d.ShipRoom = room; d.ShipSlot = slot; d.ShipPos = spot;
            d.ShipPath.Clear();
            d.ShipFaced = true;
            d.T.position = shipRoot.TransformPoint(spot) + Vector3.up * DotLift;
            UpdatePose(d, shipRoot);
            return d.SeatValid;
        }

        /// <summary>Tests: a fresh run's frame 0. Places colonists as RefreshTargets does (straight aboard) and enters them like UpdateShipInterior; returns each one's ship-metre spot.</summary>
        public Vector3[] DebugFrameZeroAboard(int[] ids, float far, Transform shipRoot)
        {
            System.Array.Clear(roomFill, 0, roomFill.Length);
            var res = new Vector3[ids.Length];
            for (int i = 0; i < ids.Length; i++)
            {
                if (!DebugAddDot(ids[i], Vector3.zero)) return null;
                var d = dots[ids[i]];
                d.SpawnAboard = true;
                var want = StarshipInteriorDeck.RoomFor(ColonistAboardSpot.Lounge, ids[i]);
                int slot = roomFill[(int)want]++;
                EnterShip(d, want, slot, far, 0);
                d.T.position = shipRoot.TransformPoint(d.ShipPos) + Vector3.up * DotLift;
                res[i] = d.ShipPos;
                if (d.SeatValid) res[i] += Vector3.up * d.Seat.Top;
            }
            return res;
        }

        public bool DebugBoardAndSeat(int id, StarshipRoom room, int slot, float far, Transform shipRoot)
        {
            DebugAboard(id);
            return DebugSeat(id, room, slot, far, shipRoot);
        }

        /// <summary>Tests: the dot's pose state.</summary>
        public SeatPose DebugPose(int id, out float weight)
        {
            weight = 0f;
            if (!dots.TryGetValue(id, out var d)) return SeatPose.None;
            weight = d.PoseW;
            return d.PoseShown;
        }

        public SeatPose DebugPoseWanted(int id) => dots.TryGetValue(id, out var d) ? d.PoseWant : SeatPose.None;

        /// <summary>Tests: a chat partner is set (they stand up to talk).</summary>
        public void DebugSetChat(int id, int with, Transform shipRoot)
        {
            if (!dots.TryGetValue(id, out var d)) return;
            d.ChatWith = with;
            UpdatePose(d, shipRoot);
        }

        void EnsureAssets()
        {
            if (!colonistModelLooked)
            {
                colonistModelLooked = true;
                colonistModel = Resources.Load<GameObject>(ColonistModelPath);
                var smr = colonistModel != null ? colonistModel.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
                var mats = smr != null ? smr.sharedMaterials : null;
                if (mats == null || mats.Length < 2 || mats[0] == null || mats[1] == null)
                {
                    colonistModel = null; // fall back to the sphere dots
                }
                else
                {
                    bandMats = new Material[8];
                    modelMatSets = new Material[8][];
                    for (int i = 0; i < bandMats.Length; i++)
                    {
                        var c = StateColor((ColonistState)i);
                        var m = new Material(mats[1]) { name = "ColonistBand_" + (ColonistState)i, enableInstancing = true };
                        if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
                        else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                        if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", c * 0.45f);
                        bandMats[i] = m;
                        modelMatSets[i] = new[] { mats[0], m };
                    }
                    BuildScannerAssets(mats[1]);
                }
            }
            if (sphereMesh == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphereMesh = Instantiate(tmp.GetComponent<MeshFilter>().sharedMesh);
                DestroyImmediate(tmp);
            }
            if (stateMats == null)
            {
                stateMats = new Material[8];
                var shader = Shader.Find("HDRP/Unlit")
                             ?? Shader.Find("Unlit/Color")
                             ?? Shader.Find("Standard");
                for (int i = 0; i < stateMats.Length; i++)
                {
                    var c = StateColor((ColonistState)i);
                    var m = new Material(shader) { enableInstancing = true };
                    if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
                    else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                    if (m.HasProperty("_Color")) m.SetColor("_Color", c);
                    m.color = c;
                    stateMats[i] = m;
                }
            }
        }
    }
}

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Item 57: colonist hover tooltip. A small navy panel with bold white text that follows the mouse while it rests
    /// on a visible colonist dot, showing the colonist's name, skill and what they are doing right now. Hidden over UI,
    /// while a blocking menu / map is open, or when no colonist is under the pointer. Allocates nothing while idle.
    /// </summary>
    public sealed class MainGameColonistHoverTooltip : MonoBehaviour
    {
        static MainGameColonistHoverTooltip instance;
        static readonly System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult> hits =
            new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>(16);
        static UnityEngine.EventSystems.PointerEventData ped;

        RectTransform panel;
        TMPro.TextMeshProUGUI titleText, activityText;
        Canvas canvas;
        int shownId = -1;
        string shownTitle, shownActivity;
        Vector2 lastMouse = new Vector2(-1f, -1f);
        float nextCheck;

        public static void EnsureExists()
        {
            if (!Application.isPlaying || instance != null) return;
            var go = new GameObject("MainGameColonistHoverTooltip");
            instance = go.AddComponent<MainGameColonistHoverTooltip>();
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        void Build()
        {
            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1300; // under the pause menu (1400)
            var scaler = canvasGo.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var panelGo = new GameObject("Colonist Tooltip", typeof(RectTransform), typeof(UnityEngine.UI.Image),
                typeof(UnityEngine.UI.VerticalLayoutGroup), typeof(UnityEngine.UI.ContentSizeFitter));
            panelGo.transform.SetParent(canvasGo.transform, false);
            panel = panelGo.GetComponent<RectTransform>();
            panel.anchorMin = panel.anchorMax = Vector2.zero;
            panel.pivot = new Vector2(0f, 0f);
            var bg = panelGo.GetComponent<UnityEngine.UI.Image>();
            bg.color = new Color(0.05f, 0.09f, 0.22f, 0.94f); // navy
            bg.raycastTarget = false;
            var outline = panelGo.AddComponent<UnityEngine.UI.Outline>();
            outline.effectColor = new Color(0.55f, 0.75f, 1f, 0.9f);
            outline.effectDistance = new Vector2(2f, -2f);
            var vlg = panelGo.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
            vlg.padding = new RectOffset(12, 12, 8, 8);
            vlg.spacing = 2f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = vlg.childControlHeight = true;
            vlg.childForceExpandWidth = vlg.childForceExpandHeight = false;
            var fit = panelGo.GetComponent<UnityEngine.UI.ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;

            titleText = MakeText(panelGo.transform, "Name", 20f, Color.white);
            activityText = MakeText(panelGo.transform, "Activity", 18f, new Color(1f, 0.82f, 0.3f));
            panelGo.SetActive(false);
        }

        static TMPro.TextMeshProUGUI MakeText(Transform parent, string name, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TMPro.TextMeshProUGUI>();
            t.fontSize = size;
            t.fontStyle = TMPro.FontStyles.Bold;
            t.color = color;
            t.alignment = TMPro.TextAlignmentOptions.MidlineLeft;
            t.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            t.raycastTarget = false;
            return t;
        }

        static bool Blocked()
        {
            if (PauseMenuUI.IsOpen || MainMenuUI.IsOpen || MainGamePlanetMapUI.IsShowing) return true;
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null) return false;
            Vector2 pos = UnityEngine.InputSystem.Mouse.current != null
                ? UnityEngine.InputSystem.Mouse.current.position.ReadValue()
                : Vector2.zero;
            if (ped == null || ped.Equals(null)) ped = new UnityEngine.EventSystems.PointerEventData(es);
            else if (ped.position == pos && hits.Count > 0) { /* reuse below */ }
            ped.position = pos;
            hits.Clear();
            es.RaycastAll(ped, hits);
            for (int i = 0; i < hits.Count; i++)
            {
                var g = hits[i].gameObject;
                if (g == null || g.GetComponentInParent<Canvas>() == null) continue;
                // Any interactive UI element under the pointer owns it; decorative HUD chrome has raycastTarget off.
                return true;
            }
            return false;
        }

        void Hide()
        {
            shownId = -1;
            if (panel != null && panel.gameObject.activeSelf) panel.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            var dots = MainGameColonistDots.Instance;
            if (dots == null || !MainGameController.IsActive) { Hide(); return; }
            Vector2 mouse = UnityEngine.InputSystem.Mouse.current != null
                ? UnityEngine.InputSystem.Mouse.current.position.ReadValue()
                : Vector2.zero;

            if (Blocked()) { Hide(); lastMouse = mouse; return; }

            int id; string title, activity;
            if (!dots.TryGetHoveredColonist(mouse, out id, out title, out activity)) { Hide(); lastMouse = mouse; return; }

            if (panel == null) Build();
            if (id != shownId || title != shownTitle)
            {
                shownTitle = title;
                titleText.text = title;
            }
            if (id != shownId || activity != shownActivity)
            {
                shownActivity = activity;
                activityText.text = activity;
            }
            shownId = id;
            if (!panel.gameObject.activeSelf) panel.gameObject.SetActive(true);
            Place(mouse);
            lastMouse = mouse;
        }

        void Place(Vector2 mouse)
        {
            float sf = canvas != null ? canvas.scaleFactor : 1f;
            if (sf <= 0f) sf = 1f;
            Vector2 size = panel.rect.size;
            Vector2 p = mouse / sf + new Vector2(18f, 18f);
            float sw = Screen.width / sf, sh = Screen.height / sf;
            if (p.x + size.x > sw - 4f) p.x = mouse.x / sf - size.x - 18f;
            if (p.y + size.y > sh - 4f) p.y = mouse.y / sf - size.y - 12f;
            p.x = Mathf.Max(4f, p.x);
            p.y = Mathf.Max(4f, p.y);
            panel.anchoredPosition = p;
        }
    }
}

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Brian 2026-12-20 (t1386u): each colonist dot keeps the "Colonist" Unity tag and also records the camp it belongs to,
    /// so a lookup can search on colonists and camp location together. A GameObject can hold only one Unity tag, so the camp
    /// is stored on this component instead of a second tag.
    /// Brian t1388u: the camp is kept as the colonist's CurrentLocation attribute.
    /// </summary>
    public sealed class ColonistCampLocation : MonoBehaviour
    {
        /// <summary>Planet sector index of the camp (0 = Landing Basin home camp), or -1 if not set.</summary>
        public int CurrentLocation { get; private set; } = -1;
        /// <summary>Camp name, e.g. "Tharsis Highlands".</summary>
        public string CurrentLocationName { get; private set; } = "";
        /// <summary>Colonist id this dot draws.</summary>
        public int ColonistId { get; private set; } = -1;

        public void Set(int colonistId, int campIndex, string campName)
        {
            ColonistId = colonistId;
            CurrentLocation = campIndex;
            CurrentLocationName = campName ?? "";
        }

        /// <summary>Record the loaded camp on this colonist dot.</summary>
        public static void Mark(GameObject go, int colonistId, MainGameColonist colonist)
        {
            if (go == null) return;
            var m = go.GetComponent<ColonistCampLocation>();
            if (m == null) m = go.AddComponent<ColonistCampLocation>();
            // Brian t1389u: copy the colonist's own CurrentLocation, which SyncColonistLocations writes from their roster.
            int camp = colonist != null ? colonist.CurrentLocation : -1;
            string name = "";
            try
            {
                if (camp == MainGameColony.TravellingLocation) name = "Travelling";
                else if (camp >= 0 && camp < MainGamePlanetData.Sectors.Length) name = MainGamePlanetData.Sectors[camp].Name;
            }
            catch (System.Exception) { name = ""; }
            m.Set(colonistId, camp, name);
        }
    }
}
