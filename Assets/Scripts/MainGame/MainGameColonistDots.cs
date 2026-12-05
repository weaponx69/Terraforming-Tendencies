using System.Collections.Generic;
using GameDevTV.RTS.Player;
using UnityEngine;
using UnityEngine.Rendering;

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
    /// speed them up) and jump on End Week.
    /// Not walking avatars: no NavMesh, no pathfinding, no labels, no colliders, no lights.
    /// Hidden while the Survey Team card is armed so they can't be mistaken for a ? or the snap.
    /// </summary>
    public sealed class MainGameColonistDots : MonoBehaviour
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
        // Item 27: hidden indoor spot inside a Habitat Domes / other pressurized tile (never drawn).
        const float DomeInteriorR = 0.5f;
        const int IndoorPackSlots = 12;
        /// <summary>Walking pace: about 2 tiles per colony day; long trips still finish within 1 colony day.</summary>
        const float TilesPerColonyDay = 2f;
        const float TargetRefreshSeconds = 0.25f;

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
            /// <summary>Item 27: target is inside a pressurized building (renderer off, transform kept there).</summary>
            public bool Indoor;
        }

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
        const float ModelWalkSpeed = 0.56f;   // game units per second the walk clip covers at speed 1
        GameObject colonistModel;
        bool colonistModelLooked;
        Material[] bandMats;
        Material[][] modelMatSets;
        Transform dotsRoot;
        int lastWeek = int.MinValue;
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
            var root = new GameObject("Dots");
            root.transform.SetParent(transform, false);
            dotsRoot = root.transform;
        }

        void OnApplicationQuit() => quitting = true;

        // ── Item 28 step (d): the player walks one colonist's dot. Visual only; the sim is untouched. ──

        /// <summary>Put the colonist's dot at <paramref name="position"/> (shown) and stop the AI walk.</summary>
        public bool BeginControl(int id, Vector3 position)
        {
            if (!dots.TryGetValue(id, out var d) || d.T == null) return false;
            ControlledId = id;
            if (!d.T.gameObject.activeSelf) d.T.gameObject.SetActive(true);
            d.T.position = position;
            d.From = d.To = position;
            d.Progress = 1f;
            d.Placed = true;
            SetDotShown(d, true);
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
            d.From = d.To = d.T.position;
            d.Progress = 1f;
            d.Tile = int.MinValue;
            d.Indoor = false;
            SetDotShown(d, true);
        }

        void OnDestroy()
        {
            if (Instance == this) { Instance = null; ControlledId = -1; }
            foreach (var d in dots.Values)
                if (d.T != null) Destroy(d.T.gameObject);
            dots.Clear();
            if (stateMats != null)
                foreach (var m in stateMats)
                    if (m != null) Destroy(m);
            stateMats = null;
            if (sphereMesh != null) Destroy(sphereMesh);
            sphereMesh = null;
            if (bandMats != null)
                foreach (var m in bandMats)
                    if (m != null) Destroy(m);
            bandMats = null;
            modelMatSets = null;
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
                RefreshTargets(ctrl, colony, snap: weekJump);
                lastWeek = colony.Week;
            }

            float dt = Time.deltaTime; // scaled: 0 while paused, faster at 2x/4x
            if (dt <= 0f) return;
            // Only walking dots need per-frame work; settled dots keep the position and visibility RefreshTargets gave them.
            foreach (var d in dots.Values)
            {
                if (d.Progress >= 1f) continue;
                SetDotShown(d, true);
                d.Progress = Mathf.Min(1f, d.Progress + dt / d.Duration);
                Vector3 p = Vector3.Lerp(d.From, d.To, d.Progress);
                p.y += Mathf.Sin(d.Progress * Mathf.PI) * 0.35f;
                d.T.position = p;
                if (d.Progress >= 1f)
                    SetDotShown(d, !d.Indoor);
            }
        }

        void RefreshTargets(MainGameController ctrl, MainGameColony colony, bool snap)
        {
            EnsureAssets();
            int rest = colony.DotRestTile();
            var mission = MainGameSurveyMission.Instance;
            int trail = mission != null ? mission.CurrentTrailTile : -1;
            float secondsPerDay = MainGameTimeLapse.SecondsPerWeekNormal / MainGameColonyTime.DaysPerWeek;
            float tileStep = ColonyTileGrid.HexHeight;

            int cpTile = colony.DotHomeTile();
            slotCounter.Clear();
            alive.Clear();
            foreach (var c in colony.Roster)
            {
                alive.Add(c.Id);
                int home = colony.DotHomeTile(c);
                int tile = colony.ColonistDotTile(c, home, rest, trail);
                bool outdoors = colony.DotIsOutdoors(c);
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
                else
                {
                    target = center + SlotOffset(slot) + Vector3.up * DotLift;
                }
                bool wasIndoor = d.Indoor;
                bool tileChanged = d.Tile != tile;
                d.Indoor = indoor;
                d.Tile = tile;
                d.Slot = slot;
                d.TileCenter = packOrigin;
                if (!d.Placed || snap)
                {
                    if (!d.T.gameObject.activeSelf) d.T.gameObject.SetActive(true);
                    d.T.position = target;
                    d.From = d.To = target;
                    d.Progress = 1f;
                    d.Placed = true;
                    SetDotShown(d, outdoors);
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
                    continue;
                }
                d.From = d.T.position;
                d.To = target;
                d.Progress = 0f;
                SetDotShown(d, true);
                float tiles = Vector3.Distance(d.From, d.To) / Mathf.Max(0.01f, tileStep);
                float walk = tiles / TilesPerColonyDay * secondsPerDay;
                // Slot shuffles on the same tile are quick; trips cap at one colony day.
                d.Duration = tileChanged ? Mathf.Clamp(walk, 0.25f, secondsPerDay) : 0.3f;
            }

            removeScratch.Clear();
            foreach (var id in dots.Keys)
                if (!alive.Contains(id)) removeScratch.Add(id);
            foreach (var id in removeScratch)
            {
                if (dots[id].T != null) Destroy(dots[id].T.gameObject);
                dots.Remove(id);
            }
        }

        void CacheCommandPost()
        {
            if (commandPostVisual != null) return;
            var go = GameObject.Find("MainGameCommandPost");
            if (go == null)
            {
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

        /// <summary>Item 27: a standing spot just outside the Command Post hull (suiting up at the door, or a pad when the camp has no dome).</summary>
        Vector3 CommandPostDoor(Vector3 tileCenter, int slot, out Vector3 packOrigin)
        {
            CacheCommandPost();
            packOrigin = commandPostVisual != null ? commandPostVisual.position : tileCenter;
            int ring = slot / PerRing;
            int k = slot % PerRing;
            float angle = (k + ring * 0.5f) * (Mathf.PI * 2f / PerRing);
            float r = CpHullRadiusLocal * commandPostScale + 0.5f + ring * RingStep;
            return new Vector3(packOrigin.x + Mathf.Cos(angle) * r, packOrigin.y + DotLift, packOrigin.z + Mathf.Sin(angle) * r);
        }

        static void SetDotShown(Dot d, bool shown)
        {
            if (d.R != null && d.R.enabled != shown)
                d.R.enabled = shown;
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

        Dot CreateDot(int id)
        {
            var go = new GameObject("ColonistDot_" + id);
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
                Destroy(col);
            var r = body.GetComponentInChildren<SkinnedMeshRenderer>(true);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.sharedMaterials = modelMatSets[0];
            go.SetActive(false); // shown once it has a tile position
            return new Dot
            {
                T = go.transform,
                R = r,
                Body = body.transform,
                Anim = body.GetComponentInChildren<Animator>(true),
                ColonistId = id,
                WanderPhase = Frac(id * 0.619f) * (Mathf.PI * 2f)
            };
        }

        void ApplyStateLook(Dot d, ColonistState s)
        {
            int i = StateIndex(s);
            if (d.Body != null && modelMatSets != null)
                d.R.sharedMaterials = modelMatSets[i];
            else
                d.R.sharedMaterial = stateMats[i];
        }

        /// <summary>
        /// Visual only, after the dot code has moved each root: stand the colonist on the ground (no floating, no
        /// trip arc), face the way it is moving, and walk or idle. Positions, timing and states are untouched.
        /// </summary>
        void LateUpdate()
        {
            if (quitting || colonistModel == null) return;
            float dt = Time.deltaTime; // 0 while paused: animation and facing freeze with the colony clock
            if (dt <= 0f) return;
            foreach (var d in dots.Values)
            {
                if (d.Body == null || d.T == null) continue;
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
                if (d.Anim != null && !d.AnimSeeded)
                {
                    d.Anim.Play("Idle", 0, Frac(d.ColonistId * 0.37f));
                    d.AnimSeeded = true;
                }
                float dist = step.magnitude;
                bool teleport = dist > 2f;
                float speed = teleport ? 0f : dist / dt;
                bool walking = speed > 0.05f;
                if (walking)
                {
                    var face = Quaternion.LookRotation(step / dist, Vector3.up);
                    d.Body.rotation = Quaternion.Slerp(d.Body.rotation, face, 1f - Mathf.Exp(-12f * dt));
                }
                if (d.Anim != null)
                {
                    if (walking != d.Walking)
                    {
                        d.Anim.CrossFade(walking ? "Walk" : "Idle", 0.15f);
                        d.Walking = walking;
                    }
                    d.Anim.speed = walking ? Mathf.Clamp(speed / ModelWalkSpeed, 0.5f, 2.5f) : 1f;
                }
                float fallback = pos.y - DotLift;
                float ground = ColonyTileGrid.SampleGroundY(pos);
                if (Mathf.Abs(ground - fallback) > 1.5f) ground = fallback;
                d.Body.position = new Vector3(pos.x, ground, pos.z);
            }
        }

        static float Frac(float x) => x - Mathf.Floor(x);

        static int StateIndex(ColonistState s)
        {
            int i = (int)s;
            return i >= 0 && i < 8 ? i : 0;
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
                        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", c * 0.45f);
                        bandMats[i] = m;
                        modelMatSets[i] = new[] { mats[0], m };
                    }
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
                var shader = Shader.Find("Universal Render Pipeline/Unlit")
                             ?? Shader.Find("Unlit/Color")
                             ?? Shader.Find("Standard");
                for (int i = 0; i < stateMats.Length; i++)
                {
                    var c = StateColor((ColonistState)i);
                    var m = new Material(shader) { enableInstancing = true };
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                    if (m.HasProperty("_Color")) m.SetColor("_Color", c);
                    m.color = c;
                    stateMats[i] = m;
                }
            }
        }
    }
}
