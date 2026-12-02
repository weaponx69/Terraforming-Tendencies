using System.Collections.Generic;
using GameDevTV.RTS.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// One small dot per colonist on the roster, placed where that person is working right now:
    /// the build pad, the building they run, along the Survey Team trail, a bed (resting), or their
    /// home — a finished Habitat Domes, or the Command Post if none are finished (idle, suiting up,
    /// research, sick). Habitat dots wander a little around their ring slot. Dots at the Command Post
    /// stay inside the hull at floor level and are hidden while they remain there; they appear at
    /// the door and walk out to a job, survey, or dome, and disappear again on arrival back inside.
    /// Dots glide between tiles on the colony clock (Time.deltaTime, so pause freezes them and 2x/4x
    /// speed them up) and jump on End Week.
    /// Not walking avatars: no NavMesh, no pathfinding, no labels, no colliders, no lights.
    /// Hidden while the Survey Team card is armed so they can't be mistaken for a ? or the snap.
    /// </summary>
    public sealed class MainGameColonistDots : MonoBehaviour
    {
        public static MainGameColonistDots Instance { get; private set; }

        const float DotScale = 0.42f;
        const float DotLift = 0.45f;
        // Tighter rings so a home of ~10 plus a 0.4-0.6 wander stays inside the hex
        // (inradius = HexHeight/2 ≈ 2.17).
        const float RingRadius = 1.05f;
        const float RingStep = 0.4f;
        const int PerRing = 10;
        const float WanderMin = 0.4f;
        const float WanderMax = 0.6f;
        const float WanderPeriodMin = 8f;
        const float WanderPeriodMax = 12f;
        const float HexMargin = 0.25f;
        // ColonyGroundMesh.PostMesh hull cylinder radius 0.95, times the seated root scale (1.42).
        // Stay-at-camp dots sit at floor level inside this hull and are not drawn until they walk out.
        const float CpHullRadiusLocal = 0.95f;
        const float CpDefaultRootScale = 1.42f;
        const int CpPackRings = 2;
        /// <summary>Walking pace: about 2 tiles per colony day; long trips still finish within 1 colony day.</summary>
        const float TilesPerColonyDay = 2f;
        const float TargetRefreshSeconds = 0.25f;

        sealed class Dot
        {
            public Transform T;
            public MeshRenderer R;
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
            public bool AtCommandPost;
        }

        readonly Dictionary<int, Dot> dots = new();
        readonly Dictionary<int, Vector3> tileWorld = new();
        readonly Dictionary<int, int> slotCounter = new();
        readonly HashSet<int> alive = new();
        readonly List<int> removeScratch = new();
        Material[] stateMats;
        Mesh sphereMesh;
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

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var d in dots.Values)
                if (d.T != null) Destroy(d.T.gameObject);
            dots.Clear();
            if (stateMats != null)
                foreach (var m in stateMats)
                    if (m != null) Destroy(m);
            stateMats = null;
            if (sphereMesh != null) Destroy(sphereMesh);
            sphereMesh = null;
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
            float hexIn = ColonyTileGrid.HexHeight * 0.5f - HexMargin;
            foreach (var d in dots.Values)
            {
                if (d.Progress < 1f)
                {
                    SetDotShown(d, true);
                    d.Progress = Mathf.Min(1f, d.Progress + dt / d.Duration);
                    Vector3 p = Vector3.Lerp(d.From, d.To, d.Progress);
                    p.y += Mathf.Sin(d.Progress * Mathf.PI) * 0.35f;
                    d.T.position = p;
                    if (d.Progress >= 1f)
                        SetDotShown(d, !d.AtCommandPost);
                    continue;
                }
                SetDotShown(d, !d.AtCommandPost);
                if (d.AtCommandPost) continue;
                if (!Wanders(d.State)) continue;
                float maxR = d.WanderMaxR > 0.01f ? d.WanderMaxR : hexIn;
                StepWander(d, dt, maxR, maxR * maxR);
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

            slotCounter.Clear();
            alive.Clear();
            foreach (var c in colony.Roster)
            {
                alive.Add(c.Id);
                int home = colony.DotHomeTile(c);
                int tile = colony.ColonistDotTile(c, home, rest, trail);
                slotCounter.TryGetValue(tile, out int slot);
                slotCounter[tile] = slot + 1;

                if (!dots.TryGetValue(c.Id, out var d))
                {
                    d = CreateDot(c.Id);
                    dots[c.Id] = d;
                }
                if (d.State != c.State)
                {
                    d.State = c.State;
                    d.R.sharedMaterial = stateMats[StateIndex(c.State)];
                }
                if (d.Tile == tile && d.Slot == slot && d.Placed) continue;
                if (!TryTileWorld(ctrl, tile, out Vector3 center)) continue;

                bool atCp = tile == colony.DotHomeTile();
                Vector3 packOrigin = center;
                Vector3 target;
                if (atCp)
                {
                    target = CommandPostInterior(center, slot, out packOrigin);
                    d.AtCommandPost = true;
                    d.WanderMaxR = 0f;
                }
                else
                {
                    target = center + SlotOffset(slot) + Vector3.up * DotLift;
                    d.AtCommandPost = false;
                    d.WanderMaxR = hexInDefault();
                }
                bool tileChanged = d.Tile != tile;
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
                    SetDotShown(d, !atCp);
                    continue;
                }
                // Slot reshuffles inside the Command Post stay hidden; no visible hop in the hull.
                if (atCp && !tileChanged)
                {
                    d.T.position = target;
                    d.From = d.To = target;
                    d.Progress = 1f;
                    SetDotShown(d, false);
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

        static float hexInDefault() => ColonyTileGrid.HexHeight * 0.5f - HexMargin;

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

        static bool Wanders(ColonistState s) =>
            s == ColonistState.Idle
            || s == ColonistState.Researching
            || s == ColonistState.Sick
            || s == ColonistState.SuitingUp
            || s == ColonistState.Resting;

        static void StepWander(Dot d, float dt, float hexIn, float hexInSq)
        {
            int id = d.ColonistId;
            float u = Frac(id * 0.173f);
            float v = Frac(id * 0.371f);
            float period = WanderPeriodMin + (WanderPeriodMax - WanderPeriodMin) * u;
            float radius = WanderMin + (WanderMax - WanderMin) * v;
            if (radius > hexIn) radius = hexIn;
            d.WanderPhase += dt * (Mathf.PI * 2f / period);
            if (d.WanderPhase > 64f * Mathf.PI) d.WanderPhase -= 64f * Mathf.PI;
            float a = d.WanderPhase;
            float ox = Mathf.Cos(a) * radius;
            float oz = Mathf.Sin(a * 0.85f + u * 2f) * radius;
            float x = d.To.x + ox - d.TileCenter.x;
            float z = d.To.z + oz - d.TileCenter.z;
            float magSq = x * x + z * z;
            if (magSq > hexInSq && magSq > 0.0001f)
            {
                float inv = hexIn / Mathf.Sqrt(magSq);
                x *= inv;
                z *= inv;
            }
            d.T.position = new Vector3(d.TileCenter.x + x, d.To.y, d.TileCenter.z + z);
        }

        static float Frac(float x) => x - Mathf.Floor(x);

        static int StateIndex(ColonistState s)
        {
            int i = (int)s;
            return i >= 0 && i < 8 ? i : 0;
        }

        void EnsureAssets()
        {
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
