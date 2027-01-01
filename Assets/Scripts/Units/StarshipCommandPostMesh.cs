using System.Collections.Generic;
using GameDevTV.RTS.Utilities;
using UnityEngine;

namespace GameDevTV.RTS.Units
{
    /// <summary>
    /// Starship Command Post (Brian t70u/t72u/t73u, 2026-12-05). Cosmetic only: a true-scale SpaceX Starship (Ship 2 /
    /// Mars variant: 9 m across, 50 m long) tipped onto its heat-shield side and cushioned by Pathfinder-style tip-over
    /// airbags, drawn on the Command Post's existing "Site Mesh" renderer (same object, pivot, root scale 1.42 and
    /// colliders as the lander model, so seating, bunks, costs, placement and selection are untouched).
    /// Modelled in metres next to 1.8 m colonists (1 m = 0.4 world units): stainless hull, ogive nose, black heat-shield
    /// tiles on the windward side, chines, 2 forward + 2 aft flaps, 3 sea-level + 3 vacuum Raptors, a tidy row of
    /// leeward crew ports in the forward payload cabin, an airlock door with a bridge to a crew lift tower and cage, lamps, and
    /// squashed off-white Vectran airbag lobes with dust. Ship frame: axis along +X with x = 0 at the airlock, nose
    /// toward +X, crew side toward -Z; the finished mesh is turned 180 degrees so the crew side faces the colony camera.
    /// <see cref="Seat"/> sets the Site Mesh down level (zero pitch and roll) on the ground under the hull, with a level pad where the terrain is lower. Switch back to the lander model: set
    /// <see cref="UseStarship"/> to false.
    /// </summary>
    public static class StarshipCommandPostMesh
    {
        /// <summary>true = Starship Command Post (default); false = the previous lander model (kept intact).</summary>
        public static readonly bool UseStarship = true;

        // ── Scale ──
        public const float WorldPerMeter = 0.4f;            // colonist 1.8 m = 0.72 world units
        const float RootScale = 1.42f;                      // MainGameController scales the Command Post root
        public const float MeterToLocal = WorldPerMeter / RootScale;

        // ── Shape (metres, ship frame) ──
        public const float Radius = 4.5f;                   // 9 m diameter
        public const float Length = 50f;
        public const float DoorFromAft = 29f;               // airlock 29 m up from the engine end
        public const float AftX = -DoorFromAft;
        public const float TipX = Length - DoorFromAft;
        public const float NoseLength = 17f;
        public const float NoseStartX = TipX - NoseLength;
        public const float AxisY = Radius + 0.02f;          // Brian t642u: no airbags; the hull rests on the regolith pad
        const float TileCentre = -90f, TileHalfSpan = 85f;  // heat shield faces the ground
        const float ChineAngle = -5f;                       // chine / flap line (and its mirror at 180 - 5)
        const float DoorAngle = 8f;                         // airlock just above the tile line
        const float TowerZ = -5.7f, TowerHalf = 0.9f;       // crew lift tower beside the airlock
        const float CageHalf = 0.8f, CageHeight = 2.4f;
        static readonly float Ogive = (Radius * Radius + NoseLength * NoseLength) / (2f * Radius);

        // Materials (submesh order)
        const int Steel = 0, Tiles = 1, Engine = 2, Glow = 3, Fabric = 4, FabricDust = 5, Solar = 6, White = 7, Dark = 8, Seam = 9, PortGlass = 10, PortFrame = 11;
        const int SubCount = 12;

        static Mesh mesh;
        static Material[] mats;

        public static Mesh Mesh { get { if (mesh == null) mesh = Build(); return mesh; } }

        public static Material[] Materials
        {
            get
            {
                if (mats != null && mats[0] != null) return mats;
                mats = new[]
                {
                    Lit("StarshipSteel", new Color(0.78f, 0.80f, 0.83f), 0.6f, 0.62f, Color.black),
                    Lit("StarshipTiles", new Color(0.06f, 0.06f, 0.07f), 0f, 0.25f, Color.black),
                    Lit("StarshipEngine", new Color(0.22f, 0.21f, 0.23f), 0.75f, 0.42f, Color.black),
                    Lit("StarshipGlow", new Color(0.16f, 0.22f, 0.30f), 0f, 0.85f, new Color(0.70f, 0.88f, 1f) * 1.5f),
                    Lit("StarshipAirbag", new Color(0.86f, 0.81f, 0.70f), 0f, 0.18f, Color.black),
                    Lit("StarshipAirbagDust", new Color(0.70f, 0.50f, 0.33f), 0f, 0.08f, Color.black),
                    Lit("StarshipSolar", new Color(0.06f, 0.10f, 0.22f), 0.35f, 0.8f, Color.black),
                    Lit("StarshipWhite", new Color(0.88f, 0.88f, 0.86f), 0.1f, 0.5f, Color.black),
                    Lit("StarshipDark", new Color(0.12f, 0.12f, 0.13f), 0.4f, 0.35f, Color.black),
                    Lit("StarshipSeam", new Color(0.58f, 0.60f, 0.63f), 0.6f, 0.5f, Color.black),
                    Lit("StarshipPortGlass", new Color(0.16f, 0.20f, 0.26f), 0.15f, 0.88f, Color.black),
                    Lit("StarshipPortFrame", new Color(0.74f, 0.75f, 0.78f), 0.35f, 0.55f, Color.black),
                };
                return mats;
            }
        }

        // ── Shared lookups for the colonist dots and ride-along (all visual) ──

        /// <summary>The Command Post building (renamed "Command Post #1" in play, so it is found by type too).</summary>
        public static Transform FindCommandPost()
        {
            var go = GameObject.Find("MainGameCommandPost");
            if (go != null) return go.transform;
            foreach (var bb in Object.FindObjectsByType<BaseBuilding>(FindObjectsInactive.Exclude))
                if (bb != null && bb.BuildingSO != null
                    && bb.BuildingSO.Name.IndexOf("Command Post", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return bb.transform;
            return null;
        }

        static readonly Dictionary<Transform, Transform> frames = new Dictionary<Transform, Transform>();

        /// <summary>The renderer transform carrying the ship (tilted by <see cref="Seat"/>), else the building root.</summary>
        static Transform Frame(Transform cp)
        {
            if (cp == null) return null;
            if (frames.TryGetValue(cp, out var f) && f != null && f.gameObject.activeInHierarchy) return f;
            if (mesh != null)
                foreach (var mf in cp.GetComponentsInChildren<MeshFilter>(false))
                    if (mf != null && mf.sharedMesh == mesh) { frames[cp] = mf.transform; return mf.transform; }
            return cp;
        }

        /// <summary>
        /// Destroy all Starship visual and collider children under the shared Command Post root (Site Mesh,
        /// Starship Hull Collider, Starship Landing Pad, CrewLiftCage, StarshipInterior3D, and any burial mound/tunnel),
        /// while keeping the logical Command Post root, Selection Indicator, BuildingInterior3D, and other hubs intact.
        /// </summary>
        public static bool DestroyStarship(Transform cp)
        {
            if (cp == null) return false;
            bool removed = false;
            frames.Remove(cp);
            for (int i = cp.childCount - 1; i >= 0; i--)
            {
                var child = cp.GetChild(i);
                if (child == null) continue;
                string n = child.name;
                bool isShipChild = n == "Site Mesh"
                    || n == "Starship Hull Collider"
                    || n == LandingPadName
                    || n == CrewLiftCageName
                    || n == "Regolith Burial Mound"
                    || n == "Airlock Tunnel Mouth";
                if (!isShipChild)
                {
                    var mf = child.GetComponent<MeshFilter>();
                    if (mf != null && mesh != null && mf.sharedMesh == mesh) isShipChild = true;
                }
                if (!isShipChild) continue;
                RemovePad(child);
                child.gameObject.SetActive(false);
                if (Application.isPlaying) Object.Destroy(child.gameObject);
                else Object.DestroyImmediate(child.gameObject);
                removed = true;
            }
            for (int i = pads.Count - 1; i >= 0; i--)
                if (pads[i].Site == null || !pads[i].Site.gameObject.activeInHierarchy) pads.RemoveAt(i);
            return removed;
        }

        /// <summary>
        /// Freshly build and seat the Starship Site Mesh (plus landing pad, hull collider, and crew lift cage)
        /// under the shared Command Post root. Idempotent if an active seated Starship already exists.
        /// </summary>
        public static Transform RebuildStarship(Transform cp)
        {
            if (cp == null || !UseStarship) return null;
            if (HasSeatedShip(cp)) return Frame(cp);
            DestroyStarship(cp);

            var go = new GameObject("Site Mesh");
            go.layer = cp.gameObject.layer;
            go.transform.SetParent(cp, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mf.sharedMesh = Mesh;
            mr.sharedMaterials = Materials;
            frames[cp] = go.transform;
            Seat(go.transform);
            EnsureCrewLiftCageOn(go.transform);
            return go.transform;
        }

        // The colony camera looks toward -Z, so the finished mesh is turned 180 degrees about Y: the crew side
        // (built toward -Z) faces the camera. Self-inverse.
        /// <summary>PK 42D: the transform carrying the ship mesh (the interior hangs under it), else the building root.</summary>
        public static Transform ShipFrame(Transform cp) => Frame(cp);

        static Vector3 Turn(Vector3 v) => new Vector3(-v.x, v.y, -v.z);
        static Vector3 ToShip(Transform f, Vector3 world) => Turn(f.InverseTransformPoint(world)) / MeterToLocal;
        static Vector3 FromShip(Transform f, Vector3 m) => f.TransformPoint(Turn(m * MeterToLocal));
        static float WorldPerShipMeter(Transform f) => Mathf.Max(0.01f, f.lossyScale.x * MeterToLocal);

        /// <summary>Horizontally inside the hull (plus a margin in world units).</summary>
        public static bool InsideHull(Transform cp, Vector3 world, float marginWorld)
        {
            var f = Frame(cp);
            if (f == null) return false;
            Vector3 m = ToShip(f, world);
            float mg = marginWorld / WorldPerShipMeter(f);
            return InHullM(m.x, m.z, mg);
        }

        /// <summary>Brian t678u (visual only): true when the seated Starship mesh carries <paramref name="cp"/>'s frame.</summary>
        public static bool HasSeatedShip(Transform cp)
        {
            var f = Frame(cp);
            return f != null && f != cp;
        }

        /// <summary>
        /// Brian t678u (visual only): horizontally inside the hull or the crew lift tower and its bridge, plus a margin in
        /// world units. Power tubes to the ship stop just outside this.
        /// </summary>
        public static bool InsideHullOrLift(Transform cp, Vector3 world, float marginWorld)
        {
            var f = Frame(cp);
            if (f == null) return false;
            Vector3 m = ToShip(f, world);
            float mg = marginWorld / WorldPerShipMeter(f);
            return InHullOrLiftM(m.x, m.z, mg);
        }

        // Brian t678u: the hull, the engine end (RadiusAt is 0 aft of AftX, but the Raptor bells stick out there) and the
        // crew lift tower with its bridge.
        static bool InHullOrLiftM(float x, float z, float mg) =>
            (x > AftX - 0.6f - mg && x < TipX + mg && Mathf.Abs(z) < (x < AftX ? Radius : RadiusAt(x)) + mg)
            || (Mathf.Abs(x) <= TowerHalf + 0.5f + mg && z >= TowerZ - TowerHalf - mg && z <= 0f);

        // Routing for tubes and the ground cable also keeps out from under the aft and forward flaps.
        static bool InRouteM(float x, float z, float mg) =>
            InHullOrLiftM(x, z, mg)
            || Mathf.Abs(z) < Mathf.Max(FlapReach(x, AftX + 1.5f, AftX + 12.5f, AftX + 3.5f, AftX + 10.5f, 4.2f),
                                        FlapReach(x, NoseStartX + 2f, NoseStartX + 10f, NoseStartX + 4f, NoseStartX + 8.5f, 3.0f)) + mg;

        /// <summary>
        /// Brian t681u (visual only): a tube to the ship from a building beyond the engine end or the nose plugs into the hull
        /// side just forward of the Raptor bells (or on the nose cone past the forward flaps), going round the corner, instead
        /// of into the engines or the nose. <paramref name="socketWorld"/> is where the straight line first meets the ship.
        /// Returns false (and leaves the socket alone) when that point is already on the hull side.
        /// </summary>
        public static bool EndFaceToSide(Transform cp, Vector3 socketWorld, Vector3 fromWorld, float gapWorld, float clearWorld,
            List<Vector3> via, out Vector3 sideSocket)
        {
            via.Clear();
            sideSocket = socketWorld;
            var f = Frame(cp);
            if (f == null) return false;
            Vector3 s = ToShip(f, socketWorld), o = ToShip(f, fromWorld);
            bool aft = s.x < AftX + 0.3f, nose = s.x > TipX - 4f;
            if (!aft && !nose) return false;
            float wpm = WorldPerShipMeter(f), gg = gapWorld / wpm, cg = clearWorld / wpm;
            float side = o.z < 0f ? -1f : 1f;
            float sx = aft ? AftX + 0.75f : NoseStartX + 11.5f;
            float r = RadiusAt(sx);
            float cx = aft ? AftX - 0.6f - cg : TipX + cg;
            float y = s.y;
            via.Add(FromShip(f, new Vector3(cx, Mathf.Lerp(o.y, y, 0.7f), side * (r + cg))));
            sideSocket = FromShip(f, new Vector3(sx, y, side * (r + gg)));
            return true;
        }

        /// <summary>
        /// Brian t681u (visual only): <paramref name="world"/> brought down to no higher than <paramref name="yShipM"/> ship
        /// metres (the hull bottom is at AxisY - Radius), so a tube collar beside the ship sits low, under the hold floor.
        /// </summary>
        public static Vector3 NoHigherThanShipY(Transform cp, Vector3 world, float yShipM)
        {
            var f = Frame(cp);
            if (f == null) return world;
            Vector3 m = ToShip(f, world);
            if (m.y <= yShipM) return world;
            m.y = yShipM;
            return FromShip(f, m);
        }

        static bool liftMode;

        /// <summary>
        /// Brian t678u (visual only): <paramref name="world"/> moved straight out from the ship (across the hull, or past the
        /// nose / engines at the ends) until it is at least <paramref name="clearWorld"/> off the hull and crew lift.
        /// Unchanged when it is already that far off.
        /// </summary>
        public static Vector3 PushOffHull(Transform cp, Vector3 world, float clearWorld)
        {
            var f = Frame(cp);
            if (f == null) return world;
            Vector3 m = ToShip(f, world);
            float mg = clearWorld / WorldPerShipMeter(f);
            if (!InRouteM(m.x, m.z, mg)) return world;
            float side = m.z < 0f ? -1f : 1f;
            Vector3 best = m;
            for (float s = 0.1f; s < 30f; s += 0.1f)
            {
                if (!InRouteM(m.x, m.z + side * s, mg)) { best = new Vector3(m.x, m.y, m.z + side * s); break; }
                if (m.x > TipX - 2f && !InRouteM(m.x + s, m.z, mg)) { best = new Vector3(m.x + s, m.y, m.z); break; }
                if (m.x < AftX + 2f && !InRouteM(m.x - s, m.z, mg)) { best = new Vector3(m.x - s, m.y, m.z); break; }
            }
            Vector3 w = FromShip(f, best);
            w.y = world.y;
            return w;
        }

        /// <summary>
        /// Brian t678u (visual only): <see cref="RouteAroundHull"/> round the hull and the crew lift tower (not the wide
        /// footprint), for the power tubes and the ground cable so neither runs through the Starship.
        /// </summary>
        public static void RouteAroundHullAndLift(Transform cp, Vector3 a, Vector3 b, List<Vector3> via, float clearWorld, float straightClearWorld)
        {
            liftMode = true;
            try { RouteAroundHull(cp, a, b, via, clearWorld, false, straightClearWorld); }
            finally { liftMode = false; }
        }

        static bool InHullM(float x, float z, float mg) =>
            x > AftX - 0.6f - mg && x < TipX + mg && Mathf.Abs(z) < RadiusAt(x) + mg;

        /// <summary>True when the straight ship-metre segment (x0,z0)-(x1,z1) touches the hull grown by <paramref name="mg"/> metres.</summary>
        static bool SegmentHitsHull(float x0, float z0, float x1, float z1, float mg, bool vis = false)
        {
            float len = Mathf.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
            int n = Mathf.Max(2, Mathf.CeilToInt(len / 0.3f));
            for (int i = 0; i <= n; i++)
            {
                float u = i / (float)n;
                if (InWalkM(vis, Mathf.Lerp(x0, x1, u), Mathf.Lerp(z0, z1, u), mg)) return true;
            }
            return false;
        }

        /// <summary>PK 42B: inside the visual footprint (hull, flaps, crew lift tower, airbags) in ship metres.</summary>
        static bool InVisualM(float x, float z, float mg) =>
            x > AftX - 0.6f - mg && x < TipX + mg && Mathf.Abs(z) < VisualHalfWidth(x) + mg;

        static bool InWalkM(bool vis, float x, float z, float mg) => vis ? InVisualM(x, z, mg) : liftMode ? InRouteM(x, z, mg) : InHullM(x, z, mg);

        /// <summary>
        /// Survey Team walks (2026-12-16): true when <paramref name="world"/> is inside the hull, the aft or forward flaps, or the
        /// crew lift tower (plus a margin in world units). Not the old airbag lobes, which were removed from the ship.
        /// </summary>
        public static bool InsideSurveyFootprint(Transform cp, Vector3 world, float marginWorld)
        {
            var f = Frame(cp);
            if (f == null) return false;
            Vector3 m = ToShip(f, world);
            return InRouteM(m.x, m.z, marginWorld / WorldPerShipMeter(f));
        }

        /// <summary>
        /// Survey Team walks (2026-12-16): a trail tile under the Starship (its centre inside the hull, flaps or lift tower) is not a
        /// place the team can stand, and a leg that ends there used to fall back to the straight line through the ship. Move such a
        /// walking point straight out, sideways, to <paramref name="clearWorld"/> off the hull / flaps / lift, on the side facing
        /// <paramref name="toward"/> (the other end of the leg; the lift / airlock side, -Z in the ship frame, when that gives no side).
        /// Past the nose or the engines it steps out beyond that end instead when that is nearer. Unchanged when already clear.
        /// </summary>
        public static Vector3 PushOutForSurvey(Transform cp, Vector3 world, Vector3 toward, float clearWorld)
        {
            var f = Frame(cp);
            if (cp == null || f == null) return world;
            float wpm = WorldPerShipMeter(f);
            float cm = clearWorld / wpm;
            Vector3 p = ToShip(f, world);
            if (!InRouteM(p.x, p.z, 0.05f / wpm)) return world;
            Vector3 t = ToShip(f, toward);
            float side = Mathf.Abs(t.z) > 0.3f ? Mathf.Sign(t.z) : Mathf.Abs(p.z) > 0.3f ? Mathf.Sign(p.z) : -1f;
            float xc = (AftX + TipX) * 0.5f;
            bool found = false;
            Vector3 best = p;
            float bestD = float.PositiveInfinity;
            void March(float dx, float dz)
            {
                for (float s = 0.1f; s < 40f; s += 0.1f)
                {
                    float x = p.x + dx * s, z = p.z + dz * s;
                    if (InRouteM(x, z, cm)) continue;
                    float d = (x - p.x) * (x - p.x) + (z - p.z) * (z - p.z);
                    if (d < bestD) { bestD = d; best = new Vector3(x, p.y, z); found = true; }
                    return;
                }
            }
            March(0f, side);
            if (p.x > xc) March(1f, 0f); else March(-1f, 0f);
            if (!found) return world;
            Vector3 w = FromShip(f, best);
            w.y = world.y;
            return w;
        }

        /// <summary>Tests (2026-12-16): the ground point at ship-frame metres (<paramref name="x"/>, <paramref name="z"/>) of the seated Starship.</summary>
        public static Vector3 SurveyTestShipPoint(Transform cp, float x, float z)
        {
            var f = Frame(cp);
            Vector3 w = f != null ? FromShip(f, new Vector3(x, 0f, z)) : cp.position;
            w.y = 0f;
            return w;
        }

        /// <summary>How far (world units) a detour waypoint stands off the hull.</summary>
        public const float RouteClearWorld = 0.7f;

        /// <summary>
        /// Walk-around route (Brian t495u): if the straight line <paramref name="a"/> to <paramref name="b"/> would pass under the
        /// hull, <paramref name="via"/> gets the shortest chain of perimeter waypoints (each <paramref name="clearWorld"/> off the
        /// hull) that keeps the walker outside it. Empty when the straight line is already clear (or the ship is not seated).
        /// </summary>
        /// <remarks>PK 42B: <paramref name="visualFootprint"/> routes round the whole visual footprint (flaps, lift tower,
        /// airbags) for every outdoor walker; if an end sits inside it, falls back to the hull-only route.</remarks>
        public static void RouteAroundHull(Transform cp, Vector3 a, Vector3 b, List<Vector3> via, float clearWorld = RouteClearWorld, bool visualFootprint = false, float straightClearWorld = 0.14f)
        {
            if (via == null) return;
            via.Clear();
            var f = Frame(cp);
            if (cp == null || f == null) return;
            float wpm = WorldPerShipMeter(f);
            Vector3 ma = ToShip(f, a), mb = ToShip(f, b);
            float cm = clearWorld / wpm;
            float tight = 0.14f / wpm; // just past the 0.12 world-unit margin InsideHull callers hide crew with
            float straightMg = Mathf.Max(tight, straightClearWorld / wpm); // survey pairs walk side by side and sway: a straight line that grazes the hull is not clear for them
            bool vis = visualFootprint;
            if (!SegmentHitsHull(ma.x, ma.z, mb.x, mb.z, straightMg, vis)) return;

            var nx = new List<float> { ma.x, mb.x };
            var nz = new List<float> { ma.z, mb.z };
            AppendRoutingRing(cm, nx, nz, vis); // PK 42A fix: a dense, ordered ring round the hull; neighbours always connect
            int ringN = nx.Count - 2;

            int n = nx.Count;
            var dist = new float[n];
            var prev = new int[n];
            var done = new bool[n];
            // Walkers sway up to ~0.4 world units off the route, so first try to keep the route well clear of the hull;
            // if an end sits too close for that (a tile beside the ship), settle for a tighter pass.
            float[,] margins = { { cm * 0.9f, cm * 0.6f }, { tight, cm * 0.6f } };
            float endMg = margins[0, 0], ringMg = margins[0, 1];
            for (int pass = 0; pass < 2; pass++)
            {
                endMg = margins[pass, 0]; ringMg = margins[pass, 1];
                for (int i = 0; i < n; i++) { dist[i] = float.PositiveInfinity; prev[i] = -1; done[i] = false; }
                dist[0] = 0f;
                for (int iter = 0; iter < n; iter++)
                {
                    int u = -1;
                    for (int i = 0; i < n; i++)
                        if (!done[i] && (u < 0 || dist[i] < dist[u])) u = i;
                    if (u < 0 || float.IsPositiveInfinity(dist[u])) break;
                    done[u] = true;
                    if (u == 1) break;
                    for (int v = 0; v < n; v++)
                    {
                        if (done[v]) continue;
                        float dx = nx[v] - nx[u], dz = nz[v] - nz[u];
                        float w = Mathf.Sqrt(dx * dx + dz * dz);
                        if (dist[u] + w >= dist[v]) continue;
                        bool endEdge = u < 2 || v < 2;
                        int ru = u - 2, rv = v - 2;
                        bool ringNeighbour = !endEdge && ringN > 1 && ((ru + 1) % ringN == rv || (rv + 1) % ringN == ru);
                        if (!ringNeighbour && SegmentHitsHull(nx[u], nz[u], nx[v], nz[v], endEdge ? endMg : ringMg, vis)) continue;
                        dist[v] = dist[u] + w;
                        prev[v] = u;
                    }
                }
                if (prev[1] >= 0) break;
            }
            if (prev[1] < 0)
            {
                if (vis) RouteAroundHull(cp, a, b, via, clearWorld, false); // PK 42B: an end inside the flaps / lift / airbags
                return; // no way round (an end sits inside the hull): leave the straight line
            }
            var chain = new List<int>();
            for (int k = prev[1]; k >= 2; k = prev[k]) chain.Add(k);
            chain.Reverse();
            // String-pull: drop ring nodes the walker does not need (keep only the corners that really bend the route).
            var pull = new List<int> { 0 };
            chain.Add(1);
            chain.Insert(0, 0);
            int cur = 0;
            while (cur < chain.Count - 1)
            {
                int far = chain.Count - 1;
                while (far > cur + 1)
                {
                    int u = chain[cur], v = chain[far];
                    bool endEdge = u < 2 || v < 2;
                    if (!SegmentHitsHull(nx[u], nz[u], nx[v], nz[v], endEdge ? endMg : ringMg, vis)) break;
                    far--;
                }
                pull.Add(chain[far]);
                cur = far;
            }
            foreach (int k in pull)
            {
                if (k < 2) continue;
                Vector3 w = FromShip(f, new Vector3(nx[k], 0f, nz[k]));
                w.y = a.y;
                via.Add(w);
            }
        }

        /// <summary>
        /// Walkable ring round the hull grown by <paramref name="cm"/> ship metres, as ordered (x, z) nodes: found by marching
        /// out from the hull centre at 180 headings, plus the aft corners. Consecutive nodes always connect, so a route can
        /// always follow the ring round either end (PK 42A fix: the old sparse ring lost its links at the nose and sent
        /// walkers the long way round).
        /// </summary>
        static void AppendRoutingRing(float cm, List<float> nx, List<float> nz, bool vis = false)
        {
            float xc = (AftX + TipX) * 0.5f;
            var pts = new List<(float ang, float x, float z)>();
            const int steps = 180;
            float far = (TipX - AftX) + Radius + cm + 10f;
            for (int i = 0; i < steps; i++)
            {
                float ang = i * Mathf.PI * 2f / steps;
                float dx = Mathf.Cos(ang), dz = Mathf.Sin(ang);
                float lo = 0f, hi = far;
                for (int k = 0; k < 22; k++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (InWalkM(vis, xc + dx * mid, dz * mid, cm)) lo = mid; else hi = mid;
                }
                hi += 0.02f;
                pts.Add((ang, xc + dx * hi, dz * hi));
            }
            float xa = AftX - 0.6f - cm - 0.02f, za = (vis ? Mathf.Max(Radius, VisualHalfWidth(AftX)) : Radius) + cm + 0.02f;
            foreach (float sz in new[] { 1f, -1f })
            {
                float ang = Mathf.Atan2(sz * za, xa - xc);
                if (ang < 0f) ang += Mathf.PI * 2f;
                pts.Add((ang, xa, sz * za));
            }
            pts.Sort((p, q) => p.ang.CompareTo(q.ang));
            foreach (var pt in pts) { nx.Add(pt.x); nz.Add(pt.z); }
        }

        // ── Starship build clearance (Brian t549u): buildings and their construction scaffolding must not clip the ship ──

        /// <summary>Half-width (world units) of the shared black construction scaffold: poles at ±1.85 plus half the pole thickness.</summary>
        public const float ScaffoldHalfExtentWorld = 1.85f + 0.035f;
        /// <summary>Half-width (world units) of the widest finished building mesh (4.3 across: Deep-Core Mining Laser, Colony Reactor).</summary>
        public const float WidestBuildingHalfExtentWorld = 2.15f;
        /// <summary>Clean gap kept between a building / its scaffold and the ship's visual footprint.</summary>
        public const float BuildClearanceMarginWorld = 0.55f;
        /// <summary>Half-extent of the axis-aligned square a candidate building (finished or scaffolded) can occupy.</summary>
        public const float BuildHalfExtentWorld = WidestBuildingHalfExtentWorld + BuildClearanceMarginWorld;

        /// <summary>
        /// True when a building placed at <paramref name="buildingWorld"/> (its finished mesh or its construction scaffold,
        /// whichever is larger, plus <see cref="BuildClearanceMarginWorld"/>) would overlap the seated Starship's visual
        /// footprint: hull, nosecone, aft engines, flaps, airbag lobes and the crew lift tower.
        /// </summary>
        public static bool BuildSquareOverlapsShip(Transform cp, Vector3 buildingWorld)
        {
            var f = Frame(cp);
            if (cp == null || f == null || f == cp) return false;
            Vector3 c = ToShip(f, buildingWorld);
            // World X / Z axes expressed in ship metres (handles the seat yaw and ground tilt).
            Vector3 ax = ToShip(f, buildingWorld + Vector3.right) - c;
            Vector3 az = ToShip(f, buildingWorld + Vector3.forward) - c;
            float h = BuildHalfExtentWorld;
            var sq = new Vector2[4];
            int k = 0;
            foreach (float su in new[] { -1f, 1f })
                foreach (float sv in new[] { -1f, 1f })
                {
                    Vector3 p = c + ax * (su * h) + az * (sv * h);
                    sq[k++] = new Vector2(p.x, p.z);
                }
            return SquareHitsFootprint(sq);
        }

        static bool SquareHitsFootprint(Vector2[] q)
        {
            // Re-order q into a ring: sort by angle around the centroid.
            Vector2 ctr = (q[0] + q[1] + q[2] + q[3]) * 0.25f;
            System.Array.Sort(q, (a, b) => Mathf.Atan2(a.y - ctr.y, a.x - ctr.x).CompareTo(Mathf.Atan2(b.y - ctr.y, b.x - ctr.x)));

            // Footprint outline polygon in ship metres.
            var poly = FootprintPolygon();

            // 1) any square corner inside the footprint
            for (int i = 0; i < 4; i++) if (InFootprintPoly(poly, q[i])) return true;
            // 2) any footprint vertex inside the square
            for (int i = 0; i < poly.Count; i++) if (InConvex(q, poly[i])) return true;
            // 3) any edge crossing
            for (int i = 0; i < 4; i++)
            {
                Vector2 a = q[i], b = q[(i + 1) % 4];
                for (int j = 0; j < poly.Count; j++)
                    if (SegmentsCross(a, b, poly[j], poly[(j + 1) % poly.Count])) return true;
            }
            return false;
        }

        static List<Vector2> footprintPoly;

        static List<Vector2> FootprintPolygon()
        {
            if (footprintPoly != null) return footprintPoly;
            var pts = new List<Vector2>();
            float x0 = AftX - 1.8f, x1 = TipX + 0.8f; // cover Raptor bells aft of AftX and the nose tip
            const float step = 0.25f;
            int n = Mathf.CeilToInt((x1 - x0) / step);
            for (int i = 0; i <= n; i++)
            {
                float x = Mathf.Min(x1, x0 + i * step);
                pts.Add(new Vector2(x, VisualHalfWidth(x)));
            }
            for (int i = n; i >= 0; i--)
            {
                float x = Mathf.Min(x1, x0 + i * step);
                pts.Add(new Vector2(x, -VisualHalfWidth(x)));
            }
            footprintPoly = pts;
            return pts;
        }

        static bool InFootprintPoly(List<Vector2> poly, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                Vector2 a = poly[i], b = poly[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        static bool InConvex(Vector2[] q, Vector2 p)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector2 a = q[i], b = q[(i + 1) % 4];
                float cr = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
                if (cr < -1e-5f) return false;
            }
            return true;
        }

        static float Cross2(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static bool SegmentsCross(Vector2 p1, Vector2 p2, Vector2 p3, Vector2 p4)
        {
            float d1 = Cross2(p2 - p1, p3 - p1), d2 = Cross2(p2 - p1, p4 - p1);
            float d3 = Cross2(p4 - p3, p1 - p3), d4 = Cross2(p4 - p3, p2 - p3);
            return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) && ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f));
        }

        /// <summary>Hex cells where a new building's footprint or scaffold would reach the Starship clearance zone.</summary>
        public static void CollectBuildClearanceCells(Transform cp, HashSet<Vector2Int> into)
        {
            into.Clear();
            var f = Frame(cp);
            if (cp == null || f == null || f == cp) return;
            Vector2Int c0 = GameDevTV.RTS.Player.ColonyTileGrid.WorldToCell(cp.position);
            for (int dq = -12; dq <= 12; dq++)
                for (int dr = -12; dr <= 12; dr++)
                {
                    var cell = new Vector2Int(c0.x + dq, c0.y + dr);
                    Vector3 w = GameDevTV.RTS.Player.ColonyTileGrid.CellToWorld(cell, cp.position.y);
                    if (BuildSquareOverlapsShip(cp, w)) into.Add(cell);
                }
        }

        /// <summary>Full elongated Starship envelope, including the nose, engines, flaps and crew lift (ship metres).</summary>
        public const float FullEnvelopeHalfWidthMeters = 8.7f;
        /// <summary>Main hull half-width, including its outer chines (ship metres).</summary>
        public const float FullHullHalfWidthMeters = 4.85f;
        /// <summary>Largest Wind Turbine rotor sweep plus hub offset (Age V scale 1.05); also covers the tower base.</summary>
        public const float WindTurbineSweepWorld = 3.5f;
        public const float WindTurbineClearanceWorld = WindTurbineSweepWorld + BuildClearanceMarginWorld;

        /// <summary>
        /// Live check against the currently seated Starship. The whole length of the hull is treated as one rectangle,
        /// so neither a building base nor a Wind Turbine's rotating blades can overlap any part of it.
        /// </summary>
        public static bool FullFootprintOverlapsShip(Transform cp, Vector3 buildingWorld, bool windTurbine)
        {
            var f = Frame(cp);
            if (cp == null || f == null || f == cp) return false;
            Vector3 m = ToShip(f, buildingWorld);
            float scale = WorldPerShipMeter(f);
            float halfWidth = windTurbine ? FullEnvelopeHalfWidthMeters : FullHullHalfWidthMeters;
            float radius = windTurbine ? WindTurbineClearanceWorld : BuildHalfExtentWorld;
            float dx = Mathf.Max(AftX - 1.8f - m.x, 0f, m.x - (TipX + 0.8f));
            float dz = Mathf.Max(Mathf.Abs(m.z) - halfWidth, 0f);
            return (dx * dx + dz * dz) * scale * scale <= radius * radius;
        }

        /// <summary>Extra separation for the dedicated Power & Wind district: 10 world units (25 m) from the full envelope.</summary>
        public const float PowerDistrictClearanceWorld = 10f;

        public static bool PowerDistrictTooClose(Transform cp, Vector3 world)
        {
            var f = Frame(cp);
            if (cp == null || f == null || f == cp) return false;
            Vector3 m = ToShip(f, world);
            float scale = WorldPerShipMeter(f);
            float dx = Mathf.Max(AftX - 1.8f - m.x, 0f, m.x - (TipX + 0.8f));
            float dz = Mathf.Max(Mathf.Abs(m.z) - FullEnvelopeHalfWidthMeters, 0f);
            return (dx * dx + dz * dz) * scale * scale < PowerDistrictClearanceWorld * PowerDistrictClearanceWorld;
        }

        /// <summary>A cell is "under the hull" when its centre is within this many world units of the hull footprint.</summary>
        public const float HullBlockMarginWorld = 0.3f;

        /// <summary>The hex cells whose centre lies under the seated hull (see <see cref="HullBlockMarginWorld"/>).</summary>
        public static void CollectHullCells(Transform cp, HashSet<Vector2Int> into)
        {
            into.Clear();
            var f = Frame(cp);
            if (cp == null || f == null || f == cp) return;
            Vector2Int c0 = GameDevTV.RTS.Player.ColonyTileGrid.WorldToCell(cp.position);
            for (int dq = -10; dq <= 10; dq++)
                for (int dr = -10; dr <= 10; dr++)
                {
                    var cell = new Vector2Int(c0.x + dq, c0.y + dr);
                    Vector3 w = GameDevTV.RTS.Player.ColonyTileGrid.CellToWorld(cell, cp.position.y);
                    if (InsideHull(cp, w, HullBlockMarginWorld)) into.Add(cell);
                }
        }

        /// <summary>
        /// Half-width in ship metres of the visual footprint at hull station x: the hull, plus flaps, the crew lift
        /// tower and the airbag lobes (the cells those graze, which stay buildable, must still not sit on a deposit).
        /// </summary>
        public static float VisualHalfWidth(float x)
        {
            float r = RadiusAt(x);
            r = Mathf.Max(r, FlapReach(x, AftX + 1.5f, AftX + 12.5f, AftX + 3.5f, AftX + 10.5f, 4.2f));
            r = Mathf.Max(r, FlapReach(x, NoseStartX + 2f, NoseStartX + 10f, NoseStartX + 4f, NoseStartX + 8.5f, 3.0f));
            if (x >= AftX + 1.0f && x <= NoseStartX + 5.0f) r = Mathf.Max(r, 6.9f);           // outer airbag lobes
            if (x >= NoseStartX && x <= TipX + 0.2f) r = Mathf.Max(r, 4.5f);
            if (Mathf.Abs(x) <= TowerHalf + 0.5f) r = Mathf.Max(r, Mathf.Abs(TowerZ) + TowerHalf); // crew lift
            return r;
        }

        static float FlapReach(float x, float rx0, float rx1, float tx0, float tx1, float span)
        {
            if (x < rx0 || x > rx1) return 0f;
            float extra;
            if (x < tx0) extra = Mathf.Lerp(0.25f, span, Mathf.InverseLerp(rx0, tx0, x));
            else if (x > tx1) extra = Mathf.Lerp(span, 0.25f, Mathf.InverseLerp(tx1, rx1, x));
            else extra = span;
            return RadiusAt(x) + extra;
        }

        /// <summary>Same margin as hull-tile blocking: a cell centre is "under" the footprint when this close to it.</summary>
        public const float VisualAvoidMarginWorld = HullBlockMarginWorld;

        /// <summary>
        /// A deposit tile is treated as under the ship if the visual footprint reaches into its hex (within the hex
        /// circumradius, <see cref="GameDevTV.RTS.Player.ColonyTileGrid.TileSize"/>). This catches tiles the hull,
        /// flaps, lift or airbags only graze, whose centres sit just past the footprint.
        /// </summary>
        public static float DepositAvoidMarginWorld => GameDevTV.RTS.Player.ColonyTileGrid.TileSize;

        /// <summary>Horizontally inside the visual footprint (hull, flaps, lift, airbags), plus a margin in world units.</summary>
        public static bool InsideVisualFootprint(Transform cp, Vector3 world, float marginWorld)
        {
            var f = Frame(cp);
            if (f == null) return false;
            Vector3 m = ToShip(f, world);
            float mg = marginWorld / WorldPerShipMeter(f);
            return m.x > AftX - 0.6f - mg && m.x < TipX + mg && Mathf.Abs(m.z) < VisualHalfWidth(m.x) + mg;
        }

        /// <summary>
        /// Geometric test with no Transform (untilted, for EditMode tests and the seat picker). World offset is a
        /// horizontal nudge of the airlock from the Command Post cell centre; the Command Post cell itself is not moved.
        /// </summary>
        public static bool InsideVisualFootprint(Vector3 cpWorld, float yaw, Vector3 worldOffset, Vector3 world, float marginWorld)
        {
            Vector3 d = world - cpWorld - new Vector3(worldOffset.x, 0f, worldOffset.z);
            Vector3 p = Quaternion.Euler(0f, -yaw, 0f) * d;
            Vector3 m = Turn(p) / WorldPerMeter;
            float mg = marginWorld / WorldPerMeter;
            return m.x > AftX - 0.6f - mg && m.x < TipX + mg && Mathf.Abs(m.z) < VisualHalfWidth(m.x) + mg;
        }

        /// <summary>Hex cells whose centre lies under the visual footprint (hull, flaps, lift, airbags).</summary>
        public static void CollectVisualFootprintCells(Transform cp, HashSet<Vector2Int> into)
        {
            into.Clear();
            var f = Frame(cp);
            if (cp == null || f == null || f == cp) return;
            Vector2Int c0 = GameDevTV.RTS.Player.ColonyTileGrid.WorldToCell(cp.position);
            for (int dq = -12; dq <= 12; dq++)
                for (int dr = -12; dr <= 12; dr++)
                {
                    var cell = new Vector2Int(c0.x + dq, c0.y + dr);
                    Vector3 w = GameDevTV.RTS.Player.ColonyTileGrid.CellToWorld(cell, cp.position.y);
                    if (InsideVisualFootprint(cp, w, VisualAvoidMarginWorld)) into.Add(cell);
                }
        }

        public static void CollectVisualFootprintCells(Vector3 cpWorld, float yaw, Vector3 worldOffset, HashSet<Vector2Int> into)
        {
            into.Clear();
            Vector2Int c0 = GameDevTV.RTS.Player.ColonyTileGrid.WorldToCell(cpWorld);
            for (int dq = -12; dq <= 12; dq++)
                for (int dr = -12; dr <= 12; dr++)
                {
                    var cell = new Vector2Int(c0.x + dq, c0.y + dr);
                    Vector3 w = GameDevTV.RTS.Player.ColonyTileGrid.CellToWorld(cell, cpWorld.y);
                    if (InsideVisualFootprint(cpWorld, yaw, worldOffset, w, VisualAvoidMarginWorld)) into.Add(cell);
                }
        }

        /// <summary>
        /// Mineable resources and deposits around the Command Post, ice included, whether surveyed or hidden.
        /// Does not add the Command Post cell itself. Saves and restores the Unity random stream (layout Create seeds it).
        /// </summary>
        public static void CollectDepositCells(Vector2Int cpCell, HashSet<Vector2Int> into)
        {
            into.Clear();
            var outer = Random.state;
            try
            {
                var layout = GameDevTV.RTS.MainGame.LandingSiteResourceLayout.ForHomeCell(cpCell);
                if (layout != null)
                {
                    into.Add(layout.IcePrimary);
                    into.Add(layout.IceSecondary);
                    if (layout.MineralVein != null)
                        for (int i = 0; i < layout.MineralVein.Count; i++) into.Add(layout.MineralVein[i]);
                    into.Add(layout.IronBody);
                    into.Add(layout.GasFissure);
                    into.Add(layout.RegolithField);
                    into.Add(layout.FeatureCell);
                }
            }
            finally { Random.state = outer; }
            try
            {
                var ctrl = GameDevTV.RTS.MainGame.MainGameController.Instance;
                var board = ctrl != null && ctrl.Colony != null ? ctrl.Colony.Board : null;
                if (board != null)
                    for (int i = 0; i < board.Tiles.Count; i++)
                    {
                        if (board.Tiles[i].Feature == GameDevTV.RTS.MainGame.MainGameFeature.None) continue;
                        if (ctrl.TryGetCell(i, out Vector2Int cell)) into.Add(cell);
                    }
                var marks = GameDevTV.RTS.MainGame.MainGameInteractableIndex.DepositMarks;
                if (marks != null)
                    for (int i = 0; i < marks.Count; i++)
                    {
                        if (marks[i] == null) continue;
                        into.Add(GameDevTV.RTS.Player.ColonyTileGrid.WorldToCell(marks[i].transform.position));
                    }
            }
            catch (System.Exception) { }
            into.Remove(cpCell);
        }

        public static int CountDepositOverlaps(Vector3 cpWorld, float yaw, Vector3 worldOffset, HashSet<Vector2Int> deposits)
        {
            int n = 0;
            if (deposits == null) return 0;
            foreach (var cell in deposits)
            {
                Vector3 w = GameDevTV.RTS.Player.ColonyTileGrid.CellToWorld(cell, cpWorld.y);
                if (InsideVisualFootprint(cpWorld, yaw, worldOffset, w, DepositAvoidMarginWorld)) n++;
            }
            return n;
        }

        public static int CountDepositOverlaps(Transform cp, HashSet<Vector2Int> deposits)
        {
            int n = 0;
            if (cp == null || deposits == null) return 0;
            foreach (var cell in deposits)
            {
                Vector3 w = GameDevTV.RTS.Player.ColonyTileGrid.CellToWorld(cell, cp.position.y);
                if (InsideVisualFootprint(cp, w, DepositAvoidMarginWorld)) n++;
            }
            return n;
        }

        /// <summary>
        /// Pick a yaw (and a visual offset inside the Command Post cell if needed) so the visual footprint sits on as
        /// few deposits as possible. Geometric only: no terrain tilt. Returns false only when there are no candidates.
        /// </summary>
        public static bool TryPickClearSeat(Vector3 cpWorld, HashSet<Vector2Int> deposits, out float yaw, out Vector3 offset, out int overlaps)
        {
            yaw = Yaws[0]; offset = Vector3.zero; overlaps = int.MaxValue;
            var candidates = new List<(float yaw, Vector3 off)>();
            EnumerateSeatCandidates(candidates);
            float bestOffSq = 0f, bestPref = YawPreference(Yaws[0]);
            bool any = false;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    float y = candidates[i].yaw;
                    Vector3 off = candidates[i].off;
                    bool nudged = off.sqrMagnitude > 1e-6f;
                    if (pass == 0 && nudged) continue;
                    if (pass == 1 && !nudged) continue;
                    int ov = CountDepositOverlaps(cpWorld, y, off, deposits);
                    float offSq = off.sqrMagnitude;
                    float pref = YawPreference(y);
                    if (!any || ov < overlaps || (ov == overlaps && offSq < bestOffSq - 0.01f)
                        || (ov == overlaps && Mathf.Abs(offSq - bestOffSq) <= 0.01f && pref < bestPref - 0.01f))
                    {
                        any = true; overlaps = ov; yaw = y; offset = off; bestOffSq = offSq; bestPref = pref;
                    }
                }
                if (pass == 0 && overlaps == 0) break;
            }
            return any;
        }

        /// <summary>Standing height near the ship: the level landing pad / berm skirt when present, else the terrain.</summary>
        public static float PadGroundY(Transform cp, Vector3 world, float terrainY)
        {
            if (LandingPadHeightAt(world, out float py) && py > terrainY) return py;
            return terrainY;
        }

        // ── PK 42A: the moving crew lift cage and the airlock / lift anchors (ship metres → world) ──

        /// <summary>Height (ship metres) of the cage floor docked at the ground.</summary>
        public const float CageBottomY = 0.1f;
        /// <summary>Height (ship metres) of the airlock door sill and bridge deck (~4.3 m), where the cage floor docks at the top.</summary>
        public static readonly float CageTopY = SillPoint().y;
        public const string CrewLiftCageName = "CrewLiftCage";
        static Mesh cageMesh;

        static Vector3 SillPoint() => new Vector3(0f, AxisY, 0f) + Dir(DoorAngle) * Radius - Dir(DoorAngle + 90f) * 1.1f;

        /// <summary>The movable cage mesh (origin = centre of the cage floor), same look as the old baked cage.</summary>
        public static Mesh CageMesh
        {
            get
            {
                if (cageMesh != null) return cageMesh;
                var b = new Builder(SubCount);
                b.Box(Dark, new Vector3(0f, -0.04f, 0f), Quaternion.identity, new Vector3(CageHalf + 0.04f, 0.04f, CageHalf + 0.04f)); // floor
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                        b.Beam(White, new Vector3(sx * CageHalf, 0f, sz * CageHalf), new Vector3(sx * CageHalf, CageHeight - 0.1f, sz * CageHalf), 0.06f);
                b.Box(White, new Vector3(0f, CageHeight - 0.1f, 0f), Quaternion.identity, new Vector3(CageHalf + 0.05f, 0.06f, CageHalf + 0.05f));
                b.Box(Glow, new Vector3(0f, CageHeight - 0.18f, 0f), Quaternion.identity, new Vector3(0.35f, 0.03f, 0.35f));
                b.Beam(Dark, new Vector3(-CageHalf, 1.0f, CageHalf), new Vector3(CageHalf, 1.0f, CageHalf), 0.045f); // hull-side rail
            b.Box(Dark, new Vector3(0f, -0.1f, 0f), Quaternion.identity, new Vector3(CageHalf + 0.1f, 0.03f, CageHalf + 0.1f)); // thicker dark floor slab edge
                for (int sx = -1; sx <= 1; sx += 2) { // side rails; the hull side (top) and the front (ground) stay open
                    b.Beam(Dark, new Vector3(sx * CageHalf, 1.0f, -CageHalf), new Vector3(sx * CageHalf, 1.0f, CageHalf), 0.045f);
                b.Beam(Dark, new Vector3(sx * CageHalf, 0.12f, -CageHalf), new Vector3(sx * CageHalf, 0.12f, CageHalf), 0.035f); // low side rail / kick plate
                b.Box(White, new Vector3(sx * (CageHalf + 0.02f), 0.5f, 0f), Quaternion.identity, new Vector3(0.015f, 0.5f, CageHalf)); // solid side panel so the cage reads at any height
                }
                cageMesh = b.ToMesh("StarshipCrewLiftCage");
                return cageMesh;
            }
        }

        /// <summary>The CrewLiftCage child of the ship visual (created on first use). Null when the ship mesh is not on <paramref name="cp"/>.</summary>
        public static Transform EnsureCrewLiftCage(Transform cp)
        {
            var f = Frame(cp);
            if (f == null || f == cp && !HasShipMesh(cp)) return null;
            return EnsureCrewLiftCageOn(f);
        }

        static bool HasShipMesh(Transform t)
        {
            var mf = t != null ? t.GetComponent<MeshFilter>() : null;
            return mf != null && mesh != null && mf.sharedMesh == mesh;
        }

        /// <summary>Create (or find) the cage under the ship's Site Mesh transform, parked at the ground.</summary>
        public static Transform EnsureCrewLiftCageOn(Transform frame)
        {
            if (frame == null) return null;
            var t = frame.Find(CrewLiftCageName);
            if (t == null)
            {
                var go = new GameObject(CrewLiftCageName);
                go.layer = frame.gameObject.layer;
                t = go.transform;
                t.SetParent(frame, false);
                go.AddComponent<MeshFilter>().sharedMesh = CageMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = Materials;
                PlaceCage(t, 0f);
            }
            if (!t.gameObject.activeSelf) t.gameObject.SetActive(true); // PK 42A fix: never leave the cage hidden
            return t;
        }

        /// <summary>Tests only: replaces the terrain height lookup (world point to ground y) used by the lift cage and the ground anchors.</summary>
        public static System.Func<Vector3, float> GroundSamplerOverride;

        /// <summary>Bare terrain height (no landing pad).</summary>
        static float SampleTerrain(Vector3 w) =>
            GroundSamplerOverride != null ? GroundSamplerOverride(w) : GameDevTV.RTS.Player.ColonyTileGrid.SampleTerrainY(w);

        /// <summary>Ground you stand on: the terrain, or the level landing pad under the hull where it fills a low spot.</summary>
        static float SampleGround(Vector3 w)
        {
            float g = SampleTerrain(w);
            if (LandingPadHeightAt(w, out float py) && (float.IsNaN(g) || py > g)) g = py;
            return g;
        }

        /// <summary>The cage floor sits this far (ship metres) above the highest ground under it (its slab reaches 0.13 below the floor).</summary>
        public const float CageGroundClearance = 0.16f;

        /// <summary>
        /// PK 42A fix (Brian t522u, "the elevator goes underground, it doesn't stop"): height (ship metres, in the tilted ship frame) of the
        /// cage floor docked at the ground. The ship tilts only along its own axis, so the terrain across the tower footprint can sit
        /// above the frame's y = 0.1 plane (the fixed old bottom); the cage then parked below the surface. Now the floor docks just above
        /// the highest terrain sample under the cage (centre and four corners). Clamped to a sane range.
        /// </summary>
        public static float CageBottomYFor(Transform frame)
        {
            if (frame == null) return CageBottomY;
            float best = float.NegativeInfinity;
            for (int i = 0; i < 5; i++)
            {
                float dx = i == 0 ? 0f : ((i & 1) == 0 ? -CageHalf : CageHalf);
                float dz = i == 0 ? 0f : ((i & 2) == 0 ? -CageHalf : CageHalf);
                Vector3 w = FromShip(frame, new Vector3(dx, 0f, TowerZ + dz));
                float g = SampleGround(w);
                if (float.IsNaN(g) || float.IsInfinity(g) || Mathf.Abs(g - w.y) > 6f) continue;
                best = Mathf.Max(best, ToShip(frame, new Vector3(w.x, g, w.z)).y);
            }
            if (float.IsNegativeInfinity(best)) return CageBottomY;
            return Mathf.Clamp(best + CageGroundClearance, -1.5f, CageTopY - 1f);
        }

        /// <summary>Cage floor height (ship metres) at <paramref name="t01"/>: ground dock (on the terrain) to bridge dock.</summary>
        public static float CageHeightAt(Transform frame, float t01) =>
            Mathf.Lerp(CageBottomYFor(frame), CageTopY, Mathf.Clamp01(t01));

        static void PlaceCage(Transform cage, float t01)
        {
            float y = CageHeightAt(cage.parent, t01);
            cage.localPosition = Turn(new Vector3(0f, y, TowerZ) * MeterToLocal);
            cage.localRotation = Quaternion.identity;
            cage.localScale = Vector3.one;
        }

        /// <summary>Move the cage: 0 = docked at the ground, 1 = docked at the airlock bridge.</summary>
        public static void SetCrewLiftHeight(Transform cp, float t01)
        {
            var cage = EnsureCrewLiftCage(cp);
            if (cage != null) PlaceCage(cage, t01);
        }

        const string AirlockDoorName = "UpperAirlockDoor";

        /// <summary>HGW-423: separate sliding upper airlock door panel that opens when colonists pass through.</summary>
        public static Transform EnsureUpperAirlockDoor(Transform cp)
        {
            var f = Frame(cp);
            if (f == null) return null;
            var existing = f.Find(AirlockDoorName);
            if (existing != null) return existing;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = AirlockDoorName;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            go.transform.SetParent(f, false);
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                var shader = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
                var mat = new Material(shader) { name = "StarshipAirlockDoor" };
                Color c = new Color(0.86f, 0.88f, 0.91f, 1f);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
                mat.color = c;
                mr.sharedMaterial = mat;
            }
            SetUpperAirlockDoorOpen(cp, 0f);
            return go.transform;
        }

        /// <summary>Slide upper airlock door panel (0 = closed, 1 = slid aside along hull).</summary>
        public static void SetUpperAirlockDoorOpen(Transform cp, float open01)
        {
            var f = Frame(cp);
            if (f == null) return;
            var door = f.Find(AirlockDoorName) ?? EnsureUpperAirlockDoor(cp);
            if (door == null) return;
            float t = Mathf.Clamp01(open01);
            Vector3 dir = Dir(DoorAngle);
            Vector3 center = new Vector3(0f, AxisY, 0f) + dir * (Radius - 0.02f);
            Vector3 slidePos = center + new Vector3(1.18f * t, 0f, 0f);
            door.localPosition = slidePos * WorldPerMeter;
            door.localRotation = Quaternion.LookRotation(dir, Vector3.right);
            door.localScale = new Vector3(1.30f, 2.20f, 0.14f) * WorldPerMeter;
        }

        static Vector3 ShipPoint(Transform cp, Vector3 m)
        {
            var f = Frame(cp);
            return f != null ? FromShip(f, m) : m * WorldPerMeter;
        }

        /// <summary>Just inside the upper airlock hatch, at sill height (colonists wait here, hidden, for the cage).</summary>
        public static Vector3 AirlockHatchSpot(Transform cp) => ShipPoint(cp, new Vector3(0f, CageTopY, SillPoint().z + 0.35f));
        /// <summary>On the railed bridge between the hatch and the lift tower.</summary>
        public static Vector3 BridgeSpot(Transform cp) => ShipPoint(cp, new Vector3(0f, CageTopY, (SillPoint().z + TowerZ + TowerHalf) * 0.5f));
        /// <summary>Centre of the cage floor docked at the bridge.</summary>
        public static Vector3 CageTopSpot(Transform cp) => ShipPoint(cp, new Vector3(0f, CageTopY, TowerZ));
        /// <summary>Centre of the cage floor docked at the ground.</summary>
        public static Vector3 CageBottomSpot(Transform cp) => ShipPoint(cp, new Vector3(0f, CageBottomYFor(Frame(cp)), TowerZ));
        /// <summary>Cage floor at height <paramref name="t01"/>, rider <paramref name="slot"/> 0/1 side by side.</summary>
        public static Vector3 CageFloorSpot(Transform cp, float t01, int slot)
        {
            float y = CageHeightAt(Frame(cp), t01);
            float x = (slot & 1) == 0 ? -0.32f : 0.32f;
            return ShipPoint(cp, new Vector3(x, y, TowerZ - 0.1f));
        }
        /// <summary>On Mars right outside the open front of the cage (ground height sampled), where outdoor walks start and end.</summary>
        public static Vector3 GroundExitSpot(Transform cp) => GroundAt(ShipPoint(cp, new Vector3(0f, 0f, TowerZ - TowerHalf - 1.0f)));
        /// <summary>Where boarding colonists wait their turn at the tower base: a short line out from the cage front.</summary>
        public static Vector3 LiftQueueSpot(Transform cp, int k)
        {
            k = Mathf.Clamp(k, 0, 11);
            float x = (k % 2 == 0 ? -1f : 1f) * (0.45f + (k / 2) * 0.15f);
            float z = TowerZ - TowerHalf - 1.0f - (k / 2) * 0.9f;
            return GroundAt(ShipPoint(cp, new Vector3(x, 0f, z)));
        }

        static Vector3 GroundAt(Vector3 w)
        {
            float g = SampleGround(w);
            if (!float.IsNaN(g) && !float.IsInfinity(g) && Mathf.Abs(g - w.y) < 3f) w.y = g;
            return w;
        }

        /// <summary>Standing spot <paramref name="slot"/> in front of the crew lift cage (ground level, world).</summary>
        public static Vector3 DoorSpot(Transform cp, int slot)
        {
            const int perRow = 6;
            int row = slot / perRow, col = slot % perRow;
            float x = -2.6f + col * 1.05f + (row & 1) * 0.5f;
            float z = TowerZ - TowerHalf - 1.0f - row * 0.95f;
            var f = Frame(cp);
            Vector3 w = FromShip(f, new Vector3(x, 0f, z));
            float g = SampleGround(w);
            if (!float.IsNaN(g) && !float.IsInfinity(g)) w.y = g;
            return w;
        }

        /// <summary>
        /// Lay the ship along the ground (cosmetic; the building root, colliders and pad are not moved). Tries every
        /// 30-degree yaw so the visual footprint (hull, flaps, lift tower and airbags) does not sit on a mineable
        /// resource or deposit, ice included, whether surveyed or hidden. If every yaw still overlaps, a small visual
        /// nudge inside the Command Post cell is tried. If nothing is clear, the least-bad orientation is used and a
        /// warning is logged. Among clear (or equally bad) options, the one that covers or hides the fewest board tiles
        /// wins, preferring 30 / -30 degrees. Then the Site Mesh is dropped level (yaw only, no pitch or roll) onto the highest ground under the hull, with a level landing pad filling lower ground.
        /// </summary>
        public static void Seat(Transform site)
        {
            if (site == null || site.parent == null) return;
            Transform root = site.parent;
            RemovePad(site); // seat on the bare terrain, then fill under the hull
            var deposits = new HashSet<Vector2Int>();
            CollectDepositCells(GameDevTV.RTS.Player.ColonyTileGrid.WorldToCell(root.position), deposits);
            float bestYaw = Yaws[0], bestScore = float.MaxValue, bestOffSq = 0f;
            Vector3 bestOff = Vector3.zero;
            int bestOv = int.MaxValue;
            bool anySeated = false;
            var candidates = new List<(float yaw, Vector3 off)>();
            EnumerateSeatCandidates(candidates);
            // Pass 1: zero offset. Pass 2: nudges only if every yaw still overlaps a deposit.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    float yaw = candidates[i].yaw;
                    Vector3 off = candidates[i].off;
                    bool nudged = off.sqrMagnitude > 1e-6f;
                    if (pass == 0 && nudged) continue;
                    if (pass == 1 && !nudged) continue;
                    if (!SeatAt(site, root, yaw, off)) continue;
                    anySeated = true;
                    int ov = CountDepositOverlaps(root, deposits);
                    float vis = BoardScore(root, site);
                    float offSq = off.sqrMagnitude;
                    if (!BetterSeat(ov, offSq, vis, yaw, bestOv, bestOffSq, bestScore, bestYaw)) continue;
                    bestOv = ov; bestOffSq = offSq; bestScore = vis; bestYaw = yaw; bestOff = off;
                }
                if (pass == 0 && bestOv == 0) break;
            }
            if (!anySeated) return;
            SeatAt(site, root, bestYaw, bestOff, true);
            BuildLandingPad(site);
            LastYaw = bestYaw;
            LastScore = bestScore;
            LastOffset = bestOff;
            LastOverlaps = bestOv;
            LastSeatClear = bestOv == 0;
            if (bestOv > 0)
                Debug.LogWarning("[StarshipCommandPostMesh] Seat: no orientation keeps the hull (including flaps, lift and airbags) off every deposit; using yaw="
                    + bestYaw.ToString("0") + " offset=" + bestOff.ToString("F2") + " with " + bestOv + " deposit cell(s) still under the ship.");
            FitHullCollider(site);
        }

        /// <summary>
        /// Click-selection collider fitted to the hull (a capsule along the ship axis, child of the tilted Site Mesh) so
        /// clicking anywhere on the ship selects the Command Post. It sits on the building's own layer; units, colonists
        /// and the placement ghost ray ignore building colliders already (colonist dots have no collider at all).
        /// </summary>
        static void FitHullCollider(Transform site)
        {
            const string nm = "Starship Hull Collider";
            var child = site.Find(nm);
            if (child == null)
            {
                var go = new GameObject(nm);
                go.transform.SetParent(site, false);
                child = go.transform;
            }
            child.gameObject.layer = site.parent != null ? site.parent.gameObject.layer : site.gameObject.layer;
            var cap = child.GetComponent<CapsuleCollider>();
            if (cap == null) cap = child.gameObject.AddComponent<CapsuleCollider>();
            cap.direction = 0; // along X
            cap.radius = Radius * MeterToLocal;
            cap.height = Length * MeterToLocal;
            float midX = (AftX + TipX) * 0.5f;
            cap.center = Turn(new Vector3(midX, AxisY, 0f)) * MeterToLocal;
        }

        // Every 30 degrees (hex axes and the in-between directions). 30 / -30 are listed first as the preferred look.
        static readonly float[] Yaws = { 30f, -30f, 90f, -90f, 150f, -150f, 0f, 60f, -60f, 120f, -120f, 180f };
        /// <summary>Diagnostics: the yaw, visual offset, board score and deposit overlaps <see cref="Seat"/> picked last.</summary>
        public static float LastYaw, LastScore;
        public static Vector3 LastOffset;
        public static int LastOverlaps;
        public static bool LastSeatClear;

        static void EnumerateSeatCandidates(List<(float yaw, Vector3 off)> into)
        {
            into.Clear();
            for (int i = 0; i < Yaws.Length; i++) into.Add((Yaws[i], Vector3.zero));
            for (int i = 0; i < Yaws.Length; i++)
            {
                float yaw = Yaws[i];
                Vector3 axis = Quaternion.Euler(0f, yaw, 0f) * new Vector3(-1f, 0f, 0f); // nose, after the mesh Turn
                Vector3 perp = new Vector3(-axis.z, 0f, axis.x);
                into.Add((yaw, axis * 1.0f)); into.Add((yaw, axis * -1.0f));
                into.Add((yaw, axis * 1.6f)); into.Add((yaw, axis * -1.6f));
                into.Add((yaw, perp * 0.8f)); into.Add((yaw, perp * -0.8f));
                into.Add((yaw, perp * 1.2f)); into.Add((yaw, perp * -1.2f));
            }
        }

        static bool BetterSeat(int ov, float offSq, float vis, float yaw, int bestOv, float bestOffSq, float bestVis, float bestYaw)
        {
            if (ov != bestOv) return ov < bestOv;
            if (offSq < bestOffSq - 0.01f) return true;
            if (offSq > bestOffSq + 0.01f) return false;
            if (vis < bestVis - 0.01f) return true;
            if (vis > bestVis + 0.01f) return false;
            return YawPreference(yaw) < YawPreference(bestYaw) - 0.01f;
        }

        static float YawPreference(float yaw)
        {
            // HGW-416: sit cleanly parallel to the landing pad (0 / 180 deg, then 90 / -90 deg) instead of a 30 deg diagonal.
            float p0 = Mathf.Min(Mathf.Abs(Mathf.DeltaAngle(yaw, 0f)), Mathf.Abs(Mathf.DeltaAngle(yaw, 180f)));
            float p90 = Mathf.Min(Mathf.Abs(Mathf.DeltaAngle(yaw, 90f)), Mathf.Abs(Mathf.DeltaAngle(yaw, -90f)));
            return Mathf.Min(p0, p90 + 5f);
        }

        static bool SeatAt(Transform site, Transform root, float yaw, Vector3 worldOffset, bool dense = false)
        {
            // Brian t563u: the ship lies strictly level (yaw only, zero pitch and roll). It used to tilt along the terrain
            // slope under the hull (up to 12 degrees); now the hull is level at the highest ground under it, and
            // BuildLandingPad fills any lower ground with a level pad so neither end floats.
            Quaternion yawQ = Quaternion.Euler(0f, yaw, 0f);
            Vector3 localOff = root.InverseTransformVector(new Vector3(worldOffset.x, 0f, worldOffset.z));
            site.localPosition = localOff;
            site.localRotation = yawQ;
            frames[root] = site;
            if (!TryHighestGround(site, dense, out float top, out _)) return false;
            float drop = Mathf.Clamp(top - root.position.y, -8f, 8f);
            localOff.y = drop / Mathf.Max(0.01f, root.lossyScale.y);
            site.localPosition = localOff;
            return true;
        }

        // Ground footprint sampled for the level height / pad (ship metres, ship frame).
        const float PadCentreX = -7f, PadHalfLength = 24f, PadHalfWidth = 7.5f;
        /// <summary>Pad top, ship metres (a hair under the airbags' lowest point so nothing z-fights).</summary>
        public const float PadTopY = -0.03f;

        static bool TryHighestGround(Transform site, bool dense, out float top, out float low)
        {
            top = float.NegativeInfinity; low = float.PositiveInfinity;
            int nx = dense ? 13 : 9;
            float[] zs = dense ? new[] { -4f, -2f, 0f, 2f, 4f } : new[] { -4f, 0f, 4f };
            for (int i = 0; i < nx; i++)
            {
                float x = Mathf.Lerp(AftX - 1f, NoseStartX + 8f, i / (nx - 1f));
                for (int k = 0; k < zs.Length; k++)
                {
                    float g = SampleTerrain(FromShip(site, new Vector3(x, 0f, zs[k])));
                    if (float.IsNaN(g) || float.IsInfinity(g)) return false;
                    top = Mathf.Max(top, g); low = Mathf.Min(low, g);
                }
            }
            return true;
        }

        // ── Level landing pad (visual + walkable height) ──

        public const string LandingPadName = "Starship Landing Pad";
        /// <summary>Flat top height plus the graded berm skirt (edge/outer rings in ship metres) used for walkable height.</summary>
        sealed class PadInfo
        {
            public Transform Site;
            public float Y;
            public float ReachWorld;
            public Vector3[] Edge;  // rim of the flat top (y = PadTopY)
            public Vector3[] Outer; // berm toe (graded y)
        }
        static readonly List<PadInfo> pads = new List<PadInfo>();
        static Material padMat;

        /// <summary>
        /// Height of the level landing pad at a world point: flat top under the hull, or the graded berm skirt that
        /// levels the ship. Called by the ground sampler so colonists walk on the berm instead of through it.
        /// </summary>
        public static bool LandingPadHeightAt(Vector3 world, out float y)
        {
            y = 0f;
            for (int i = pads.Count - 1; i >= 0; i--)
            {
                var pd = pads[i];
                if (pd.Site == null) { pads.RemoveAt(i); continue; }
                Vector3 c = pd.Site.position;
                float dx = world.x - c.x, dz = world.z - c.z;
                if (dx * dx + dz * dz > pd.ReachWorld * pd.ReachWorld) continue;
                Vector3 m = ToShip(pd.Site, world);
                float ex = (m.x - PadCentreX) / PadHalfLength, ez = m.z / PadHalfWidth;
                if (ex * ex + ez * ez <= 1f) { y = pd.Y; return true; }
                if (pd.Edge == null || pd.Outer == null) continue;
                if (!TrySkirtHeight(pd, m.x, m.z, out float sy)) continue;
                // Skirt y is ship metres relative to the site frame; convert to world.
                y = FromShip(pd.Site, new Vector3(m.x, sy, m.z)).y;
                return true;
            }
            return false;
        }

        /// <summary>True when (x,z) sits on a berm-skirt triangle; <paramref name="shipY"/> is the graded height in ship metres.</summary>
        static bool TrySkirtHeight(PadInfo pd, float x, float z, out float shipY)
        {
            shipY = 0f;
            var edge = pd.Edge;
            var outer = pd.Outer;
            int n = edge.Length;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                if (BaryY(edge[i], outer[i], outer[j], x, z, out shipY)) return true;
                if (BaryY(edge[i], outer[j], edge[j], x, z, out shipY)) return true;
            }
            return false;
        }

        /// <summary>Barycentric hit-test in XZ; returns interpolated Y of the triangle when (x,z) is inside.</summary>
        static bool BaryY(Vector3 a, Vector3 b, Vector3 c, float x, float z, out float y)
        {
            y = 0f;
            float v0x = b.x - a.x, v0z = b.z - a.z;
            float v1x = c.x - a.x, v1z = c.z - a.z;
            float v2x = x - a.x, v2z = z - a.z;
            float den = v0x * v1z - v1x * v0z;
            if (Mathf.Abs(den) < 1e-8f) return false;
            float w1 = (v2x * v1z - v1x * v2z) / den;
            float w2 = (v0x * v2z - v2x * v0z) / den;
            float w0 = 1f - w1 - w2;
            if (w0 < -1e-4f || w1 < -1e-4f || w2 < -1e-4f) return false;
            y = w0 * a.y + w1 * b.y + w2 * c.y;
            return true;
        }

        static void RemovePad(Transform site)
        {
            for (int i = pads.Count - 1; i >= 0; i--) if (pads[i].Site == null || pads[i].Site == site) pads.RemoveAt(i);
            var old = site.Find(LandingPadName);
            if (old == null) return;
            old.gameObject.SetActive(false);
            if (Application.isPlaying) Object.Destroy(old.gameObject); else Object.DestroyImmediate(old.gameObject);
        }

        /// <summary>
        /// A level regolith pad under the hull: flat top just under the airbags, a short graded skirt that runs down into the ground
        /// all round. Only built where the terrain under the hull is lower than the level ship (flat ground needs none).
        /// </summary>
        static void BuildLandingPad(Transform site)
        {
            RemovePad(site);
            float wpm = WorldPerShipMeter(site);
            float siteY = FromShip(site, Vector3.zero).y;
            if (!TryHighestGround(site, true, out float top, out float low) || (top - low) / wpm < 0.08f) return;
            float padWorldY = FromShip(site, new Vector3(0f, PadTopY, 0f)).y;
            const int N = 64;
            var edge = new Vector3[N]; var outer = new Vector3[N];
            for (int i = 0; i < N; i++)
            {
                float th = i * Mathf.PI * 2f / N;
                float cs = Mathf.Cos(th), sn = Mathf.Sin(th);
                float ex = PadCentreX + PadHalfLength * cs, ez = PadHalfWidth * sn;
                float gE = SampleTerrain(FromShip(site, new Vector3(ex, 0f, ez)));
                float fill = float.IsNaN(gE) ? 0f : Mathf.Max(0f, (padWorldY - gE) / wpm);
                float w = Mathf.Clamp(fill * 2.5f, 0.8f, 6f);
                Vector2 nrm = new Vector2(cs / PadHalfLength, sn / PadHalfWidth).normalized;
                float ox = ex + nrm.x * w, oz = ez + nrm.y * w;
                float gO = SampleTerrain(FromShip(site, new Vector3(ox, 0f, oz)));
                float yOut = float.IsNaN(gO) ? PadTopY - 0.4f : Mathf.Min(PadTopY - 0.06f, (gO - siteY) / wpm - 0.25f);
                edge[i] = new Vector3(ex, PadTopY, ez);
                outer[i] = new Vector3(ox, yOut, oz);
            }
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 want)
            {
                Vector3 fn = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(fn, want) < 0f) { (b, c) = (c, b); fn = -fn; }
                fn.Normalize();
                int i0 = v.Count; v.Add(a); v.Add(b); v.Add(c); n.Add(fn); n.Add(fn); n.Add(fn);
                t.Add(i0); t.Add(i0 + 1); t.Add(i0 + 2);
            }
            var centre = new Vector3(PadCentreX, PadTopY, 0f);
            for (int i = 0; i < N; i++)
            {
                int j = (i + 1) % N;
                Tri(centre, edge[i], edge[j], Vector3.up);
                Vector3 mid = (edge[i] + edge[j] + outer[i] + outer[j]) * 0.25f;
                Vector3 outward = new Vector3(mid.x - PadCentreX, 0f, mid.z);
                Vector3 want = outward.normalized * 0.4f + Vector3.up;
                Tri(edge[i], outer[i], outer[j], want);
                Tri(edge[i], outer[j], edge[j], want);
            }
            var uvs = new List<Vector2>(v.Count);
            for (int i = 0; i < v.Count; i++)
            {
                uvs.Add(new Vector2(v[i].x * 0.14f, v[i].z * 0.14f));
                v[i] = Turn(v[i]) * MeterToLocal;
                n[i] = Turn(n[i]);
            }
            var mesh = new Mesh { name = "StarshipLandingPad" };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uvs); mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds(); mesh.RecalculateTangents();
            var go = new GameObject(LandingPadName);
            go.layer = site.gameObject.layer;
            go.transform.SetParent(site, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            var regMat = ColonyBuildingFmvVisuals.GetSharedRegolithMaterial();
            if (regMat != null) padMat = regMat;
            else if (padMat == null) padMat = Lit("StarshipPadRegolith", new Color(0.50f, 0.33f, 0.22f), 0f, 0.05f, Color.black);
            mr.sharedMaterial = padMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pads.Add(new PadInfo
            {
                Site = site,
                Y = padWorldY,
                ReachWorld = (PadHalfLength + 9f) * wpm,
                Edge = edge,
                Outer = outer,
            });
        }

        // Default colony camera offset from the Command Post (MainGame boot framing), for the "hidden behind the hull" test.
        static readonly Vector3 CameraOffset = new Vector3(0f, 17.4f, 29.6f);

        /// <summary>Board tiles (other than the Command Post's) under the ship count 10 (ice 30); hidden behind it 4 (ice 12).</summary>
        static float BoardScore(Transform root, Transform site)
        {
            float score = 0f;
            try
            {
                var ctrl = GameDevTV.RTS.MainGame.MainGameController.Instance;
                var board = ctrl != null && ctrl.Colony != null ? ctrl.Colony.Board : null;
                if (board == null) return 0f;
                Vector3 cam = root.position + CameraOffset;
                for (int i = 0; i < board.Tiles.Count; i++)
                {
                    if (!ctrl.TryGetCell(i, out Vector2Int cell)) continue;
                    Vector3 c = GameDevTV.RTS.Player.ColonyTileGrid.CellToWorldOnGround(cell);
                    Vector3 d = c - root.position; d.y = 0f;
                    if (d.sqrMagnitude < 1f || d.sqrMagnitude > 40f * 40f) continue; // its own pad / far away
                    var tile = board.Tiles[i];
                    float w = tile.Feature != GameDevTV.RTS.MainGame.MainGameFeature.None ? 3f : 1f;
                    if (InsideHull(root, c, 1.2f)) { score += 10f * w; continue; }
                    Vector3 p = c + Vector3.up * 0.6f;
                    for (float s = 0.5f; s < 16f; s += 0.5f)
                    {
                        Vector3 q = Vector3.MoveTowards(p, cam, s);
                        if (InsideVolume(site, q)) { score += 4f * w; break; }
                    }
                }
            }
            catch (System.Exception) { return 0f; }
            return score;
        }

        static bool InsideVolume(Transform f, Vector3 world)
        {
            Vector3 m = ToShip(f, world);
            float r = RadiusAt(m.x), dy = m.y - AxisY;
            return r > 0f && dy * dy + m.z * m.z < r * r;
        }

        // ── Geometry (metres) ──

        static Vector3 Dir(float deg)
        {
            float a = deg * Mathf.Deg2Rad;
            return new Vector3(0f, Mathf.Sin(a), -Mathf.Cos(a)); // 0 = toward -Z (crew side), 90 = up, -90 = ground
        }

        public static float RadiusAt(float x)
        {
            if (x < AftX || x > TipX) return 0f;
            if (x <= NoseStartX) return Radius;
            float s = Mathf.Clamp(TipX - x, 0f, NoseLength); // distance from the tip
            float v = Ogive * Ogive - (NoseLength - s) * (NoseLength - s);
            return Mathf.Max(0f, Mathf.Sqrt(Mathf.Max(0f, v)) + Radius - Ogive);
        }

        static float Slope(float x)
        {
            const float h = 0.02f;
            float a = Mathf.Max(AftX, x - h), b = Mathf.Min(TipX - 0.001f, x + h);
            return (RadiusAt(b) - RadiusAt(a)) / Mathf.Max(1e-4f, b - a);
        }

        static float Hash(int i)
        {
            uint h = (uint)i * 2654435761u;
            h ^= h >> 13; h *= 1274126177u; h ^= h >> 16;
            return (h & 0xFFFF) / 65535f;
        }

        static Mesh Build()
        {
            var b = new Builder(SubCount);
            Vector3 Axis(float x) => new Vector3(x, AxisY, 0f);

            // Hull: barrel + ogive nose, quads split by the heat-shield line.
            var xs = new List<float>();
            for (float x = AftX; x < NoseStartX - 0.01f; x += 2.5f) xs.Add(x);
            xs.Add(NoseStartX);
            for (int i = 1; i <= 22; i++)
            {
                float t = i / 22f;
                xs.Add(NoseStartX + NoseLength * (1f - (1f - t) * (1f - t)) * 0.992f);
            }
            const int seg = 56;
            for (int i = 0; i < xs.Count - 1; i++)
            {
                float x0 = xs[i], x1 = xs[i + 1];
                float r0 = RadiusAt(x0), r1 = RadiusAt(x1), s0 = Slope(x0), s1 = Slope(x1);
                for (int j = 0; j < seg; j++)
                {
                    float a0 = j * 360f / seg, a1 = (j + 1) * 360f / seg;
                    float mid = (a0 + a1) * 0.5f;
                    int sub = Mathf.Abs(Mathf.DeltaAngle(mid, TileCentre)) <= TileHalfSpan ? Tiles : Steel;
                    Vector3 d0 = Dir(a0), d1 = Dir(a1);
                    b.Quad(sub,
                        Axis(x0) + d0 * r0, Axis(x1) + d0 * r1, Axis(x1) + d1 * r1, Axis(x0) + d1 * r0,
                        (d0 - Vector3.right * s0).normalized, (d0 - Vector3.right * s1).normalized,
                        (d1 - Vector3.right * s1).normalized, (d1 - Vector3.right * s0).normalized);
                }
            }
            float xl = xs[xs.Count - 1];
            b.Cone(Steel, Axis(xl), Axis(TipX), RadiusAt(xl), 0.01f, seg, false);

            // Weld seams every 1.8 m on the stainless (leeward) side.
            for (float x = AftX + 1.8f; x < NoseStartX + 6f; x += 1.8f)
            {
                float r = RadiusAt(x) + 0.012f, r2 = RadiusAt(x + 0.06f) + 0.012f;
                for (int j = 0; j < seg; j++)
                {
                    float a0 = j * 360f / seg, a1 = (j + 1) * 360f / seg;
                    if (Mathf.Abs(Mathf.DeltaAngle((a0 + a1) * 0.5f, TileCentre)) <= TileHalfSpan) continue;
                    Vector3 d0 = Dir(a0), d1 = Dir(a1);
                    b.Quad(Seam, Axis(x) + d0 * r, Axis(x + 0.06f) + d0 * r2, Axis(x + 0.06f) + d1 * r2, Axis(x) + d1 * r, d0, d0, d1, d1);
                }
            }

            // Aft skirt: recessed thrust puck behind a short open skirt.
            b.Frustum(Dark, Axis(AftX), Axis(AftX + 1.2f), Radius * 0.985f, Radius * 0.985f, seg, true);
            b.Disc(Engine, Axis(AftX + 1.2f), Vector3.left, Radius * 0.985f, seg);

            // Raptors: 3 sea-level (1.3 m exit) in the centre, 3 vacuum (2.3 m exit) outboard.
            for (int k = 0; k < 3; k++)
            {
                Vector3 o = Dir(90f + k * 120f) * 1.15f;
                b.Frustum(Engine, Axis(AftX + 1.2f) + o, Axis(AftX - 0.15f) + o, 0.28f, 0.65f, 20, false);
                b.Frustum(Dark, Axis(AftX + 1.2f) + o, Axis(AftX - 0.15f) + o, 0.26f, 0.63f, 20, true);
                Vector3 v = Dir(30f + k * 120f) * 3.0f;
                b.Frustum(Engine, Axis(AftX + 1.2f) + v, Axis(AftX - 0.05f) + v, 0.36f, 1.15f, 24, false);
                b.Frustum(Dark, Axis(AftX + 1.2f) + v, Axis(AftX - 0.05f) + v, 0.34f, 1.12f, 24, true);
            }

            // Chines along both flanks, flap roots on them.
            for (int side = 0; side < 2; side++)
            {
                float ang = side == 0 ? ChineAngle : 180f - ChineAngle;
                Vector3 d = Dir(ang);
                for (int i = 0; i < xs.Count - 1; i++)
                {
                    float x0 = xs[i], x1 = xs[i + 1];
                    if (x1 > TipX - 1.5f) break;
                    Vector3 p0 = Axis(x0) + d * (RadiusAt(x0) - 0.05f), p1 = Axis(x1) + d * (RadiusAt(x1) - 0.05f);
                    Vector3 q0 = Axis(x0) + d * (RadiusAt(x0) + 0.32f), q1 = Axis(x1) + d * (RadiusAt(x1) + 0.32f);
                    Vector3 nW = WindwardNormal(d);
                    b.Slab(Tiles, Steel, new[] { p0, p1, q1, q0 }, -nW, 0.12f);
                }
                // Aft flaps (11 m root, 4.2 m span) and forward flaps (8 m root, 3 m span).
                Flap(b, d, AftX + 1.5f, AftX + 12.5f, AftX + 3.5f, AftX + 10.5f, 4.2f, 0.18f);
                Flap(b, d, NoseStartX + 2f, NoseStartX + 10f, NoseStartX + 4f, NoseStartX + 8.5f, 3.0f, 0.15f);
            }

            // Crew ports: one tidy row of six 0.6 m ports on the cylindrical barrel just
            // aft of the nose taper (constant radius). 1.25 m spacing leaves a gap of at
            // least one port diameter. Leeward centerline, flush (Brian t101u).
            for (int i = 0; i < 6; i++)
                HullPort(b, NoseStartX - 0.40f - i * 1.25f, 90f);

            // Airlock door frame recessed in hull; the sliding white door panel itself is a moving child (HGW-423).
            HullBox(b, Dark, 0f, DoorAngle, Radius - 0.12f, new Vector3(0.8f, 1.25f, 0.1f));
            HullBox(b, Glow, 0f, DoorAngle + 7f, Radius + 0.03f, new Vector3(0.2f, 0.22f, 0.04f));
            HullBox(b, Glow, 0f, DoorAngle + 18.5f, Radius + 0.02f, new Vector3(0.3f, 0.07f, 0.05f));

            // Bridge from the sill to the crew lift tower.
            Vector3 sill = Axis(0f) + Dir(DoorAngle) * Radius - Dir(DoorAngle + 90f) * 1.1f;
            float deckY = sill.y;
            float bridgeIn = sill.z + 0.1f, bridgeOut = TowerZ + TowerHalf; // PK 42A: stops at the tower; the docked cage floor is the rest of the deck
            b.Box(Dark, new Vector3(0f, deckY - 0.08f, (bridgeIn + bridgeOut) * 0.5f), Quaternion.identity,
                new Vector3(0.85f, 0.08f, (bridgeIn - bridgeOut) * 0.5f));
            for (int s = -1; s <= 1; s += 2)
            {
                b.Beam(Steel, new Vector3(s * 0.85f, deckY + 1.05f, bridgeIn - 0.2f), new Vector3(s * 0.85f, deckY + 1.05f, bridgeOut), 0.035f);
                b.Beam(Steel, new Vector3(s * 0.85f, deckY + 0.55f, bridgeIn - 0.2f), new Vector3(s * 0.85f, deckY + 0.55f, bridgeOut), 0.025f);
                b.Beam(Steel, new Vector3(s * 0.85f, deckY, bridgeIn - 0.3f), new Vector3(s * 0.85f, deckY + 1.05f, bridgeIn - 0.3f), 0.035f);
            }

            // Lift tower: 4 posts, braced bays, guide cables and a work lamp. PK 42A: the cage itself is its own moving
            // child object (CrewLiftCage, see EnsureCrewLiftCage), so the tower is tall enough for it to dock at the bridge.
            float topY = deckY + CageHeight + 0.35f;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    b.Beam(Steel, new Vector3(sx * TowerHalf, 0f, TowerZ + sz * TowerHalf), new Vector3(sx * TowerHalf, topY, TowerZ + sz * TowerHalf), 0.08f);
            float[] levels = { 0.15f, deckY * 0.5f, deckY, topY };
            for (int li = 0; li < levels.Length; li++)
            {
                float y = levels[li];
                b.Beam(Steel, new Vector3(-TowerHalf, y, TowerZ - TowerHalf), new Vector3(TowerHalf, y, TowerZ - TowerHalf), 0.05f);
                b.Beam(Steel, new Vector3(-TowerHalf, y, TowerZ + TowerHalf), new Vector3(TowerHalf, y, TowerZ + TowerHalf), 0.05f);
                b.Beam(Steel, new Vector3(-TowerHalf, y, TowerZ - TowerHalf), new Vector3(-TowerHalf, y, TowerZ + TowerHalf), 0.05f);
                b.Beam(Steel, new Vector3(TowerHalf, y, TowerZ - TowerHalf), new Vector3(TowerHalf, y, TowerZ + TowerHalf), 0.05f);
                if (li == 0 || li == levels.Length - 1) continue;
                float y0 = levels[li - 1];
                for (int sx = -1; sx <= 1; sx += 2) // side X-braces (the front stays open for the cage)
                    b.Beam(Steel, new Vector3(sx * TowerHalf, y0, TowerZ - TowerHalf), new Vector3(sx * TowerHalf, y, TowerZ + TowerHalf), 0.03f);
                b.Beam(Steel, new Vector3(-TowerHalf, y0, TowerZ + TowerHalf), new Vector3(TowerHalf, y, TowerZ + TowerHalf), 0.03f);
            }
            b.Box(Dark, new Vector3(0f, 0.05f, TowerZ), Quaternion.identity, new Vector3(CageHalf + 0.3f, 0.05f, CageHalf + 0.3f));
            // Guide cables run the full height so they stay clean whatever height the cage is at.
            for (int s = -1; s <= 1; s += 2)
                b.Beam(Dark, new Vector3(s * 0.35f, 0.1f, TowerZ + 0.02f), new Vector3(s * 0.35f, topY, TowerZ + 0.02f), 0.015f);
            b.Box(Glow, new Vector3(0f, topY + 0.15f, TowerZ - TowerHalf), Quaternion.identity, new Vector3(0.3f, 0.09f, 0.09f));

            // No solar arrays on the stock ship (Brian t101u) and no comms / radar dish (t99u).
            float top = AxisY + Radius;
            b.Box(Glow, new Vector3(9f, top + 0.05f, 0f), Quaternion.identity, new Vector3(0.12f, 0.06f, 0.12f)); // beacon

            // Brian t642u: the tip-over airbags are gone; the hull lies straight on its heat-shield tiles.

            return b.ToMesh("StarshipCommandPost");
        }

        static Vector3 WindwardNormal(Vector3 d)
        {
            Vector3 down = Dir(TileCentre);
            Vector3 n = down - d * Vector3.Dot(down, d);
            return n.sqrMagnitude > 1e-6f ? n.normalized : Vector3.down;
        }

        static void Flap(Builder b, Vector3 d, float rx0, float rx1, float tx0, float tx1, float span, float half)
        {
            Vector3 A(float x, float extra) => new Vector3(x, AxisY, 0f) + d * (RadiusAt(x) + extra);
            Vector3 nW = WindwardNormal(d);
            b.Slab(Tiles, Steel, new[] { A(rx0, 0.25f), A(rx1, 0.25f), A(tx1, span), A(tx0, span) }, -nW, half);
        }

        /// <summary>A flat box hugging the hull at ship position x, hull angle ang (degrees), radius r.</summary>
        static void HullBox(Builder b, int sub, float x, float ang, float r, Vector3 half)
        {
            Vector3 n = Dir(ang), t = Dir(ang + 90f);
            b.Box(sub, new Vector3(x, AxisY, 0f) + n * r, Quaternion.LookRotation(n, t), half);
        }

        /// <summary>
        /// A 0.6 m round porthole flush to the hull at (x, ang). Dark blue-grey glass, light thin frame.
        /// </summary>
        static void HullPort(Builder b, float x, float ang)
        {
            const float glass = 0.24f, frame = 0.30f; // 0.6 m overall diameter
            Vector3 radial = Dir(ang);
            float r = RadiusAt(x);
            Vector3 n = (radial - Slope(x) * Vector3.right).normalized;
            Vector3 p = new Vector3(x, AxisY, 0f) + radial * r;
            b.Disc(PortFrame, p + n * 0.030f, n, frame, 24);
            b.Disc(PortGlass, p + n * 0.040f, n, glass, 24);
        }

        static Material Lit(string name, Color c, float metal, float smooth, Color emission)
        {
            // WebGL fast boot: never new Material(null) — that aborted SyncBoardFromPlanet (no Starship).
            var m = TTShader.CreateLit(name);
            if (m == null)
            {
                var sh = TTShader.Unlit();
                if (sh == null) { Debug.LogError("[Starship] No shader for " + name); return null; }
                m = new Material(sh) { name = name };
                c = Color.magenta;
            }
            // WebGL strips the instanced variant; turning it on makes the hull draw nothing.
            m.enableInstancing = Application.platform != RuntimePlatform.WebGLPlayer;
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (emission.maxColorComponent > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissiveColor", emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            return m;
        }

        /// <summary>Tiny mesh builder: per-face vertices, outward winding checked against the normal.</summary>
        sealed class Builder
        {
            readonly List<Vector3> v = new List<Vector3>();
            readonly List<Vector3> n = new List<Vector3>();
            readonly List<int>[] t;

            public Builder(int subs)
            {
                t = new List<int>[subs];
                for (int i = 0; i < subs; i++) t[i] = new List<int>();
            }

            public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), na + nb + nc) < 0f)
                {
                    (b, c) = (c, b);
                    (nb, nc) = (nc, nb);
                }
                int i0 = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                n.Add(na); n.Add(nb); n.Add(nc);
                t[sub].Add(i0); t[sub].Add(i0 + 1); t[sub].Add(i0 + 2);
            }

            public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd)
            {
                Tri(sub, a, b, c, na, nb, nc);
                Tri(sub, a, c, d, na, nc, nd);
            }

            public void Box(int sub, Vector3 c, Quaternion q, Vector3 h)
            {
                Vector3 X = q * Vector3.right * h.x, Y = q * Vector3.up * h.y, Z = q * Vector3.forward * h.z;
                Face(sub, c + X, Y, Z, (q * Vector3.right));
                Face(sub, c - X, Y, Z, -(q * Vector3.right));
                Face(sub, c + Y, X, Z, (q * Vector3.up));
                Face(sub, c - Y, X, Z, -(q * Vector3.up));
                Face(sub, c + Z, X, Y, (q * Vector3.forward));
                Face(sub, c - Z, X, Y, -(q * Vector3.forward));
            }

            void Face(int sub, Vector3 c, Vector3 u, Vector3 w, Vector3 nn)
            {
                Quad(sub, c - u - w, c + u - w, c + u + w, c - u + w, nn, nn, nn, nn);
            }

            public void Beam(int sub, Vector3 a, Vector3 b, float half)
            {
                Vector3 d = b - a;
                float len = d.magnitude;
                if (len < 1e-5f) return;
                Vector3 up = Mathf.Abs(d.y) / len > 0.9f ? Vector3.right : Vector3.up;
                Box(sub, (a + b) * 0.5f, Quaternion.LookRotation(d / len, up), new Vector3(half, half, len * 0.5f));
            }

            /// <summary>A thick plate over quad q (4 corners in order): top face along +nrm (subTop), bottom (subBottom), rim (subTop).</summary>
            public void Slab(int subBottom, int subTop, Vector3[] q, Vector3 nrm, float half)
            {
                Vector3 o = nrm * half, cen = (q[0] + q[1] + q[2] + q[3]) * 0.25f;
                Quad(subTop, q[0] + o, q[1] + o, q[2] + o, q[3] + o, nrm, nrm, nrm, nrm);
                Quad(subBottom, q[0] - o, q[1] - o, q[2] - o, q[3] - o, -nrm, -nrm, -nrm, -nrm);
                for (int i = 0; i < 4; i++)
                {
                    Vector3 a = q[i], c = q[(i + 1) % 4];
                    Vector3 e = c - a, mid = (a + c) * 0.5f;
                    Vector3 side = Vector3.Cross(e, nrm).normalized;
                    if (Vector3.Dot(side, mid - cen) < 0f) side = -side;
                    Quad(subTop, a - o, c - o, c + o, a + o, side, side, side, side);
                }
            }

            /// <summary>A sagging, wrinkled airbag lobe: an ellipsoid flattened where it meets the ground, dusty low down.</summary>
            public void Lobe(Vector3 c, Vector3 r, int seed)
            {
                const int lat = 9, lon = 16;
                float ph = Hash(seed) * 6.283f, ph2 = Hash(seed + 17) * 6.283f;
                var P = new Vector3[lat + 1, lon + 1];
                var N = new Vector3[lat + 1, lon + 1];
                for (int i = 0; i <= lat; i++)
                {
                    float th = Mathf.PI * i / lat;             // 0 = top
                    for (int j = 0; j <= lon; j++)
                    {
                        float phi = 2f * Mathf.PI * (j % lon) / lon;
                        Vector3 u = new Vector3(Mathf.Sin(th) * Mathf.Cos(phi), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(phi));
                        float wr = 1f + 0.07f * Mathf.Sin(5f * phi + ph) * Mathf.Sin(3f * th) + 0.045f * Mathf.Sin(11f * phi + 2f * th + ph2);
                        float sag = u.y > 0f ? 1f - 0.22f * u.y * u.y : 1f;   // deflated: the top sags
                        Vector3 p = new Vector3(u.x * r.x * wr, u.y * r.y * wr * sag, u.z * r.z * wr);
                        Vector3 nn = new Vector3(u.x / r.x, u.y / r.y, u.z / r.z).normalized;
                        Vector3 w = c + p;
                        if (w.y < 0.02f) { w.y = 0.02f; nn = (nn + Vector3.up * 2f).normalized; }
                        P[i, j] = w; N[i, j] = nn;
                    }
                }
                for (int i = 0; i < lat; i++)
                    for (int j = 0; j < lon; j++)
                    {
                        Vector3 a = P[i, j], b2 = P[i + 1, j], c2 = P[i + 1, j + 1], d = P[i, j + 1];
                        float cy = (a.y + b2.y + c2.y + d.y) * 0.25f;
                        bool dusty = cy < 0.3f || Hash(seed * 31 + i * 17 + j) > 0.86f;
                        Quad(dusty ? FabricDust : Fabric, a, b2, c2, d, N[i, j], N[i + 1, j], N[i + 1, j + 1], N[i, j + 1]);
                    }
            }

            public void Frustum(int sub, Vector3 a, Vector3 b, float ra, float rb, int seg, bool inside)
            {
                Vector3 ax = b - a;
                float len = ax.magnitude;
                if (len < 1e-5f) return;
                Vector3 u = ax / len;
                Vector3 e1 = Vector3.Cross(u, Mathf.Abs(u.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                Vector3 e2 = Vector3.Cross(u, e1);
                float k = (ra - rb) / len;
                for (int j = 0; j < seg; j++)
                {
                    float a0 = j * Mathf.PI * 2f / seg, a1 = (j + 1) * Mathf.PI * 2f / seg;
                    Vector3 d0 = e1 * Mathf.Cos(a0) + e2 * Mathf.Sin(a0);
                    Vector3 d1 = e1 * Mathf.Cos(a1) + e2 * Mathf.Sin(a1);
                    Vector3 n0 = (d0 + u * k).normalized, n1 = (d1 + u * k).normalized;
                    if (inside) { n0 = -n0; n1 = -n1; }
                    Quad(sub, a + d0 * ra, b + d0 * rb, b + d1 * rb, a + d1 * ra, n0, n0, n1, n1);
                }
            }

            public void Cone(int sub, Vector3 a, Vector3 tip, float ra, float rtip, int seg, bool inside) =>
                Frustum(sub, a, tip, ra, rtip, seg, inside);

            public void Disc(int sub, Vector3 c, Vector3 normal, float r, int seg)
            {
                Vector3 e1 = Vector3.Cross(normal, Mathf.Abs(normal.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                Vector3 e2 = Vector3.Cross(normal, e1);
                for (int j = 0; j < seg; j++)
                {
                    float a0 = j * Mathf.PI * 2f / seg, a1 = (j + 1) * Mathf.PI * 2f / seg;
                    Tri(sub, c, c + (e1 * Mathf.Cos(a0) + e2 * Mathf.Sin(a0)) * r, c + (e1 * Mathf.Cos(a1) + e2 * Mathf.Sin(a1)) * r,
                        normal, normal, normal);
                }
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                for (int i = 0; i < v.Count; i++) { v[i] = Turn(v[i]) * MeterToLocal; n[i] = Turn(n[i]); }
                m.SetVertices(v);
                m.SetNormals(n);
                m.subMeshCount = t.Length;
                for (int i = 0; i < t.Length; i++) m.SetTriangles(t[i], i);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
